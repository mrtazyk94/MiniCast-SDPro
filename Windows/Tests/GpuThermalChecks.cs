using System;
using System.Runtime.InteropServices;
using System.Threading;

internal static class GpuThermalChecks
{
    static int checks;
    static void Check(bool ok) { if (!ok) throw new Exception("GPU check " + checks); checks++; }

    static void Main()
    {
        Check(Marshal.SizeOf(typeof(GpuThermal.Adapter)) == 20);
        Check(Marshal.SizeOf(typeof(GpuThermal.Enumeration)) == 2*IntPtr.Size);
        Check(Marshal.SizeOf(typeof(GpuThermal.Query)) == (IntPtr.Size==8 ? 24 : 16));
        Check(Marshal.OffsetOf(typeof(GpuThermal.Query), "Data").ToInt32() == 8);
        Check(Marshal.SizeOf(typeof(GpuThermal.Performance)) == 64);
        Check(Marshal.OffsetOf(typeof(GpuThermal.Performance), "Temperature").ToInt32() == 56);
        Check(GpuThermal.ToCelsius(0)==null && GpuThermal.ToCelsius(uint.MaxValue)==null);
        Check(GpuThermal.ToCelsius(9)==null && GpuThermal.ToCelsius(1301)==null);
        Check(GpuThermal.ToCelsius(10)==1 && GpuThermal.ToCelsius(1300)==130);
        Check(GpuThermal.ToCelsius(617)==61.7);
        var off = new GpuThermal.Performance();
        var on = new GpuThermal.Performance { PowerStateOverride=1 };
        Check(GpuThermal.Rank(4,on)<0);
        Check(GpuThermal.Rank(16,on)>GpuThermal.Rank(32,on));
        Check(GpuThermal.Rank(32,on)>GpuThermal.Rank(16,off));
        for (int i=0; i<3; ++i)
        {
            if(i>0) Thread.Sleep(700);
            var temperature = GpuThermal.ReadCelsius();
            Check(!temperature.HasValue || (temperature>=1 && temperature<=130));
            Console.WriteLine("WDDM GPU: "+(temperature.HasValue ? temperature.Value.ToString("0.0")+" C" : "unavailable"));
        }
        Console.WriteLine("PASS {0} GPU checks / {1} bit", checks, IntPtr.Size*8);
    }
}
