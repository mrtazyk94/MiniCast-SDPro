using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class DeskEditor : Form
{
    static readonly Color Ink = Color.FromArgb(20,44,51), Soft = Color.FromArgb(77,100,109),
        Paper = Color.FromArgb(239,244,245), Mint = Color.FromArgb(222,246,237),
        Green = Color.FromArgb(0,103,84), Edge = Color.FromArgb(211,224,226);
    static Color Rgb(int hex) { return Color.FromArgb(hex | unchecked((int)0xff000000)); }
    readonly DeskBook draft;
    readonly Stack<DeskBook> undo = new Stack<DeskBook>();
    readonly Action<DeskBook> apply;
    readonly Func<Dictionary<string,object>> sample;
    readonly Func<DeskSelection> readClock;
    readonly PictureBox canvas = new PictureBox();
    readonly Button[] tabs = new Button[DeskDesign.Styles.Length], numbers = new Button[6], colors = new Button[6];
    readonly ComboBox[] picks = new ComboBox[6];
    readonly Panel[] rows = new Panel[6];
    readonly Timer refresh = new Timer();
    readonly ToolTip tips = new ToolTip { InitialDelay=350, ReshowDelay=100 };
    readonly Label note;
    readonly CheckBox tint = new CheckBox(), autoGame = new CheckBox();
    readonly Label fpsStatus;
    readonly LinkLabel startRtss = new LinkLabel();
    readonly Button bg, back;
    Dictionary<string,object> data;
    DeskDesign Current { get { return draft.Current; } }
    bool syncing, accepted, noteError;
    int selected=-1, origin=-1, over=-1;
    readonly string hint = UiLang.T("Перетягуйте показники на прев’ю. Усі п’ять макетів зберігаються на цьому ПК.");

    static T Put<T>(Control parent, T item, int x, int y, int w, int h) where T:Control
    {
        item.SetBounds(x,y,w,h);
        parent.Controls.Add(item);
        return item;
    }

    static Label Caption(Control parent, string text, int x, int y, int w, int h, float size, bool bold)
    {
        return Put(parent, new Label {
            Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel),
            ForeColor=bold?Ink:Soft, Text=text, TextAlign=ContentAlignment.MiddleLeft
        }, x,y,w,h);
    }

    static Button Btn(Control parent, string text, int x, int y, int w, int h, Color paper, Color ink)
    {
        var b=Put(parent,new Button { FlatStyle=FlatStyle.Flat, Cursor=Cursors.Hand,
            Font=new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel), BackColor=paper, ForeColor=ink,
            Text=text, UseVisualStyleBackColor=false }, x,y,w,h);
        b.FlatAppearance.BorderSize=0;
        return b;
    }

    void Swatch(Button b, int rgb)
    {
        b.BackColor=Rgb(rgb);
        b.FlatAppearance.MouseOverBackColor=Rgb(rgb);
        b.FlatAppearance.MouseDownBackColor=Rgb(rgb);
        b.FlatAppearance.BorderColor=Edge;
        b.FlatAppearance.BorderSize=1;
        tips.SetToolTip(b,UiLang.T("Змінити колір  #") + rgb.ToString("X6"));
    }

    void SetColor(int slot)
    {
        using (var picker=new ColorDialog { FullOpen=true, AnyColor=true,
            Color=Rgb(slot<0 ? Current.Background : Current.Colors[slot]) })
        {
            var custom = new List<int>();
            foreach (var palette in DeskDesign.Palettes) custom.Add(ColorTranslator.ToWin32(Rgb(palette[1])));
            foreach (int c in Current.Colors) custom.Add(ColorTranslator.ToWin32(Rgb(c)));
            picker.CustomColors=custom.ToArray();
            if (picker.ShowDialog(this)!=DialogResult.OK) return;
            int color=picker.Color.ToArgb() & 0xffffff;
            if (color==(slot<0 ? Current.Background : Current.Colors[slot])) return;
            Remember();
            if (slot<0) Current.Background=color;
            else Current.Colors[slot]=color;
            Sync(slot);
        }
    }

    void Remember()
    {
        undo.Push(draft.Copy());
        back.Enabled=true;
    }

    void Undo()
    {
        if (undo.Count==0) return;
        var last=undo.Pop();
        draft.Active=last.Active;
        draft.AutoGame=last.AutoGame;
        draft.Designs=last.Designs;
        back.Enabled=undo.Count>0;
        Sync(-1);
    }

    void MoveSlot(int a, int b)
    {
        if (a<0 || b<0 || a==b || a>=6 || b>=6) return;
        Remember();
        Current.Swap(a,b);
        Sync(b);
    }

    void Row(Panel parent, int slot)
    {
        var row=rows[slot]=Put(parent,new Panel(),10,48+slot*44,396,42);
        int index=slot+1;
        var number=numbers[slot]=Btn(row,index.ToString(),6,5,31,32,Paper,Soft);
        number.AccessibleName=UiLang.T("Підсвітити позицію ")+index;
        tips.SetToolTip(number,UiLang.T("Знайти на екрані"));
        number.Click+=delegate { SelectSlot(selected==slot ? -1 : slot); };
        var pick=picks[slot]=Put(row,new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList,
            FlatStyle=FlatStyle.Flat, Font=new Font("Segoe UI",15,FontStyle.Regular,GraphicsUnit.Pixel),
            DrawMode=DrawMode.OwnerDrawFixed, ItemHeight=24, DropDownWidth=320,
            IntegralHeight=false, DropDownHeight=DeskMetrics.Keys.Length*24+4, AccessibleName=UiLang.T("Показник ")+index },45,5,213,30);
        pick.Items.AddRange(DeskMetrics.Titles);
        pick.DrawItem+=delegate(object sender,DrawItemEventArgs e) {
            if (e.Index<0 || e.Index>=DeskMetrics.Keys.Length) return;
            bool hot=(e.State & DrawItemState.Selected)!=0;
            bool popup=e.Bounds.Width>pick.Width;
            var rect=e.Bounds;
            using(var paint=new SolidBrush(hot ? Mint : Color.White)) e.Graphics.FillRectangle(paint,rect);
            const TextFormatFlags flags=TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
            rect.Inflate(-3,0);
            TextRenderer.DrawText(e.Graphics,DeskMetrics.Titles[e.Index],pick.Font,rect,e.Index==0?Soft:Ink,flags);
            if (popup && e.Index!=0) {
                var v=DeskMetrics.Read(DeskMetrics.Keys[e.Index],data,DateTime.Now);
                TextRenderer.DrawText(e.Graphics,v.Value=="—" ? UiLang.T("немає даних") : v.Value+v.Unit,
                    pick.Font,rect,v.Value=="—" ? Soft : Green,flags | TextFormatFlags.Right);
            }
        };
        pick.Enter+=delegate { if (!syncing) SelectSlot(slot); };
        pick.DropDown+=delegate { SelectSlot(slot); };
        pick.SelectedIndexChanged+=delegate {
            if (syncing || pick.SelectedIndex<0) return;
            string key=DeskMetrics.Keys[pick.SelectedIndex];
            if (Current.Keys[slot]==key) return;
            Remember();
            Current.Keys[slot]=key;
            Sync(slot);
        };
        var sw=colors[slot]=Btn(row,"",266,5,38,32,Paper,Ink);
        sw.AccessibleName=UiLang.T("Колір показника ")+index;
        sw.Click+=delegate { SelectSlot(slot); SetColor(slot); };
        for (int i=0; i<2; i++)
        {
            int to=slot+(i==0 ? -1 : 1);
            var move=Btn(row, i==0?"↑":"↓",313+i*38,5,34,32,Paper,Ink);
            move.Enabled=to>=0 && to<6;
            move.AccessibleName=UiLang.T("Перемістити позицію ")+index+(i==0?UiLang.T(" вгору"):UiLang.T(" вниз"));
            tips.SetToolTip(move, i==0?UiLang.T("На позицію вище"):UiLang.T("На позицію нижче"));
            move.Click+=delegate { MoveSlot(slot,to); };
        }
    }

    void LayoutTab(Control parent, int index)
    {
        var tab=tabs[index]=Btn(parent,DeskDesign.Styles[index],216+index*117,16,110,42,Color.White,Ink);
        tab.Padding=new Padding(28,0,0,0);
        tab.Paint+=delegate(object sender,PaintEventArgs e) {
            var g=e.Graphics;
            float f=tab.Height/42f;
            using (var brush=new SolidBrush(tab.ForeColor))
                foreach (Rectangle cell in DashboardArt.Areas(index))
                    g.FillRectangle(brush,(9+cell.Left/10f)*f,(9+cell.Top/10f)*f,
                        Math.Max(2,cell.Width/10f-1.4f)*f,Math.Max(2,cell.Height/10f-1.4f)*f);
        };
        tab.Click+=delegate {
            if (draft.Active==index) return;
            draft.Active=index;
            Sync(-1);
        };
        tips.SetToolTip(tab,UiLang.T("Відкрити макет «")+tab.Text+UiLang.Text("»","”"));
    }

    void Theme(Panel parent,int index)
    {
        var p=DeskDesign.Palettes[index];
        var b=Btn(parent,"",16+index*65,361,58,38,Rgb(p[0]),Ink);
        b.FlatAppearance.BorderSize=1;
        b.FlatAppearance.BorderColor=Edge;
        b.FlatAppearance.MouseOverBackColor=Rgb(p[0]);
        b.AccessibleName=UiLang.T("Палітра «")+DeskDesign.Themes[index]+UiLang.Text("»","”");
        tips.SetToolTip(b,b.AccessibleName);
        b.Paint+=delegate(object sender,PaintEventArgs e) {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            float f=b.Width/58f;
            for (int j=0;j<3;j++)
                using (var brush=new SolidBrush(Rgb(p[j==2 ? 4 : j+1])))
                    g.FillEllipse(brush,(8+15*j)*f,13*f,12*f,12*f);
        };
        b.Click+=delegate { Remember(); Current.UseTheme(index); Sync(-1); };
    }

    void SelectSlot(int slot)
    {
        selected=slot;
        for (int i=0;i<6;i++)
        {
            bool on=selected==i;
            rows[i].BackColor=on ? Mint : Color.White;
            numbers[i].BackColor=on ? Green : Paper;
            numbers[i].ForeColor=on ? Color.White : Soft;
        }
        canvas.Invalidate();
    }

    void Sync(int slot)
    {
        syncing=true;
        for (int i=0;i<tabs.Length;i++)
        {
            bool on=draft.Active==i;
            tabs[i].BackColor=on ? Green : Color.White;
            tabs[i].ForeColor=on ? Color.White : Ink;
        }
        for (int i=0;i<6;i++)
        {
            picks[i].SelectedIndex=Array.IndexOf(DeskMetrics.Keys,Current.Keys[i]);
            picks[i].ForeColor=Current.Keys[i]=="off" ? Soft : Ink;
            Swatch(colors[i],Current.Colors[i]);
        }
        Swatch(bg,Current.Background);
        tint.Checked=Current.TintValues;
        autoGame.Checked=draft.AutoGame;
        syncing=false;
        SelectSlot(slot);
        noteError=false;
        Redraw();
    }

    void Redraw()
    {
        if (!noteError)
        {
            // A changing clock selection is informational. Only user edits change the local draft.
            var selection=readClock==null ? null : readClock();
            bool controlled=selection!=null && selection.Controlled;
            note.Text=controlled ? selection.EditorHint : hint;
            note.ForeColor=controlled ? Green : Soft;
        }
        var state=RtssFps.Status;
        bool missing=state==RtssFps.State.NotRunning;
        startRtss.Visible=missing;
        fpsStatus.Visible=!missing;
        fpsStatus.ForeColor=state==RtssFps.State.Denied || state==RtssFps.State.Unsupported ?
            Color.FromArgb(165,60,28) : Green;
        fpsStatus.Text=state==RtssFps.State.Ready ? "RTSS   •   "+DeskMetrics.Read("fps",data,DateTime.Now).Value+" FPS" :
            state==RtssFps.State.Denied ? UiLang.T("RTSS   •   Немає доступу до FPS") :
            state==RtssFps.State.Unsupported ? UiLang.T("RTSS   •   Формат даних не підтримується") :
            UiLang.T("RTSS готовий   •   Чекаю на активну гру");
        var old=canvas.Image;
        canvas.Image=DashboardArt.Render(Current,data,DateTime.Now);
        if (old!=null) old.Dispose();
    }

    int Hit(Point p)
    {
        var pt=new Point((int)Math.Floor(240.0*p.X/canvas.Width),(int)Math.Floor(240.0*p.Y/canvas.Height));
        return Array.FindIndex(DashboardArt.Areas(draft.Active), delegate(Rectangle r) { return r.Contains(pt); });
    }

    void Overlay(object sender, PaintEventArgs e)
    {
        Graphics g=e.Graphics;
        g.ScaleTransform(canvas.Width/240f,canvas.Height/240f);
        Rectangle[] areas=DashboardArt.Areas(draft.Active);
        for (int i=0;i<areas.Length;i++)
        {
            bool hidden=Current.Keys[i]=="off";
            if (!hidden && i!=selected && i!=over && origin<0) continue;
            var r=areas[i];
            r.Inflate(-1,-1);
            using (var shade=new Pen(Color.FromArgb(156,0,0,0),2.6f))
            using (var outline=new Pen(i==over ? Color.Gold : i==selected ? Color.FromArgb(74,255,207) : Color.White,1.2f))
            {
                if (i!=selected && i!=over) shade.DashStyle=outline.DashStyle=DashStyle.Dot;
                g.DrawRectangle(shade,r);
                g.DrawRectangle(outline,r);
            }
            if (hidden) {
                using (var font=new Font("Segoe UI",12,FontStyle.Bold,GraphicsUnit.Pixel))
                using (var fmt=new StringFormat { Alignment=StringAlignment.Center, LineAlignment=StringAlignment.Center }) {
                    int x=r.X+r.Width/2,y=r.Y+r.Height/2;
                    g.FillEllipse(Brushes.DimGray,x-10,y-10,20,20);
                    g.DrawString((i+1).ToString(),font,Brushes.White,x,y,fmt);
                }
            }
        }
    }
    internal DeskEditor(DeskBook original, Func<Dictionary<string,object>> getValues, Action<DeskBook> onApply,
                        Func<DeskSelection> getClock=null)
    {
        draft=original.Copy(); sample=getValues; apply=onApply; readClock=getClock;
        data=sample();
        Text=UiLang.T("MiniCast Live   •   Дизайн екрана ПК");
        StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedSingle;
        MinimizeBox=MaximizeBox=ShowInTaskbar=false;
        BackColor=Paper; ForeColor=Ink;
        Font=new Font("Segoe UI",14,FontStyle.Regular,GraphicsUnit.Pixel);
        AutoScaleMode=AutoScaleMode.None;
        ClientSize=new Size(816,566);
        AutoScroll=true;
        Caption(this,UiLang.T("Дизайн екрана"),22,12,190,48,23,true);
        for (int i=0;i<tabs.Length;i++) LayoutTab(this,i);

        var left=Put(this,new Panel { BackColor=Color.White },22,75,338,416);
        Caption(left,UiLang.T("Перегляд"),17,7,188,34,18,true);
        Caption(left,"240 × 240",229,9,92,30,14,false).TextAlign=ContentAlignment.MiddleRight;
        Put(left,canvas,17,46,304,304);
        canvas.SizeMode=PictureBoxSizeMode.StretchImage;
        canvas.AccessibleName=UiLang.T("Попередній перегляд з переставлянням показників");
        canvas.Cursor=Cursors.Hand;
        canvas.Paint+=Overlay;
        canvas.MouseDown+=delegate(object sender,MouseEventArgs e) {
            if (e.Button!=MouseButtons.Left) return;
            origin=Hit(e.Location); over=-1;
            if (origin>=0) { canvas.Capture=true; canvas.Cursor=Cursors.SizeAll; }
            SelectSlot(origin);
        };
        canvas.MouseMove+=delegate(object sender,MouseEventArgs e) {
            if (origin<0) return;
            int target=Hit(e.Location);
            if (target!=over) { over=target; canvas.Invalidate(); }
        };
        canvas.MouseUp+=delegate(object sender,MouseEventArgs e) {
            if (e.Button!=MouseButtons.Left) return;
            int start=origin, end=Hit(e.Location);
            origin=over=-1; canvas.Cursor=Cursors.Hand; canvas.Capture=false;
            MoveSlot(start,end); canvas.Invalidate();
        };
        canvas.MouseCaptureChanged+=delegate {
            if (!canvas.Capture) { origin=over=-1; canvas.Cursor=Cursors.Hand; canvas.Invalidate(); }
        };
        Put(left,autoGame,17,354,304,26);
        autoGame.Text=UiLang.T("Автоматично вмикати «Гру» за FPS");
        autoGame.Cursor=Cursors.Hand;
        tips.SetToolTip(autoGame,UiLang.T("Якщо вибраний макет не містить FPS, під час гри на екрані буде макет «Гра»."));
        autoGame.CheckedChanged+=delegate {
            if (syncing) return;
            Remember(); draft.AutoGame=autoGame.Checked; Sync(-1);
        };
        fpsStatus=Caption(left,"",17,381,304,26,14,false);
        tips.SetToolTip(fpsStatus,UiLang.T("Відкрийте гру на передньому плані. FPS з’явиться після кількох вимірювань RivaTuner."));
        Put(left,startRtss,17,381,304,26);
        startRtss.Text=UiLang.T("Запустити RivaTuner для FPS");
        startRtss.TextAlign=ContentAlignment.MiddleLeft;
        startRtss.LinkColor=startRtss.VisitedLinkColor=Green;
        startRtss.LinkClicked+=delegate {
            try {
                if (!RtssFps.Start())
                    MessageBox.Show(this,UiLang.T("Запустіть RivaTuner Statistics Server (RTSS) вручну. Для інших показників він не потрібен."),
                        UiLang.T("FPS у грі"),MessageBoxButtons.OK,MessageBoxIcon.Information);
            }
            catch (System.ComponentModel.Win32Exception ex) {
                if (ex.NativeErrorCode!=1223) MessageBox.Show(this,UiLang.T("Запустіть RivaTuner Statistics Server вручну."),UiLang.T("FPS у грі"));
            }
            catch (Exception) { MessageBox.Show(this,UiLang.T("Не вдалося відкрити RTSS. Інші показники доступні."),UiLang.T("FPS у грі")); }
        };
        var right=Put(this,new Panel { BackColor=Color.White },378,75,416,416);
        Caption(right,UiLang.T("Показники"),16,7,155,34,18,true);
        var reset=Btn(right,UiLang.T("Відновити макет"),242,7,161,34,Color.White,Green);
        tips.SetToolTip(reset,UiLang.T("Повернути початкові показники й кольори цього макета"));
        reset.Click+=delegate { Remember(); draft.Designs[draft.Active]=DeskDesign.Default(draft.Active); Sync(-1); };
        for (int i=0;i<6;i++) Row(right,i);
        Caption(right,UiLang.T("Палітра"),16,315,96,38,18,true);
        Put(right,tint,121,317,180,34);
        tint.Text=UiLang.T("Кольорові цифри");
        tint.Cursor=Cursors.Hand;
        tint.CheckedChanged+=delegate {
            if (syncing) return;
            Remember(); Current.TintValues=tint.Checked; Sync(-1);
        };
        Caption(right,UiLang.T("Тло"),306,316,42,36,14,true).TextAlign=ContentAlignment.MiddleRight;
        bg=Btn(right,"",356,320,38,30,Paper,Ink);
        bg.AccessibleName=UiLang.T("Колір тла"); bg.Click+=delegate { SetColor(-1); };
        for (int i=0;i<6;i++) Theme(right,i);
        note=Caption(this,hint,23,499,345,56,14,false);
        back=Btn(this,UiLang.T("↶  Назад"),378,507,112,42,Color.White,Green);
        back.Enabled=false;
        tips.SetToolTip(back,UiLang.T("Скасувати останню зміну  ·  Ctrl+Z"));
        back.Click+=delegate { Undo(); };
        var cancel=Btn(this,UiLang.T("Скасувати"),501,507,125,42,Color.White,Ink);
        cancel.Click+=delegate { Close(); };
        var ok=Btn(this,UiLang.T("Застосувати"),637,507,157,42,Green,Color.White);
        ok.Click+=delegate {
            for (int i=0;i<draft.Designs.Length;i++)
                if (!draft.Designs[i].Visible())
                {
                    draft.Active=i; Sync(0);
                    noteError=true;
                    note.ForeColor=Color.FromArgb(165,60,28);
                    note.Text=UiLang.T("У макеті «")+DeskDesign.Styles[i]+UiLang.T("» залиште хоча б один показник.");
                    return;
                }
            try { apply(draft.Copy()); }
            catch (Exception) {
                noteError=true;
                note.ForeColor=Color.FromArgb(165,60,28);
                note.Text=UiLang.T("Не вдалося зберегти дизайн. Перевірте доступ до папки MiniCast у LocalAppData.");
                return;
            }
            accepted=true;
            Close();
        };
        CancelButton=cancel;
        KeyPreview=true;
        KeyDown+=delegate(object sender,KeyEventArgs e) {
            if (e.Control && e.KeyCode==Keys.Z) { e.SuppressKeyPress=true; Undo(); }
        };
        Sync(-1);
        refresh.Interval=1000;
        refresh.Tick+=delegate { data=sample(); Redraw(); };
        Shown+=delegate { refresh.Start(); Focus(); };
        FormClosing+=delegate(object sender,FormClosingEventArgs e) {
            if (!accepted && e.CloseReason==CloseReason.UserClosing && undo.Count>0 &&
                MessageBox.Show(this,UiLang.T("Закрити редактор без збереження змін?"), UiLang.T("Дизайн екрана"),
                  MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
                e.Cancel=true;
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) {
            refresh.Dispose(); tips.Dispose();
            var old=canvas.Image; canvas.Image=null;
            if (old!=null) old.Dispose();
        }
        base.Dispose(disposing);
    }
}
