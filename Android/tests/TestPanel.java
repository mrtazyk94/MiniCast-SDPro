package ua.minicast;

import java.nio.charset.StandardCharsets;
import java.util.Arrays;
import static ua.minicast.PanelPolicy.*;

/** Host-only tests for values sent to the native clock API. */
public final class TestPanel {
    private static int count;
    private static void check(boolean condition){
        if(!condition)throw new AssertionError("Case "+count);
        count++;
    }
    interface Attempt { void run(); }
    static void rejects(Attempt test){
        try{ test.run(); throw new AssertionError("Expected rejection "+count); }
        catch(IllegalArgumentException expected){count++;}
    }
    public static void main(String[] args){
        check(direct(AP,"ap","MiniCast-ABC012","MiniCast-ABC012"));
        check(!direct("192.168.1.42","ap","MiniCast-ABC012","MiniCast-ABC012"));
        check(!direct(AP,"lan","MiniCast-ABC012","MiniCast-ABC012"));
        check(!direct(AP,"joining","MiniCast-ABC012","MiniCast-ABC012"));
        check(!direct(AP,"ap","MiniCast-ABC012","MiniCast-ABC013"));
        check(!direct(AP,"ap","MiniCast-ABC12","MiniCast-ABC12"));
        check(!direct(AP,"ap","MiniCast-ABC12G","MiniCast-ABC12G"));
        check(!direct(AP,"ap",null,null));
        String name="Мій Wi-Fi  ";
        String pass="  123456";
        byte[] actual=join(name,new StringBuilder(pass));
        check(Arrays.equals(actual,(name+"\n"+pass).getBytes(StandardCharsets.UTF_8)));
        check(join("я".repeat(16),"а".repeat(31)+"a").length==96);
        check(join("a","я".repeat(4)).length==10);
        rejects(()->join("я".repeat(17),"12345678"));
        rejects(()->join("","12345678"));
        rejects(()->join("net","1234567"));
        rejects(()->join("net","a".repeat(64)));
        rejects(()->join("net","я".repeat(32)));
        rejects(()->join("net","1234\n1234"));
        rejects(()->join("net","1234\r1234"));
        rejects(()->join("net\0","12345678"));
        rejects(()->join("net\nother","12345678"));
        rejects(()->join("net","12345678\ud800"));
        check(CITIES.length==PLACES.length+1);
        check(city(0,0)==CITIES.length-1);
        for(int i=0;i<PLACES.length;i++){
            int y=PLACES[i][0],x=PLACES[i][1];
            check(city(y,x)==i);
            check(y==coordinate(decimal(y),90));
            check(x==coordinate(decimal(x),180));
        }
        check(coordinate(" 49,42298 ",90)==4942298);
        check(coordinate("-180",180)==-18000000);
        check(coordinate("-12.000005",90)==-1200000);
        rejects(()->coordinate("90.00001",90));
        rejects(()->coordinate("-181",180));
        rejects(()->coordinate("1e1",180));
        rejects(()->coordinate("NaN",180));
        rejects(()->coordinate("13.4,5",180));
        check(style(0,0,true,30,65,true,4942298,2698713).equals("0,0,1,30,65,1,4942298,2698713"));
        check(style(4,3,false,0,5,false,-9000000,18000000).equals("4,3,0,0,5,0,-9000000,18000000"));
        for(int f=0;f<5;f++)for(int p=0;p<4;p++)for(int r:ROTATION)
            check(style(f,p,false,r,100,true,0,0).equals(f+","+p+",0,"+r+",100,1,0,0"));
        rejects(()->style(5,1,true,0,5,true,0,0));
        rejects(()->style(0,4,true,0,5,true,0,0));
        rejects(()->style(0,0,true,1,5,true,0,0));
        rejects(()->style(0,0,true,0,4,true,0,0));
        rejects(()->style(0,0,true,0,101,true,0,0));
        rejects(()->style(0,0,true,0,100,true,-9000001,0));
        rejects(()->style(0,0,true,0,100,true,0,18000001));
        for(int layout=-1;layout<=4;layout++)for(int game=-1;game<=1;game++)check(pc(layout,game).equals(layout+","+game));
        rejects(()->pc(-2,0));rejects(()->pc(5,0));rejects(()->pc(0,-2));rejects(()->pc(0,2));
        System.out.println("PASS "+count+" native panel checks");
    }
}
