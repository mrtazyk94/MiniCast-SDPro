using System;
using System.Text;
using System.IO;
using System.Net;
using System.Threading;
using System.Web.Script.Serialization;
using System.Collections.Generic;

internal static class Check
{
    const string Unit = "MiniCast-ABCDEF", Other = "0123456789abcdef";
    const string Name = "Кімната • ПК 💻";
    static string id;
    static int checks;
    static readonly byte[] Frame = new byte[115200];

    static void Verify(bool ok, string label)
    {
        if (!ok) throw new Exception("Failed: " + label);
        checks++;
    }

    sealed class Sim
    {
        public string version = "0.2.0", mode = "auto", active = Other;
        public int frames, hello, posts, lists, selects;
        public bool timeout;
        public object layouts=true, layout, game;
        public bool omitChoices, omitCapability;

        string Json(object obj) { return new JavaScriptSerializer().Serialize(obj); }
        public string Request(string path, byte[] body, string source)
        {
            if (path == "/api/info")
            {
                Verify(body == null && source == null, "GET");
                if (version == "0.1.1")
                    return Json(new { device="MiniCast", version, mode="lan", side=240, unit=Unit });
                bool open=version=="0.3.1" || version=="0.3.2";
                var info=new Dictionary<string,object> {
                    {"device","MiniCast"},{"version",version},{"mode","lan"},{"side",240},{"unit",Unit},
                    {"sources",true},{"faces",version=="0.3.0" || open},{"pinRequired",!open}
                };
                if (!omitCapability) info["pcLayouts"]=layouts;
                return Json(info);
            }
            Verify(body != null && (path == "/api/frame" || source == null), "POST arguments");
            posts++;
            if (path == "/api/frame")
            {
                Verify(body.Length == 115200 && body == Frame, "full frame");
                if (version == "0.2.0" || version == "0.3.0" || version=="0.3.1" || version=="0.3.2") Verify(hello > 0 && source == id && active == id && mode != "pause", "frame owner");
                else Verify(source == null && hello == 0, "legacy frame");
                if (timeout) throw new TimeoutException();
                frames++;
                return "{}";
            }
            string text = new UTF8Encoding(false,true).GetString(body);
            if (path == "/api/source")
            {
                Verify(text == id + "\npc\n" + Name, "raw registration and UTF8");
                hello++;
                bool allowed = mode != "pause" && active == id;
                if (omitChoices) return Json(new {mode, active, allowed});
                return Json(new {mode,active,allowed,layout,game});
            }
            if (path == "/api/sources")
            {
                Verify(text == "1", "list body");
                lists++;
                return Json(new {mode, active, sources = new []{
                    new {id=Check.id, kind="pc", name=Name},
                    new {id=Other, kind="android", name="Мобільний"}
                }});
            }
            if (path == "/api/select")
            {
                Verify(text == id || text == Other || text == "pause" || text == "auto", "select body");
                selects++;
                if (text == "auto") { mode = "auto"; active = id; }
                else if (text == "pause") { mode = "pause"; active = ""; }
                else { mode = "manual"; active = text; }
                return "{}";
            }
            throw new Exception("Unexpected request");
        }
        public Live.Cycle Run(string action)
        {
            return Live.Transmit(Request, false, Unit, id, Name, action, Frame);
        }
    }

