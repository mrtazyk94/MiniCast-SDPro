package ua.minicast;

import java.io.*;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.util.concurrent.TimeUnit;

/** One command per line. Limit both the byte count and the time for a partial line. */
final class LayoutWire {
    static final int PORT=44391;
    private final BufferedInputStream in;
    private final OutputStream out;
    LayoutWire(InputStream input,OutputStream output){
        in=new BufferedInputStream(input);
        out=output;
    }
    String read(int limit,int seconds)throws IOException{
        long end=System.nanoTime()+TimeUnit.SECONDS.toNanos(seconds);
        byte[] data=new byte[limit];
        for(int n=0;n<=limit;n++){
            int x=in.read();
            if(x<0 || x=='\r' || System.nanoTime()>end)throw new IOException();
            if(x=='\n')return StandardCharsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(data,0,n)).toString();
            if(n<limit)data[n]=(byte)x;
        }
        throw new IOException();
    }
    void send(String line)throws IOException{
        if(line.indexOf('\n')>=0 || line.indexOf('\r')>=0 || line.length()>PcBook.LIMIT+5)throw new IOException();
        out.write((line+"\n").getBytes(StandardCharsets.UTF_8));
        out.flush();
    }
    String receiveBook(String digits)throws IOException{
        send("READY "+digits);
        String line=read(PcBook.LIMIT+5,90);
        if(!line.startsWith("BOOK "))throw new IOException();
        return PcBook.fromJson(line.substring(5)).toJson();
    }
    String save(String json)throws IOException{
        send("SAVE "+PcBook.fromJson(json).toJson());
        return read(16,25);
    }
    void ping()throws IOException{
        send("PING");
        if(!read(16,25).equals("PONG"))throw new IOException();
    }
}
