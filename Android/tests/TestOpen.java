package ua.minicast;

import java.net.HttpURLConnection;
import java.net.URL;
import static ua.minicast.SourceProtocol.*;

public final class TestOpen {
    static int checks;
    static void check(boolean value) {
        if (!value) throw new AssertionError("Case " + checks);
        checks++;
    }
    static final class Mock extends HttpURLConnection {
        Mock() throws Exception { super(new URL("http://192.168.4.1/")); }
        public void connect() { throw new AssertionError("No network"); }
        public boolean usingProxy() { return false; }
        public void disconnect() {}
    }
    public static void main(String[] args) throws Exception {
        check(detect("MiniCast",240,"0.3.2",true,true,false)==OPEN);
        check(detect("MiniCast",240,"0.4.0",true,true,false)==OPEN);
        check(detect("MiniCast",240,"0.4.0",true,true,true)==SOURCES);
        check(detect("MiniCast",240,"0.3.2",true,true,true)==SOURCES);
        check(detect("MiniCast",240,"0.3.2",true,true,null)==SOURCES);
        check(detect("MiniCast",240,"0.3.2",true,true,"false")==SOURCES);
        check(detect("MiniCast",240,"0.3.2",true,false,false)==SOURCES);
        check(detect("MiniCast",240,"0.3.2",false,true,false)==UNKNOWN);
        check(detect("Other",240,"0.3.2",true,true,false)==UNKNOWN);
        check(detect("MiniCast",320,"0.3.2",true,true,false)==UNKNOWN);
        check(detect("MiniCast",240,"0.3.3",true,true,false)==SOURCES);
        check(detect("MiniCast",240,"0.3.1",true,true,false)==OPEN);
        check(detect("MiniCast",240,"0.3.1",true,true,true)==SOURCES);
        check(detect("MiniCast",240,"0.3.1",true,true,null)==SOURCES);
        check(detect("MiniCast",240,"0.3.1",true,true,"false")==SOURCES);
        check(detect("MiniCast",240,"0.3.1",true,false,false)==SOURCES);
        check(detect("MiniCast",240,"0.3.1",false,true,false)==UNKNOWN);
        check(detect("Other",240,"0.3.1",true,true,false)==UNKNOWN);
        check(detect("MiniCast",320,"0.3.1",true,true,false)==UNKNOWN);
        check(detect("MiniCast",240,"0.3.0",true,true,null)==SOURCES);
        check(detect("MiniCast",240,"0.2.0",true,null,null)==SOURCES);
        check(detect("MiniCast",240,"0.1.1",null,null,null)==LEGACY);
        SourceProtocol s=new SourceProtocol("1111222233334444","Телефон");
        for (String path: new String[]{REGISTER, SELECT, LEAVE, FRAME}) {
            Mock m = new Mock();
            configurePost(m,path,OPEN_HEADER,s,FRAME.equals(path)?115200:16);
            check("00000000".equals(m.getRequestProperty("X-Pin")));
            check("POST".equals(m.getRequestMethod()));
            check(!m.getInstanceFollowRedirects());
        }
        System.out.println(checks+" cases passed for open and classic panels.");
    }
}
