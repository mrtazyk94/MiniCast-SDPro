package ua.minicast;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.DialogInterface;
import android.content.Intent;
import android.content.SharedPreferences;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.view.WindowManager;
import android.window.OnBackInvokedCallback;
import android.window.OnBackInvokedDispatcher;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.util.ArrayDeque;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import static ua.minicast.Lang.text;

/** A draft is always independent from both the saved phone copy and the PC.
 * Only explicit Apply uploads anything. Desktop sessions never enter storage. */
public final class PcEditorActivity extends Activity implements DesktopLink.Events {
    private static final int OPEN=811,CREATE=812;
    private static final String LOCAL="layouts.v2";
    private final ExecutorService files=Executors.newSingleThreadExecutor();
    private final ArrayDeque<PcBook> undo=new ArrayDeque<>();
    private PcEditorView view;
    private BoardSync boardSync;
    private SharedPreferences prefs;
    private DesktopLink link;
    private AlertDialog dialog;
    private PcBook book=new PcBook();
    private String baseline=book.toJson(),local,remote,pcName,sending,exporting;
    private int selected=-1;
    private boolean clock,writing,closing;

    @Override protected void onCreate(Bundle state){
        super.onCreate(state);
        Lang.init(this);
        prefs=getSharedPreferences("pc-layouts",MODE_PRIVATE);
        try{
            String data=prefs.getString(LOCAL,null);
            if(data!=null){
                book=PcBook.fromJson(data);
                baseline=local=book.toJson();
            }
        }catch(IllegalArgumentException|ClassCastException invalid){local=null;}
        if(state!=null){
            try{
                book=PcBook.fromJson(state.getString("draft"));
                baseline=PcBook.fromJson(state.getString("baseline")).toJson();
                if(state.containsKey("export"))exporting=PcBook.fromJson(state.getString("export")).toJson();
            }catch(IllegalArgumentException ignored){}
        }
        String ip=getIntent().getStringExtra("ip"),unit=getIntent().getStringExtra("unit");
        clock=ip!=null&&MainActivity.privateIp(ip)&&PanelPolicy.unit(unit);
        link=new DesktopLink(this,clock?ip:"",clock?unit:"",this);
        boardSync=new BoardSync(this,clock?ip:"",clock?unit:"");
        view=new PcEditorView(this);
        sync();
        view.tab(state!=null?state.getBoolean("grid"):book.board==null||book.board.enabled);
        if(Build.VERSION.SDK_INT>=33)Back.register(this);
        view.note(local==null?text("Ескіз показує умовні значення.","Preview uses sample values."):
                text("Завантажено копію з телефона.","Opened the phone copy."),false);
    }
    @Override protected void onSaveInstanceState(Bundle out){
        out.putBoolean("grid",view.gridVisible());
        out.putString("draft",book.toJson());out.putString("baseline",baseline);
        if(exporting!=null)out.putString("export",exporting);
        super.onSaveInstanceState(out);
    }
    private static final class Back {
        static void register(final PcEditorActivity activity){
            activity.getOnBackInvokedDispatcher().registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_DEFAULT,
                    new OnBackInvokedCallback(){@Override public void onBackInvoked(){activity.leave();}});
        }
    }
    @Override public void onBackPressed(){leave();}
    @Override protected void onDestroy(){
        closing=true;
        if(dialog!=null)dialog.dismiss();
        files.shutdown();
        if(link!=null)link.disconnect();
        if(boardSync!=null)boardSync.close();
        super.onDestroy();
    }
    private boolean live(){return !closing&&!isFinishing()&&!isDestroyed();}
    private boolean changed(String snapshot){
        return !snapshot.equals(baseline)&&!snapshot.equals(local)&&!snapshot.equals(remote);
    }
    private void session(){
        String json=book.toJson();
        view.session(pcName,changed(json),!json.equals(remote),local!=null,writing||sending!=null,clock);
    }
    private void sync(){
        view.sync(book,selected,!undo.isEmpty());
        session();
    }
    private void remember(){
        if(undo.size()==60)undo.removeFirst();
        undo.addLast(book);
    }
    private void edit(PcBook next,int slot){
        if(!next.toJson().equals(book.toJson())){
            remember();book=next;
        }
        selected=slot;sync();
        view.note(changed(book.toJson())?text("Є незбережені зміни.","Unsaved changes."):
                text("Змін для збереження немає.","No unsaved changes."),false);
    }
    void swap(int a,int b){
        if(a<0||b<0||a>=6||b>=6||a==b)return;
        PcBook next=book.copy();next.current().swap(a,b);edit(next,b);
    }
    void editBoard(PcBoard board){
        PcBook next=book.copy();next.board=board;
        edit(next,-1);
    }
    void onClock(PcBoard board){
        if(writing||sending!=null)return;
        final int n=board.active;
        final PcBook snapshot=book;
        boardSync.open(board.current().copy(),loaded->{
            if(!live()||loaded==null)return;
            if(snapshot!=book){
                view.note(text("Макет змінився. Відкрийте сторінку годинника знову.",
                        "Your draft changed. Open the clock page again."),true);
                return;
            }
            try{loaded.check();}
            catch(IllegalArgumentException invalid){
                view.note(text("Годинник надіслав несумісний макет.","The clock sent an incompatible page."),true);
                return;
            }
            PcBoard next=board.copy();
            next.pages[n]=loaded.copy();editBoard(next);
            view.tab(true);view.top();
            view.note(text("Циферблат із годинника відкрито в редакторі.","Clock face loaded into the editor."),false);
        });
    }
    private void leave(){
        if(sending!=null||writing){
            view.note(text("Дочекайтеся завершення збереження.","Wait for saving to finish."),true);return;
        }
        if(!changed(book.toJson())){finish();return;}
        confirm(text("Вийти без збереження?","Discard unsaved edits?"),
                text("Незбережені зміни в макетах буде втрачено.","Unsaved layout changes will be lost."),
                text("Вийти","Discard"),new Runnable(){public void run(){finish();}});
    }
    void show(AlertDialog.Builder builder){
        if(dialog!=null)dialog.dismiss();
        dialog=builder.create();
        dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        dialog.show();
    }
    void confirm(String title,String message,String yes,final Runnable run){
        show(new AlertDialog.Builder(this).setTitle(title).setMessage(message)
                .setNegativeButton(text("Скасувати","Cancel"),null)
                .setPositiveButton(yes,new DialogInterface.OnClickListener(){
                    @Override public void onClick(DialogInterface d,int i){if(live())run.run();}
                }));
    }
    void boardColor(String title,int current,PcColor.OnColor result){
        if(dialog!=null)dialog.dismiss();
        PcBook snapshot=book;
        dialog=new PcColor(this,title,current,color->{
            if(live()&&snapshot==book)result.chosen(color);
        }).dialog;
    }
    private void chooseMetric(final int slot){
        final PcBook original=book;
        selected=slot;sync();
        show(new AlertDialog.Builder(this).setTitle(text("Позиція ","Slot ")+(slot+1))
                .setSingleChoiceItems(view.metrics,PcBook.metric(book.current().keys[slot]),new DialogInterface.OnClickListener(){
                    @Override public void onClick(DialogInterface d,int which){
                        if(!live()||book!=original)return;
                        d.dismiss();
                        PcBook next=book.copy();
                        next.current().keys[slot]=PcBook.METRICS[which];
                        if(next.current().visible()==0){
                            view.note(text("Залиште хоча б один показник.","Keep at least one reading visible."),true);
                            return;
                        }
                        edit(next,slot);
                    }
                }).setNegativeButton(text("Скасувати","Cancel"),null));
    }
    private void chooseColor(final int slot){
        final PcBook original=book;
        selected=slot;sync();
        String title=slot<0?text("Колір тла","Background color"):
                (slot+1)+"  ·  "+view.metrics[PcBook.metric(book.current().keys[slot])];
        int current=slot<0?book.current().background:book.current().colors[slot];
        if(dialog!=null)dialog.dismiss();
        dialog=new PcColor(this,title,current,new PcColor.OnColor(){
            @Override public void chosen(int color){
                if(!live()||book!=original)return;
                PcBook next=book.copy();
                if(slot<0)next.current().background=color;
                else next.current().colors[slot]=color;
                edit(next,slot);
            }
        }).dialog;
    }

    void action(String tag){
        if(!live())return;
        if("back".equals(tag)){leave();return;}
        if("tabBoard".equals(tag)||"tabClassic".equals(tag)){
            view.tab("tabBoard".equals(tag));view.top();
            return;
        }
        if(tag.startsWith("board.")){view.board.action(tag.substring(6));return;}
        if("undo".equals(tag)){
            if(!undo.isEmpty()){
                book=undo.removeLast();selected=-1;sync();
                view.note(text("Останню зміну скасовано.","Last change undone."),false);
            }
            return;
        }
        if("connect".equals(tag)){connect();return;}
        if("save".equals(tag)){if(pcName!=null)apply();else saveLocal();return;}
        if("localSave".equals(tag)){saveLocal();return;}
        if("localLoad".equals(tag)){if(local!=null)replace(local,text("копією з телефона","the phone copy"));return;}
        if("import".equals(tag)||"export".equals(tag)){picker("export".equals(tag));return;}
        if("background".equals(tag)){chooseColor(-1);return;}
        if("default".equals(tag)){
            final int index=book.active;
            confirm(text("Відновити макет?","Reset layout?"),
                    text("Повернути початкові показники й кольори для «","Restore the default readings and colors for “")
                            +view.styles[index]+text("»?","”?"),
                    text("Відновити","Reset"),new Runnable(){
                        @Override public void run(){
                            PcBook next=book.copy();next.designs[index]=new PcBook.Design(index);edit(next,-1);
                        }
                    });
            return;
        }
        PcBook next=book.copy();
        if("tint".equals(tag)){next.current().tint=!next.current().tint;edit(next,selected);return;}
        if("game".equals(tag)){next.autoGame=!next.autoGame;edit(next,selected);return;}
        int n=tag.charAt(tag.length()-1)-'0';
        if(n<0||n>=6)return;
        if(tag.startsWith("slot")){selected=selected==n?-1:n;sync();view.top();}
        else if(tag.startsWith("style")){next.active=n;edit(next,-1);}
        else if(tag.startsWith("metric"))chooseMetric(n);
        else if(tag.startsWith("color"))chooseColor(n);
        else if(tag.startsWith("up"))swap(n,n-1);
        else if(tag.startsWith("down"))swap(n,n+1);
        else if(tag.startsWith("theme")){next.current().theme(n);edit(next,selected);}
    }

    private void connect(){
        if(sending!=null||writing)return;
        if(pcName!=null){
            link.disconnect();remote=pcName=null;session();
            view.note(text("Від’єднано. Макети залишилися в редакторі.","Disconnected. Layouts remain in the editor."),false);
        }else if(clock){
            view.note(text("Виберіть ПК у мережі годинника.","Choose a PC on the clock’s network."),false);
            link.connect();
        }else{
            show(new AlertDialog.Builder(this).setTitle(text("Підключення ПК","Connect a PC"))
                    .setMessage(text("Збережіть макети на телефоні. Відкрийте налаштування годинника, виберіть «ПК і гра» і натисніть «Конструктор і макети ПК». Запустіть MiniCast Live 0.11 на ПК у тій самій мережі.",
                            "Save the phone copy, then open the clock settings. Go to PC & game and tap “Builder & PC layouts”. Start MiniCast Live 0.11 on the PC on the same network."))
                    .setPositiveButton(text("Зрозуміло","OK"),null));
        }
    }
    private static String deviceName(String value){
        if(value==null)return text("ПК","PC");
        String name=value.replaceAll("[\\p{Cc}\\p{Cf}\\p{Zl}\\p{Zp}]","").trim();
        return name.isEmpty()?text("ПК","PC"):name.substring(0,Math.min(name.length(),64));
    }
    @Override public void loaded(String json,String name){
        if(!live())return;
        final PcBook incoming;
        try{incoming=PcBook.fromJson(json);}
        catch(IllegalArgumentException e){
            link.disconnect();pcName=remote=sending=null;session();
            view.note(text("ПК надіслав несумісний набір макетів.","This PC sent an incompatible layout set."),true);return;
        }
        pcName=deviceName(name);remote=incoming.toJson();sending=null;
        String current=book.toJson();
        boolean protect=changed(current)||local!=null||!current.equals(new PcBook().toJson());
        if(!protect||current.equals(remote)){openPC(incoming);return;}
        session();
        view.note(text("Залишено макети телефона. Зміни на ПК потребують підтвердження.",
                "Keeping phone layouts. Applying to the PC requires confirmation."),false);
        show(new AlertDialog.Builder(this).setTitle(text("Які макети редагувати?","Which layouts do you want to edit?"))
                .setMessage(text("На ПК «","The layouts on “")+pcName+
                        text("» інші макети. Завантаження замінить усі макети й власні сторінки в редакторі. Копія на телефоні збережеться.",
                                "” differ. Loading replaces all layouts and custom pages in the editor. The saved phone copy is preserved."))
                .setNegativeButton(text("Залишити мої","Keep mine"),null)
                .setPositiveButton(text("Завантажити з ПК","Load from PC"),new DialogInterface.OnClickListener(){
                    @Override public void onClick(DialogInterface d,int which){if(live()&&remote!=null)openPC(incoming);}
                }));
    }
    private void openPC(PcBook incoming){
        if(!book.toJson().equals(incoming.toJson()))remember();
        book=incoming;selected=-1;baseline=book.toJson();sync();view.top();
        if(book.board!=null&&book.board.enabled)view.tab(true);
        view.note(text("Макети завантажено з ПК.","Layouts loaded from the PC."),false);
    }
    private void apply(){
        if(sending!=null||writing)return;
        if(!link.connected()){closed(text("З’єднання втрачено. Під’єднайте ПК ще раз.","Connection lost. Connect the PC again."));return;}
        // DesktopLink asks whether to write the PC settings only or also switch
        // the clock to this PC. Its cancel callback keeps the connection open.
        sending=book.toJson();session();
        view.note(text("Очікуємо підтвердження запису.","Waiting for save confirmation."),false);
        link.save(sending);
    }
    @Override public void saved(String name){
        if(!live()||sending==null)return;
        pcName=deviceName(name);baseline=remote=sending;sending=null;session();
        view.note(text("Макети збережено на ПК.","Layouts saved on the PC."),false);
    }
    @Override public void closed(String message){
        if(!live())return;
        sending=null;
        boolean disconnected=!link.connected();
        if(disconnected)remote=pcName=null;
        session();
        view.note(message==null||message.isEmpty()?(disconnected?text("ПК від’єднано.","PC disconnected."):
                text("Запис скасовано.","Save cancelled.")):message,disconnected);
    }

    private void replace(final String json,String origin){
        if(book.toJson().equals(json)){
            view.note(text("Ці макети вже відкрито.","These layouts are already open."),false);
            return;
        }
        confirm(text("Відкрити набір макетів?","Open layout set?"),
                text("Замінити вміст редактора ","Replace the current layouts with ")+origin+
                        text("? На ПК нічого не зміниться.","? The PC will not be changed."),
                text("Відкрити","Open"),new Runnable(){
                    @Override public void run(){
                        edit(PcBook.fromJson(json),-1);view.top();
                        if(book.board!=null&&book.board.enabled)view.tab(true);
                        view.note(text("Макети відкрито в редакторі.","Layouts opened in the editor."),false);
                    }
                });
    }
    private void saveLocal(){
        if(writing||sending!=null)return;
        final String snapshot=book.toJson();
        if(snapshot.equals(local)){view.note(text("Ця копія вже на телефоні.","Already saved on this phone."),false);return;}
        if(local==null){transfer(null,snapshot);return;}
        confirm(text("Оновити копію на телефоні?","Update phone copy?"),
                text("Замінити всі макети й власні сторінки на телефоні? Налаштування ПК залишаться без змін.",
                        "Replace all layouts and custom pages on this phone? PC settings will stay the same."),
                text("Зберегти","Save"),new Runnable(){@Override public void run(){transfer(null,snapshot);}});
    }

    private void picker(boolean save){
        if(writing||sending!=null)return;
        Intent picker=new Intent(save?Intent.ACTION_CREATE_DOCUMENT:Intent.ACTION_OPEN_DOCUMENT);
        picker.addCategory(Intent.CATEGORY_OPENABLE);
        if(save){
            exporting=book.toJson();
            picker.setType("application/json");
            picker.putExtra(Intent.EXTRA_TITLE,book.board==null?"MiniCast-Layouts-v2.json":"MiniCast-Layouts-v3.json");
        }else{
            picker.setType("*/*");
            picker.putExtra(Intent.EXTRA_MIME_TYPES,new String[]{"application/json","text/plain","application/octet-stream"});
        }
        try{startActivityForResult(picker,save?CREATE:OPEN);}
        catch(RuntimeException notFound){
            exporting=null;
            view.note(text("Не вдалося відкрити вибір файлів Android.","Android’s document picker is unavailable."),true);
        }
    }
    @Override protected void onActivityResult(int code,int result,Intent data){
        super.onActivityResult(code,result,data);
        if(code!=CREATE&&code!=OPEN)return;
        String snapshot=code==CREATE?exporting:null;
        exporting=null;
        if(result!=RESULT_OK||data==null||writing||!live())return;
        Uri uri=data.getData();
        if(uri==null||!"content".equals(uri.getScheme())||(code==CREATE&&snapshot==null)){
            view.note(text("Не вдалося відкрити файл.","Unable to open the file."),true);
            return;
        }
        transfer(uri,snapshot);
    }

    // Only JSON, never credentials, device identifiers, addresses or pairing state.
    // URI grants are transient. The reader stops after 16 KiB, even for pipes.
    private void transfer(final Uri uri,final String snapshot){
        writing=true;session();
        view.note(snapshot==null?text("Перевіряємо файл…","Checking file…"):text("Зберігаємо…","Saving…"),false);
        files.execute(new Runnable(){@Override public void run(){
            String value=null;
            try{
                if(uri==null){
                    if(prefs.edit().putString(LOCAL,snapshot).commit())value=snapshot;
                }else if(snapshot==null){
                    try(InputStream input=getContentResolver().openInputStream(uri)){
                        if(input==null)throw new IOException();
                        value=PcBook.read(input).toJson();
                    }
                }else{
                    try(OutputStream out=getContentResolver().openOutputStream(uri,"wt")){
                        if(out==null)throw new IOException();
                        out.write(snapshot.getBytes(StandardCharsets.UTF_8));
                    }
                    value=snapshot;
                }
            }catch(IOException|RuntimeException failed){value=null;}
            final String result=value;
            runOnUiThread(new Runnable(){@Override public void run(){
                if(!live())return;
                writing=false;
                if(result==null){
                    view.note(snapshot==null?text("Потрібен файл MiniCast v2 або v3 до 16 КіБ.",
                            "Choose a valid MiniCast v2 or v3 file up to 16 KiB."):
                            text("Не вдалося зберегти копію.","Could not save the copy."),true);
                }else if(snapshot==null){
                    view.note(text("Файл перевірено.","File validated."),false);
                    replace(result,text("макетами з файла","the layouts from the file"));
                }else{
                    baseline=result;
                    if(uri==null)local=result;
                    view.note(uri==null?text("Копію збережено на телефоні.","Copy saved on this phone."):
                            text("Усі макети експортовано.","All layouts exported."),false);
                }
                session();
            }});
        }});
    }
}
