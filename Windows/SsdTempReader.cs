using System;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

// Windows 10/11, .NET Framework, System.Management.dll. Call from a worker thread.
// Uses only Storage Management metadata and IOCTL_STORAGE_QUERY_PROPERTY.
static class SsdTempReader
{
    private const int StorageQueryProperty = 0x002D1400;
    private const int NvmeBus = 17;
    private const byte NvmeDeviceProperty = 50, NvmeAdapterProperty = 49;
    private const byte DeviceTemperatureProperty = 52;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share,
        IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle handle, int code,
        byte[] query, int queryLength, [Out] byte[] result, int capacity,
        out int returned, IntPtr overlapped);

    // A missing or implausible sample on a running laptop must not become a 0 C reading.
    private static double? Valid(int celsius)
    {
        return celsius >= 1 && celsius <= 125 ? (double?)celsius : null;
    }

    private static double? Hotter(double? a, double? b)
    {
        return !a.HasValue || (b.HasValue && b.Value > a.Value) ? b : a;
    }

    // NVMe SMART/Health log page 02h. The 16-bit composite temperature is
    // little-endian at offset 1 in the log. One kelvin is the sensor resolution.
    // https://learn.microsoft.com/windows/win32/fileio/working-with-nvme-devices
    private static double? ParseHealth(byte[] data, int length)
    {
        if (length < 48 || length > data.Length ||
            BitConverter.ToInt32(data, 0) != 48 || BitConverter.ToInt32(data, 4) != 48)
            return null;
        int offset = BitConverter.ToInt32(data, 24);
        int bytes = BitConverter.ToInt32(data, 28);
        if (offset < 40 || offset > length - 8 || bytes < 512 || bytes > length - 8 - offset)
            return null;
        int kelvin = BitConverter.ToUInt16(data, 8 + offset + 1);
        return Valid((int)Math.Round(kelvin - 273.15));
    }

    private static double? ReadHealth(SafeFileHandle handle, byte property)
    {
        // STORAGE_PROPERTY_QUERY (8 bytes) + STORAGE_PROTOCOL_SPECIFIC_DATA
        // (40 bytes) + one 512-byte log page. All unspecified fields are zero.
        byte[] query = new byte[8 + 40 + 512];
        query[0] = property;
        query[8] = 3;   // ProtocolTypeNvme
        query[12] = 2;  // NVMeDataTypeLogPage
        query[16] = 2;  // NVME_LOG_PAGE_HEALTH_INFO
        query[24] = 40; // relative to the protocol data structure
        BitConverter.GetBytes(512).CopyTo(query, 28);
        byte[] data = new byte[query.Length];
        int length;
        if (!DeviceIoControl(handle, StorageQueryProperty, query, query.Length,
            data, data.Length, out length, IntPtr.Zero)) return null;
        return ParseHealth(data, length);
    }

    // Generic Windows storage-temperature descriptor for other SSD controllers.
    // Index 0 is normally the composite. Ignore warning limits and historical maxima.
    private static double? ParseTemperature(byte[] data, int length)
    {
        if (length < 40 || length > data.Length) return null;
        int size = BitConverter.ToInt32(data, 4);
        int count = BitConverter.ToUInt16(data, 12);
        if (size < 40 || size > length || count > (size - 24) / 16) return null;
        double? hottest = null;
        for (int i = 0; i < count; ++i)
        {
            int p = 24 + 16 * i;
            double? current = Valid(BitConverter.ToInt16(data, p + 2));
            if (current.HasValue && BitConverter.ToUInt16(data, p) == 0) return current;
            hottest = Hotter(hottest, current);
        }
        return hottest;
    }

    private static double? ReadDisk(uint number, bool nvme)
    {
        string path = @"\\.\PhysicalDrive" + number.ToString(CultureInfo.InvariantCulture);
        // Access 0 requests metadata only, with read/write sharing and OPEN_EXISTING.
        using (SafeFileHandle handle = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
        {
            if (handle.IsInvalid) return null;
            if (nvme)
            {
                double? result = ReadHealth(handle, NvmeDeviceProperty)
                    ?? ReadHealth(handle, NvmeAdapterProperty);
                if (result.HasValue) return result;
            }
            byte[] query = new byte[12], data = new byte[4096];
            query[0] = DeviceTemperatureProperty;
            int length;
            if (!DeviceIoControl(handle, StorageQueryProperty, query, query.Length,
                data, data.Length, out length, IntPtr.Zero)) return null;
            return ParseTemperature(data, length);
        }
    }

    public static double? ReadCelsius()
    {
        double? hottest = null;
        try
        {
            // MSFT_PhysicalDisk.MediaType 4 = SSD. No model or serial numbers needed.
            using (var query = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
                "SELECT DeviceId, MediaType, BusType FROM MSFT_PhysicalDisk WHERE MediaType=4"))
            {
                query.Options.Timeout = TimeSpan.FromSeconds(4);
                using (var rows = query.Get())
                foreach (ManagementObject disk in rows)
                using (disk)
                {
                    uint id;
                    if (!uint.TryParse(disk["DeviceId"] as string, NumberStyles.None,
                        CultureInfo.InvariantCulture, out id)) continue;
                    hottest = Hotter(hottest, ReadDisk(id, Convert.ToInt32(disk["BusType"]) == NvmeBus));
                }
            }
        }
        catch (ManagementException) { }
        catch (UnauthorizedAccessException) { }
        catch (COMException) { }
        catch (System.Security.SecurityException) { }
        return hottest;
    }
}
