#pragma once
#include "MixConfig.h"
#include "Faces.h"

// A standalone page shares the existing font, clock digits, WMO symbols and
// single RGB565 scanline. It never stores or invents a reading from a PC.
namespace MixFace {
namespace detail {
using namespace Faces::art;

inline int lightness(Color c) {
    return ((c>>11)*3 + ((c>>5)&63)*3 + (c&31))*8/10;
}
inline const char* label(int key) {
    static const char* const names[]={
        "CPU TEMP","SSD TEMP","GPU TEMP","CPU %","GPU %","RAM %",
        "RAM USED","RAM FREE","RAM SIZE","DISK","BATTERY","NET IN","NET OUT","UPTIME",
        "ЧАС","ДАТА","FPS","ЧАС","ЧАС","ДЕНЬ","ПОГОДА","ВІДЧУТНО","ВОЛОГ.","ВІТЕР",
        "МІН","МАКС","СХІД","ЗАХІД"
    };
    return names[bound(key,0,27)];
}

struct Strip:View {
    Color canvas,fg;
    int left,top,cx,cy,w,h;
    Strip(const FaceData& f,Color canvas):View(f),canvas(canvas){}

    void write(const char* name,int x,int middle,int room,int scale,Color color) {
        if(y<middle-4*scale||y>middle+4*scale)return;
        int letters=widthOf(name);
        if(!letters||letters>room)return;
        scale=bound(room/letters,1,scale);
        center(x,middle-(7*scale)/2,name,scale,color);
    }
    void status(const char* name,bool needPc) {
        write(name,cx,top+h/4,w-4,h>56?3:2,p.accent);
        write(needPc?"NO PC":"--",cx,top+h*2/3,w-4,h>56?5:3,fg);
    }
    void timeRow(int hh,int mm,int ss,int middle,int limit,int room) {
        int size=bound((room-5)*10/(ss>=0?50:33),6,limit);
        int dw=(size*7)/10, gap=1+size/15;
        int two=dw*2+gap,colon=3+size/4,step=two+colon;
        int x=cx-(two+(ss>=0?step*2:step))/2;
        const int num[]={hh,mm,ss};
        for(int k=0;k<(ss>=0?3:2);k++){
            if(k) {
                int r=bound(size/13,1,6);
                disk(x-colon/2-1,middle-size/5,r,p.accent);
                disk(x-colon/2-1,middle+size/5,r,p.accent);
            }
            pair(x,middle-size/2,dw,size,gap,num[k],fg);
            x+=step;
        }
    }
    void digital(bool seconds) {
        if(w==56) {
            if(h==56) {
                timeRow(f.hour,f.minute,-1,seconds?cy-8:cy,22,w-4);
                if(seconds)pair(cx-8,cy+5,7,12,2,f.second,p.accent);
            }else{
                int dh=bound(h/4,18,36),dw=dh*3/5;
                pair(cx-dw-1,top+h/(seconds?5:4)-dh/2,dw,dh,2,f.hour,fg);
                pair(cx-dw-1,top+(seconds?h/2:h*3/4)-dh/2,dw,dh,2,f.minute,p.accent);
                if(seconds)pair(cx-10,top+h*4/5-7,9,15,2,f.second,p.accent);
            }
        } else {
            timeRow(f.hour,f.minute,seconds?f.second:-1,cy-(seconds?3:0),h*2/3,w-10);
            if(seconds) {
                rect(left+8,top+h-7,w-16,3,1,mix(p.bg,p.text,3));
                rect(left+8,top+h-7,(w-16)*f.second/59,3,1,p.accent);
            }
        }
    }
    void pointer(int ticks,int len,int tail,int thickness,Color c){
        int k=ticks/12,part=ticks%12;
        int dx=trig(k)*(12-part)+trig(k+1)*part;
        int dy=-trig(k+15)*(12-part)-trig(k+16)*part;
        stroke(cx-dx*tail/12288,cy-dy*tail/12288,cx+dx*len/12288,cy+dy*len/12288,thickness,c);
    }
    void dial() {
        const int r=(w<h?w:h)/2-5;
        for(int i=0;i<60;i+=(r>30?1:5)) {
            int yy=cy-radial(r,i+15);
            if(y<yy-r/6-1||y>yy+r/6+1)continue;
            if(i%5==0){
                int inner=r*7/8;
                stroke(cx+radial(inner,i),cy-radial(inner,i+15),cx+radial(r,i),yy,r/51,p.text);
            }
            else disk(cx+radial(r,i),yy,r/99,p.muted);
        }
        if(r>=76){
            int a=r*7/10;
            pair(cx-11,cy-a-8,10,16,2,12,p.text);
            digit(cx+a-5,cy-8,10,16,3,p.text);
            digit(cx-5,cy+a-8,10,16,6,p.text);
            digit(cx-a-5,cy-8,10,16,9,p.text);
        }
        pointer((f.hour%12)*60+f.minute,r/2,0,1+r/36,p.text);
        pointer(f.minute*12+f.second/5,r*3/4,0,1+r/62,p.text);
        pointer(f.second*12,r*9/10,r/6,r/82,p.accent);
        disk(cx,cy,2+r/24,p.accent);
        disk(cx,cy,1+r/80,p.bg);
    }
    void skyTile() {
        // Icons need up to 42*u pixels. Limit the footprint in one-cell tiles.
        if(h==56 && w>=116) {
            icon(left+25,cy,sky,1,p.bg);
            temp(left+47+(w-47)/2,top+5,w>116?31:25,f.temp,fg,p.bg);
            write(skyLabel(sky),left+47+(w-47)/2,top+43,w-51,2,p.accent);
        } else if(w==56 && h==56) {
            write(skyLabel(sky),cx,top+15,w-4,2,p.accent);
            temp(cx,top+27,19,f.temp,fg,p.bg);
        } else {
            const int scale=w>=116 && h>=176 ? 2:1;
            int th=bound(h/4,17,w==56?20:44);
            icon(cx,top+h/4,sky,scale,p.bg);
            temp(cx,top+h*61/100-th/2,th,f.temp,fg,p.bg);
            write(skyLabel(sky),cx,top+h*86/100,w-4,3,p.accent);
        }
    }
    void forecast(int key) {
        const bool sunKey=key==26||key==27;
        int v=key==21?f.feels:key==22?f.humidity:key==23?f.wind:key==24?f.low:key==25?f.high:
              key==26?f.sunrise:f.sunset;
        if(!f.weather||(sunKey && (v<=0||v>=1440))) {status(label(key),false);return;}
        if(f.stale)text(left+4,top+3,"~",1,p.accent);
        if(key==20){skyTile();return;}
        write(label(key),cx,top+h/4,w-4,h>=116?3:2,p.accent);
        int middle=top+h*2/3;
        if(sunKey) {
            timeRow(v/60,v%60,-1,middle,h*2/5,w-2);
        } else if(key==22||key==23||v<-99||v>99) {
            if(y<middle-24||y>middle+24)return;
            char s[15];
            snprintf(s,sizeof s,"%d%s",bound(v,-120,500),key==22?"%":key==23?" КМ/Г":" C");
            write(s,cx,middle,w-4,h>=116?6:3,fg);
        } else {
            int size=bound(h/3,16,w==56?20:w==116?40:55);
            temp(cx,middle-size/2,size,v,fg,p.bg);
        }
    }
    void tile(const MixCell& t) {
        top=t.y*60+2;h=t.h*60-4;
        if(y<top||y>=top+h)return;
        left=t.x*60+2;w=t.w*60-4;cx=left+w/2;cy=top+h/2;
        const Color chosen=rgb(t.color);
        p.bg=t.style==2?chosen:t.style==1?canvas:mix(canvas,chosen,2);
        const int light=lightness(p.bg);
        p.text=light>113?rgb(0x000000):rgb(0xffffff);
        int delta=lightness(chosen)-light;
        p.accent=t.style==2?p.text:delta>-84&&delta<84?mix(chosen,p.text,11):chosen;
        p.sun=light>145?rgb(0xb64900):rgb(0xffc747);
        p.muted=mix(p.bg,p.text,10);
        fg=t.style==1?p.accent:p.text;
        if(t.style!=1)rect(left,top,w,h,9,p.bg);

        int key=t.key;
        if(key<14 || key==16)status(label(key),true);
        else if(!f.validTime)status(label(key),false);
        else if(key==14 || key==17)digital(key==14);
        else if(key==15){
            write(monthName(f.month),cx,top+h/4,w-6,3,p.accent);
            int dh=bound(h/2-4,20,w==56?31:65),dw=dh*3/5;
            pair(cx-dw-1,top+h*2/3-dh/2,dw,dh,2,f.day,fg);
        }else if(key==18)dial();
        else if(key==19)write(dayName(f.weekday),cx,cy,w-6,h==56?4:7,fg);
        else forecast(key);
    }
};
} // namespace detail

inline void draw(const MixConfig& board,const FaceData& data){
    if(!board.valid()||!board.count){Faces::draw(data);return;}
    detail::Strip view(data,Faces::art::rgb(board.background));
    Panel::detail::paint([&](Panel::detail::Line& line){
        view.l=&line;view.y=line.y;
        line.run(0,240,view.canvas);
        for(unsigned i=0;i<board.count;i++)view.tile(board.tiles[i]);
    });
}
} // namespace MixFace
