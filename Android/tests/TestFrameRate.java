package ua.minicast;

import java.util.Arrays;

/** Deterministic delivery timing, independent of any clock or network. */
public final class TestFrameRate {
    private static int checks;
    private static void check(boolean ok) {
        if (!ok) throw new AssertionError("Rate test " + checks);
        checks++;
    }

    public static void main(String[] args) {
        check(Arrays.equals(FrameRate.labels(), new String[]{"1","2","4","8","12"}));
        check(FrameRate.DEFAULT == 2);
        int[] caps = {1,2,4,8,12}, intervals = {1000,500,250,125,84};
        for (int i = 0; i < caps.length; i++) {
            check(FrameRate.capAt(i) == caps[i]);
            check(FrameRate.indexOf(caps[i]) == i);
            check(FrameRate.intervalMs(caps[i]) == intervals[i]);
            check(intervals[i] * caps[i] >= 1000);
        }
        for (int value : new int[]{-1,0,3,10,13,100,Integer.MAX_VALUE}) {
            check(FrameRate.capAt(FrameRate.indexOf(value)) == 2);
            check(FrameRate.intervalMs(value) == 500);
        }
        check(FrameRate.capAt(-1) == 2 && FrameRate.capAt(5) == 2);

        FrameRate rate = new FrameRate();
        check(rate.tenths(0) == 0);
        for (int n = 0; n < 16; n++) rate.delivered(n * 125L);
        check(rate.tenths(1999) == 0);
        rate.delivered(2000);
        check(rate.tenths(2000) == 80);
        // Five slow responses with registration overhead in the same 2 s.
        for (int n = 1; n <= 5; n++) rate.delivered(2000 + n * 400L);
        check(rate.tenths(4000) == 25);
        check(rate.tenths(7001) == 0);
        rate.delivered(8000);
        check(rate.tenths(8000) == 0);
        rate.delivered(9000);
        rate.delivered(10000);
        check(rate.tenths(10000) == 10);
        rate.reset();
        check(rate.tenths(10000) == 0);
        for (int n = 0; n < 25; n++) rate.delivered(10000 + n * 84L);
        check(rate.tenths(12016) == 119);
        rate.delivered(0);
        check(rate.tenths(0) == 0);
        System.out.println("PASS " + checks + " frame rate checks");
    }
}
