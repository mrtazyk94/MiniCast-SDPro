package ua.minicast;

import java.util.Arrays;
import java.util.Random;

/** Host-side test; no permissions, device, network, or frame capture required. */
public final class TestFrames {
    private static int checks;
    private static void check(boolean ok, String what) {
        if (!ok) throw new AssertionError(what);
        ++checks;
    }
    private static int at(byte[] b, int x, int y) {
        int n = 2*(240*y+x);
        return ((b[n]&255)<<8) | (b[n+1]&255);
    }
    private static void pixel(byte[] src, int pos, int color) {
        src[pos] = (byte)(color >>> 16);
        src[pos+1] = (byte)(color >>> 8);
        src[pos+2] = (byte)color;
    }
    public static void main(String[] args) {
        byte[] frame = new byte[ScreenPixels.SIZE];
        check(frame.length == 115200, "RGB565 frame size");
        byte[] padded = new byte[2*32 + 4*4 + 3]; // last alpha and row padding omitted
        Arrays.fill(padded, (byte)0xaa);
        pixel(padded, 32+4, 0xff0000);
        pixel(padded, 32+8, 0x00ff00);
        pixel(padded, 32+12, 0x0000ff);
        pixel(padded, 32+16, 0xffffff);
        pixel(padded, 64+4, 0x000000);
        pixel(padded, 64+8, 0xffffff);
        pixel(padded, 64+12, 0xff0000);
        pixel(padded, 64+16, 0x00ff00);
        check(ScreenPixels.valid(padded.length,32,4,1,1,4,2), "padded RGBA plane");
        ScreenPixels.convert(padded,32,4,1,1,4,2,false,frame);
        check(at(frame,1,59)==0 && at(frame,239,180)==0, "fit black bars");
        check(at(frame,0,60)==0xf800 && at(frame,60,60)==0x07e0 && at(frame,120,119)==0x001f, "RGB high byte first");
        check(at(frame,239,60)==65535 && at(frame,239,179)==0x07e0, "rightmost pixel without padding");
        ScreenPixels.convert(padded,32,4,1,1,4,2,true,frame);
        check(at(frame,0,0)==0x07e0 && at(frame,239,0)==0x001f, "landscape square crop");
        check(at(frame,0,239)==65535 && at(frame,239,239)==0xf800, "bottom square crop");
        byte[] portrait = new byte[24];
        for (int i=0;i<8;i++) pixel(portrait,3*i, i<2 ? 0x0000ff : i<4 ? 0xff0000 : i<6 ? 0x00ff00 : 0xffffff);
        ScreenPixels.convert(portrait,6,3,0,0,2,4,false,frame);
        check(at(frame,59,0)==0 && at(frame,60,0)==0x001f && at(frame,179,239)==65535 && at(frame,180,239)==0, "portrait bars");
        ScreenPixels.convert(portrait,6,3,0,0,2,4,true,frame);
        check(at(frame,0,0)==0xf800 && at(frame,239,239)==0x07e0, "portrait crop");
        check(!ScreenPixels.blank(frame), "ordinary image");
        check(!ScreenPixels.valid(padded.length-1,32,4,1,1,4,2), "short plane");
        check(!ScreenPixels.valid(99,16,4,1,1,4,2), "overlapping row");
        check(!ScreenPixels.valid(99,32,2,1,1,4,2), "short pixel stride");
        check(!ScreenPixels.valid(99,32,4,-1,1,4,2), "negative crop");
        check(!ScreenPixels.valid(99,32,4,Integer.MAX_VALUE,1,4,2), "offset overflow");
        check(!ScreenPixels.valid(99,32,4,1,Integer.MAX_VALUE,4,2), "row overflow");
        check(!ScreenPixels.valid(99,32,4,1,1,0,2), "empty crop");
        int[] card = new int[240*240];
        ScreenPixels.packArgb(card,frame);
        check(ScreenPixels.blank(frame), "solid black");
        Arrays.fill(card,0xff080808);
        Arrays.fill(card,0,240*20,0xffffffff);
        Arrays.fill(card,240*219,240*240,0xff00ffff);
        ScreenPixels.packArgb(card,frame);
        check(ScreenPixels.blank(frame), "near-black centre with bright system bars");
        Arrays.fill(card,240*120+80,240*120+200,0xff41f6bd);
        ScreenPixels.packArgb(card,frame);
        check(!ScreenPixels.blank(frame), "small text still visible");
        Random random = new Random(37);
        for (int i=0;i<card.length;i++) card[i]=random.nextInt();
        ScreenPixels.packArgb(card,frame);
        for (int i=0;i<card.length;i++) {
            int color=card[i];
            int expected=((color >>> 19) & 31)*2048 + ((color >>> 10)&63)*32 + ((color >>> 3)&31);
            check(at(frame,i%240,i/240)==expected,"ARGB card conversion");
        }
        System.out.println("PASS " + checks + " frame checks");
    }
}
