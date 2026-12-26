using System;
using System.Drawing;
using System.Drawing.Text;
using System.Drawing.Drawing2D;
using System.Globalization;

// Native approximate preview of the five LCD faces. Never substitute sample readings.
internal sealed class ClockPreview
{
    internal static string[] Faces {get{return FacesText.Current;}}
    static readonly UiLang.Names FacesText=new UiLang.Names(new[]{"Цифри","Стрілки","Погода","Сонце","Фліп"});
    internal static string[] Themes {get{return ThemesText.Current;}}
    static readonly UiLang.Names ThemesText=new UiLang.Names(new[]{"М’ята","Океан","Бурштин","Світла"});
    internal static readonly int[][] Colors={
        new[]{0x061917,0x103431,0xf3fff9,0x9cbdb7,0x50f1bc,0xffd17c},
        new[]{0x091730,0x152b50,0xf2f8ff,0x90b5de,0x67c9ff,0xffd084},
        new[]{0x21110e,0x402420,0xfff7e9,0xd4aa96,0xff934d,0xffde80},
        new[]{0xf2f4f0,0xe3eae6,0x152627,0x57706c,0x007660,0xca6000}
    };
    internal static Color Hex(int v) {return Color.FromArgb(v|unchecked((int)0xff000000));}
    readonly Color[] colors;
    readonly Graphics g;
    ClockPreview(Graphics g,int palette)
    {
        this.g=g;
        colors=Array.ConvertAll(Colors[palette],Hex);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
    }
    void Text(string s,int x,int y,int size,int c,int width=224)
    {
        using(var b=new SolidBrush(colors[c]))
        using(var fmt=new StringFormat {Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap}){
            while(size>5) using(var f=new Font("Segoe UI",size,FontStyle.Bold,GraphicsUnit.Pixel)){
                if(g.MeasureString(s,f).Width>width+7){size--;continue;}
                g.DrawString(s,f,b,x,y-1,fmt);
                return;
            }
        }
    }
    void Line(float x,float y,float x2,float y2,int c,float w)
    {
        using(var p=new Pen(colors[c],w){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(p,x,y,x2,y2);
    }
    void Dot(float x,float y,float r,int c)
    {
        using(var b=new SolidBrush(colors[c]))g.FillEllipse(b,x-r,y-r,r*2,r*2);
    }
    void Panel(int x,int y,int w,int h)
    {
        using(var b=new SolidBrush(colors[1]))using(var p=new GraphicsPath()){
            p.AddArc(x,y,20,20,180,90); p.AddArc(x+w-20,y,20,20,270,90);
            p.AddArc(x+w-20,y+h-20,20,20,0,90);p.AddArc(x,y+h-20,20,20,90,90);
            p.CloseFigure();g.FillPath(b,p);
        }
    }
    void Icon(int x,int y,int v)
    {
        if(v<3) {
            int dx=x+(v==0?0:8),dy=y-(v==0?0:10);
            Dot(dx,dy,11,5);
            for(int j=0;j<8;j++){
                double a=Math.PI*j/4;
                float s=(float)Math.Sin(a),c=(float)Math.Cos(a);
                Line(dx+s*16,dy+c*16,dx+s*20,dy+c*20,5,3);
            }
        }
        if(v>0) {
            Dot(x-13,y+4,9,2);Dot(x,y-1,13,2);Dot(x+13,y+5,8,2);
            Line(x-13,y+6,x+13,y+6,2,13);
        }
        if(v>=50)for(int j=-1;j<=1;j++)Line(x+j*10,y+18,x+j*10-3,y+23,4,3);
    }
    static string Temp(int v){return (v>0?"+":"")+v+"°";}
    static string Time(int m){return (m/60).ToString("00")+":"+(m%60).ToString("00");}
    void Hand(double v,int r,int w,int c){
        var a=v*Math.PI/30;
        Line(120,120,120+(float)Math.Sin(a)*r,120-(float)Math.Cos(a)*r,c,w);
    }
    void Paint(ClockApi.Dial d,ClockApi.Dial weather,DateTime now)
    {
        g.Clear(colors[0]);
        bool real=d.enabled && weather!=null && weather.weather && d.Same(weather);
        string hh=now.ToString("HH"),mm=now.ToString("mm"),ss=now.ToString("ss");
        string date=UiLang.T("НД ПН ВТ СР ЧТ ПТ СБ").Split(' ')[(int)now.DayOfWeek]+" "+now.ToString("dd")+" "+
            UiLang.T("СІЧ ЛЮТ БЕР КВІ ТРА ЧЕР ЛИП СЕР ВЕР ЖОВ ЛИС ГРУ").Split(' ')[now.Month-1];
        if(d.face==1){
            for(int i=0;i<60;i++){
                double a=i*Math.PI/30;
                float s=(float)Math.Sin(a),c=(float)Math.Cos(a),r=i%5==0?99:106;
                Line(120+s*r,120-c*r,120+s*111,120-c*111,i%5==0?4:3,i%5==0?4:1);
            }
            Text("12",120,39,20,2);Text("3",201,120,20,2);Text("6",120,201,20,2);Text("9",39,120,20,2);
            Panel(79,154,82,25);Text(date.Substring(0,5),120,167,14,4);
            Hand(now.Hour*5+now.Minute/12.0,51,8,2);Hand(now.Minute,82,5,4);
            if(d.seconds)Hand(now.Second,95,2,5);
            Dot(120,120,6,5);
        }else if(d.face==4){
            Text(date,120,37,19,2);
            for(int i=0;i<2;i++){
                int x=9+i*114;
                Panel(x,61,108,118);Text(i==0?hh:mm,x+54,120,78,i==0?2:4,104);
                Line(x,120,x+108,120,0,3);
            }
            Text(d.seconds?ss:now.ToString("yyyy"),120,208,22,5);
        }else{
            Text(d.face==0?date:d.face==2?UiLang.T("ПОГОДА"):UiLang.T("СОНЦЕ"),65,23,16,2,104);
            Text(d.face==0?(d.seconds?":"+ss:now.ToString("yyyy")):hh+":"+mm+(d.seconds?":"+ss:""),180,23,16,4,91);
            Line(15,42,225,42,1,3);
            if(d.seconds)Line(15,42,15+now.Second*3.55f,42,4,3);
            if(d.face==0){
                Text(hh,61,102,79,2,103);Text(mm,179,102,79,4,103);
                Dot(120,89,5,5);Dot(120,116,5,5);
                Panel(13,161,214,65);
                if(real){
                    int v=weather.code;
                    Icon(45,193,v);
                    Text(v==0?UiLang.T("ЯСНО"):v<3?UiLang.T("МІНЛИВО"):v<45?UiLang.T("ХМАРНО"):v<50?UiLang.T("ТУМАН"):v>=95?UiLang.T("ГРОЗА"):v>=71&&v<80?UiLang.T("СНІГ"):UiLang.T("ДОЩ"),112,194,14,2,78);
                    Text(Temp(weather.temp),188,194,28,4,67);
                }else Text(d.enabled?UiLang.T("Очікуємо прогноз"):now.ToString("yyyy"),120,194,17,4);
            }else if(!real){
                Text(d.enabled?UiLang.T("Очікуємо прогноз"):UiLang.T("Погоду вимкнено"),120,125,19,3);
            }else if(d.face==2){
                Icon(47,89,weather.code);
                Text(Temp(weather.temp),157,91,57,2,135);
                Text(UiLang.T("ВІДЧУТНО  ")+Temp(weather.feels),120,141,15,3);
                Text(Temp(weather.low),37,166,16,4,51);Text(Temp(weather.high),201,166,16,5,51);
                Line(65,165,175,165,1,6);
                double f=(weather.temp-(double)weather.low)/Math.Max(1,weather.high-(double)weather.low);
                Line(65,165,65+110*(float)Math.Max(0,Math.Min(1,f)),165,4,6);
                Panel(12,189,216,39);Text(weather.humidity+"%",65,209,18,2,76);Text(weather.wind+UiLang.T(" КМ/Г"),166,209,16,4,104);
            }else{
                int len=weather.sunset-weather.sunrise;
                double t=Math.Max(0,Math.Min(1,(now.TimeOfDay.TotalMinutes-weather.sunrise)/Math.Max(1,len)));
                for(int j=0;j<=60;j++)Dot(24+3.2f*j,134-68*(float)Math.Sin(j*Math.PI/60),1.8f,j<=t*60?4:3);
                Dot((float)(24+192*t),134-68*(float)Math.Sin(t*Math.PI),10,5);
                Line(16,134,224,134,4,2);Text(Time(weather.sunrise),46,155,18,2);Text(Time(weather.sunset),193,155,18,2);
                Panel(12,179,216,48);Text(UiLang.T("ТРИВАЛІСТЬ ДНЯ"),84,204,13,3);Text(len>0?Time(len):"—",183,204,21,5);
            }
        }
        int shade=(100-d.brightness)*11/10;
        if(shade>0)using(var b=new SolidBrush(Color.FromArgb(shade,0,0,0)))g.FillRectangle(b,0,0,240,240);
    }
    internal static Bitmap Render(ClockApi.Dial draft,ClockApi.Dial data,DateTime now)
    {
        var bmp=new Bitmap(240,240);
        try {using(var g=Graphics.FromImage(bmp))new ClockPreview(g,draft.palette).Paint(draft,data,now);return bmp;}
        catch {bmp.Dispose();throw;}
    }
}
