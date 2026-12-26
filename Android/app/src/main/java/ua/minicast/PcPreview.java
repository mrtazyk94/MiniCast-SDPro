package ua.minicast;

import android.content.Context;
import android.graphics.*;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewConfiguration;
import java.util.Calendar;
import java.util.Locale;
import static ua.minicast.PcArt.*;

/** Vector preview in the same 240-unit coordinate system as DashboardArt.
 * Measurements are illustrative. No capture or telemetry is needed to edit. */
final class PcPreview extends View {
    interface Listener {
        void selected(int index);
        void swap(int a,int b);
    }
    private final Listener listener;
    private final int threshold;
    private final Paint pen=new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Path path=new Path();
    private final DashPathEffect dash=new DashPathEffect(new float[]{2,6},0);
    private final String[] labels={"","CPU","SSD","GPU","CPU","GPU","RAM",
            Lang.text("ЗАЙНЯТО","USED"),Lang.text("ВІЛЬНО","FREE"),"RAM",Lang.text("ДИСК ОС","OS DISK"),
            Lang.text("ЗАРЯД","BATTERY"),Lang.text("ПРИЙОМ","DOWN"),Lang.text("ВІДДАЧА","UP"),
            Lang.text("СИСТЕМА","UPTIME"),Lang.text("ЧАС","TIME"),Lang.text("ДАТА","DATE"),"FPS"};
    private final String[] readings={"","54","42","67","37","78","62","9.9","6.1","16","184","86",
            "8.3","265",Lang.text("3г 17хв","3h 17m"),"","","124"};
    private final String gib=Lang.text("ГіБ","GiB");
    private final String[] units={"","°C","°C","°C","%","%","%",gib,gib,gib,gib,"%",
            Lang.text("МіБ/с","MiB/s"),Lang.text("КіБ/с","KiB/s"),"","","",""};
    private final float[] levels={-1,.54f,.42f,.67f,.37f,.78f,.62f,.62f,.38f,-1,.36f,.86f,-1,-1,-1,-1,-1,-1};

    private PcBook.Design design;
    private int selected=-1,from=-1,target=-1;
    private float startX,startY;
    private boolean dragging;
    private String time;
    private static final int LEFT=0,MIDDLE=1,RIGHT=2;

    PcPreview(Context context, Listener listener){
        super(context);
        this.listener=listener;
        threshold=ViewConfiguration.get(context).getScaledTouchSlop();
        pen.setTypeface(Typeface.DEFAULT_BOLD);
        pen.setStrokeCap(Paint.Cap.ROUND);
        pen.setStrokeJoin(Paint.Join.ROUND);
        setClickable(true);
        setContentDescription(Lang.text("Ескіз з прикладами показників. Порядок також можна змінити стрілками.",
                "Layout with sample readings. Use the arrow buttons below to reorder slots."));
    }
    void show(PcBook.Design d,int slot){design=d;selected=slot;invalidate();}
    private float scale(){return Math.min(getWidth(),getHeight())/(float)SIDE;}
    private int touched(MotionEvent event){
        float s=scale();
        return hit(design.style,(event.getX()-getWidth()/2f)/s+120,(event.getY()-getHeight()/2f)/s+120);
    }

    @Override public boolean performClick(){super.performClick();return true;}
    @Override public boolean onTouchEvent(MotionEvent e){
        if(design==null||!isEnabled())return false;
        int type=e.getActionMasked();
        if(type==MotionEvent.ACTION_DOWN){
            from=target=touched(e);
            if(from<0)return false;
            startX=e.getX();startY=e.getY();dragging=false;
            getParent().requestDisallowInterceptTouchEvent(true);
            invalidate();return true;
        }
        if(from<0)return false;
        if(type==MotionEvent.ACTION_MOVE){
            if(!dragging&&Math.hypot(e.getX()-startX,e.getY()-startY)>threshold)dragging=true;
            target=touched(e);invalidate();
        }else if(type==MotionEvent.ACTION_UP||type==MotionEvent.ACTION_CANCEL||type==MotionEvent.ACTION_POINTER_DOWN){
            int a=from,b=touched(e);
            from=target=-1;
            getParent().requestDisallowInterceptTouchEvent(false);
            if(type==MotionEvent.ACTION_UP){
                if(dragging&&b>=0&&a!=b)listener.swap(a,b);
                else if(!dragging){performClick();listener.selected(a);}
            }
            dragging=false;invalidate();
        }
        return true;
    }

