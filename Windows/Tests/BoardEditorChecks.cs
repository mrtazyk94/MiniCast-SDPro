using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// Hidden control tree, synthetic data and a simulated device. No I/O without a screenshot directory.
internal static class BoardEditorChecks
{
    static int checks;
    static void Check(bool pass,string label){if(!pass)throw new Exception(label);checks++;}
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Instance;
    static T Read<T>(BoardEditor ui,string key){
        return (T)typeof(BoardEditor).GetField(key,Flags).GetValue(ui);
    }
    static void Call(BoardEditor ui,string method,params object[] args){
        typeof(BoardEditor).GetMethod(method,Flags).Invoke(ui,args);
    }
    static MixBoard Board(BoardEditor ui){return Read<MixBoard>(ui,"draft");}
    static string Json(MixBoard board){return new JavaScriptSerializer().Serialize(board);}
    static void Drag(BoardEditor ui,int x,int y,int toX,int toY){
        var p=Read<PictureBox>(ui,"canvas");
        var a=new MouseEventArgs(MouseButtons.Left,1,x,y,0);
        var b=new MouseEventArgs(MouseButtons.Left,1,toX,toY,0);
        Call(ui,"StartGesture",p,a);Call(ui,"MoveGesture",p,b);Call(ui,"EndGesture",p,b);
        Check(Board(ui).Valid(),"Invalid board after drag");
    }
    static Button Find(Control host,string label){
        foreach(Control c in host.Controls){
            if(c is Button && c.Text==label)return (Button)c;
            var next=Find(c,label);if(next!=null)return next;
        }
        return null;
    }
    static void ScreenShot(BoardEditor ui,string path){
        if(path==null)return;
        using(var picture=new Bitmap(ui.Width,ui.Height)){
            ui.DrawToBitmap(picture,new Rectangle(0,0,picture.Width,picture.Height));
            // WM_PRINT skips the text of a hidden owner-drawn combo box.
            // Ask the live renderer to paint the selected value.
            using(var g=Graphics.FromImage(picture)){
                var box=Read<ComboBox>(ui,"metric");
                var p=box.PointToScreen(Point.Empty);
                var origin=ui.Parent.PointToScreen(ui.Bounds.Location);
                var bounds=new Rectangle(p.X-origin.X+2,p.Y-origin.Y+2,box.Width-21,box.Height-4);
                var args=new DrawItemEventArgs(g,box.Font,bounds,box.SelectedIndex,DrawItemState.ComboBoxEdit);
                typeof(ComboBox).GetMethod("OnDrawItem",Flags).Invoke(box,new object[]{args});
            }
            picture.Save(path,ImageFormat.Png);
        }
    }
    static void Test(bool english,string directory){
        UiLang.Choose(english);
        string file=directory==null?null:Path.Combine(directory,"builder-"+(english?"en":"uk")+".png");
        var source=MixBoard.Defaults();
        string before=Json(source);
        MixBoard saved=null;
        int sent=0;
        var loaded=MixBoard.Preset(1);
        using(var surface=new Panel{Width=1200,Height=800})
        using(var ui=new BoardEditor(source,delegate{return new Dictionary<string,object>();},b=>saved=b,
            delegate(Form owner,MixPage active,Action<MixPage> load){
                Check(owner==uiOwner,"Wrong owner");sent++;
                active.Tiles[0].Key="invalid";
                load(loaded);
            })){
            uiOwner=ui;
            ui.TopLevel=false;surface.Controls.Add(ui);surface.CreateControl();ui.Visible=true;
            var metric=Read<ComboBox>(ui,"metric");
            var tabs=Read<Button[]>(ui,"tabs");
            var enable=Read<CheckBox>(ui,"enable");
            var undo=Read<Button>(ui,"undoButton");var redo=Read<Button>(ui,"redoButton");
            var add=Read<Button>(ui,"add");var remove=Read<Button>(ui,"remove");
            var commit=Read<Button>(ui,"commit");
            Check(Json(Board(ui))==before&&!enable.Checked&&!undo.Enabled,"Defaults");
            Read<Button>(ui,"example").PerformClick();
            Check(Read<bool>(ui,"demo") && !undo.Enabled,"Sample is preview-only");
            enable.Checked=true;
            ScreenShot(ui,file);
            Check(Board(ui).Enabled&&!source.Enabled,"Saved setting is isolated");
            Check(metric.Items.Count==MixBoard.Keys.Length,"All metrics");
            for(int i=0;i<metric.Items.Count;i++){
                metric.SelectedIndex=i;
                Check(Board(ui).Current.Tiles[0].Key==MixBoard.Keys[i]&&Board(ui).Valid(),"Metric "+i);
            }
            Call(ui,"Template",0);
            var page=Board(ui).Current;
            // Swap the 3x1 clock with the 1x1 date.
            Drag(ui,45,45,303,45);
            Check(page.Tiles[0].X==3 && page.Tiles[0].W==1 && page.Tiles[1].W==3,"Swap");
            undo.PerformClick();
            Check(Board(ui).Current.Tiles[0].W==3 && redo.Enabled,"Undo swap");
            redo.PerformClick();
            Check(Board(ui).Current.Tiles[1].W==3,"Redo swap");
            undo.PerformClick();
            Drag(ui,258,82,122,60);
            Check(Board(ui).Current.Tiles[0].W==2,"Resize via handle");
            var reduced=Json(Board(ui));
            Drag(ui,170,80,346,135);
            Check(Json(Board(ui))==reduced,"Reject overlap");
            Drag(ui,190,43,190,43);
            Check(Board(ui).Current.Tiles.Length==9&&Board(ui).Current.Tiles[8].X==2,"Add empty");
            remove.PerformClick();
            Check(Board(ui).Current.Tiles.Length==8,"Delete");
            add.PerformClick();
            Check(Board(ui).Current.Tiles.Length==9,"Add via button");
            Call(ui,"Template",3);
            Check(!remove.Enabled && add.Enabled && Board(ui).Current.Tiles[0].W==4,"Single tile");
            add.PerformClick();
            Check(Board(ui).Current.Tiles.Length==2&&Board(ui).Current.Tiles[1].X==2,"Split");
            Call(ui,"Step",3,-1);Call(ui,"Step",1,1);
            Check(Board(ui).Current.Tiles[1].H==3&&Board(ui).Current.Tiles[1].Y==1,"Manual size and move");
            Call(ui,"ChangeColor",false,0x112233);Call(ui,"ChangeColor",true,0x112244);
            Read<Button[]>(ui,"styles")[2].PerformClick();
            Check(Board(ui).Current.Tiles[1].Color==0x112233&&Board(ui).Current.Background==0x112244&&
                Board(ui).Current.Tiles[1].Style==2,"Tile color, background, style");
            tabs[2].PerformClick();Call(ui,"Palette",2);
            Check(Board(ui).Active==2&&Board(ui).Current.Background==DeskDesign.Palettes[2][0],"Screen palette");
            tabs[0].PerformClick();
            var prior=Json(Board(ui));
            var onClock=Find(ui,english?"On clock":"На годинник");
            onClock.PerformClick();
            loaded.Tiles[0].Key="off";
            Check(sent==1&&Board(ui).Current.Tiles[0].Key=="analog"&&Board(ui).Valid(),"Standalone copy");
            undo.PerformClick();
            Check(Json(Board(ui))==prior,"Undo receive");
            commit.PerformClick();
            Check(saved!=null && saved.Valid() && saved.Enabled && Json(saved)==prior && Json(source)==before,"Save isolated");
        }
        uiOwner=null;
    }
    static BoardEditor uiOwner;
    [STAThread] static void Main(string[] args){
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string directory=args.Length==1 ? args[0] : null;
        Test(false,directory);Test(true,directory);
        Console.WriteLine("PASS {0} bilingual screen builder checks.",checks);
    }
}
