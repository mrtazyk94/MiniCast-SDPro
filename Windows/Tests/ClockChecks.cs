using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;

// Simulated firmware only. No network, Wi-Fi, saved pairing or hardware counters.
internal static class ClockChecks
{
    const string Id="0123456789abcdef",Unit="MiniCast-ABC123",Lan="192.168.1.22";
    static int checks,joins,connected,detached,edits;
    static bool wrong;
    static string layout="-1,-1",style,source;
    static readonly IPAddress Adapter=IPAddress.Parse("192.168.4.2");
    static void Test(bool pass,string title){if(!pass)throw new Exception(title);checks++;}
    static void Refused(Action test)
    {
        try {test();}
        catch(Exception){checks++;return;}
        throw new Exception("Unexpected acceptance");
    }
    static ClockApi.Dial Dial()
    {
        return new ClockApi.Dial{face=0,palette=0,rotation=30,seconds=true,enabled=true,lat=50.4501,lon=30.5234,
            brightness=92,offset=10800,time=1747906532,weather=true,temp=18,feels=19,humidity=51,low=11,high=21,
            wind=14,sunrise=326,sunset=1153,sync="ntp",status="ok",code=2};
    }
    static string Respond(string host,IPAddress ip,string method,byte[] body,CancellationToken t)
    {
        var j=new JavaScriptSerializer();
        Test(host==ClockApi.Ap ? ip==Adapter : ip==null && host==Lan,"local only");
        if(method=="info")return j.Serialize(new{device="MiniCast",version="0.3.2",side=240,faces=true,
            pcLayouts=true,pinRequired=false,sources=true,mode=host==ClockApi.Ap?"ap":"lan",unit=wrong?"MiniCast-BAC123":Unit});
        string arg=Encoding.UTF8.GetString(body);
        switch(method)
        {
            case "dial":return j.Serialize(Dial());
            case "style":style=arg;return j.Serialize(Dial());
            case "networks":return j.Serialize(new{networks=new[]{new {ssid="Home_2G",rssi=-48}}});
            case "wifi":joins++;return "{}";
            case "pc":
                if(arg!="get")layout=arg;
                return j.Serialize(new {layout=int.Parse(layout.Split(',')[0]),game=int.Parse(layout.Split(',')[1])});
            case "select":case "sources":
                if(method=="select")source=arg;
                return j.Serialize(new{mode="auto",active=Id,sources=new[]{
                    new {id=Id,name="Atlas",kind="pc"},new{id="fedcba9876543210",name="Pixel",kind="android"}}});
            case "time":case "home":return "{}";
            default:throw new Exception("Unexpected request");
        }
    }
    static T Get<T>(ClockPanel p,string n)
    {
        return (T)typeof(ClockPanel).GetField(n,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(p);
    }
    static void Pump(ClockPanel p)
    {
        var until=DateTime.Now.AddSeconds(4);
        do{Application.DoEvents();Thread.Sleep(14);}while(Get<bool>(p,"busy")&&DateTime.Now<until);
        Test(!Get<bool>(p,"busy"),"Worker did not finish");
    }
    static Button ButtonAt(Control p,string name)
    {
        foreach(Control c in p.Controls){
            if(!c.Visible)continue;
            if(c is Button && c.Text==name)return (Button)c;
            var child=ButtonAt(c,name);
            if(child!=null)return child;
        }
        return null;
    }
    static void Click(ClockPanel p,string name)
    {
        Button b=ButtonAt(p,UiLang.T(name));
        Test(b!=null&&b.Enabled,"Disabled "+name);
        // Application.DoEvents removes the WinForms context outside Application.Run.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        b.PerformClick();Pump(p);
    }
    static string output;
    // Windows WM_PRINT does not include the static area of DropDownList on a
    // hidden form. Ask the production owner-draw handler to render that item.
    static void PaintSelections(Control root,Graphics g)
    {
        foreach(Control child in root.Controls){
            if(!child.Visible)continue;
            var box=child as ComboBox;
            if(box!=null && box.DropDownStyle==ComboBoxStyle.DropDownList && box.SelectedIndex>=0){
                Point p=box.PointToScreen(Point.Empty);
                var form=box.FindForm();
                Point origin=form.Parent.PointToScreen(form.Bounds.Location);
                var bounds=new Rectangle(p.X-origin.X+2,p.Y-origin.Y+2,box.Width-25,box.Height-4);
                var args=new DrawItemEventArgs(g,box.Font,bounds,box.SelectedIndex,DrawItemState.ComboBoxEdit);
                typeof(ComboBox).GetMethod("OnDrawItem",BindingFlags.NonPublic|BindingFlags.Instance)
                    .Invoke(box,new object[]{args});
            }
            PaintSelections(child,g);
        }
    }
    static void Snap(ClockPanel p,string name)
    {
        if(output==null)return;
        using(var bmp=new Bitmap(p.Width,p.Height)){
            p.DrawToBitmap(bmp,new Rectangle(Point.Empty,bmp.Size));
            using(var g=Graphics.FromImage(bmp))PaintSelections(p,g);
            bmp.Save(Path.Combine(output,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    [STAThread]static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Control.CheckForIllegalCrossThreadCalls=true;
        if(args.Length>=1 && Directory.Exists(args[0]))output=args[0];
        UiLang.Start(null);
        UiLang.Choose(args.Length>1 && args[1]=="en");
        var api=new ClockApi(Respond,delegate{return Adapter;});
        var t=CancellationToken.None;
        Refused(()=>api.Connect("8.8.8.8",null,t));
        Refused(()=>api.Connect(Lan,"MiniCast-000000",t));
        Refused(()=>new ClockApi(Respond,delegate{return null;}).Connect(ClockApi.Ap,null,t));
        Refused(()=>ClockApi.Dial.Parse("{}"));
        Refused(()=>ClockApi.Pc("{\"layout\":5,\"game\":0}"));
        Refused(()=>ClockApi.Pc("{\"layout\":2,\"game\":true}"));
        Refused(()=>ClockApi.Credentials("Test\n","abcdefgh"));
        Refused(()=>ClockApi.Credentials(new string('ґ',17),"abcdefgh"));
        Refused(()=>ClockApi.Credentials("Test","abc"));
        double number;
        Test(ClockApi.Dial.Coordinate("-81,5",90,out number)&&number==-81.5&&
            !ClockApi.Dial.Coordinate("NaN",90,out number)&&!ClockApi.Dial.Coordinate("99",90,out number),"Coordinates");
        Test(Dial().Csv()=="0,0,1,30,92,1,5045010,3052340","CSV");
        var d=Dial();
        for(int i=0;i<5;i++)for(int j=0;j<4;j++){
            d.face=i;d.palette=j;
            using(var b=ClockPreview.Render(d,d,d.Now))Test(b.Width==240&&b.Height==240,"preview");
        }
        var ap=api.Connect(ClockApi.Ap,Unit,t);
        var lan=api.Connect(Lan,Unit,t);
        var body=ClockApi.Credentials("Demo","abcdefgh");
        Refused(()=>api.Join(lan,body,t));
        Test(Array.TrueForAll(body,n=>n==0)&&joins==0,"never send on LAN");
        body=ClockApi.Credentials("Demo","abcdefgh");
        wrong=true;
        Refused(()=>api.Join(ap,body,t));
        wrong=false;
        Test(Array.TrueForAll(body,n=>n==0)&&joins==0,"device mismatch");
        var defaults=DeskBook.Defaults();
        using(var surface=new Panel())
        using(var p=new ClockPanel(api,"",null,false,0,Id,delegate{connected++;},delegate{detached++;},
            delegate{return defaults;},delegate{return new Dictionary<string,object>{{"cpu",46},{"gpu",78},{"ram",60},
            {"cpuTemp",57},{"gpuTemp",63},{"ssdTemp",35},{"fps",92}};},delegate{edits++;})){
            p.TopLevel=false;surface.Controls.Add(p);surface.CreateControl();p.Visible=true;Pump(p);
            Snap(p,"setup");
            Click(p,"Перевірити пряме з’єднання");
            var ssid=Get<ComboBox>(p,"ssid");Test(ssid.Items.Count==1&&connected==1,"scan "+connected+" "+Get<Label>(p,"status").Text);
            ssid.SelectedIndex=0;
            Snap(p,"wifi");
            Click(p,"Показати дані Wi-Fi");
            var pass=Get<TextBox>(p,"password");
            pass.Text="abcdefgh";
            bool initial=UiLang.English;
            var translate=typeof(ClockPanel).GetMethod("ApplyLanguage",BindingFlags.Instance|BindingFlags.NonPublic);
            UiLang.Choose(!initial);translate.Invoke(p,null);
            Test(ssid.Text=="Home_2G" && pass.Text=="abcdefgh" &&
                 Get<Button[]>(p,"menu")[0].Text==(initial?"Підключення":"Connection"),"language and Wi-Fi inputs");
            UiLang.Choose(initial);translate.Invoke(p,null);
            Click(p,"Підключити годинник");
            Test(joins==0,"no verification");
            Get<CheckBox>(p,"checkedName").Checked=true;
            Click(p,"Підключити годинник");
            Test(pass.Text==""&&joins==1&&detached==1&&Get<int>(p,"step")==2,"hand off");
            Snap(p,"return");
            Get<ComboBox>(p,"address").Text=Lan;
            Click(p,"Під’єднати");
            Test(connected==2&&Get<int>(p,"page")==1,"chosen");
            Snap(p,"faces");
            Click(p,"Погода");
            Click(p,"Океан");
            Snap(p,"weather");
            Click(p,"Погода й час");
            Snap(p,"city");
            var city=Get<ComboBox>(p,"city");city.SelectedIndex=city.Items.Count-1;
            Get<TextBox>(p,"latitude").Text="92";
            Click(p,"Зберегти й показати");
            Test(style==null,"invalid city");
            Get<TextBox>(p,"latitude").Text="49,45";
            Click(p,"Зберегти й показати");
            Test(style=="2,1,1,30,92,1,4945000,3052340","edit & save");
            Click(p,"Джерела");
            Snap(p,"sources");
            Get<ListBox>(p,"choices").SelectedIndex=1;
            Click(p,"Показати вибране джерело");
            Test(source=="fedcba9876543210","manual");
            Click(p,"Пауза й циферблат");
            Test(source=="pause","pause");
            Click(p,"Автовибір");
            Test(source=="auto","auto");
            Click(p,"Показники ПК");
            Get<ComboBox>(p,"layout").SelectedIndex=5;Get<ComboBox>(p,"game").SelectedIndex=2;
            UiLang.Choose(!initial);translate.Invoke(p,null);
            Test(Get<ComboBox>(p,"layout").Text==(initial?"Гра":"Game") && Get<ComboBox>(p,"game").SelectedIndex==2 &&
                 Get<bool>(p,"pcDirty") && layout=="-1,-1","language preserves pending layout");
            UiLang.Choose(initial);translate.Invoke(p,null);
            Snap(p,"pc");
            Click(p,"Зберегти на годиннику");
            Click(p,"Редактор цього ПК");
            Test(edits==1 && layout=="4,1"&&defaults.Active==0,"layout and editor");
            Click(p,"Підключення");Snap(p,"connected");
        }
        Console.WriteLine("Clock panel and API checks passed: "+checks);
    }
}
