using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

// No live desktop access. Exercise the frame path with generated pixels only.
internal static class CastChecks
{
    static int checks;
    static void Assert(bool ok,string reason)
    {
        if(!ok) throw new Exception(reason);
        checks++;
    }
    static Bitmap Landscape()
    {
        var b=new Bitmap(720,450);
        using(var g=Graphics.FromImage(b))
        using(var sky=new LinearGradientBrush(new Point(0,0),new Point(0,360),
            Color.FromArgb(55,39,110),Color.FromArgb(253,144,110)))
        using(var sun=new SolidBrush(Color.FromArgb(255,228,154)))
        using(var hills=new SolidBrush(Color.FromArgb(126,73,137)))
        using(var nearer=new SolidBrush(Color.FromArgb(62,54,108)))
        using(var lake=new LinearGradientBrush(new Point(0,290),new Point(0,450),
            Color.FromArgb(247,161,119),Color.FromArgb(59,49,112)))
        using(var trees=new SolidBrush(Color.FromArgb(23,32,68)))
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.FillRectangle(sky,0,0,720,450);
            var rand=new Random(29);
            for(int i=0;i<90;i++) g.FillEllipse(Brushes.White,rand.Next(720),rand.Next(135),2,2);
            g.FillEllipse(sun,330,94,158,158);
            g.FillPolygon(hills,new[] { new Point(0,320),new Point(0,250),new Point(205,111),
                new Point(277,189),new Point(303,171),new Point(404,242),new Point(521,129),
                new Point(590,206),new Point(720,134),new Point(720,320) });
            g.FillPolygon(nearer,new[] { new Point(0,310),new Point(0,90),new Point(210,225),new Point(280,200),
                new Point(381,274),new Point(473,213),new Point(490,225),new Point(565,172),
                new Point(663,216),new Point(720,193),new Point(720,310) });
            g.FillRectangle(lake,0,290,720,160);
            for(int i=0;i<30;i++)
                g.FillRectangle(sun,363+rand.Next(65),293+rand.Next(120),rand.Next(10,54),2);
            g.FillPolygon(trees,new[] { new Point(0,450),new Point(0,310),new Point(244,374),
                new Point(296,404),new Point(457,414),new Point(720,282),new Point(720,450) });
            for(int i=0;i<78;i++)
            {
                int x=rand.Next(720),y=422-Math.Abs(360-x)/3;
                int h=rand.Next(20,50)+Math.Abs(360-x)/2;
                for(int k=0;k<3;k++)
                {
                    int baseY=y-k*h/4, w=(3-k)*h/14;
                    g.FillPolygon(trees,new[] {new Point(x-w,baseY),new Point(x,baseY-h/2),new Point(x+w,baseY)});
                }
            }
        }
        return b;
    }

    static void Preview(string path)
    {
        using(var surface=new Panel())
        using(var ui=new CastDialog("192.168.1.100"))
        using(var demo=Landscape())
        {
            ui.TopLevel=false;
            ui.FormBorderStyle=FormBorderStyle.None;
            surface.Controls.Add(ui); surface.CreateControl(); ui.Visible=true;
            Button start=null;
            foreach(Control c in ui.Controls)
                if(c is Button && c.Text==UiLang.T("Показати фото")) start=(Button)c;
            Assert(start!=null && !start.Enabled && ui.AcceptButton==null,"explicit confirmation required");
            ui.SetImages(new[]{ CastPicture.Scale(demo,false),CastPicture.Scale(demo,true) });
            Assert(start.Enabled && ui.Take()==null,"photo preview is local only");
            foreach(Control panel in ui.Controls)
                foreach(Control child in panel.Controls)
                    if(child is Button && child.Text==UiLang.T("Заповнити квадрат")) ((Button)child).PerformClick();
            if(path!=null)
                using(var b=new Bitmap(ui.Width,ui.Height))
                {
                    ui.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));
                    b.Save(path,ImageFormat.Png);
                }
            start.PerformClick();
            using(var grant=ui.Take())
            {
                Assert(grant!=null && grant.Kind==CastKind.Photo && grant.Fill && grant.Target==null,"photo-only grant");
                Assert(ui.Take()==null,"no grant reuse");
                Assert(grant.Photo!=null && grant.Photo.Size==new Size(240,240),"scaled photo only");
            }
        }
    }

    static Button Pick(Control parent,string text)
    {
        foreach(Control c in parent.Controls){
            if(!c.Visible)continue;
            if(c is Button && c.Text==text)return (Button)c;
            var result=Pick(c,text);if(result!=null)return result;
        }
        return null;
    }

    static void Rates(string path)
    {
        var intervals=new[]{1000,500,334,167,100};
        for(int i=0;i<intervals.Length;i++)Assert(CastPace.IntervalFor(i)==intervals[i],"target interval");
        Assert(CastPace.NextDelay(100,1000,1070)==30,"capture cost included");
        Assert(CastPace.NextDelay(100,1000,1350)==1,"slow receiver without backlog");
        int start=int.MaxValue-20;
        Assert(CastPace.NextDelay(167,start,unchecked(start+150))==17,"tick count wrap");
        var meter=new CastPace();
        meter.Reset(start);
        for(int i=1;i<=5;i++)meter.Confirm(unchecked(start+250*i));
        Assert(meter.Actual==4.0,"observed throughput");
        meter.Reset(0);meter.Confirm(1900);
        Assert(meter.Actual>0.5 && meter.Actual<0.6,"slow response");
        meter.Reset(0);Assert(meter.Actual==null,"fresh session");
        var demo=new CastTarget{Name=UiLang.T("Монітор ")+"1   ·   1920 × 1080",
            Bounds=new Rectangle(0,0,1920,1080)};
        using(var surface=new Panel())
        using(var ui=new CastDialog("192.168.1.22",delegate{return new[]{demo};}))
        {
            ui.TopLevel=false;ui.FormBorderStyle=FormBorderStyle.None;
            surface.Controls.Add(ui);surface.CreateControl();ui.Visible=true;
            Assert(Pick(ui,"MAX · 10")==null,"static photos do not offer video rates");
            foreach(string mode in new[]{"Вікно","Ділянка","Монітор"}){
                Pick(ui,UiLang.T(mode)).PerformClick();
                Assert(Pick(ui,"6").Enabled && Pick(ui,"MAX · 10").Enabled,"opt-in "+mode);
            }
            Assert(Pick(ui,"2").ForeColor==Color.White,"2 fps default");
            Pick(ui,"6").PerformClick();
            Assert(Pick(ui,"6").ForeColor==Color.White,"6 fps selected");
            Pick(ui,"MAX · 10").PerformClick();
            Assert(Pick(ui,"MAX · 10").ForeColor==Color.White,"fastest selected");
            if(path!=null)
                using(var b=new Bitmap(ui.Width,ui.Height)){
                    ui.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));
                    // WM_PRINT skips the selected text of a hidden native
                    // DropDownList. Only restore the simulated item label.
                    using(var g=Graphics.FromImage(b))foreach(Control panel in ui.Controls)
                        foreach(Control c in panel.Controls)if(c is ComboBox && c.Visible){
                            var rect=new Rectangle(panel.Left+c.Left+3,panel.Top+c.Top+3,c.Width-26,c.Height-6);
                            g.FillRectangle(Brushes.White,rect);
                            TextRenderer.DrawText(g,c.Text,c.Font,rect,c.ForeColor,
                                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
                        }
                    b.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),"windows-speed.png"),ImageFormat.Png);
                }
            Pick(ui,UiLang.T("Транслювати")).PerformClick();
            using(var grant=ui.Take())
                Assert(grant!=null && grant.Kind==CastKind.Desktop && grant.Target==demo &&
                    grant.Interval==100,"explicit target and selected rate");
        }
    }

    [STAThread] public static void Main(string[] args)
    {
        Rectangle src,dst;
        var lcd=new Rectangle(0,0,240,240);
        foreach(var rect in new[] { new Rectangle(-1920,-216,1920,1080),
            new Rectangle(15,30,1080,1920), new Rectangle(1,5,300,301), new Rectangle(0,0,1,4096),
            new Rectangle(1,1,240,240),new Rectangle(1200,0,8192,1) })
        {
            CastPicture.Map(rect,false,out src,out dst);
            Assert(src==rect && lcd.Contains(dst) && dst.Width>0 && dst.Height>0,"fit bounds");
            Assert(dst.Width==240 || dst.Height==240,"fit edge");
            Assert(Math.Abs(240-dst.Width-2*dst.Left)<=1 && Math.Abs(240-dst.Height-2*dst.Top)<=1,"fit center");
            CastPicture.Map(rect,true,out src,out dst);
            Assert(rect.Contains(src) && src.Width==src.Height && dst==lcd,"crop bounds");
            Assert(Math.Abs(rect.Width-src.Width-2*(src.X-rect.X))<=1 &&
                   Math.Abs(rect.Height-src.Height-2*(src.Y-rect.Y))<=1,"crop center");
        }
        var clientSize=new Size(1920,1080);
        var selection=CastArea.Drag(clientSize,new Point(650,330),new Point(50,20));
        Assert(selection==new Rectangle(50,20,600,310),"reverse drag");
        Assert(CastArea.Drag(clientSize,new Point(50,20),new Point(650,330))==selection,"drag");
        Assert(CastArea.Drag(clientSize,new Point(10,10),new Point(-88,2000))==new Rectangle(0,10,10,1070),"clamped");
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".png");
        try
        {
            using(var image=new Bitmap(400,200))
            {
                using(var g=Graphics.FromImage(image)) {
                    g.Clear(Color.Red);g.FillRectangle(Brushes.Lime,100,0,200,200);
                }
                image.Save(path,ImageFormat.Png);
            }
            var pair=CastPicture.Load(path);
            File.Delete(path);
            using(var fit=pair[0])
            using(var fill=pair[1])
            using(var cast=new CastSession())
            {
                Assert(fit.GetPixel(120,4).ToArgb()==Color.Black.ToArgb(),"black letterbox");
                Assert(fit.GetPixel(3,120).R>250,"fit preserves full width");
                Assert(fill.GetPixel(3,120).G>250 && fill.GetPixel(130,4).G>250,"center crop");
                Assert(!cast.Active && cast.Frame()==null,"inert");
                Assert(cast.Start(new CastChoice { Kind=CastKind.Photo, Photo=(Bitmap)fill.Clone() }),"photo start");
                Assert(cast.Active && cast.Caption=="Фото" && cast.Interval==1000,"photo caption");
                using(var first=cast.Frame()) first.SetPixel(15,15,Color.Red);
                using(var second=cast.Frame())
                {
                    Assert(second.Width==240 && second.Height==240 &&
                        second.PixelFormat==PixelFormat.Format32bppArgb,"frame format");
                    Assert(second.GetPixel(15,15).G>250,"independent buffer");
                    cast.Stop();
                    Assert(second.GetPixel(15,15).G>250,"sender retains frame");
                }
                Assert(!cast.Active && cast.Frame()==null,"stop");
                cast.Stop();
                cast.Dispose();
                Assert(!cast.Start(new CastChoice { Kind=CastKind.Photo,Photo=(Bitmap)fit.Clone() }),"disposed");
            }
        }
        finally { if(File.Exists(path)) File.Delete(path); }
        Application.EnableVisualStyles();
        UiLang.Start(null);
        UiLang.Choose(args.Length==2 && args[0]=="--preview-en");
        string file=args.Length==2 && (args[0]=="--preview"||args[0]=="--preview-en") ? args[1] : null;
        Preview(file);Rates(file);
        Console.WriteLine("PASS {0} synthetic cast tests",checks);
    }
}
