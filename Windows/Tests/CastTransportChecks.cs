using System;
using System.Threading;
using System.Web.Script.Serialization;

// All transports are in-memory fakes. No live devices, network or desktop pixels.
internal static class CastTransportChecks
{
    static int checks;
    static void Check(bool ok,string label)
    {
        if(!ok) throw new Exception(label);
        checks++;
    }

    public static void Main()
    {
        int discovered=0, posts=0, frames=0, requests=0;
        const string id="deadbeefabcd0123", unit="MiniCast-A123B4", host="192.168.1.101";
        string reported=unit;
        bool allowed=true;
        var serializer=new JavaScriptSerializer();
        var payload=new byte[240*240*2];
        Live.FindClock discover=delegate { discovered++; return new LocalPair.Endpoint[0]; };
        Live.Transport transport=delegate(LocalPair.Endpoint target,string path,byte[] body,string code,string sender)
        {
            requests++;
            Check(target.Host==host,"wrong host");
            if(path=="/api/info")
                return serializer.Serialize(new { device="MiniCast",version="0.3.1",mode="lan",unit=reported,side=240,
                    sources=true,faces=true,pinRequired=false });
            posts++;
            if(path=="/api/source") return serializer.Serialize(new { active=id,allowed,mode=allowed ? "auto":"pause" });
            if(path=="/api/frame") { Check(body==payload && sender==id,"data"); frames++; return "{}"; }
            throw new Exception("extra request");
        };
        Func<string,LocalPair.Data,string,CancellationToken,Live.Cycle> run=delegate(string expected,LocalPair.Data profile,string action,CancellationToken token) {
            return Live.Reconnect(host,null,expected,profile,id,"PC",payload,action,transport,discover,token,true);
        };
        var none=CancellationToken.None;
        run(null,null,null,none);
        run(unit,new LocalPair.Data { ap="MiniCast-AAAAAA" },null,none);
        run(unit,null,"auto",none);
        run(unit,null,null,new CancellationToken(true));
        Check(requests==0,"unapproved sharing");
        reported="MiniCast-CCCCCC";
        Check(run(unit,null,null,none).Retry && posts==0 && discovered==0,"no migration on mismatch");
        reported=unit;
        allowed=false;
        Check(!run(unit,null,null,none).Sent && posts==1 && frames==0,"pause");
        allowed=true;
        Check(run(unit,null,null,none).Sent && discovered==0 && frames==1,"permitted frame");
        Console.WriteLine("PASS {0} synthetic share destination checks",checks);
    }
}
