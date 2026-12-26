package ua.minicast;

import android.app.Activity;
import android.app.AlertDialog;
import android.net.*;
import android.os.SystemClock;
import android.widget.Toast;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.security.SecureRandom;
import java.util.*;
import java.util.concurrent.*;
import org.json.*;
import static ua.minicast.Lang.text;

/** Editor-only reverse connection. No phone service or incoming Windows firewall rule. */
final class DesktopLink {
    interface Events {
        void loaded(String json,String pcName);
        void saved(String pcName);
        void closed(String message);
    }
    private final Activity owner;
    private final String ip,unit;
    private final Events events;
    private volatile Session session;
    DesktopLink(Activity owner,String ip,String unit,Events events){
        this.owner=owner; this.ip=ip; this.unit=unit; this.events=events;
    }
    void connect(){
        disconnect();
        Session s=new Session();
        session=s;
        s.show(text("Пошук ПК","Finding PCs"),text("Отримуємо список від годинника…","Getting the list from the clock…"));
        new Thread(s::list,"MiniCast-list").start();
    }
    boolean connected(){return session!=null && session.online;}
    void disconnect(){
        Session old=session; session=null;
        if(old!=null)old.stop();
    }
    void save(String json){
        Session s=session;
        if(s==null || !s.online){
            events.closed(text("Під’єднайте ПК знову.","Reconnect the PC."));
            return;
        }
        String message=text("Замінити макети й екрани конструктора на ","Replace layouts and custom screens on ")+s.name+"?\n\n"+
            text("«ПК + екран» також вибере цей ПК як джерело й поверне макет і режим гри на годиннику до «Як на ПК» для всіх комп’ютерів.",
                 "PC + display also selects this PC as the source and sets the clock’s layout and game overrides to “As on PC” for all computers.");
        s.dismiss();
        s.dialog=new AlertDialog.Builder(owner).setTitle(text("Застосувати макети","Apply layouts"))
            .setMessage(message)
            .setPositiveButton(text("ПК + екран","PC + display"),(d,w)->s.enqueue(json,true))
            .setNegativeButton(text("Лише ПК","PC only"),(d,w)->s.enqueue(json,false))
            .setNeutralButton(android.R.string.cancel,(d,w)->s.cancelSave())
            .setOnCancelListener(d->s.cancelSave()).show();
    }
    private static final class Update {
        final String json;
        final boolean display;
        Update(String data,boolean show){json=data;display=show;}
    }
    private final class Session {
        final ArrayBlockingQueue<Update> commands=new ArrayBlockingQueue<>(1);
        volatile boolean online;
        AlertDialog dialog;
        volatile ServerSocket listener;
        volatile Socket client;
        volatile DatagramSocket discovery;
        ClockLink clock;
        String id,name;
        InetAddress local;
        int prefix;
        boolean current(){return session==this;}
        void ui(Runnable task){
            owner.runOnUiThread(()->{if(current() && !owner.isDestroyed() && !owner.isFinishing())task.run();});
        }
        void dismiss(){if(dialog!=null){dialog.dismiss();dialog=null;}}
        void stop(){
            online=false;
            dismiss();
            try{if(listener!=null)listener.close();}catch(IOException ignored){}
            if(discovery!=null)discovery.close();
            try{if(client!=null)client.close();}catch(IOException ignored){}
        }
        void end(String reason){
            ui(()->{disconnect();events.closed(reason);});
        }
        void cancel(){end(text("Підключення скасовано.","Connection cancelled."));}
        void cancelSave(){
            if(current())events.closed(text("Запис скасовано. Макети на ПК не змінені.","Save cancelled. PC layouts unchanged."));
        }
        void enqueue(String json,boolean display){
            if(!current() || !online || !commands.offer(new Update(json,display)))
                end(text("Під’єднайте ПК знову.","Reconnect the PC."));
        }
        void show(String title,String message){
            dismiss();
            dialog=new AlertDialog.Builder(owner).setTitle(title).setMessage(message)
                .setNegativeButton(android.R.string.cancel,(d,w)->cancel()).setOnCancelListener(d->cancel()).show();
        }
        LinkedHashMap<String,String> sources()throws Exception{
            LinkedHashMap<String,String> pcs=new LinkedHashMap<>();
            JSONArray a=clock.post("sources","1").getJSONArray("sources");
            if(a.length()>10)throw new IOException();
            for(int i=0;i<a.length();i++){
                JSONObject row=a.getJSONObject(i);
                String key=row.getString("id"),label=row.getString("name");
                if("pc".equals(row.optString("kind"))&&SourceProtocol.validId(key)&&SourceProtocol.validName(label))
                    pcs.put(key,label);
            }
            return pcs;
        }
        void list(){
            try{
                clock=new ClockLink(owner,ip);
                if(!clock.pc || clock.ap || !clock.name.equals(unit))throw new IOException();
                LinkedHashMap<String,String> pcs=sources();
                if(pcs.isEmpty()){
                    end(text("Запустіть MiniCast Live 0.11 на ПК й увімкніть передачу показників на цей годинник.",
                        "Start MiniCast Live 0.11 on your PC and send metrics to this clock."));return;
                }
                String[] ids=pcs.keySet().toArray(new String[0]),labels=new String[ids.length];
                for(int i=0;i<ids.length;i++)labels[i]="\u2068"+pcs.get(ids[i])+"\u2069  ·  "+ids[i].substring(10);
                ui(()->{
                    dismiss();
                    dialog=new AlertDialog.Builder(owner).setTitle(text("Який ПК налаштувати?","Which PC do you want to edit?"))
                        .setItems(labels,(d,i)->{
                            id=ids[i];name=pcs.get(id);
                            new Thread(this::listen,"MiniCast-layouts").start();
                        }).setNegativeButton(android.R.string.cancel,(d,w)->cancel()).setOnCancelListener(d->cancel()).show();
                });
            }catch(Exception failure){end(text("Потрібні MiniCast 0.3.2 або 0.4.0 і спільна мережа Wi-Fi.","MiniCast 0.3.2 or 0.4.0 and the same Wi-Fi network are required."));}
        }
        void address()throws IOException{
            LinkProperties net=owner.getSystemService(ConnectivityManager.class).getLinkProperties(clock.network);
            if(net==null)throw new IOException();
            for(LinkAddress a:net.getLinkAddresses()){
                local=a.getAddress();prefix=a.getPrefixLength();
                if(local instanceof Inet4Address && local.isSiteLocalAddress() && prefix>=8 && peer(InetAddresses.parseNumericAddress(ip)))return;
            }
            throw new IOException();
        }
        boolean peer(InetAddress other){
            if(!(other instanceof Inet4Address) || !other.isSiteLocalAddress() || other.equals(local))return false;
            byte[] mine=local.getAddress(),theirs=other.getAddress();
            for(int i=0;i<prefix;i++)if(((mine[i/8]^theirs[i/8])&(128>>(i%8)))!=0)return false;
            return true;
        }
        String identity(){return unit+" "+id;}
        void discover(ServerSocket server){
            try(DatagramSocket udp=new DatagramSocket(null)){
                discovery=udp;
                clock.network.bindSocket(udp);
                udp.bind(new InetSocketAddress(LayoutWire.PORT));
                udp.setSoTimeout(1000);
                byte[] answer=("MCED1! "+identity()).getBytes(StandardCharsets.US_ASCII);
                while(current() && !server.isClosed()){
                    DatagramPacket packet=new DatagramPacket(new byte[100],100);
                    try{udp.receive(packet);}catch(SocketTimeoutException timeout){continue;}
                    if(peer(packet.getAddress()) && ("MCED1? "+identity()).equals(
                            new String(packet.getData(),0,packet.getLength(),StandardCharsets.US_ASCII)))
                        udp.send(new DatagramPacket(answer,answer.length,packet.getSocketAddress()));
                }
            }catch(Exception ignored){/* The manual address is always shown. */}
        }
        void listen(){
            try(ServerSocket server=new ServerSocket()){
                listener=server;
                address();
                if(!current())return;
                server.setReuseAddress(true);
                server.bind(new InetSocketAddress(local,LayoutWire.PORT),2);
                final long expires=SystemClock.elapsedRealtime()+120000;
                ui(()->show(name+"  ·  "+local.getHostAddress(),text(
                    "У MiniCast Live натисніть Android → Знайти або введіть IP телефона, вказаний вище. Натисніть «Під’єднати» й звірте цифри. Очікування 2 хв. Використовуйте лише довірену мережу.",
                    "In MiniCast Live click Android → Search or enter the phone IP shown above. Click Connect and compare the digits. Waiting for 2 minutes. Use a trusted network only.")));
                new Thread(()->discover(server),"MiniCast-discovery").start();
                while(current() && SystemClock.elapsedRealtime()<expires){
                    server.setSoTimeout((int)Math.max(1,expires-SystemClock.elapsedRealtime()));
                    try(Socket socket=server.accept()){
                        client=socket;
                        if(!current() || !peer(socket.getInetAddress()))continue;
                        socket.setSoTimeout(5000);
                        LayoutWire wire=new LayoutWire(socket.getInputStream(),socket.getOutputStream());
                        try{if(!("MCED1 "+identity()).equals(wire.read(96,5)))continue;}
                        catch(IOException ignored){continue;}
                        server.close();
                        if(discovery!=null)discovery.close();
                        String digits=String.format(Locale.ROOT,"%06d",new SecureRandom().nextInt(1000000));
                        ui(()->show(digits+"  ·  "+name,text("Підтвердьте на ПК лише якщо цифри збігаються. Не закривайте вікно Android на ПК під час редагування.",
                            "Confirm on the PC only if the digits match. Keep the Android window on your PC open while editing.")));
                        socket.setSoTimeout(90000);
                        String json=wire.receiveBook(digits);
                        socket.setSoTimeout(23000);
                        online=true;
                        ui(()->{dismiss();events.loaded(json,name);});
                        exchange(wire);
                        return;
                    }
                }
            }catch(Exception failure){/* Report a lost acknowledgement without assuming that the PC saved. */}
            end(text("Зв’язок із ПК втрачено або вичерпано час. Перевірте макети перед повторним записом.",
                     "PC connection lost or timed out. Check the layouts before saving again."));
        }
        void display()throws Exception{
            clock.verify();
            if(!current() || !name.equals(sources().get(id)))throw new IOException();
            JSONObject policy=clock.post("pc","-1,-1");
            if(!current() || policy.getInt("layout")!=-1 || policy.getInt("game")!=-1)throw new IOException();
            if(!id.equals(clock.post("select",id).optString("active")))throw new IOException();
        }
        void exchange(LayoutWire wire)throws Exception{
            long deadline=SystemClock.elapsedRealtime()+900000;
            while(current() && SystemClock.elapsedRealtime()<deadline){
                Update update=commands.poll(5,TimeUnit.SECONDS);
                if(!current())return;
                if(update==null){wire.ping();continue;}
                String result=wire.save(update.json);
                if(!"OK".equals(result)){
                    end("STALE".equals(result)?text("На ПК змінився стан. Підключіться знову.","PC state changed. Reconnect."):
                            text("ПК не зберіг макети. Перевірте файл на ПК.","The PC did not save the layouts. Check the PC file."));
                    return;
                }
                deadline=SystemClock.elapsedRealtime()+900000;
                ui(()->events.saved(name));
                if(update.display && current()){
                    try{
                        display();
                        ui(()->Toast.makeText(owner,text("Годинник вибрав цей ПК.","The clock selected this PC."),Toast.LENGTH_SHORT).show());
                    }catch(Exception failure){
                        ui(()->Toast.makeText(owner,text("На ПК збережено. Перевірте джерело та макет на годиннику.",
                            "Saved on PC. Check the source and layout on the clock."),Toast.LENGTH_LONG).show());
                    }
                }
            }
            end(text("Час сеансу минув. Під’єднайте ПК знову.","Session expired. Reconnect the PC."));
        }
    }
}
