package ua.minicast;

import android.app.Activity;
import android.app.AlertDialog;
import android.view.WindowManager;
import java.io.IOException;
import java.io.InterruptedIOException;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.function.Consumer;
import org.json.JSONObject;
import static ua.minicast.Lang.text;

/** One clock-local page. Separate from the full desktop layout session:
 * no PC or projection service needed and no background synchronization. */
final class BoardSync {
    private enum Choice { SAVE, SHOW, READ, OFF, ON }
    private final Activity owner;
    private final String ip,unit;
    private final ExecutorService worker=Executors.newSingleThreadExecutor();
    private volatile boolean closed;
    private volatile int revision;
    private AlertDialog dialog;

    BoardSync(Activity owner,String ip,String unit){
        this.owner=owner;this.ip=ip;this.unit=unit;
    }
    private boolean live(){return !closed&&!owner.isFinishing()&&!owner.isDestroyed();}
    private void ui(int ticket,Runnable fn){
        owner.runOnUiThread(()->{if(revision==ticket&&live())fn.run();});
    }
    private void check(int ticket)throws InterruptedIOException{
        if(closed||ticket!=revision||Thread.currentThread().isInterrupted())throw new InterruptedIOException();
    }
    private void dismiss(){if(dialog!=null){dialog.dismiss();dialog=null;}}
    private void show(AlertDialog.Builder builder){
        if(!live())return;
        dismiss();
        dialog=builder.create();
        dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        dialog.show();
    }
    private void notice(String message){
        show(new AlertDialog.Builder(owner).setTitle(text("Циферблат на годиннику","Clock face"))
                .setMessage(message).setPositiveButton(android.R.string.ok,null));
    }
    private void progress(boolean reading){
        AlertDialog.Builder box=new AlertDialog.Builder(owner).setMessage(reading?
                text("Перевіряємо годинник…","Checking clock…"):
                text("Чекаємо на відповідь годинника…","Waiting for the clock…"));
        if(reading){
            box.setOnCancelListener(d->revision++);
            box.setNegativeButton(android.R.string.cancel,(d,w)->revision++);
        }else box.setCancelable(false);
        show(box);
    }
    void close(){
        closed=true;revision++;worker.shutdownNow();dismiss();
    }
    private static final class Stored {
        final String wire;
        final boolean enabled;
        final PcBoard.Page page;
        Stored(JSONObject data)throws IOException{
            Object raw=data.opt("board"),state=data.opt("enabled");
            if(!(raw instanceof String)||!(state instanceof Boolean))throw new IOException();
            wire=(String)raw;enabled=(Boolean)state;
            page=BoardWire.saved(wire,enabled);
        }
        boolean matches(String expected,boolean state){return enabled==state&&wire.equals(expected);}
    }

