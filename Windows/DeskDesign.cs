using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Web.Script.Serialization;

// One independently editable layout per design. Save a complete snapshot only on Apply.
internal sealed class DeskDesign
{
    public int Style, Background;
    public bool TintValues;
    public string[] Keys;
    public int[] Colors;

    internal static string[] Styles {get{return StylesText.Current;}}
    static readonly UiLang.Names StylesText=new UiLang.Names(new[]{ "Пульс", "Плитки", "Фокус", "Орбіта", "Гра" });
    internal static string[] Themes {get{return ThemesText.Current;}}
    static readonly UiLang.Names ThemesText=new UiLang.Names(new[]{ "Лагуна", "Ірис", "Бурштин", "М’ята", "Папір", "Графіт" });
    internal static readonly int[][] Palettes = {
        new[] { 0x0A1B23, 0x55EBB7, 0xFFBF62, 0x55EBB7, 0x65BFFF, 0xFFBF62, 0xF3FAFF },
        new[] { 0x17152C, 0xC6A1FF, 0xFF9FBA, 0x55E4DE, 0xFFD366, 0xC6A1FF, 0xF2EFFB },
        new[] { 0x071923, 0xFFB361, 0xFFF3D8, 0x9FC5FF, 0x72EED6, 0xFFB361, 0xFFF3D8 },
        new[] { 0x071D1B, 0x4FF2C0, 0x7FBBFF, 0xFFD169, 0xFF91A1, 0x4FF2C0, 0xE8FFF9 },
        new[] { 0xF2F5FA, 0x1552AD, 0xB43F2A, 0x15775B, 0x6741BF, 0xA04173, 0x1F3046 },
        new[] { 0x101113, 0xFFFFFF, 0xC5C7CB, 0xE8FD6B, 0xC5C7CB, 0xFFFFFF, 0xE8FD6B }
    };
    static readonly string[][] Presets = {
        new[] { "time", "cpuTemp", "ssdTemp", "cpu", "gpu", "ram" },
        new[] { "cpuTemp", "ssdTemp", "cpu", "gpu", "ram", "time" },
        new[] { "cpuTemp", "ssdTemp", "time", "cpu", "gpu", "ram" },
        new[] { "cpu", "gpu", "ram", "cpuTemp", "ssdTemp", "time" },
        new[] { "fps", "cpuTemp", "ssdTemp", "cpu", "gpu", "ram" }
    };

    internal static DeskDesign Default(int style)
    {
        var d = new DeskDesign { Style=style, Keys=(string[])Presets[style].Clone() };
        if (style==4)
        {
            d.Background=0x101113;
            d.Colors=new[] { 0xE8FD6B, 0x5EE8BC, 0xFFB56B, 0x68CFFF, 0xC9A1FF, 0xFF839B };
        }
        else
        {
            d.Colors=new int[6];
            d.UseTheme(style);
        }
        return d;
    }

    internal void UseTheme(int theme)
    {
        var palette = Palettes[theme];
        Background = palette[0];
        var order = Style == 0 ? new[] { 6, 1, 2, 3, 4, 5 } :
                    Style == 2 ? new[] { 1, 2, 6, 3, 4, 5 } : new[] { 1, 2, 3, 4, 5, 6 };
        for (int i=0; i<6; i++) Colors[i] = palette[order[i]];
    }

    internal void Swap(int a, int b)
    {
        string key = Keys[a]; Keys[a] = Keys[b]; Keys[b] = key;
        int color = Colors[a]; Colors[a] = Colors[b]; Colors[b] = color;
    }

    internal DeskDesign Copy()
    {
        return new DeskDesign { Style=Style, Background=Background, TintValues=TintValues,
            Keys=(string[])Keys.Clone(), Colors=(int[])Colors.Clone() };
    }

    internal bool Visible()
    {
        return Array.Exists(Keys, delegate(string key) { return key != "off"; });
    }

    internal bool Valid(int index)
    {
        if (Style != index || Background < 0 || Background > 0xffffff ||
            Keys == null || Keys.Length != 6 || Colors == null || Colors.Length != 6) return false;
        for (int i=0; i<6; i++)
            if (Colors[i]<0 || Colors[i]>0xffffff || Array.IndexOf(DeskMetrics.Keys, Keys[i])<0) return false;
        return Visible();
    }
}

// A clock's selection lives for one connected session, outside the saved DeskBook.
internal sealed class DeskSelection
{
    internal static readonly DeskSelection Local = new DeskSelection(null,null);
    internal readonly int Layout, Game;
    internal bool Controlled { get { return Layout>=0 || Game>=0; } }

