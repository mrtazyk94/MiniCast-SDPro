package ua.minicast;

import android.content.Intent;
import android.graphics.Bitmap;
import android.net.Uri;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.provider.Settings;
import android.text.InputFilter;
import android.text.InputType;
import android.text.method.DigitsKeyListener;
import android.view.*;
import android.widget.*;

import java.io.IOException;
import java.util.*;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import org.json.*;

import static ua.minicast.PanelPolicy.AP;

/** Native settings for the open clocks. All writes start with an explicit tap. */
public final class ClockActivity extends PanelBase {
    private static final int PICK_IMAGE=81;
    private final ExecutorService worker=Executors.newSingleThreadExecutor();
    private final Handler main=new Handler(Looper.getMainLooper());
    private ClockLink unit;
    private String initial, returning="", expected="", photoId;
    private int revision;
    private boolean resumed, first=true, polling;
    private EditText address,ssid,password;
    private CheckBox trusted;
    private LinearLayout replies,networks,devices;
    private TextView sourceMode;
    private String sourceCache="";
    private DialEditor editor;
    private Spinner layout,game;
    private Bitmap decoded,shown;
    private ImageView image;
    private CheckBox crop;
    private Button send;
    private final Runnable pulse=new Runnable() {
        @Override public void run(){
            if(resumed && unit!=null && tab==SOURCES && !busy && !polling)request("poll",null,null);
        }
    };

