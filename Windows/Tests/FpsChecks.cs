using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;

internal static class FpsChecks
{
    static int checks;
    static void Expect(bool value, string name)
    {
        if (!value) throw new Exception(name);
        checks++;
    }

    const int Stride=512, Offset=96;
    static void Entry(MemoryMappedViewAccessor view, int slot, uint pid, string name, uint start, uint end, uint frames)
    {
        long p=Offset+slot*Stride;
        view.Write(p,pid);
        byte[] b=Encoding.ASCII.GetBytes(name+"\0");
        view.WriteArray(p+4,b,0,b.Length);
        view.Write(p+264,0x10007u);
        view.Write(p+268,start);
        view.Write(p+272,end);
        view.Write(p+276,frames);
    }

    static void Main()
    {
        using(var map=MemoryMappedFile.CreateNew(null,8192))
        using(var write=map.CreateViewAccessor(0,0,MemoryMappedFileAccess.ReadWrite))
        using(var read=map.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read))
        {
            var tracker=new RtssFps.Tracker();
            RtssFps.State status;
            Expect(!tracker.Read(read,41,1000,out status).HasValue && status==RtssFps.State.Unsupported,"blank mapping");
            write.Write(0,0x52545353u); write.Write(4,0x20015u);
            write.Write(8,Stride); write.Write(12,Offset); write.Write(16,5);
            Entry(write,3,41,@"C:\Games\Game.exe",3000,4000,30);
            Entry(write,0,23,"Other.exe",2000,3000,80);
            Expect(!tracker.Read(read,41,1000,out status).HasValue,"ignore stale sample at startup");
            Expect(!tracker.Read(read,41,1250,out status).HasValue,"no duplicate at startup");
            Entry(write,3,41,@"C:\Games\Game.exe",4000,5000,144);
            Expect(tracker.Read(read,41,2000,out status)==144 && status==RtssFps.State.Ready,"foreground PID above 100");
            Expect(tracker.Read(read,41,2910,out status)==144,"short sampling hold");
            Entry(write,3,41,"Game.exe",5000,6250,75);
            Expect(tracker.Read(read,41,3000,out status)==60,"actual measurement duration");
            Expect(!tracker.Read(read,41,7000,out status).HasValue,"no stale values when app stops");
            Entry(write,3,41,"Game.exe",6250,7250,144);
            Expect(tracker.Read(read,41,8000,out status)==144,"resumed");
            Expect(!tracker.Read(read,23,8000,out status).HasValue,"reset on foreground switch");
            Entry(write,0,23,"Other.exe",4000,5000,66);
            Expect(tracker.Read(read,23,9000,out status)==66,"multiple RTSS entries");
            Expect(!tracker.Read(read,0,9050,out status).HasValue,"no foreground");
            Entry(write,3,41,"Game.exe",0xfffff830,0xfffffe0c,70);
            tracker.Read(read,41,10000,out status);
            Entry(write,3,41,"Game.exe",0xfffffe0c,500,61);
            Expect(tracker.Read(read,41,11000,out status)==61,"32-bit milliseconds wrap");
            Entry(write,3,41,"Game.exe",0,800,150);
            Expect(!tracker.Read(read,41,11500,out status).HasValue,"uninitialized interval");
            Entry(write,3,41,"Game.exe",1000,1000,100);
            Expect(!tracker.Read(read,41,11800,out status).HasValue,"zero duration");
            Entry(write,3,41,"Game.exe",1000,2000,uint.MaxValue);
            Expect(!tracker.Read(read,41,12100,out status).HasValue,"invalid count");
            Entry(write,3,41,@"C:\Folder\MsEdGe.EXE",2000,3000,120);
            Expect(!tracker.Read(read,41,13100,out status).HasValue,"exclude browsers");
            Entry(write,3,41,@"C:\Folder\MsEdGe.EXE",3000,4000,120);
            Expect(!tracker.Read(read,41,14100,out status).HasValue,"ignore browser updates");
            Entry(write,3,41,"Game.exe",4000,5000,90);
            tracker.Read(read,41,14200,out status);
            Entry(write,3,41,"Game.exe",5000,6000,90);
            write.Write(Offset+3*Stride+264,0x10000u);
            Expect(!tracker.Read(read,41,15300,out status).HasValue,"missing rendering API");
            foreach(int idx in new[] { 0, 4, 8, 12, 16 }) {
                uint old=write.ReadUInt32(idx);
                write.Write(idx,uint.MaxValue);
                Expect(!tracker.Read(read,41,16000,out status).HasValue && status==RtssFps.State.Unsupported,"bad metadata "+idx);
                write.Write(idx,old);
            }
        }
        var book=DeskBook.Defaults();
        Expect(book.ForDisplay(false)==book.Current && book.ForDisplay(true).Style==4 && book.Active==0,"temporary automatic switch");
        book.AutoGame=false;
        Expect(book.Copy().ForDisplay(true).Style==0,"disable automatic mode");
        book.AutoGame=true; book.Current.Keys[2]="fps";
        Expect(book.ForDisplay(true)==book.Current,"respect custom FPS layout");
        book.Active=4;
        Expect(book.ForDisplay(false).Style==4,"respect explicit game layout");
        Console.WriteLine("PASS {0} FPS checks",checks);
    }
}
