using System;
using System.Runtime.InteropServices;

// Read-only WDDM telemetry. Values and alignment follow Microsoft's d3dkmthk.h.
// https://learn.microsoft.com/windows-hardware/drivers/ddi/d3dkmthk/ns-d3dkmthk-_d3dkmt_adapter_perfdata
internal static class GpuThermal
{
    const uint AdapterType = 15, PhysicalAdapterCount = 30, AdapterPerfData = 62;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Adapter
    {
        internal uint Handle, LuidLow, LuidHigh, SourceCount, PreciseRegions;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Enumeration
    {
        internal uint Count;
        internal IntPtr Adapters;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Query
    {
        internal uint Handle, Type;
        internal IntPtr Data;
        internal uint Bytes;
    }

    // D3DKMT_ADAPTER_PERFDATA includes five 64-bit quantities aligned at byte 8.
    [StructLayout(LayoutKind.Explicit, Size = 64)]
    internal struct Performance
    {
        [FieldOffset(0)] internal uint PhysicalIndex;
        [FieldOffset(8)] internal ulong MemoryHz;
        [FieldOffset(52)] internal uint Power;
        [FieldOffset(56)] internal uint Temperature;
        [FieldOffset(60)] internal byte PowerStateOverride;
    }

    [DllImport("gdi32.dll", ExactSpelling = true)]
    static extern int D3DKMTEnumAdapters2(ref Enumeration list);
    [DllImport("gdi32.dll", ExactSpelling = true)]
    static extern int D3DKMTQueryAdapterInfo(ref Query query);
    [DllImport("gdi32.dll", ExactSpelling = true)]
    static extern int D3DKMTCloseAdapter(ref uint handle);

    // Temperature is in tenths of a degree Celsius. Unsupported sensors often
    // return zero or UINT_MAX even when the call itself reports success.
    internal static double? ToCelsius(uint reading)
    {
        return reading >= 10 && reading <= 1300 ? (double?)(reading / 10.0) : null;
    }

    internal static int Rank(uint flags, Performance info)
    {
        if ((flags & 4) != 0) return -1; // software adapter
        bool powered = info.PowerStateOverride == 1 || info.MemoryHz > 0 || info.Power > 0;
        // HybridDiscrete bit, then HybridIntegrated. Unknown hardware is valid.
        int type = (flags & 16) != 0 ? 2 : (flags & 32) != 0 ? 0 : 1;
        return (powered ? 4 : 0) + type;
    }

    static uint ReadUInt(uint handle, uint type, IntPtr buffer, uint fallback)
    {
        Marshal.WriteInt32(buffer, 0);
        var q = new Query { Handle=handle, Type=type, Data=buffer, Bytes=4 };
        return D3DKMTQueryAdapterInfo(ref q)==0 ? unchecked((uint)Marshal.ReadInt32(buffer)) : fallback;
    }

    static double? Find(Adapter[] adapters, int count)
    {
        int best = -1;
        double? result = null;
        var perf = new Performance[1];
        var pin = GCHandle.Alloc(perf, GCHandleType.Pinned);
        try
        {
            IntPtr buffer = pin.AddrOfPinnedObject();
            for (int i=0; i<count; i++)
            {
                uint handle = adapters[i].Handle;
                if (handle == 0) continue;
                uint flags = ReadUInt(handle, AdapterType, buffer, 0);
                if ((flags & 4) != 0) continue;
                uint parts = ReadUInt(handle, PhysicalAdapterCount, buffer, 1);
                if (parts == 0 || parts > 32) parts = 1;
                for (uint part=0; part<parts; part++)
                {
                    perf[0] = new Performance { PhysicalIndex=part };
                    var q = new Query { Handle=handle, Type=AdapterPerfData, Data=buffer, Bytes=64 };
                    if (D3DKMTQueryAdapterInfo(ref q)!=0) continue;
                    var c = ToCelsius(perf[0].Temperature);
                    if (!c.HasValue) continue;
                    int score = Rank(flags, perf[0]);
                    if (score > best || (score == best && c > result))
                    {
                        best = score;
                        result = c;
                    }
                }
            }
        }
        finally { pin.Free(); }
        return result;
    }

    internal static double? ReadCelsius()
    {
        try
        {
            var list = new Enumeration();
            if (D3DKMTEnumAdapters2(ref list)!=0 || list.Count==0 || list.Count>1024)
                return null;
            var adapters = new Adapter[list.Count];
            var pin = GCHandle.Alloc(adapters, GCHandleType.Pinned);
            try
            {
                list.Adapters = pin.AddrOfPinnedObject();
                if (D3DKMTEnumAdapters2(ref list)!=0) return null;
                // Every successful enumeration gives the caller ownership of all
                // returned D3DKMT handles, even when individual queries fail.
                int count = (int)Math.Min(list.Count, (uint)adapters.Length);
                try { return Find(adapters, count); }
                finally
                {
                    for (int i=0; i<count; i++)
                    {
                        uint handle=adapters[i].Handle;
                        if (handle!=0) D3DKMTCloseAdapter(ref handle);
                    }
                }
            }
            finally { pin.Free(); }
        }
        catch (DllNotFoundException) { return null; }
        catch (EntryPointNotFoundException) { return null; }
        catch (System.Security.SecurityException) { return null; }
    }
}
