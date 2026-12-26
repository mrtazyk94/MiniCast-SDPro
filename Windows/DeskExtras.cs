using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

// Optional readings for MiniCast Live. One sampler serves the sender and editor.
// The UI never waits for the filesystem or network interface counters.
internal static class DeskExtras
{
    static readonly object Gate = new object();
    static bool started;
    static ulong requested, networkAt, systemAt;
    static double? incoming, outgoing, battery, free, total;

    [DllImport("kernel32.dll")]
    static extern ulong GetTickCount64();

    [StructLayout(LayoutKind.Sequential)]
    struct Power
    {
        public byte Line, Flags, Percent, Saver;
        public uint Life, FullLife;
    }

    [DllImport("kernel32.dll")]
    static extern bool GetSystemPowerStatus(out Power power);

    // Windows MIB_IF_ROW2 from netioapi.h. Skip the two WCHAR[257] buffers and
    // two physical address buffers without decoding names or collecting MACs.
    [StructLayout(LayoutKind.Sequential, Size = 1028)] struct Names { }
    [StructLayout(LayoutKind.Sequential, Size = 64)] struct Addresses { }
    [StructLayout(LayoutKind.Sequential)]
    struct Row
    {
        public ulong Luid;
        public uint Index;
        public Guid Id;
        public Names Labels;
        public uint AddressLength;
        public Addresses AddressBytes;
        public uint Mtu, Type, Tunnel, Medium, PhysicalMedium, Access, Direction;
        public byte Flags;
        public uint Status, Admin, MediaState;
        public Guid Network;
        public uint Connection;
        public ulong TxSpeed, RxSpeed;
        public ulong Received, InUnicast, InOther, InDiscard, InErrors, InUnknown;
        public ulong InUnicastBytes, InMulticastBytes, InBroadcastBytes;
        public ulong Sent, OutUnicast, OutOther, OutDiscard, OutErrors;
        public ulong OutUnicastBytes, OutMulticastBytes, OutBroadcastBytes, Queue;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Table { public uint Count; public Row First; }

    [DllImport("iphlpapi.dll")]
    static extern uint GetIfTable2(out IntPtr table);
    [DllImport("iphlpapi.dll")]
    static extern void FreeMibTable(IntPtr table);

    internal struct Counts
    {
        public ulong Received, Sent;
        public Counts(ulong received, ulong sent) { Received = received; Sent = sent; }
    }

    internal static bool Physical(uint type, byte flags, uint status, uint media)
    {
        // Ethernet / IEEE 802.11, hardware interface, no NDIS filters or
        // endpoint interfaces, operating and not disconnected.
        return (type == 6 || type == 71) && (flags & 0xF3) == 1 &&
               status == 1 && media != 2;
    }

    static Dictionary<ulong, Counts> Counters()
    {
        var result = new Dictionary<ulong, Counts>();
        int stride = Marshal.SizeOf(typeof(Row));
        int first = Marshal.OffsetOf(typeof(Table), "First").ToInt32();
        if (stride != 1352 || first != 8) return result;
        IntPtr table;
        if (GetIfTable2(out table) != 0 || table == IntPtr.Zero) return result;
        try
        {
            int count = Marshal.ReadInt32(table);
            if (count < 0 || count > 65536) return result;
            for (int i = 0; i < count; i++)
            {
                var row = (Row)Marshal.PtrToStructure(IntPtr.Add(table, first + i * stride), typeof(Row));
                if (Physical(row.Type, row.Flags, row.Status, row.MediaState))
                    result[row.Luid] = new Counts(row.Received, row.Sent);
            }
        }
        finally { FreeMibTable(table); }
        return result;
    }

    // A new adapter or a reset counter needs a fresh baseline. Never present
    // an accumulated lifetime total as current traffic after sleep or a switch.
    internal static void Rates(Dictionary<ulong, Counts> before, Dictionary<ulong, Counts> after,
                              ulong elapsed, out double? down, out double? up)
    {
        down = up = null;
        if (before == null || elapsed < 250 || elapsed > 3500) return;
        double scale = 1000.0 / (elapsed * 1024.0);
        foreach (var pair in after)
        {
            Counts old;
            if (!before.TryGetValue(pair.Key, out old)) continue;
            var now = pair.Value;
            if (now.Received < old.Received || now.Sent < old.Sent) continue;
            down = (down ?? 0.0) + (now.Received - old.Received) * scale;
            up = (up ?? 0.0) + (now.Sent - old.Sent) * scale;
        }
    }

    static void ReadSystem()
    {
        double? percent = null, available = null, size = null;
        try
        {
            Power p;
            if (GetSystemPowerStatus(out p) && (p.Flags & 128) == 0 && p.Percent <= 100)
                percent = p.Percent;
        }
        catch (Exception) { }
        try
        {
            var disk = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
            long capacity = disk.TotalSize, remaining = disk.AvailableFreeSpace;
            if (capacity > 0 && remaining >= 0 && remaining <= capacity)
            {
                available = remaining / 1073741824.0;
                size = capacity / 1073741824.0;
            }
        }
        catch (Exception) { }
        lock (Gate)
        {
            battery = percent; free = available; total = size;
            systemAt = GetTickCount64();
        }
    }

    static void Worker()
    {
        Dictionary<ulong, Counts> previous = null;
        ulong last = 0;
        while (true)
        {
            bool active;
            lock (Gate) active = GetTickCount64() - requested < 6000;
            if (!active) { previous = null; Thread.Sleep(500); continue; }
            Dictionary<ulong, Counts> current;
            try { current = Counters(); }
            catch (Exception) { current = new Dictionary<ulong, Counts>(); }
            ulong now = GetTickCount64();
            double? down, up;
            Rates(previous, current, now - last, out down, out up);
            previous = current;
            last = now;
            lock (Gate)
            {
                incoming = down; outgoing = up;
                networkAt = now;
            }
            if (systemAt == 0 || now - systemAt >= 10000) ReadSystem();
            Thread.Sleep(1000);
        }
    }

    public static void Sample(Dictionary<string, object> values)
    {
        lock (Gate)
        {
            ulong now = requested = GetTickCount64();
            if (!started)
            {
                new Thread(Worker) { IsBackground = true, Name = "MiniCast system" }.Start();
                started = true;
            }
            bool systemFresh = now - systemAt < 20000;
            bool networkFresh = now - networkAt < 3500;
            values["uptime"] = (double)(now / 60000);
            values["battery"] = systemFresh ? battery : null;
            values["diskFree"] = systemFresh ? free : null;
            values["diskTotal"] = systemFresh ? total : null;
            values["netIn"] = networkFresh ? incoming : null;
            values["netOut"] = networkFresh ? outgoing : null;
        }
    }
}
