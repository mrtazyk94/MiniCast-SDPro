package ua.minicast;

import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;

public final class TestLayoutWire {
    static void check(boolean ok){if(!ok)throw new AssertionError();}
    static void session(InputStream in,OutputStream out)throws Exception{
        LayoutWire wire=new LayoutWire(in,out);
        check("MCED1 MiniCast-AABBCC 0123456789abcdef".equals(wire.read(96,5)));
        PcBook b=PcBook.fromJson(wire.receiveBook("001002"));
        check(b.toJson().equals(new PcBook().toJson()));
        wire.ping();
        b.active=4;
        b.current().colors[0]=0xabcdef;
        check("OK".equals(wire.save(b.toJson())));
        wire.send("BYE");
    }
    public static void main(String[] args)throws Exception{
        if(args.length==1){
            try(ServerSocket server=new ServerSocket(0,1,InetAddress.getByName("127.0.0.1"))){
                server.setSoTimeout(20000);
                System.out.println(server.getLocalPort());
                try(Socket peer=server.accept()){
                    peer.setSoTimeout(5000);
                    session(peer.getInputStream(),peer.getOutputStream());
                }
            }
        }else{
            ByteArrayOutputStream out=new ByteArrayOutputStream();
            String fixture="MCED1 MiniCast-AABBCC 0123456789abcdef\nBOOK "+new PcBook().toJson()+"\nPONG\nOK\n";
            session(new ByteArrayInputStream(fixture.getBytes(StandardCharsets.UTF_8)),out);
            String result=out.toString("UTF-8");
            check(result.startsWith("READY 001002\nPING\nSAVE ") && result.endsWith("\nBYE\n"));
            for(byte[] bad:new byte[][]{{13,10},{-1,10},{0,0,0,10},{42}}){
                try{new LayoutWire(new ByteArrayInputStream(bad),out).read(2,2);throw new AssertionError();}
                catch(IOException expected){}
            }
        }
        System.out.println("Android layout transfer passed");
    }
}
