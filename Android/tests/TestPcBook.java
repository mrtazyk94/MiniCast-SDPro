package ua.minicast;

import java.io.*;
import java.nio.charset.StandardCharsets;
import java.util.*;
import static ua.minicast.PcArt.*;

/** Standalone JVM tests. With --samples emits the JSON corpus for comparison
 * against DeskBook.Defaults(), DeskDesign.UseTheme and JavaScriptSerializer. */
public final class TestPcBook {
    static int checks;
    static void check(boolean ok){
        checks++;if(!ok)throw new AssertionError("Case "+checks);
    }
    static void invalid(String s){
        try{PcBook.fromJson(s);throw new AssertionError("Accepted invalid record "+checks);}
        catch(IllegalArgumentException expected){checks++;}
    }
    static void badColor(String value){
        try{PcBook.rgb(value);throw new AssertionError("Accepted color "+checks);}
        catch(IllegalArgumentException expected){checks++;}
    }
    static void samples(){
        System.out.println(new PcBook().toJson());
        for(int i=0;i<5;i++)for(int k=0;k<6;k++){
            PcBook b=new PcBook();
            b.active=i;b.autoGame=k%2==0;
            b.current().theme(k);b.current().tint=i%2==0;
            b.current().swap(1,4);
            System.out.println(b.toJson());
        }
        PcBook b=new PcBook();
        for(int i=0;i<18;i++){
            b.designs[i/6].keys[i%6]=PcBook.METRICS[i];
            b.designs[i/6].colors[i%6]=i*45671;
        }
        System.out.println(b.toJson());
    }
    public static void main(String[] args)throws Exception{
        if(args.length==1&&"--samples".equals(args[0])){samples();return;}
        PcBook base=new PcBook();
        String json=base.toJson();
        check(base.autoGame&&base.active==0&&base.designs.length==5);
        check(PcBook.METRICS.length==18&&new HashSet<>(Arrays.asList(PcBook.METRICS)).size()==18);
        check(base.current().background==0x0a1b23);
        check(base.current().keys[0].equals("time")&&base.current().colors[0]==0xf3faff);
        check(base.designs[4].keys[0].equals("fps")&&base.designs[4].colors[0]==0xe8fd6b);
        check(base.designs[4].gpuInset()==4);
        check(json.equals(PcBook.fromJson(json).toJson()));
        check(json.equals(PcBook.fromJson("\ufeff \r\n"+json.replace(",",",\n ")).toJson()));
        check(json.equals(PcBook.fromJson(json.replace("\"Active\":0,\"AutoGame\":true","\"AutoGame\":true,\"Active\":0")).toJson()));
        check(json.equals(PcBook.fromJson(json.replace("\"time\"","\"\\u0074ime\"")).toJson()));
        for(int i=0;i<5;i++)for(int k=0;k<6;k++){
            PcBook b=base.copy();b.active=i;
            b.current().theme(k);
            int[] order=i==0?new int[]{6,1,2,3,4,5}:i==2?new int[]{1,2,6,3,4,5}:new int[]{1,2,3,4,5,6};
            int[] palette=PcBook.PALETTES[k];
            check(b.current().background==palette[0]);
            for(int a=0;a<6;a++)check(b.current().colors[a]==palette[order[a]]);
            b.autoGame=false;b.current().tint=true;
            b.current().keys[1]="gpuTemp";check(b.current().gpuInset()==-1);
            for(int a=0;a<6;a++)for(int t=0;t<6;t++){
                String key=b.current().keys[a];int rgb=b.current().colors[a];
                b.current().swap(a,t);
                check(b.current().keys[t].equals(key)&&b.current().colors[t]==rgb);
                b.current().swap(t,a);
            }
            check(b.toJson().equals(PcBook.fromJson(b.toJson()).toJson()));
            check(base.toJson().equals(json));
        }
        for(int style=0;style<5;style++){
            int[][] a=AREAS[style];
            check(a.length==6);
            for(int i=0;i<6;i++){
                int[] box=a[i];
                check(box[0]>=0&&box[1]>=0&&box[0]+box[2]<=SIDE&&box[1]+box[3]<=SIDE);
                check(hit(style,box[0]+box[2]/2f,box[1]+box[3]/2f)==i);
                check(hit(style,box[0],box[1])==i);
                check(hit(style,box[0]+box[2]-1,box[1]+box[3]-1)==i);
            }
            check(hit(style,-1,0)==-1&&hit(style,241,241)==-1);
        }
        Random random=new Random(42);
        for(int i=0;i<1000;i++){
            int surface=random.nextInt(1<<24),raw=random.nextInt(1<<24);
            int accent=accent(surface,raw);
            double a=luma(surface)+.05,b=luma(accent)+.05;
            check(Math.max(a,b)/Math.min(a,b)>=4.4);
            check(mix(surface,raw,100)==raw&&mix(surface,raw,0)==surface);
            check(PcBook.rgb(PcBook.hex(raw))==raw);
        }
        check(PcBook.hex(0).equals("#000000")&&PcBook.rgb(" aBc123 ")==0xabc123);
        badColor("#f00");badColor("ffffff00");badColor("12x456");badColor("-fffff");badColor("0xffff");
        invalid(null);invalid("");invalid(json+"\n[]");invalid(json.substring(0,json.length()-1));
        invalid(json.replace("\"Active\":0","\"Active\":5"));
        invalid(json.replace("\"Active\":0","\"Active\":00"));
        invalid(json.replace("\"Active\":0","\"Active\":0.0"));
        invalid(json.replace("\"Version\":2","\"Version\":1"));
        invalid(json.replace("\"Version\":2","\"version\":2"));
        invalid(json.replace("\"Active\":0","\"Version\":2"));
        invalid(json.replace("\"AutoGame\":true","\"AutoGame\":\"true\""));
        invalid(json.replace("\"Style\":1","\"Style\":3"));
        invalid(json.replace("\"time\"","\"TIME\""));
        invalid(json.replace("\"cpu\"","\"network\""));
        invalid(json.replace("\"time\",",""));
        invalid(json.replace("\"Colors\":[","\"Colors\":[1,"));
        invalid(json.replace("\"TintValues\":false","\"TintValues\":0"));
        invalid(json.replace("\"Background\":"+base.current().background,"\"Background\":16777216"));
        invalid(json.replace("\"Background\":"+base.current().background,"\"Background\":-1"));
        invalid(json.replace("\"time\",\"cpuTemp\",\"ssdTemp\",\"cpu\",\"gpu\",\"ram\"",
                "\"off\",\"off\",\"off\",\"off\",\"off\",\"off\""));
        invalid("{\"a\":"+"[".repeat(13000));
        invalid(json+" ".repeat(PcBook.LIMIT));
        for(int n=0;n<json.length();n++)invalid(json.substring(0,n));
        byte[] raw=json.getBytes(StandardCharsets.UTF_8);
        check(PcBook.read(new ByteArrayInputStream(raw)).toJson().equals(json));
        try{PcBook.read(new ByteArrayInputStream(new byte[PcBook.LIMIT+1]));throw new AssertionError();}
        catch(IllegalArgumentException expected){checks++;}
        try{PcBook.read(new ByteArrayInputStream(new byte[]{(byte)0xc1,(byte)0x81}));throw new AssertionError();}
        catch(IOException expected){checks++;}
        System.out.println("PASS "+checks+" PC layout, wire, color and touch checks");
    }
}
