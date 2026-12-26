// Windows .NET Framework, C# 5. Add /r:System.Management.dll to csc.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;

internal static class Metrics
{
    static readonly object Gate = new object();
    static readonly Stopwatch Clock = Stopwatch.StartNew();
    static long lastRequest, cpuAt = -1, gpuAt, temperatureAt;
    static long coreAt, ssdAt;
    static double? coreTemp, ssdTemp;
    static ulong oldIdle, oldKernel, oldUser;
    static double? cpu, engineLoad, cpuTemp, gpuTemp, nvidiaLoad;
    static bool workersStarted;

    [DllImport("kernel32.dll")]
    static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus
    {
        public uint Length, Load;
        public ulong Total, Available, TotalPage, AvailablePage, TotalVirtual, AvailableVirtual, Extended;
    }

    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatus memory);

    static string Number(double? value)
    {
        if (!value.HasValue || double.IsInfinity(value.Value) || double.IsNaN(value.Value)) return "null";
        return value.Value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    static void SampleCpu(long now)
    {
        if (cpuAt >= 0 && now - cpuAt < 300) return;
        ulong idle, kernel, user;
        if (!GetSystemTimes(out idle, out kernel, out user)) { cpuAt = -1; cpu = null; return; }
        cpu = null;
        if (cpuAt >= 0 && now - cpuAt < 5000 &&
            idle >= oldIdle && kernel >= oldKernel && user >= oldUser)
        {
            // GetSystemTimes includes idle time in the kernel count.
            ulong total = (kernel - oldKernel) + (user - oldUser);
            ulong inactive = idle - oldIdle;
            if (total > 0 && inactive <= total) cpu = (total - inactive) * 100.0 / total;
        }
        cpuAt = now;
        oldIdle = idle; oldKernel = kernel; oldUser = user;
    }

    public static string Json()
    {
        lock (Gate)
        {
            long now = lastRequest = Clock.ElapsedMilliseconds;
            if (!workersStarted)
            {
                workersStarted = true;
                new Thread(GpuWorker) { IsBackground = true, Name = "MiniCast GPU" }.Start();
                new Thread(SensorWorker) { IsBackground = true, Name = "MiniCast sensors" }.Start();
                new Thread(CoreWorker) { IsBackground = true, Name = "MiniCast Core Temp" }.Start();
                new Thread(SsdWorker) { IsBackground = true, Name = "MiniCast SSD" }.Start();
            }
            SampleCpu(now);
            MemoryStatus mem = new MemoryStatus();
            mem.Length = (uint)Marshal.SizeOf(typeof(MemoryStatus));
            double? ram = null, used = null, total = null;
            if (GlobalMemoryStatusEx(ref mem) && mem.Total > 0 && mem.Total >= mem.Available)
            {
                const double GiB = 1073741824.0;
                total = mem.Total / GiB;
                used = (mem.Total - mem.Available) / GiB;
                ram = 100 * used / total;
            }
            bool fresh = now - temperatureAt < 7000;
            double? processor = now - coreAt < 4000 ? coreTemp : null;
            if (!processor.HasValue && fresh) processor = cpuTemp;
            double? drive = now - ssdAt < 35000 ? ssdTemp : null;
            double? gpu = now - gpuAt < 3500 ? engineLoad : null;
            if (gpu == null && fresh) gpu = nvidiaLoad;
            return "{\"cpu\":" + Number(cpu) + ",\"ram\":" + Number(ram) +
                   ",\"ramUsed\":" + Number(used) + ",\"ramTotal\":" + Number(total) +
                   ",\"gpu\":" + Number(gpu) + ",\"cpuTemp\":" + Number(processor) +
                   ",\"ssdTemp\":" + Number(drive) +
                   ",\"gpuTemp\":" + Number(fresh ? gpuTemp : null) + "}";
        }
    }

    static bool InUse()
    {
        lock (Gate) return Clock.ElapsedMilliseconds - lastRequest < 6000;
    }

    // Sensor queries never run under the frame renderer or HTTP request lock.
    static void CoreWorker()
    {
        while (true)
        {
            if (!InUse()) { Thread.Sleep(500); continue; }
            double? value = null;
            try { value = CoreTempReader.ReadCelsius(); }
            catch (Exception) { }
            lock (Gate) { coreTemp = value; coreAt = Clock.ElapsedMilliseconds; }
            Thread.Sleep(1100);
        }
    }

    static void SsdWorker()
    {
        long next = 0;
        while (true)
        {
            if (InUse() && Clock.ElapsedMilliseconds >= next)
            {
                next = Clock.ElapsedMilliseconds + 15000;
                double? value = null;
                try { value = SsdTempReader.ReadCelsius(); }
                catch (Exception) { }
                lock (Gate) { ssdTemp = value; ssdAt = Clock.ElapsedMilliseconds; }
            }
            Thread.Sleep(500);
        }
    }

    // PDH resolves English counter paths even when Windows has localized names.
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    static extern uint PdhOpenQuery(string source, IntPtr data, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr data, out IntPtr counter);
    [DllImport("pdh.dll")]
    static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format,
                                                  ref uint bytes, out uint count, IntPtr array);
    [DllImport("pdh.dll")]
    static extern uint PdhCloseQuery(IntPtr query);

    [StructLayout(LayoutKind.Sequential)]
    struct CounterValue { public uint Status; public double Value; }
    [StructLayout(LayoutKind.Sequential)]
    struct CounterItem { public IntPtr Name; public CounterValue Data; }

    static double? ReadGpu(IntPtr counter)
    {
        const uint DoubleFormat = 0x200, MoreData = 0x800007d2;
        uint size = 0, count;
        if (PdhGetFormattedCounterArray(counter, DoubleFormat, ref size, out count, IntPtr.Zero) != MoreData
            || size == 0 || size > 8 * 1024 * 1024) return null;
        int stride = Marshal.SizeOf(typeof(CounterItem));
        IntPtr data = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(counter, DoubleFormat, ref size, out count, data) != 0
                    || count > size / stride) return null;
            var engines = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            double? busiest = null;
            for (int i = 0; i < count; i++)
            {
                var item = (CounterItem)Marshal.PtrToStructure(IntPtr.Add(data, i * stride), typeof(CounterItem));
                double v = item.Data.Value;
                if (item.Data.Status > 1 || item.Name == IntPtr.Zero || !(v >= 0 && v <= 100)) continue;
                string name = Marshal.PtrToStringUni(item.Name);
                // Sum PID shares on the same adapter and physical engine. Independent
                // engines can overlap, so report the busiest one, not their sum.
                int start = name.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase);
                int end = name.IndexOf("_engtype_", StringComparison.OrdinalIgnoreCase);
                if (start < 0 || end <= start) continue;
                string key = name.Substring(start, end - start);
                double previous;
                engines.TryGetValue(key, out previous);
                double load = engines[key] = Math.Min(100.0, previous + v);
                if (!busiest.HasValue || load > busiest.Value) busiest = load;
            }
            return busiest;
        }
        finally { Marshal.FreeHGlobal(data); }
    }

    static void GpuWorker()
    {
        while (true)
        {
            if (!InUse()) { Thread.Sleep(900); continue; }
            IntPtr query = IntPtr.Zero;
            try
            {
                IntPtr counter;
                if (PdhOpenQuery(null, IntPtr.Zero, out query) == 0 &&
                    PdhAddEnglishCounter(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out counter) == 0)
                {
                    // The first collection establishes the baseline for rate counters.
                    while (InUse() && PdhCollectQueryData(query) == 0)
                    {
                        double? sample = ReadGpu(counter);
                        lock (Gate) { engineLoad = sample; gpuAt = Clock.ElapsedMilliseconds; }
                        Thread.Sleep(950);
                    }
                }
            }
            catch (Exception) { } // PDH can be unavailable on older or restricted Windows installations.
            finally { if (query != IntPtr.Zero) PdhCloseQuery(query); }
            lock (Gate) engineLoad = null;
            Thread.Sleep(InUse() ? 5000 : 500);
        }
    }

    static void ReadSensors(string provider, ref double? processor, ref double? graphics)
    {
        // These namespaces exist only if the user already runs a compatible monitor.
        try
        {
            var options = new EnumerationOptions { ReturnImmediately = true, Rewindable = false,
                                                   Timeout = TimeSpan.FromSeconds(2) };
            var query = new ObjectQuery("SELECT Identifier,Name,Value FROM Sensor WHERE SensorType='Temperature'");
            using (var search = new ManagementObjectSearcher(new ManagementScope(@"root\" + provider), query, options))
            using (var results = search.Get())
            {
                foreach (ManagementBaseObject sensor in results)
                using (sensor)
                {
                    object raw = sensor["Value"];
                    if (raw == null) continue;
                    double value = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                    if (!(value > 0 && value <= 130)) continue;
                    string id = (sensor["Identifier"] as string ?? "").ToLowerInvariant();
                    string label = (sensor["Name"] as string ?? "").Trim().ToLowerInvariant();
                    if (id.Contains("cpu/") && (label == "cpu package" || label == "core (tctl/tdie)" ||
                            label == "cpu (tctl/tdie)" || label == "cpu tdie" || label == "core (tdie)"))
                        processor = Math.Max(processor ?? value, value);
                    if (id.Contains("gpu") && (label == "gpu core" || label == "gpu temperature"))
                        graphics = Math.Max(graphics ?? value, value);
                }
            }
        }
        catch (Exception) { } // Missing provider or access denied.
    }

    static double? ParseReading(string text, double min, double max)
    {
        double value;
        if (double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && value >= min && value <= max) return value;
        return null;
    }

    static void ReadNvidia(ref double? load, ref double? temperature)
    {
        try
        {
            // Never resolve nvidia-smi through PATH, a shell or a writable app folder.
            string file = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
            if (!File.Exists(file))
            {
                string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                if (string.IsNullOrEmpty(programs)) return;
                file = Path.Combine(programs, @"NVIDIA Corporation\NVSMI\nvidia-smi.exe");
            }
            if (!Path.IsPathRooted(file) || !File.Exists(file)) return;
            var start = new ProcessStartInfo(file, "--query-gpu=utilization.gpu,temperature.gpu --format=csv,noheader,nounits")
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(file),
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            using (Process child = Process.Start(start))
            {
                if (child == null) return;
                if (!child.WaitForExit(2200)) { child.Kill(); return; }
                if (child.ExitCode != 0) return;
                string line;
                while ((line = child.StandardOutput.ReadLine()) != null)
                {
                    var fields = line.Split(',');
                    if (fields.Length != 2) continue;
                    double? v = ParseReading(fields[0], 0, 100), t = ParseReading(fields[1], 1, 130);
                    if (v.HasValue && (!load.HasValue || v > load)) load = v;
                    if (t.HasValue && (!temperature.HasValue || t > temperature)) temperature = t;
                }
            }
        }
        catch (Exception) { } // NVIDIA tools are optional.
    }

    static void SensorWorker()
    {
        long nextWmi = 0;
        while (true)
        {
            if (!InUse()) { Thread.Sleep(1000); continue; }
            double? proc = null, gpu = null, load = null, temp = null;
            // Query the driver outside Gate. On hybrid machines WDDM can
            // distinguish active discrete graphics from the integrated adapter.
            double? wddm = null;
            try { wddm = GpuThermal.ReadCelsius(); }
            catch (Exception) { } // A missing provider must not stop other sensors.
            if (Clock.ElapsedMilliseconds >= nextWmi)
            {
                ReadSensors("LibreHardwareMonitor", ref proc, ref gpu);
                if (proc == null && gpu == null) ReadSensors("OpenHardwareMonitor", ref proc, ref gpu);
                if (proc == null && gpu == null) nextWmi = Clock.ElapsedMilliseconds + 30000;
            }
            bool needLoad;
            lock (Gate) needLoad = !engineLoad.HasValue || Clock.ElapsedMilliseconds - gpuAt >= 3500;
            if (needLoad || (wddm == null && gpu == null)) ReadNvidia(ref load, ref temp);
            lock (Gate)
            {
                cpuTemp = proc; gpuTemp = wddm ?? gpu ?? temp; nvidiaLoad = load;
                temperatureAt = Clock.ElapsedMilliseconds;
            }
            Thread.Sleep(2200);
        }
    }
}
