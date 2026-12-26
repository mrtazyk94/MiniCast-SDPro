using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Net;
using System.IO;
using System.Globalization;
using System.Threading.Tasks;
using CancellationToken = System.Threading.CancellationToken;
using CancellationTokenSource = System.Threading.CancellationTokenSource;

internal sealed partial class ClockPanel : Form
{
    static readonly Color Ink=ClockPreview.Hex(0x142D33), Ghost=ClockPreview.Hex(0x536C74),
        Mint=ClockPreview.Hex(0x69F1C2), Sea=ClockPreview.Hex(0x006956), Fog=ClockPreview.Hex(0xEFF4F4),
        Lite=ClockPreview.Hex(0xDAEEE8), Border=ClockPreview.Hex(0xCFDEDE), Red=ClockPreview.Hex(0xA33C23);
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static string[] Tabs {get{return TabsText.Current;}}
    static readonly UiLang.Names TabsText=new UiLang.Names(new[]{"Підключення","Циферблат","Погода й час","Джерела","Показники ПК"});
    readonly ClockApi api;
    readonly Action<ClockApi.Target> connected;
    readonly Action detach;
    readonly Action editPc;
    readonly string thisPc;
    readonly Func<DeskBook> designs;
    readonly Func<Dictionary<string,object>> sample;
    readonly CancellationTokenSource stop=new CancellationTokenSource();
    readonly Timer timer=new Timer { Interval=1000 };
    readonly Button[] menu=new Button[5];
    readonly Panel[] pages=new Panel[5];
    readonly Label badge, title, status;
    readonly Button reload;
    readonly Button language;
    internal Action LanguageChanged;
    readonly Panel nav;
    ClockApi.Target device;
    ClockApi.Dial dial;
    bool busy,closing,syncing,dirty,pcDirty,ready;
    int page=-1;
    string expected;
    readonly string initialHost;
    readonly bool startConnected;
    readonly int startTab;

