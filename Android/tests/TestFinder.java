package ua.minicast;

import java.net.DatagramPacket;
import java.net.InetAddress;
import java.nio.charset.StandardCharsets;

/** Pure packet tests, no sockets or live Android device needed. */
public final class TestFinder {
    private static final String GOOD = "MINICAST/1 HERE MiniCast-09ACFE";
    private static int checks;

    private static InetAddress ip(int a, int b, int c, int d) throws Exception {
        return InetAddress.getByAddress(new byte[] { (byte)a, (byte)b, (byte)c, (byte)d });
    }

    private static DatagramPacket packet(String s, InetAddress peer, int port) {
        byte[] data = ("  " + s + "  ").getBytes(StandardCharsets.US_ASCII);
        return new DatagramPacket(data, 2, data.length - 4, peer, port);
    }

    private static void check(boolean value) {
        if (!value) throw new AssertionError("Discovery check " + checks);
        checks++;
    }

    public static void main(String[] args) throws Exception {
        InetAddress local = ip(192,168,31,33), peer = ip(192,168,31,150);
        check(ClockFinder.broadcast(local, 24).equals(ip(192,168,31,255)));
        check(ClockFinder.broadcast(local, 27).equals(ip(192,168,31,63)));
        check(ClockFinder.broadcast(ip(10,1,2,3), 8).equals(ip(10,255,255,255)));
        check(ClockFinder.broadcast(ip(172,21,4,35), 12).equals(ip(172,31,255,255)));
        check(ClockFinder.broadcast(ip(172,21,4,35), 11) == null);
        check(ClockFinder.broadcast(local, 15) == null);
        for (int bits : new int[] {-1,0,7,31,32,45}) check(ClockFinder.broadcast(local,bits) == null);
        check(ClockFinder.accept(packet(GOOD,peer,4217),local,24));
        check(!ClockFinder.accept(packet(GOOD,peer,4217),local,25));
        check(ClockFinder.accept(packet(GOOD,ip(192,168,30,100),4217),local,23));
        check(!ClockFinder.accept(packet(GOOD,peer,4218),local,24));
        check(!ClockFinder.accept(packet(GOOD,peer,4217),null,24));
        for (InetAddress h : new InetAddress[] {local,ip(192,168,30,150),ip(192,168,31,0),
                ip(192,168,31,255),ip(10,1,2,3),ip(1,2,3,4),ip(127,0,0,1),
                InetAddress.getByAddress(new byte[16])}) {
            check(!ClockFinder.accept(packet(GOOD,h,4217),local,24));
        }
        for (String s : new String[] { "",GOOD+"x",GOOD+"\0",GOOD.substring(1),
                GOOD.replace('F','f'),GOOD.replace('C','G'),GOOD.replace('9',' '),
                GOOD.replace("MiniCast","miniCast"),GOOD.replace("/1","/2") }) {
            check(!ClockFinder.accept(packet(s,peer,4217),local,24));
        }
        System.out.println("PASS " + checks + " offline discovery checks");
    }
}
