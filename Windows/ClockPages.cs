using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using CancellationToken = System.Threading.CancellationToken;

internal sealed partial class ClockPanel
{
    PictureBox preview,pcPreview;
    Label previewNote,lightLabel,clockTime,forecast;
    readonly Button[] faces=new Button[5],themes=new Button[4];
    int face,palette;
    CheckBox seconds,weather;
    TrackBar light;
    ComboBox rotate,city;
    TextBox latitude,longitude;
    Button fetch;
    void BuildFaces()
    {
        var p=pages[1];
        preview=Put(p,new PictureBox{BackColor=Ink},22,23,240,240);
        previewNote=Txt(p,"",22,271,243,36,15,true);
        seconds=Put(p,new CheckBox{Text=UiLang.T("Показувати секунди")},22,309,240,28);
        seconds.CheckedChanged+=Changed;
        Txt(p,UiLang.T("Циферблат"),285,16,286,25,15,true);
        for(int i=0;i<5;i++){
            int n=i;
            faces[i]=Btn(p,ClockPreview.Faces[i],285+i%3*98,47+i/3*40,92,35,delegate{face=n;Changed(null,null);});
        }
        Txt(p,UiLang.T("Кольори"),285,128,286,25,15,true);
        for(int i=0;i<4;i++){
            int n=i;
            var b=themes[i]=Btn(p,ClockPreview.Themes[i],285+i%2*147,160+i/2*43,141,38,delegate{palette=n;Changed(null,null);});
            var c=ClockPreview.Colors[i];
            b.BackColor=ClockPreview.Hex(c[0]);b.ForeColor=ClockPreview.Hex(c[4]);
            b.FlatAppearance.BorderColor=ClockPreview.Hex(c[4]);
        }
        Txt(p,UiLang.T("Зміна циферблатів"),285,253,287,27,15,true);
        rotate=SelectBox(p,UiLang.T("Зміна циферблатів"),285,287,287,new[]{UiLang.T("Лише вибраний"),UiLang.T("Кожні 10 секунд"),UiLang.T("Кожні 15 секунд"),UiLang.T("Кожні 30 секунд"),UiLang.T("Щохвилини"),UiLang.T("Кожні 5 хвилин")});
        rotate.SelectedIndexChanged+=Changed;
        lightLabel=Txt(p,"",20,342,245,25,14,true);
        light=Put(p,new TrackBar {AccessibleName=UiLang.T("Яскравість"),TickStyle=TickStyle.None,
            AutoSize=false,Minimum=5,Maximum=100,SmallChange=1,LargeChange=5,BackColor=Color.White},14,373,255,34);
        light.ValueChanged+=Changed;
        Btn(p,UiLang.T("Зберегти й показати"),285,357,287,45,SaveStyle,true);
    }
    static string[] Cities {get{return CitiesText.Current;}}
    static readonly UiLang.Names CitiesText=new UiLang.Names(new[]{"Хмельницький","Київ","Львів","Вінниця","Дніпро","Житомир","Запоріжжя","Івано-Франківськ","Кам’янець-Подільський",
        "Луцьк","Миколаїв","Одеса","Полтава","Рівне","Тернопіль","Ужгород","Харків","Чернівці","Власні координати"});
    static readonly double[,] Coords={
        {49.42298,26.98713},{50.4501,30.5234},{49.8397,24.0297},{49.2331,28.4682},{48.4647,35.0462},
        {50.2547,28.6587},{47.8393,35.1396},{48.9226,24.7111},{48.6833,26.5833},{50.7472,25.3254},
        {46.975,31.9946},{46.4825,30.7233},{49.5883,34.5514},{50.6199,26.2516},{49.5535,25.5948},
        {48.6208,22.2879},{49.9935,36.2304},{48.2915,25.9403}
    };
    void BuildWeather()
    {
        var p=pages[2];
        clockTime=Txt(p,"",22,16,305,66,17,true);
        Btn(p,UiLang.T("Синхронізувати з ПК"),334,24,239,42,delegate {
            Run(UiLang.T("Синхронізую…"),t=>{api.Sync(device,t);return api.Read(device,t);},
                d=>{UpdateDial(d);Note(UiLang.T("Час передано. На годиннику діє київський час."));});
        });
        Put(p,new Panel{BackColor=Border},22,93,550,1);
        weather=Put(p,new CheckBox{Text=UiLang.T("Отримувати прогноз погоди"),Font=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel)},22,104,550,32);
        weather.CheckedChanged+=Changed;
        Txt(p,UiLang.T("Місто"),22,144,234,26,14,true);
        Txt(p,UiLang.T("Широта"),278,144,131,26,14,true);
        Txt(p,UiLang.T("Довгота"),430,144,132,26,14,true);
        city=SelectBox(p,UiLang.T("Місто"),22,177,242,Cities);
        latitude=Input(p,UiLang.T("Широта"),278,177,138,14);
        longitude=Input(p,UiLang.T("Довгота"),430,177,143,14);
        latitude.TextChanged+=Changed;longitude.TextChanged+=Changed;
        city.SelectedIndexChanged+=delegate {
            if(syncing)return;
            int i=city.SelectedIndex;
            if(i>=0 && i<Cities.Length-1){
                syncing=true;
                latitude.Text=Coords[i,0].ToString(Inv); longitude.Text=Coords[i,1].ToString(Inv);syncing=false;
            }
            Changed(null,null);
        };
        forecast=Txt(p,"",22,222,550,42,15,true);
        Txt(p,UiLang.T("Якщо годинник без інтернету, прогноз можна передати з ПК. Для цього ПК надішле збережені координати в Open-Meteo."),22,272,550,60);
        fetch=Btn(p,UiLang.T("Прогноз із ПК"),22,357,242,45,RefreshForecast);
        Btn(p,UiLang.T("Зберегти й показати"),278,357,295,45,SaveStyle,true);
    }
    void UpdateDial(ClockApi.Dial d)
    {
        if(dirty){dial=d;Redraw();}else Populate(d);
    }
    void Populate(ClockApi.Dial d)
    {
        dial=d; syncing=true;
        face=d.face;palette=d.palette;
        light.Value=d.brightness;seconds.Checked=d.seconds;weather.Checked=d.enabled;
        rotate.SelectedIndex=Array.IndexOf(ClockApi.Dial.Durations,d.rotation);
        int index=Cities.Length-1;
        for(int i=0;i<Cities.Length-1;i++)
            if(ClockApi.Dial.E5(d.lat)==ClockApi.Dial.E5(Coords[i,0])&&
               ClockApi.Dial.E5(d.lon)==ClockApi.Dial.E5(Coords[i,1])){index=i;break;}
        city.SelectedIndex=index;
        latitude.Text=d.lat.ToString("0.#####",Inv);longitude.Text=d.lon.ToString("0.#####",Inv);
        syncing=dirty=false;Redraw();
    }
    ClockApi.Dial Draft()
    {
        double y,x;
        if(!ClockApi.Dial.Coordinate(latitude.Text,90,out y)||!ClockApi.Dial.Coordinate(longitude.Text,180,out x))
        {
            if(weather.Checked)return null;
            y=dial.lat;x=dial.lon;
        }
        return new ClockApi.Dial{face=face,palette=palette,enabled=weather.Checked,seconds=seconds.Checked,brightness=light.Value,
            lat=y,lon=x,rotation=ClockApi.Dial.Durations[rotate.SelectedIndex]};
    }
    void Changed(object sender,EventArgs e)
    {
        if(syncing||!ready)return;
        dirty=true;Redraw();
        Note(UiLang.T("Збереження застосує зміни циферблата й погоди та призупинить трансляцію."));
    }
    void Redraw()
    {
        if(!ready||dial==null||syncing||closing)return;
        var draft=Draft();
        if(page==1){
            for(int i=0;i<5;i++)Mark(faces[i],i==face);
            for(int i=0;i<4;i++){
                themes[i].FlatAppearance.BorderSize=i==palette?3:0;
                themes[i].Text=(i==palette?"✓   ":"")+ClockPreview.Themes[i];
            }
            lightLabel.Text=UiLang.T("Яскравість   ·   ")+light.Value+" %";
            previewNote.Text=UiLang.T("Ескіз   ·   ")+ClockPreview.Faces[face];
            Picture(preview,draft==null?null:ClockPreview.Render(draft,dial,dial.Now));
            if(draft==null)previewNote.Text=UiLang.T("Уточніть координати");
        } else if(page==2){
            city.Enabled=weather.Checked;
            latitude.Enabled=longitude.Enabled=weather.Checked&&city.SelectedIndex==Cities.Length-1;
            fetch.Enabled=weather.Checked&&dial.enabled&&dial.Same(draft);
            clockTime.Text=dial.time>0?UiLang.T("Київ   ·   ")+dial.Now.ToString("HH:mm:ss",Inv)+"\n"+
                (dial.sync=="ntp"?UiLang.T("Час із мережі"):UiLang.T("Час із пристрою")):UiLang.T("Час не синхронізовано");
            forecast.Text=!weather.Checked?UiLang.T("Погоду вимкнено"):draft==null?UiLang.T("Перевірте широту й довготу."):
                !fetch.Enabled?UiLang.T("Збережіть місто, щоб оновити прогноз."):
                dial.weather?dial.temp+UiLang.T(" °C   ·   відчувається як ")+dial.feels+UiLang.T(" °C   ·   вологість ")+dial.humidity+" %"+
                (dial.stale?UiLang.T("   ·   дані застаріли"):""):
                dial.status=="error"?UiLang.T("Немає прогнозу. Перевірте інтернет або передайте дані з ПК."):UiLang.T("Очікуємо на прогноз.");
        }
    }
    void SaveStyle()
    {
        var draft=Draft();
        if(draft==null){Note(UiLang.T("У розділі «Погода й час» введіть широту від −90 до 90 і довготу від −180 до 180."),true);return;}
        string csv=draft.Csv();
        Run(UiLang.T("Зберігаю циферблат і погоду…"),t=>ClockApi.Dial.Parse(api.Call(device,"style",csv,t)),
            d=>{Populate(d);Note(UiLang.T("Збережено. Виберіть «Джерела», щоб повернути трансляцію."));});
    }
    void RefreshForecast()
    {
        var saved=dial;
        if(!saved.enabled||!saved.Same(Draft()))return;
        Run(UiLang.T("Отримую прогноз Open-Meteo…"),delegate(CancellationToken t){
            string body=ClockApi.Forecast(saved,t);
            return ClockApi.Serial(t,delegate{
                var current=api.Read(device,t);
                if(!current.enabled||!current.Same(saved))throw new InvalidDataException();
                api.Sync(device,t);
                return ClockApi.Dial.Parse(api.Call(device,"forecast",body,t));
            });
        },d=>{UpdateDial(d);Note(UiLang.T("Прогноз надіслано."));},
            UiLang.T("Оновіть дані годинника й перевірте інтернет на ПК."),false);
    }
    ListBox choices;
    readonly List<string> ids=new List<string>();
    Button choose;
    Label sourceStatus;
    void BuildSources()
    {
        var p=pages[3];
        sourceStatus=Txt(p,"",22,12,545,42,18,true);
        choices=Put(p,new ListBox {BorderStyle=BorderStyle.FixedSingle, IntegralHeight=false,
            Font=new Font("Segoe UI",17,FontStyle.Regular,GraphicsUnit.Pixel),
            HorizontalScrollbar=true,ForeColor=Ink,AccessibleName=UiLang.T("Доступні джерела")},22,63,550,177);
        choose=Btn(p,UiLang.T("Показати вибране джерело"),22,255,550,42,delegate{
            if(choices.SelectedIndex>=0)RefreshSources(ids[choices.SelectedIndex]);
        },true);
        choices.SelectedIndexChanged+=delegate{choose.Enabled=choices.SelectedIndex>=0;};
        choose.Enabled=false;
        Btn(p,UiLang.T("Автовибір"),22,310,268,39,delegate{RefreshSources("auto");});
        Btn(p,UiLang.T("Пауза й циферблат"),304,310,268,39,delegate{RefreshSources("pause");});
        Txt(p,UiLang.T("Якщо джерела немає, відкрийте MiniCast на потрібному пристрої та натисніть «Оновити»."),22,355,547,58);
    }
    Live.State listed;
    void RefreshSources(string request)
    {
        string action=request==null?"sources":"select";
        if(request==null){listed=null;choices.Items.Clear();ids.Clear();choose.Enabled=false;sourceStatus.Text="";}
        Run(request==null?UiLang.T("Завантажую список…"):UiLang.T("Змінюю джерело…"),
            t=>Live.ReadState(api.Call(device,action,request??"1",t),true),
            ShowList,UiLang.T("Перевірте підключення й оновіть список джерел."));
    }
    void ShowList(Live.State data)
    {
                listed=data;
                choices.Items.Clear();ids.Clear();
                sourceStatus.Text=(data.mode=="pause"?UiLang.T("Пауза"):data.mode=="auto"?UiLang.T("Автовибір"):UiLang.T("Ручний вибір"))+
                    UiLang.T("   ·   онлайн ")+data.sources.Length.ToString(Inv);
                foreach(var src in data.sources){
                    if(src==null||!Live.ValidId(src.id)||!Live.ValidName(src.name)||ids.Contains(src.id))continue;
                    if(src.kind!="pc"&&src.kind!="android"&&src.kind!="web")continue;
                    ids.Add(src.id);
                    choices.Items.Add((src.id==data.active?"●   ":"○   ")+(src.id==thisPc?UiLang.T("Цей ПК"):src.kind=="pc"?UiLang.T("ПК"):src.kind=="android"?"Android":UiLang.T("Веб"))+
                        "   ·   "+src.name+"   ·   "+src.id.Substring(12));
                    if(src.id==data.active)choices.SelectedIndex=ids.Count-1;
                }
                choose.Enabled=choices.SelectedIndex>=0;
                Note(ids.Count==0?UiLang.T("Немає доступних джерел. Запустіть передачу з ПК або телефона."):
                    UiLang.T("●   Поточне джерело. Автовибір дозволяє іншому пристрою зайняти екран."));
    }
    ComboBox layout,game;
    Button savePc;
    bool pcLoaded;
    void BuildLayouts()
    {
        var p=pages[4];
        pcPreview=Put(p,new PictureBox{BackColor=Ink},22,22,240,240);
        Txt(p,UiLang.T("Ескіз на цьому ПК"),22,269,240,37,15,true);
        Txt(p,UiLang.T("Макет на годиннику"),285,18,280,30,15,true);
        var names=new List<string>{UiLang.T("Як на кожному ПК")};names.AddRange(DeskDesign.Styles);
        layout=SelectBox(p,UiLang.T("Макет"),285,53,287,names.ToArray());
        Txt(p,UiLang.T("Перехід у «Гру» за FPS"),285,96,288,28,15,true);
        game=SelectBox(p,UiLang.T("Перехід у «Гру»"),285,131,287,new[]{UiLang.T("Як на кожному ПК"),UiLang.T("Вимкнено"),UiLang.T("Увімкнено")});
        Txt(p,UiLang.T("Коли гра на передньому плані й доступний FPS, можна перейти до «Гри». Макет, у якому вже є FPS, залишається на екрані."),285,177,287,109);
        Txt(p,UiLang.T("Кольори, показники й розташування зберігаються окремо на кожному ПК."),22,304,550,45);
        Btn(p,UiLang.T("Редактор цього ПК"),22,357,240,45,delegate{ editPc();RedrawPc(); });
        savePc=Btn(p,UiLang.T("Зберегти на годиннику"),285,357,287,45,delegate{ReadPc(true);},true);
        layout.SelectedIndexChanged+=PcChanged;
        game.SelectedIndexChanged+=PcChanged;
        layout.Enabled=game.Enabled=savePc.Enabled=false;
    }
    void PcChanged(object sender,EventArgs e)
    {
        if(syncing||!pcLoaded)return;
        pcDirty=savePc.Enabled=true;RedrawPc();
        Note(UiLang.T("Макет і перехід у «Гру» застосуються для всіх ПК."));
    }
    void RedrawPc()
    {
        if(!ready||!pcLoaded||closing)return;
        var settings=new DeskSelection(layout.SelectedIndex-1,game.SelectedIndex-1);
        var values=sample();
        var book=designs();
        if(book.Custom){
            if(dial!=null)Live.AddWeather(values,dial,DateTime.UtcNow);
            Picture(pcPreview,MixArt.Render(book.Board.Current,values,DateTime.Now));
        }else{
            var active=book.ForDisplay(values.ContainsKey("fps")&&values["fps"]!=null,settings);
            Picture(pcPreview,DashboardArt.Render(active,values,DateTime.Now));
        }
    }
    void ReadPc(bool save)
    {
        if(!save && !pcDirty){
            pcLoaded=layout.Enabled=game.Enabled=savePc.Enabled=false;Picture(pcPreview,null);
        }
        string csv=save?(layout.SelectedIndex-1).ToString(Inv)+","+(game.SelectedIndex-1).ToString(Inv):"get";
        Run(save?UiLang.T("Зберігаю макет…"):UiLang.T("Читаю налаштування…"),
            t=>ClockApi.Pc(api.Call(device,"pc",csv,t)),d=>{
                if(save&&csv!=d.Layout.ToString(Inv)+","+d.Game.ToString(Inv))throw new InvalidDataException();
                syncing=true;
                layout.SelectedIndex=d.Layout+1;
                game.SelectedIndex=d.Game+1;
                pcLoaded=layout.Enabled=game.Enabled=true;
                pcDirty=savePc.Enabled=syncing=false;
                RedrawPc();
                Note(designs().Custom?UiLang.Text("На цьому ПК активний конструктор. Звичайні макети можна повернути в головному вікні.","Builder is active on this PC. Restore standard layouts from the main window."):
                    save?UiLang.T("Збережено. Для показу виберіть ПК в «Джерелах»."):UiLang.T("Вибір діє для всіх ПК із MiniCast Live 0.8 або новішою версією."));
            });
    }
}
