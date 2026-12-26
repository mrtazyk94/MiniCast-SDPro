package ua.minicast;

import java.util.ArrayList;
import java.util.Arrays;
import static ua.minicast.PcBook.require;

/** Three pages of non-overlapping 4 × 4 cells; geometry and data travel together. */
final class PcBoard {
    static final String[] EXTRA={"clock","analog","weekday","weather","feels","humidity","wind","low","high","sunrise","sunset"};
    static boolean supported(String key){return PcBook.metric(key)>0||Arrays.asList(EXTRA).contains(key);}
    static boolean needsPC(String key){return PcBook.metric(key)>0&&!"time".equals(key)&&!"date".equals(key);}
    static boolean usesWeather(String key){return Arrays.asList(EXTRA).indexOf(key)>=3;}
    boolean enabled;
    int active;
    final Page[] pages=new Page[3];
    PcBoard(){for(int i=0;i<3;i++)pages[i]=preset(i);}
    private PcBoard(PcBoard other){
        enabled=other.enabled;active=other.active;
        for(int i=0;i<3;i++)pages[i]=other.pages[i].copy();
    }
    PcBoard copy(){return new PcBoard(this);}
    Page current(){return pages[active];}
    static Page preset(int index){
        switch(index){
            case 0:return new Page(0x0A1521,
                new Tile("time",0,0,3,1,0xBAFFEA,1),
                new Tile("date",3,0,1,1,0x8ED3FF,0),
                new Tile("weather",0,1,2,2,0x78CEFF,0),
                new Tile("fps",2,1,2,2,0x81F4C3,2),
                new Tile("cpuTemp",0,3,1,1,0xFFBD72,0),
                new Tile("gpuTemp",1,3,1,1,0xFF9DA4,0),
                new Tile("cpu",2,3,1,1,0x8BD7FF,0),
                new Tile("gpu",3,3,1,1,0xC6A4FF,0));
            case 1:return new Page(0xF5F1E7,
                new Tile("analog",0,0,3,3,0xBE4524,1),
                new Tile("weekday",3,0,1,1,0x143747,2),
                new Tile("date",3,1,1,1,0x143747,0),
                new Tile("humidity",3,2,1,1,0x046058,0),
                new Tile("weather",0,3,2,1,0x123B4C,2),
                new Tile("sunrise",2,3,1,1,0xC05D00,0),
                new Tile("sunset",3,3,1,1,0x984C70,0));
            case 2:return new Page(0x121118,
                new Tile("fps",0,0,2,2,0xE2FC6B,2),
                new Tile("clock",2,0,2,1,0xFFFFFF,1),
                new Tile("ram",2,1,2,1,0xFF8DA7,0),
                new Tile("cpuTemp",0,2,2,1,0x67E8C4,0),
                new Tile("gpuTemp",2,2,2,1,0xFFB96F,0),
                new Tile("cpu",0,3,2,1,0x75C8FE,0),
                new Tile("gpu",2,3,2,1,0xBE9AFF,0));
            default:throw new IllegalArgumentException();
        }
    }