    // Accept JSON integers only. Missing, invalid and -1 values fall back independently.
    internal DeskSelection(object layout, object game)
    {
        Layout=layout is int && (int)layout>=0 && (int)layout<=4 ? (int)layout : -1;
        Game=game is int && ((int)game==0 || (int)game==1) ? (int)game : -1;
    }

    internal string EditorHint
    {
        get
        {
            if (!Controlled) return null;
            string design=Layout<0 ? "" : UiLang.Text("«","“")+DeskDesign.Styles[Layout]+UiLang.Text("»","”");
            string game=Game<0 ? "" : (Game==0 ? UiLang.T("«Гра» вручну") : UiLang.T("«Гра» за FPS"));
            return UiLang.T("Керує годинник · ")+design+(Layout>=0 && Game>=0 ? " · " : "")+game+
                UiLang.T("\nВи редагуєте налаштування цього ПК.");
        }
    }
}

internal sealed class DeskBook
{
    const int CurrentVersion=2, LegacyCount=4;
    public int Version, Active;
    public bool AutoGame=true;
    public DeskDesign[] Designs;
    // A v2 document is byte-compatible with Live 0.10 until the builder is used.
    internal MixBoard Board;
    internal bool Custom {get{return Board!=null&&Board.Enabled;}}
    internal void SetBoard(MixBoard board){
        Board=board;Version=board==null?CurrentVersion:3;
    }
    internal DeskDesign Current { get { return Designs[Active]; } }

    // A layout that already contains FPS is an explicit choice and stays visible.
    internal DeskDesign ForDisplay(bool hasGame, DeskSelection clock=null)
    {
        var selected=clock!=null && clock.Layout>=0 ? Designs[clock.Layout] : Current;
        bool automatic=clock!=null && clock.Game>=0 ? clock.Game==1 : AutoGame;
        return hasGame && automatic && Array.IndexOf(selected.Keys, "fps")<0 ? Designs[4] : selected;
    }

    internal static DeskBook Defaults()
    {
        var b = new DeskBook { Version=CurrentVersion, Designs=new DeskDesign[DeskDesign.Styles.Length] };
        for (int i=0; i<b.Designs.Length; i++) b.Designs[i] = DeskDesign.Default(i);
        return b;
    }

    internal DeskBook Copy()
    {
        var b = new DeskBook { Version=Version, Active=Active, AutoGame=AutoGame, Designs=new DeskDesign[Designs.Length] };
        b.Board=Board==null?null:Board.Copy();
        for (int i=0; i<Designs.Length; i++) b.Designs[i]=Designs[i].Copy();
        return b;
    }

    internal bool Valid() {
        return (Board==null?Version==CurrentVersion:Version==3&&Board.Valid()) && ValidLayouts(DeskDesign.Styles.Length);
    }

    bool ValidLayouts(int count)
    {
        if (Designs == null || Designs.Length != count || Active<0 || Active>=count) return false;
        for (int i=0; i<Designs.Length; i++)
            if (Designs[i] == null || !Designs[i].Valid(i)) return false;
        return true;
    }

