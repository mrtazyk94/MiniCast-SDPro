using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

internal sealed class EditorChecks
{
    static int checks;
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); checks++; }
    static T Find<T>(DeskEditor editor,string field)
    {
        return (T)typeof(DeskEditor).GetField(field,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(editor);
    }
    static void Click(Control root,string text)
    {
        foreach (Control c in root.Controls)
            if (c is Button && (c.Text==text || c.AccessibleName==text)) { ((Button)c).PerformClick(); return; }
        throw new Exception("Button not found " + text);
    }

    [STAThread] static void Main()
    {
        Application.EnableVisualStyles();
        var original=DeskBook.Defaults();
        var clock=new DeskSelection(2,0);
        DeskBook result=null;
        int saved=0;
        using (var surface=new Panel())
        using (var ui=new DeskEditor(original,delegate { return new Dictionary<string,object>(); },
            delegate(DeskBook b) { result=b; saved++; },delegate { return clock; }))
        {
            ui.TopLevel=false; surface.Controls.Add(ui); surface.CreateControl(); ui.Visible=true;
            var p=Find<ComboBox[]>(ui,"picks");
            var canvas=Find<PictureBox>(ui,"canvas");
            var d=Find<DeskBook>(ui,"draft");
            var note=Find<Label>(ui,"note");
            var redraw=typeof(DeskEditor).GetMethod("Redraw",BindingFlags.Instance|BindingFlags.NonPublic);
            Check(d.Active==0 && d.AutoGame && note.Text==clock.EditorHint && note.Text.Contains("Фокус"),
                "Clock selection shown without changing draft");
            clock=DeskSelection.Local;
            redraw.Invoke(ui,null);
            Check(!note.Text.Contains("Керує годинник") && d.Active==0,"Restore local hint");
            for(int i=0;i<DeskDesign.Styles.Length;i++){
                Click(ui,DeskDesign.Styles[i]);
                Check(d.Active==i,"Switch "+i);
                for(int j=0;j<6;j++){
                    Check(p[j].Items.Count==DeskMetrics.Keys.Length && p[j].Text==DeskMetrics.Titles[Array.IndexOf(DeskMetrics.Keys,d.Current.Keys[j])],"Choice "+j);
                    Rectangle box=DashboardArt.Areas(i)[j];
                    var pt=new Point((box.Left+box.Width/2)*canvas.Width/240,(box.Top+box.Height/2)*canvas.Height/240);
                    int hit=(int)typeof(DeskEditor).GetMethod("Hit",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ui,new object[] { pt });
                    Check(hit==j,"Hit "+i+"/"+j);
                }
            }
            var rows=Find<Panel[]>(ui,"rows");
            var tint=Find<CheckBox>(ui,"tint");
            var gameSwitch=Find<CheckBox>(ui,"autoGame");
            Check(gameSwitch.Checked && d.AutoGame,"Automatic game mode by default");
            gameSwitch.Checked=false;
            Check(!d.AutoGame && original.AutoGame,"Draft game toggle only");
            Click(ui,"↶  Назад");
            Check(gameSwitch.Checked && d.AutoGame,"Undo automatic switch");
            foreach(Control child in tint.Parent.Controls)
                if (child!=tint) Check(!child.Bounds.IntersectsWith(tint.Bounds),"Color digits checkbox overlap");
            Check(p[0].DropDownHeight>p[0].ItemHeight*p[0].Items.Count,"Make space for full list");
            Check(d.Active==4 && p[0].Text=="FPS у грі","FPS in the game layout");
            Click(rows[0],"↓");
            Check(d.Current.Keys[1]=="fps" && d.Current.Colors[1]==original.Designs[4].Colors[0],"Move FPS");
            Click(ui,"Орбіта");
            p[0].SelectedIndex=Array.IndexOf(DeskMetrics.Keys,"netOut");
            Click(rows[0],"↓");
            Check(d.Current.Keys[1]=="netOut" && d.Current.Colors[1]==original.Designs[3].Colors[0],"Swap");
            Click(ui,"↶  Назад");
            Check(d.Current.Keys[0]=="netOut" && d.Current.Colors[0]==original.Designs[3].Colors[0],"Undo");
            tint.Checked=true;
            Click(rows[0].Parent,"Палітра «Папір»");
            Check(d.Current.TintValues && d.Current.Background==DeskDesign.Palettes[4][0],"Palette");
            Click(ui,"Пульс");
            Check(!tint.Checked && d.Current.Keys[0]=="time" && d.Designs[3].TintValues,"Independent settings");
            p[0].SelectedIndex=0;
            Check(d.Current.Keys[0]=="off" && original.Current.Keys[0]=="time","Hide and isolation");
            Click(rows[0].Parent,"Відновити макет");
            Check(d.Current.Keys[0]=="time","Reset");
            p[0].SelectedIndex=Array.IndexOf(DeskMetrics.Keys,"fps");
            Check(d.Current.Keys[0]=="fps" && p[0].Text=="FPS у грі","FPS in a custom layout");
            Click(ui,"Фокус");
            for (int j=0;j<6;j++) p[j].SelectedIndex=0;
            Click(ui,"Застосувати");
            Check(saved==0 && !ui.IsDisposed && !d.Current.Visible(),"Refuse blank layout");
            string error=note.Text;
            clock=new DeskSelection(3,1);
            redraw.Invoke(ui,null);
            Check(note.Text==error && d.Active==2,"Clock update preserves validation message and selected local tab");
            p[0].SelectedIndex=1;
            gameSwitch.Checked=false;
            Check(note.Text==clock.EditorHint && !d.AutoGame && d.Active==2,
                "Remote clock change while editing preserves local toggle");
            Click(ui,"Застосувати");
            Check(saved==1 && result.Active==2 && result.Valid() && !result.AutoGame && result.Current.Keys[0]=="cpuTemp","Applied");
            Check(result.Designs[3].TintValues && result.Designs[3].Keys[0]=="netOut" &&
                original.Designs[3].Keys[0]=="cpu" && original.Active==0,"Save all and no source corruption");
            Check(result.Designs[0].Keys[0]=="fps" && result.Designs[4].Keys[1]=="fps" &&
                original.Designs[4].Keys[0]=="fps","Save FPS independently in multiple layouts");
        }
        Console.WriteLine("PASS {0} editor checks.",checks);
    }
}
