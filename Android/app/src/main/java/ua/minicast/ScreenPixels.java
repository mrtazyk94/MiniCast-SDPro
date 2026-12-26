package ua.minicast;

import java.util.Arrays;

/** CPU-side packing for the ST7789. No Android classes needed for tests. */
final class ScreenPixels {
    static final int SIDE = 240;
    static final int SIZE = SIDE * SIDE * 2;
    private ScreenPixels() {}

    static boolean valid(int length, int row, int step, int left, int top, int w, int h) {
        if (step < 3 || row < 3 || left < 0 || top < 0 || w < 1 || h < 1 ||
                w > 4096 || h > 4096 || length > 4194304) return false;
        long last = ((long) left + w - 1) * step + 3;
        return last <= row && ((long) top + h - 1) * row + last <= length;
    }

    // Row stride includes inter-row padding. Last row need not include it.
    static void convert(byte[] src, int row, int step, int left, int top, int w, int h,
                        boolean crop, byte[] dst) {
        if (dst.length != SIZE || !valid(src.length, row, step, left, top, w, h))
            throw new IllegalArgumentException("Invalid frame");
        int side = crop ? Math.min(w, h) : Math.max(w, h);
        int dx = Math.max(0, (side - w) / 2), dy = Math.max(0, (side - h) / 2);
        left += Math.max(0, (w - side) / 2);
        top += Math.max(0, (h - side) / 2);
        if (!crop && w != h) Arrays.fill(dst, (byte) 0);
        for (int y = 0; y < SIDE; y++) {
            int sy = ((2 * y + 1) * side) / (2 * SIDE) - dy;
            if (sy < 0 || sy >= h) continue;
            int start = (top + sy) * row + left * step;
            for (int x = 0; x < SIDE; x++) {
                int sx = ((2 * x + 1) * side) / (2 * SIDE) - dx;
                if (sx < 0 || sx >= w) continue;
                int in = start + sx * step, out = 2 * (y * SIDE + x);
                int green = src[in + 1] & 255;
                dst[out] = (byte) ((src[in] & 0xf8) | (green >>> 5));
                dst[out + 1] = (byte) (((green & 0x1c) << 3) | ((src[in + 2] & 255) >>> 3));
            }
        }
    }

    static void packArgb(int[] argb, byte[] dst) {
        if (argb.length != SIDE * SIDE || dst.length != SIZE) throw new IllegalArgumentException();
        for (int i = 0; i < argb.length; i++) {
            int c = argb[i];
            dst[2*i] = (byte) (((c >>> 16) & 248) | ((c >>> 13) & 7));
            dst[2*i+1] = (byte) (((c >>> 5) & 224) | ((c >>> 3) & 31));
        }
    }

    // Android may leave only status/navigation strips around a protected window.
    // Test the centre, ignoring letterbox bars and a handful of stray pixels.
    static boolean blank(byte[] frame) {
        if (frame.length != SIZE) throw new IllegalArgumentException();
        int detail = 0;
        for (int y = 32; y < SIDE - 32; y++) {
            for (int x = 32; x < SIDE - 32; x++) {
                int at = (y * SIDE + x) * 2;
                int c = ((frame[at] & 255) << 8) | (frame[at+1] & 255);
                if (((c >>> 11) > 1 || (c & 31) > 1 || ((c >>> 5) & 63) > 2) &&
                        ++detail >= 12) return false;
            }
        }
        return true;
    }
}
