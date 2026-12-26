using System;
using System.Drawing;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;

// Outgoing, user-initiated session to one phone, never a listening service on Windows.
internal static class LayoutWire
{
    internal const int Port=44391, Limit=16384;
    static readonly Encoding Utf8=new UTF8Encoding(false,true);
    internal static string Encode(DeskBook book)
    {
        if(!book.Valid()) throw new InvalidDataException();
        var serializer=new JavaScriptSerializer{MaxJsonLength=Limit,RecursionLimit=12};
        return book.Board==null ? serializer.Serialize(book) :
            serializer.Serialize(new{book.Version,book.Active,book.AutoGame,book.Designs,book.Board});
    }
    static MixBoard DecodeBoard(Dictionary<string,object> board)
    {
        var pages=(object[])board["Pages"];
        if(board.Count!=3 || pages.Length!=3)throw new InvalidDataException();
        var b=new MixBoard{Active=(int)board["Active"],Enabled=(bool)board["Enabled"],Pages=new MixPage[3]};
        for(int i=0;i<3;i++){
            var p=(Dictionary<string,object>)pages[i];
            var tiles=(object[])p["Tiles"];
            if(p.Count!=2 || tiles.Length<1 || tiles.Length>16)throw new InvalidDataException();
            var page=b.Pages[i]=new MixPage{Background=(int)p["Background"],Tiles=new MixTile[tiles.Length]};
            for(int j=0;j<tiles.Length;j++){
                var t=(Dictionary<string,object>)tiles[j];
                if(t.Count!=7)throw new InvalidDataException();
                page.Tiles[j]=new MixTile{Key=(string)t["Key"],X=(int)t["X"],Y=(int)t["Y"],W=(int)t["W"],
                    H=(int)t["H"],Color=(int)t["Color"],Style=(int)t["Style"]};
            }
        }
        if(!b.Valid())throw new InvalidDataException();
        return b;
    }
    internal static DeskBook Decode(string s)
    {
        if(s==null || s.Length>Limit || s.IndexOf('\\')>=0 || s.Contains("__type")) throw new InvalidDataException();
        var obj=new JavaScriptSerializer{MaxJsonLength=Limit,RecursionLimit=12}.DeserializeObject(s);
        var v=(Dictionary<string,object>)obj;
        var list=(object[])v["Designs"];
        if(v.Count!=((int)v["Version"]==3?5:4) || list.Length!=5) throw new InvalidDataException();
        var b=new DeskBook{Version=(int)v["Version"],Active=(int)v["Active"],AutoGame=(bool)v["AutoGame"],Designs=new DeskDesign[5]};
        if(b.Version==3)b.Board=DecodeBoard((Dictionary<string,object>)v["Board"]);
        for(int i=0;i<5;i++) {
            var d=(Dictionary<string,object>)list[i];
            var keys=(object[])d["Keys"];
            var colors=(object[])d["Colors"];
            if(d.Count!=5 || keys.Length!=6 || colors.Length!=6) throw new InvalidDataException();
            b.Designs[i]=new DeskDesign {Style=(int)d["Style"],Background=(int)d["Background"],TintValues=(bool)d["TintValues"],
                Keys=Array.ConvertAll(keys,k=>(string)k),Colors=Array.ConvertAll(colors,c=>(int)c)};
        }
        if(!b.Valid()) throw new InvalidDataException();
        return b;
    }
    internal static string Read(Stream input)
    {
        byte[] bytes=new byte[Limit+6];
        var timer=System.Diagnostics.Stopwatch.StartNew();
        for(int n=0;n<bytes.Length;n++) {
            int x=input.ReadByte();
            if(x<0 || x==13 || timer.ElapsedMilliseconds>30000) throw new IOException();
            if(x==10) return Utf8.GetString(bytes,0,n);
            bytes[n]=(byte)x;
        }
        throw new InvalidDataException();
    }
    internal static void Send(Stream output,string s)
    {
        if(s.IndexOfAny(new[]{'\r','\n'})>=0 || s.Length>Limit+5) throw new InvalidDataException();
        var bytes=Utf8.GetBytes(s+"\n");
        output.Write(bytes,0,bytes.Length);
        output.Flush();
    }
    internal static string Hello(Stream stream,string identity)
    {
        Send(stream,"MCED1 "+identity);
        var response=Read(stream);
        if(!System.Text.RegularExpressions.Regex.IsMatch(response,@"\AREADY [0-9]{6}\z")) throw new IOException();
        return response.Substring(6);
    }
    internal static void Exchange(Stream stream,DeskBook book,Func<DeskBook,string> apply)
    {
        Send(stream,"BOOK "+Encode(book));
        using(var input=new BufferedStream(stream,4096)){
            while(true){
                string line=Read(input);
                if(line=="BYE")return;
                if(line=="PING"){Send(stream,"PONG");continue;}
                if(!line.StartsWith("SAVE ",StringComparison.Ordinal))throw new InvalidDataException();
                string reply;
                try {reply=apply(Decode(line.Substring(5)));}
                catch(Exception){reply="ERROR";}
                Send(stream,reply);
                if(reply!="OK")return;
            }
        }
    }
    internal sealed class Lan
    {
        internal readonly IPAddress Local, Broadcast;
        readonly byte[] mask,local;
        internal Lan(IPAddress ip,IPAddress netmask)
        {
            Local=ip;local=ip.GetAddressBytes();mask=netmask.GetAddressBytes();
            var broadcast=new byte[4];
            for(int i=0;i<4;i++)broadcast[i]=(byte)(local[i]|~mask[i]);
            Broadcast=new IPAddress(broadcast);
        }
        internal bool Peer(string text)
        {
            if(!Live.PrivateAddress(text))return false;
            IPAddress addr=IPAddress.Parse(text);
            if(Local.Equals(addr)||Broadcast.Equals(addr))return false;
            var ip=addr.GetAddressBytes();
            bool host=false;
            for(int i=0;i<4;i++){
                if((mask[i]&ip[i])!=(mask[i]&local[i]))return false;
                if((ip[i]&~mask[i])!=0)host=true;
            }
            return host;
        }
        internal static Lan Find(string clock)
        {
            foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
                if(nic.OperationalStatus!=OperationalStatus.Up)continue;
                foreach(var a in nic.GetIPProperties().UnicastAddresses) {
                    if(!Live.PrivateAddress(a.Address.ToString()) || a.IPv4Mask==null)continue;
                    var lan=new Lan(a.Address,a.IPv4Mask);
                    if(lan.Peer(clock) && Live.PrivateAddress(lan.Broadcast.ToString())) return lan;
                }
            }
            throw new IOException();
        }
        internal string Search(string identity)
        {
            using(var udp=new UdpClient(new IPEndPoint(Local,0))){
                udp.EnableBroadcast=true;
                var query=Encoding.ASCII.GetBytes("MCED1? "+identity);
                var endpoint=new IPEndPoint(Broadcast,Port);
                for(int i=0;i<3;i++){
                    udp.Send(query,query.Length,endpoint);
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    while(timer.ElapsedMilliseconds<700){
                        udp.Client.ReceiveTimeout=700;
                        var from=new IPEndPoint(IPAddress.Any,0);
                        try{
                            var bytes=udp.Receive(ref from);
                            if(from.Port==Port && Peer(from.Address.ToString()) &&
                                Encoding.ASCII.GetString(bytes)=="MCED1! "+identity)return from.Address.ToString();
                        }catch(SocketException){break;}
                    }
                }
            }
            return null;
        }
    }
}

