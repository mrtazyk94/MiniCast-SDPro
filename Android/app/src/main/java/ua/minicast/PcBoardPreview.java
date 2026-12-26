package ua.minicast;

import android.content.Context;
import android.graphics.*;
import android.view.*;
import java.util.Calendar;
import java.util.Locale;
import static ua.minicast.PcArt.*;
import static ua.minicast.PcBoard.*;
import static ua.minicast.Lang.text;

/** Native sample rendering only. Preview numbers never enter the board document. */
final class PcBoardPreview extends View {
    interface Listener {
        void tap(int cell);
        void drop(int tile,int cell,int grabX,int grabY);
    }
    private final Listener listener;
    private final Paint pen=new Paint(Paint.ANTI_ALIAS_FLAG);
    private final int slop;
    private Page page;
    private int selected,origin=-1,target,dragTile;
    private float downX,downY;
    private boolean dragging;
    private static final int CELL=60;
    private final Calendar now=Calendar.getInstance();
    private final String[] weekdayShort=text("НД ПН ВТ СР ЧТ ПТ СБ","SUN MON TUE WED THU FRI SAT").split(" ");
    private final String[] weekdayFull=text("НЕДІЛЯ ПОНЕДІЛОК ВІВТОРОК СЕРЕДА ЧЕТВЕР П’ЯТНИЦЯ СУБОТА",
            "SUNDAY MONDAY TUESDAY WEDNESDAY THURSDAY FRIDAY SATURDAY").split(" ");
    private final String[] month=text("СІЧ ЛЮТ БЕР КВІ ТРА ЧЕР ЛИП СЕР ВЕР ЖОВ ЛИС ГРУ",
            "JAN FEB MAR APR MAY JUN JUL AUG SEP OCT NOV DEC").split(" ");

