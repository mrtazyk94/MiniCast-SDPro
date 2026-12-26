package ua.minicast;

import android.content.Context;
import android.net.Network;
import android.os.SystemClock;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import org.json.JSONException;
import org.json.JSONObject;

/** Settings session bound to one directly reachable unit on one Wi-Fi network.
 * No redirects, web UI or cached passwords. */
final class ClockLink {
    static final class Problem extends IOException { Problem(String why) { super(why); } }
    static final class LostReply extends IOException {}
    final String ip, name, version, mode;
    final boolean ap, pc, boards;
    final Network network;
    private final Context app;

    ClockLink(Context context, String address) throws IOException, JSONException {
        app=context.getApplicationContext();
        ip=address;
        network=LocalLink.localNetwork(app,ip);
        JSONObject info=info();
        name=info.getString("unit");
        version=info.getString("version");
        mode=info.getString("mode");
        pc=Boolean.TRUE.equals(info.opt("pcLayouts"));
        boards="0.4.0".equals(version)&&pc&&Boolean.TRUE.equals(info.opt("boards"));
        ap=PanelPolicy.direct(ip,mode,name,name);
        if (!ap && !"lan".equals(mode)) throw new Problem(Lang.text("Годинник під’єднується. Повторіть пошук за 25 секунд.", "Clock is connecting. Search again in 25 seconds."));
    }

    private JSONObject info() throws IOException, JSONException {
        JSONObject data=exchange("info",null,null);
        if (SourceProtocol.detect(data.opt("device"),data.opt("side"),data.optString("version",""),
                data.opt("sources"),data.opt("faces"),data.opt("pinRequired")) != SourceProtocol.OPEN
                || !PanelPolicy.unit(data.optString("unit","")))
            throw new Problem(Lang.text("Для керування потрібна MiniCast 0.3.1, 0.3.2 або 0.4.0. Для старих версій доступна трансляція.", "Controls require MiniCast 0.3.1, 0.3.2 or 0.4.0. Older versions support screen mirroring."));
        return data;
    }

    void verify() throws IOException, JSONException {
        if (!network.equals(LocalLink.localNetwork(app,ip))) throw new Problem(Lang.text("Wi-Fi змінився. Під’єднайтеся до годинника знову.", "Wi-Fi changed. Reconnect to the clock."));
        JSONObject d=info();
        if (!name.equals(d.getString("unit")) || !version.equals(d.getString("version")) ||
                (boards && !Boolean.TRUE.equals(d.opt("boards"))) ||
                !mode.equals(d.getString("mode")) || (ap && !PanelPolicy.direct(ip,d.getString("mode"),d.getString("unit"),name)))
            throw new Problem(Lang.text("Змінився пристрій або режим Wi-Fi. Перевірте вибір.", "The device or Wi-Fi mode changed. Check your selection."));
    }

    void join(byte[] body) throws IOException, JSONException {
        if (!ap || body==null || body.length>96 || body.length<10) throw new IOException();
        verify();
        exchange("wifi",body,null);
    }

    JSONObject post(String command,String value) throws IOException, JSONException {
        switch(command) {
            case "networks": if (!ap) throw new IOException(); break;
            case "direct": if (ap) throw new IOException(); break;
            case "pc": if (!pc) throw new IOException(); break;
            case "board": if (!boards || ap) throw new IOException(); break;
            case "dial": case "time": case "style": case "clock": case "forecast":
            case "brightness": case "home": case "sources": case "select": break;
            default: throw new IOException();
        }
        byte[] body=value.getBytes(StandardCharsets.UTF_8);
        if (body.length==0 || body.length>("forecast".equals(command)?1450:"board".equals(command)?232:96)) throw new IOException();
        return exchange(command,body,null);
    }

    void photo(String id,byte[] rgb) throws IOException, JSONException {
        if (!SourceProtocol.validId(id) || rgb.length!=ScreenPixels.SIZE) throw new IOException();
        verify();
        exchange("source",(id+"\nandroid\n"+Lang.text("Фото з телефона", "Phone photo")).getBytes(StandardCharsets.UTF_8),null);
        JSONObject state=post("select",id);
        if (!id.equals(state.getString("active"))) throw new IOException();
        exchange("frame",rgb,id);
    }

