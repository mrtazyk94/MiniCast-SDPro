using System;

// Data shared with the Android editor. Public fields form the wire format.
// Grid coordinates are in 60-pixel cells. A rectangle always stays on one page.
internal sealed class MixTile
{
    public string Key;
    public int X,Y,W,H,Color,Style;

    internal MixTile Copy() { return (MixTile)MemberwiseClone(); }
}

internal sealed class MixPage
{
    public int Background;
    public MixTile[] Tiles;

    internal MixPage Copy()
    {
        return new MixPage { Background=Background, Tiles=Array.ConvertAll(Tiles,t=>t.Copy()) };
    }

    internal bool Valid()
    {
        if (Background<0 || Background>0xffffff || Tiles==null || Tiles.Length<1 || Tiles.Length>16) return false;
        int used=0;
        foreach (var t in Tiles)
        {
            if (t==null || t.Color<0 || t.Color>0xffffff || t.Style<0 || t.Style>2 ||
                t.X<0 || t.X>3 || t.Y<0 || t.Y>3 || t.W<1 || t.W>4-t.X || t.H<1 || t.H>4-t.Y ||
                Array.IndexOf(MixBoard.Keys,t.Key)<0) return false;

            int row=((1<<t.W)-1)<<t.X;
            for (int y=t.Y;y<t.Y+t.H;y++)
            {
                int region=row<<(4*y);
                if ((used&region)!=0) return false;
                used|=region;
            }
        }
        return true;
    }
}

internal sealed class MixBoard
{
    public bool Enabled;
    public int Active;
    public MixPage[] Pages;

    internal MixPage Current { get { return Pages[Active]; } }
    internal MixBoard Copy()
    {
        return new MixBoard { Enabled=Enabled,Active=Active,Pages=Array.ConvertAll(Pages,p=>p.Copy()) };
    }
    internal bool Valid()
    {
        return Active>=0 && Active<3 && Pages!=null && Pages.Length==3 && Array.TrueForAll(Pages,p=>p!=null && p.Valid());
    }

    static readonly string[] MoreKeys={"clock","analog","weekday","weather","feels","humidity","wind","low","high","sunrise","sunset"};
    static readonly string[] MoreUk={
        "Час без секунд","Стрілочний годинник","День тижня","Погода й температура","Відчувається як",
        "Вологість","Швидкість вітру","Мінімум за день","Максимум за день","Схід сонця","Захід сонця"
    };
    static readonly string[] MoreEn={
        "Time without seconds","Analog clock","Day of week","Weather and temperature","Feels like",
        "Humidity","Wind speed","Daily low","Daily high","Sunrise","Sunset"
    };
    // In the free grid empty space replaces the old hidden-slot option.
    static string[] IncludeExtra(string[] desk,string[] extra)
    {
        string[] all=new string[desk.Length-1+extra.Length];
        Array.Copy(desk,1,all,0,desk.Length-1);
        extra.CopyTo(all,desk.Length-1);
        return all;
    }
    internal static readonly string[] Keys=IncludeExtra(DeskMetrics.Keys,MoreKeys);
    internal static string[] Titles { get { return IncludeExtra(DeskMetrics.Titles,UiLang.English ? MoreEn : MoreUk); } }

    internal static MixBoard Defaults()
    {
        return new MixBoard { Enabled=false,Active=0,Pages=new[]{Preset(0),Preset(1),Preset(2)} };
    }
    static MixTile Tile(string key,int x,int y,int w,int h,int color,int style)
    {
        return new MixTile {Key=key,X=x,Y=y,W=w,H=h,Color=color,Style=style};
    }
    static MixPage Page(int background,params MixTile[] tiles)
    {
        return new MixPage {Background=background,Tiles=tiles};
    }
    internal static MixPage Preset(int index)
    {
        switch(index)
        {
            case 0:return Page(0x0A1521,
                Tile("time",0,0,3,1,0xBAFFEA,1),
                Tile("date",3,0,1,1,0x8ED3FF,0),
                Tile("weather",0,1,2,2,0x78CEFF,0),
                Tile("fps",2,1,2,2,0x81F4C3,2),
                Tile("cpuTemp",0,3,1,1,0xFFBD72,0),
                Tile("gpuTemp",1,3,1,1,0xFF9DA4,0),
                Tile("cpu",2,3,1,1,0x8BD7FF,0),
                Tile("gpu",3,3,1,1,0xC6A4FF,0));
            case 1:return Page(0xF5F1E7,
                Tile("analog",0,0,3,3,0xBE4524,1),
                Tile("weekday",3,0,1,1,0x143747,2),
                Tile("date",3,1,1,1,0x143747,0),
                Tile("humidity",3,2,1,1,0x046058,0),
                Tile("weather",0,3,2,1,0x123B4C,2),
                Tile("sunrise",2,3,1,1,0xC05D00,0),
                Tile("sunset",3,3,1,1,0x984C70,0));
            case 2:return Page(0x121118,
                Tile("fps",0,0,2,2,0xE2FC6B,2),
                Tile("clock",2,0,2,1,0xFFFFFF,1),
                Tile("ram",2,1,2,1,0xFF8DA7,0),
                Tile("cpuTemp",0,2,2,1,0x67E8C4,0),
                Tile("gpuTemp",2,2,2,1,0xFFB96F,0),
                Tile("cpu",0,3,2,1,0x75C8FE,0),
                Tile("gpu",2,3,2,1,0xBE9AFF,0));
            default:throw new ArgumentOutOfRangeException("index");
        }
    }
}