    @Override protected void onCreate(Bundle state){
        super.onCreate(state);
        initial=getIntent().getStringExtra("ip");
        if(initial==null||!MainActivity.privateIp(initial))initial="";
        setup("start");
        note(Lang.text("Знайдіть годинник або під’єднайте його до роутера.", "Find your clock or connect it to a router."),false);
    }
    @Override protected void onResume(){
        super.onResume();
        resumed=true;
        if(first){
            first=false;
            if(!initial.isEmpty()&&!AP.equals(initial))request("connect",initial,null);
            else request("find",null,null);
        }else if(!returning.isEmpty()&&!busy){
            String where=returning;returning="";
            if("ap".equals(where))request("connect",AP,null);
            else request("find",null,null);
        }else if(tab==SOURCES)refreshAfter(0);
    }
    @Override protected void onPause(){
        resumed=false;
        main.removeCallbacks(pulse);
        if(polling){revision++;polling=false;}
        if(password!=null)password.getText().clear();
        if(trusted!=null)trusted.setChecked(false);
        dismiss();
        super.onPause();
    }
    @Override protected void onDestroy(){
        revision++;
        main.removeCallbacksAndMessages(null);
        worker.shutdownNow();
        super.onDestroy();
    }
    private void refreshAfter(int delay){
        main.removeCallbacks(pulse);
        if(resumed&&tab==SOURCES&&unit!=null)main.postDelayed(pulse,delay);
    }
    private void setup(String step){
        if(password!=null)password.getText().clear();
        ssid=password=null;trusted=null;
        unit=null;editor=null;decoded=shown=null;image=null;send=null;crop=null;photoId=null;
        sourceCache="";
        setResult(RESULT_CANCELED);
        showIdentity(null);
        for(LinearLayout page:pages)page.removeAllViews();
        select(WIFI);
        LinearLayout p=pages[WIFI];
        boolean router="router".equals(step);
        boolean ap="ap".equals(step);
        if(router){
            LinearLayout c=card(p,Lang.text("3  ·  Поверніть телефон до роутера", "3  ·  Reconnect your phone to the router"));
            hint(c,Lang.text("Годиннику потрібно до 25 секунд. Виберіть на телефоні ту саму домашню мережу. Діапазон 5 ГГц підходить, якщо роутер дозволяє зв’язок між пристроями.", "Allow up to 25 seconds for the clock to connect. Join the same home Wi-Fi on your phone. The 5 GHz band works if your router allows devices to communicate across bands."));
            button(c,Lang.text("Відкрити Wi-Fi телефона", "Open phone Wi-Fi settings"),"systemRouter",true);
            hint(c,Lang.text("Після повернення запуститься пошук. Якщо на дисплеї знову MiniCast, повторіть перший крок.", "The search starts when you return. If the clock shows MiniCast again, repeat step 1."));
        }
        if(!ap)existing(p,router);
        LinearLayout c=card(p,Lang.text("1  ·  Під’єднайтеся до MiniCast", "1  ·  Connect to MiniCast"));
        hint(c,Lang.text("Для нового місця або першого запуску виберіть на телефоні ", "For a new location or first-time setup, open Wi-Fi on your phone and select ")+(expected.isEmpty()?Lang.text("мережу MiniCast-XXXXXX", "the MiniCast-XXXXXX network"):expected)+
                Lang.text(". Введіть 8 цифр з дисплея. Якщо Android запитає, залишайтеся в цій мережі без інтернету.", ". Enter the eight digits on the display. If prompted, stay connected even without internet access."));
        button(c,Lang.text("Відкрити Wi-Fi телефона", "Open phone Wi-Fi settings"),"systemAP",ap);
        button(c,Lang.text("Я в MiniCast  ·  Перевірити", "Connected to MiniCast  ·  Check"),"ap",!ap);
        c=card(p,Lang.text("2  ·  Виберіть домашню мережу", "2  ·  Choose your home Wi-Fi"));
        hint(c,Lang.text("Після перевірки MiniCast тут з’явиться список мереж 2,4 ГГц. Приготуйте пароль роутера.", "Once MiniCast is verified, nearby 2.4 GHz networks will appear here. Have your Wi-Fi password ready."));
        if(!router)hint(c,Lang.text("Потім поверніть телефон до домашньої мережі й знайдіть годинник.", "Then reconnect your phone to your home Wi-Fi and find the clock."));
        if(ap)existing(p,false);
    }
    private void existing(LinearLayout p,boolean router){
        LinearLayout c=card(p,router?Lang.text("4  ·  Знайдіть годинник", "4  ·  Find your clock"):Lang.text("Уже в одній мережі?", "Already on the same network?"));
        hint(c,Lang.text("Пошук працює через локальний Wi-Fi. Якщо немає відповіді, введіть IP або виконайте кроки нижче.", "Search uses local Wi-Fi. If the clock does not respond, enter its IP address or follow the steps below."));
        button(c,Lang.text("Знайти годинник", "Find clock"),"find",true);
        replies=stack();add(c,replies,0);
        address=input(c,Lang.text("IP годинника", "Clock IP address"),InputType.TYPE_CLASS_NUMBER|InputType.TYPE_NUMBER_FLAG_DECIMAL);
        address.setKeyListener(DigitsKeyListener.getInstance("0123456789."));
        address.setFilters(new InputFilter[]{new InputFilter.LengthFilter(15)});
        address.setText(initial);
        address.setHint(Lang.text("Наприклад, 192.168.1.42", "For example, 192.168.1.42"));
        button(c,Lang.text("Під’єднати за IP", "Connect by IP"),"address",false);
    }
    private void networkPage(){
        LinearLayout p=pages[WIFI];
        p.removeAllViews();
        LinearLayout c;
        if(unit.ap){
            c=card(p,Lang.text("2  ·  Wi-Fi годинника", "2  ·  Clock Wi-Fi"));
            hint(c,Lang.text("Під’єднано до ", "Connected to ")+unit.name+Lang.text(". Знайдіть мережу 2,4 ГГц або введіть її назву вручну. Рекомендовано WPA2-Personal.", ". Search for a 2.4 GHz network or enter its name. WPA2-Personal is recommended."));
            button(c,Lang.text("Знайти мережі 2,4 ГГц", "Find 2.4 GHz networks"),"networks",false);
            networks=stack();add(c,networks,0);
            ssid=input(c,Lang.text("Назва мережі", "Network name"),InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
            ssid.setFilters(new InputFilter[]{new InputFilter.LengthFilter(32)});
            password=input(c,Lang.text("Пароль роутера  ·  8–63 байти", "Wi-Fi password  ·  8–63 bytes"),InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_VARIATION_PASSWORD|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
            password.setFilters(new InputFilter[]{new InputFilter.LengthFilter(63)});
            trusted=check(c,Lang.text("Я звірив назву ", "I checked that ")+unit.name+Lang.text(" на дисплеї та у Wi-Fi телефона", " matches the name on the display and in my phone’s Wi-Fi settings"),false);
            hint(c,Lang.text("Вводьте пароль лише у власній точці MiniCast. Застосунок його не зберігає. Годинник отримує пароль через локальний HTTP і запам’ятовує після підключення.", "Only enter your password on your own MiniCast network. This app does not save it. The clock receives it over local HTTP and saves it after connecting."));
            button(c,Lang.text("Під’єднати до роутера", "Connect clock to router"),"join",true);
            hint(c,Lang.text("Або залишайтеся в MiniCast для прямої трансляції чи показу циферблата.", "You can also stay on MiniCast to mirror your screen or show a clock face."));
        }else{
            c=card(p,Lang.text("Локальна мережа", "Local network"));
            hint(c,unit.name+"  ·  "+unit.ip+Lang.text("\nКерувати дисплеєм може кожен у цій мережі. Використовуйте довірений Wi-Fi.", "\nAnyone on this network can control the display. Use trusted Wi-Fi."));
            button(c,Lang.text("Змінити мережу годинника", "Change clock Wi-Fi"),"askDirect",false);
            hint(c,Lang.text("Для зміни роутера годинник спершу ввімкне власну точку доступу MiniCast.", "The clock will first turn on its own MiniCast hotspot so you can choose a new router."));
        }
        c=card(p,Lang.text("З’єднання", "Connection"));
        button(c,Lang.text("Показати IP на годиннику", "Show IP on the clock"),"home",false);
        hint(c,Lang.text("Це призупиняє потік. Щоб відновити його, виберіть пристрій у «Джерелах».", "This pauses streaming. To resume, choose a device under Sources."));
        button(c,Lang.text("Пошук та інший годинник", "Find another clock"),"other",false);
    }

    private void sourcePage(){
        LinearLayout p=pages[SOURCES];
        LinearLayout c=card(p,Lang.text("Джерело сигналу", "Display source"));
        sourceMode=hint(c,Lang.text("Оновлюємо список…", "Updating list…"));
        button(c,Lang.text("Автовибір", "Auto select"),"pick:auto",false);
        button(c,Lang.text("Циферблат  ·  Пауза", "Clock face  ·  Pause"),"pick:pause",false);
        hint(c,Lang.text("За ручного вибору годинник чекає на цей пристрій. Пауза вмикає циферблат. Дозвіл Android на показ залишається активним до зупинки трансляції.", "With manual selection, the clock waits for the chosen device. Pause shows a clock face. Android screen sharing permission stays active until you stop mirroring."));
        c=card(p,Lang.text("Доступні пристрої", "Available devices"));
        devices=stack();add(c,devices,0);
        button(c,Lang.text("Оновити список", "Refresh list"),"sources",false);
        hint(c,Lang.text("Список оновлюється кожні 5 секунд. Запустіть MiniCast Live на ПК або дозвольте показ у MiniCast Mirror на телефоні.", "This list refreshes every 5 seconds. Start MiniCast Live on your PC or allow screen sharing in MiniCast Mirror on your phone."));
    }
    private void sources(JSONObject result)throws JSONException{
        String serialized=result.toString();
        if(serialized.equals(sourceCache))return;
        JSONArray a=result.getJSONArray("sources");
        if(a.length()>10)throw new JSONException("sources");
        String mode=result.getString("mode"), active=result.getString("active");
        String policy="pause".equals(mode)?Lang.text("Циферблат", "Clock face"):("auto".equals(mode)?Lang.text("Автовибір", "Auto select"):Lang.text("Ручний вибір", "Manual selection"));
        boolean online=false;
        devices.removeAllViews();
        for(int i=0;i<a.length();i++){
            JSONObject item=a.getJSONObject(i);
            String id=item.getString("id"),label=item.getString("name"),kind=item.getString("kind");
            if(!SourceProtocol.validId(id)||!SourceProtocol.validName(label))continue;
            String type="pc".equals(kind)?Lang.text("ПК", "PC"):"android".equals(kind)?"Android":Lang.text("Браузер", "Browser");
            boolean selected=id.equals(active);
            if(selected)online=true;
            button(devices,(selected?"✓  ":"")+type+"  ·  \u2068"+label+"\u2069\n"+id.substring(10),"pick:"+id,selected);
        }
        if(devices.getChildCount()==0)hint(devices,Lang.text("Немає активних джерел.", "No active sources."));
        sourceMode.setText(policy+"  ·  "+a.length()+Lang.text(" у мережі", " online")+(!active.isEmpty()&&!online?Lang.text("\nВибраний пристрій від’єднався.", "\nThe selected device disconnected."):""));
        sourceCache=serialized;
    }

    private void desktopPage(JSONObject data)throws JSONException{
        LinearLayout c=card(pages[DESKTOP],Lang.text("Показники ПК", "PC metrics"));
        button(c,Lang.text("Конструктор і макети ПК", "Builder & PC layouts"),"pcEditor",false);
        if(!unit.pc){
            hint(c,Lang.text("Для вибору дизайну на годиннику потрібна прошивка 0.3.2 або 0.4.0.", "Firmware 0.3.2 or 0.4.0 is required to select a PC layout on the clock."));
            return;
        }
        hint(c,Lang.text("Для всіх ПК з MiniCast Live 0.8 або новішою версією. Виберіть потрібний ПК у «Джерелах».", "Applies to all PCs running MiniCast Live 0.8 or later. Choose a PC under Sources."));
        String[] layouts={Lang.text("Як на ПК", "As on PC"),Lang.text("Пульс", "Pulse"),Lang.text("Плитки", "Tiles"),Lang.text("Фокус", "Focus"),Lang.text("Орбіта", "Orbit"),Lang.text("Гра", "Game")};
        String[] modes={Lang.text("Як на ПК", "As on PC"),Lang.text("Вимкнено", "Off"),Lang.text("Увімкнено", "On")};
        layout=spinner(c,Lang.text("Макет", "Layout"),layouts);
        game=spinner(c,Lang.text("Автоматичний ігровий режим", "Automatic game mode"),modes);
        reflectPC(data);
        hint(c,Lang.text("Коли гра на передньому плані, автоматичний режим вмикає макет з FPS. Вибраний вручну макет «Гра» залишається активним завжди.", "Auto mode switches to a layout with FPS when a game is in the foreground. The Game layout stays on when selected manually."));
        button(c,Lang.text("Зберегти для ПК", "Save PC settings"),"pc",true);
        hint(c,Lang.text("Зміни не перемикають джерело та не знімають паузу. Кольори й набір показників можна змінити в редакторі макетів.", "These settings keep the current source and pause state. Edit colors and metrics in the layout editor."));
        button(c,Lang.text("До джерел", "Go to sources"),"tab2",false);
    }
    private void reflectPC(JSONObject d)throws JSONException{
        int l=d.getInt("layout"),g=d.getInt("game");
        PanelPolicy.pc(l,g);
        layout.setSelection(l+1); game.setSelection(g+1);
    }

    private void photoPage(){
        LinearLayout c=card(pages[PHOTO],Lang.text("Фото з галереї", "Photo from gallery"));
        hint(c,Lang.text("На годинник потрапить лише квадратний кадр 240 × 240. Оригінал та його метадані не передаються.", "Only a 240 × 240 square image goes to the clock. The original file and metadata stay on your phone."));
        image=new ImageView(this);
        image.setContentDescription(Lang.text("Кадр для годинника", "Clock image preview"));
        image.setScaleType(ImageView.ScaleType.FIT_CENTER);
        image.setVisibility(View.GONE);
        c.addView(image, FULL,dp(220));
        button(c,Lang.text("Вибрати фото", "Choose photo"),"gallery",false);
        crop=check(c,Lang.text("Заповнити квадрат по центру", "Fill the square from the center"),true);
        crop.setOnCheckedChangeListener(new CompoundButton.OnCheckedChangeListener(){
            @Override public void onCheckedChanged(CompoundButton b,boolean value){renderPhoto();}
        });
        send=button(c,Lang.text("Показати фото на годиннику", "Show photo on clock"),"askPhoto",true);
        send.setVisibility(View.GONE);
        hint(c,Lang.text("Фото замінить потік приблизно на 15 секунд, потім з’явиться циферблат. Щоб повернути показники ПК, знову виберіть його в «Джерелах».", "The photo replaces the stream for about 15 seconds, then the clock face appears. To show PC metrics again, select the PC under Sources."));
    }
    private void renderPhoto(){
        if(decoded==null)return;
        shown=Gallery.preview(decoded,crop.isChecked());
        image.setImageBitmap(shown);
        image.setVisibility(View.VISIBLE);
        send.setVisibility(View.VISIBLE);
    }
    @Override protected void onActivityResult(int code,int result,Intent data){
        super.onActivityResult(code,result,data);
        if(code==PICK_IMAGE&&result==RESULT_OK&&data!=null&&data.getData()!=null&&unit!=null&&tab==PHOTO&&!busy)
            request("decode",null,data.getData());
    }

    @Override void command(String tag){
        if(!resumed || isFinishing()) return;
        if("back".equals(tag)){finish();return;}
        if(busy)return;
        hideKeyboard();
        if(polling){revision++;polling=false;}
        main.removeCallbacks(pulse);
        if(tag.startsWith("tab") && unit!=null){
            int next=Integer.parseInt(tag.substring(3));
            if(password!=null && next!=WIFI)password.getText().clear();
            select(next);
            if(tab==SOURCES)refreshAfter(0);
            else note(unit.name+"  ·  "+unit.ip,false);
            return;
        }
        if(tag.startsWith("ip:")){request("connect",tag.substring(3),null);return;}
        if(tag.startsWith("net:") && ssid!=null){
            String value=tag.substring(4);
            ssid.setText(value);
            password.getText().clear();
            password.requestFocus();
            networks.removeAllViews();
            note(Lang.text("Введіть пароль вибраної мережі.", "Enter the password for the selected network."),false);return;
        }
        if(tag.startsWith("pick:")){request("select",tag.substring(5),null);return;}
        switch(tag){
            case "find": request("find",null,null);return;
            case "ap": request("connect",AP,null);return;
            case "address":
                String ip=address.getText().toString().trim();
                if(MainActivity.privateIp(ip))request("connect",ip,null);
                else note(Lang.text("Введіть локальну IPv4-адресу без порту.", "Enter a local IPv4 address without a port."),true);
                return;
            case "systemRouter":case "systemAP":
                if(MirrorService.running){note(Lang.text("Спершу зупиніть трансляцію телефона.", "Stop mirroring your phone first."),true);return;}
                returning="systemAP".equals(tag)?"ap":"router";
                try{startActivity(new Intent(Settings.ACTION_WIFI_SETTINGS));}
                catch(RuntimeException unavailable){
                    returning="";
                    note(Lang.text("Відкрийте Wi-Fi в системних налаштуваннях вручну.", "Open Wi-Fi manually in system settings."),true);
                }
                return;
        }
        if(unit==null)return;
        switch(tag){
            case "other":
                confirm(Lang.text("Змінити годинник?", "Switch clocks?"),Lang.text("Незбережені зміни в панелі буде скасовано. Мережа годинника не зміниться.", "Unsaved changes in the panel will be lost. The clock’s network will stay the same."),Lang.text("До пошуку", "Find a clock"),"forget");
                return;
            case "forget":
                initial=unit.ip;expected="";setup("start");
                request("find",null,null);return;
            case "askDirect":
                confirm(Lang.text("Змінити Wi-Fi?", "Change Wi-Fi?"),Lang.text("Годинник від’єднається від роутера. Потік зупиниться. Після цього виберіть ", "The clock will disconnect from the router and stop streaming. Then select ")+unit.name+Lang.text(" на телефоні.", " on your phone."),Lang.text("Увімкнути MiniCast", "Turn on MiniCast"),"direct");
                return;
            case "direct":case "join":
                if(MirrorService.running){note(Lang.text("Спершу зупиніть трансляцію телефона.", "Stop mirroring your phone first."),true);return;}
                if("join".equals(tag)){
                    if(!unit.ap || trusted==null || !trusted.isChecked()){
                        note(Lang.text("Звірте назву мережі MiniCast на дисплеї та підтвердьте вибір.", "Check the MiniCast network name on the display and confirm your choice."),true);
                        return;
                    }
                    if(!PanelPolicy.ssid(ssid.getText().toString())){
                        note(Lang.text("Назва Wi-Fi має містити від 1 до 32 байтів.", "The Wi-Fi name must be 1–32 bytes."),true);return;
                    }
                    byte[] bytes;
                    try{bytes=PanelPolicy.join(ssid.getText().toString(),password.getText());}
                    catch(IllegalArgumentException bad){note(Lang.text("Пароль має містити від 8 до 63 байтів.", "The password must be 8–63 bytes."),true);return;}
                    password.getText().clear();
                    trusted.setChecked(false);
                    request(tag,null,bytes);
                }else request(tag,"1",null);
                return;
            case "home":case "sources":case "networks":case "dial":case "time":case "clock":
                request(tag,"1",null);return;
            case "pcEditor":
                if(unit!=null)startActivity(new Intent(this,PcEditorActivity.class)
                        .putExtra("ip",unit.ip).putExtra("unit",unit.name));
                return;
            case "pc": request(tag,PanelPolicy.pc(layout.getSelectedItemPosition()-1,game.getSelectedItemPosition()-1),null);return;
            case "style":
                try{request(tag,editor.style(),null);}
                catch(IllegalArgumentException e){note(Lang.text("Перевірте координати. Широта від −90 до 90, довгота від −180 до 180.", "Check the coordinates. Latitude must be between −90 and 90, longitude between −180 and 180."),true);}
                return;
            case "reset":
                editor.reset();
                note(Lang.text("Повернуто налаштування з годинника.", "Restored settings from the clock."),false);return;
            case "brightness":request(tag,String.valueOf(editor.level()),null);return;
            case "askWeather":
                if(!editor.allowForecast()){note(Lang.text("Увімкніть погоду й збережіть вибране місто.", "Turn on weather and save the selected city."),true);return;}
                confirm(Lang.text("Оновити прогноз?", "Update forecast?"),Lang.text("Телефон передасть збережені координати ", "Your phone will send the saved coordinates ")
                        +PanelPolicy.decimal(editor.lat)+", "+PanelPolicy.decimal(editor.lon)
                        +Lang.text(" сервісу Open-Meteo та надішле прогноз годиннику.", " to Open-Meteo and forward the forecast to the clock."),Lang.text("Оновити", "Update"),"forecast");
                return;
            case "forecast":request(tag,null,new int[]{editor.lat,editor.lon});return;
            case "gallery":
                if(MirrorService.running){note(Lang.text("Спершу зупиніть трансляцію, щоб не показати приватні фото.", "Stop mirroring first to avoid showing private photos."),true);return;}
                try{startActivityForResult(new Intent(Intent.ACTION_GET_CONTENT).setType("image/*")
                        .addCategory(Intent.CATEGORY_OPENABLE).putExtra(Intent.EXTRA_LOCAL_ONLY,true),PICK_IMAGE);}
                catch(RuntimeException e){note(Lang.text("Галерея на телефоні недоступна.", "The gallery is unavailable on this phone."),true);}
                return;
            case "askPhoto":
                confirm(Lang.text("Показати фото?", "Show photo?"),Lang.text("Дисплей ", "Display ")+unit.name+Lang.text(" перемкнеться на вибране фото. Зображення передається локально через HTTP.", " will show the selected photo. The image is sent locally over HTTP."),Lang.text("Показати", "Show"),"photo");
                return;
            case "photo":if(shown!=null)request("photo",photoId,shown);return;
        }
    }

    private static final class Reply {
        ClockLink link;
        JSONObject data,pc;
        List<String> found;
        Bitmap photo;
        String error;
        boolean handoff;
    }

    // One queue, one snapshot per job. Explicit commands invalidate pending
    // source polls. A poll never repopulates the display or desktop editors.
    private void request(final String op,final String arg,final Object extra){
        final ClockLink clock=unit;
        final boolean poll="poll".equals(op);
        final int ticket=++revision;
        if(poll)polling=true;
        else{
            progress(true);
            note("find".equals(op)?Lang.text("Шукаємо годинник у Wi-Fi…", "Looking for clocks on Wi-Fi…"):
                    "connect".equals(op)?Lang.text("Перевіряємо MiniCast ", "Checking MiniCast ")+arg+"…":
                    "networks".equals(op)?Lang.text("Шукаємо мережі 2,4 ГГц…", "Looking for 2.4 GHz networks…"):
                    "decode".equals(op)?Lang.text("Готуємо кадр…", "Preparing image…"):Lang.text("Зв’язуємося з годинником…", "Contacting the clock…"),false);
        }
        worker.execute(new Runnable(){
            @Override public void run(){
                final Reply r=new Reply();
                try{ execute(r,clock,op,arg,extra); }
                catch(ClockLink.LostReply e){r.handoff=true;r.error=Lang.text("Втрачено зв’язок.", "Connection lost.");}
                catch(ClockLink.Problem e){r.error=e.getMessage();}
                catch(JSONException|IllegalArgumentException e){
                    r.error="decode".equals(op)?Lang.text("Це фото не вдалося відкрити. Виберіть інше.", "Could not open this photo. Choose another one."):
                            Lang.text("Невідомий формат відповіді. Перевірте IP і версію MiniCast.", "Unexpected response. Check the IP address and MiniCast version.");
                }catch(IOException|RuntimeException e){
                    r.error="decode".equals(op)?Lang.text("Не вдалося прочитати фото. Виберіть інше.", "Could not read the photo. Choose another one."):
                            Lang.text("Немає відповіді. Перевірте Wi-Fi та повторіть пошук.", "No response. Check Wi-Fi and search again.");
                }finally{
                    if(extra instanceof byte[])Arrays.fill((byte[])extra,(byte)0);
                }
                main.post(new Runnable(){
                    @Override public void run(){
                        if(ticket!=revision||isDestroyed()||isFinishing())return;
                        if(poll)polling=false;else progress(false);
                        try{
                            if(r.error!=null){
                                if(r.handoff){
                                    afterWifi(op);
                                    note(Lang.text("Відповідь не надійшла. Перевірте дисплей за 25 секунд.", "No response. Check the display in 25 seconds."),true);
                                }else note(r.error,true);
                            }else apply(op,arg,r);
                        }catch(JSONException|IllegalArgumentException e){
                            if("connect".equals(op))setup("start");
                            note(Lang.text("Не вдалося прочитати налаштування годинника.", "Could not read the clock settings."),true);
                        }
                        refreshAfter(5000);
                    }
                });
            }
        });
    }
    private void execute(Reply r,ClockLink c,String op,String arg,Object extra)throws IOException,JSONException{
        if("find".equals(op)){r.found=ClockFinder.find(getApplicationContext());return;}
        if("connect".equals(op)){
            r.link=new ClockLink(getApplicationContext(),arg);
            r.data=r.link.post("dial","1");
            if(r.link.pc)r.pc=r.link.post("pc","get");
            return;
        }
        if("decode".equals(op)){r.photo=Gallery.decode(getContentResolver(),(Uri)extra);return;}
        if(c==null)throw new IOException();
        if("poll".equals(op)){r.data=c.post("sources","1");return;}
        if("photo".equals(op)){c.photo(arg,Gallery.encode((Bitmap)extra));return;}
        if("join".equals(op)){c.join((byte[])extra);return;}
        c.verify();
        // In direct mode a clock with no internet has no time after a cold boot.
        if(("style".equals(op)||("select".equals(op)&&"pause".equals(arg)))&&c.post("dial","1").optLong("time")==0)
            c.post("time",String.valueOf(System.currentTimeMillis()/1000));
        switch(op){
            case "time":case "clock":case "forecast":
                c.post("time",String.valueOf(System.currentTimeMillis()/1000));
                if("clock".equals(op)){
                    Calendar now=Calendar.getInstance(TimeZone.getTimeZone("Europe/Kiev"));
                    c.post("clock",String.format(Locale.ROOT,"%02d%02d",now.get(Calendar.HOUR_OF_DAY),now.get(Calendar.MINUTE)));
                }
                if("forecast".equals(op)){
                    int[] coords=(int[])extra;
                    String weather=ClockLink.forecast(coords[0],coords[1]);
                    c.verify();
                    JSONObject d=c.post("dial","1");
                    if(!d.getBoolean("enabled")||DialEditor.coord(d,"lat")!=coords[0]||DialEditor.coord(d,"lon")!=coords[1])
                        throw new ClockLink.Problem(Lang.text("Місто змінилося. Оновіть налаштування.", "City changed. Refresh the settings."));
                    r.data=c.post("forecast",weather);
                }else r.data=c.post("dial","1");
                break;
            default:r.data=c.post(op,arg);
        }
    }
    private void afterWifi(String op){
        expected=unit.name;
        initial="";
        setup("join".equals(op)?"router":"ap");
    }
    private void apply(String op,String arg,Reply r)throws JSONException{
        switch(op){
            case "find":
                replies.removeAllViews();
                if(r.found.isEmpty()){
                    // Firmware advertises only in LAN mode. A directly joined AP
                    // is reachable on its fixed private address instead.
                    request("connect",AP,null);
                }else if(r.found.size()==1)request("connect",r.found.get(0),null);
                else{
                    for(String s:r.found)button(replies,"MiniCast  ·  "+s,"ip:"+s,false);
                    note(Lang.text("Знайдено кілька годинників. Виберіть потрібну адресу.", "Found more than one clock. Select an address."),false);
                }
                return;
            case "connect":
                if(!expected.isEmpty()&&!expected.equals(r.link.name)){
                    note(Lang.text("Це ", "This is ")+r.link.name+Lang.text(". Очікуємо ", ". Expected ")+expected+Lang.text(". Перевірте мережу або поверніться до трансляції.", ". Check the network or return to mirroring."),true);
                    return;
                }
                unit=r.link;initial=unit.ip;expected="";
                showIdentity(unit);
                photoId=SourceProtocol.newId();
                networkPage();
                editor=new DialEditor(this,pages[DIAL],r.data);
                desktopPage(r.pc);
                sourcePage();
                photoPage();
                setResult(RESULT_OK,new Intent().putExtra("ip",unit.ip));
                select(unit.ap?WIFI:DIAL);
                note(unit.ap?Lang.text("Мережу MiniCast перевірено. Знайдіть свій роутер.", "MiniCast network verified. Find your router."):Lang.text("Під’єднано. Для трансляції поверніться до «Екран».", "Connected. Go back to Screen to start mirroring."),false);
                return;
            case "networks":
                networks.removeAllViews();
                JSONArray list=r.data.getJSONArray("networks");
                List<JSONObject> points=new ArrayList<>();
                for(int i=0;i<Math.min(32,list.length());i++){
                    JSONObject p=list.getJSONObject(i);
                    if(PanelPolicy.ssid(p.getString("ssid")))points.add(p);
                }
                Collections.sort(points,new Comparator<JSONObject>(){
                    @Override public int compare(JSONObject a,JSONObject b){return Integer.compare(b.optInt("rssi"),a.optInt("rssi"));}
                });
                for(JSONObject p:points){
                    String name=p.getString("ssid");
                    button(networks,"\u2068"+name+"\u2069  ·  "+p.getInt("rssi")+" dBm","net:"+name,false);
                }
                note(points.isEmpty()?Lang.text("Мереж не знайдено. Введіть назву вручну.", "No networks found. Enter a network name."):Lang.text("Виберіть мережу й введіть її пароль.", "Select a network and enter its password."),false);return;
            case "direct":case "join":
                afterWifi(op);
                note("join".equals(op)?Lang.text("Запит прийнято. Зачекайте до 25 секунд і перевірте дисплей.", "Request accepted. Wait up to 25 seconds and check the display."):Lang.text("Під’єднайте телефон до точки MiniCast.", "Connect your phone to the MiniCast hotspot."),false);return;
            case "select":case "sources":case "poll":
                sources(r.data);
                note("select".equals(op)?Lang.text("Джерело оновлено.", "Source updated."):Lang.text("Список джерел актуальний.", "The source list is up to date."),false);return;
            case "style":case "dial":case "clock":case "time":case "forecast":
                editor.load(r.data,"style".equals(op));
                if("style".equals(op))note(Lang.text("Циферблат збережено. Потік призупинено.", "Clock face saved. Streaming paused."),false);
                else if("clock".equals(op))note(Lang.text("Показуємо збережений циферблат.", "Showing the saved clock face."),false);
                else if("dial".equals(op))note(Lang.text("Дані оновлено. Для завантаження дизайну натисніть «Скасувати зміни».", "Data updated. Tap Discard changes to load the saved design."),false);
                else if("time".equals(op))note("ntp".equals(r.data.optString("sync"))?Lang.text("Час уже звірено з мережею.", "Time is already synced with the network."):Lang.text("Час звірено з телефоном.", "Time synced with your phone."),false);
                else note(Lang.text("Прогноз оновлено через телефон.", "Forecast updated through your phone."),false);
                return;
            case "brightness":note(Lang.text("Яскравість змінено до перезапуску.", "Brightness changed until restart."),false);return;
            case "home":note(Lang.text("Дані з’єднання на дисплеї. Потік призупинено.", "Connection details are on the display. Streaming paused."),false);return;
            case "pc":reflectPC(r.data);note(Lang.text("Параметри ПК збережено.", "PC settings saved."),false);return;
            case "decode":decoded=r.photo;renderPhoto();note(Lang.text("Перевірте кадрування перед показом.", "Check the crop before showing the photo."),false);return;
            case "photo":note(Lang.text("Годинник отримав фото. Для повернення потоку відкрийте «Джерела».", "Photo sent to the clock. Open Sources to resume streaming."),false);
        }
    }
}