    static T Put<T>(Control owner,T control,int x,int y,int w,int h) where T:Control
    {
        control.SetBounds(x,y,w,h);
        owner.Controls.Add(control);return control;
    }
    static Label Txt(Control parent,string text,int x,int y,int w,int h,int size=14,bool bold=false)
    {
        return Put(parent,new Label { Text=text, ForeColor=bold?Ink:Ghost, UseMnemonic=false,
            TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel) },x,y,w,h);
    }
    static Button Btn(Control parent,string text,int x,int y,int w,int h,Action click,bool primary=false)
    {
        var b=Put(parent,new Button { Text=text,UseMnemonic=false,ForeColor=primary?Color.White:Sea,
            BackColor=primary?Sea:Lite,Cursor=Cursors.Hand,UseVisualStyleBackColor=false,
            FlatStyle=FlatStyle.Flat,Font=new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel) },x,y,w,h);
        b.FlatAppearance.BorderSize=0;
        if(click!=null)b.Click+=delegate {click();};
        return b;
    }
    static ComboBox SelectBox(Control owner,string name,int x,int y,int w,string[] items)
    {
        var box=Put(owner,new ComboBox { AccessibleName=name,Font=new Font("Segoe UI",16,FontStyle.Regular,GraphicsUnit.Pixel),
            DropDownStyle=ComboBoxStyle.DropDownList,IntegralHeight=false, DropDownHeight=300,
            DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=24 },x,y,w,30);
        box.DrawItem+=delegate(object sender,DrawItemEventArgs e){
            if(e.Index<0 || e.Index>=box.Items.Count)return;
            bool selected=(e.State&DrawItemState.Selected)!=0;
            using(var bg=new SolidBrush(selected?Sea:Color.White))e.Graphics.FillRectangle(bg,e.Bounds);
            TextRenderer.DrawText(e.Graphics,box.Items[e.Index].ToString(),box.Font,
                new Rectangle(e.Bounds.X+4,e.Bounds.Y,e.Bounds.Width-5,e.Bounds.Height),
                selected?Color.White:(box.Enabled?Ink:Ghost),TextFormatFlags.VerticalCenter|TextFormatFlags.Left|
                TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
        };
        box.Items.AddRange(items);if(items.Length>0)box.SelectedIndex=0;return box;
    }
    static TextBox Input(Control owner,string name,int x,int y,int w,int limit)
    {
        return Put(owner,new TextBox {AccessibleName=name, MaxLength=limit, Font=new Font("Segoe UI",16,FontStyle.Regular,GraphicsUnit.Pixel)},x,y,w,30);
    }
    static void Mark(Button button,bool selected)
    {
        button.BackColor=selected?Sea:Fog;
        button.ForeColor=selected?Color.White:Ink;
    }

    internal ClockPanel(ClockApi api,string host,string unit,bool known,int tab,string source,
                        Action<ClockApi.Target> onConnected,Action onDetach,
                        Func<DeskBook> getBook,Func<Dictionary<string,object>> getSample,Action edit)
    {
        this.api=api;expected=unit; initialHost=host; startConnected=known; startTab=tab;
        thisPc=source; connected=onConnected; detach=onDetach;
        designs=getBook; sample=getSample; editPc=edit;
        Text=UiLang.T("MiniCast Live 0.11.0    •    Панель годинника");
        StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedSingle;ShowInTaskbar=MaximizeBox=false;
        BackColor=Fog;ForeColor=Ink;
        Font=new Font("Segoe UI",14,FontStyle.Regular,GraphicsUnit.Pixel);
        AutoScaleMode=AutoScaleMode.None;AutoScroll=true;
        ClientSize=new Size(826,566);
        nav=Put(this,new Panel { BackColor=Ink },0,0,192,566);
        var brand=Txt(nav,"MiniCast",20,16,145,34,25,true);brand.ForeColor=Color.White;
        var sub=Txt(nav,UiLang.T("ПАНЕЛЬ ГОДИННИКА"),22,49,166,24,12,true);sub.ForeColor=Mint;
        for(int i=0;i<5;i++){
            int index=i;
            pages[i]=Put(this,new Panel { BackColor=Color.White, Visible=false },212,70,594,424);
            var b=menu[i]=Btn(nav,Tabs[i],11,94+i*52,170,44,delegate { Navigate(index); });
            b.TextAlign=ContentAlignment.MiddleLeft; b.Padding=new Padding(12,0,0,0);
            b.FlatAppearance.MouseOverBackColor=ClockPreview.Hex(0x32645C);
        }
        badge=Txt(nav,"",21,354,165,91,14,true);badge.ForeColor=Mint;
        language=Btn(nav,"",13,456,166,39,null);
        language.BackColor=ClockPreview.Hex(0x295054);language.ForeColor=Mint;
        UiLang.Selector(language,ApplyLanguage,true);
        var done=Btn(nav,UiLang.T("До MiniCast Live"),13,506,166,40,Close);
        done.BackColor=ClockPreview.Hex(0x295054);done.ForeColor=Color.White;
        title=Txt(this,"",214,10,418,50,25,true);
        reload=Btn(this,UiLang.T("Оновити"),680,19,126,34,Reload);
        status=Txt(this,"",215,499,588,59);
        BuildConnection();BuildFaces();BuildWeather();BuildSources();BuildLayouts();
        timer.Tick+=delegate {
            if(page==1 || page==2) Redraw();
            if(page==4 && ready && !busy) RedrawPc();
        };
        Setup(0);Navigate(0);
        Shown+=delegate {
            timer.Start();
            if(startConnected) Connect(initialHost,expected,startTab);
        };
        FormClosing+=delegate(object sender,FormClosingEventArgs e){
            if(e.CloseReason==CloseReason.UserClosing && (dirty || pcDirty) &&
               !Confirm(UiLang.T("Закрити панель без збереження змін?"))) {e.Cancel=true;return;}
            closing=true; timer.Stop(); stop.Cancel(); ClearPassword();
        };
    }
    void ApplyLanguage()
    {
        // Preserve draft values and the wizard step, including masked credentials.
        if(closing)return;
        syncing=true;
        try {UiLang.UpdateLabels(this);}
        finally {syncing=false;}
        UiLang.SelectorLabel(language,true);
        title.Text=Tabs[page];
        EnabledPages();
        if(step==3 && device!=null)
            linkState.Text=UiLang.T("Підключено   ·   ")+device.Unit+"\n"+device.Host;
        if(page==1||page==2)Redraw();
        if(page==3 && listed!=null){
            int selected=choices.SelectedIndex;
            ShowList(listed);
            if(selected>=0 && selected<choices.Items.Count)choices.SelectedIndex=selected;
        }
        if(page==4 && ready)RedrawPc();
        if(LanguageChanged!=null)LanguageChanged();
    }
    bool Confirm(string message)
    {
        return MessageBox.Show(this,message,"MiniCast",MessageBoxButtons.YesNo,MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2)==DialogResult.Yes;
    }
    void Note(string text,bool error=false){status.Text=text;status.ForeColor=error?Red:Sea;}
    void EnabledPages()
    {
        nav.Enabled=!busy;
        reload.Enabled=!busy;
        reload.Visible=ready && page!=0;
        for(int i=0;i<5;i++) {
            menu[i].BackColor=i==page?Sea:Ink;
            menu[i].ForeColor=i==page?Color.White:ClockPreview.Hex(ready ? 0xCCE0E1 : 0xA0BEBF);
            pages[i].Enabled=!busy;
        }
        badge.Text=device==null ? UiLang.T("Очікуємо з’єднання") : (device.Direct?UiLang.T("Прямий Wi-Fi"):UiLang.T("У мережі"))+
            "\n"+device.Host+"\n"+device.Unit;
        badge.ForeColor=device==null?ClockPreview.Hex(0xBCCECE):Mint;
    }
    void Navigate(int index)
    {
        if(index!=0&&!ready){
            Note(UiLang.T("Для розділу «")+Tabs[index]+UiLang.T("» спершу під’єднайте годинник. Якщо він уже в мережі, натисніть «Знайти»."));
            return;
        }
        if(page==0 && index!=0)ClearPassword();
        page=index;
        for(int i=0;i<5;i++)pages[i].Visible=i==page;
        title.Text=Tabs[index];
        EnabledPages();
        Note(index==0?UiLang.T("Працюйте в довіреній мережі. Усі пристрої в ній можуть керувати екраном."):
             index==3?UiLang.T("Виберіть пристрій. Автовибір дозволяє іншому джерелу зайняти екран."):
             index==4?UiLang.T("Макет і режим «Гра» діють для всіх ПК з MiniCast Live 0.8 або новішою версією."):
             UiLang.T("Після збереження годинник покаже циферблат. Повернути трансляцію можна в «Джерелах»."));
        if(index==1||index==2)Redraw();
        if(index==3)RefreshSources(null);
        if(index==4 && !pcDirty)ReadPc(false);
    }
    void Reload()
    {
        if(page==3){RefreshSources(null);return;}
        if(page==4){
            if(!pcDirty || Confirm(UiLang.T("Замінити зміни макета налаштуваннями з годинника?")))ReadPc(false);
            return;
        }
        if(!dirty || Confirm(UiLang.T("Завантажити налаштування з годинника й скасувати правки циферблата та погоди?")))
            Run(UiLang.T("Оновлюю дані…"),t=>api.Read(device,t),d=>{Populate(d);Note(UiLang.T("Дані оновлено."));});
    }
    async void Run<T>(string message,Func<CancellationToken,T> work,Action<T> apply,string failure=null,
                      bool serial=true,Action failed=null)
    {
        if(busy||closing)return;
        busy=true;EnabledPages(); Note(message);
        var t=stop.Token;
        try {
            T result=await Task.Run(delegate {return serial?ClockApi.Serial(t,()=>work(t)):work(t);});
            if(closing || IsDisposed)return;
            busy=false;
            apply(result);
        }
        catch(Exception err){
            if(closing || IsDisposed)return;
            busy=false;
            if(failed!=null)failed();
            Note(err is NotSupportedException?UiLang.T("Для цієї панелі потрібна MiniCast 0.3.2 або 0.4.0."):
                failure??(err is InvalidDataException?UiLang.T("Дані годинника не збігаються. Перевірте адресу та мережу."):
                UiLang.T("Команду не підтверджено. Перевірте Wi-Fi та IP у розділі «Підключення».")),true);
        }
        finally { if(!closing&&!IsDisposed)EnabledPages(); }
    }
    static void Picture(PictureBox box,Image next)
    {
        var old=box.Image;box.Image=next;if(old!=null)old.Dispose();
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing && !IsDisposed){
            closing=true;timer.Dispose();stop.Cancel();stop.Dispose();
            if(preview!=null) Picture(preview,null);
            if(pcPreview!=null)Picture(pcPreview,null);
        }
        base.Dispose(disposing);
    }

    internal void ConnectedInBackground(string host,string unit)
    {
        if(!closing && !busy && !ready && page==0 && Visible && !joining && expected==unit)
            Connect(host,unit,host==ClockApi.Ap?0:1);
    }

    readonly Panel[] stages=new Panel[4];
    readonly Button[] steps=new Button[3];
    TextBox password;
    ComboBox address,ssid;
    Label linkState,apLabel;
    CheckBox checkedName;
    bool joining;
    int step;
    void BuildConnection()
    {
        var parent=pages[0];
        string[] names={UiLang.T("1   Wi-Fi годинника"),UiLang.T("2   Вибір мережі"),UiLang.T("3   Повернення")};
        for(int i=0;i<3;i++){
            int index=i;
            steps[i]=Btn(parent,names[i],17+188*i,15,182,36,delegate {
                if(index==0){Setup(0);return;}
                if(index==1){if(device!=null && device.Direct)Setup(1);else Connect(ClockApi.Ap,expected,0);return;}
                Setup(2);
            });
        }
        for(int i=0;i<4;i++)stages[i]=Put(parent,new Panel { BackColor=Color.White },0,61,594,363);
        var p=stages[0];
        Txt(p,UiLang.T("Спершу під’єднайте ПК до годинника"),22,0,548,37,20,true);
        Txt(p,UiLang.T("Увімкніть годинник. Якщо збережена мережа недоступна, за 25 секунд з’являться назва MiniCast та пароль із восьми цифр. Виберіть цю мережу у Windows. Залиште з’єднання навіть без інтернету."),22,38,547,74,15);
        Btn(p,UiLang.T("Wi-Fi у Windows"),22,122,192,40,OpenWifi);
        Btn(p,UiLang.T("Перевірити пряме з’єднання"),224,122,348,40,delegate {Connect(ClockApi.Ap,expected,0);},true);
        Put(p,new Panel {BackColor=Border},22,183,550,1);
        Txt(p,UiLang.T("Годинник уже в мережі роутера?"),22,193,550,32,17,true);
        Txt(p,UiLang.T("Введіть IP з дисплея або знайдіть пристрій у мережі."),22,227,548,30);
        AddressControls(p,269);

        p=stages[1];
        apLabel=Txt(p,"",22,0,341,37,18,true);
        Btn(p,UiLang.T("Показати дані Wi-Fi"),373,0,198,36,delegate{
            Run(UiLang.T("Запитую дані Wi-Fi…"),t=>api.Call(device,"home","1",t),
                s=>Note(UiLang.T("На годиннику назва і пароль його точки Wi-Fi. Трансляцію призупинено.")));
        });
        Txt(p,UiLang.T("Виберіть Wi-Fi 2,4 ГГц із WPA2 або введіть назву вручну."),22,37,550,28);
        Txt(p,UiLang.T("Назва мережі"),22,74,290,24,14,true);
        ssid=Put(p,new ComboBox{AccessibleName=UiLang.T("Назва мережі"),MaxLength=32,DropDownStyle=ComboBoxStyle.DropDown,
            Font=new Font("Segoe UI",16,FontStyle.Regular,GraphicsUnit.Pixel)},22,102,349,30);
        Btn(p,UiLang.T("Знайти мережі"),381,98,190,36,Scan);
        Txt(p,UiLang.T("Пароль мережі"),22,145,392,24,14,true);
        password=Input(p,UiLang.T("Пароль мережі"),22,173,549,63);
        password.UseSystemPasswordChar=true;
        checkedName=Put(p,new CheckBox{Text=UiLang.T("Назва MiniCast збігається з назвою на дисплеї годинника")},22,215,552,30);
        Txt(p,UiLang.T("Пароль буде передано напряму годиннику. MiniCast Live не зберігає його на ПК."),22,249,550,45);
        Btn(p,UiLang.T("Назад"),22,301,155,40,delegate{Setup(0);});
        Btn(p,UiLang.T("Підключити годинник"),187,301,384,40,Join,true);

        p=stages[2];
        Txt(p,UiLang.T("Поверніть ПК до мережі роутера"),22,1,545,40,20,true);
        Txt(p,UiLang.T("Відкрийте Wi-Fi Windows і виберіть ту саму мережу, що й на годиннику. Зачекайте до 25 секунд. Натисніть «Знайти» або введіть новий IP з дисплея."),22,44,546,76,15);
        Btn(p,UiLang.T("Wi-Fi у Windows"),22,130,549,39,OpenWifi);
        Txt(p,UiLang.T("IP годинника в новій мережі"),22,181,540,30,15,true);
        AddressControls(p,216);
        Btn(p,UiLang.T("Знову бачу точку MiniCast"),22,292,549,38,delegate {Setup(0);});

        p=stages[3];
        linkState=Txt(p,"",22,0,548,55,18,true);
        Txt(p,UiLang.T("Панель працює через локальну мережу. Назву й адресу можна переглянути на дисплеї, це поставить трансляцію на паузу."),22,58,542,55,15);
        Btn(p,UiLang.T("Показати адресу на дисплеї"),22,126,550,40,delegate {
            Run(UiLang.T("Запитую адресу…"),t=>api.Call(device,"home","1",t),s=>Note(UiLang.T("На дисплеї адреса. Для відновлення трансляції виберіть джерело.")));
        });
        Txt(p,UiLang.T("Інший роутер або інший годинник"),22,197,545,35,17,true);
        Txt(p,UiLang.T("Для зміни мережі годинник створить власну точку Wi-Fi. Щоб під’єднатися до іншого пристрою, виберіть його в мережі."),22,233,540,54);
        Btn(p,UiLang.T("Інший пристрій"),22,300,198,40,delegate {Setup(0);});
        Btn(p,UiLang.T("Змінити Wi-Fi годинника"),232,300,340,40,SwitchWifi,true);
    }
    readonly ComboBox[] addresses=new ComboBox[2];
    void AddressControls(Control p,int y)
    {
        var box=Put(p,new ComboBox { AccessibleName=UiLang.T("IP годинника"),MaxLength=15,
            Font=new Font("Segoe UI",16,FontStyle.Regular,GraphicsUnit.Pixel),DropDownStyle=ComboBoxStyle.DropDown },22,y+6,212,28);
        addresses[p==stages[0]?0:1]=box;
        if(p==stages[0]&&Live.PrivateAddress(initialHost)&&initialHost!=ClockApi.Ap)box.Text=initialHost;
        Btn(p,UiLang.T("Знайти"),244,y,117,39,Search);
        Btn(p,UiLang.T("Під’єднати"),371,y,201,39,delegate{
            string host=box.Text.Trim();
            if(!Live.PrivateAddress(host)){Note(UiLang.T("Вкажіть локальну IPv4-адресу без http та порту."),true);return;}
            Connect(host,expected,host==ClockApi.Ap?0:1);
        },true);
    }
    void ClearPassword()
    {
        if(password==null)return;
        password.Clear();password.ClearUndo();checkedName.Checked=false;
    }
    void Setup(int index)
    {
        if(index!=1)ClearPassword();
        step=index;
        joining=index==2;
        address=addresses[index==2?1:0];
        for(int i=0;i<steps.Length;i++){
            Mark(steps[i],i==index);
            steps[i].Visible=index!=3;
        }
        for(int i=0;i<stages.Length;i++)stages[i].Visible=index==i;
        if(index==3){
            linkState.Text=UiLang.T("Підключено   ·   ")+device.Unit+"\n"+device.Host;
            steps[0].Visible=true;steps[0].Text=UiLang.T("Інше підключення");
        }else steps[0].Text=UiLang.T("1   Wi-Fi годинника");
        if(index==1)apLabel.Text=device.Unit+"   ·   "+ClockApi.Ap;
    }
    void OpenWifi()
    {
        try{
            using(System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                "ms-settings:network-wifi"){UseShellExecute=true})){}
        }catch(Exception){Note(UiLang.T("Відкрийте мережі Wi-Fi через значок мережі на панелі завдань Windows."),true);}
    }
    sealed class Snapshot {
        internal ClockApi.Target Target; internal ClockApi.Dial Data;
    }
    void Connect(string host,string unit,int next)
    {
        Run(UiLang.T("Перевіряю пристрій…"),delegate(CancellationToken t){
            var target=api.Connect(host,null,t);
            return new Snapshot {Target=target,Data=api.Read(target,t)};
        },s=>{
            if(unit!=null && s.Target.Unit!=unit && !Confirm(UiLang.T("Знайдено інший годинник ")+s.Target.Unit+
                UiLang.T(". Перейти до нього для цього сеансу?")))return;
            if((dirty||pcDirty) && !Confirm(UiLang.T("Завантажити дані з годинника? Незбережені зміни в панелі буде скасовано.")))return;
            ClearPassword(); ssid.Text="";ssid.Items.Clear();
            device=s.Target; expected=device.Unit; ready=true;pcDirty=false;
            Populate(s.Data);
            connected(device);
            Setup(device.Direct?1:3);
            Navigate(device.Direct?0:next);
            if(device.Direct)Scan();
        },host==ClockApi.Ap?UiLang.T("Під’єднайте ПК до Wi-Fi MiniCast і повторіть перевірку. Потрібен шлюз 192.168.4.1."):
          UiLang.T("Годинник не відповів. Перевірте IP та під’єднайте пристрої до однієї мережі Wi-Fi."));
    }
    void Search()
    {
        var box=address;
        string unit=expected;
        Run(UiLang.T("Шукаю MiniCast у локальній мережі…"),delegate(CancellationToken t){
            var candidates=joining && unit!=null ? LocalPair.Discover(unit,t) : LocalPair.FindCandidates(t);
            var found=new List<ClockApi.Target>();
            foreach(var item in candidates){
                t.ThrowIfCancellationRequested();
                try{found.Add(api.Connect(item.Host,joining?unit:null,t));}
                catch(Exception){t.ThrowIfCancellationRequested();}
                if(found.Count>=8)break;
            }
            return found;
        },found=>{
            box.Items.Clear();
            foreach(var item in found)box.Items.Add(item.Host);
            if(found.Count==0){Note(UiLang.T("Збігів немає. Перевірте Wi-Fi або введіть IP годинника вручну."),true);return;}
            box.SelectedIndex=0;
            if(found.Count==1 && unit!=null && unit==found[0].Unit){Connect(found[0].Host,unit,1);return;}
            if(found.Count==1){Note(UiLang.T("Знайдено ")+found[0].Unit+UiLang.T(". Звірте назву й натисніть «Під’єднати»."));return;}
            Note(UiLang.T("Виберіть потрібний IP у списку й натисніть «Під’єднати»."));box.Focus();box.DroppedDown=true;
        },null,false);
    }
    void Scan()
    {
        if(device==null || !device.Direct)return;
        string selected=ssid.Text;
        Run(UiLang.T("Шукаю мережі 2,4 ГГц поблизу годинника…"),
            t=>ClockApi.Decode<ClockApi.Networks>(api.Call(device,"networks","1",t)),n=>{
                ssid.Items.Clear();
                foreach(var row in n.networks) if(row!=null&&ClockApi.SafeText(row.ssid,1,32)&&!ssid.Items.Contains(row.ssid))
                    ssid.Items.Add(row.ssid);
                ssid.Text=selected;
                Note(ssid.Items.Count>0?UiLang.T("Виберіть мережу зі списку або введіть її назву."):UiLang.T("Список порожній. Назву можна ввести вручну."));
            },UiLang.T("Мережі знайти не вдалося. Введіть назву вручну або повторіть пошук."));
    }
    void Join()
    {
        if(device==null || !device.Direct || !checkedName.Checked){
            Note(UiLang.T("Звірте назву MiniCast на дисплеї та поставте позначку підтвердження."),true);return;
        }
        if(!ClockApi.SafeText(ssid.Text,1,32) || !ClockApi.SafeText(password.Text,8,63)){
            Note(UiLang.T("Назва Wi-Fi має займати від 1 до 32 байтів, пароль від 8 до 63 байтів UTF-8."),true);return;
        }
        byte[] secret=ClockApi.Credentials(ssid.Text,password.Text);
        ClearPassword();
        var target=device;
        detach();
        Run(UiLang.T("Передаю дані годиннику…"),delegate(CancellationToken t){
            try{return ClockApi.Serial(t,delegate{api.Join(target,secret,t);return true;});}
            finally { Array.Clear(secret,0,secret.Length); }
        },ok=>Offline(2,UiLang.T("Команду прийнято. З’єднання ще перевіряється. Поверніться до вашого Wi-Fi.")),
            UiLang.T("Відповідь не отримано. Якщо на екрані видно IP, перейдіть до кроку 3. Інакше повторіть підключення."),false,
            delegate{Offline(0,"");});
    }
    void Offline(int index,string text)
    {
        device=null;ready=false;dirty=pcDirty=false; Setup(index);Navigate(0);Note(text);
    }
    void SwitchWifi()
    {
        if(device==null||device.Direct)return;
        if(!Confirm(UiLang.T("Перевести годинник у режим налаштування? Трансляцію буде перервано. ") +
            UiLang.T("Старе підключення на ПК залишиться до ручного вибору Wi-Fi MiniCast.")))return;
        detach();
        Run(UiLang.T("Вмикаю точку доступу годинника…"),t=>api.Call(device,"direct","1",t),
            s=>Offline(0,UiLang.T("На дисплеї з’являться назва мережі MiniCast і пароль.")),
            UiLang.T("Перевірте дисплей. Якщо з’явилися дані точки доступу, перейдіть до кроку 1."),
            true,delegate{Offline(0,"");});
    }

}
