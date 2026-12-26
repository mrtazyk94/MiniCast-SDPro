package ua.minicast;

import static ua.minicast.BoardWire.*;

public final class TestBoardWire {
    private static int checks;
    private static void check(boolean ok){if(!ok)throw new AssertionError(checks);checks++;}
    private static void invalid(String value){
        try{decode(value);throw new AssertionError("Accepted invalid wire data "+value);}
        catch(IllegalArgumentException expected){checks++;}
    }
    public static void main(String[] args){
        String[] keys={"cpuTemp","ssdTemp","gpuTemp","cpu","gpu","ram","ramUsed","ramFree","ramTotal","diskFree",
                "battery","netIn","netOut","uptime","time","date","fps","clock","analog","weekday","weather",
                "feels","humidity","wind","low","high","sunrise","sunset"};
        for(int i=0;i<28;i++){
            check(key(i).equals(keys[i])&&id(keys[i])==i);
            PcBoard.Page p=new PcBoard.Page(0,new PcBoard.Tile(key(i),0,0,4,4,0xffffff,2));
            String s=encode(p);
            check(s.length()==22&&s.endsWith("00442FFFFFF"));
            check(s.equals(encode(decode(s))));
            check(PcBoard.needsPC(key(i))==(i<14||i==16));
        }
        try{id("off");throw new AssertionError();}catch(IllegalArgumentException expected){checks++;}
        String first=encode(new PcBoard().current());
        check(first.startsWith("1,0A1521,1400311BAFFEA,15301108ED3FF"));
        for(int i=0;i<3;i++){
            String s=encode(PcBoard.preset(i));
            if(args.length>0&&args[0].equals("--samples"))System.out.println(s);
            check(s.equals(encode(decode(s))));
            check(s.equals(encode(saved(s,false))));
            check(s.equals(encode(saved(s,true))));
        }
        check(saved("none",false)==null);
        try{saved("none",true);throw new AssertionError();}catch(IllegalArgumentException expected){checks++;}
        invalid(null);invalid("");invalid("none");invalid("1,000000");
        PcBoard.Page many=new PcBoard.Page(0xff3344);
        for(int i=0;i<16;i++){
            many.tiles.add(new PcBoard.Tile(keys[i],i%4,i/4,1,1,i,i%3));
            String s=encode(many);check(s.length()==8+(i+1)*14&&s.equals(encode(decode(s))));
        }
        check(encode(many).length()==MAX);
        invalid(encode(many)+",0000110FFFFFF");
        invalid(first.replace("1400311","1400411")); // overlap
        for(String s:new String[]{"2800110","1705110","1250110","1700145","1700010","1705100","1205013","1200001","AB00110","0000000","000011A"}){
            invalid("1,AAAAAA,"+s+"ABCDEF");
        }
        String sample="1,987ABC,1000441FFFFFF";
        check(encode(decode(sample)).equals(sample));
        for(int i=0;i<sample.length();i++){
            invalid(sample.substring(0,i));
            invalid(sample.substring(0,i)+" "+sample.substring(i+1));
        }
        invalid(sample.toLowerCase(java.util.Locale.ROOT));invalid(sample+'\n');
        invalid(sample.replaceFirst("1,","0,"));invalid("1,abcabc,1400311abcdef");
        PcBoard.Page p=PcBoard.preset(0);
        check(p.firstEmpty()==-1&&p.insert(1,-1,"wind")==-1);
        check(p.insert(0,-1,"wind")==8);p.check();
        check(p.insert(0,0,"clock")==-1);
        p.tiles.remove(8);check(p.insert(0,2,"low")==8);
        p.check();check(encode(p).equals(encode(decode(encode(p)))));
        System.out.println("PASS "+checks+" standalone board wire and split checks");
    }
}