    static void TestSelections()
    {
        var sim=new Sim { version="0.3.2", active=id, layout=1, game=0 };
        var book=DeskBook.Defaults();
        book.Active=2;
        var json=new JavaScriptSerializer();
        string before=json.Serialize(book);
        var c=sim.Run(null);
        Verify(c.PcLayouts && c.Public && c.Faces && c.Sent && sim.hello==1 && sim.posts==2 && sim.frames==1,
            "0.3.2 layout heartbeat does not add requests");
        Verify(c.Selection.Controlled && c.Selection.Layout==1 && c.Selection.Game==0 &&
            book.ForDisplay(true,c.Selection)==book.Designs[1], "Clock picks layout and disables automatic game");
        sim.layout=3; sim.game=1;
        c=sim.Run(null);
        Verify(book.ForDisplay(true,c.Selection)==book.Designs[4] && book.ForDisplay(false,c.Selection)==book.Designs[3],
            "Switch dynamically when only foreground FPS present");
        sim.layout=-1; sim.game=0;
        c=sim.Run(null);
        Verify(c.Selection.Layout==-1 && c.Selection.Game==0 && book.ForDisplay(true,c.Selection)==book.Current,
            "Independent layout fallback");
        sim.layout=0; sim.game=-1;
        c=sim.Run("sources");
        Verify(!c.Sent && c.List!=null && c.Selection.Layout==0 && c.Selection.Game==-1 &&
            book.ForDisplay(false,c.Selection)==book.Designs[0] && book.ForDisplay(true,c.Selection)==book.Designs[4],
            "List requests keep heartbeat settings");
        Verify(sim.selects==0 && sim.hello==4 && sim.frames==3 && sim.posts==8,
            "No takeover or extra calls");
        sim.layout=4; sim.game=0;
        c=sim.Run(Other);
        Verify(!c.Sent && c.Selection.Layout==4 && c.Selection.Game==0 && sim.active==Other &&
            book.ForDisplay(false,c.Selection)==book.Designs[4], "Forced game is not an auto-switch and respects other sources");
        Verify(!sim.Run("pause").Sent && sim.frames==3,"Clock layout cannot start a paused stream");
        sim.layout=-1; sim.game=-1;
        c=sim.Run("auto");
        Verify(c.Sent && !c.Selection.Controlled && book.ForDisplay(false,c.Selection)==book.Current &&
            book.ForDisplay(true,c.Selection)==book.Designs[4], "Recover local layout and game settings");
        Verify(before==json.Serialize(book), "No clock choice was saved");
        book.AutoGame=false;
        book.Designs[1].Keys[3]="fps";
        before=json.Serialize(book);
        for(int layout=-1;layout<=4;layout++)
        for(int game=-1;game<=1;game++)
        {
            var sel=new DeskSelection(layout,game);
            var effective=layout==-1 ? book.Current : book.Designs[layout];
            var withFps=game==1 && layout!=1 ? book.Designs[4] : effective;
            Verify(book.ForDisplay(true,sel)==withFps && book.ForDisplay(false,sel)==effective &&
                sel.Controlled==(layout!=-1 || game!=-1), "Layout and game combinations keep existing FPS layout");
        }
        Verify(before==json.Serialize(book),"Clock did not modify custom FPS design or disabled local AutoGame");

        foreach(var version in new[] {"0.1.1","0.2.0","0.3.0","0.3.1"}) {
            var spoof=new Sim { version=version,active=id,layout=3,game=0 };
            c=spoof.Run(null);
            Verify(c.Sent && !c.PcLayouts && !c.Selection.Controlled,"Ignore unexpected layout fields from "+version);
        }
        sim.layout=2; sim.game=1;
        foreach(var flag in new object[] {false,"true",1,null}) {
            sim.layouts=flag;
            c=sim.Run(null);
            Verify(c.Sent && !c.PcLayouts && !c.Selection.Controlled,"Check layout capability type");
        }
        sim.layouts=true;
        sim.omitCapability=true;
        Verify(!sim.Run(null).Selection.Controlled,"Missing layout capability");
        sim.omitCapability=false;
        sim.omitChoices=true;
        c=sim.Run(null);
        Verify(c.PcLayouts && c.Sent && !c.Selection.Controlled,"Missing optional choices");
        sim.omitChoices=false;
        foreach(var bad in new object[] { -2, 5, "1", false, true, 0.3, 2147483648L, new[] {1}, new {x=1}, null }) {
            sim.layout=bad; sim.game=1;
            c=sim.Run(null);
            Verify(c.Sent && c.Selection.Layout==-1 && c.Selection.Game==1,"Invalid layout");
            sim.layout=2; sim.game=bad;
            c=sim.Run(null);
            Verify(c.Sent && c.Selection.Layout==2 && c.Selection.Game==-1,"Invalid game");
        }
        sim.game=2;
        Verify(sim.Run(null).Selection.Game==-1,"Game bounds");
        var info=sim.Request("/api/info",null,null);
        Verify(Live.IsClock(info.Replace("\"lan\"","\"ap\""),true),"Direct AP no PIN 0.3.2");
        Verify(!Live.IsClock(info.Replace("\"pinRequired\":false","\"pinRequired\":true"),false),
            "Reject 0.3.2 with unexpected PIN policy");
        Verify(!Live.IsClock(info.Replace("\"pinRequired\":false","\"missing\":false"),false),
            "Reject 0.3.2 without PIN policy");
    }

