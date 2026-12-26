using System;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Collections.Generic;

// Personal pairing is optional. No PINs or house network passwords in the distribution.
internal static class LocalPair
{
    public sealed class Data
    {
        public string ap {get;set;}
        public string pass {get;set;}
        public string pin {get;set;}
        public string lanPin {get;set;}
        public string address {get;set;}
    }
    public static Data Read()
    {
        try {
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MyClock.dat");
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > 8192) return null;
            var plain = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
            try {
                var d = new JavaScriptSerializer().Deserialize<Data>(Encoding.UTF8.GetString(plain));
                if(d == null || !Regex.IsMatch(d.ap, @"\AMiniCast-[A-F0-9]{6}\z") ||
                   !ValidApPassword(d.pass) || !Live.PrivateAddress(d.address) ||
                   !ValidLegacyCode(d.pin) || !ValidLegacyCode(d.lanPin)) return null;
                return d;
            } finally { Array.Clear(plain,0,plain.Length); }
        } catch { return null; }
    }

    static bool ValidLegacyCode(string value)
    {
        return string.IsNullOrEmpty(value) || Regex.IsMatch(value, @"\A[0-9]{8}\z");
    }

    internal static bool ValidApPassword(string pass)
    {
        return pass != null && Regex.IsMatch(pass, @"\A(?:[A-Z2-9]{12}|[0-9]{8})\z");
    }
    static bool UnitName(string unit)
    {
        return unit != null && Regex.IsMatch(unit, @"\AMiniCast-[A-F0-9]{6}\z");
    }

    internal static string Unit(string json)
    {
        var obj = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json);
        object id;
        string unit = obj != null && obj.TryGetValue("unit", out id) ? id as string : null;
        return UnitName(unit) ? unit : null;
    }

    public static bool Matches(string json, string unit) { return UnitName(unit) && Unit(json) == unit; }

    internal sealed class Endpoint
    {
        public readonly string Host;
        public readonly IPAddress Local;
        public Endpoint(string host, IPAddress local) { Host = host; Local = local; }
    }

    internal static readonly byte[] Query = Encoding.ASCII.GetBytes("MINICAST/1 FIND");
    const int Port = 4217;

    internal static IPAddress Broadcast(IPAddress local, IPAddress mask)
    {
        if (local == null || mask == null || !Live.PrivateAddress(local.ToString()) ||
            mask.AddressFamily != AddressFamily.InterNetwork) return null;
        var a = local.GetAddressBytes(); var m = mask.GetAddressBytes();
        var network = new byte[4]; var broad = new byte[4];
        int bits = 0;
        bool end = false;
        for (int i = 0; i < 4; ++i) {
            for (int bit = 128; bit != 0; bit >>= 1) {
                if ((m[i] & bit) == 0) end = true;
                else if (end) return null;
                else ++bits;
            }
            network[i] = (byte)(a[i] & m[i]);
            broad[i] = (byte)(a[i] | (255 - m[i]));
        }
        IPAddress first = new IPAddress(network), last = new IPAddress(broad);
        return bits >= 8 && bits <= 30 && !first.Equals(local) && !last.Equals(local) &&
            Live.PrivateAddress(first.ToString()) && Live.PrivateAddress(last.ToString()) ? last : null;
    }

    internal static bool MatchReply(byte[] packet, IPEndPoint peer, IPAddress local, IPAddress mask, string expected)
    {
        if (peer == null || packet == null || !UnitName(expected) || peer.Port != Port ||
            packet.Length != 31 || Encoding.ASCII.GetString(packet) != "MINICAST/1 HERE " + expected) return false;
        var broadcast = Broadcast(local, mask);
        return broadcast != null && !local.Equals(peer.Address) && broadcast.Equals(Broadcast(peer.Address, mask));
    }

    // One directed broadcast per physical LAN (no subnet enumeration). No secrets on UDP.
    internal static List<Endpoint> Discover(string unit, CancellationToken cancel)
    {
        if (!UnitName(unit)) return new List<Endpoint>();
        return DiscoverCore(unit,cancel);
    }

    // Explicit setup search. Candidates must be chosen and verified over HTTP separately.
    internal static List<Endpoint> FindCandidates(CancellationToken cancel)
    {
        return DiscoverCore(null,cancel);
    }

    static List<Endpoint> DiscoverCore(string unit, CancellationToken cancel)
    {
        var results = new List<Endpoint>();
        var visited = new HashSet<string>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()) {
            cancel.ThrowIfCancellationRequested();
            if (nic.OperationalStatus != OperationalStatus.Up ||
                (nic.NetworkInterfaceType != NetworkInterfaceType.Wireless80211 &&
                 nic.NetworkInterfaceType != NetworkInterfaceType.Ethernet) ||
                nic.GetPhysicalAddress().GetAddressBytes().Length != 6 ||
                Regex.IsMatch(nic.Description, "Virtual|VPN|Tunnel|Bluetooth|TAP-|RNDIS|Remote NDIS|Hyper-V|VMware|Loopback|Wi-Fi Direct",
                              RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) continue;
            IPInterfaceProperties props;
            try { props = nic.GetIPProperties(); } catch (NetworkInformationException) { continue; }
            foreach (var u in props.UnicastAddresses) {
                if (u.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                var local = u.Address; var mask = u.IPv4Mask; var broadcast = Broadcast(local, mask);
                if (broadcast == null || !visited.Add(nic.Id + "/" + broadcast)) continue;
                if (visited.Count > 4) return results;
                cancel.ThrowIfCancellationRequested();
                try {
                    using (var client = new UdpClient(new IPEndPoint(local, 0))) {
                        client.EnableBroadcast = true;
                        client.Ttl = 1;
                        client.Client.ReceiveTimeout = 100;
                        client.Send(Query, Query.Length, new IPEndPoint(broadcast, Port));
                        var elapsed = Stopwatch.StartNew();
                        int count = 0;
                        while (elapsed.ElapsedMilliseconds < 750 && count < 16) {
                            cancel.ThrowIfCancellationRequested();
                            if (!client.Client.Poll(50000, SelectMode.SelectRead)) continue;
                            IPEndPoint from = null;
                            var reply = client.Receive(ref from);
                            ++count;
                            string candidate=unit;
                            if(candidate==null && reply.Length==31) candidate=Encoding.ASCII.GetString(reply,16,15);
                            if (MatchReply(reply, from, local, mask, candidate)) {
                                string host=from.Address.ToString();
                                if (!results.Exists(e=>e.Host==host)) results.Add(new Endpoint(host, local));
                                if(unit!=null || results.Count>=10) break;
                            }
                        }
                    }
                } catch (SocketException) {} // Interface disappeared, or local firewall policy.
            }
        }
        return results;
    }

    public static void ShowPair(IWin32Window owner, Data data, string address, bool publicClock)
    {
        if (data == null) return;
        string lan = address != "192.168.4.1" && Live.PrivateAddress(address)
            ? UiLang.T("Панель у локальній мережі\nhttp://") + address + "/\n\n" : "";
        string text = lan + UiLang.T("Пряме підключення до годинника\nWi-Fi     ")+data.ap+
            UiLang.T("\nПароль Wi-Fi     ")+data.pass+UiLang.T("\nПанель     http://192.168.4.1/");
        if (!publicClock && !String.IsNullOrEmpty(data.pin) && !String.IsNullOrEmpty(data.lanPin))
            text += UiLang.T("\n\nЛише для прошивок до 0.3.1\nPIN у мережі роутера     ")+data.lanPin+
                    UiLang.T("\nPIN прямої мережі     ")+data.pin;
        text += UiLang.T("\n\nКористуйтеся лише довіреною мережею.");
        MessageBox.Show(owner, text, UiLang.T("MiniCast Live 0.11.0   •   Підключення"), MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }
}
