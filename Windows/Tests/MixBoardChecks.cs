using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Web.Script.Serialization;

internal static class MixBoardChecks
{
    static int checks,frames;
    static void Check(bool ok,string name) { if(!ok)throw new Exception(name);checks++; }
    static void Invalid(Action<MixTile> edit)
    {
        var b=MixBoard.Defaults();
        edit(b.Current.Tiles[0]);
        Check(!b.Valid(),"invalid tile");
    }
    static readonly DateTime Day=new DateTime(2026,5,21,10,9,35);

    static long Signature(MixPage page,Dictionary<string,object> data,DateTime now)
    {
        unchecked
        {
            long a=197;
            using(var image=MixArt.Render(page,data,now))
            {
                frames++;
                for(int y=0;y<240;y+=2)
                    for(int x=0;x<240;x+=2)a=37*a+image.GetPixel(x,y).ToArgb();
            }
            return a;
        }
    }

    public static void Main()
    {
        var b=MixBoard.Defaults();
        Check(b.Valid() && !b.Enabled && b.Active==0 && b.Pages.Length==3,"default");
        var ss=new JavaScriptSerializer {MaxJsonLength=16384,RecursionLimit=8};
        var json=ss.Serialize(b);
        Check(!json.Contains("Current") && ss.Deserialize<MixBoard>(json).Valid(),"wire");
        Check(MixBoard.Keys.Length==28 && new HashSet<string>(MixBoard.Keys).Count==28,"unique models");
        Check(MixBoard.Keys[0]=="cpuTemp" && MixBoard.Keys[16]=="fps" && MixBoard.Keys[27]=="sunset","key order");
        Check(Array.IndexOf(MixBoard.Keys,"off")<0,"no hidden cells");
        Check(MixBoard.Titles.Length==28,"labels");
        var copy=b.Copy(); copy.Current.Tiles[0].Key="wind";copy.Pages[1].Background=3;
        Check(ss.Serialize(b)==json && ss.Serialize(copy)!=json,"deep copy");
        copy.Active=3;Check(!copy.Valid(),"bad page");
        copy.Active=0;copy.Pages[1]=null;Check(!copy.Valid(),"null page");
        copy.Pages=null;Check(!copy.Valid(),"missing pages");
        Invalid(t=>t.Color=0x1000000);
        Invalid(t=>t.Color=-1);
        Invalid(t=>t.Key="off");
        Invalid(t=>t.Key=null);
        Invalid(t=>t.Key="weatherCode");
        Invalid(t=>t.Key="Weather");
        Invalid(t=>t.Style=3);
        Invalid(t=>t.Style=-1);
        Invalid(t=>t.W=4); // overlaps date
        Invalid(t=>t.W=0);
        Invalid(t=>t.H=-1);
        Invalid(t=>t.X=Int32.MaxValue);
        Invalid(t=>t.Y=Int32.MinValue);
        Invalid(t=>t.H=Int32.MaxValue);
        var page=new MixPage {Background=0x030818,Tiles=new MixTile[16]};
        for(int i=0;i<16;i++)page.Tiles[i]=new MixTile {X=i%4,Y=i/4,W=1,H=1,Key="clock"};
        Check(page.Valid(),"16 tiles");
        page.Tiles[15].X--;Check(!page.Valid(),"collision");
        page.Tiles=new MixTile[0];Check(!page.Valid(),"empty");
        page.Tiles=new MixTile[17];Check(!page.Valid(),"too many");
        page.Tiles=new MixTile[]{null};Check(!page.Valid(),"null tile");

        var live=MixArt.Demo();
        var tile=new MixTile{X=0,Y=0,H=2,W=2,Key="fps",Color=0x55ebbd};
        page.Tiles=new[]{tile};
        long noFps=Signature(page,null,Day);
        Check(noFps!=Signature(page,live,Day),"fps");
        var extreme=new Dictionary<string,object>{{"fps",double.NaN},{"wind",501},{"weather",700}};
        Check(noFps==Signature(page,extreme,Day),"NaN rejected");
        tile.Key="weather";
        long climate=Signature(page,live,Day);
        Check(Signature(page,extreme,Day)==Signature(page,null,Day),"invalid temperature");
        live["weatherStale"]=true;
        Check(climate!=Signature(page,live,Day),"stale indicator");
        foreach(int code in new[]{0,1,2,3,45,51,71,86,95})
        {
            live["weatherCode"]=code;
            Check(Signature(page,live,Day)!=Signature(page,null,Day),"icon");
        }
        tile.Key="analog";
        Check(Signature(page,null,Day)!=Signature(page,null,Day.AddSeconds(10)),"hands");
        tile.Key="clock";
        Check(Signature(page,null,Day)==Signature(page,null,Day.AddSeconds(10)),"minute only");
        foreach(string key in MixBoard.Keys)
        for(int style=0;style<3;style++)
        for(int w=1;w<=4;w++)
        for(int h=1;h<=4;h++)
        {
            tile.Key=key;tile.Style=style;
            tile.W=w;tile.H=h;tile.X=4-w;tile.Y=4-h;
            tile.Color=style==0?0x030818:style==1?0x90eeef:0xffd044;
            using(var image=MixArt.Render(page,style==1?null:live,Day))
            {
                frames++;
                Check(image.Width==240&&image.Height==240&&image.PixelFormat==PixelFormat.Format32bppArgb,"format");
                int bg=Color.FromArgb(3,8,24).ToArgb();
                Check(image.GetPixel(tile.X*60,239).ToArgb()==bg && image.GetPixel(239,tile.Y*60).ToArgb()==bg,"bounds");
            }
        }
        Console.WriteLine("PASS {0} board checks, {1} widget frames in 28 types, all 16 dimensions and 3 styles.",checks,frames);
    }
}
