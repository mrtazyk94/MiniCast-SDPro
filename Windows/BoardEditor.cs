using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// Desktop mixed-screen designer. The caller only receives a snapshot after Save.
// All geometry and collision tests use the 4x4 logical grid, independent of DPI.
internal sealed class BoardEditor : Form
{
    static string T(string uk,string en){return UiLang.Text(uk,en);}
    static Color Rgb(int c){return Color.FromArgb(c|unchecked((int)0xff000000));}
    static readonly Color Paper=Rgb(0xeff4f5), Ink=Rgb(0x112d34), Muted=Rgb(0x4a626a),
        Green=Rgb(0x006c58), Mint=Rgb(0xdff5ed), Line=Rgb(0xd6e3e6), White=Color.White,
        Red=Rgb(0xa43128), Coral=Rgb(0xff7662), Accent=Rgb(0x71ffd7);
    static readonly int[] Swatches={0x6beccc,0xffbf68,0x65beff,0xcb9aff,0xff7ba8,0xffffff,0x183450};
    static readonly string[] Suggestions={"time","weather","fps","cpuTemp","gpuTemp","ram","cpu","gpu",
        "date","humidity","ssdTemp","wind","battery","weekday","sunrise","sunset"};
    readonly Func<Dictionary<string,object>> sample;
    readonly Action<MixBoard> save;
    readonly ToolTip tips=new ToolTip {InitialDelay=350,ReshowDelay=100};
    readonly Timer refresh=new Timer{Interval=1000};
    readonly CheckBox enable=new CheckBox();
    readonly PictureBox canvas=new PictureBox();
    readonly ComboBox metric=new ComboBox();
    readonly Button[] tabs=new Button[3],styles=new Button[3],adjust=new Button[8];
    readonly Label[] digits=new Label[4];
    readonly ContextMenuStrip presets=new ContextMenuStrip();
    Label note,heading,description;
    Button undoButton,redoButton,commit,add,remove,tint,bg,example,real;
    MixBoard draft;
    MixPage Page {get{return draft.Current;}}
    MixTile Tile {get{return Page.Tiles[index];}}
    int index;
    bool syncing,accepted,demo;
    readonly List<Snapshot> undo=new List<Snapshot>(),redo=new List<Snapshot>();
    sealed class Snapshot
    {
        internal MixBoard Board;
        internal int Index;
    }
    Snapshot CaptureDraft(){return new Snapshot{Board=draft.Copy(),Index=index};}
    void Remember(){
        if(undo.Count==60)undo.RemoveAt(0);
        undo.Add(CaptureDraft());
        redo.Clear();
    }
    void History(bool forward){
        var from=forward?redo:undo;
        var to=forward?undo:redo;
        if(from.Count==0)return;
        CancelGesture();
        to.Add(CaptureDraft());
        var last=from[from.Count-1];
        from.RemoveAt(from.Count-1);
        draft=last.Board;
        Sync(last.Index);
    }

