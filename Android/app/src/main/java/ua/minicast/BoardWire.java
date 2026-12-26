package ua.minicast;

import java.util.Arrays;
import static ua.minicast.PcBook.require;

/** MiniCast 0.4 board wire format. Layout only, no preview values or labels. */
final class BoardWire {
    static final int MAX=232;
    private static final int LEGACY_KEYS=PcBook.METRICS.length-1;
    private BoardWire(){}

    static int id(String key){
        int legacy=PcBook.metric(key);
        if(legacy>0)return legacy-1;
        int extra=Arrays.asList(PcBoard.EXTRA).indexOf(key);
        require(extra>=0);
        return LEGACY_KEYS+extra;
    }
    static String key(int id){
        require(id>=0&&id<LEGACY_KEYS+PcBoard.EXTRA.length);
        return id<LEGACY_KEYS?PcBook.METRICS[id+1]:PcBoard.EXTRA[id-LEGACY_KEYS];
    }
    static String encode(PcBoard.Page page){
        require(page!=null);
        page.check();
        StringBuilder out=new StringBuilder(MAX);
        out.append("1,").append(PcBook.hex(page.background),1,7);
        for(PcBoard.Tile t:page.tiles){
            int id=id(t.key);
            out.append(',').append(id/10).append(id%10).append(t.x).append(t.y)
               .append(t.w).append(t.h).append(t.style).append(PcBook.hex(t.color),1,7);
        }
        return out.toString();
    }
    private static int digit(String s,int pos){
        char c=s.charAt(pos);require(c>='0'&&c<='9');return c-'0';
    }
    private static int color(String s,int pos){
        int result=0;
        for(int i=0;i<6;i++){
            char c=s.charAt(pos+i);
            require((c>='0'&&c<='9')||(c>='A'&&c<='F'));
            result=16*result+(c<='9'?c-'0':c-'A'+10);
        }
        return result;
    }
    static PcBoard.Page decode(String s){
        require(s!=null&&s.length()>=22&&s.length()<=MAX&&(s.length()-8)%14==0&&s.startsWith("1,"));
        PcBoard.Page p=new PcBoard.Page(color(s,2));
        for(int i=8;i<s.length();i+=14){
            require(s.charAt(i)==',');
            String key=key(digit(s,i+1)*10+digit(s,i+2));
            p.tiles.add(new PcBoard.Tile(key,digit(s,i+3),digit(s,i+4),digit(s,i+5),digit(s,i+6),color(s,i+8),digit(s,i+7)));
        }
        p.check();return p;
    }
    static PcBoard.Page saved(String s,boolean enabled){
        if("none".equals(s)){require(!enabled);return null;}
        return decode(s);
    }
}
