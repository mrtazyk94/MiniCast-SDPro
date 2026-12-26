package ua.minicast;

/** Rate limits for Android screen previews. Count only fresh, acknowledged frames. */
final class FrameRate {
    private static final int[] CAPS = {1, 2, 4, 8, 12};
    static final int DEFAULT = 2;
    private static final long SAMPLE_MS = 2000, STALE_MS = 3000;
    private long first = -1, last = -1;
    private int count, tenths;

    static int indexOf(int fps) {
        for (int i = 0; i < CAPS.length; i++) if (CAPS[i] == fps) return i;
        return 1; // 2 FPS is the default for unknown values.
    }

    static int capAt(int index) {
        return index < 0 || index >= CAPS.length ? DEFAULT : CAPS[index];
    }

    static String[] labels() {
        String[] labels = new String[CAPS.length];
        for (int i = 0; i < CAPS.length; i++) labels[i] = Integer.toString(CAPS[i]);
        return labels;
    }

    // Pace from the start of the last upload. A slow response consumes the
    // interval, so the next fresh image can leave immediately after the ACK.
    static int intervalMs(int fps) {
        int cap = CAPS[indexOf(fps)];
        return (1000 + cap - 1) / cap;
    }

    void reset() {
        first = last = -1;
        count = tenths = 0;
    }

    void delivered(long now) {
        if (last < 0 || now < last || now - last > STALE_MS) {
            reset();
            first = last = now;
            return;
        }
        last = now;
        count++;
        long elapsed = now - first;
        if (elapsed < SAMPLE_MS) return;
        // Measure the intervals between accepted frames, including registration
        // and network delays. The first ACK starts the clock, not the count.
        tenths = (int)Math.round(count * 10000.0 / elapsed);
        count = 0;
        first = now;
    }

    int tenths(long now) {
        return last < 0 || now < last || now - last > STALE_MS ? 0 : tenths;
    }
}