    static void TestRecovery()
    {
        const string old = "10.5.9.10", fresh = "10.5.9.101", other = "10.5.9.20";
        const string oldKey = "00001234", apKey = "65432109";
        Verify(LocalPair.ValidApPassword("01234567") && LocalPair.ValidApPassword("ABCDEFGH2345"),"AP passwords");
        foreach(var bad in new[]{null,"","1234567","123456789","1234567x","abcdefgh","AAAAAAAAb123","01234567\n"})
            Verify(!LocalPair.ValidApPassword(bad),"invalid AP passwords");
        Verify(Live.Backoff(1)==5000 && Live.Backoff(2)==8000 && Live.Backoff(3)==12000 && Live.Backoff(99)==12000,"bounded delay");
        Verify(Encoding.ASCII.GetString(LocalPair.Query)=="MINICAST/1 FIND","UDP find");
        var local=IPAddress.Parse("10.5.9.54");
        var mask=IPAddress.Parse("255.255.255.0");
        var bytes=Encoding.ASCII.GetBytes("MINICAST/1 HERE "+Unit);
        var ip=new IPEndPoint(IPAddress.Parse(fresh),4217);
        Verify(LocalPair.Broadcast(local,mask).ToString()=="10.5.9.255","directed broadcast");
        Verify(LocalPair.Broadcast(local,IPAddress.Parse("255.255.255.192")).ToString()=="10.5.9.63","subnet broadcast");
        Verify(LocalPair.Broadcast(local,IPAddress.Parse("255.0.255.0"))==null,"bad mask");
        Verify(LocalPair.Broadcast(local,IPAddress.Parse("255.255.255.254"))==null,"point to point");
        Verify(LocalPair.MatchReply(bytes,ip,local,mask,Unit),"UDP sender");
        Verify(!LocalPair.MatchReply(bytes,ip,local,mask,"MiniCast-123456"),"different unit");
        Verify(!LocalPair.MatchReply(bytes,new IPEndPoint(ip.Address,4218),local,mask,Unit),"source port");
        foreach(var bad in new[]{"8.8.8.8", "10.5.9.54", "10.5.19.101", "10.5.9.0","10.5.9.255","::1"})
            Verify(!LocalPair.MatchReply(bytes,new IPEndPoint(IPAddress.Parse(bad),4217),local,mask,Unit),"UDP wrong source");
        foreach(var bad in new[]{"MINICAST/1 HERE "+Unit+"\n","MINICAST/1 HERE "+Unit.ToLowerInvariant(),"MINICAST/1 FIND","MINICAST/1 HERE MiniCast-ABCDEF\n"})
            Verify(!LocalPair.MatchReply(Encoding.ASCII.GetBytes(bad),ip,local,mask,Unit),"UDP wrong packet");
        string live=old;
        int discovery=0, sent=0, commands=0, reads=0;
        bool unreachable=false, timeoutPost=false, emergency=false, badPin=false;
        var mock = new Sim {version="0.3.0", mode="pause", active=""};
        var errors=new List<string>();
        Live.Transport request=delegate(LocalPair.Endpoint target,string path,byte[] body,string key,string source)
        {
            if(path=="/api/info"){
                reads++;
                if(key!=null || body!=null || source!=null)errors.Add("leaked secret on GET");
                if(unreachable || (target.Host==old && live!=old))throw new TimeoutException();
                string json=mock.Request(path,body,source);
                if(target.Host==live)return live=="192.168.4.1"?json.Replace("\"lan\"","\"ap\""):json;
                return json.Replace(Unit,"MiniCast-ABCD11");
            }
            if (target.Host!=live || key!=(live=="192.168.4.1"?apKey:oldKey))errors.Add("PIN sent to unexpected endpoint");
            if (badPin)throw new Exception("Unexpected post");
            if (timeoutPost)throw new TimeoutException();
            if (path=="/api/select")commands++;
            if (path=="/api/frame")sent++;
            return mock.Request(path,body,source);
        };
        Live.FindClock find=delegate(string expected,CancellationToken token){
            if(expected!=Unit)errors.Add("unknown discovery");
            discovery++;
            var result=new List<LocalPair.Endpoint>();
            result.Add(new LocalPair.Endpoint(other,local));
            result.Add(new LocalPair.Endpoint(emergency?"192.168.4.1":fresh,local));
            return result;
        };
        Func<string,string,Live.Cycle> tx=(address,unit)=>Live.Reconnect(address,oldKey,unit,null,id,Name,Frame,null,request,find,CancellationToken.None);
        var first=tx(old,null);
        Verify(first.Unit==Unit && first.Host==old && !first.Sent && discovery==0 && commands==0,"learn unit and respect clock");
        timeoutPost=true;
        Verify(tx(old,Unit).Retry && discovery==0 && sent==0,"no discovery on temporary POST error");
        timeoutPost=false;unreachable=true;
        for(int i=0;i<5;i++){
            var no=tx(old,Unit);
            Verify(no.Retry && !no.Fatal,"recover after many failures");
        }
        Verify(discovery==5 && sent==0,"bounded discovery per failed cycle");
        Verify(tx(old,null).Retry && discovery==5,"no discovery for manual unknown unit");
        unreachable=false;
        live=fresh;
        var again=Live.Reconnect(old,oldKey,Unit,null,id,Name,Frame,id,request,find,CancellationToken.None);
        Verify(again.Unit==Unit && again.Host==fresh && !again.Sent && discovery==6 && commands==0,"reconnect in pause, no replay");
        mock.mode="manual";mock.active=Other;
        Verify(!tx(fresh,Unit).Sent && sent==0 && discovery==6,"respect other device");
        mock.active=id;
        Verify(tx(fresh,Unit).Sent && sent==1 && discovery==6,"manual selection returns to PC");
        live="192.168.4.1";emergency=true;
        Verify(tx(fresh,Unit).Retry && sent==1 && discovery==7,"manual LAN key never used on AP");
        var pair=new LocalPair.Data {ap=Unit,address=old,pin=apKey,lanPin=oldKey};
        Verify(Live.Reconnect(fresh,oldKey,Unit,pair,id,Name,Frame,null,request,find,CancellationToken.None).Sent &&
             sent==2 && discovery==8,"paired LAN to AP");
        live=fresh;emergency=false;
        Verify(Live.Reconnect("192.168.4.1",oldKey,Unit,pair,id,Name,Frame,null,request,find,CancellationToken.None).Sent &&
             sent==3 && discovery==9,"paired AP to LAN");
        int before=reads;
        Live.Reconnect(fresh,oldKey,Unit,pair,id,Name,Frame,null,request,find,new CancellationToken(true));
        Verify(reads==before && sent==3 && discovery==9,"cancelled before network");
        var cancel=new CancellationTokenSource();
        Live.Transport midCancel=delegate(LocalPair.Endpoint target,string path,byte[] body,string key,string source){
            var info=request(target,path,body,key,source);cancel.Cancel();return info;
        };
        badPin=true;
        Live.Reconnect(fresh,oldKey,Unit,pair,id,Name,Frame,null,midCancel,find,cancel.Token);
        Verify(reads==before+1 && sent==3 && discovery==9,"cancelled before PIN");
        Verify(errors.Count==0,"identity and key validation");
        badPin=false;
        live=fresh;mock.active=id;
        var legacy=Live.Reconnect(fresh,null,null,null,id,Name,Frame,null,request,find,CancellationToken.None);
        Verify(legacy.NeedPin && !legacy.Sent && legacy.Unit==Unit && legacy.Host==fresh && errors.Count==0, "legacy PIN prompt before any POST");
        mock.version="0.3.1";
        int openPosts=0;
        Live.Transport plain=delegate(LocalPair.Endpoint target,string path,byte[] body,string key,string source){
            if(path=="/api/info"){
                if(key!=null || body!=null)errors.Add("revealed code during info");
            } else {
                if(key!="00000000" || target.Host!=fresh)errors.Add("placeholder replaced");
                openPosts++;
            }
            return mock.Request(path,body,source);
        };
        var open=Live.Reconnect(fresh,null,null,null,id,Name,Frame,null,plain,find,CancellationToken.None);
        Verify(!open.NeedPin && open.Public && open.Sent && open.Faces && open.Unit==Unit && openPosts==2, "manual no PIN");
        open=Live.Reconnect(fresh,oldKey,Unit,pair,id,Name,Frame,null,plain,find,CancellationToken.None);
        Verify(!open.NeedPin && open.Public && open.Sent && openPosts==4, "ignore existing paired PIN");
        pair.pin=pair.lanPin=null;
        open=Live.Reconnect(fresh,null,Unit,pair,id,Name,Frame,"pause",plain,find,CancellationToken.None);
        Verify(!open.NeedPin && !open.Sent && open.Public && open.Status.mode=="pause" && openPosts==7, "no PIN saved in profile");
        mock.version="0.3.2"; mock.mode="auto"; mock.active=id; mock.layout=1; mock.game=0;
        open=Live.Reconnect(fresh,oldKey,Unit,pair,id,Name,Frame,null,plain,find,CancellationToken.None);
        Verify(!open.NeedPin && open.Public && open.Sent && open.Selection.Layout==1 && open.Selection.Game==0 &&
            openPosts==9, "No credential replay on new version");
        open=Live.Reconnect(fresh,null,null,null,id,Name,Frame,null,plain,find,CancellationToken.None);
        Verify(!open.NeedPin && open.Public && open.Sent && open.PcLayouts && openPosts==11, "Manual no PIN 0.3.2");
        Verify(!Live.HttpFailure(0).Selection.Controlled,"Failed cycles don't carry overrides");
        Verify(errors.Count==0,"no PIN disclosure");
        Verify(!Live.IsClock(@"{""device"":""MiniCast"",""version"":""0.3.1"",""unit"":""MiniCast-ABCDEF"",""mode"":""lan"",""side"":240,""faces"":true,""sources"":true}",false),"missing credential policy");
    }