    static final class Tile {
        String key;
        int x,y,w,h,color,style;
        Tile(String key,int x,int y,int w,int h,int color,int style){
            this.key=key;this.x=x;this.y=y;this.w=w;this.h=h;this.color=color;this.style=style;
        }
        Tile copy(){return new Tile(key,x,y,w,h,color,style);}
        boolean contains(int col,int row){return col>=x&&row>=y&&col<x+w&&row<y+h;}
        void place(Tile other){x=other.x;y=other.y;w=other.w;h=other.h;}
    }
    static final class Page {
        int background;
        final ArrayList<Tile> tiles=new ArrayList<>();
        Page(int rgb,Tile... initial){background=rgb;tiles.addAll(Arrays.asList(initial));}
        Page copy(){
            Page p=new Page(background);
            for(Tile t:tiles)p.tiles.add(t.copy());
            return p;
        }
        int at(int x,int y){
            for(int i=0;i<tiles.size();i++)if(tiles.get(i).contains(x,y))return i;
            return -1;
        }
        int firstEmpty(){
            for(int p=0;p<16;p++)if(at(p%4,p/4)<0)return p;
            return -1;
        }
        boolean fits(int self,int x,int y,int w,int h){
            if(x<0||y<0||w<1||h<1||w>4||h>4||x>4-w||y>4-h)return false;
            for(int i=0;i<tiles.size();i++)if(self!=i){
                Tile t=tiles.get(i);
                if(x<t.x+t.w&&t.x<x+w&&y<t.y+t.h&&t.y<y+h)return false;
            }
            return true;
        }
        boolean move(int index,int x,int y){
            Tile t=tiles.get(index);
            if(!fits(index,x,y,t.w,t.h))return false;
            t.x=x;t.y=y;return true;
        }
        // Keep the top-left corner when possible. Allow growth left/up if
        // needed, while retaining the original footprint on the growing axis.
        boolean resize(int index,int w,int h){
            if(w<=0||h<=0||w>4||h>4)return false;
            Tile t=tiles.get(index);
            for(int y=t.y;y>=Math.max(0,t.y-Math.max(0,h-t.h));y--){
                for(int x=t.x;x>=Math.max(0,t.x-Math.max(0,w-t.w));x--){
                    if(!fits(index,x,y,w,h))continue;
                    t.x=x;t.y=y;t.w=w;t.h=h;return true;
                }
            }
            return false;
        }
        void swap(int a,int b){
            Tile x=tiles.get(a),y=tiles.get(b),saved=x.copy();
            x.place(y);y.place(saved);
        }
        // Add to the requested empty cell, or split the selected rectangle
        // if the page is full. No existing reading is lost.
        int insert(int selected,int cell,String key){
            if(!supported(key)||cell>=16)return -1;
            int color=PcArt.ink(background)==0xffffff?PcBook.PALETTES[0][1+tiles.size()%6]:0x175681;
            Tile t=new Tile(key,0,0,1,1,color,0);
            if(cell<0)cell=firstEmpty();
            if(cell>=0){
                if(at(cell%4,cell/4)>=0)return -1;
                t.x=cell%4;t.y=cell/4;
            }else{
                Tile from=tiles.get(selected);
                if(from.w==1&&from.h==1)return -1;
                t.place(from);
                if(from.w>=from.h){
                    from.w=(from.w+1)/2;t.x+=from.w;t.w-=from.w;
                }else{
                    from.h=(from.h+1)/2;t.y+=from.h;t.h-=from.h;
                }
            }
            tiles.add(t);
            return tiles.size()-1;
        }
        // A drag onto another widget exchanges its rectangle, even with
        // unequal sizes. A drop in empty space never displaces a neighbour.
        boolean drop(int index,int x,int y,int grabX,int grabY){
            if(x<0||x>=4||y<0||y>=4)return false;
            int other=at(x,y);
            Tile t=tiles.get(index);
            if(other>=0&&other!=index){swap(index,other);return true;}
            return move(index,Math.max(0,Math.min(4-t.w,x-grabX)),Math.max(0,Math.min(4-t.h,y-grabY)));
        }
        void theme(int theme){
            int[] p=PcBook.PALETTES[theme];background=p[0];
            for(int i=0;i<tiles.size();i++)tiles.get(i).color=p[1+i%6];
        }
        void check(){
            require(background>=0&&background<=0xffffff&&!tiles.isEmpty()&&tiles.size()<=16);
            for(int i=0;i<tiles.size();i++){
                Tile t=tiles.get(i);
                require(supported(t.key)&&t.color>=0&&t.color<=0xffffff&&t.style>=0&&t.style<=2);
                require(fits(i,t.x,t.y,t.w,t.h));
            }
        }
    }
    void write(StringBuilder out){
        require(active>=0&&active<3);
        out.append("{\"Enabled\":").append(enabled).append(",\"Active\":").append(active).append(",\"Pages\":[");
        for(int i=0;i<3;i++){
            if(i>0)out.append(',');
            Page p=pages[i];p.check();
            out.append("{\"Background\":").append(p.background).append(",\"Tiles\":[");
            for(int j=0;j<p.tiles.size();j++){
                if(j!=0)out.append(',');
                Tile t=p.tiles.get(j);
                out.append("{\"Key\":\"").append(t.key).append("\",\"X\":").append(t.x)
                    .append(",\"Y\":").append(t.y).append(",\"W\":").append(t.w).append(",\"H\":").append(t.h)
                    .append(",\"Color\":").append(t.color).append(",\"Style\":").append(t.style).append('}');
            }
            out.append("]}");
        }
        out.append("]}");
    }
    static PcBoard read(PcBook.Reader r){
        r.expect('{');
        PcBoard b=new PcBoard();
        int seen=0;
        for(int i=0;i<3;i++){
            if(i>0)r.expect(',');
            String k=r.word();r.expect(':');
            switch(k){
                case "Enabled":seen|=1;b.enabled=r.bool();break;
                case "Active":seen|=2;b.active=r.number();require(b.active<3);break;
                case "Pages":
                    seen|=4;r.expect('[');
                    for(int n=0;n<3;n++){if(n>0)r.expect(',');b.pages[n]=readPage(r);}
                    r.expect(']');break;
                default:throw new IllegalArgumentException();
            }
        }
        r.expect('}');require(seen==7);return b;
    }
    private static Page readPage(PcBook.Reader r){
        r.expect('{');
        Page p=new Page(-1);
        for(int i=0;i<2;i++){
            if(i>0)r.expect(',');
            String k=r.word();r.expect(':');
            switch(k){
                case "Background":p.background=r.number();break;
                case "Tiles":
                    r.expect('[');
                    do{
                        require(p.tiles.size()<16);
                        p.tiles.add(readTile(r));
                    }while(r.take(','));
                    r.expect(']');break;
                default:throw new IllegalArgumentException();
            }
        }
        r.expect('}');p.check();return p;
    }
    private static Tile readTile(PcBook.Reader r){
        r.expect('{');
        Tile t=new Tile(null,-1,-1,-1,-1,-1,-1);
        for(int i=0;i<7;i++){
            if(i>0)r.expect(',');
            String k=r.word();r.expect(':');
            switch(k){
                case "Key":t.key=r.word();break;
                case "X":t.x=r.number();break;
                case "Y":t.y=r.number();break;
                case "W":t.w=r.number();break;
                case "H":t.h=r.number();break;
                case "Color":t.color=r.number();break;
                case "Style":t.style=r.number();break;
                default:throw new IllegalArgumentException();
            }
        }
        r.expect('}');return t;
    }
}
