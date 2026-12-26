package ua.minicast;

import java.io.IOException;
import java.io.InputStream;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.util.Arrays;
import java.util.Locale;

/** DeskBook v2 or v3. Keep v2 byte-compatible until the first board edit. */
final class PcBook {
    static final int LIMIT=16384;
    static final String[] METRICS={"off","cpuTemp","ssdTemp","gpuTemp","cpu","gpu","ram","ramUsed","ramFree","ramTotal",
            "diskFree","battery","netIn","netOut","uptime","time","date","fps"};
    static final int[][] PALETTES={
        {0x0A1B23,0x55EBB7,0xFFBF62,0x55EBB7,0x65BFFF,0xFFBF62,0xF3FAFF},
        {0x17152C,0xC6A1FF,0xFF9FBA,0x55E4DE,0xFFD366,0xC6A1FF,0xF2EFFB},
        {0x071923,0xFFB361,0xFFF3D8,0x9FC5FF,0x72EED6,0xFFB361,0xFFF3D8},
        {0x071D1B,0x4FF2C0,0x7FBBFF,0xFFD169,0xFF91A1,0x4FF2C0,0xE8FFF9},
        {0xF2F5FA,0x1552AD,0xB43F2A,0x15775B,0x6741BF,0xA04173,0x1F3046},
        {0x101113,0xFFFFFF,0xC5C7CB,0xE8FD6B,0xC5C7CB,0xFFFFFF,0xE8FD6B}
    };
    private static final String[][] PRESETS={
        {"time","cpuTemp","ssdTemp","cpu","gpu","ram"},
        {"cpuTemp","ssdTemp","cpu","gpu","ram","time"},
        {"cpuTemp","ssdTemp","time","cpu","gpu","ram"},
        {"cpu","gpu","ram","cpuTemp","ssdTemp","time"},
        {"fps","cpuTemp","ssdTemp","cpu","gpu","ram"}
    };
    static int metric(String key){return Arrays.asList(METRICS).indexOf(key);}
    static String hex(int rgb){
        require(rgb>=0&&rgb<=0xffffff);
        return String.format(Locale.ROOT,"#%06X",rgb);
    }
    static int rgb(String hex){
        String s=hex.trim();
        require(s.matches("#?[0-9a-fA-F]{6}"));
        return Integer.parseInt(s.substring(s.length()-6),16);
    }
    static final class Design {
        final int style;
        int background;
        boolean tint;
        final String[] keys;
        final int[] colors;
        Design(int style){
            require(style>=0&&style<5);
            this.style=style;
            keys=PRESETS[style].clone();
            if(style==4){
                background=0x101113;
                colors=new int[]{0xE8FD6B,0x5EE8BC,0xFFB56B,0x68CFFF,0xC9A1FF,0xFF839B};
            }else{
                colors=new int[6];
                theme(style);
            }
        }
        private Design(Design other){
            style=other.style;background=other.background;tint=other.tint;
            keys=other.keys.clone();colors=other.colors.clone();
        }
        void theme(int theme){
            int[] p=PALETTES[theme];
            int[] order=style==0?new int[]{6,1,2,3,4,5}:style==2?new int[]{1,2,6,3,4,5}:new int[]{1,2,3,4,5,6};
            background=p[0];
            for(int i=0;i<6;i++)colors[i]=p[order[i]];
        }
        void swap(int a,int b){
            String k=keys[a];keys[a]=keys[b];keys[b]=k;
            int n=colors[a];colors[a]=colors[b];colors[b]=n;
        }
        int visible(){
            int n=0;
            for(String s:keys)if(!"off".equals(s))n++;
            return n;
        }
        int gpuInset(){
            return Arrays.asList(keys).contains("gpuTemp")?-1:Arrays.asList(keys).indexOf("gpu");
        }
        void check(int index){
            require(index==style&&background>=0&&background<=0xffffff&&visible()>0);
            for(int i=0;i<6;i++)require(metric(keys[i])>=0&&colors[i]>=0&&colors[i]<=0xffffff);
        }
    }
    int active;
    boolean autoGame=true;
    PcBoard board;
    final Design[] designs=new Design[5];
    PcBook(){for(int i=0;i<5;i++)designs[i]=new Design(i);}
    private PcBook(PcBook other){
        active=other.active;autoGame=other.autoGame;
        board=other.board==null?null:other.board.copy();
        for(int i=0;i<5;i++)designs[i]=new Design(other.designs[i]);
    }
    PcBook copy(){return new PcBook(this);}
    Design current(){return designs[active];}

