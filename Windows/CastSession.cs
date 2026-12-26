using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

// A rate is a ceiling, not a queue. Start the next capture only after the
// clock has answered. Time spent capturing, encoding and sending counts too.
internal sealed class CastPace
{
    internal static readonly int[] Rates={1,2,3,6,10};
    internal static int IntervalFor(int index)
    {
        int fps=Rates[index];
        return (1000+fps-1)/fps;
    }
    internal static int NextDelay(int interval,int started,int now)
    {
        uint elapsed=unchecked((uint)(now-started));
        return elapsed>=interval ? 1 : interval-(int)elapsed;
    }
    int since,delivered;
    internal double? Actual {get;private set;}
    internal void Reset(int now)
    {
        Actual=null;delivered=0;since=now;
    }
    internal void Confirm(int now)
    {
        ++delivered;
        uint elapsed=unchecked((uint)(now-since));
        if(elapsed<1000)return;
        Actual=1000.0*delivered/elapsed;
        since=now;delivered=0;
    }
}

// The chooser returns a one-session, local-only grant. No files, screen coordinates
// or window names are saved. The sender owns each bitmap returned from Frame().
internal sealed class CastSession : IDisposable
{
    CastChoice current;
    Task<Bitmap> pending;
    Bitmap latest;
    int epoch, began;
    bool disposed;
    internal bool Active { get { return current!=null; } }
    internal bool Moving { get { return Active && current.Kind!=CastKind.Photo; } }
    internal string Caption { get { return Active ? current.Title : ""; } }
    internal string Error { get; private set; }
    internal int Interval { get { return Active ? current.Interval : 1000; } }
    internal bool Choose(Form owner,string destination)
    {
        if(disposed || Active) return false;
        int oldEpoch=epoch;
        using(var ui=new CastDialog(destination))
        {
            if(ui.ShowDialog(owner)!=DialogResult.OK || oldEpoch!=epoch || disposed) return false;
            return Start(ui.Take());
        }
    }
    internal bool Start(CastChoice source)
    {
        if(source==null) return false;
        if(disposed || Active) { source.Dispose(); return false; }
        current=source;
        Error=null;
        return true;
    }

    // PrintWindow is a synchronous request to another application. At most
    // one request may be outstanding and the UI can always stop the session.
    Bitmap WindowFrame()
    {
        if(pending==null)
        {
            CastChoice grant=current;
            began=Environment.TickCount;
            pending=Task.Run(delegate {
                if(grant.Ended) return null;
                return CastNative.WindowFrame(grant);
            });
        }
        // A responsive window usually finishes in this short budget. Waiting
        // for the following tick instead would add 0.3–1 s of avoidable lag.
        if(pending.Wait(18))
        {
            var done=pending;
            pending=null;
            var frame=done.GetAwaiter().GetResult();
            if(latest!=null) latest.Dispose();
            latest=frame;
        }
        if(unchecked((uint)(Environment.TickCount-began))>3000)
            throw new InvalidOperationException();
        return latest==null ? CastPicture.Blank() : (Bitmap)latest.Clone();
    }

    internal Bitmap Frame()
    {
        if(!Active) return null;
        try
        {
            if(current.Kind==CastKind.Photo) return (Bitmap)current.Photo.Clone();
            if(current.Kind==CastKind.Window) return WindowFrame();
            return CastNative.DesktopFrame(current);
        }
        catch(Exception)
        {
            Error=current.Kind==CastKind.Window
                ? UiLang.T("Вікно недоступне. Розгорніть його й виберіть знову.")
                : UiLang.T("Джерело недоступне. Виберіть його знову.");
            Stop();
            return null;
        }
    }

    public void Stop()
    {
        epoch++;
        if(current!=null) current.Dispose();
        current=null;
        if(pending!=null)
            pending.ContinueWith(delegate(Task<Bitmap> t) {
                if(t.IsFaulted) { var ignored=t.Exception; }
                else if(!t.IsCanceled && t.Result!=null) t.Result.Dispose();
            }, TaskScheduler.Default);
        pending=null;
        if(latest!=null) latest.Dispose();
        latest=null;
    }
    public void Dispose() { Stop(); disposed=true; }
}

