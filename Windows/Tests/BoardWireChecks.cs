using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Web.Script.Serialization;

internal static class BoardWireChecks {
    static int n;
    static void Check(bool pass){if(!pass)throw new Exception("Board protocol check "+n);n++;}
    static void Reject(Action f){
        try{f();}catch(Exception){n++;return;}
        throw new Exception("Bad input accepted");
    }
    static void Main(string[] args){
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            var book=DeskBook.Defaults();
            string old=Path.Combine(root,"pc-designs-v2.json"),current=Path.Combine(root,"pc-designs-v3.json");
            book.Active=2;book.Designs[2].Colors[2]=0x221133;
            book.Save(old);
            var fromV2=Live.LoadDesigns(current);
            Check(fromV2.Active==2&&fromV2.Board==null&&fromV2.Version==2);
            book=fromV2.Copy();
            var mix=MixBoard.Defaults();
            mix.Enabled=true;
            book.SetBoard(mix);
            book.Save(current);
            string raw=LayoutWire.Encode(book);
            Check(raw==LayoutWire.Encode(Live.LoadDesigns(current)));
            Check(DeskBook.Load(old).Version==2);
            Check(DeskBook.Load(current).Custom&&DeskBook.Load(current).Designs[2].Colors[2]==0x221133);
            var copy=book.Copy();copy.Board.Current.Tiles[0].X=1;Check(book.Board.Current.Tiles[0].X==0&&!copy.Valid());
            Reject(()=>LayoutWire.Decode(raw.Replace("\"W\":3","\"W\":4")));
            Reject(()=>LayoutWire.Decode(raw.Replace("\"Key\":\"time\"","\"Key\":\"unknown\"")));
            Reject(()=>LayoutWire.Decode(raw.Replace("\"X\":0","\"X\":false")));
            Reject(()=>LayoutWire.Decode(raw.Replace("\"Version\":3","\"Version\":2")));
            Reject(()=>LayoutWire.Decode(raw.Replace("\"Enabled\":true","\"Enabled\":false,\"extra\":[]")));
            foreach(var page in mix.Pages){
                string s=BoardWire.Encode(page);Check(BoardWire.Encode(BoardWire.Parse(s))==s);
                Reject(()=>BoardWire.Parse(s.ToLowerInvariant()));
                Reject(()=>BoardWire.Parse(s+"x"));
                Reject(()=>BoardWire.Parse(s.Substring(0,s.Length-1)));
            }
            string first=BoardWire.Encode(mix.Current);
            Check(first.StartsWith("1,0A1521,1400311BAFFEA,15301108ED3FF,200122078CEFF,162122281F4C3"));
            Reject(()=>BoardWire.Parse(first.Replace("1400311","1400411")));
            Reject(()=>BoardWire.Parse(first.Replace("1400311","2800311")));
            var filled=new MixPage{Background=0,Tiles=new MixTile[16]};
            for(int i=0;i<16;i++)filled.Tiles[i]=new MixTile{X=i%4,Y=i/4,W=1,H=1,Key="humidity",Color=0xffffff,Style=2};
            Check(BoardWire.Encode(filled).Length==232);
            Check(BoardWire.Parse(BoardWire.Encode(filled)).Tiles.Length==16);
            var weather=new ClockApi.Dial{enabled=true,weather=true,temp=-4,code=2,wind=3,age=3700,sunrise=450,sunset=1180};
            var data=new Dictionary<string,object>();
            Live.AddWeather(data,weather,DateTime.UtcNow);
            Check((int)data["weather"]==-4&&(bool)data["weatherStale"]&&(int)data["sunset"]==1180);
            foreach(int age in new[]{-1,21601}){
                data.Clear();weather.age=age;Live.AddWeather(data,weather,DateTime.UtcNow);Check(data.Count==0);
            }
            data.Clear();weather.enabled=false;weather.age=600;Live.AddWeather(data,weather,DateTime.UtcNow);Check(data.Count==0);
            bool supported=true;
            int posted=0;
            var j=new JavaScriptSerializer();
            const string unit="MiniCast-FEDCAB";
            var api=new ClockApi((host,local,method,body,token)=>{
                if(method=="info")return j.Serialize(new {unit,device="MiniCast",side=240,version=supported?"0.4.0":"0.3.2",
                    mode="lan",pinRequired=false,pcLayouts=true,boards=supported,faces=true,sources=true});
                Check(method=="board");posted++;
                return j.Serialize(new {board=first,enabled=true});
            },()=>null);
            var stop=CancellationToken.None;
            var device=api.Connect("192.168.1.34",unit,stop);
            bool active;
            Check(device.Boards&&BoardWire.Transfer(api,device,first,stop,out active).Tiles.Length==8&&active);
            supported=false;
            Reject(()=>api.Call(device,"board",first,stop));
            Check(posted==1&&!api.Connect(device.Host,unit,stop).Boards);
            if(args.Length>0)File.WriteAllText(args[0],raw);
            Console.WriteLine("PASS "+n+" board sync, v2/v3, pin policy, weather and device checks.");
        }finally{
            foreach(string path in Directory.GetFiles(root))File.Delete(path);
            Directory.Delete(root);
        }
    }
}
