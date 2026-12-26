using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

internal static class DesktopLinkChecks {
    static void Check(bool good){if(!good)throw new Exception("Layout check failed");}
    static void Reject(Action test){
        try{test();}catch(Exception){return;}
        throw new Exception("Invalid input accepted");
    }
    static void Main(string[] args){
        var b=DeskBook.Defaults();
        var sample=LayoutWire.Encode(b);
        Check(LayoutWire.Encode(LayoutWire.Decode(sample))==sample);
        Reject(()=>LayoutWire.Decode(sample.Replace("cpuTemp","other")));
        Reject(()=>LayoutWire.Decode(sample.Replace("\"Version\":2","\"Version\":\"2\"")));
        Reject(()=>LayoutWire.Decode(sample.Replace("\"Version\":2","\"Version\":1")));
        Reject(()=>LayoutWire.Decode(sample.Replace("\"Version\":2","\"Version\":2,\"__type\":\"x\"")));
        Reject(()=>LayoutWire.Decode(sample.Replace("\"Active\":0","\"Active\":5")));
        Reject(()=>LayoutWire.Decode(new string('x',16385)));
        Reject(()=>LayoutWire.Read(new MemoryStream(Encoding.UTF8.GetBytes(new string('x',16390)+"\n"))));
        Reject(()=>LayoutWire.Read(new MemoryStream(new byte[]{255,10})));
        var lan=new LayoutWire.Lan(IPAddress.Parse("192.168.55.66"),IPAddress.Parse("255.255.255.0"));
        Check(lan.Peer("192.168.55.41"));
        foreach(var ip in new[]{"192.168.55.66","192.168.55.255","192.168.55.0","192.168.54.1","example.com","::1","127.0.0.1","8.8.8.8"})
            Check(!lan.Peer(ip));

        // Optional Java listener provided by TestLayoutWire for a cross-runtime check.
        var server=new TcpListener(IPAddress.Loopback,0);
        Task peer=null;
        int port;
        if(args.Length==1)port=int.Parse(args[0]);
        else {
            server.Start();
            port=((IPEndPoint)server.LocalEndpoint).Port;
            peer=Task.Run(delegate {
                using(var other=server.AcceptTcpClient()){
                    other.ReceiveTimeout=5000;
                    var stream=other.GetStream();
                    Check(LayoutWire.Read(stream)=="MCED1 MiniCast-AABBCC 0123456789abcdef");
                    LayoutWire.Send(stream,"READY 001002");
                    Check(LayoutWire.Read(stream)=="BOOK "+sample);
                    LayoutWire.Send(stream,"PING");
                    Check(LayoutWire.Read(stream)=="PONG");
                    var updated=b.Copy();
                    updated.Active=4;
                    updated.Current.Colors[0]=0xabcdef;
                    LayoutWire.Send(stream,"SAVE "+LayoutWire.Encode(updated));
                    Check(LayoutWire.Read(stream)=="OK");
                    LayoutWire.Send(stream,"BYE");
                }
            });
        }
        int received=0;
        using(var tcp=new TcpClient()){
            tcp.Connect(IPAddress.Loopback,port);
            tcp.ReceiveTimeout=5000;
            var s=tcp.GetStream();
            Check(LayoutWire.Hello(s,"MiniCast-AABBCC 0123456789abcdef")=="001002");
            LayoutWire.Exchange(s,b,update=>{
                Check(update.Active==4 && update.Current.Colors[0]==0xabcdef);
                received++;
                return "OK";
            });
        }
        if(peer!=null){peer.Wait();server.Stop();}
        Check(received==1);
        Console.WriteLine("Passed desktop layout validation, local address checks, handshake, ping and round trip.");
    }
}
