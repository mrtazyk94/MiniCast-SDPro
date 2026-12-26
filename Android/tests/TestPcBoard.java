package ua.minicast;

import java.io.*;
import java.util.*;
import java.nio.charset.StandardCharsets;
import static ua.minicast.PcBoard.*;

public final class TestPcBoard {
    static int checks;
    static void check(boolean ok){if(!ok)throw new AssertionError("Failed case "+checks);checks++;}
    static void reject(String invalid){
        try{PcBook.fromJson(invalid);throw new AssertionError("Accepted malformed board "+checks);}
        catch(IllegalArgumentException expected){checks++;}
    }
    public static void main(String[] args)throws Exception{
        PcBook base=new PcBook();
        String legacy=base.toJson();
        check(!legacy.contains("\"Board\"")&&legacy.contains("\"Version\":2"));
        check(PcBook.fromJson(legacy).board==null);
        base.board=new PcBoard();
        String json=base.toJson();
        check(json.contains("\"Version\":3"));
        check(json.equals(PcBook.fromJson(json).toJson()));
        check(json.equals(PcBook.read(new ByteArrayInputStream(json.getBytes(StandardCharsets.UTF_8))).toJson()));
        if(args.length==1&&"--samples".equals(args[0]))System.out.println(json);
        reject(json.replace("\"Version\":3","\"Version\":2"));
        reject(legacy.replace("\"Version\":2","\"Version\":3"));
        reject(json.replace("\"time\"","\"off\""));
        reject(json.replace("\"analog\"","\"unknown\""));
        reject(json.replace("\"Board\"","\"Extra\""));
        reject(json.replace("\"Enabled\":false","\"Enabled\":1"));
        reject(json.replace("\"Pages\"","\"Data\""));
        reject(json.replace("\"X\":0","\"X\":4"));
        reject(json.replace("\"Y\":0","\"Y\":4"));
        reject(json.replace("\"Y\":0","\"Y\":1"));
        reject(json.replace("\"W\":1","\"W\":0"));
        reject(json.replace("\"H\":1","\"H\":5"));
        reject(json.replace("\"Color\":12255210","\"Color\":16777216"));
        reject(json.replace("\"Active\":0,\"Pages\"","\"Active\":3,\"Pages\""));
        reject(json.replace("\"Key\":\"analog\"","\"Key\":\"analog\",\"Key\":\"clock\""));
        reject(json.replace("\"Style\":0}","\"Style\":3}"));
        reject(json.replace("\"X\":0","\"Y\":0"));
        reject(json.replace("\"Color\":","\"Color\":-"));
        reject(json.replace("\"Background\":660769","\"Background\":16777216"));
        reject(json.replace("\"Background\":660769","\"Tiles\":[]"));
        reject(json.replace("\"Background\":660769","\"Background\":660769,\"Background\":0"));
        reject(json.replace("\"Version\":3","\"Version\":3,\"Version\":3"));
        reject(json.replace("\"Version\":3","\"Version\":4"));
        reject(json.substring(0,json.length()-1));
        for(int i=legacy.length();i<json.length();i++)reject(json.substring(0,i));
        check(!supported("off")&&!supported("")&&!supported(null));
        check(usesWeather("sunset")&&usesWeather("weather")&&!usesWeather("cpu"));
        check(needsPC("fps")&&needsPC("cpuTemp")&&!needsPC("date")&&!needsPC("analog"));
        PcBook next=base.copy();next.board.enabled=true;
        List<String> keys=new ArrayList<>(Arrays.asList(PcBook.METRICS).subList(1,PcBook.METRICS.length));
        keys.addAll(Arrays.asList(EXTRA));check(keys.size()==28);
        for(int i=0;i<3;i++){
            Page page=next.board.pages[i];
            page.tiles.clear();page.background=i==0?0:0xffffff;
            for(int j=0;j<16;j++){
                page.tiles.add(new Tile(keys.get((16*i+j)%keys.size()),j%4,j/4,1,1,0xffffff-j,j%3));
                check(page.at(j%4,j/4)==j);
            }
            check(page.firstEmpty()==-1);
            page.check();next.board.active=i;
        }
        String filled=next.toJson();
        check(json.equals(base.toJson()));
        check(filled.length()<PcBook.LIMIT);
        check(PcBook.fromJson(filled).toJson().equals(filled));
        if(args.length==1&&"--samples".equals(args[0]))System.out.println(filled);
        Page p=next.board.current();
        check(!p.resize(0,2,1));
        check(!p.drop(0,4,2,0,0));
        check(p.drop(0,2,2,0,0)&&p.at(2,2)==0&&p.at(0,0)==10);
        p.tiles.remove(15);
        check(p.firstEmpty()==15);
        check(p.move(0,3,3)&&!p.move(0,3,2));
        check(p.firstEmpty()==10&&p.at(2,2)==-1);
        p=new Page(0,new Tile("analog",3,3,1,1,0x335588,1));
        check(p.resize(0,4,4));
        check(!p.resize(0,0,3)&&!p.resize(0,5,1));
        check(p.at(0,0)==0&&p.at(3,3)==0);
        check(p.resize(0,2,2)&&p.firstEmpty()==2);
        check(p.drop(0,3,3,1,1)&&p.at(2,2)==0);
        Random rnd=new Random(9);
        for(int i=0;i<500;i++){
            Page page=base.board.pages[i%3].copy();
            int index=rnd.nextInt(page.tiles.size());
            page.drop(index,rnd.nextInt(5),rnd.nextInt(5),0,0);
            page.theme(i%6);page.resize(index,rnd.nextInt(6),rnd.nextInt(6));
            page.check();check(page.tiles.size()==base.board.pages[i%3].tiles.size());
        }
        System.out.println("PASS "+checks+" board schema, editing and bounds checks");
    }
}
