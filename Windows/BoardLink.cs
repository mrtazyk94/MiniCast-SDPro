using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Only the selected page travels to the clock. No readings, coordinates or
// machine names are part of this compact document.
internal static class BoardWire {
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    internal static string Encode(MixPage page) {
        if(page==null||!page.Valid())throw new InvalidDataException();
        var s=new StringBuilder("1,");
        s.Append(page.Background.ToString("X6",Inv));
        foreach(MixTile t in page.Tiles)
            s.AppendFormat(Inv,",{0:00}{1}{2}{3}{4}{5}{6:X6}",Array.IndexOf(MixBoard.Keys,t.Key),t.X,t.Y,t.W,t.H,t.Style,t.Color);
        return s.ToString();
    }
    internal static MixPage Parse(string s) {
        if(s==null||s.Length<22||s.Length>232||(s.Length-8)%14!=0||!s.StartsWith("1,",StringComparison.Ordinal))throw new InvalidDataException();
        var page=new MixPage{Background=int.Parse(s.Substring(2,6),NumberStyles.HexNumber,Inv),Tiles=new MixTile[(s.Length-8)/14]};
        for(int i=0;i<page.Tiles.Length;i++){
            int j=8+i*14;
            int key=int.Parse(s.Substring(j+1,2),NumberStyles.None,Inv);
            if(key>=MixBoard.Keys.Length)throw new InvalidDataException();
            page.Tiles[i]=new MixTile{Key=MixBoard.Keys[key],X=s[j+3]-'0',Y=s[j+4]-'0',W=s[j+5]-'0',H=s[j+6]-'0',
                Style=s[j+7]-'0',Color=int.Parse(s.Substring(j+8,6),NumberStyles.HexNumber,Inv)};
        }
        if(!page.Valid() || Encode(page)!=s)throw new InvalidDataException();
        return page;
    }
    internal static MixPage Transfer(ClockApi api,ClockApi.Target target,string command,CancellationToken token,out bool enabled){
        var result=ClockApi.Decode<Dictionary<string,object>>(api.Call(target,"board",command,token));
        string raw=(string)result["board"];
        enabled=(bool)result["enabled"];
        if((command=="on"&&!enabled)||(command=="off"&&enabled)||(raw=="none"&&enabled)||
            (command.StartsWith("1,",StringComparison.Ordinal)&&(!enabled||raw!=command)))throw new InvalidDataException();
        return raw=="none"?null:Parse(raw);
    }
}