    static DeskBook Read(string path)
    {
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length <= 16384)
            {
                string raw=File.ReadAllText(path,Encoding.UTF8);
                if(raw.Contains("__type"))return null;
                if(raw.Contains("\"Board\""))return LayoutWire.Decode(raw);
                return new JavaScriptSerializer { MaxJsonLength=16384, RecursionLimit=8 }.Deserialize<DeskBook>(raw);
            }
        }
        catch (Exception) { }
        return null;
    }

    internal static DeskBook Load(string path)
    {
        var b=Read(path);
        return b!=null && b.Valid() ? b : Defaults();
    }

    // Upgrade in memory. Saving the separate v2 file remains an explicit editor action.
    internal static DeskBook LoadLegacy(string path)
    {
        var old=Read(path);
        var upgraded=Defaults();
        if (old==null || old.Version!=1 || !old.ValidLayouts(LegacyCount)) return upgraded;
        foreach (var d in old.Designs)
            if (Array.IndexOf(d.Keys,"fps")>=0) return upgraded;
        upgraded.Active=old.Active;
        Array.Copy(old.Designs,upgraded.Designs,LegacyCount);
        return upgraded;
    }

    internal void Save(string path)
    {
        if (!Valid() || string.IsNullOrEmpty(path)) throw new InvalidDataException();
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, LayoutWire.Encode(this), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

internal sealed class DeskReading
{
    public string Label, Value, Unit;
    public double Fraction;
    internal DeskReading(string label, string value, string unit, double fraction)
    { Label=label; Value=value; Unit=unit; Fraction=fraction; }
}

internal static class DeskMetrics
{
    internal static readonly string[] Keys = {
        "off", "cpuTemp", "ssdTemp", "gpuTemp", "cpu", "gpu", "ram", "ramUsed", "ramFree", "ramTotal",
        "diskFree", "battery", "netIn", "netOut", "uptime", "time", "date", "fps"
    };
    internal static string[] Titles {get{return TitlesText.Current;}}
    static readonly UiLang.Names TitlesText=new UiLang.Names(new[]{
        "Приховати", "Температура CPU", "Температура SSD", "Температура GPU",
        "Завантаження CPU", "Завантаження GPU", "Пам’ять RAM, %", "Зайнято RAM", "Вільно RAM",
        "Усього RAM", "Вільно на диску ОС", "Заряд батареї", "Мережа · прийом", "Мережа · віддача",
        "Час роботи ПК", "Час із секундами", "Дата", "FPS у грі"
    });
    static string[] Labels {get{return LabelsText.Current;}}
    static readonly UiLang.Names LabelsText=new UiLang.Names(new[]{
        "", "CPU", "SSD", "GPU", "CPU", "GPU", "RAM", "ЗАЙНЯТО", "ВІЛЬНО", "RAM",
        "ДИСК ОС", "ЗАРЯД", "ПРИЙОМ", "ВІДДАЧА", "СИСТЕМА", "ЧАС", "ДАТА", "FPS"
    });
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static double? Number(Dictionary<string,object> data, string key)
    {
        object value;
        double number;
        if (data!=null && data.TryGetValue(key, out value) && value!=null &&
            Double.TryParse(Convert.ToString(value,Inv), NumberStyles.Float, Inv, out number) &&
            !Double.IsInfinity(number) && !Double.IsNaN(number)) return number;
        return null;
    }

    internal static DeskReading Read(string key, Dictionary<string,object> data, DateTime now)
    {
        int i = Array.IndexOf(Keys,key);
        if (i<=0) return new DeskReading("","","",-1);
        string title=Labels[i];
        if (key=="time" || key=="date")
            return new DeskReading(title, now.ToString(key=="time" ? "HH:mm:ss" : "dd.MM",Inv),"",-1);
        if (key=="fps")
        {
            var fps=Number(data,key);
            string shown=fps.HasValue && fps.Value>=0 && fps.Value<=9999 ? fps.Value.ToString("0",Inv) : "—";
            return new DeskReading(title,shown,"",-1);
        }
        bool temp=key.EndsWith("Temp", StringComparison.Ordinal);
        bool network=key=="netIn" || key=="netOut";
        bool memory=key=="ramUsed" || key=="ramFree" || key=="ramTotal" || key=="diskFree";
        bool uptime=key=="uptime";
        string unit=temp ? "°C" : memory ? UiLang.T("ГіБ") : network ? UiLang.T("КіБ/с") : uptime ? "" : "%";
        double? n=key=="ramFree" ? Number(data,"ramTotal") - Number(data,"ramUsed") : Number(data,key);
        double max=0;
        if (temp) max=100;
        else if (memory && key!="ramTotal") max=Number(data, key=="diskFree" ? "diskTotal" : "ramTotal") ?? 0;
        else if (!network && !uptime && !memory) max=100;
        if (!n.HasValue || n.Value<(temp ? -20 : 0) || n.Value>(temp ? 150 : memory || network || uptime ? 1e12 : 100))
            return new DeskReading(title,"—",unit,-1);
        double raw=n.Value, fraction=max>0 ? Math.Max(0,Math.Min(1,raw/max)) : -1;
        string format="0";
        if (uptime)
        {
            long minutes=(long)raw;
            string value=minutes>=1440 ? (minutes/1440)+UiLang.T("д ")+(minutes/60%24).ToString("00")+UiLang.T("г") :
                (minutes/60)+UiLang.T("г ")+(minutes%60).ToString("00")+UiLang.T("хв");
            return new DeskReading(title,value,"",-1);
        }
        if (network || memory)
        {
            if (network && raw>=1024) { unit=UiLang.T("МіБ/с"); raw/=1024; }
            if (raw>=1024) { unit=network ? UiLang.T("ГіБ/с") : UiLang.T("ТіБ"); raw/=1024; }
            if (raw<100 && (!network || unit!=UiLang.T("КіБ/с"))) format="0.#";
        }
        return new DeskReading(title,raw.ToString(format,Inv),unit,fraction);
    }
}
