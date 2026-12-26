package ua.minicast;

import android.content.Context;
import android.net.ConnectivityManager;
import android.net.InetAddresses;
import android.net.LinkProperties;
import android.net.Network;
import android.net.NetworkCapabilities;
import android.net.RouteInfo;
import java.io.IOException;
import java.net.HttpURLConnection;
import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.Proxy;
import java.net.URL;

/** Only HTTP to a user-specified private IPv4 clock via a Wi-Fi network.
 * No DNS, proxies, redirects, cellular fallback, network scans or process binding. */
final class LocalLink {
    private LocalLink() {}
    static HttpURLConnection open(Context context, URL url) throws IOException {
        if (!"http".equals(url.getProtocol()) || url.getUserInfo() != null ||
            (url.getPort() != -1 && url.getPort() != 80) ||
            !InetAddresses.isNumericAddress(url.getHost()) ||
            !("/api/info".equals(url.getFile()) || "/api/frame".equals(url.getFile()) ||
              "/api/source".equals(url.getFile()) || "/api/select".equals(url.getFile()) ||
              "/api/leave".equals(url.getFile()))) {
            throw new IOException(Lang.text("Невідома адреса дисплея", "Unknown display address"));
        }
        InetAddress target = InetAddresses.parseNumericAddress(url.getHost());
        if (!(target instanceof Inet4Address) || !target.isSiteLocalAddress()) {
            throw new IOException(Lang.text("Потрібна адреса в локальній мережі", "A local network address is required"));
        }
        return connect(route(context,target,false),url);
    }
    // Settings hold this exact Wi-Fi Network for the session. Never fall back to
    // a default route or another network for an AP provisioning command.
    static Network localNetwork(Context context, String address) throws IOException {
        if (!MainActivity.privateIp(address)) throw new IOException();
        return route(context,InetAddresses.parseNumericAddress(address),true);
    }
    private static Network route(Context context, InetAddress target, boolean direct) throws IOException {
        ConnectivityManager cm = context.getSystemService(ConnectivityManager.class);
        Network wifi = null;
        for (Network n : cm.getAllNetworks()) {
            NetworkCapabilities caps = cm.getNetworkCapabilities(n);
            if (caps == null || !caps.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) ||
                caps.hasTransport(NetworkCapabilities.TRANSPORT_VPN)) continue;
            if (wifi == null || n.equals(cm.getActiveNetwork())) wifi = n;
            LinkProperties props = cm.getLinkProperties(n);
            if (props == null) continue;
            for (RouteInfo route : props.getRoutes()) {
                if (!route.isDefaultRoute() && route.matches(target) && (!direct || !route.hasGateway())) return n;
            }
        }
        if (wifi == null || direct) throw new IOException(Lang.text("Під’єднайтеся до Wi-Fi дисплея", "Connect to the display’s Wi-Fi"));
        return wifi;
    }
    private static HttpURLConnection connect(Network n, URL url) throws IOException {
        HttpURLConnection c = (HttpURLConnection)n.openConnection(url, Proxy.NO_PROXY);
        c.setInstanceFollowRedirects(false);
        c.setUseCaches(false);
        return c;
    }
}