    private JSONObject exchange(String operation,byte[] body,String source) throws IOException, JSONException {
        if (Thread.currentThread().isInterrupted()) throw new InterruptedIOException();
        URL url=new URL("http://"+ip+"/api/"+operation);
        HttpURLConnection c=(HttpURLConnection)network.openConnection(url,Proxy.NO_PROXY);
        int timeout="networks".equals(operation)?24000:"frame".equals(operation)?15000:8000;
        boolean sent=false;
        try {
            configure(c,timeout);
            if (body!=null) {
                c.setRequestMethod("POST");
                c.setRequestProperty("Content-Type","application/octet-stream");
                c.setRequestProperty("X-MiniCast","1");
                if (source!=null) c.setRequestProperty("X-Source",source);
                c.setDoOutput(true);
                c.setFixedLengthStreamingMode(body.length);
                try(OutputStream out=c.getOutputStream()) {
                    if(Thread.currentThread().isInterrupted())throw new InterruptedIOException();
                    out.write(body);
                }
                sent=true;
            }
            int code=c.getResponseCode();
            if (code==409) throw new Problem(Lang.text("Пристрій уже від’єднався або змінює мережу. Оновіть список.", "The device disconnected or is switching networks. Refresh the list."));
            if (code==503) throw new Problem(Lang.text("Годинник зайнятий. Спробуйте за кілька секунд.", "The clock is busy. Try again in a few seconds."));
            if (code==422) throw new Problem(Lang.text("Годинник не прийняв прогноз. Перевірте час і місто.", "The clock rejected the forecast. Check the time and city."));
            if (code!=200) throw new Problem(Lang.text("Годинник відхилив запит (HTTP ", "The clock rejected the request (HTTP ")+code+").");
            return read(c,4096,timeout);
        } catch(IOException failure){
            if(sent && !(failure instanceof Problem) && ("wifi".equals(operation)||"direct".equals(operation)))
                throw new LostReply();
            throw failure;
        } finally { c.disconnect(); }
    }
    private static void configure(HttpURLConnection c,int timeout) {
        c.setConnectTimeout(3500);
        c.setReadTimeout(timeout);
        c.setInstanceFollowRedirects(false);
        c.setUseCaches(false);
        c.setRequestProperty("Accept","application/json");
        c.setRequestProperty("Connection","close");
    }
    private static JSONObject read(HttpURLConnection c,int max,int timeout) throws IOException,JSONException {
        byte[] data=new byte[max+1];
        int n=0;
        long end=SystemClock.elapsedRealtime()+timeout;
        try(InputStream in=c.getInputStream()) {
            while(n<data.length) {
                if (SystemClock.elapsedRealtime()>end || Thread.currentThread().isInterrupted()) throw new IOException();
                int got=in.read(data,n,data.length-n);
                if (got<0) break;
                n+=got;
            }
        }
        if (n>max) throw new IOException();
        return new JSONObject(new String(data,0,n,StandardCharsets.UTF_8));
    }

    // Only after the user approves sending the saved coordinates to Open-Meteo.
    static String forecast(int lat,int lon) throws IOException {
        URL url=new URL("https://api.open-meteo.com/v1/forecast?latitude="+PanelPolicy.decimal(lat)
                +"&longitude="+PanelPolicy.decimal(lon)
                +"&current=temperature_2m,relative_humidity_2m,apparent_temperature,weather_code,wind_speed_10m"
                +"&daily=temperature_2m_max,temperature_2m_min,sunrise,sunset&timezone=Europe%2FKyiv&forecast_days=1&timeformat=unixtime");
        HttpURLConnection c=(HttpURLConnection)url.openConnection();
        try {
            configure(c,12000);
            if (c.getResponseCode()!=200) throw new IOException();
            JSONObject data=read(c,12288,12000);
            return new JSONObject().put("current",data.getJSONObject("current"))
                    .put("daily",data.getJSONObject("daily")).toString();
        } catch (IOException|JSONException e) {
            throw new Problem(Lang.text("Не вдалося отримати погоду. Перевірте інтернет на телефоні.", "Could not get weather data. Check your phone’s internet connection."));
        } finally { c.disconnect(); }
    }
}