    public static void Main()
    {
        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fake-local");
        var p = Live.Profile.Open(dir, "PC");
        id = p.Id;
        Verify(Live.ValidId(id) && !Live.ValidId(id + "0") && !Live.ValidId("ABCDEF0123456789"), "id");
        p.Rename(Name);
        var again = Live.Profile.Open(dir, "Other computer");
        Verify(again.Name == Name && again.Id == id, "persistent id and name");
        Verify(Live.ValidName(new string('ш',24)) && !Live.ValidName(new string('ш',25)), "UTF8 length");
        Verify(!Live.ValidName("x\ny") && !Live.ValidName("x\u0000y") &&
            !Live.ValidName(" \t") && !Live.ValidName("\ud800") && !Live.ValidName("x\u202ey"), "controls");
        foreach (var version in new[] {"0.2.0", "0.3.0", "0.3.1", "0.3.2"})
        {
        var sim = new Sim { version = version };
        Verify(sim.Run("sources").Faces == (version != "0.2.0"), "Face capability");
        sim = new Sim { version = version };
        
        for (int i=0; i<3; i++) Verify(!sim.Run(null).Sent, "waiting");
        Verify(sim.frames == 0 && sim.hello == 3, "waiting, no frames");
        var list = sim.Run("sources").List;
        Verify(list.sources.Length == 2 && list.sources[0].name == Name && list.sources[1].id == Other &&
            list.sources[1].kind == "android" && sim.lists == 1 && sim.frames == 0, "source menu");
        Verify(sim.Run(id).Sent && sim.active == id && sim.frames == 1, "take over");
        Verify(sim.Run(null).Sent && sim.frames == 2, "regular frame");
        Verify(!sim.Run(Other).Sent && sim.frames == 2 && sim.active == Other, "select phone");
        Verify(!sim.Run("pause").Sent && sim.mode == "pause" && sim.frames == 2, "pause");
        Verify(sim.Run("auto").Sent && sim.mode == "auto" && sim.frames == 3 && sim.selects == 4, "auto");
        sim.timeout = true;
        try { sim.Run(null); throw new Exception("timeout not simulated"); }
        catch (TimeoutException) { Verify(Live.HttpFailure(0).Retry && !Live.HttpFailure(0).Fatal, "timeout"); }
        sim.timeout = false;
        Verify(sim.Run(null).Sent && sim.frames == 4, "recovered");
        foreach (int code in new[] {409,423,503}) Verify(!Live.HttpFailure(code).Fatal && !Live.HttpFailure(code).Retry,"busy");
        foreach (int code in new[] {401,403,429}) Verify(Live.HttpFailure(code).Fatal, "auth");
        }
        var simLegacy = new Sim { version = "0.1.1" };
        Verify(simLegacy.Run(null).Sent && simLegacy.posts == 1 && simLegacy.frames == 1, "legacy");
        var reject = new Sim();
        Verify(Live.Transmit(reject.Request,false,"MiniCast-123456",id,Name,null,Frame).Fatal && reject.posts == 0, "paired mismatch");
        Verify(Live.Transmit(reject.Request,true,Unit,id,Name,null,Frame).Fatal && reject.posts == 0, "AP mismatch");
        reject.version = "0.4.0";
        Verify(reject.Run(null).Fatal && reject.posts == 0, "unknown version");
        Verify(!Live.IsClock(@"{""device"":""MiniCast"",""version"":""0.2.0"",""unit"":""MiniCast-ABCDEF"",""mode"":""lan"",""side"":240}",false),
            "missing capability");
        Verify(!Live.IsClock(@"{""device"":""MiniCast"",""version"":""0.3.0"",""unit"":""MiniCast-ABCDEF"",""mode"":""lan"",""side"":240,""faces"":true,""sources"":false}",false),"incompatible protocol");
        Verify(Live.PrivateAddress("192.168.4.1") && !Live.PrivateAddress("https://10.0.0.1") &&
            !Live.PrivateAddress("8.8.8.8") && !Live.PrivateAddress("10.0.0.1/?pin=bad"), "URL destination");
        TestRecovery();
        TestSelections();
        Console.WriteLine("PASS: " + checks + " offline assertions, reconnect and 0.1.1/0.2.0/0.3.0/0.3.1/0.3.2 simulated receiver");
    }
}