internal sealed partial class Live {
    readonly Button constructorButton=new Button(),boardPicker=new Button(),weatherButton=new Button();
    ClockApi.Dial weather;
    string weatherUnit,weatherConsent;
    DateTime nextDialPoll, nextForecastPoll;
    bool pollingWeather,boardOpen;
    internal static DeskBook LoadDesigns(string path){
        if(String.IsNullOrEmpty(path))return DeskBook.Defaults();
        if(File.Exists(path))return DeskBook.Load(path);
        var dir=Path.GetDirectoryName(path);
        var v2=Path.Combine(dir,"pc-designs-v2.json");
        return File.Exists(v2)?DeskBook.Load(v2):DeskBook.LoadLegacy(Path.Combine(dir,"pc-designs-v1.json"));
    }
    void StoreImported(DeskBook next) {
        if(next.Board==null && book.Board!=null){
            var prior=book.Board.Copy();
            prior.Enabled=false;
            next.SetBoard(prior);
        }
        next.Save(designPath);book=next;
        UpdateBoardButton();nextDialPoll=DateTime.MinValue;
    }
    void SetupBoardBar(){
        foreach(var b in new[]{constructorButton,boardPicker,weatherButton}){
            b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;b.Cursor=Cursors.Hand;
            b.ForeColor=Green;b.BackColor=Color.FromArgb(211,238,228);
            b.Font=new Font("Segoe UI",9,FontStyle.Bold);
        }
        Place(constructorButton,"",16,594,148,36);
        Place(boardPicker,"",169,594,93,36);
        Place(weatherButton,"",267,594,85,36);
        UpdateBoardButton();
        constructorButton.Click+=delegate { OpenBoard(); };
        weatherButton.Click+=delegate {
            if(!playing || String.IsNullOrEmpty(unit)||!pcLayouts ||host==AccessPoint){
                MessageBox.Show(this,M("Під’єднайте MiniCast 0.3.2 або 0.4.0 у домашній мережі. Місто й погода задаються в панелі годинника.",
                    "Connect MiniCast 0.3.2 or 0.4.0 on your LAN. Set weather and location in the clock panel."));return;
            }
            string approved=unit;
            if(weatherConsent==approved){weatherConsent=null;UpdateBoardButton();return;}
            if(MessageBox.Show(this,M("Годинник оновлює погоду сам під час простою. Під час передачі показників Live може оновлювати прогноз раз на 20 хв для конструктора. Координати міста з годинника передаватимуться до Open-Meteo. Дозволити до закриття Live?",
                "The clock fetches weather while idle. During streaming Live can refresh weather every 20 minutes for the builder, sending the clock’s configured coordinates to Open-Meteo. Allow until Live closes?"),
                "Open-Meteo",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes && approved==unit){
                weatherConsent=approved;nextForecastPoll=nextDialPoll=DateTime.MinValue;UpdateBoardButton();RefreshBoardWeather();
            }
        };
        boardPicker.Click+=delegate {
            var choices=new ContextMenuStrip();
            choices.Closed+=delegate { choices.Dispose(); };
            for(int i=-1;i<3;i++){
                int index=i;
                var item=new ToolStripMenuItem(i<0 ? M("Звичайні макети","Standard layouts") : M("Екран ","Screen ")+(i+1));
                item.Checked=i<0?!book.Custom:book.Custom&&book.Board.Active==i;
                item.Click+=delegate{
                    StopCast();
                    var b=book.Board==null?MixBoard.Defaults():book.Board.Copy();
                    b.Enabled=index>=0;if(index>=0)b.Active=index;
                    try{SaveBoard(b);}catch(Exception){MessageBox.Show(this,M("Не вдалося зберегти макет.","Could not save layout."));}
                };
                choices.Items.Add(item);
            }
            choices.Show(boardPicker,0,boardPicker.Height);
        };
    }
    void UpdateBoardButton(){
        constructorButton.Text=M("Конструктор","Builder");
        constructorButton.BackColor=book.Custom?Green:Color.FromArgb(211,238,228);
        constructorButton.ForeColor=book.Custom?Color.White:Green;
        boardPicker.Text=book.Custom ? M("Екран ","Screen ")+(book.Board.Active+1)+" ▾" : M("Макети ▾","Layouts ▾");
        weatherButton.Text=M("Погода","Weather")+(unit!=null&&weatherConsent==unit?" ✓":"");
    }
    void SaveBoard(MixBoard board) {
        var next=book.Copy();next.SetBoard(board.Copy());
        StoreImported(next);SetSelection(pcLayouts,clockSelection);DrawReadings();
    }
    void OpenBoard(){
        StopCast();localEditOpen=boardOpen=true;
        try{
            nextDialPoll=DateTime.MinValue;
            RefreshBoardWeather();
            using(var dialog=new BoardEditor(book.Board==null?MixBoard.Defaults():book.Board.Copy(),
                    ()=>BoardReadings(readMetrics()),SaveBoard,SyncBoard)){
                dialog.ShowDialog(panel==null?(Form)this:panel);
            }
        }finally{boardOpen=localEditOpen=false;}
    }
    internal static void AddWeather(Dictionary<string,object> v,ClockApi.Dial d,DateTime utc){
        if(d==null||!d.enabled||!d.weather || (utc-d.Loaded).TotalMinutes>15 || d.age<0)return;
        double age=d.age+Math.Max(0,(utc-d.Loaded).TotalSeconds);
        if(age>=21600)return;
        v["weatherStale"]=d.stale||age>3600;
        v["weather"]=d.temp;v["feels"]=d.feels;v["humidity"]=d.humidity;v["wind"]=d.wind;
        v["low"]=d.low;v["high"]=d.high;v["weatherCode"]=d.code;
        if(d.sunrise>0 && d.sunrise<d.sunset && d.sunset<1440){v["sunrise"]=d.sunrise;v["sunset"]=d.sunset;}
    }
    Dictionary<string,object> BoardReadings(Dictionary<string,object> values) {
        var v=new Dictionary<string,object>(values);
        if(unit!=null&&weatherUnit==unit)AddWeather(v,weather,DateTime.UtcNow);
        return v;
    }
    async void RefreshBoardWeather(){
        if(closing||!playing||pollingWeather||String.IsNullOrEmpty(unit)||session==null||cast.Active||host==AccessPoint||
            (!boardOpen&&!book.Custom)||(!boardOpen&&!Array.Exists(book.Board.Current.Tiles,t=>Array.IndexOf(MixBoard.Keys,t.Key)>=20)))return;
        var now=DateTime.UtcNow;
        if(weatherUnit==unit&&now<nextDialPoll)return;
        if(weatherUnit!=unit){weather=null;weatherUnit=unit;nextForecastPoll=DateTime.MinValue;}
        nextDialPoll=now.AddSeconds(60);pollingWeather=true;
        var api=new ClockApi();var target=new ClockApi.Target(host,unit);
        var stop=session.Token;
        try{
            var d=await Task.Run(()=>ClockApi.Serial(stop,()=>api.Read(target,stop)));
            if(stop.IsCancellationRequested||closing||unit!=target.Unit||host!=target.Host)return;
            weather=d;
            if(!d.enabled||weatherConsent!=unit||now<nextForecastPoll|| (d.weather&&d.age<1200&&!d.stale))return;
            nextForecastPoll=now.AddMinutes(5);
            var json=await Task.Run(()=>ClockApi.Forecast(d,stop));
            if(stop.IsCancellationRequested||closing||weatherConsent!=unit||unit!=target.Unit||host!=target.Host)return;
            var updated=await Task.Run(()=>ClockApi.Serial(stop,delegate{
                var current=api.Read(target,stop);
                if(!current.enabled||!d.Same(current))return current;
                return ClockApi.Dial.Parse(api.Call(target,"forecast",json,stop));
            }));
            if(!stop.IsCancellationRequested&&!closing&&unit==target.Unit && host==target.Host){
                weather=updated;nextForecastPoll=DateTime.UtcNow.AddMinutes(20);
            }
        }catch(Exception){/* A failed weather refresh never stops the PC sender. */}
        finally{pollingWeather=false;}
    }
    void SyncBoard(Form owner,MixPage edited,Action<MixPage> load) {
        string approved=unit,ip=host;
        if(string.IsNullOrEmpty(approved)||!PrivateAddress(ip)||ip==AccessPoint){
            MessageBox.Show(owner,M("У панелі годинника під’єднайте MiniCast 0.4.0 до домашньої мережі. Екрани для цього ПК можна зберігати без годинника.",
                "Connect MiniCast 0.4.0 on your home network from the clock panel. You can save PC screens offline."));return;
        }
        using(var f=new Form{Text=M("Автономний циферблат","Standalone clock face"),StartPosition=FormStartPosition.CenterParent,
            Font=new Font("Segoe UI",10),ForeColor=Ink,BackColor=Paper,AutoScaleMode=AutoScaleMode.Dpi,
            FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,ClientSize=new Size(493,502)})
        using(var cancel=new CancellationTokenSource()){
            var api=new ClockApi();bool working=false;
            var heading=new Label{Text=approved+"    ·    "+ip,ForeColor=Green,Font=new Font("Segoe UI",13,FontStyle.Bold)};
            heading.SetBounds(22,18,449,35);
            var help=new Label{Text=M("На годиннику зберігається один екран. Він працює без телефона й ПК. Для погоди потрібні мережа та місто. Блоки датчиків без даних покажуть NO PC.",
                "One screen is stored on the clock. Time and weather work without a PC or phone. Weather needs a network and location. Unavailable PC sensors show NO PC.")};
            help.SetBounds(24,61,445,79);
            var note=new Label{ForeColor=Green,Text=M("Перевіряю циферблат…","Checking face…")};
            note.SetBounds(24,359,441,88);
            var done=new Button{Text=M("Закрити","Close"),DialogResult=DialogResult.Cancel};
            done.SetBounds(325,448,144,36);
            f.CancelButton=done;f.Controls.AddRange(new Control[]{heading,help,note,done});
            string[] labels={M("Зберегти для простою","Save for idle"),M("Зберегти й показати","Save and show"),
                M("Завантажити з годинника до редактора","Load from clock into editor"),
                M("Стандартні циферблати","Standard faces"),M("Увімкнути збережений","Enable saved face")};
            var buttons=new Button[5];
            Action<int> act=async index=>{
                if(working)return;
                bool writing=index==0||index==1;
                if(writing && MessageBox.Show(f,M("Замінити автономний циферблат на годиннику?",
                        "Replace the standalone face on the clock?")+"\n\n"+(index==1?
                        M("Трансляція стане на паузу. Для повернення ПК чи телефона відкрийте «Джерела».","This pauses streaming. Return to Sources to show your PC or phone again."):
                        M("Джерело не зміниться. Циферблат з’явиться за відсутності кадрів.","The current source stays selected. This face appears when frames stop.")),
                    f.Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                if(index==2 && MessageBox.Show(f,M("Замінити поточну сторінку в редакторі версією з годинника?","Replace this editor page with the one on the clock?"),f.Text,MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                working=true;
                foreach(var x in buttons)x.Enabled=false;
                note.Text=M("Перевіряю зв’язок…","Checking connection…");
                bool stored=false;
                try{
                    if(ip!=host||approved!=unit)throw new IOException();
                    var token=cancel.Token;
                    string command=writing?BoardWire.Encode(edited):index==3?"off":index==4?"on":"get";
                    bool active=false;
                    var page=await Task.Run(()=>ClockApi.Serial(token,delegate{
                        var target=api.Connect(ip,approved,token);
                        if(!target.Boards)throw new NotSupportedException();
                        var saved=BoardWire.Transfer(api,target,command,token,out active);
                        stored=writing;
                        if(index==1){
                            var reply=ClockApi.Decode<Dictionary<string,object>>(api.Call(target,"select","pause",token));
                            if(!object.Equals(reply["mode"],"pause"))throw new IOException();
                        }
                        return saved;
                    }));
                    if(token.IsCancellationRequested||f.IsDisposed)return;
                    if(index==2&&page!=null){load(page);f.Close();return;}
                    note.Text=page==null?M("На годиннику ще немає власного екрана.","No custom face is stored yet."):
                        (index==1?M("Циферблат збережено. Показ із ПК й телефона призупинено.","Saved. PC and phone streaming paused."):
                        active?M("Власний екран увімкнено. Він з’явиться, коли припиниться передавання кадрів.","The custom face is enabled. It appears when streaming stops."):
                        M("Увімкнено стандартні циферблати. Власний екран збережено.","Standard faces enabled. The custom screen is still saved."));
                    for(int i=0;i<buttons.Length;i++)buttons[i].Enabled=i<2 || (page!=null && (i==2||(i==3?active:!active)));
                }catch(NotSupportedException){
                    note.Text=M("Автономний екран потребує прошивки 0.4.0. На 0.3.2 можна показувати власний макет із ПК.",
                        "Standalone faces require firmware 0.4.0. On 0.3.2 you can display custom screens from a PC.");
                }catch(Exception){
                    if(!f.IsDisposed)note.Text=stored?M("Збережено. Перевірте паузу у «Джерелах».","Saved. Check Pause in Sources."):
                        M("Немає підтвердження. Перевірте годинник і відкрийте це вікно знову.","No confirmation. Check the clock and reopen this window.");
                }finally{working=false;}
            };
            for(int i=0;i<5;i++){
                int choice=i;
                var b=buttons[i]=new Button{Text=labels[i],FlatStyle=FlatStyle.Flat,ForeColor=i<2?Color.White:Ink,
                    BackColor=i<2?Green:Color.FromArgb(218,230,229),Enabled=false};
                b.FlatAppearance.BorderSize=0;
                b.SetBounds(i==1||i==4?250:23,i<2?150:i==2?217:284,i==2?446:219,53);
                b.Click+=delegate{act(choice);};f.Controls.Add(b);
            }
            f.Shown+=delegate{act(-1);};
            f.FormClosed+=delegate{cancel.Cancel();};
            f.ShowDialog(owner);
        }
    }
}
