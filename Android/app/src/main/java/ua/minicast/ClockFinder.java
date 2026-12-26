package ua.minicast;

import android.content.Context;
import android.net.ConnectivityManager;
import android.net.LinkAddress;
import android.net.LinkProperties;
import android.net.Network;
import android.net.NetworkCapabilities;
import java.io.IOException;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.SocketTimeoutException;
import java.net.UnknownHostException;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Set;

/** Worker-thread discovery only. A reply is a candidate, not permission to send frames. */
final class ClockFinder {
    private static final int PORT = 4217, LIMIT = 8;
    private static final byte[] QUERY = "MINICAST/1 FIND".getBytes(StandardCharsets.US_ASCII);
    private static final byte[] PREFIX = "MINICAST/1 HERE MiniCast-".getBytes(StandardCharsets.US_ASCII);
    private static final int SIZE = PREFIX.length + 6;
    private ClockFinder() {}

    static List<String> find(Context context) {
        Set<String> found = new LinkedHashSet<>();
        long deadline = System.nanoTime() + 1900000000L;
        try {
            ConnectivityManager cm = context.getSystemService(ConnectivityManager.class);
            Network active = cm.getActiveNetwork();
            Network chosen = null;
            LinkAddress address = null;
            for (Network n : cm.getAllNetworks()) {
                if (chosen != null && !n.equals(active)) continue;
                NetworkCapabilities caps = cm.getNetworkCapabilities(n);
                if (caps == null || !caps.hasTransport(NetworkCapabilities.TRANSPORT_WIFI)
                        || caps.hasTransport(NetworkCapabilities.TRANSPORT_VPN)) continue;
                LinkProperties props = cm.getLinkProperties(n);
                if (props == null) continue;
                for (LinkAddress a : props.getLinkAddresses()) {
                    if (broadcast(a.getAddress(), a.getPrefixLength()) == null) continue;
                    chosen = n;
                    address = a;
                    break;
                }
            }
            if (chosen != null) query(chosen, address, deadline, found);
        } catch (IOException | RuntimeException ignored) {
            // Wi-Fi may have disconnected or the OS may deny local networking.
        }
        return new ArrayList<>(found);
    }

    private static void query(Network wifi, LinkAddress link, long deadline, Set<String> found)
            throws IOException {
        InetAddress local = link.getAddress();
        int bits = link.getPrefixLength();
        InetAddress dest = broadcast(local, bits);
        if (dest == null) return;
        try (DatagramSocket socket = new DatagramSocket(new InetSocketAddress(local, 0))) {
            wifi.bindSocket(socket);
            socket.setBroadcast(true);
            DatagramPacket request = new DatagramPacket(QUERY, QUERY.length, dest, PORT);
            // One surplus byte ensures an oversized packet cannot be truncated to a match.
            byte[] buf = new byte[SIZE + 1];
            DatagramPacket response = new DatagramPacket(buf, buf.length);
            for (int attempt = 0; attempt < 2; attempt++) {
                if (deadline - System.nanoTime() <= 0 || Thread.currentThread().isInterrupted()) break;
                socket.send(request);
                long until = System.nanoTime() + 880000000L;
                for (int i = 0; i < 48; i++) {
                    long now = System.nanoTime();
                    long wait = Math.min(deadline - now, until - now);
                    if (wait <= 0 || Thread.currentThread().isInterrupted()) break;
                    socket.setSoTimeout((int)((wait + 999999) / 1000000));
                    response.setLength(buf.length);
                    try { socket.receive(response); }
                    catch (SocketTimeoutException end) { break; }
                    if (accept(response, local, bits)) found.add(response.getAddress().getHostAddress());
                    if (found.size() >= LIMIT) return;
                }
            }
        }
    }

    private static int ip(InetAddress a) {
        byte[] b = a.getAddress();
        return (b[0] << 24) | ((b[1] & 255) << 16) | ((b[2] & 255) << 8) | (b[3] & 255);
    }

    static InetAddress broadcast(InetAddress local, int bits) {
        if (!(local instanceof Inet4Address) || !local.isSiteLocalAddress()
                || bits < 8 || bits > 30) return null;
        int value = ip(local);
        int octet = value >>> 24;
        // The entire prefix must fit in one of the three private IPv4 blocks.
        if (bits < (octet == 10 ? 8 : octet == 172 ? 12 : 16)) return null;
        int hostMask = -1 >>> bits;
        int first = value & ~hostMask, last = value | hostMask;
        if (value == first || value == last) return null;
        try {
            InetAddress dest = InetAddress.getByAddress(new byte[] {
                    (byte)(last >>> 24), (byte)(last >>> 16), (byte)(last >>> 8), (byte)last });
            return dest.isSiteLocalAddress() ? dest : null;
        } catch (UnknownHostException impossible) { return null; }
    }

    static boolean accept(DatagramPacket p, InetAddress local, int bits) {
        if (p == null || p.getPort() != PORT || p.getLength() != SIZE) return false;
        InetAddress peer = p.getAddress();
        InetAddress dest = broadcast(local, bits);
        if (dest == null || local.equals(peer) || !dest.equals(broadcast(peer, bits))) return false;
        int start = p.getOffset();
        byte[] b = p.getData();
        for (int i = 0; i < PREFIX.length; i++) if (b[start + i] != PREFIX[i]) return false;
        for (int i = PREFIX.length; i < SIZE; i++) {
            byte c = b[start + i];
            if (!(c >= '0' && c <= '9' || c >= 'A' && c <= 'F')) return false;
        }
        return true;
    }
}
