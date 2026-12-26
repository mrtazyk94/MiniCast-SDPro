using System;
using System.IO.MemoryMappedFiles;

// ALCPU Core Temp SDK, 4-byte alignment, original shared prefix:
// https://www.alcpu.com/CoreTemp/developers.html
// Open the published mapping read-only for each sample. Holding a handle
// between samples would keep a stale object alive after Core Temp exits.
public static class CoreTempReader
{
    const int TjMax = 256 * 4;                  // uiLoad[256] ends here
    const int Cores = TjMax + 128 * 4;          // uiTjMax[128]
    const int Packages = Cores + 4;
    const int Temperatures = Packages + 4;
    const int Fahrenheit = Temperatures + 256 * 4 + 4 * 4 + 100;
    const int Distance = Fahrenheit + 1;

    public static double? ReadCelsius()
    {
        return ReadMapping("CoreTempMappingObjectEx") ?? ReadMapping("CoreTempMappingObject");
    }

    static double? ReadMapping(string name)
    {
        try
        {
            using (var map = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read))
            using (var view = map.CreateViewAccessor(0, Distance + 1, MemoryMappedFileAccess.Read))
                return Decode(view);
        }
        catch (Exception) { return null; } // Not running, no access or incomplete sample.
    }

    internal static double? Decode(MemoryMappedViewAccessor view)
    {
        uint cores = view.ReadUInt32(Cores), cpus = view.ReadUInt32(Packages);
        byte f = view.ReadByte(Fahrenheit), delta = view.ReadByte(Distance);
        if (cores == 0 || cores > 256 || cpus == 0 || cpus > 128 ||
            cores * cpus > 256 || f > 1 || delta > 1) return null;

        double? highest = null;
        for (int cpu = 0; cpu < cpus; cpu++)
        {
            double limit = view.ReadUInt32(TjMax + 4 * cpu);
            if (delta == 1)
            {
                // Some sources retain the hardware TjMax in Celsius even
                // when the displayed temperatures use Fahrenheit.
                if (f == 1 && limit > 150) limit = (limit - 32) * 5 / 9;
                if (limit < 40 || limit > 150) continue;
            }
            for (int core = 0; core < cores; core++)
            {
                double sample = view.ReadSingle(Temperatures + 4 * (cpu * (int)cores + core));
                if (Double.IsNaN(sample) || Double.IsInfinity(sample) || sample < 0) continue;
                // A temperature difference uses the scale only, not the 32 °F origin.
                if (f == 1) sample = (sample - (delta == 1 ? 0 : 32)) * 5 / 9;
                double c = delta == 1 ? limit - sample : sample;
                if (c > 0 && c <= 150 && (!highest.HasValue || c > highest.Value)) highest = c;
            }
        }
        return highest;
    }
}
