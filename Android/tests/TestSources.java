package ua.minicast;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.util.Arrays;
import java.util.HashSet;

public final class TestSources {
    private static int checks;
    private static void check(boolean ok) {
        ++checks;
        if (!ok) throw new AssertionError("Test "+checks);
    }
    private static class InMemory extends HttpURLConnection {
        InMemory() throws Exception { super(new URL("http://192.168.4.1/")); }
        public void connect() { throw new AssertionError("No network"); }
        public boolean usingProxy() { return false; }
        public void disconnect() {}
        int length() { return fixedContentLength; }
    }
    public static void main(String[] args) throws Exception {
        HashSet<String> ids = new HashSet<>();
        for(int i=0;i<100;i++) {
            String id = SourceProtocol.newId();
            check(SourceProtocol.validId(id));
            check(ids.add(id));
        }
        check(!SourceProtocol.validId("abcdefg123456789"));
        check(!SourceProtocol.validId("ABCDEFAB12345678"));
        check(!SourceProtocol.validId("bad"));
        String full = "Л".repeat(24);
        check(SourceProtocol.validName(full));
        check(!SourceProtocol.validName(full+"a"));
        check(SourceProtocol.validName("🌎".repeat(12)));
        check(!SourceProtocol.validName("🌎".repeat(13)));
        check(!SourceProtocol.validName("Bad\nPhone"));
        check(!SourceProtocol.validName("Bad\rPhone"));
        check(!SourceProtocol.validName("Bad\u0000Phone"));
        check(!SourceProtocol.validName("\ud800"));
        check(!SourceProtocol.validName("  "));
        check(SourceProtocol.defaultName(full+"🌎").equals(full));
        check(SourceProtocol.defaultName("🌎".repeat(15)).equals("🌎".repeat(12)));
        check(SourceProtocol.defaultName(null).equals("Android"));
        String id = "abcdefab12345678";
        SourceProtocol p = new SourceProtocol(id,full);
        check(p.registration.length==73);
        check(Arrays.equals(p.registration,(id+"\nandroid\n"+full).getBytes(StandardCharsets.UTF_8)));
        check(Arrays.equals(p.identifier,id.getBytes(StandardCharsets.US_ASCII)));
        check(p.permitted(true,id,"manual"));
        check(p.permitted(true,id,"auto"));
        check(!p.permitted(true,id,"pause"));
        check(!p.permitted(false,id,"manual"));
        check(!p.permitted(false,id,"auto"));
        check(!p.permitted(true,"0123456789abcdef","auto"));
        check(!p.permitted(true,"","manual"));
        check(!p.permitted(true,id,"unknown"));
        check(SourceProtocol.legacy("0.1.1"));
        check(!SourceProtocol.legacy("0.2.0"));
        check(!SourceProtocol.legacy(""));
        check(SourceProtocol.INTERVAL>=2000&&SourceProtocol.INTERVAL<=3000);
        for(String path : new String[]{"/api/source","/api/leave","/api/select","/api/frame"}){
            InMemory conn = new InMemory();
            int count=path.equals("/api/frame")?115200:path.equals("/api/source")?73:16;
            SourceProtocol.configurePost(conn,path,"12345678",p,count);
            check("12345678".equals(conn.getRequestProperty("X-Pin")));
            if(path.equals("/api/frame"))check(id.equals(conn.getRequestProperty("X-Source")));
            else check(conn.getRequestProperty("X-Source")==null);
            check(conn.length()==count);
            check(conn.getRequestMethod().equals("POST"));
            check(!conn.getInstanceFollowRedirects());
        }
        InMemory conn = new InMemory();
        SourceProtocol.configurePost(conn,"/api/frame","12345678",null,115200);
        check(conn.getRequestProperty("X-Source")==null);
        try {
            SourceProtocol.configurePost(conn,"/api/source","12345678",null,73);
            throw new AssertionError();
        } catch(java.io.IOException expected) { check(true); }
        System.out.println("Passed "+checks+" assertions for session policy, UTF-8, IDs and request headers. No network.");
    }
}
