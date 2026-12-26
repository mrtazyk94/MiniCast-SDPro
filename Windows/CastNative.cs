using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

internal sealed class CastTarget
{
    internal string Name, Device;
    internal IntPtr Handle;
    internal Rectangle Bounds;
    internal uint ProcessId,ThreadId;
    public override string ToString() { return Name; }
}

internal static class CastNative
{
    [StructLayout(LayoutKind.Sequential)]
    struct Box
    {
        public int Left,Top,Right,Bottom;
        public Rectangle Bounds { get { return Rectangle.FromLTRB(Left,Top,Right,Bottom); } }
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Monitor
    {
        public int Size;
        public Box Full,Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Device;
    }
    delegate bool MonitorCallback(IntPtr handle,IntPtr dc,IntPtr rect,IntPtr state);
    delegate bool WindowCallback(IntPtr handle,IntPtr state);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr rect,MonitorCallback callback,IntPtr state);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr handle,ref Monitor info);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowCallback callback,IntPtr state);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int length);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Box box);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd,IntPtr dc,uint flags);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,uint id,out uint value,int size);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc,int mode);
    [DllImport("gdi32.dll")] static extern bool SetBrushOrgEx(IntPtr dc,int x,int y,IntPtr old);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr dst,int x,int y,int w,int h,
        IntPtr src,int sx,int sy,int sw,int sh,uint rop);

    // Limit physical-pixel coordinates to the capture or selection call. Keep
    // the rest of the WinForms application in its existing DPI context.
    internal sealed class Pixels : IDisposable
    {
        readonly IntPtr original;
        public Pixels()
        {
            original=SetThreadDpiAwarenessContext(new IntPtr(-3));
            if(original==IntPtr.Zero) throw new InvalidOperationException();
        }
        public void Dispose(){ SetThreadDpiAwarenessContext(original); }
    }
    static Monitor ReadMonitor(IntPtr handle)
    {
        var result=new Monitor { Size=Marshal.SizeOf(typeof(Monitor)) };
        if(!GetMonitorInfo(handle,ref result)) return default(Monitor);
        return result;
    }
    internal static List<CastTarget> Monitors()
    {
        using(new Pixels())
        {
            var list=new List<CastTarget>();
            EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,delegate(IntPtr handle,IntPtr dc,IntPtr r,IntPtr state) {
                Monitor m=ReadMonitor(handle);
                var b=m.Full.Bounds;
                if(m.Device!=null && b.Width>0 && b.Height>0)
                    list.Add(new CastTarget { Handle=handle,Device=m.Device,Bounds=b,
                        Name=UiLang.T("Монітор ")+(list.Count+1)+"   ·   "+b.Width+" × "+b.Height+
                            ((m.Flags&1)!=0 ? UiLang.T("   ·   основний") : "") });
                return true;
            },IntPtr.Zero);
            return list;
        }
    }
    static bool Visible(IntPtr handle)
    {
        uint cloaked;
        return IsWindowVisible(handle) && !IsIconic(handle) &&
            (DwmGetWindowAttribute(handle,14,out cloaked,4)!=0 || cloaked==0);
    }
    internal static List<CastTarget> Windows()
    {
        uint self;
        using(var process=Process.GetCurrentProcess()) self=(uint)process.Id;
        var list=new List<CastTarget>();
        EnumWindows(delegate(IntPtr h,IntPtr state) {
            uint pid;
            uint tid=GetWindowThreadProcessId(h,out pid);
            if(tid==0 || pid==self || pid==0 || !Visible(h)) return true;
            var text=new StringBuilder(256);
            if(GetWindowText(h,text,text.Capacity)>0 && !String.IsNullOrWhiteSpace(text.ToString()))
                list.Add(new CastTarget { Name=text.ToString(),Handle=h,ProcessId=pid,ThreadId=tid });
            return true;
        },IntPtr.Zero);
        return list;
    }
    static void CheckWindow(CastTarget t)
    {
        uint pid;
        if(GetWindowThreadProcessId(t.Handle,out pid)!=t.ThreadId || pid!=t.ProcessId || !Visible(t.Handle))
            throw new InvalidOperationException();
    }
    internal static Bitmap WindowFrame(CastChoice choice)
    {
        using(new Pixels())
        {
            var target=choice.Target;
            CheckWindow(target);
            Box box;
            if(!GetWindowRect(target.Handle,out box)) throw new InvalidOperationException();
            var size=box.Bounds.Size;
            if(size.Width<2 || size.Height<2 || (long)size.Width*size.Height>24000000L)
                throw new InvalidOperationException();
            using(var frame=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppRgb))
            {
                using(var g=Graphics.FromImage(frame))
                {
                    g.Clear(Color.Black);
                    var dc=g.GetHdc();
                    try {
                        // PW_RENDERFULLCONTENT. Never substitute the surrounding desktop.
                        if(choice.Ended || !PrintWindow(target.Handle,dc,2))
                            throw new InvalidOperationException();
                    }
                    finally { g.ReleaseHdc(dc); }
                }
                if(choice.Ended) throw new OperationCanceledException();
                CheckWindow(target);
                return CastPicture.Scale(frame,choice.Fill);
            }
        }
    }

    static void CheckScreen(CastTarget target,Rectangle area)
    {
        Monitor monitor=ReadMonitor(target.Handle);
        if(monitor.Device==null || monitor.Device!=target.Device || monitor.Full.Bounds!=target.Bounds ||
            area.Width<=0 || area.Height<=0 || !target.Bounds.Contains(area))
            throw new InvalidOperationException();
    }

    internal static Bitmap DesktopFrame(CastChoice choice)
    {
        using(new Pixels())
        {
            Rectangle area=choice.Kind==CastKind.Region ? choice.Region : choice.Target.Bounds;
            CheckScreen(choice.Target,area);
            Rectangle src,dst;
            CastPicture.Map(area,choice.Fill,out src,out dst);
            // Scale directly into a small RGB buffer. Never copy pixels beyond
            // the selected rectangle, even transiently, for region sharing.
            using(var frame=new Bitmap(240,240,PixelFormat.Format32bppRgb))
            {
                using(var g=Graphics.FromImage(frame))
                {
                    g.Clear(Color.Black);
                    var dest=g.GetHdc();
                    try {
                        var desktop=GetDC(IntPtr.Zero);
                        if(desktop==IntPtr.Zero) throw new InvalidOperationException();
                        try {
                            SetStretchBltMode(dest,4); // HALFTONE
                            SetBrushOrgEx(dest,0,0,IntPtr.Zero);
                            if(!StretchBlt(dest,dst.X,dst.Y,dst.Width,dst.Height,desktop,
                                src.X,src.Y,src.Width,src.Height,0x00CC0020)) throw new InvalidOperationException();
                        }
                        finally { ReleaseDC(IntPtr.Zero,desktop); }
                    }
                    finally { g.ReleaseHdc(dest); }
                }
                CheckScreen(choice.Target,area);
                return CastPicture.Scale(frame,false);
            }
        }
    }
}
