using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;

// Documented RTSSSharedMemoryV2 mapping, read only. No access to game memory.
// Use the foreground process only. No game names or process IDs leave this reader.
internal static class RtssFps
{
    const uint Signature=0x52545353;
    internal enum State { NotRunning, Waiting, Ready, Denied, Unsupported }
    internal static State Status { get; private set; }
    static readonly Tracker Live = new Tracker();

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("kernel32.dll")] static extern ulong GetTickCount64();

    static readonly HashSet<string> Desktop = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        "dwm.exe","explorer.exe","shellexperiencehost.exe","searchhost.exe","startmenuexperiencehost.exe",
        "textinputhost.exe","lockapp.exe","systemsettings.exe",
        "chrome.exe","msedge.exe","msedgewebview2.exe","firefox.exe","brave.exe","opera.exe",
        "vivaldi.exe","opera_gx.exe","browser.exe","steam.exe","steamwebhelper.exe","discord.exe",
        "epicgameslauncher.exe","epicwebhelper.exe","battle.net.exe","riotclientux.exe","gamebar.exe",
        "xboxpcapp.exe","obs32.exe","obs64.exe","wallpaper32.exe","wallpaper64.exe",
        "vlc.exe","mpc-hc64.exe","wmplayer.exe","desktopoverlayhost.exe","desktopoverlayhost64.exe",
        "minicastlive.exe","rtss.exe","msiafterburner.exe","codex.exe"
    };

    internal sealed class Tracker
    {
        uint process, stamp;
        ulong changedAt;
        bool advancing;

        internal void Reset()
        {
            process=stamp=0;
            advancing=false;
        }

        // RTSS time origins can differ from the OS tick counter, especially after sleep.
        // Observe a changing measurement end time and use only local time for freshness.
        internal double? Read(MemoryMappedViewAccessor v, uint target, ulong now, out State status)
        {
            status=State.Unsupported;
            if (v.Capacity<36 || v.ReadUInt32(0)!=Signature) { Reset(); return null; }
            uint version=v.ReadUInt32(4), stride=v.ReadUInt32(8), offset=v.ReadUInt32(12), count=v.ReadUInt32(16);
            if (version<0x20000 || version>=0x30000 || stride<284 || offset<36 || count>4096 ||
                stride>1024*1024 || (long)offset+(long)count*stride>v.Capacity)
            { Reset(); return null; }

            status=State.Waiting;
            if (target==0) { Reset(); return null; }
            for (uint i=0;i<count;i++)
            {
                long row=offset+(long)i*stride;
                if (v.ReadUInt32(row)!=target) continue;
                uint flags=v.ReadUInt32(row+264);
                if ((flags & (version>=0x2000a ? 0xffffu : 0x01111110u))==0) continue;
                var bytes=new byte[260];
                v.ReadArray(row+4,bytes,0,bytes.Length);
                int n=Array.IndexOf(bytes,(byte)0);
                if (n<0) n=bytes.Length;
                string name=Encoding.Default.GetString(bytes,0,n).Replace('/','\\');
                name=name.Substring(name.LastIndexOf('\\')+1);
                if (name.Length==0 || Desktop.Contains(name)) continue;

                uint end=v.ReadUInt32(row+272), start=v.ReadUInt32(row+268), frames=v.ReadUInt32(row+276);
                uint span=unchecked(end-start);
                // Ignore partial updates or recycled entries. FPS is an interval measurement.
                if (target!=v.ReadUInt32(row) || end!=v.ReadUInt32(row+272) || start!=v.ReadUInt32(row+268) ||
                    frames!=v.ReadUInt32(row+276) || v.ReadUInt32(0)!=Signature) continue;
                if (process!=target || now<changedAt || now-changedAt>3500 || unchecked(end-stamp)>0x7fffffffu)
                {
                    process=target;
                    stamp=end;
                    changedAt=now;
                    advancing=false;
                    return null;
                }
                if (stamp!=end)
                {
                    stamp=end;
                    changedAt=now;
                    advancing=true;
                }
                if (!advancing || start==0 || span<100 || span>5000 || frames==0) return null;
                double fps=1000.0*frames/span;
                if (fps>9999) return null;
                status=State.Ready;
                return fps;
            }
            Reset();
            return null;
        }
    }

    internal static double? ReadFor(uint pid)
    {
        try
        {
            using(var map=MemoryMappedFile.OpenExisting("RTSSSharedMemoryV2",MemoryMappedFileRights.Read))
            using(var view=map.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read))
            {
                State state;
                var fps=Live.Read(view,pid,GetTickCount64(),out state);
                Status=state;
                return fps;
            }
        }
        catch(FileNotFoundException) { Status=State.NotRunning; }
        catch(UnauthorizedAccessException) { Status=State.Denied; }
        catch(Exception) { Status=State.Unsupported; }
        Live.Reset();
        return null;
    }

    internal static void Sample(Dictionary<string,object> values)
    {
        uint pid=0;
        IntPtr h=GetForegroundWindow();
        if (h!=IntPtr.Zero) GetWindowThreadProcessId(h,out pid);
        values["fps"]=ReadFor(pid);
    }

    internal static string InstalledPath()
    {
        foreach (var special in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
        {
            string root=Environment.GetFolderPath(special);
            if (String.IsNullOrEmpty(root)) continue;
            string path=Path.Combine(root,"RivaTuner Statistics Server","RTSS.exe");
            if (File.Exists(path)) return path;
        }
        return null;
    }

    // Only reached via the user's explicit button click. RTSS handles its own normal UAC prompt.
    internal static bool Start()
    {
        string path=InstalledPath();
        if (path==null) return false;
        using (Process p=Process.Start(new ProcessStartInfo(path) {
            WorkingDirectory=Path.GetDirectoryName(path), UseShellExecute=true, WindowStyle=ProcessWindowStyle.Hidden
        })) { }
        return true;
    }
}
