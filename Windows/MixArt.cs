using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;

// The PC preview and the pixel buffer sent to the device share the same renderer.
// No I/O here. The caller owns the sensors, time source and forecast cache.
internal static class MixArt
{
    internal static Dictionary<string,object> Demo()
    {
        return new Dictionary<string,object> {
            {"fps",92},{"cpu",46},{"gpu",78},{"ram",60},{"ramUsed",9.6},{"ramTotal",16},
            {"cpuTemp",57},{"gpuTemp",63},{"ssdTemp",35},{"battery",72},{"netIn",1536},
            {"netOut",48},{"diskFree",112},{"diskTotal",476},{"uptime",204},
            {"weather",18},{"feels",17},{"low",11},{"high",21},{"humidity",62},
            {"wind",8},{"weatherCode",2},{"weatherStale",false},{"sunrise",392},{"sunset",1207}
        };
    }

    static Color Rgb(int hex){return Color.FromArgb(hex|unchecked((int)0xff000000));}
    static Color Blend(Color a,Color b,int percent)
    {
        return Color.FromArgb(a.R+(b.R-a.R)*percent/100,a.G+(b.G-a.G)*percent/100,a.B+(b.B-a.B)*percent/100);
    }
    static double Linear(int i)
    {
        return i<11 ? i/3294.6 : Math.Pow((i/255.0+.055)/1.055,2.4);
    }
    static double Luma(Color c){return .2126*Linear(c.R)+.7152*Linear(c.G)+.0722*Linear(c.B);}
    static Color Ink(Color c){return Luma(c)<.179 ? Color.White : Color.Black;}
    static Color Contrast(Color bg,Color requested)
    {
        var ink=Ink(bg);
        double a=Luma(bg)+.05;
        for(int i=0;i<100;i+=8)
        {
            var candidate=Blend(requested,ink,i);
            double b=Luma(candidate)+.05;
            if(Math.Max(a,b)/Math.Min(a,b)>=4.3)return candidate;
        }
        return ink;
    }

    internal static Bitmap Render(MixPage page,Dictionary<string,object> data,DateTime now)
    {
        if(page==null || !page.Valid())throw new ArgumentException("page");
        var image=new Bitmap(240,240,PixelFormat.Format32bppArgb);
        try
        {
            using(var g=Graphics.FromImage(image))
            {
                Color bg=Rgb(page.Background);
                g.Clear(bg);
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.SmoothingMode=SmoothingMode.AntiAlias;
                foreach(var tile in page.Tiles)
                {
                    var state=g.Save();
                    g.TranslateTransform(60*tile.X+2,60*tile.Y+2);
                    new Widget(g,tile,bg,data,now).Paint();
                    g.Restore(state);
                }
            }
            return image;
        }
        catch{image.Dispose();throw;}
    }

    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static readonly string[] WeekUk={"НД","ПН","ВТ","СР","ЧТ","ПТ","СБ"};
    static readonly string[] WeekEn={"SUN","MON","TUE","WED","THU","FRI","SAT"};
    static readonly string[] LongUk={"НЕДІЛЯ","ПОНЕДІЛОК","ВІВТОРОК","СЕРЕДА","ЧЕТВЕР","П’ЯТНИЦЯ","СУБОТА"};
    static readonly string[] LongEn={"SUNDAY","MONDAY","TUESDAY","WEDNESDAY","THURSDAY","FRIDAY","SATURDAY"};
    static readonly string[] MonthUk={"СІЧ","ЛЮТ","БЕР","КВІ","ТРА","ЧЕР","ЛИП","СЕР","ВЕР","ЖОВ","ЛИС","ГРУ"};
    static readonly string[] MonthEn={"JAN","FEB","MAR","APR","MAY","JUN","JUL","AUG","SEP","OCT","NOV","DEC"};

    sealed class Widget
    {
        readonly Graphics g;
        readonly int w,h;
        readonly float cx,cy;
        readonly Color surface,accent,ink,value,track;
        readonly MixTile tile;
        readonly Dictionary<string,object> data;
        readonly DateTime now;
        readonly string key;
        internal Widget(Graphics graphics,MixTile t,Color bg,Dictionary<string,object> readings,DateTime time)
        {
            g=graphics;tile=t;key=t.Key;data=readings;now=time;
            w=tile.W*60-4;h=tile.H*60-4;cx=w/2f;cy=h/2f;
            var chosen=Rgb(tile.Color);
            surface=t.Style==1 ? bg : t.Style==2 ? chosen : Blend(bg,chosen,12);
            ink=Ink(surface);
            accent=t.Style==2 ? ink : Contrast(surface,chosen);
            value=t.Style==1 ? accent : ink;
            track=Blend(surface,ink,19);
        }
        internal void Paint()
        {
            g.SetClip(new Rectangle(0,0,w,h));
            if(tile.Style!=1)Box(surface,0,0,w,h,9);
            switch(key)
            {
                case "time": case "clock":Digital();return;
                case "date": case "weekday":Calendar();return;
                case "analog":Analog();return;
                case "weather":Weather();return;
            }
            var reading=Array.IndexOf(DeskMetrics.Keys,key)>0 ? DeskMetrics.Read(key,data,now) : Climate();
            Metric(reading);
        }

