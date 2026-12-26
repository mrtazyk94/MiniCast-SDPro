using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

// Configuration shares the clock's single HTTP listener with the frame sender.
internal sealed class ClockApi
{
    internal const string Ap = "192.168.4.1";
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false,true);
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static readonly SemaphoreSlim Gate=new SemaphoreSlim(1,1);
    internal static T Serial<T>(CancellationToken stop, Func<T> work)
    {
        Gate.Wait(stop);
        try { stop.ThrowIfCancellationRequested(); return work(); }
        finally { Gate.Release(); }
    }

    internal sealed class Target
    {
        internal readonly string Host, Unit;
        internal bool Boards;
        internal bool Direct {get {return Host==Ap;}}
        internal Target(string host,string unit){Host=host;Unit=unit;}
        public override string ToString(){return Unit+"    ·    "+Host;}
    }
    internal sealed class Dial
    {
        public int face, palette, rotation, brightness;
        public int offset { get;set; }
        public bool seconds, enabled;
        public bool weather { get;set; }
        public bool stale { get;set; }
        public long age { get;set; }
        public bool custom { get;set; }
        public double lat,lon;
        public long time { get;set; }
        public int temp { get;set; }
        public int feels { get;set; }
        public int humidity { get;set; }
        public int wind { get;set; }
        public int low { get;set; }
        public int high { get;set; }
        public int code { get;set; }
        public int sunrise { get;set; }
        public int sunset { get;set; }
        public string sync { get;set; }
        public string status { get;set; }
        internal static readonly int[] Durations={0,10,15,30,60,300};
        internal static readonly DateTime Origin=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
        internal DateTime Loaded=DateTime.UtcNow;
        internal DateTime Now {
            get {
                if(time>0) return Origin.AddSeconds(time+offset)+(DateTime.UtcNow-Loaded);
                try{return TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow,"FLE Standard Time");}
                catch(Exception){return DateTime.Now;}
            }
        }
        internal static int E5(double degrees) {return checked((int)Math.Floor(degrees*100000.0+.5));}
        internal static bool Coordinate(string text,int limit,out double value)
        {
            return Double.TryParse((text??"").Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,
                Inv,out value) && Math.Abs(value)<=limit;
        }
        internal bool Same(Dial d)
        {
            return d!=null && E5(lat)==E5(d.lat) && E5(lon)==E5(d.lon);
        }
        internal string Csv()
        {
            if (face<0||face>4||palette<0||palette>3||brightness<5||brightness>100||
                Array.IndexOf(Durations,rotation)<0||!(Math.Abs(lat)<=90&&Math.Abs(lon)<=180))
                throw new InvalidDataException();
            return String.Format(Inv,"{0},{1},{2},{3},{4},{5},{6},{7}",face,palette,seconds?1:0,
                rotation,brightness,enabled?1:0,E5(lat),E5(lon));
        }
        internal static Dial Parse(string json)
        {
            var v=Decode<Dictionary<string,object>>(json);
            foreach(var k in new[]{"face","palette","brightness","rotation","seconds","enabled","lat","lon","time","offset"})
                if(!v.ContainsKey(k)||v[k]==null) throw new InvalidDataException();
            var d=Decode<Dial>(json);
            d.Csv();
            if(d.time<0||d.time>4294967295L||Math.Abs((long)d.offset)>86400 ||
                d.sunrise < -1 || d.sunrise>1440 || d.sunset < -1 || d.sunset>1440)
                throw new InvalidDataException();
            d.Loaded=DateTime.UtcNow;
            return d;
        }
    }

    internal sealed class Network
    {
        public string ssid {get;set;}
        public int rssi {get;set;}
    }
    internal sealed class Networks {public Network[] networks {get;set;}}

    internal static T Decode<T>(string json) where T:class
    {
        var o=new JavaScriptSerializer { RecursionLimit=10,MaxJsonLength=16384 }.Deserialize<T>(json);
        if(o==null)throw new InvalidDataException();
        return o;
    }

    internal static DeskSelection Pc(string json)
    {
        var d=Decode<Dictionary<string,object>>(json);
        object layout,game;
        if(!d.TryGetValue("layout",out layout)||!(layout is int)||(int)layout< -1||(int)layout>4||
           !d.TryGetValue("game",out game)||!(game is int)||(int)game< -1||(int)game>1)
            throw new InvalidDataException();
        return new DeskSelection(layout,game);
    }
    internal static bool SafeText(string s,int min,int max)
    {
        if(String.IsNullOrEmpty(s)) return false;
        foreach(char c in s) if(char.IsControl(c)) return false;
        try { int n=Utf8.GetByteCount(s);return n>=min && n<=max; }
        catch(EncoderFallbackException){return false;}
    }
    internal static byte[] Credentials(string ssid,string pass)
    {
        if(!SafeText(ssid,1,32)||!SafeText(pass,8,63))throw new ArgumentException();
        byte[] bytes=new byte[Utf8.GetByteCount(ssid)+1+Utf8.GetByteCount(pass)];
        int n=Utf8.GetBytes(ssid,0,ssid.Length,bytes,0);
        bytes[n]=10; Utf8.GetBytes(pass,0,pass.Length,bytes,n+1);
        return bytes;
    }

    internal delegate string Wire(string host, IPAddress local, string method, byte[] body, CancellationToken stop);
    readonly Wire request;
    readonly Func<IPAddress> apLocal;
    internal ClockApi() : this(Exchange,Live.AccessPointAdapter) {}
    internal ClockApi(Wire wire,Func<IPAddress> adapter){request=wire;apLocal=adapter;}

    Target Verify(string host,string unit,IPAddress local,CancellationToken stop)
    {
        if(!Live.PrivateAddress(host) || (host==Ap && local==null))throw new InvalidDataException();
        stop.ThrowIfCancellationRequested();
        var json=request(host,local,"info",null,stop);
        if(!Live.IsClock(json,host==Ap)) throw new InvalidDataException();
        var info=Decode<Dictionary<string,object>>(json);
        object cap;
        string found=LocalPair.Unit(json);
        if(found==null || (unit!=null && found!=unit)) throw new InvalidDataException();
        bool modern=object.Equals(info["version"],"0.4.0") && info.TryGetValue("boards",out cap)&&object.Equals(cap,true);
        if((!object.Equals(info["version"],"0.3.2")&&!modern) || !info.TryGetValue("faces",out cap)||!object.Equals(cap,true)
            || !info.TryGetValue("pcLayouts",out cap)||!object.Equals(cap,true))
            throw new NotSupportedException();
        return new Target(host,found){Boards=modern};
    }
    internal Target Connect(string host,string expected,CancellationToken token)
    {
        return Verify(host,expected,host==Ap?apLocal():null,token);
    }

    internal string Call(Target device,string method,string arg,CancellationToken token)
    {
        switch(method)
        {
            case "board": if(!device.Boards)throw new NotSupportedException();break;
            case "dial": case "style": case "pc": case "select": case "sources": case "home":
            case "time": case "forecast": case "brightness": break;
            case "networks": if(!device.Direct) throw new InvalidOperationException();break;
            case "direct": if(device.Direct) throw new InvalidOperationException();break;
            default:throw new InvalidOperationException();
        }
        if(String.IsNullOrEmpty(arg) || Utf8.GetByteCount(arg)>(method=="forecast"?1450:method=="board"?232:96)) throw new InvalidDataException();
        return CheckedPost(device,method,Utf8.GetBytes(arg),token);
    }

    string CheckedPost(Target device,string method,byte[] body,CancellationToken token)
    {
        if(device==null || String.IsNullOrEmpty(device.Unit))throw new InvalidDataException();
        var local=device.Direct ? apLocal() : null;
        var verified=Verify(device.Host,device.Unit,local,token);
        if(method=="board"&&!verified.Boards)throw new NotSupportedException();
        token.ThrowIfCancellationRequested();
        return request(device.Host,local,method,body,token);
    }

    internal void Join(Target device,byte[] payload,CancellationToken token)
    {
        try {
            if(device==null || !device.Direct || payload==null || payload.Length<10 || payload.Length>96)
                throw new InvalidOperationException();
            CheckedPost(device,"wifi",payload,token);
        } finally { if(payload!=null)Array.Clear(payload,0,payload.Length); }
    }
    internal void Sync(Target device,CancellationToken token)
    {
        Call(device,"time",((long)(DateTime.UtcNow-Dial.Origin).TotalSeconds).ToString(Inv),token);
    }
    internal Dial Read(Target device,CancellationToken token)
    {
        return Dial.Parse(Call(device,"dial","1",token));
    }

    // Only from the explicit weather action, for coordinates already saved to the clock.
    internal static string Forecast(Dial dial,CancellationToken stop)
    {
        dial.Csv();
        if(!dial.enabled)throw new InvalidOperationException();
        var uri="https://api.open-meteo.com/v1/forecast?latitude="+dial.lat.ToString("0.#####",Inv)+
            "&longitude="+dial.lon.ToString("0.#####",Inv)+
            "&current=temperature_2m,relative_humidity_2m,apparent_temperature,weather_code,wind_speed_10m"+
            "&daily=temperature_2m_max,temperature_2m_min,sunrise,sunset&timezone=Europe%2FKyiv&forecast_days=1&timeformat=unixtime";
        var req=(HttpWebRequest)WebRequest.Create(uri);
        req.AllowAutoRedirect=false; req.UseDefaultCredentials=false; req.KeepAlive=false;
        req.Timeout=req.ReadWriteTimeout=11000;
        using(stop.Register(req.Abort)){
            stop.ThrowIfCancellationRequested();
            var d=Decode<Dictionary<string,object>>(Response(req,12000));
            var body=new JavaScriptSerializer().Serialize(new {current=d["current"],daily=d["daily"]});
            if(Utf8.GetByteCount(body)>1450)throw new InvalidDataException();
            return body;
        }
    }

    static string Exchange(string host,IPAddress local,string method,byte[] body,CancellationToken stop)
    {
        var req=(HttpWebRequest)WebRequest.Create("http://"+host+"/api/"+method);
        req.Proxy=null; req.AllowAutoRedirect=false; req.KeepAlive=false;
        req.CachePolicy=new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
        req.UseDefaultCredentials=false;
        req.Timeout=req.ReadWriteTimeout=method=="networks"?24000:method=="info"?4100:11000;
        req.ServicePoint.Expect100Continue=false;
        req.ServicePoint.BindIPEndPointDelegate=delegate(ServicePoint p,IPEndPoint endpoint,int retry){
            if(retry!=0||endpoint.Port!=80||endpoint.Address.ToString()!=host)throw new IOException();
            return local==null?null:new IPEndPoint(local,0);
        };
        using(stop.Register(req.Abort)) {
            stop.ThrowIfCancellationRequested();
            if(body!=null){
                req.Method="POST"; req.Headers["X-MiniCast"]="1"; req.ContentType="application/octet-stream";
                req.AllowWriteStreamBuffering=false; req.ContentLength=body.Length;
                using(var stream=req.GetRequestStream()) stream.Write(body,0,body.Length);
            }
            return Response(req,8192);
        }
    }
    static string Response(HttpWebRequest req,int max)
    {
        try {
            using(var r=(HttpWebResponse)req.GetResponse())
            using(var s=new StreamReader(r.GetResponseStream(),Utf8,false)) {
                if(r.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException();
                var chars=new char[max];
                int count=s.ReadBlock(chars,0,max);
                if(count==0||count>=max)throw new InvalidDataException();
                return new string(chars,0,count);
            }
        } catch(WebException e) {
            using(var r=e.Response as HttpWebResponse){
                if(r!=null && r.StatusCode==HttpStatusCode.Conflict)throw new InvalidOperationException();
            }
            throw;
        }
    }
}