    // The only serialized strings are whitelisted ASCII metric names.
    String toJson(){
        require(active>=0&&active<5);
        StringBuilder out=new StringBuilder(1280);
        out.append("{\"Version\":").append(board==null?2:3).append(",\"Active\":").append(active)
                .append(",\"AutoGame\":").append(autoGame).append(",\"Designs\":[");
        for(int i=0;i<5;i++){
            Design d=designs[i];d.check(i);
            if(i!=0)out.append(',');
            out.append("{\"Style\":").append(i).append(",\"Background\":").append(d.background)
                    .append(",\"TintValues\":").append(d.tint).append(",\"Keys\":[");
            for(int n=0;n<6;n++){if(n!=0)out.append(',');out.append('"').append(d.keys[n]).append('"');}
            out.append("],\"Colors\":[");
            for(int n=0;n<6;n++){if(n!=0)out.append(',');out.append(d.colors[n]);}
            out.append("]}");
        }
        out.append(']');
        if(board!=null){
            out.append(",\"Board\":");
            board.write(out);
        }
        require(out.length()<LIMIT);
        return out.append('}').toString();
    }

    static PcBook read(InputStream input)throws IOException{
        byte[] bytes=new byte[LIMIT+1];int n=0;
        while(n<bytes.length){
            int k=input.read(bytes,n,bytes.length-n);
            if(k<0)break;
            if(k==0)throw new IOException();
            n+=k;
        }
        require(n<=LIMIT);
        return fromJson(StandardCharsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(bytes,0,n)).toString());
    }

    // Schema-specific, nonrecursive reader. Reject coercions, missing/duplicate
    // fields, extra arrays, invalid colors and hidden-only designs before editing.
    static PcBook fromJson(String s){
        require(s!=null&&s.length()<=LIMIT&&s.getBytes(StandardCharsets.UTF_8).length<=LIMIT);
        Reader r=new Reader(s);
        PcBook b=new PcBook();
        r.expect('{');
        int seen=0,version=0;
        boolean ended=false;
        for(int i=0;i<5;i++){
            if(i!=0)r.expect(',');
            String key=r.word();r.expect(':');
            switch(key){
                case "Version":seen|=1;version=r.number();break;
                case "Active":seen|=2;b.active=r.number();require(b.active<5);break;
                case "AutoGame":seen|=4;b.autoGame=r.bool();break;
                case "Designs":
                    seen|=8;r.expect('[');
                    for(int n=0;n<5;n++){
                        if(n!=0)r.expect(',');
                        r.design(b.designs[n]);
                    }
                    r.expect(']');break;
                case "Board":seen|=16;b.board=PcBoard.read(r);break;
                default:throw new IllegalArgumentException();
            }
            require(Integer.bitCount(seen)==i+1);
            if(r.take('}')){ended=true;break;}
        }
        r.space();
        require(ended&&((seen==15&&version==2)||(seen==31&&version==3))&&r.pos==s.length());
        return b;
    }
    static void require(boolean ok){if(!ok)throw new IllegalArgumentException();}
    static final class Reader {
        final String s;int pos;
        Reader(String s){this.s=s;pos=s.startsWith("\ufeff")?1:0;}
        void space(){while(pos<s.length()&&" \t\r\n".indexOf(s.charAt(pos))>=0)pos++;}
        boolean take(char c){
            space();
            if(pos>=s.length()||s.charAt(pos)!=c)return false;
            pos++;
            return true;
        }
        void expect(char c){space();require(pos<s.length()&&s.charAt(pos++)==c);}
        int number(){
            space();
            int begin=pos;
            while(pos<s.length()&&s.charAt(pos)>='0'&&s.charAt(pos)<='9')pos++;
            require(pos>begin&&pos-begin<=8&&(pos==begin+1||s.charAt(begin)!='0'));
            return Integer.parseInt(s.substring(begin,pos));
        }
        boolean bool(){
            space();
            if(s.startsWith("true",pos)){pos+=4;return true;}
            require(s.startsWith("false",pos));pos+=5;return false;
        }
        String word(){
            expect('"');
            StringBuilder out=new StringBuilder();
            while(pos<s.length()&&s.charAt(pos)!='"'){
                char c=s.charAt(pos++);
                if(c=='\\'){
                    require(s.startsWith("u",pos)&&pos+5<=s.length());
                    String hex=s.substring(pos+1,pos+5);require(hex.matches("[0-9a-fA-F]{4}"));
                    c=(char)Integer.parseInt(hex,16);pos+=5;
                }
                require(((c>='a'&&c<='z')||(c>='A'&&c<='Z'))&&out.length()<18);
                out.append(c);
            }
            expect('"');return out.toString();
        }
        void design(Design d){
            expect('{');
            int seen=0;
            for(int i=0;i<5;i++){
                if(i!=0)expect(',');
                String key=word();expect(':');
                switch(key){
                    case "Style":seen|=1;require(number()==d.style);break;
                    case "Background":seen|=2;d.background=number();break;
                    case "TintValues":seen|=4;d.tint=bool();break;
                    case "Keys":
                        seen|=8;expect('[');
                        for(int n=0;n<6;n++){if(n!=0)expect(',');d.keys[n]=word();}
                        expect(']');break;
                    case "Colors":
                        seen|=16;expect('[');
                        for(int n=0;n<6;n++){if(n!=0)expect(',');d.colors[n]=number();}
                        expect(']');break;
                    default:throw new IllegalArgumentException();
                }
            }
            expect('}');require(seen==31);d.check(d.style);
        }
    }
}