internal sealed partial class Live
{
    bool localEditOpen;
    Form mobileDialog;
    TcpClient mobileClient;
    void CloseMobile()
    {
        if(mobileClient!=null)mobileClient.Close();
        if(mobileDialog!=null)mobileDialog.Close();
    }
    static string M(string ua,string en){return UiLang.Text(ua,en);}
    bool CanEditPhone(string ip,string identity){
        return !closing && playing && pcLayouts && !cast.Active && !localEditOpen && failures==0 &&
            profile!=null && host==ip && PrivateAddress(ip) && !String.IsNullOrEmpty(unit) && identity==unit+" "+profile.Id;
    }
    void OpenMobile()
    {
        if(mobileDialog!=null){mobileDialog.Activate();return;}
        string ip=host, identity=unit+" "+(profile==null?"":profile.Id);
        using(var f=new Form {Text="MiniCast Live  ·  Android",BackColor=Paper,ForeColor=Ink,Font=new Font("Segoe UI",10),
            FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=true,MaximizeBox=false,StartPosition=FormStartPosition.CenterParent,
            AutoScaleMode=AutoScaleMode.Dpi,ClientSize=new Size(501,400)}) {
            mobileDialog=f;
            var title=new Label {Text=M("Макети на Android","Layouts on Android"),Font=new Font("Segoe UI",16,FontStyle.Bold),ForeColor=Green};
            title.SetBounds(22,18,459,38);
            var help=new Label{Text=M("1. На телефоні відкрийте «ПК і гра» → «Конструктор і макети ПК» → «Під’єднати ПК».\n2. Виберіть цей ПК і введіть IP телефона або натисніть «Знайти». Звірте цифри на обох екранах.",
                "1. On the phone open PC & game → Builder & PC layouts → Connect PC.\n2. Select this PC and enter the phone IP or click Search. Compare the digits on both screens.")};
            help.UseMnemonic=false;help.SetBounds(24,65,451,97);
            var field=new TextBox{Font=new Font("Segoe UI",12),MaxLength=15,AccessibleName=M("IP телефона","Phone IP")};
            field.SetBounds(26,172,177,32);
            var find=new Button{Text=M("Знайти","Search")}; find.SetBounds(210,168,108,38);
            var connect=new Button{Text=M("Під’єднати","Connect"),FlatStyle=FlatStyle.Flat,BackColor=Green,ForeColor=Color.White};
            connect.SetBounds(326,168,149,38);
            var stateLabel=new Label{ForeColor=Green};stateLabel.SetBounds(24,222,453,85);
            var import=new Button{Text=M("Імпорт JSON","Import JSON")};import.SetBounds(24,334,138,39);
            var export=new Button{Text=M("Експорт JSON","Export JSON")};export.SetBounds(169,334,142,39);
            var done=new Button{Text=M("Закрити","Close"),DialogResult=DialogResult.Cancel};done.SetBounds(321,334,154,39);
            f.Controls.AddRange(new Control[]{title,help,field,find,connect,stateLabel,import,export,done});
            f.CancelButton=done;f.AcceptButton=connect;
            Action<bool> enable=ready=>{find.Enabled=field.Enabled=connect.Enabled=import.Enabled=export.Enabled=ready;};
            string unavailable=M("Спочатку запустіть показники ПК на MiniCast 0.3.2 або 0.4.0. Для обміну файлами підключення не потрібне.",
                "Start PC metrics on MiniCast 0.3.2 or 0.4.0 first. File exchange works offline.");
            stateLabel.Text=CanEditPhone(ip,identity)?profile.Name+"   ·   "+unit+"\n"+M("Лише в довіреній локальній мережі. Доступ до макетів та екранів на час сеансу.","Trusted LAN only. Access to layouts and custom screens for this session."):unavailable;
            export.Click+=delegate{
                using(var dialog=new SaveFileDialog{Filter="MiniCast JSON|*.json",FileName="MiniCast-layouts.json"}){
                    if(dialog.ShowDialog(f)!=DialogResult.OK)return;
                    try{File.WriteAllText(dialog.FileName,LayoutWire.Encode(book),Utf8);stateLabel.Text=M("Файл збережено.","File saved.");}
                    catch(Exception){stateLabel.Text=M("Не вдалося записати файл.","Could not write file.");}
                }
            };
            import.Click+=delegate{
                using(var dialog=new OpenFileDialog{Filter="MiniCast JSON|*.json"}){
                    if(dialog.ShowDialog(f)!=DialogResult.OK)return;
                    try{
                        if(new FileInfo(dialog.FileName).Length>LayoutWire.Limit)throw new InvalidDataException();
                        var b=LayoutWire.Decode(File.ReadAllText(dialog.FileName,Utf8));
                        if(MessageBox.Show(f,M("Замінити збережені макети й екрани конструктора на цьому ПК?","Replace all saved layouts and custom screens on this PC?"),
                            f.Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                        StoreImported(b);DrawReadings();
                        stateLabel.Text=M("Макети імпортовано.","Layouts imported.");
                    }catch(Exception){stateLabel.Text=M("Перевірте файл і права на запис.","Check the file and write access.");}
                }
            };
            find.Click+=async delegate{
                if(!CanEditPhone(ip,identity)){stateLabel.Text=unavailable;return;}
                enable(false);field.Clear();
                stateLabel.Text=M("Шукаю телефон…","Searching for phone…");
                string phone=null;
                try{phone=await Task.Run(()=>LayoutWire.Lan.Find(ip).Search(identity));}catch(Exception){}
                if(mobileDialog!=f)return;
                field.Text=phone??"";
                stateLabel.Text=phone==null?M("Введіть IP із вікна підключення на Android.","Enter the IP shown in the connection dialog on Android."):
                    M("Перевірте IP телефона й натисніть «Під’єднати».","Check the phone IP, then click Connect.");
                enable(true);
            };
            connect.Click+=async delegate{
                if(!CanEditPhone(ip,identity)){stateLabel.Text=unavailable;return;}
                enable(false);
                string remote=field.Text.Trim();
                stateLabel.Text=M("Підключення…","Connecting…");
                try{
                    var lan=LayoutWire.Lan.Find(ip);
                    if(!lan.Peer(remote)||remote==ip)throw new IOException();
                    using(var client=new TcpClient(new IPEndPoint(lan.Local,0))){
                        mobileClient=client;
                        client.ReceiveTimeout=client.SendTimeout=25000;
                        string digits=await Task.Run(delegate {
                            var ar=client.BeginConnect(IPAddress.Parse(remote),LayoutWire.Port,null,null);
                            using(var wait=ar.AsyncWaitHandle){
                                if(!wait.WaitOne(3500))throw new IOException();
                                client.EndConnect(ar);
                            }
                            return LayoutWire.Hello(client.GetStream(),identity);
                        });
                        if(mobileDialog!=f || !CanEditPhone(ip,identity))return;
                        if(MessageBox.Show(f,digits+"\n\n"+M("На телефоні такі самі цифри? Дозволити читати й замінювати макети й екрани конструктора до закриття цього вікна? Лише для довіреної мережі.",
                            "Do you see the same digits on the phone? Allow reading and replacing layouts and custom screens until this window closes? Trusted networks only."),
                            f.Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){
                            stateLabel.Text=M("Скасовано.","Cancelled.");return;
                        }
                        if(mobileDialog!=f || !CanEditPhone(ip,identity))return;
                        stateLabel.Text=M("Телефон під’єднано. Редагуйте на Android. Закрийте це вікно, щоб припинити доступ.",
                            "Phone connected. Edit on Android. Close this window to revoke access.");
                        var baseline=book;
                        await Task.Run(()=>LayoutWire.Exchange(client.GetStream(),baseline,next=>
                            (string)f.Invoke(new Func<string>(delegate{
                                if(mobileDialog!=f || mobileClient!=client || !CanEditPhone(ip,identity) || baseline!=book)return "STALE";
                                StoreImported(next);baseline=book;
                                stateLabel.Text=M("Збережено на ПК о ","Saved on PC at ")+DateTime.Now.ToShortTimeString()+"\n"+
                                    M("Закрийте це вікно, щоб припинити доступ.","Close this window to revoke access.");
                                DrawReadings();
                                return "OK";
                            }))));
                        if(mobileDialog==f)stateLabel.Text=M("Сеанс закінчено.","Session ended.");
                    }
                }catch(Exception){
                    if(mobileDialog==f)stateLabel.Text=M("Немає з’єднання. Перевірте IP і повторіть «Під’єднати ПК» на телефоні.",
                        "Disconnected. Check the IP and tap Connect PC on the phone again.");
                }finally{if(mobileDialog==f){mobileClient=null;enable(true);}}
            };
            try{f.ShowDialog(this);}
            finally{mobileDialog=null;if(mobileClient!=null)mobileClient.Close();mobileClient=null;}
        }
    }
}
