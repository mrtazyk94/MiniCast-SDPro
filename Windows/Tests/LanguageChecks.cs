using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// All windows are hosted in a hidden panel with synthetic input. This suite
// never starts the network timer, queries hardware or reads a real profile.
internal sealed partial class Live
{
    internal void PrepareSample()
    {
        offered=true;
        confirmed=128;
        SetSelection(true,DeskSelection.Local);
        ShowSettings(false);
        toggle.Text=UiLang.T("Пауза");
        takeOver.Enabled=sources.Enabled=castButton.Enabled=true;
        Status(UiLang.T("Передавання активне  •  ")+UiLang.T("Автовибір"),Green);
    }
    internal void RefreshSample(){ApplyLanguage();}
}

internal static class LanguageChecks
{
    static int checks;
    static string folder,output;
    static void Check(bool valid,string name)
    {
        if(!valid)throw new Exception(name);
        ++checks;
    }
    static Dictionary<string,object> Values()
    {
        return new Dictionary<string,object>{{"cpu",46},{"gpu",78},{"ram",60},{"cpuTemp",57},
            {"gpuTemp",63},{"ssdTemp",35},{"fps",92},{"netIn",2432},{"netOut",512},
            {"ramTotal",32},{"ramUsed",16},{"diskFree",55},{"diskTotal",256},{"battery",83},{"uptime",1475}};
    }
    static Control Find(Control parent,string caption)
    {
        foreach(Control child in parent.Controls){
            if(child.Text==caption)return child;
            var match=Find(child,caption);if(match!=null)return match;
        }
        return null;
    }
    static void Save(Form form,string filename)
    {
        if(output==null)return;
        var dir=Path.Combine(output,UiLang.English?"en":"uk");
        Directory.CreateDirectory(dir);
        using(var bmp=new Bitmap(form.Width,form.Height)){
            form.DrawToBitmap(bmp,new Rectangle(Point.Empty,bmp.Size));
            // WM_PRINT skips the inactive area of hidden owner-drawn combo boxes.
            // Use the same drawing handler as the live control.
            if(form is DeskEditor)using(var g=Graphics.FromImage(bmp)){
                var picks=(ComboBox[])typeof(DeskEditor).GetField("picks",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
                foreach(var box in picks){
                    var p=box.PointToScreen(Point.Empty);
                    var origin=form.Parent.PointToScreen(form.Bounds.Location);
                    var bounds=new Rectangle(p.X-origin.X+2,p.Y-origin.Y+2,box.Width-25,box.Height-4);
                    var args=new DrawItemEventArgs(g,box.Font,bounds,box.SelectedIndex,DrawItemState.ComboBoxEdit);
                    typeof(ComboBox).GetMethod("OnDrawItem",BindingFlags.NonPublic|BindingFlags.Instance)
                        .Invoke(box,new object[]{args});
                }
            }
            bmp.Save(Path.Combine(dir,filename+".png"),System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    static void TestMetrics(bool en)
    {
        Check(DeskDesign.Styles[0]==(en?"Pulse":"Пульс") && DeskDesign.Styles[4]==(en?"Game":"Гра"),"style names");
        Check(DeskDesign.Themes[4]==(en?"Paper":"Папір"),"palette names");
        Check(ClockPreview.Faces[3]==(en?"Sun":"Сонце"),"clock faces");
        Check(ClockPreview.Themes[2]==(en?"Amber":"Бурштин"),"face colors");
        Check(new CastChoice{Kind=CastKind.Window}.Title==(en?"Window":"Вікно"),"share caption");
        Check(DeskMetrics.Titles[17]==(en?"Game FPS":"FPS у грі"),"FPS");
        var data=Values();
        DateTime now=DateTime.Now;
        Check(DeskMetrics.Read("ramUsed",data,now).Unit==(en?"GiB":"ГіБ"),"memory units");
        Check(DeskMetrics.Read("netIn",data,now).Unit==(en?"MiB/s":"МіБ/с"),"download units");
        Check(DeskMetrics.Read("netOut",data,now).Unit==(en?"KiB/s":"КіБ/с"),"upload units");
        Check(DeskMetrics.Read("uptime",data,now).Value==(en?"1d 00h":"1д 00г"),"uptime units");
        Check(DeskMetrics.Read("time",data,now).Label==(en?"TIME":"ЧАС"),"time label");
        if(en)for(int i=0;i<DeskMetrics.Keys.Length;i++){
            var v=DeskMetrics.Read(DeskMetrics.Keys[i],data,now);
            Check(!System.Text.RegularExpressions.Regex.IsMatch(DeskMetrics.Titles[i]+v.Label+v.Unit+v.Value,@"\p{IsCyrillic}"),"English "+i);
        }
    }

    static void TestEditor(bool en)
    {
        // The synthetic sample includes FPS. Simulate a ready reader in this
        // test process without opening a real RTSS mapping or running a game.
        typeof(RtssFps).GetProperty("Status",BindingFlags.Static|BindingFlags.NonPublic)
            .SetValue(null,RtssFps.State.Ready,null);
        var book=DeskBook.Defaults();book.Active=4;
        using(var host=new Panel())
        using(var form=new DeskEditor(book,Values,delegate{})){
            form.TopLevel=false;host.Controls.Add(form);host.CreateControl();form.Visible=true;
            Check(Find(form,en?"Game":"Гра")!=null,"language tab");
            Check(Find(form,en?"Apply":"Застосувати")!=null,"localized actions");
            Check(Find(form,en?"Switch to Game when FPS is available":"Автоматично вмикати «Гру» за FPS")!=null,"localized checkbox");
            Save(form,"editor");
        }
        if(output!=null){
            var data=Values();
            data["cpu"]=32;data["gpu"]=19;data["ram"]=68;data["fps"]=137;
            data["cpuTemp"]=58;data["gpuTemp"]=64;
            using(var gallery=new Bitmap(1344,328))
            using(var g=Graphics.FromImage(gallery))
            using(var font=new Font("Segoe UI",18,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var ink=new SolidBrush(Color.FromArgb(20,45,51)))
            using(var center=new StringFormat {Alignment=StringAlignment.Center}){
                g.Clear(Color.FromArgb(236,242,242));
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                for(int i=0;i<5;i++){
                    using(var b=DashboardArt.Render(book.Designs[i],data,new DateTime(2026,1,1,17,42,36)))
                        g.DrawImageUnscaled(b,24+i*264,24);
                    g.DrawString(DeskDesign.Styles[i],font,ink,new PointF(144+i*264,278),center);
                }
                gallery.Save(Path.Combine(output,en?"en":"uk","PC-Designs.png"),System.Drawing.Imaging.ImageFormat.Png);
            }
        }
    }
    static void TestChanges()
    {
        UiLang.Start(folder);
        Check(!UiLang.English,"Ukrainian default");
        TestMetrics(false);TestEditor(false);
        string dir=Path.Combine(folder,"MiniCast");
        Directory.CreateDirectory(dir);
        string design=Path.Combine(dir,"pc-designs-v2.json");
        var b=DeskBook.Defaults();b.Active=1;b.Designs[1].Colors[0]=123456;b.Save(design);
        string stored=File.ReadAllText(design);
        using(var host=new Panel())
        using(var form=new Live(null,"192.168.1.22",false,folder,"Atlas",Values)){
            form.PrepareSample();
            form.TopLevel=false;host.Controls.Add(form);host.CreateControl();form.Visible=true;
            Check(Find(form,"Панель годинника")!=null,"Ukrainian main");
            Save(form,"main");
            var name=Find(form,"Atlas") as TextBox;
            Check(name!=null,"profile loaded");
            name.Text="Джерела";
            Check(UiLang.Choose(true),"write en");form.RefreshSample();
            Check(name.Text=="Джерела","editable source name unchanged");
            Check(Find(form,"Clock panel")!=null && Find(form,"Android")!=null,"English main");
            Check(Find(form,"Screen & photo")!=null && Find(form,"Layout editor")!=null,"English actions");
            name.Text="Atlas";form.PrepareSample();Save(form,"main");
            UiLang.Start(folder);Check(UiLang.English,"saved English loads");
            TestMetrics(true);TestEditor(true);
            Check(UiLang.Choose(false),"write uk");form.RefreshSample();
            UiLang.Start(folder);Check(!UiLang.English,"saved Ukrainian loads");
            TestMetrics(false);
            Check(Find(form,"Панель годинника")!=null && Find(form,"Джерела ▾")!=null,"live switch back");
            Check(File.ReadAllText(design)==stored,"saved layouts preserved");
            form.Close();
        }
        File.WriteAllText(Path.Combine(dir,"language.txt"),"not-a-language");
        UiLang.Start(folder);Check(!UiLang.English,"corrupt preference fallback");
        UiLang.Start(null);Check(!UiLang.Choose(true)&&UiLang.English,"no preference storage");
        UiLang.Start(null);
    }

    [STAThread] static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        if(args.Length==1&&Directory.Exists(args[0]))output=args[0];
        folder=Path.Combine(Path.GetTempPath(),"MiniCast-language-"+Guid.NewGuid().ToString("N"));
        try {TestChanges();}
        finally {
            var dir=Path.Combine(folder,"MiniCast");
            foreach(var n in new[]{"language.txt","pc-designs-v2.json","live-source-v1.txt"}){
                var path=Path.Combine(dir,n);if(File.Exists(path))File.Delete(path);
            }
            if(Directory.Exists(dir))Directory.Delete(dir);
            if(Directory.Exists(folder))Directory.Delete(folder);
        }
        Console.WriteLine("PASS {0} language, persistence and live UI checks.",checks);
    }
}