    static TControl Put<TControl>(Control host,TControl control,int x,int y,int w,int h) where TControl:Control {
        control.SetBounds(x,y,w,h);
        host.Controls.Add(control);
        return control;
    }
    static Font Face(int size,bool bold){
        return new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
    }
    static Label LabelAt(Control host,string text,int x,int y,int w,int h,int size=14,bool bold=false){
        return Put(host,new Label{Text=text,Font=Face(size,bold),ForeColor=bold?Ink:Muted,
            UseMnemonic=false,TextAlign=ContentAlignment.MiddleLeft},x,y,w,h);
    }
    static Button Btn(Control host,string text,int x,int y,int w,int h,Color fill,Color fg,Action click){
        var b=Put(host,new Button{Text=text,UseMnemonic=false,Font=Face(14,true),FlatStyle=FlatStyle.Flat,
            Cursor=Cursors.Hand,UseVisualStyleBackColor=false,BackColor=fill,ForeColor=fg},x,y,w,h);
        b.FlatAppearance.BorderSize=0;
        b.Click+=delegate{click();};
        return b;
    }
    static void Selected(Button b,bool active,Color normal){
        b.BackColor=active?Green:normal;
        b.ForeColor=active?White:Ink;
    }
    void Tab(Control parent,int n){
        var tab=tabs[n]=Btn(parent,T("Екран ","Screen ")+(n+1),245+n*128,16,120,40,White,Ink,delegate{
            if(n==draft.Active)return;
            Remember();draft.Active=n;Sync(0);
        });
        tab.Padding=new Padding(26,0,0,0);
        tab.Paint+=delegate(object s,PaintEventArgs e){
            using(var brush=new SolidBrush(tab.ForeColor))
                foreach(var t in draft.Pages[n].Tiles)e.Graphics.FillRectangle(brush,10+t.X*6,9+t.Y*6,t.W*6-2,t.H*6-2);
        };
        tips.SetToolTip(tab,T("Після збереження активним буде цей екран.","Saving will make this the active screen."));
    }
    void PreviewPanel(Control host){
        var p=Put(host,new Panel{BackColor=White},20,72,388,480);
        LabelAt(p,T("Перегляд","Preview"),17,10,160,35,18,true);
        real=Btn(p,T("Дані ПК","Live"),193,11,87,32,Paper,Ink,delegate{Demo(false);});
        example=Btn(p,T("Приклад","Sample"),284,11,88,32,Paper,Ink,delegate{Demo(true);});
        tips.SetToolTip(example,T("Умовні дані лише в редакторі. На годинник вони не передаються.",
            "Sample values are only shown here and are never sent to the clock."));
        Put(p,canvas,18,56,352,352);
        canvas.AccessibleName=T("Конструктор 4 × 4. Перетягніть блок або змініть розмір за нижній кут.",
            "4 × 4 designer. Drag a tile or resize from its lower right corner.");
        canvas.BackColor=Ink;
        canvas.SizeMode=PictureBoxSizeMode.StretchImage;
        canvas.Paint+=Overlay;
        canvas.MouseDown+=StartGesture;
        canvas.MouseMove+=MoveGesture;
        canvas.MouseUp+=EndGesture;
        canvas.MouseCaptureChanged+=delegate {if(!canvas.Capture)CancelGesture();};
        canvas.MouseLeave+=delegate{if(!dragging){hover=-1;canvas.Invalidate();}};
        note=LabelAt(p,"",16,415,358,57);
    }
    void EditorPanel(Control host){
        var p=Put(host,new Panel{BackColor=White},424,72,458,338);
        heading=LabelAt(p,"",15,10,128,36,17,true);
        for(int i=0;i<2;i++){
            int delta=i==0?-1:1;
            var arrow=Btn(p,delta<0?"‹":"›",147+i*34,12,31,32,Paper,Ink,
                delegate{Sync((index+Page.Tiles.Length+delta)%Page.Tiles.Length);});
            arrow.Font=Face(18,true);
            arrow.AccessibleName=delta<0?T("Попередній блок","Previous tile"):T("Наступний блок","Next tile");
            tips.SetToolTip(arrow,arrow.AccessibleName);
        }
        add=Btn(p,"",222,12,116,32,Mint,Green,Add);
        remove=Btn(p,T("Видалити","Remove"),345,12,96,32,Rgb(0xffeeeb),Red,Delete);
        tips.SetToolTip(remove,T("Видалити вибраний блок","Remove selected tile"));
        LabelAt(p,T("Показник","Metric"),15,59,98,32,14,true);
        Put(p,metric,121,59,320,33);
        metric.DropDownStyle=ComboBoxStyle.DropDownList;
        metric.FlatStyle=FlatStyle.Flat;metric.BackColor=Paper;
        metric.Font=Face(16,false);metric.ForeColor=Ink;
        metric.IntegralHeight=false;metric.DropDownHeight=290;
        metric.AccessibleName=T("Показник вибраного блока","Selected tile metric");
        metric.DrawMode=DrawMode.OwnerDrawFixed;metric.ItemHeight=26;
        metric.Items.AddRange(MixBoard.Titles);
        metric.DrawItem+=delegate(object sender,DrawItemEventArgs e){
            if(e.Index<0)return;
            bool hot=(e.State&DrawItemState.Selected)!=0;
            using(var brush=new SolidBrush(hot?Mint:Paper))e.Graphics.FillRectangle(brush,e.Bounds);
            var area=e.Bounds;area.Inflate(-4,0);
            TextRenderer.DrawText(e.Graphics,metric.Items[e.Index].ToString(),metric.Font,area,Ink,
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        };
        metric.SelectedIndexChanged+=delegate{
            if(syncing || metric.SelectedIndex<0)return;
            string key=MixBoard.Keys[metric.SelectedIndex];
            if(key==Tile.Key)return;
            Remember();Tile.Key=key;Sync(index);
        };
        LabelAt(p,T("Стиль","Style"),15,102,98,32,14,true);
        string[] names={T("Картка","Card"),T("Без тла","Plain"),T("Заливка","Solid")};
        for(int i=0;i<3;i++){
            int n=i;
            styles[i]=Btn(p,names[i],121+i*108,102,104,33,Paper,Ink,delegate{
                if(n==Tile.Style)return;
                Remember();Tile.Style=n;Sync(index);
            });
        }
        LabelAt(p,T("Колір","Color"),15,148,98,32,14,true);
        for(int i=0;i<Swatches.Length;i++){
            int rgb=Swatches[i];
            var sw=Btn(p,"",121+i*30,151,26,26,Rgb(rgb),Ink,delegate{ChangeColor(false,rgb);});
            sw.FlatAppearance.BorderSize=1;
            sw.FlatAppearance.BorderColor=Line;
            sw.FlatAppearance.MouseOverBackColor=Rgb(rgb);
            sw.AccessibleName=T("Колір блока #","Tile color #")+rgb.ToString("X6");
            tips.SetToolTip(sw,sw.AccessibleName);
            sw.Paint+=delegate(object sender,PaintEventArgs e){
                if(Tile.Color!=rgb)return;
                using(var pen=new Pen(Contrast(rgb),2))e.Graphics.DrawLines(pen,new[]{new Point(6,13),new Point(11,17),new Point(19,8)});
            };
        }
        tint=Btn(p,"",338,148,103,32,Paper,Ink,delegate{ChooseColor(false);});
        tint.AccessibleName=T("Власний колір блока","Custom tile color");
        tips.SetToolTip(tint,tint.AccessibleName);
        Put(p,new Panel{BackColor=Line},17,197,424,1);
        string[] names2={T("Стовпець","Column"),T("Рядок","Row"),T("Ширина","Width"),T("Висота","Height")};
        for(int i=0;i<4;i++){
            int x=17+108*i;
            LabelAt(p,names2[i],x,207,99,27,14,true).TextAlign=ContentAlignment.MiddleCenter;
            digits[i]=LabelAt(p,"",x+31,238,36,35,16,true);
            digits[i].TextAlign=ContentAlignment.MiddleCenter;
            for(int j=0;j<2;j++){
                int n=i,delta=j==0?-1:1;
                var btn=adjust[i*2+j]=Btn(p,delta<0?"−":"+",x+67*j,238,32,35,Paper,Ink,delegate{Step(n,delta);});
                btn.AccessibleName=names2[i]+(delta<0?T(" зменшити"," decrease"):T(" збільшити"," increase"));
            }
        }
        description=LabelAt(p,"",15,279,428,49,13);
    }
    void DesignPanel(Control host){
        var p=Put(host,new Panel{BackColor=White},424,424,458,128);
        LabelAt(p,T("Весь екран","Whole screen"),15,9,134,35,16,true);
        LabelAt(p,T("Тло","Background"),145,10,81,32,13,true).TextAlign=ContentAlignment.MiddleRight;
        bg=Btn(p,"",232,10,97,32,Paper,Ink,delegate{ChooseColor(true);});
        bg.AccessibleName=T("Колір тла екрана","Screen background");
        tips.SetToolTip(bg,bg.AccessibleName);
        var menu=Btn(p,T("Шаблон ▾","Preset ▾"),337,10,104,32,Mint,Green,delegate{});
        menu.Click+=delegate{presets.Show(menu,new Point(0,menu.Height));};
        string[] names={T("Мікс","Mix"),T("Стрілки","Analog"),T("Гра","Game"),T("Один блок","Single tile")};
        for(int i=0;i<names.Length;i++){
            int n=i;
            var item=presets.Items.Add(names[i]);
            item.Click+=delegate{Template(n);};
        }
        tips.SetToolTip(menu,T("Замінити лише поточний екран. Можна скасувати через Ctrl+Z.",
            "Replace only this screen. Undo with Ctrl+Z."));
        LabelAt(p,T("Палітра","Palette"),15,58,88,44,14,true);
        for(int i=0;i<DeskDesign.Palettes.Length;i++){
            int n=i;
            var colors=DeskDesign.Palettes[n];
            var b=Btn(p,"",105+n*57,60,51,44,Rgb(colors[0]),Ink,delegate{Palette(n);});
            b.FlatAppearance.BorderSize=1;b.FlatAppearance.BorderColor=Line;
            b.FlatAppearance.MouseOverBackColor=b.BackColor;
            b.AccessibleName=T("Палітра ","Palette ")+DeskDesign.Themes[i];
            tips.SetToolTip(b,b.AccessibleName);
            b.Paint+=delegate(object sender,PaintEventArgs e){
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                for(int j=0;j<3;j++)
                    using(var brush=new SolidBrush(Rgb(colors[j==2?4:j+1])))e.Graphics.FillEllipse(brush,6+14*j,16,11,11);
            };
        }
    }
    internal BoardEditor(MixBoard value,Func<Dictionary<string,object>> sample,Action<MixBoard> save,
        Action<Form,MixPage,Action<MixPage>> clock=null){
        this.sample=sample;this.save=save;
        draft=value!=null && value.Valid()?value.Copy():MixBoard.Defaults();
        Text=T("MiniCast Live   ·   Конструктор екрана","MiniCast Live   ·   Screen builder");
        StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedSingle;
        MinimizeBox=MaximizeBox=ShowInTaskbar=false;
        Font=Face(14,false);BackColor=Paper;ForeColor=Ink;
        AutoScaleMode=AutoScaleMode.None;AutoScroll=true;
        Rectangle work=Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize=new Size(Math.Min(902,Math.Max(420,work.Width-30)),Math.Min(630,Math.Max(340,work.Height-60)));
        var host=Put(this,new Panel(),0,0,902,630);
        LabelAt(host,T("Конструктор","Screen builder"),19,11,220,48,25,true);
        for(int i=0;i<3;i++)Tab(host,i);
        undoButton=Btn(host,T("Назад","Undo"),651,16,101,40,White,Green,delegate{History(false);});
        redoButton=Btn(host,T("Повторити","Redo"),760,16,122,40,White,Green,delegate{History(true);});
        tips.SetToolTip(undoButton,"Ctrl+Z");tips.SetToolTip(redoButton,"Ctrl+Y");
        PreviewPanel(host);EditorPanel(host);DesignPanel(host);
        Put(host,enable,22,563,380,24);
        enable.Font=Face(15,true);enable.Cursor=Cursors.Hand;enable.ForeColor=Green;
        enable.Text=T("Показувати замість макетів ПК","Use instead of PC layouts");
        enable.CheckedChanged+=delegate{if(!syncing){Remember();draft.Enabled=enable.Checked;Sync(index);}};
        LabelAt(host,T("Автоперехід до «Гри» вимкнеться. Зміни діють на ПК.",
            "Overrides automatic Game mode on this PC."),19,587,392,25,13);
        var onClock=Btn(host,T("На годинник","On clock"),416,568,137,43,Mint,Green,delegate{
            if(clock!=null)clock(this,Page.Copy(),delegate(MixPage loaded){
                if(loaded==null || !loaded.Valid() || IsDisposed)return;
                Remember();draft.Pages[draft.Active]=loaded.Copy();Sync(0);
                Note(T("Циферблат із годинника відкрито для редагування.","The clock face is ready for editing."),false);
            });
        });
        onClock.Enabled=clock!=null;
        tips.SetToolTip(onClock,T("Автономний циферблат MiniCast 0.4.0. Датчики ПК доступні лише під час трансляції.",
            "Standalone MiniCast 0.4.0 face. PC sensors require streaming."));
        CancelButton=Btn(host,T("Скасувати","Cancel"),562,568,110,43,White,Ink,Close);
        commit=Btn(host,"",681,568,201,43,Green,White,Apply);
        Sync(0);
        refresh.Tick+=delegate{if(!dragging)Redraw(true);};
        Shown+=delegate{refresh.Start();};
        FormClosing+=delegate(object sender,FormClosingEventArgs args){
            if(!accepted && undo.Count!=0 && args.CloseReason==CloseReason.UserClosing &&
               MessageBox.Show(this,T("Закрити конструктор без збереження змін?","Discard your changes and close the builder?"),
                Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
                args.Cancel=true;
        };
    }

    void Apply(){
        if(!draft.Valid()){Note(T("Перевірте розмір і розташування блоків.","Check tile sizes and positions."),true);return;}
        try{save(draft.Copy());}
        catch(Exception){
            Note(T("Не вдалося зберегти на ПК. Перевірте доступ до папки MiniCast.",
                "Could not save on this PC. Check access to the MiniCast folder."),true);return;
        }
        accepted=true;Close();
    }
    void Note(string message,bool warning){note.Text=message;note.ForeColor=warning?Red:Muted;}
    void Hint(){
        Note(T("Перетягуйте блоки, щоб міняти їх місцями. Змінюйте розмір за правий нижній кут. Натисніть вільну клітинку, щоб додати блок.",
            "Drag a tile to move or swap it. Drag its lower right corner to resize. Click an empty cell to add a tile."),false);
    }
    Dictionary<string,object> data;
    void Demo(bool isDemo){demo=isDemo;Redraw(true);}
    void Redraw(bool refreshData=false){
        Selected(example,demo,Paper);Selected(real,!demo,Paper);
        if(refreshData||data==null){
            data=null;
            try{data=demo?MixArt.Demo():sample==null?null:sample();}catch(Exception){}
        }
        var before=canvas.Image;
        canvas.Image=MixArt.Render(Page,data??new Dictionary<string,object>(),DateTime.Now);
        if(before!=null)before.Dispose();
    }
    static Color Contrast(int rgb){
        return ((rgb>>16)*299+(rgb>>8&255)*587+(rgb&255)*114)>145000?Ink:White;
    }
    static void PaintChip(Button b,int color){
        b.BackColor=Rgb(color);b.ForeColor=Contrast(color);b.Text="#"+color.ToString("X6");
        b.FlatAppearance.MouseOverBackColor=b.BackColor;
        b.FlatAppearance.BorderSize=1;b.FlatAppearance.BorderColor=Line;
    }
    void ChangeColor(bool background,int rgb){
        if(rgb==(background?Page.Background:Tile.Color))return;
        Remember();
        if(background)Page.Background=rgb;
        else Tile.Color=rgb;
        Sync(index);
    }
    void ChooseColor(bool background){
        using(var dialog=new ColorDialog{FullOpen=true,AnyColor=true,Color=Rgb(background?Page.Background:Tile.Color)}){
            var palette=new List<int>{ColorTranslator.ToWin32(Rgb(Page.Background))};
            foreach(var tile in Page.Tiles)if(palette.Count<16)palette.Add(ColorTranslator.ToWin32(Rgb(tile.Color)));
            dialog.CustomColors=palette.ToArray();
            if(dialog.ShowDialog(this)==DialogResult.OK)ChangeColor(background,dialog.Color.ToArgb()&0xffffff);
        }
    }
    void Palette(int n){
        Remember();
        int[] colors=DeskDesign.Palettes[n];Page.Background=colors[0];
        for(int i=0;i<Page.Tiles.Length;i++)Page.Tiles[i].Color=colors[1+i%(colors.Length-1)];
        Sync(index);
    }
    void Template(int n){
        Remember();
        if(n==3){
            var t=Tile.Copy();SetArea(t,new Rectangle(0,0,4,4));Page.Tiles=new[]{t};
        }else draft.Pages[draft.Active]=MixBoard.Preset(n);
        Sync(0);
        Note(T("Шаблон застосовано до цього екрана. Ctrl+Z поверне попередній вигляд.",
            "Preset applied only to this screen. Use Ctrl+Z to undo."),false);
    }
    void Sync(int selected){
        index=selected;syncing=true;
        for(int i=0;i<tabs.Length;i++){
            Selected(tabs[i],draft.Active==i,White);tabs[i].Invalidate();
        }
        heading.Text=T("Блок ","Tile ")+(index+1)+" / "+Page.Tiles.Length;
        commit.Text=draft.Enabled?T("Зберегти й увімкнути","Save and enable"):T("Зберегти на ПК","Save on PC");
        enable.Checked=draft.Enabled;
        undoButton.Enabled=undo.Count>0;redoButton.Enabled=redo.Count>0;
        metric.SelectedIndex=Array.IndexOf(MixBoard.Keys,Tile.Key);
        for(int i=0;i<styles.Length;i++)Selected(styles[i],Tile.Style==i,Paper);
        PaintChip(tint,Tile.Color);PaintChip(bg,Page.Background);
        // Refresh the check marks even when changing between tiles of the same color.
        tint.Parent.Invalidate(true);
        remove.Enabled=Page.Tiles.Length>1;
        bool split=FirstFree().IsEmpty;
        add.Enabled=!split || Tile.W*Tile.H>1;
        add.Text=split?T("+ Розділити","+ Split"):T("+ Додати","+ Add");
        tips.SetToolTip(add,split?T("Поділіть вибраний блок на два. Оберіть блок, що займає кілька клітинок.",
            "Split the selected tile into two. Choose a tile larger than one cell."):T("Додати блок у вільне місце.","Add a tile in the first empty cell."));
        var numbers=new[]{Tile.X+1,Tile.Y+1,Tile.W,Tile.H};
        for(int i=0;i<digits.Length;i++){
            digits[i].Text=numbers[i].ToString();
            for(int n=0;n<2;n++)adjust[2*i+n].Enabled=Fits(Adjusted(i,n==0?-1:1),index);
        }
        switch(Tile.Key){
            case "fps":
                description.Text=T("FPS з’явиться, коли RTSS розпізнає активну гру. Без даних видно тире.",
                    "FPS appears once RTSS detects a game in the foreground. A dash means no reading.");break;
            case "weather":case "feels":case "humidity":case "wind":case "low":case "high":case "sunrise":case "sunset":
                description.Text=T("Оберіть місто в «Погода й час». Без свіжих даних замість показника буде тире.",
                    "Choose a city in Weather & time. A dash appears when weather data is unavailable.");break;
            case "clock":case "time":case "analog":case "date":case "weekday":
                description.Text=T("Розмір клітинки — 60 × 60 пікселів. Для автономного циферблата скористайтеся кнопкою «На годинник».",
                    "Each cell is 60 × 60 pixels. Use On clock for a standalone clock face.");break;
            default:
                description.Text=T("Під час трансляції видно показники ПК. Автономний циферблат залишить у цих блоках тире.",
                    "PC readings require a stream. Standalone clock faces show dashes for PC sensors.");break;
        }
        syncing=false;Hint();Redraw();
    }

    // Movement and resizing come through the same bounds check. A swap trades
    // the complete rectangles so tiles of different shapes can swap too.
    static Rectangle Area(MixTile t){return new Rectangle(t.X,t.Y,t.W,t.H);}
    static void SetArea(MixTile t,Rectangle r){t.X=r.X;t.Y=r.Y;t.W=r.Width;t.H=r.Height;}
    bool Fits(Rectangle r,int skip){
        if(r.X<0||r.Y<0||r.Width<1||r.Height<1||r.Right>4||r.Bottom>4)return false;
        for(int i=0;i<Page.Tiles.Length;i++)
            if(i!=skip && Area(Page.Tiles[i]).IntersectsWith(r))return false;
        return true;
    }
    Rectangle Adjusted(int axis,int delta){
        var r=Area(Tile);
        if(axis==0)r.X+=delta;
        if(axis==1)r.Y+=delta;
        if(axis==2)r.Width+=delta;
        if(axis==3)r.Height+=delta;
        return r;
    }
    void Step(int axis,int delta){
        var target=Adjusted(axis,delta);
        if(Fits(target,index)){Remember();SetArea(Tile,target);Sync(index);}
    }
    Rectangle FirstFree(){
        for(int i=0;i<16;i++){
            var r=new Rectangle(i%4,i/4,1,1);
            if(Fits(r,-1))return r;
        }
        return Rectangle.Empty;
    }
    void Delete(){
        if(Page.Tiles.Length<=1)return;
        Remember();
        var list=new List<MixTile>(Page.Tiles);
        list.RemoveAt(index);Page.Tiles=list.ToArray();Sync(Math.Min(index,list.Count-1));
        Note(T("Блок видалено. Клацніть вільну клітинку або протягніть по кількох, щоб додати блок.",
            "Tile removed. Click an empty cell or drag across empty cells to add a tile."),false);
    }
    void Append(Rectangle target){
        string key=Array.Find(Suggestions,k=>!Array.Exists(Page.Tiles,t=>t.Key==k))??"clock";
        int color=Contrast(Page.Background)==White?Swatches[Page.Tiles.Length%6]:0x175681;
        var added=new MixTile{Key=key,Color=color};
        SetArea(added,target);
        var list=new List<MixTile>(Page.Tiles){added};
        Page.Tiles=list.ToArray();
        Sync(list.Count-1);
        Note(T("Новий блок виділено. Виберіть показник у списку праворуч.",
            "New tile selected. Choose a metric from the list on the right."),false);
        metric.Focus();
    }
    void Add(){
        var target=FirstFree();
        if(!target.IsEmpty){Remember();Append(target);return;}
        if(Tile.W==1&&Tile.H==1)return;
        Remember();target=Area(Tile);
        if(Tile.W>=Tile.H){
            Tile.W=(Tile.W+1)/2;target.X+=Tile.W;target.Width-=Tile.W;
        }else{
            Tile.H=(Tile.H+1)/2;target.Y+=Tile.H;target.Height-=Tile.H;
        }
        Append(target);
    }

    bool dragging,resizing,creating,moved;
    int hover=-1,swap=-1;
    Point origin,start;
    Rectangle ghost;
    bool allowed;
    Point Cell(Point p){return new Point(Math.Min(3,Math.Max(0,p.X*4/canvas.Width)),Math.Min(3,Math.Max(0,p.Y*4/canvas.Height)));}
    Rectangle Pixels(Rectangle r){
        return new Rectangle(r.X*canvas.Width/4,r.Y*canvas.Height/4,r.Width*canvas.Width/4,r.Height*canvas.Height/4);
    }
    int Hit(Point cell){return Array.FindIndex(Page.Tiles,t=>Area(t).Contains(cell));}
    bool HandleAt(Point p){
        var r=Pixels(Area(Tile));
        return new Rectangle(r.Right-24,r.Bottom-24,24,24).Contains(p);
    }
    void CancelGesture(){
        dragging=false;hover=-1;swap=-1;canvas.Capture=false;canvas.Cursor=Cursors.Hand;canvas.Invalidate();
    }
    void StartGesture(object sender,MouseEventArgs args){
        if(args.Button!=MouseButtons.Left)return;
        start=args.Location;origin=Cell(start);
        int hit=Hit(origin);
        resizing=hit==index && HandleAt(start);
        creating=hit<0;
        if(!creating && index!=hit)Sync(hit);
        dragging=true;moved=false;swap=-1;allowed=false;
        canvas.Capture=true;canvas.Invalidate();
    }
    void Proposal(Point to){
        var at=Cell(to);
        swap=-1;
        if(creating){
            ghost=Rectangle.FromLTRB(Math.Min(origin.X,at.X),Math.Min(origin.Y,at.Y),Math.Max(origin.X,at.X)+1,Math.Max(origin.Y,at.Y)+1);
        }else if(resizing){
            ghost=new Rectangle(Tile.X,Tile.Y,Math.Max(1,at.X-Tile.X+1),Math.Max(1,at.Y-Tile.Y+1));
        }else{
            int over=Hit(at);
            if(over>=0 && over!=index){swap=over;ghost=Area(Page.Tiles[swap]);}
            else{
                ghost=Area(Tile);
                ghost.Offset(at.X-origin.X,at.Y-origin.Y);
                ghost.X=Math.Max(0,Math.Min(4-ghost.Width,ghost.X));ghost.Y=Math.Max(0,Math.Min(4-ghost.Height,ghost.Y));
            }
        }
        allowed=canvas.ClientRectangle.Contains(to)&&(swap>=0||Fits(ghost,creating?-1:index));
    }
    void MoveGesture(object sender,MouseEventArgs args){
        if(!dragging){
            int next=Hit(Cell(args.Location));
            if(hover!=next){hover=next;canvas.Invalidate();}
            canvas.Cursor=HandleAt(args.Location)?Cursors.SizeNWSE:next<0?Cursors.Cross:Cursors.Hand;
            return;
        }
        if(!moved&&Math.Abs(args.X-start.X)<4&&Math.Abs(args.Y-start.Y)<4)return;
        moved=true;Proposal(args.Location);
        canvas.Cursor=!allowed?Cursors.No:resizing?Cursors.SizeNWSE:creating?Cursors.Cross:Cursors.SizeAll;
        if(allowed){
            string dimensions=ghost.Width+" × "+ghost.Height;
            Note(swap>=0?T("Відпустіть, щоб поміняти блоки місцями.","Release to swap these tiles."):
                T("Розмір ","Size ")+dimensions+T("   ·   Стовпець ","   ·   Column ")+(ghost.X+1)+T("   ·   Рядок ","   ·   Row ")+(ghost.Y+1),false);
        }else Note(T("Виберіть вільну ділянку в межах екрана.","Choose an empty area inside the screen."),true);
        canvas.Invalidate();
    }
    void EndGesture(object sender,MouseEventArgs args){
        if(!dragging||args.Button!=MouseButtons.Left)return;
        Proposal(args.Location);
        int other=swap;bool valid=allowed;
        CancelGesture();Hint();
        if(!valid){
            Note(T("Блоки не можуть перекриватися або виходити за межі екрана.",
                "Tiles cannot overlap or extend past the screen."),true);return;
        }
        if(creating){Remember();Append(ghost);return;}
        if(!moved||ghost==Area(Tile))return;
        Remember();
        if(other>=0)SetArea(Page.Tiles[other],Area(Tile));
        SetArea(Tile,ghost);Sync(index);
    }

    static void Frame(Graphics g,Rectangle r,Color color,bool dashed){
        r.Inflate(-2,-2);
        r.Width--;r.Height--;
        using(var dark=new Pen(Color.FromArgb(135,0,0,0),3))
        using(var bright=new Pen(color,dashed?1:2)){
            if(dashed)dark.DashStyle=bright.DashStyle=DashStyle.Dash;
            g.DrawRectangle(dark,r);g.DrawRectangle(bright,r);
        }
    }
    void Overlay(object sender,PaintEventArgs e){
        Graphics g=e.Graphics;
        using(var dotted=new Pen(Color.FromArgb(108,Contrast(Page.Background)),1)){
            dotted.DashStyle=DashStyle.Dash;
            for(int n=0;n<16;n++){
                var r=new Rectangle(n%4,n/4,1,1);
                if(!Fits(r,-1))continue;
                r=Pixels(r);r.Inflate(-5,-5);
                g.DrawRectangle(dotted,r);
                int x=r.X+r.Width/2,y=r.Y+r.Height/2;
                using(var plus=new Pen(dotted.Color,2)){
                    g.DrawLine(plus,x-6,y,x+6,y);g.DrawLine(plus,x,y-6,x,y+6);
                }
            }
        }
        if(!dragging && hover>=0 && hover<Page.Tiles.Length && hover!=index)Frame(g,Pixels(Area(Page.Tiles[hover])),White,true);
        var tile=Pixels(Area(Tile));
        Frame(g,tile,Accent,false);
        var grip=new Rectangle(tile.Right-16,tile.Bottom-16,15,15);
        using(var swatch=new SolidBrush(Accent))g.FillRectangle(swatch,grip);
        using(var pen=new Pen(Ink,2)){
            g.DrawLine(pen,grip.Left+4,grip.Bottom-4,grip.Right-4,grip.Top+4);
            g.DrawLine(pen,grip.Left+9,grip.Bottom-4,grip.Right-4,grip.Top+9);
        }
        if(!dragging || !moved)return;
        Color mark=allowed?Accent:Coral;
        var target=Pixels(ghost);
        using(var wash=new SolidBrush(Color.FromArgb(95,mark)))g.FillRectangle(wash,target);
        Frame(g,target,mark,false);
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
        if(keyData==(Keys.Control|Keys.Z) || keyData==(Keys.Control|Keys.Y)){
            History(keyData==(Keys.Control|Keys.Y));return true;
        }
        if(keyData==Keys.Escape&&dragging){CancelGesture();Hint();return true;}
        return base.ProcessCmdKey(ref msg,keyData);
    }
    protected override void Dispose(bool disposing){
        if(disposing){
            refresh.Dispose();tips.Dispose();presets.Dispose();
            var previous=canvas.Image;canvas.Image=null;if(previous!=null)previous.Dispose();
        }
        base.Dispose(disposing);
    }
}
