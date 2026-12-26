using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class CastDialog : Form
{
    static readonly Color Paper=Color.FromArgb(239,244,245), Ink=Color.FromArgb(20,44,51),
        Green=Color.FromArgb(0,103,84), Soft=Color.FromArgb(72,96,106), Mint=Color.FromArgb(208,241,230);
    static string[] Modes {get{return ModesText.Current;}}
    static readonly UiLang.Names ModesText=new UiLang.Names(new[]{"Фото","Монітор","Ділянка","Вікно"});
    readonly Button[] tabs=new Button[4], speeds=new Button[CastPace.Rates.Length];
    readonly Func<CastKind,IEnumerable<CastTarget>> targets;
    readonly Button start,open,refresh,fit,crop,region;
    readonly PictureBox preview;
    readonly Label source,caption,warning,notes,rate;
    readonly ComboBox list;
    CastKind kind;
    bool fill;
    int pace=1;
    Rectangle selected;
    Bitmap[] images;
    CastChoice result;

    static T Put<T>(Control parent,T child,int x,int y,int width,int height) where T:Control
    {
        child.SetBounds(x,y,width,height);
        parent.Controls.Add(child);
        return child;
    }
    static Label TextAt(Control parent,string text,int x,int y,int width,int height,int size,bool bold)
    {
        return Put(parent,new Label { UseMnemonic=false,
            Text=text,ForeColor=bold ? Ink : Soft,TextAlign=ContentAlignment.MiddleLeft,
            Font=new Font("Segoe UI",size,bold ? FontStyle.Bold : FontStyle.Regular,GraphicsUnit.Pixel)
        },x,y,width,height);
    }
    static Button ButtonAt(Control parent,string text,int x,int y,int width,int height)
    {
        var b=Put(parent,new Button { Text=text,UseMnemonic=false,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,
            Font=new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel),UseVisualStyleBackColor=false,
            ForeColor=Ink,BackColor=Paper },x,y,width,height);
        b.FlatAppearance.BorderSize=0;
        return b;
    }
    static void Highlight(Button b,bool on)
    {
        b.BackColor=on ? Green : Paper;
        b.ForeColor=on ? Color.White : Ink;
    }

    internal CastDialog(string host):this(host,mode=>mode==CastKind.Window?CastNative.Windows():CastNative.Monitors()) {}
    internal CastDialog(string host,Func<CastKind,IEnumerable<CastTarget>> getTargets)
    {
        targets=getTargets;
        Text=UiLang.T("MiniCast Live   •   Екран і фото");
        StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedSingle;
        MaximizeBox=MinimizeBox=ShowInTaskbar=false;
        AutoScaleMode=AutoScaleMode.None;
        Font=new Font("Segoe UI",14,FontStyle.Regular,GraphicsUnit.Pixel);
        BackColor=Paper; ForeColor=Ink;
        AutoScroll=true;
        ClientSize=new Size(766,498);
        TextAt(this,UiLang.T("Екран і фото"),18,8,300,45,26,true);
        var dest=TextAt(this,UiLang.T("Годинник   ·   HTTP   ·   ")+host,364,13,380,38,15,false);
        dest.TextAlign=ContentAlignment.MiddleRight;
        for(int i=0;i<4;i++)
        {
            int index=i;
            var b=tabs[i]=ButtonAt(this,Modes[i],20+i*184,61,174,42);
            b.Click+=delegate { if((int)kind!=index) Change((CastKind)index); };
        }

        var left=Put(this,new Panel { BackColor=Color.White },20,118,276,299);
        preview=Put(left,new PictureBox { BackColor=Color.FromArgb(13,35,44),
            SizeMode=PictureBoxSizeMode.Zoom,AccessibleName=UiLang.T("Локальний перегляд") },18,16,240,240);
        preview.Paint+=Placeholder;
        caption=TextAt(left,"",6,258,264,35,14,false);
        caption.TextAlign=ContentAlignment.MiddleCenter;
        var right=Put(this,new Panel { BackColor=Color.White },310,118,436,299);
        source=TextAt(right,"",16,11,398,27,17,true);
        open=ButtonAt(right,UiLang.T("Вибрати файл…"),18,45,400,36);
        open.BackColor=Mint; open.ForeColor=Green;
        open.Click+=ChooseFile;
        list=Put(right,new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList, AccessibleName=UiLang.T("Джерело"),
            DropDownWidth=420, Font=new Font("Segoe UI",15,FontStyle.Regular,GraphicsUnit.Pixel) },18,50,292,30);
        list.SelectedIndexChanged+=delegate { selected=Rectangle.Empty; UpdateView(); };
        refresh=ButtonAt(right,UiLang.T("Оновити"),318,45,100,35);
        refresh.Click+=delegate { Reload(); };
        region=ButtonAt(right,UiLang.T("Виділити ділянку…"),18,89,400,34);
        region.BackColor=Mint; region.ForeColor=Green;
        region.Click+=ChooseArea;
        TextAt(right,UiLang.T("Кадрування"),16,129,398,27,17,true);
        fit=ButtonAt(right,UiLang.T("Умістити повністю"),18,162,196,36);
        crop=ButtonAt(right,UiLang.T("Заповнити квадрат"),222,162,196,36);
        fit.Click+=delegate { fill=false; UpdateView(); };
        crop.Click+=delegate { fill=true; UpdateView(); };
        notes=TextAt(right,"",16,210,404,70,15,false);
        rate=TextAt(right,UiLang.Text("Ціль, кадр/с   ·   залежить від Wi-Fi й годинника",
            "Target FPS   ·   limited by Wi-Fi and the clock"),16,208,405,26,15,true);
        for(int i=0;i<speeds.Length;i++)
        {
            int index=i;
            bool max=i==speeds.Length-1;
            string value=CastPace.Rates[i].ToString();
            var b=speeds[i]=ButtonAt(right,max?"MAX · "+value:value,18+i*74,241,max?104:67,37);
            b.AccessibleName=value+UiLang.Text(" кадр/с"," fps");
            b.Click+=delegate { pace=index; UpdateView(); };
        }
        warning=TextAt(this,"",19,424,437,65,14,false);
        var cancel=ButtonAt(this,UiLang.T("Скасувати"),465,436,119,42);
        cancel.BackColor=Color.White;
        cancel.DialogResult=DialogResult.Cancel;
        CancelButton=cancel;
        start=ButtonAt(this,"",594,436,152,42);
        Highlight(start,true);
        start.Click+=Confirm;
        Change(CastKind.Photo);
    }

    void Placeholder(object sender,PaintEventArgs e)
    {
        if(preview.Image!=null) return;
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var pen=new Pen(Color.FromArgb(106,233,192),3))
        {
            g.DrawRectangle(pen,73,63,94,62);
            if(kind==CastKind.Photo)
            {
                g.DrawEllipse(pen,130,75,12,12);
                g.DrawLines(pen,new[] { new Point(75,118),new Point(107,86),new Point(129,108),
                    new Point(143,96),new Point(165,119) });
            }
            else
            {
                g.DrawLine(pen,120,126,120,137); g.DrawLine(pen,102,137,138,137);
                if(kind==CastKind.Region) { pen.DashStyle=DashStyle.Dash; g.DrawRectangle(pen,91,77,42,34); }
                if(kind==CastKind.Window) { g.DrawLine(pen,74,78,166,78); g.DrawLine(pen,150,71,158,71); }
            }
        }
        TextRenderer.DrawText(g,kind==CastKind.Photo ? UiLang.T("Виберіть фото") : UiLang.T("Захоплення вимкнено"),Font,
            new Rectangle(0,147,240,42),Color.White,TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    void Change(CastKind mode)
    {
        ClearImages();
        kind=mode;
        selected=Rectangle.Empty;
        for(int i=0;i<4;i++)
        {
            Highlight(tabs[i],i==(int)mode);
            if(i!=(int)mode) tabs[i].BackColor=Color.White;
        }
        bool photo=mode==CastKind.Photo;
        source.Text=photo ? UiLang.T("Зображення з ПК") : mode==CastKind.Window ? UiLang.T("Відкрите вікно") : UiLang.T("Виберіть монітор");
        list.Visible=refresh.Visible=rate.Visible=!photo;
        foreach(var speed in speeds) speed.Visible=!photo;
        region.Visible=mode==CastKind.Region;
        open.Visible=notes.Visible=photo;
        start.Text=photo ? UiLang.T("Показати фото") : UiLang.T("Транслювати");
        if(!photo) Reload();
        else { list.Items.Clear(); UpdateView(); }
    }

    void Reload()
    {
        selected=Rectangle.Empty;
        list.Items.Clear();
        try
        {
            int primary=0;
            foreach(var target in targets(kind))
            {
                if(target.Name.EndsWith(UiLang.T("основний"),StringComparison.Ordinal)) primary=list.Items.Count;
                list.Items.Add(target);
            }
            if(list.Items.Count>0 && kind!=CastKind.Window) list.SelectedIndex=primary;
        }
        catch(Exception) { list.Items.Clear(); }
        UpdateView();
    }

    void UpdateView()
    {
        bool photo=kind==CastKind.Photo, area=kind==CastKind.Region;
        start.Enabled=photo ? images!=null : list.SelectedItem!=null && (!area || !selected.IsEmpty);
        region.Enabled=list.SelectedItem!=null;
        region.Text=selected.IsEmpty ? UiLang.T("Виділити ділянку…") :
            UiLang.T("Змінити ділянку   ·   ")+selected.Width+" × "+selected.Height;
        caption.Text=photo ? UiLang.T("Попередній перегляд   ·   240 × 240") : UiLang.T("Старт кнопкою «Транслювати»");
        preview.Image=photo && images!=null ? images[fill ? 1 : 0] : null;
        preview.Invalidate();
        Highlight(fit,!fill); Highlight(crop,fill);
        notes.Text=(fill ? UiLang.T("У кадрі залишиться центральний квадрат.") : UiLang.T("Пропорції збережено. На полях буде чорне тло."))+
            UiLang.T("\r\nJPG, PNG, BMP або перший кадр GIF. До 40 МБ і 40 Мп.");
        for(int i=0;i<speeds.Length;i++) Highlight(speeds[i],pace==i);
        warning.Text=photo ? UiLang.T("На годинник піде лише зображення 240 × 240. Файл не завантажується на пристрій.") :
            kind==CastKind.Window ? UiLang.T("Передається тільки вибране вікно. Не згортайте його. Захищений вміст може виглядати чорним.") :
            area ? UiLang.T("Годинник бачитиме все у виділеній ділянці, зокрема сповіщення й вікна поверх неї.") :
            UiLang.T("Годинник бачитиме весь вибраний монітор, включно зі сповіщеннями. За потреби згорніть MiniCast.");
        if(!photo && list.Items.Count==0) warning.Text=UiLang.T("Немає доступних джерел. Розгорніть потрібне вікно або підключіть монітор і натисніть «Оновити».");
        else if(kind==CastKind.Window && list.SelectedItem==null) warning.Text=UiLang.T("Виберіть вікно зі списку. Закриті та згорнуті вікна недоступні.");
    }

    void ChooseArea(object sender,EventArgs e)
    {
        var target=list.SelectedItem as CastTarget;
        if(target==null) return;
        try {
            using(new CastNative.Pixels())
            using(var overlay=new CastArea(target.Bounds))
            {
                if(overlay.ShowDialog(this)==DialogResult.OK) selected=overlay.Selection;
            }
            UpdateView();
        }
        catch(Exception) { warning.Text=UiLang.T("Виберіть монітор ще раз і повторіть виділення."); }
    }

    void ChooseFile(object sender,EventArgs e)
    {
        using(var picker=new OpenFileDialog { Filter=UiLang.T("Зображення|*.jpg;*.jpeg;*.png;*.bmp;*.gif"),
            CheckFileExists=true,Multiselect=false,RestoreDirectory=true,Title=UiLang.T("Вибрати фото для годинника") })
        {
            if(picker.ShowDialog(this)!=DialogResult.OK) return;
            try { SetImages(CastPicture.Load(picker.FileName)); }
            catch(Exception) {
                ClearImages(); UpdateView();
                warning.Text=UiLang.T("Не вдалося відкрити зображення. Виберіть JPG, PNG, BMP або GIF до 40 МБ і 40 Мп.");
            }
        }
    }

    internal void SetImages(Bitmap[] pair)
    {
        ClearImages(); images=pair; UpdateView();
    }

    void ClearImages()
    {
        preview.Image=null;
        if(images!=null) foreach(var image in images) image.Dispose();
        images=null;
    }

    void Confirm(object sender,EventArgs e)
    {
        if(!start.Enabled) return;
        result=new CastChoice { Kind=kind,Target=list.SelectedItem as CastTarget,Region=selected,Fill=fill,
            Interval=kind==CastKind.Photo ? 1000 : CastPace.IntervalFor(pace),
            Photo=kind==CastKind.Photo ? (Bitmap)preview.Image.Clone() : null };
        DialogResult=DialogResult.OK;
    }
    internal CastChoice Take()
    {
        var chosen=result; result=null;
        return chosen;
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing) { ClearImages(); if(result!=null) result.Dispose(); }
        base.Dispose(disposing);
    }
}

