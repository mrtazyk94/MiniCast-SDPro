using System;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Reflection;
using Counts = DeskExtras.Counts;

class CheckExtras
{
    static int checks;
    static void Check(bool condition) { if (!condition) throw new Exception("Check " + checks); checks++; }
    static void Main()
    {
        var row = typeof(DeskExtras).GetNestedType("Row", BindingFlags.NonPublic);
        var table = typeof(DeskExtras).GetNestedType("Table", BindingFlags.NonPublic);
        Check(Marshal.SizeOf(row) == 1352);
        Check(Marshal.OffsetOf(row, "Flags").ToInt32() == 1152);
        Check(Marshal.OffsetOf(row, "Received").ToInt32() == 1208);
        Check(Marshal.OffsetOf(row, "Sent").ToInt32() == 1280);
        Check(Marshal.OffsetOf(table, "First").ToInt32() == 8);
        Check(DeskExtras.Physical(6, 5, 1, 1));
        Check(DeskExtras.Physical(71, 5, 1, 1));
        Check(!DeskExtras.Physical(6, 5, 2, 1));
        Check(!DeskExtras.Physical(6, 5, 1, 2));
        Check(!DeskExtras.Physical(71, 4, 1, 1));
        Check(!DeskExtras.Physical(71, 7, 1, 1));
        Check(!DeskExtras.Physical(71, 0x85, 1, 1));
        Check(!DeskExtras.Physical(24, 5, 1, 1));
        var before = new Dictionary<ulong, Counts> { {1, new Counts(3, 4)}, {2, new Counts(6, 8)} };
        var after = new Dictionary<ulong, Counts> { {1, new Counts(1027, 2052)}, {2, new Counts(2054, 4104)} };
        double? a, b;
        DeskExtras.Rates(null, after, 1000, out a, out b);
        Check(a == null && b == null);
        DeskExtras.Rates(before, before, 1000, out a, out b);
        Check(a == 0 && b == 0);
        DeskExtras.Rates(before, after, 2000, out a, out b);
        Check(a == 1.5 && b == 3);
        DeskExtras.Rates(before, after, 10000, out a, out b);
        Check(a == null && b == null);
        DeskExtras.Rates(before, after, 0, out a, out b);
        Check(a == null && b == null);
        after[3] = new Counts(250000000000, 550000000000);
        after[1] = new Counts(0, 4);
        DeskExtras.Rates(before, after, 1000, out a, out b);
        Check(a == 2 && b == 4);
        after.Remove(2);
        DeskExtras.Rates(before, after, 1000, out a, out b);
        Check(a == null && b == null);
        var values = new Dictionary<string,object>();
        DeskExtras.Sample(values);
        Check(values.Count == 6);
        Check(values["netIn"] == null && values["netOut"] == null);
        Thread.Sleep(2400);
        DeskExtras.Sample(values);
        Check((double)values["uptime"] >= 0);
        Check((double)values["diskFree"] >= 0 && (double)values["diskFree"] <= (double)values["diskTotal"]);
        Check(values["battery"] == null || ((double)values["battery"] >= 0 && (double)values["battery"] <= 100));
        Check((values["netIn"] == null && values["netOut"] == null) ||
              ((double)values["netIn"] >= 0 && (double)values["netOut"] >= 0));
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < 10000; i++) DeskExtras.Sample(values);
        Console.WriteLine("{0} checks, {1}bit, 10000 UI calls {2}ms", checks, 8*IntPtr.Size, watch.ElapsedMilliseconds);
        foreach (var item in values) Console.WriteLine(item.Key + ": " + (item.Value == null ? "unavailable" : "OK"));
    }
}