        // Layout is in physical LCD pixels. Measure each run again after a language
        // switch and shrink it inside its tile before drawing.
        void Text(string s,Color color,float x,float y,float width,float height,int maxSize)
        {
            if(String.IsNullOrEmpty(s)||width<=0||height<=0)return;
            using(var fmt=StringFormat.GenericTypographic)
            using(var brush=new SolidBrush(color))
            {
                fmt.FormatFlags|=StringFormatFlags.NoWrap;
                fmt.Alignment=fmt.LineAlignment=StringAlignment.Center;
                int px=Math.Max(6,Math.Min(maxSize,(int)(height*1.1f)));
                while(true)
                {
                    using(var font=new Font("Segoe UI",px,FontStyle.Bold,GraphicsUnit.Pixel))
                    {
                        float natural=g.MeasureString(s,font,1000,fmt).Width;
                        if(natural>width && px>6){px=Math.Max(6,Math.Min(px-1,(int)(px*width/natural)));continue;}
                        g.DrawString(s,font,brush,x,y-px*.045f,fmt);
                        break;
                    }
                }
            }
        }
        void Box(Color c,float x,float y,float width,float height,float radius)
        {
            if(width<=0||height<=0)return;
            using(var brush=new SolidBrush(c))
            using(var p=new GraphicsPath())
            {
                float d=Math.Min(Math.Min(width,height),radius*2);
                p.AddArc(x,y,d,d,180,90);
                p.AddArc(x+width-d,y,d,d,270,90);
                p.AddArc(x+width-d,y+height-d,d,d,0,90);
                p.AddArc(x,y+height-d,d,d,90,90);
                p.CloseFigure();
                g.FillPath(brush,p);
            }
        }
        void Dot(Color c,float x,float y,float radius)
        {
            using(var b=new SolidBrush(c))g.FillEllipse(b,x-radius,y-radius,2*radius,2*radius);
        }
        void Line(Color c,float x,float y,float xx,float yy,float thickness)
        {
            using(var p=new Pen(c,thickness){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(p,x,y,xx,yy);
        }
        void Bar(float x,float y,float width,float height,double proportion)
        {
            if(proportion<0)return;
            Box(track,x,y,width,height,height/2);
            Box(accent,x,y,width*(float)Math.Min(proportion,1),height,height/2);
        }

        void Digital()
        {
            bool secs=key=="time";
            string hm=now.ToString("HH:mm",Inv),s=now.ToString("ss",Inv);
            if(w==56 && h>56)
            {
                Text(now.ToString("HH",Inv),value,cx,h*(secs?.215f:.295f),w-4,h*.35f,46);
                Text(now.ToString("mm",Inv),accent,cx,h*(secs?.555f:.705f),w-4,h*.35f,46);
                if(secs)Text(s,accent,cx,h*.851f,w-6,h*.22f,24);
            }
            else if(w==56)
            {
                Text(hm,value,cx,secs?19:cy,w-4,25,21);
                if(secs)Text(":"+s,accent,cx,40,w-6,17,17);
            }
            else
            {
                Text(secs?hm+":"+s:hm,value,cx,cy-(secs?3:0),w-10,h-7,94);
                if(secs)Bar(8,h-6,w-16,3,now.Second/59.0);
            }
        }
        void Calendar()
        {
            if(key=="weekday")
            {
                string[] days=w>=116?(UiLang.English?LongEn:LongUk):(UiLang.English?WeekEn:WeekUk);
                Text(days[(int)now.DayOfWeek],value,cx,cy,w-8,h-6,43);
                return;
            }
            var month=(UiLang.English?MonthEn:MonthUk)[now.Month-1];
            if(w>=116 && h==56)
                Text(now.Day+" "+month,value,cx,cy,w-10,41,40);
            else
            {
                Text(month,accent,cx,h*.242f,w-8,h*.29f,30);
                Text(now.Day.ToString("00",Inv),value,cx,h*.645f,w-6,h*.57f,116);
            }
        }
        void Radial(Color c,double minutes,float start,float end,float thickness)
        {
            double angle=minutes*Math.PI/30;
            float x=(float)Math.Sin(angle),y=-(float)Math.Cos(angle);
            Line(c,cx+x*start,cy+y*start,cx+x*end,cy+y*end,thickness);
        }
        void Analog()
        {
            float r=Math.Min(cx,cy)-4;
            bool digits=r>=77;
            for(int n=0;n<60;n++)
            {
                if(n%5==0)Radial(ink,n,r*.88f,r,Math.Max(1.5f,r*.037f));
                else if(r>30)Radial(Blend(surface,ink,52),n,r*.965f,r,Math.Max(1,r*.016f));
            }
            if(digits)
            {
                float d=.707f*r;
                for(int n=0;n<4;n++)
                    Text((n==0?12:3*n).ToString(Inv),ink,cx+(n==1?d:n==3?-d:0),cy+(n==2?d:n==0?-d:0),.42f*r,.28f*r,(int)(.239f*r));
            }
            Radial(ink,now.Hour*5+now.Minute/12.0,0,r*.48f,Math.Max(3,r*.08f));
            Radial(ink,now.Minute+now.Second/60.0,0,r*.74f,Math.Max(2,r*.053f));
            var second=tile.Style==2 ? ink : accent;
            Radial(second,now.Second,-.18f*r,r*.92f,Math.Max(1.35f,r*.023f));
            Dot(second,cx,cy,Math.Max(2.8f,r*.068f));
            Dot(surface,cx,cy,Math.Max(1,r*.024f));
        }

        int? Number(string field,int lo,int hi)
        {
            object obj;
            int raw;
            if(data==null || !data.TryGetValue(field,out obj) ||
                !Int32.TryParse(Convert.ToString(obj,Inv),NumberStyles.Integer,Inv,out raw) || raw<lo || raw>hi)return null;
            return raw;
        }
        string Stale()
        {
            object stale;
            return data!=null&&data.TryGetValue("weatherStale",out stale)&&Object.Equals(stale,true)?"~":"";
        }
        DeskReading Climate()
        {
            string label="",unit="°C",shown="—";
            int? a;
            switch(key)
            {
                case "feels":label=UiLang.Text("ВІДЧУТНО","FEELS");a=Number(key,-120,99);break;
                case "low":label=UiLang.Text("МІН","LOW");a=Number(key,-95,65);break;
                case "high":label=UiLang.Text("МАКС","HIGH");a=Number(key,-95,65);break;
                case "humidity":label=UiLang.Text("ВОЛОГ.","HUMIDITY");unit="%";a=Number(key,0,100);break;
                case "wind":label=UiLang.Text("ВІТЕР","WIND");unit=UiLang.Text("км/г","km/h");a=Number(key,0,500);break;
                default:
                    label=key=="sunrise"?UiLang.Text("СХІД","SUNRISE"):UiLang.Text("ЗАХІД","SUNSET");
                    a=Number(key,1,1439);
                    if(a.HasValue)shown=Stale()+(a.Value/60).ToString("00",Inv)+":"+(a.Value%60).ToString("00",Inv);
                    return new DeskReading(label,shown,"",-1);
            }
            if(a.HasValue)shown=Stale()+a.Value.ToString(Inv);
            return new DeskReading(label,shown,unit,key=="humidity"&&a.HasValue ? a.Value/100.0 : -1);
        }
        static string Condition(int code)
        {
            if(code==0)return UiLang.T("ЯСНО");
            if(code<=2)return UiLang.T("МІНЛИВО");
            if(code==3)return UiLang.T("ХМАРНО");
            if(code==45||code==48)return UiLang.T("ТУМАН");
            if(code>=95)return UiLang.T("ГРОЗА");
            if((code>=71&&code<=77)||code==85||code==86)return UiLang.T("СНІГ");
            return UiLang.T("ДОЩ");
        }
        void Icon(int code,float x,float y,float size)
        {
            var state=g.Save();
            g.TranslateTransform(x-size*.5f,y-size*.5f);
            g.ScaleTransform(size/64,size/64);
            Color sun=Luma(surface)>.53 ? Rgb(0xc06200) : Rgb(0xffc94e);
            Color cloud=Luma(surface)>.53 ? Rgb(0x365877) : Rgb(0xe9f8ff);
            if(code<=2)
            {
                float sx=code==0?32:23,sy=code==0?32:24,r=code==0?17:13;
                Dot(sun,sx,sy,r);
                for(int i=0;i<8;i++)
                {
                    float ux=(float)Math.Sin(i*Math.PI/4),uy=(float)Math.Cos(i*Math.PI/4);
                    Line(sun,sx+ux*(r+5),sy+uy*(r+5),sx+ux*r*1.68f,sy+uy*r*1.68f,3.8f);
                }
            }
            if(code>0)
            {
                float d=code<=2?13:code==3?5:0;
                Dot(cloud,23,28+d,12);
                Dot(cloud,38,22+d,15);
                Dot(cloud,51,30+d,10);
                Box(cloud,16,28+d,41,12,5);
                if(code>3)
                {
                    if(code==45||code==48)
                    {
                        Line(accent,17,47,52,47,3);
                        Line(accent,8,55,43,55,3);
                    }
                    else if(code>=95)
                    {
                        using(var b=new SolidBrush(sun))
                            g.FillPolygon(b,new[]{new Point(29,34),new Point(42,34),new Point(34,44),
                                new Point(44,44),new Point(23,63),new Point(30,49),new Point(21,49)});
                    }
                    else if((code>=71&&code<=77)||code==85||code==86)
                    {
                        for(int i=0;i<3;i++)Dot(accent,20+14*i,i==1?56:49,3.4f);
                    }
                    else for(int i=0;i<3;i++)Line(accent,23+i*14,47,19+i*14,56,4);
                }
            }
            g.Restore(state);
        }
        void Weather()
        {
            int? temp=Number(key,-95,65);
            int? code=temp.HasValue ? Number("weatherCode",0,99) : null;
            string desc=code.HasValue ? Condition(code.Value) : UiLang.T("ПОГОДА");
            string valueText=temp.HasValue ? Stale()+temp.Value.ToString(Inv)+"°" : "—";
            if(w>=116 && w>=h*1.45f)
            {
                float size=Math.Min(w*.4f,h-4);
                if(code.HasValue)Icon(code.Value,size/2+3,cy,size);
                float x=code.HasValue?(w+size)*.5f:cx,space=w-(code.HasValue?size:0)-9;
                Text(valueText,value,x,h*.362f,space,h*.62f,72);
                Text(desc,accent,x,h*.777f,space,h*.33f,22);
            }
            else
            {
                bool caption=w>56 || h>56 || !code.HasValue;
                float size=Math.Min(w-5,h*(caption?.437f:.51f));
                if(code.HasValue)Icon(code.Value,cx,h*.246f,size);
                Text(valueText,value,cx,h*(!code.HasValue?.393f:caption?.605f:.738f),w-9,h*(code.HasValue?.38f:.52f),87);
                if(caption)Text(desc,accent,cx,h*(code.HasValue?.857f:.753f),w-9,h*.18f,23);
            }
        }
        void Metric(DeskReading v)
        {
            bool temp=v.Unit=="°C",small=w==56;
            bool bar=!temp&&v.Fraction>=0;
            bool fps=key=="fps";
            string unit=temp&&small?"°":v.Unit;
            string shown=v.Value=="—"?v.Value:v.Value+unit;
            if(fps && w>=116 && h>=116)
            {
                // Racing stripes leave the digit row free for four-digit FPS.
                float marker=Math.Min(19,w*.111f);
                for(int i=-1;i<=1;i+=2)
                    for(int j=0;j<3;j++)
                    {
                        float x=cx+i*(marker*1.7f+j*marker*.51f);
                        Line(accent,x-2,h*.19f+5,x+2,h*.19f-5,2.3f);
                    }
                Text(v.Label,accent,cx,h*.19f,marker*2.5f,h*.2f,26);
                Text(v.Value,value,cx,h*.583f,w-9,h*.67f,132);
                return;
            }
            if(h==56 && w>56)
            {
                int left=w==116?41:Math.Min(90,(int)(w*.365f));
                float y=bar?24:cy;
                Text(v.Label,accent,5+left/2f,y,left,26,w==116?14:18);
                Text(shown,value,(w+left)*.5f,y,w-left-12,bar?33:39,w==116?27:39);
                if(bar)Bar(9,h-10,w-18,4,v.Fraction);
                return;
            }
            bool split=small && unit.Length>2 && v.Value!="—";
            float textWidth=w-(small?5:12);
            Text(v.Label,accent,cx,h*(split?.19f:.242f),textWidth,h*.277f,Math.Min(26,small?14:24));
            Text(split?v.Value:shown,value,cx,h*(split?.512f:bar?.584f:.648f),textWidth,
                h*(split?.364f:bar?.449f:.519f),small?30:98);
            if(split)Text(unit,accent,cx,h*(bar?.752f:.818f),w-8,h*.2f,13);
            if(bar)Bar(small?6:11,h*.881f,w-(small?12:22),Math.Min(8,h*.058f),v.Fraction);
        }
    }
}