    @Override protected void onDraw(Canvas c){
        super.onDraw(c);
        if(design==null)return;
        Calendar now=Calendar.getInstance();
        readings[15]=time=String.format(Locale.ROOT,"%02d:%02d:%02d",now.get(Calendar.HOUR_OF_DAY),
                now.get(Calendar.MINUTE),now.get(Calendar.SECOND));
        readings[16]=String.format(Locale.ROOT,"%02d.%02d",now.get(Calendar.DAY_OF_MONTH),now.get(Calendar.MONTH)+1);
        c.save();
        c.translate(getWidth()/2f,getHeight()/2f);
        c.scale(scale(),scale());
        c.translate(-120,-120);
        round(c,design.background,0,0,240,240,7);
        int inset=design.gpuInset();
        int[][] areas=AREAS[design.style];
        for(int slot=0;slot<6;slot++){
            int[] a=areas[slot];
            c.save();
            c.translate(a[0],a[1]);c.clipRect(0,0,a[2],a[3]);
            int index=PcBook.metric(design.keys[slot]);
            if(index>0)new Cell(c,slot,index,a[2],a[3],slot==inset).draw();
            else{
                stroke(mix(design.background,ink(design.background),26),1);
                pen.setPathEffect(dash);
                c.drawRoundRect(3,3,a[2]-3,a[3]-3,7,7,pen);
                pen.setPathEffect(null);
                label(c,"+ "+(slot+1),mix(design.background,ink(design.background),70),13,a[2]/2f,a[3]/2f,a[2]-8,MIDDLE);
            }
            if(slot==selected||slot==from||slot==target){
                stroke(0x10191b,2.6f);c.drawRoundRect(1.5f,1.5f,a[2]-1.5f,a[3]-1.5f,6,6,pen);
                stroke(slot==target&&dragging?0xffcc55:0x55fbc2,1.1f);
                c.drawRoundRect(1.5f,1.5f,a[2]-1.5f,a[3]-1.5f,6,6,pen);
            }
            c.restore();
        }
        c.restore();
        if(isShown())postInvalidateDelayed(1000);
    }

