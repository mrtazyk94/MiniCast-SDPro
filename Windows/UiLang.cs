using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

[assembly: AssemblyTitle("MiniCast Live")]
[assembly: AssemblyProduct("MiniCast Live")]
[assembly: AssemblyVersion("0.11.0.0")]
[assembly: AssemblyFileVersion("0.11.0.0")]
[assembly: AssemblyInformationalVersion("0.11.0")]

internal static partial class UiLang
{
    static volatile bool english;
    static string preference;
    internal static bool English {get {return english;}}
    internal static string Text(string uk,string en){return english?en:uk;}
    internal static string T(string original)
    {
        string translation;
        return english && original!=null && EnglishText.TryGetValue(original,out translation) ? translation : original;
    }

    // Cached bilingual options. Indices and wire keys never change.
    internal sealed class Names
    {
        readonly string[] uk,en;
        internal Names(string[] items)
        {
            uk=items;
            en=Array.ConvertAll(items,delegate(string item){
                string label;
                return EnglishText.TryGetValue(item,out label)?label:item;
            });
        }
        internal string[] Current {get{return english?en:uk;}}
    }

    internal static void Start(string localAppData)
    {
        english=false;
        preference=null;
        try
        {
            if(String.IsNullOrEmpty(localAppData)||!Path.IsPathRooted(localAppData))return;
            preference=Path.Combine(localAppData,"MiniCast","language.txt");
            var f=new FileInfo(preference);
            if(f.Exists && f.Length<=16)
                english=File.ReadAllText(preference,Encoding.UTF8).Trim()=="en";
        }
        catch(Exception){english=false;}
    }
    internal static bool Choose(bool useEnglish)
    {
        english=useEnglish;
        string temp=null;
        try
        {
            if(preference==null)return false;
            Directory.CreateDirectory(Path.GetDirectoryName(preference));
            temp=preference+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllText(temp,useEnglish?"en":"uk",Encoding.ASCII);
            if(File.Exists(preference))File.Replace(temp,preference,null);
            else File.Move(temp,preference);
            return true;
        }
        catch(Exception){return false;}
        finally
        {
            if(temp!=null)try{if(File.Exists(temp))File.Delete(temp);}catch(Exception){}
        }
    }

    // Update only UI labels. In particular, never touch editable combo boxes,
    // text inputs, source lists, profiles, network names, or their contents.
    static string Relabel(string value)
    {
        if(String.IsNullOrEmpty(value))return value;
        if(english)return T(value);
        foreach(var pair in EnglishText)if(pair.Value==value)return pair.Key;
        return value;
    }
    internal static void UpdateLabels(Control parent)
    {
        if(parent is ButtonBase || parent is Label || parent is Form)
            parent.Text=Relabel(parent.Text);
        if(!String.IsNullOrEmpty(parent.AccessibleName))
            parent.AccessibleName=Relabel(parent.AccessibleName);
        var list=parent as ComboBox;
        if(list!=null && list.DropDownStyle==ComboBoxStyle.DropDownList)
        {
            int chosen=list.SelectedIndex;
            list.BeginUpdate();
            try{
                for(int i=0;i<list.Items.Count;i++)list.Items[i]=Relabel((string)list.Items[i]);
                list.SelectedIndex=chosen;
            }
            finally {list.EndUpdate();}
        }
        if(parent.HasChildren)foreach(Control child in parent.Controls)UpdateLabels(child);
    }

    internal static void SelectorLabel(Button button,bool full)
    {
        button.AccessibleName=Text("Мова / Language","Language / Мова");
        button.Text=full?Text("УКР  /  English  ▾","EN  /  Українська  ▾"):Text("УКР ▾","EN ▾");
    }
    internal static void Selector(Button button, Action onChange, bool full)
    {
        var menu=new ContextMenuStrip();
        var uk=new ToolStripMenuItem("Українська");
        var en=new ToolStripMenuItem("English");
        menu.Items.Add(uk);menu.Items.Add(en);
        Action sync=delegate{
            uk.Checked=!english;
            en.Checked=english;
            SelectorLabel(button,full);
        };
        Action<bool> choose=delegate(bool next){
            if(english==next)return;
            bool saved=Choose(next);
            sync();
            onChange();
            if(!saved)MessageBox.Show(button.FindForm(),Text(
                "Мову змінено для цього сеансу. Перевірте доступ до LocalAppData, щоб зберегти вибір.",
                "Language changed for this session. Check access to LocalAppData to save your choice."),
                "MiniCast Live",MessageBoxButtons.OK,MessageBoxIcon.Information);
        };
        uk.Click+=delegate{choose(false);};
        en.Click+=delegate{choose(true);};
        sync();
        button.Click+=delegate{sync();menu.Show(button,0,button.Height);};
        button.Disposed+=delegate{menu.Dispose();};
    }
}