    PcBoardPreview(Context context,Listener listener){
        super(context);
        this.listener=listener;
        slop=ViewConfiguration.get(context).getScaledTouchSlop();
        pen.setTypeface(Typeface.DEFAULT_BOLD);
        pen.setTextAlign(Paint.Align.CENTER);
        pen.setStrokeCap(Paint.Cap.ROUND);
        setClickable(true);
        setContentDescription(text("Приклад сторінки. Показники й позиції також можна вибрати кнопками під ескізом.",
                "Sample page. You can also choose readings and positions with the controls below."));
    }
    void show(Page p,int tile){
        page=p;selected=tile;
        if(origin>=0)finishGesture();
        invalidate();
    }
    private float scale(){return getWidth()/240f;}
    private int cell(MotionEvent event){
        float x=event.getX(),y=event.getY();
        if(x<0||y<0||x>=getWidth()||y>=getHeight())return -1;
        return (int)(4*x/getWidth())+4*(int)(4*y/getHeight());
    }
    @Override public boolean performClick(){super.performClick();return true;}
    private void finishGesture(){
        origin=target=-1;dragging=false;
        if(getParent()!=null)getParent().requestDisallowInterceptTouchEvent(false);
        invalidate();
    }
    @Override public boolean onTouchEvent(MotionEvent e){
        if(page==null||!isEnabled())return false;
        int type=e.getActionMasked(),at=cell(e);
        if(type==MotionEvent.ACTION_DOWN){
            if(at<0)return false;
            origin=target=at;
            dragTile=page.at(at%4,at/4);
            downX=e.getX();downY=e.getY();dragging=false;
            if(dragTile>=0)getParent().requestDisallowInterceptTouchEvent(true);
            return true;
        }
        if(origin<0)return false;
        if(type==MotionEvent.ACTION_MOVE){
            if(!dragging&&Math.hypot(e.getX()-downX,e.getY()-downY)>slop)dragging=true;
            target=at;invalidate();
        }else if(type==MotionEvent.ACTION_UP){
            int start=origin;
            boolean moved=dragging;
            finishGesture();
            if(at>=0){
                if(moved&&dragTile>=0&&start!=at){
                    Tile t=page.tiles.get(dragTile);
                    listener.drop(dragTile,at,start%4-t.x,start/4-t.y);
                }else if(!moved){performClick();listener.tap(at);}
            }
        }else if(type==MotionEvent.ACTION_CANCEL||type==MotionEvent.ACTION_POINTER_DOWN)finishGesture();
        return true;
    }
    @Override protected void onDraw(Canvas c){
        super.onDraw(c);
        if(page==null)return;
        now.setTimeInMillis(System.currentTimeMillis());
        c.save();c.scale(scale(),scale());
        c.drawColor(opaque(page.background));
        for(Tile t:page.tiles){
            c.save();c.translate(CELL*t.x+2,CELL*t.y+2);
            new Widget(c,t).draw();c.restore();
        }
        int guide=mix(page.background,ink(page.background),40);
        for(int i=0;i<16;i++){
            int x=i%4,y=i/4;
            if(page.at(x,y)>=0)continue;
            float l=x*CELL+3,t=y*CELL+3;
            line(c,guide,1.1f);c.drawRoundRect(l,t,l+54,t+54,8,8,pen);
            c.drawLine(l+19,t+27,l+35,t+27,pen);
            c.drawLine(l+27,t+19,l+27,t+35,pen);
        }
        boolean moving=dragging&&dragTile>=0&&origin>=0;
        if(moving&&target>=0){
            Tile from=page.tiles.get(dragTile);
            Page probe=page.copy();
            boolean ok=probe.drop(dragTile,target%4,target/4,origin%4-from.x,origin/4-from.y);
            Tile dest=ok?probe.tiles.get(dragTile):new Tile("clock",target%4,target/4,1,1,0,0);
            int shade=ok?0x83ffe0:0xff8063;
            fill(shade);pen.setAlpha(65);
            c.drawRoundRect(dest.x*CELL,dest.y*CELL,(dest.x+dest.w)*CELL,(dest.y+dest.h)*CELL,10,10,pen);
            frame(c,dest,shade);
        }else if(selected>=0&&selected<page.tiles.size())frame(c,page.tiles.get(selected),0x83ffe0);
        c.restore();
        if(isShown())postInvalidateDelayed(1000-System.currentTimeMillis()%1000);
    }
    private void frame(Canvas c,Tile t,int color){
        float x=t.x*CELL+1.8f,y=t.y*CELL+1.8f;
        for(int i=0;i<2;i++){
            line(c,i==0?0x080d0c:color,i==0?3.5f:1.6f);
            c.drawRoundRect(x,y,x+t.w*CELL-3.6f,y+t.h*CELL-3.6f,9,9,pen);
        }
    }
    private void fill(int rgb){pen.setStyle(Paint.Style.FILL);pen.setColor(opaque(rgb));}
    private void line(Canvas c,int rgb,float weight){
        pen.setStyle(Paint.Style.STROKE);pen.setColor(opaque(rgb));pen.setStrokeWidth(weight);
    }
    private void label(Canvas c,String s,int rgb,float x,float y,float width,float size){
        fill(rgb);pen.setTextSize(size);
        float span=pen.measureText(s);
        if(span>width)pen.setTextSize(size*width/span);
        c.drawText(s,x,y-(pen.ascent()+pen.descent())*.5f-.6f,pen);
    }
    private static String digits(int v){return v<10?"0"+v:Integer.toString(v);}
    private final class Widget {
        final Canvas c;
        final String key;
        final int w,h,surface,accent,fg,value;
        final float cx,cy;
        Widget(Canvas canvas,Tile t){
            c=canvas;key=t.key;w=t.w*CELL-4;h=t.h*CELL-4;cx=w*.5f;cy=h*.5f;
            surface=t.style==0?mix(page.background,t.color,12):t.style==1?page.background:t.color;
            fg=ink(surface);accent=t.style==2?fg:PcArt.accent(surface,t.color);value=t.style==1?accent:fg;
            c.clipRect(0,0,w,h);
            if(t.style!=1){fill(surface);c.drawRoundRect(0,0,w,h,9,9,pen);}
        }
        void draw(){
            switch(key){
                case "clock":case "time":digital();break;
                case "analog":hands();break;
                case "date":
                    String m=month[now.get(Calendar.MONTH)];
                    int day=now.get(Calendar.DAY_OF_MONTH);
                    if(w>56&&h==56)label(c,day+" "+m,value,cx,cy,w-10,39);
                    else{
                        label(c,m,accent,cx,h*.236f,w-8,Math.min(29,h*.283f));
                        label(c,digits(day),value,cx,h*.65f,w-6,Math.min(116,h*.61f));
                    }
                    break;
                case "weekday":
                    String[] names=w>56?weekdayFull:weekdayShort;
                    label(c,names[now.get(Calendar.DAY_OF_WEEK)-1],value,cx,cy,w-8,Math.min(44,h-6));break;
                case "weather":weather();break;
                case "cpuTemp":metric("CPU","57°"+(w==56?"":"C"),-1);break;
                case "gpuTemp":metric("GPU","63°"+(w==56?"":"C"),-1);break;
                case "ssdTemp":metric("SSD","35°"+(w==56?"":"C"),-1);break;
                case "cpu":metric("CPU","46%",.46f);break;
                case "gpu":metric("GPU","78%",.78f);break;
                case "ram":metric("RAM","60%",.6f);break;
                case "fps":metric("FPS","92",-1);break;
                case "battery":metric(text("ЗАРЯД","BATTERY"),"72%",.72f);break;
                case "diskFree":metric(text("ДИСК ОС","OS DISK"),text("112 ГіБ","112 GiB"),.235f);break;
                case "ramFree":metric(text("ВІЛЬНО","FREE"),text("6.4 ГіБ","6.4 GiB"),.4f);break;
                case "ramUsed":metric(text("ЗАЙНЯТО","USED"),text("9.6 ГіБ","9.6 GiB"),.6f);break;
                case "ramTotal":metric("RAM",text("16 ГіБ","16 GiB"),-1);break;
                case "netIn":metric(text("ПРИЙОМ","DOWN"),text("1.5 МіБ/с","1.5 MiB/s"),-1);break;
                case "netOut":metric(text("ВІДДАЧА","UP"),text("48 КіБ/с","48 KiB/s"),-1);break;
                case "uptime":metric(text("СИСТЕМА","UPTIME"),text("3г 24хв","3h 24m"),-1);break;
                case "humidity":metric(text("ВОЛОГ.","HUMIDITY"),"62%",.62f);break;
                case "wind":metric(text("ВІТЕР","WIND"),text("8 км/г","8 km/h"),-1);break;
                case "feels":metric(text("ВІДЧУТНО","FEELS"),w==56?"17°":"17°C",-1);break;
                case "low":metric(text("МІН","LOW"),w==56?"11°":"11°C",-1);break;
                case "high":metric(text("МАКС","HIGH"),w==56?"21°":"21°C",-1);break;
                case "sunrise":metric(text("СХІД","SUNRISE"),"06:32",-1);break;
                case "sunset":metric(text("ЗАХІД","SUNSET"),"20:07",-1);break;
            }
        }
        void bar(float y,float edge,float height,float portion){
            float span=w-edge*2;
            fill(mix(surface,fg,19));c.drawRoundRect(edge,y,edge+span,y+height,4,4,pen);
            fill(accent);c.drawRoundRect(edge,y,edge+span*portion,y+height,4,4,pen);
        }
        void metric(String title,String reading,float progress){
            boolean bar=progress>=0;
            if("fps".equals(key)&&w>56&&h>56){
                float mark=Math.min(19,w*.111f);
                line(c,accent,2.3f);
                for(int sign=-1;sign<=1;sign+=2)for(int j=0;j<3;j++){
                    float x=cx+sign*mark*(1.7f+j*.51f);c.drawLine(x-2,h*.19f+5,x+2,h*.19f-5,pen);
                }
                label(c,title,accent,cx,h*.19f,mark*2.5f,Math.min(26,h*.2f));
                label(c,reading,value,cx,h*.588f,w-9,Math.min(132,h*.74f));
            }else if(h==56&&w>56){
                float left=w==116?41:Math.min(90,w*.365f),y=bar?24:cy;
                label(c,title,accent,5+left/2,y,left,w==116?14:18);
                label(c,reading,value,(w+left)/2,y,w-left-12,w==116?26:38);
                if(bar)bar(h-10,9,4,progress);
            }else{
                int k=w==56?reading.indexOf(' '):-1;
                label(c,title,accent,cx,h*(k>0?.19f:.24f),w-6,Math.min(w==56?14:24,h*.27f));
                label(c,k>0?reading.substring(0,k):reading,value,cx,h*(k>0?.512f:bar?.58f:.644f),w-6,
                        Math.min(w==56?30:98,h*(k>0?.364f:bar?.45f:.54f)));
                if(k>0)label(c,reading.substring(k+1),accent,cx,h*(bar?.754f:.82f),w-8,Math.min(13,h*.21f));
                if(bar)bar(h*.881f,w==56?6:11,Math.min(8,h*.058f),progress);
            }
        }
        void digital(){
            String hour=digits(now.get(Calendar.HOUR_OF_DAY)),min=digits(now.get(Calendar.MINUTE));
            int sec=now.get(Calendar.SECOND);
            boolean seconds="time".equals(key);
            if(w==56&&h>56){
                label(c,hour,value,cx,h*(seconds?.215f:.295f),w-4,Math.min(46,h*.35f));
                label(c,min,accent,cx,h*(seconds?.555f:.705f),w-4,Math.min(46,h*.35f));
                if(seconds)label(c,digits(sec),accent,cx,h*.851f,w-6,24);
            }else if(w==56){
                label(c,hour+":"+min,value,cx,seconds?19:cy,w-4,21);
                if(seconds)label(c,":"+digits(sec),accent,cx,40,w-6,17);
            }else{
                label(c,hour+":"+min+(seconds?":"+digits(sec):""),value,cx,cy-(seconds?3:0),w-10,Math.min(94,h-7));
                if(seconds)bar(h-6,8,3,sec/59f);
            }
        }
        void radial(float units,float start,float end,float weight,int color){
            double angle=units*Math.PI/30;
            float x=(float)Math.sin(angle),y=-(float)Math.cos(angle);
            line(c,color,weight);c.drawLine(cx+x*start,cy+y*start,cx+x*end,cy+y*end,pen);
        }
        void hands(){
            float r=Math.min(cx,cy)-4;
            for(int i=0;i<60;i++){
                if(i%5==0)radial(i,r*.88f,r,Math.max(1.5f,r*.037f),fg);
                else if(r>30)radial(i,r*.965f,r,Math.max(1,r*.016f),mix(surface,fg,52));
            }
            if(r>=77){
                float d=r*.707f;
                for(int i=0;i<4;i++)label(c,i==0?"12":Integer.toString(i*3),fg,
                        cx+(i==1?d:i==3?-d:0),cy+(i==2?d:i==0?-d:0),.42f*r,.239f*r);
            }
            int h=now.get(Calendar.HOUR),m=now.get(Calendar.MINUTE),s=now.get(Calendar.SECOND);
            radial(h*5+m/12f,0,r*.48f,Math.max(3,r*.08f),fg);
            radial(m+s/60f,0,r*.74f,Math.max(2,r*.053f),fg);
            radial(s,-.18f*r,r*.92f,Math.max(1.35f,r*.023f),accent);
            fill(accent);c.drawCircle(cx,cy,Math.max(2.8f,r*.068f),pen);
            fill(surface);c.drawCircle(cx,cy,Math.max(1,r*.024f),pen);
        }
        void weather(){
            boolean wide=w>=116&&w>=h*1.45f,caption=w>56||h>56;
            float size=wide?Math.min(w*.4f,h-4):Math.min(w-5,h*(caption?.437f:.51f));
            c.save();c.translate(wide?3:cx-size/2,wide?cy-size/2:h*.245f-size/2);c.scale(size/64,size/64);
            boolean bright=luma(surface)>.53;
            int yellow=bright?0xc06200:0xffc94e;
            fill(yellow);c.drawCircle(23,24,13,pen);
            line(c,yellow,3.8f);
            for(int i=0;i<8;i++){
                float x=(float)Math.sin(i*Math.PI/4),y=(float)Math.cos(i*Math.PI/4);
                c.drawLine(23+x*18,24+y*18,23+x*22,24+y*22,pen);
            }
            fill(bright?0x365877:0xe9f8ff);c.drawCircle(23,41,12,pen);c.drawCircle(38,35,15,pen);
            c.drawCircle(51,43,10,pen);c.drawRoundRect(16,41,57,53,5,5,pen);c.restore();
            float pos=wide?(w+size)/2:cx,span=w-(wide?size:0)-9;
            label(c,"18°",value,pos,h*(wide?.362f:caption?.617f:.74f),span,Math.min(87,h*(wide?.62f:.43f)));
            if(caption)label(c,text("МІНЛИВО","PARTLY CLOUDY"),accent,pos,h*(wide?.777f:.863f),span,Math.min(22,h*(wide?.33f:.2f)));
        }
    }
}