    private void verify(ClockLink link,int ticket)throws Exception{
        check(ticket);
        if(!unit.equals(link.name)||link.ap||!"lan".equals(link.mode)||!link.boards)
            throw new IOException();
        link.verify();check(ticket);
    }
    void open(PcBoard.Page page,Consumer<PcBoard.Page> loaded){
        if(!live())return;
        if(!PanelPolicy.unit(unit)||!MainActivity.privateIp(ip)){
            notice(text("Спершу збережіть копію на телефоні. Знайдіть годинник у налаштуваннях Wi-Fi MiniCast, відкрийте редактор з його панелі й натисніть «На годинник». Для автономного екрана потрібна прошивка 0.4.0 із підтримкою конструктора.",
                    "Save a phone copy first. Find the clock in MiniCast’s Wi-Fi settings, open the editor from its panel and tap On clock. An offline face requires firmware 0.4.0 with builder support."));
            return;
        }
        String wire=BoardWire.encode(page);
        int ticket=++revision;
        progress(true);
        worker.execute(()->{
            try{
                ClockLink link=new ClockLink(owner,ip);
                check(ticket);
                if(!unit.equals(link.name)){
                    ui(ticket,()->notice(text("За цією адресою інший годинник. Повторіть пошук.",
                            "This address points to a different clock. Search again.")));return;
                }
                if(link.ap||!"lan".equals(link.mode)){
                    ui(ticket,()->notice(text("Спочатку під’єднайте годинник і телефон до одного роутера. Потім повторіть пошук.",
                            "Join the same router on the clock and phone, then search again.")));return;
                }
                if(!link.boards){
                    ui(ticket,()->notice(text("Ця версія не зберігає власного циферблата. Для автономного показу потрібна MiniCast 0.4.0. Власні сторінки з ПК доступні через Live 0.11.",
                            "This firmware cannot store custom faces. Standalone display requires MiniCast 0.4.0. You can still send custom pages from Live 0.11.")));return;
                }
                Stored before=new Stored(link.post("board","get"));
                ui(ticket,()->menu(ticket,link,before,wire,loaded));
            }catch(Exception e){
                ui(ticket,()->notice(text("Не вдалося прочитати циферблат. Перевірте Wi-Fi, адресу та версію MiniCast.",
                        "Could not read the face. Check Wi-Fi, the clock address and the firmware version.")));
            }
        });
    }
    private void menu(int ticket,ClockLink link,Stored saved,String wire,Consumer<PcBoard.Page> loaded){
        String title=saved.page==null?text("Пам’ять порожня","No saved face"):saved.enabled?
                text("Власний циферблат увімкнено","Custom face enabled"):
                text("Власний циферблат вимкнено","Custom face off");
        String[] names={text("Зберегти для режиму очікування","Save for idle"),
                text("Зберегти й показати","Save and show"),
                text("Прочитати з годинника","Read from clock"),
                text("Повернути стандартні циферблати","Restore standard faces"),
                text("Увімкнути збережену сторінку","Enable saved page")};
        show(new AlertDialog.Builder(owner).setTitle(unit+"\n"+title)
                .setItems(names,(d,i)->{
                    Choice action=Choice.values()[i];
                    if(saved.page==null&&(action==Choice.READ||action==Choice.ON||action==Choice.OFF)){
                        notice(text("Годинник ще не має власної сторінки. Збережіть її з конструктора.",
                                "The clock has no custom page yet. Save one from the builder first."));return;
                    }
                    String detail;
                    switch(action){
                        case READ:
                            detail=text("Замінити вибрану сторінку редактора копією з годинника? Попередню сторінку можна повернути кнопкою «Скасувати дію».",
                                    "Replace the selected page in the editor with the clock’s copy? You can undo this change.");
                            break;
                        case OFF:
                            detail=text("У режимі очікування знову працюватимуть стандартні циферблати та їх чергування. Копія власної сторінки залишиться в пам’яті.",
                                    "Standard faces and rotation will resume when idle. The clock keeps your custom page in memory.");
                            break;
                        case ON:
                            detail=text("Повернути збережений на годиннику циферблат замість стандартних? Зміни з редактора не надсилатимуться.",
                                    "Use the clock’s saved face instead of the standard faces? This leaves your editor changes on the phone.");
                            break;
                        default:
                            detail=text("Годинник зберігає одну сторінку. Замінити її вибраною сторінкою конструктора? Час і погода працюють автономно. Показники ПК без сигналу матимуть позначку NO PC.",
                                    "The clock stores one page. Replace it with the selected builder page? Time and weather can run independently. PC readings show NO PC without a signal.");
                            detail+="\n\n"+(action==Choice.SHOW?
                                    text("Поточну трансляцію буде призупинено. Щоб повернути її, відкрийте «Джерела» й виберіть «Автовибір» або потрібний пристрій.",
                                            "This pauses the current stream. To return to it, open Sources and choose Auto select or a device."):
                                    text("Поточна трансляція залишиться активною. Циферблат з’явиться в режимі очікування.",
                                            "The current stream stays active. The face appears when the clock is idle."));
                    }
                    show(new AlertDialog.Builder(owner).setTitle(names[i]).setMessage(detail)
                            .setPositiveButton(text("Підтвердити","Confirm"),(confirmation,ok)->{
                                if(action==Choice.READ){loaded.accept(saved.page.copy());return;}
                                send(ticket,link,saved,wire,action);
                            }).setNegativeButton(android.R.string.cancel,null));
                }).setNegativeButton(android.R.string.cancel,null));
    }
    private void send(int ticket,ClockLink link,Stored before,String wire,Choice choice){
        if(!live()||ticket!=revision)return;
        progress(false);
        worker.execute(()->{
            boolean sent=false,confirmed=false;
            try{
                verify(link,ticket);
                Stored current=new Stored(link.post("board","get"));
                if(!current.matches(before.wire,before.enabled)){
                    ui(ticket,()->notice(text("Сторінку на годиннику змінено з іншого пристрою. Перегляньте її перед збереженням.",
                            "Another device changed the page on the clock. Check it before saving.")));return;
                }
                String command=choice==Choice.ON?"on":choice==Choice.OFF?"off":wire;
                String expected=choice==Choice.ON||choice==Choice.OFF?before.wire:wire;
                boolean enabled=choice!=Choice.OFF;
                if(!current.matches(expected,enabled)){
                    verify(link,ticket);
                    sent=true;
                    Stored result=new Stored(link.post("board",command));
                    if(!result.matches(expected,enabled))throw new IOException();
                }
                confirmed=true;
                if(choice==Choice.SHOW){
                    verify(link,ticket);
                    if(!"pause".equals(link.post("select","pause").optString("mode")))throw new IOException();
                }
                String message=choice==Choice.OFF?
                        text("Стандартні циферблати повернуто. Власна сторінка залишається в пам’яті годинника.",
                                "Standard faces restored. The custom page stays in the clock’s memory."):
                        choice==Choice.SHOW?
                        text("Сторінку збережено, джерела на паузі. Відновити трансляцію можна в «Джерелах».",
                                "Page saved and sources paused. Resume streaming in Sources."):
                        text("Власний циферблат увімкнено для режиму очікування. Поточне джерело не змінено.",
                                "Custom face enabled for idle display. The current source is unchanged.");
                ui(ticket,()->notice(message));
            }catch(Exception error){
                String message=confirmed?
                        text("Сторінку збережено, але паузу не підтверджено. Перевірте «Джерела».",
                                "Page saved, but pause was not confirmed. Check Sources."):
                        sent?text("Годинник не підтвердив зміни. Прочитайте сторінку перед повторним записом.",
                                "The clock did not confirm the change. Read the saved page before retrying."):
                        text("З’єднання або пристрій змінилися. Повторіть пошук. Нічого не записано.",
                                "The connection or device changed. Search again. Nothing was written.");
                ui(ticket,()->notice(message));
            }
        });
    }
}
