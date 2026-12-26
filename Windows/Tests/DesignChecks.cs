// C# 5, .NET Framework. Compile with DeskDesign.cs, DashboardArt.cs and
// /r:System.Drawing.dll /r:System.Web.Extensions.dll /main:DesignChecks.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;

internal static class DesignChecks
{
    static readonly DateTime Now = new DateTime(2026, 12, 23, 18, 58, 59);
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    static int checks, frames;

    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
        checks++;
    }

    static void Model(string path)
    {
        var factory = DeskBook.Defaults();
        string baseline = Json.Serialize(factory);
        Check(factory.Valid() && factory.Version==2 && factory.Designs.Length==5 && factory.Active==0, "Defaults");
        var game=factory.Designs[4];
        Check(DeskDesign.Styles[4]=="Гра" && String.Join(",",game.Keys)=="fps,cpuTemp,ssdTemp,cpu,gpu,ram",
            "Gaming metrics");
        Check(game.Background==0x101113 && game.Colors[0]==0xE8FD6B &&
            new HashSet<int>(game.Colors).Count==6, "Gaming palette");
        Check(Json.Serialize(DeskBook.Load(path)) == baseline && !File.Exists(path), "Absent settings");
        Check(DeskMetrics.Keys.Length == DeskMetrics.Titles.Length &&
            new HashSet<string>(DeskMetrics.Keys).Count == DeskMetrics.Keys.Length, "Metric catalogue");
        Check(DeskDesign.Themes.Length == DeskDesign.Palettes.Length && DeskDesign.Themes.Length==6,
            "Palette catalogue");
        Check(DeskMetrics.Keys.Length==18 && DeskMetrics.Keys[17]=="fps" && DeskMetrics.Titles[17]=="FPS у грі",
            "FPS added without reordering");
        var draft = factory.Copy();
        for (int i=0; i<draft.Designs.Length; i++)
        {
            draft.Active = i;
            var d = draft.Current;
            Check(d.Valid(i) && d.Style == i && d.Keys.Length == 6, "Style " + i);
            Check(Array.IndexOf(d.Keys,"cpuTemp") >= 0 && Array.IndexOf(d.Keys,"ssdTemp") >= 0,
                "Thermal defaults " + i);
            d.Keys[5] = "off";
            d.Colors[5] = 0x123456;
            d.Swap(0,5);
            Check(d.Keys[0]=="off" && d.Colors[0]==0x123456 && d.Keys[5]==factory.Designs[i].Keys[0]
                && d.Colors[5]==factory.Designs[i].Colors[0], "Metric and color travel together");
            string order = String.Join(",",d.Keys);
            for (int j=0; j<DeskDesign.Palettes.Length; j++)
            {
                d.UseTheme(j);
                Check(d.Valid(i) && d.Background == DeskDesign.Palettes[j][0] &&
                    String.Join(",",d.Keys)==order, "Theme preserves slots");
            }
            d.Background = i * 0x111111;
            d.TintValues = i%2==0;
            d.Colors[3] = 0xffffff - i;
            d.Keys[4] = "battery";
            draft.Save(path);
            var loaded = DeskBook.Load(path);
            Check(loaded.Valid() && loaded.Active==i && Json.Serialize(loaded)==Json.Serialize(draft),
                "Save, replace and restore all designs " + i);
        }
        Check(Json.Serialize(factory)==baseline && Json.Serialize(DeskBook.Defaults())==baseline, "Isolated copy");
        Check(Directory.GetFiles(Path.GetDirectoryName(path)).Length==1, "No orphaned temporary files");

        bool blocked = false;
        using (File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
        {
            try { factory.Save(path); }
            catch (IOException) { blocked=true; }
            catch (UnauthorizedAccessException) { blocked=true; }
        }
        Check(blocked && Json.Serialize(DeskBook.Load(path))==Json.Serialize(draft) &&
            Directory.GetFiles(Path.GetDirectoryName(path)).Length==1,"Locked file kept intact without temporary files");

        Action<DeskBook>[] corrupt = {
            b=>b.Version=999, b=>b.Active=-1, b=>b.Active=b.Designs.Length, b=>b.Designs=null,
            b=>b.Designs=new DeskDesign[1], b=>b.Designs[0]=null, b=>b.Current.Style=17,
            b=>b.Current.Keys=new string[7], b=>b.Current.Keys=null, b=>b.Current.Keys[0]=null,
            b=>b.Current.Keys[2]="typo", b=>b.Current.Colors=new int[5], b=>b.Current.Colors=null,
            b=>b.Current.Background=-1, b=>b.Current.Background=0x1000000,
            b=>b.Current.Colors[2]=-1, b=>b.Current.Colors[2]=0x1000000,
            b=>{ for(int n=0;n<6;n++) b.Current.Keys[n]="off"; }
        };
        foreach (var change in corrupt)
        {
            var bad = draft.Copy();
            change(bad);
            Check(!bad.Valid(),"Invalid design accepted");
            bool refused=false;
            try { bad.Save(path); } catch (InvalidDataException) { refused=true; }
            Check(refused && Json.Serialize(DeskBook.Load(path))==Json.Serialize(draft),"Invalid save replaced valid file");
            File.WriteAllText(path,Json.Serialize(bad));
            Check(Json.Serialize(DeskBook.Load(path))==baseline,"Invalid design did not fall back to defaults");
            draft.Save(path);
        }
        foreach (string text in new[] { "", "null", "{?", "[[]]", "{\"Version\":1}",
            new string('[',32)+new string(']',32), Json.Serialize(draft)+new string(' ',16384) })
        {
            File.WriteAllText(path,text);
            Check(Json.Serialize(DeskBook.Load(path))==baseline && File.ReadAllText(path)==text,
                "Unreadable settings should fall back without overwriting the file");
        }
    }

    static void Migration(string path)
    {
        var old=new DeskBook { Version=1, Designs=new DeskDesign[4] };
        for (int i=0;i<old.Designs.Length;i++)
        {
            var d=DeskDesign.Default(i);
            d.Background=0x345667+i;
            d.TintValues=(i%2==0);
            d.Keys[1]="battery";
            d.Keys[3]="off";
            d.Colors[5]=0x881100+i;
            d.Swap(0,5);
            old.Designs[i]=d;
        }
        string legacy=Path.Combine(Path.GetDirectoryName(path),"pc-designs-v1.json");
        string defaults=Json.Serialize(DeskBook.Defaults());
        try
        {
            Check(Json.Serialize(DeskBook.LoadLegacy(legacy))==defaults && !File.Exists(legacy), "No v1 file");
            for (int active=0;active<4;active++)
            {
                old.Active=active;
                string source=Json.Serialize(old);
                File.WriteAllText(legacy,source);
                var upgrade=DeskBook.LoadLegacy(legacy);
                Check(upgrade.Valid() && upgrade.Active==active && upgrade.Version==2,"Upgrade active tab");
                for (int i=0;i<4;i++)
                    Check(Json.Serialize(upgrade.Designs[i])==Json.Serialize(old.Designs[i]), "Preserve v1 design "+i);
                Check(Json.Serialize(upgrade.Designs[4])==Json.Serialize(DeskDesign.Default(4)), "New tab defaults");
                upgrade.Active=4;
                upgrade.AutoGame=false;
                upgrade.Designs[0].Keys[2]="fps";
                upgrade.Current.Swap(0,4);
                upgrade.Save(path);
                Check(Json.Serialize(DeskBook.Load(path))==Json.Serialize(upgrade), "Save and restore FPS");
                Check(File.ReadAllText(legacy)==source && Json.Serialize(DeskBook.Load(legacy))==defaults,
                    "Separate versioned files");
            }
            Action<DeskBook>[] invalid={
                b=>b.Version=2, b=>b.Active=4, b=>b.Active=-1, b=>b.Designs[3]=null, b=>b.Designs[2].Style=4,
                b=>b.Designs[1].Keys[5]="fps", b=>b.Designs[0].Background=-1, b=>b.Designs=null,
                b=>b.Designs=DeskBook.Defaults().Designs
            };
            foreach (var change in invalid)
            {
                var bad=old.Copy();
                change(bad);
                string source=Json.Serialize(bad);
                File.WriteAllText(legacy,source);
                Check(Json.Serialize(DeskBook.LoadLegacy(legacy))==defaults && File.ReadAllText(legacy)==source,
                    "Reject corrupt v1 without changing it");
            }
        }
        finally { if (File.Exists(legacy)) File.Delete(legacy); }
    }

    static void Values()
    {
        foreach (string key in DeskMetrics.Keys)
        {
            if (key=="off" || key=="time" || key=="date") continue;
            foreach (object absent in new object[]{null,Double.NaN,Double.PositiveInfinity,"garbage"})
            {
                var data=new Dictionary<string,object> {{key,absent}};
                var r=DeskMetrics.Read(key,data,Now);
                Check(r.Value=="—" && r.Fraction<0,"Missing " + key);
            }
        }
        Check(DeskMetrics.Read("time",null,Now).Value=="18:58:59","Time");
        Check(DeskMetrics.Read("date",null,Now).Value=="23.12","Date");
        foreach (var value in new double[] {0,1,59.94,100,144,240,9999,-1,10000})
        {
            var fps=DeskMetrics.Read("fps",new Dictionary<string,object>{{"fps",value}},Now);
            string expected=value<0 || value>9999 ? "—" : Math.Round(value).ToString(CultureInfo.InvariantCulture);
            Check(fps.Label=="FPS" && fps.Unit=="" && fps.Fraction==-1 && fps.Value==expected,
                "FPS value "+value);
        }
        Check(DeskMetrics.Read("fps",null,Now).Value=="—","No FPS fallback from refresh rate");
        var sample=new Dictionary<string,object> {
            {"ramTotal",16}, {"ramUsed",4}, {"cpu",0}, {"gpu",100}, {"gpuTemp",151},
            {"cpuTemp",-20}, {"ssdTemp",150}, {"netIn",1024}, {"netOut",1024*1024},
            {"diskFree",128}, {"diskTotal",256}, {"battery",101}
        };
        var free=DeskMetrics.Read("ramFree",sample,Now);
        Check(free.Value=="12" && free.Fraction==.75,"RAM free");
        Check(DeskMetrics.Read("diskFree",sample,Now).Fraction==.5,"Disk free");
        Check(DeskMetrics.Read("cpu",sample,Now).Fraction==0 && DeskMetrics.Read("gpu",sample,Now).Fraction==1,
            "Load bounds");
        Check(DeskMetrics.Read("cpuTemp",sample,Now).Value=="-20" &&
            DeskMetrics.Read("ssdTemp",sample,Now).Value=="150", "Temperature bounds");
        Check(DeskMetrics.Read("gpuTemp",sample,Now).Value=="—" &&
            DeskMetrics.Read("battery",sample,Now).Value=="—", "Invalid sensor value");
        Check(DeskMetrics.Read("netIn",sample,Now).Unit=="МіБ/с" &&
            DeskMetrics.Read("netOut",sample,Now).Unit=="ГіБ/с", "Network unit conversion");
    }

    static int CheckFrame(DeskDesign d, Dictionary<string,object> values, Rectangle expected, string label)
    {
        using (var bmp = DashboardArt.Render(d,values,Now))
        {
            Check(bmp.Width==240 && bmp.Height==240 && bmp.PixelFormat==PixelFormat.Format32bppArgb,label+" format");
            var bits=bmp.LockBits(new Rectangle(0,0,240,240),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try
            {
                int[] row = new int[240];
                int bg = d.Background | unchecked((int)0xff000000);
                int changed=0, signature=0;
                for (int y=0;y<240;y++)
                {
                    Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),row,0,240);
                    for (int x=0;x<240;x++)
                    {
                        if (row[x]==bg) continue;
                        if (!expected.Contains(x,y) || (row[x]>>24)!=-1)
                            throw new InvalidOperationException(label+" unexpected pixel "+x+","+y);
                        changed++;
                        signature=unchecked(31*signature+row[x]);
                    }
                }
                Check(expected.IsEmpty ? changed==0 : changed>25,label+" foreground");
                frames++;
                return signature;
            }
            finally { bmp.UnlockBits(bits); }
        }
    }

    static void Layouts()
    {
        var empty = new Dictionary<string,object>();
        var zero = new Dictionary<string,object>();
        foreach (string key in DeskMetrics.Keys) zero[key]=0;
        var wide = new Dictionary<string,object> {
            {"cpuTemp",-20}, {"ssdTemp",150}, {"gpuTemp",105}, {"cpu",100}, {"gpu",100}, {"ram",100},
            {"ramUsed",111.9}, {"ramTotal",1023}, {"diskFree",9999}, {"diskTotal",12800},
            {"battery",100}, {"netIn",1023}, {"netOut",991232}, {"uptime",1440*111+1399}, {"fps",9999}
        };
        var full = new Rectangle(0,0,240,240);
        for (int style=0; style<DeskDesign.Styles.Length; style++)
        {
            var d = DeskDesign.Default(style);
            var boxes=DashboardArt.Areas(style);
            Check(boxes.Length==6,"Area count");
            for (int i=0;i<6;i++)
            {
                var box=boxes[i];
                var center=new Point(box.Left+box.Width/2,box.Top+box.Height/2);
                Check(full.Contains(box) && box.Width>0 && box.Height>0 && box.Contains(center),"Hit bounds");
                for (int j=0;j<6;j++)
                    if (i!=j) Check(!boxes[j].IntersectsWith(box) && !boxes[j].Contains(center),"Collision");
            }
            for (int theme=0; theme<DeskDesign.Palettes.Length; theme++)
            {
                d.UseTheme(theme);
                d.TintValues = theme%2!=0;
                CheckFrame(d,wide,full,"Theme "+theme);
            }
            for (int i=0;i<6;i++) d.Keys[i]="off";
            CheckFrame(d,empty,Rectangle.Empty,"All off");
            for (int slot=0;slot<6;slot++)
            {
                d.TintValues=slot%2==0;
                var small = new Dictionary<string,object> {{"cpu",0.01}};
                d.Keys[slot]="cpu";
                d.Background=0;
                d.Colors[slot]=0xfc7790;
                int red=CheckFrame(d,small,boxes[slot],"Small nonzero reading");
                d.Colors[slot]=0x44ff99;
                int green=CheckFrame(d,small,boxes[slot],"Change slot color");
                Check(red!=green,"Color has no effect");
                Check(green!=CheckFrame(d,wide,boxes[slot],"New reading"),"Reading has no effect");
                d.Keys[slot]="off";
                foreach (string key in DeskMetrics.Keys)
                {
                    if (key=="off") continue;
                    d.Keys[slot]=key;
                    string id=style+"/"+slot+"/"+key;
                    d.UseTheme(style);
                    int value=CheckFrame(d,wide,boxes[slot],id+" wide");
                    if (key=="fps")
                    {
                        int missing=CheckFrame(d,empty,boxes[slot],id+" no running game");
                        int idle=CheckFrame(d,zero,boxes[slot],id+" zero FPS");
                        Check(missing!=idle && idle!=value && value!=missing, id+" stale FPS or hidden value");
                    }
                    d.UseTheme(4);
                    CheckFrame(d,empty,boxes[slot],id+" missing");
                    d.Background=d.Colors[slot]=0x777777;
                    CheckFrame(d,zero,boxes[slot],id+" zero and equal colors");
                    d.Keys[slot]="off";
                }
            }
        }
    }

    // Optional long run to catch GDI+ failures at very small/near-complete arcs.
    static void Sweep()
    {
        var values = new Dictionary<string,object>();
        for (int style=0; style<DeskDesign.Styles.Length; style++)
        {
            var d=DeskDesign.Default(style);
            for (int i=0;i<6;i++) d.Keys[i]="off";
            int slot=(style==0 || style==4) ? 3 : 0;
            d.Keys[slot]="cpu";
            for (int i=0;i<=10000;i++)
            {
                values["cpu"]=i/100.0;
                try
                {
                    using (var bmp=DashboardArt.Render(d,values,Now))
                        Check(bmp.Width==240 && bmp.Height==240,"Invalid sweep frame");
                    frames++;
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException("Style "+style+" CPU "+values["cpu"],ex);
                }
            }
        }
    }

    public static void Main(string[] args)
    {
        Thread.CurrentThread.CurrentCulture=CultureInfo.GetCultureInfo("uk-UA");
        string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"design-"+Guid.NewGuid().ToString("N"));
        string path=Path.Combine(dir,"test.json");
        try
        {
            Model(path);
            Migration(path);
            Values();
            Layouts();
            if (Array.IndexOf(args,"--sweep")>=0) Sweep();
            Console.WriteLine("PASS {0} checks, {1} frames, {2} selectable metrics, {3} styles.",
                checks,frames,DeskMetrics.Keys.Length-1,DeskDesign.Styles.Length);
        }
        catch (Exception ex)
        {
            Console.WriteLine("FAIL after {0} checks, {1} frames. {2}",checks,frames,ex);
            Environment.ExitCode=1;
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (Directory.Exists(dir)) Directory.Delete(dir);
        }
    }
}