// This translucent overlay only collects coordinates. It never takes a screenshot.
internal sealed class CastArea : Form
{
    readonly Rectangle monitor;
    Point anchor;
    Rectangle area;
    bool moving;
    internal Rectangle Selection { get; private set; }

    internal CastArea(Rectangle bounds)
    {
        monitor=bounds;
        AutoScaleMode=AutoScaleMode.None;
        StartPosition=FormStartPosition.Manual;
        FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false;
        TopMost=true;
        DoubleBuffered=true;
        Cursor=Cursors.Cross;
        KeyPreview=true;
        BackColor=Color.FromArgb(7,24,32);
        Opacity=.54;
        Bounds=monitor;
        Shown+=delegate { Bounds=monitor; };
        KeyDown+=delegate(object sender,KeyEventArgs e) {
            if(e.KeyCode==Keys.Escape) DialogResult=DialogResult.Cancel;
        };
        MouseDown+=delegate(object sender,MouseEventArgs e) {
            if(e.Button==MouseButtons.Right) { DialogResult=DialogResult.Cancel; return; }
            if(e.Button!=MouseButtons.Left) return;
            anchor=e.Location; moving=true; Capture=true; area=Rectangle.Empty;
        };
        MouseMove+=delegate(object sender,MouseEventArgs e) {
            if(moving) { area=Drag(ClientSize,anchor,e.Location); Invalidate(); }
        };
        MouseUp+=delegate(object sender,MouseEventArgs e) {
            if(!moving || e.Button!=MouseButtons.Left) return;
            area=Drag(ClientSize,anchor,e.Location);
            moving=false; Capture=false;
            if(area.Width<8 || area.Height<8) { Invalidate(); return; }
            if(RectangleToScreen(ClientRectangle)!=monitor) { DialogResult=DialogResult.Cancel; return; }
            Selection=RectangleToScreen(area);
            DialogResult=DialogResult.OK;
        };
    }
    internal static Rectangle Drag(Size size,Point p,Point q)
    {
        return Rectangle.Intersect(new Rectangle(Point.Empty,size),Rectangle.FromLTRB(
            Math.Min(p.X,q.X),Math.Min(p.Y,q.Y),Math.Max(p.X,q.X),Math.Max(p.Y,q.Y)));
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if(area.Width>0 && area.Height>0)
        {
            using(var pen=new Pen(Color.Aquamarine,4)) e.Graphics.DrawRectangle(pen,area);
        }
        string msg=moving ? area.Width+" × "+area.Height : UiLang.T("Виділіть ділянку мишею    ·    Esc для скасування");
        using(var font=new Font("Segoe UI",20,FontStyle.Bold,GraphicsUnit.Pixel))
            TextRenderer.DrawText(e.Graphics,msg,font,new Rectangle(0,22,ClientSize.Width,60),Color.White,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    }
}