internal enum CastKind { Photo, Desktop, Region, Window }

internal sealed class CastChoice : IDisposable
{
    internal CastKind Kind;
    internal CastTarget Target;
    internal Rectangle Region;
    internal bool Fill;
    internal Bitmap Photo;
    internal int Interval=1000;
    internal volatile bool Ended;
    internal string Title { get {
        switch(Kind)
        {
            case CastKind.Photo: return UiLang.T("Фото");
            case CastKind.Desktop: return UiLang.T("Монітор");
            case CastKind.Region: return UiLang.T("Ділянка екрана");
            default: return UiLang.T("Вікно");
        }
    }}
    public void Dispose()
    {
        Ended=true;
        if(Photo!=null) Photo.Dispose();
        Photo=null;
    }
}

internal static class CastPicture
{
    internal const int Side=240;
    internal static Bitmap Blank()
    {
        var bmp=new Bitmap(Side,Side,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(bmp)) g.Clear(Color.Black);
        return bmp;
    }

    internal static void Map(Rectangle input, bool fill, out Rectangle source, out Rectangle dest)
    {
        if(input.Width<=0 || input.Height<=0) throw new ArgumentException();
        int size=Math.Min(input.Width,input.Height);
        if(fill)
        {
            source=new Rectangle(input.X+(input.Width-size)/2,input.Y+(input.Height-size)/2,size,size);
            dest=new Rectangle(0,0,Side,Side);
        }
        else
        {
            source=input;
            double scale=(double)Side/Math.Max(input.Width,input.Height);
            int w=Math.Max(1,(int)Math.Round(input.Width*scale));
            int h=Math.Max(1,(int)Math.Round(input.Height*scale));
            dest=new Rectangle((Side-w)/2,(Side-h)/2,w,h);
        }
    }

    internal static Bitmap Scale(Image image,bool fill)
    {
        Rectangle src,dst;
        Map(new Rectangle(Point.Empty,image.Size),fill,out src,out dst);
        Bitmap result=Blank();
        try {
            using(var g=Graphics.FromImage(result))
            using(var attr=new ImageAttributes())
            {
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                attr.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(image,dst,src.X,src.Y,src.Width,src.Height,GraphicsUnit.Pixel,attr);
            }
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    // Decode the first frame only. Keep two already-scaled images, so the
    // original can be closed immediately and is never resampled in the timer.
    internal static Bitmap[] Load(string path)
    {
        using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            if(stream.Length<=0 || stream.Length>40L*1024*1024) throw new InvalidDataException();
            using(var image=Image.FromStream(stream,false,false))
            {
                if(!(image is Bitmap) || (long)image.Width*image.Height>40000000L)
                    throw new InvalidDataException();
                const int orientation=0x112;
                if(Array.IndexOf(image.PropertyIdList,orientation)>=0)
                {
                    var property=image.GetPropertyItem(orientation);
                    var byCode=new[] { RotateFlipType.RotateNoneFlipNone, RotateFlipType.RotateNoneFlipNone,
                        RotateFlipType.RotateNoneFlipX, RotateFlipType.Rotate180FlipNone, RotateFlipType.RotateNoneFlipY,
                        RotateFlipType.Rotate90FlipX, RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate270FlipX,
                        RotateFlipType.Rotate270FlipNone };
                    if(property!=null && property.Value!=null && property.Value.Length>=2)
                    {
                        int code=BitConverter.ToUInt16(property.Value,0);
                        if(code>=2 && code<=8) image.RotateFlip(byCode[code]);
                    }
                }
                var fit=Scale(image,false);
                try { return new[] { fit,Scale(image,true) }; }
                catch { fit.Dispose(); throw; }
            }
        }
    }
}