    private void stroke(int rgb,float width){
        pen.setColor(opaque(rgb));pen.setStyle(Paint.Style.STROKE);pen.setStrokeWidth(width);
    }
    private void fill(int rgb){
        pen.setColor(opaque(rgb));pen.setStyle(Paint.Style.FILL);
    }
    private void round(Canvas c,int rgb,float x,float y,float w,float h,float radius){
        fill(rgb);c.drawRoundRect(x,y,x+w,y+h,radius,radius,pen);
    }
    private void polygon(Canvas c,int rgb,float... xy){
        path.rewind();path.moveTo(xy[0],xy[1]);
        for(int i=2;i<xy.length;i+=2)path.lineTo(xy[i],xy[i+1]);
        path.close();fill(rgb);c.drawPath(path,pen);
    }
    private void label(Canvas c,String s,int rgb,float size,float x,float y,float w,int align){
        fill(rgb);
        pen.setTextSize(size);
        float fit=pen.measureText(s);
        if(fit>w)pen.setTextSize(size*w/fit);
        pen.setTextAlign(align==LEFT?Paint.Align.LEFT:align==RIGHT?Paint.Align.RIGHT:Paint.Align.CENTER);
        c.drawText(s,x,y-(pen.ascent()+pen.descent())*.5f-1,pen);
    }
    private final class Cell{
        final Canvas c;
        final int slot,w,h,bg,fg,raw,ac,number;
        final boolean inset;
        final String name,title,value,unit,reading;
        final float level;
        final int metric;
        Cell(Canvas c,int slot,int index,int w,int h,boolean inset){
            this.c=c;this.slot=slot;this.w=w;this.h=h;this.inset=inset;metric=index;
            bg=design.background;fg=ink(bg);raw=design.colors[slot];ac=accent(bg,raw);
            number=design.tint?ac:fg;
            name=labels[index];title=name+(inset?" "+readings[3]+units[3]:"");
            value=readings[index];unit=units[index];reading=value+unit;level=levels[index];
        }
        void draw(){
            switch(design.style){
                case 1:tile();break;
                case 2:focus();break;
                case 3:orbit();break;
                case 4:game();break;
                default:pulse();
            }
        }
        void center(String s,int rgb,int size,float y,int width){
            label(c,s,rgb,size,w*.5f,y,width,MIDDLE);
        }
        void track(int x,int y,int thickness,int surface,int color){
            if(level<0)return;
            float span=w-2*x;
            round(c,mix(surface,ink(surface),19),x,y,span,thickness,thickness*.5f);
            if(level>0)round(c,color,x,y,Math.max(1,level*span),thickness,thickness*.5f);
        }
        void pulse(){
            int rule=mix(bg,fg,19);
            if(slot==0){
                label(c,reading,ac,28,6,16,121,LEFT);
                label(c,metric==15?Lang.text("МІЙ ПК","MY PC"):title,fg,13,w-6,18,62,RIGHT);
                path.rewind();path.moveTo(135,18);path.lineTo(140,18);path.lineTo(143,10);path.lineTo(147,25);
                path.lineTo(151,15);path.lineTo(154,18);path.lineTo(158,18);
                stroke(ac,2);c.drawPath(path,pen);
                stroke(rule,1);c.drawLine(7,36,w-7,36,pen);
            }else if(slot<3){
                center(title,ac,15,12,w-8);center(reading,number,34,38,w-10);
                stroke(rule,1);c.drawLine(7,h-2,w-7,h-2,pen);
            }else{
                int y=level<0?22:14;
                label(c,title,ac,17,7,y,105,LEFT);label(c,reading,number,23,w-7,y-1,117,RIGHT);
                track(7,29,7,bg,ac);
            }
        }
        void tile(){
            int panel=mix(mix(bg,fg,6),raw,11),text=accent(panel,raw);
            round(c,panel,0,0,w-1,h-1,12);
            label(c,title,text,14,9,15,w-41,LEFT);
            stroke(text,1.6f);
            if(level>=0){
                stroke(mix(panel,text,34),2.6f);c.drawCircle(w-19.5f,14.5f,6.5f,pen);
                stroke(text,2.6f);c.drawArc(w-26,8,w-13,21,-90,360*level,false,pen);
            }else if(metric==12||metric==13){
                int x=w-20,sign=metric==12?1:-1;
                c.drawLine(x,8,x,20,pen);c.drawLine(x-5,14+sign,x,14+sign*6,pen);c.drawLine(x+5,14+sign,x,14+sign*6,pen);
            }else if(metric==16){
                c.drawRect(w-26,9,w-13,21,pen);c.drawLine(w-26,13,w-13,13,pen);
                c.drawLine(w-23,7,w-23,10,pen);c.drawLine(w-16,7,w-16,10,pen);
            }else if(metric==17){
                c.drawRect(w-27,9,w-14,18,pen);c.drawLine(w-24,21,w-11,21,pen);c.drawLine(w-11,21,w-11,12,pen);
            }else if(metric==9){
                c.drawRect(w-27,10,w-11,19,pen);for(int x=w-24;x<w-12;x+=5)c.drawLine(x,14,x,16,pen);
            }else{
                c.drawCircle(w-19.5f,14.5f,6.5f,pen);c.drawLine(w-20,11,w-20,15,pen);c.drawLine(w-20,15,w-17,17,pen);
            }
            center(reading,design.tint?text:ink(panel),32,45,w-14);
        }
        void focus(){
            if(slot==0){
                int face=design.tint?mix(bg,raw,11):raw==bg?ac:raw;
                round(c,face,0,0,w-1,h-1,15);
                center(title,ink(face),16,16,w-22);
                center(reading,design.tint?accent(face,raw):ink(face),56,level<0?58:53,w-20);
                track(15,85,5,face,ink(face));
            }else{
                center(title,mix(bg,fg,79),slot>2?13:15,10,w-5);
                center(reading,ac,slot>2?24:28,35,w-5);
                track(5,h-6,4,bg,ac);
            }
        }
        void orbit(){
            if(level<0){
                stroke(ac,2);pen.setPathEffect(dash);c.drawCircle(38.5f,47.5f,33.5f,pen);pen.setPathEffect(null);
            }else{
                stroke(mix(bg,fg,19),6);c.drawArc(5,14,72,81,130,280,false,pen);
                stroke(ac,6);c.drawArc(5,14,72,81,130,280*level,false,pen);
            }
            int split=value.lastIndexOf(':');
            String main=split>0?value.substring(0,split):value;
            String bottom=split>0?value.substring(split+1)+Lang.text(" с"," s"):unit;
            center(main,number,25,bottom.isEmpty()?48:41,57);
            if(!bottom.isEmpty())center(bottom,ac,14,63,38);
            center(title,ac,14,95,w-6);
        }
        void game(){
            if(slot==0){
                int panel=mix(bg,ac,13),face=design.tint?mix(bg,ac,6):ac;
                polygon(c,panel,123,0,w,0,w,h-13,w-13,h,123,h);
                polygon(c,face,0,12,12,0,154,0,131,h,0,h);
                label(c,reading,design.tint?accent(face,raw):ink(face),74,70,35,121,MIDDLE);
                label(c,title,accent(panel,raw),26,188,metric==15?35:22,69,MIDDLE);
                if(metric!=15)label(c,time,ink(panel),17,183,49,75,MIDDLE);
            }else if(slot<3){
                int panel=mix(bg,ac,10),text=accent(panel,raw);
                polygon(c,panel,0,0,w,0,w,h-9,w-9,h,0,h);
                round(c,text,0,0,3,h,0);
                label(c,title,text,14,56,11,95,MIDDLE);
                label(c,reading,design.tint?text:ink(panel),33,56,36,97,MIDDLE);
            }else{
                int a=inset?99:level<0?92:name.length()<=3?41:72;
                int b=level<0?123:reading.length()<=4?56:84;
                label(c,name,ac,17,2,15,a,LEFT);
                if(inset)label(c,readings[3]+units[3],number,19,46,15,53,LEFT);
                if(level>=0){
                    int count=a+b<=101?14:8;
                    float step=(w-b-a-14f)/count;
                    for(int i=0;i<count;i++){
                        float left=a+5+i*step,right=left+step-2;
                        int fill=Math.max(0,Math.min(100,Math.round(100*(level*count-i))));
                        polygon(c,mix(mix(bg,ac,21),ac,fill),left,22,left+5,8,right+5,8,right,22);
                    }
                }
                label(c,reading,number,21,w-1,15,b,RIGHT);
            }
        }
    }
}
