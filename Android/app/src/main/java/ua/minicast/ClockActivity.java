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
    private static final String[] LAYOUTS={"Як на ПК","Пульс","Плитки","Фокус","Орбіта","Гра"};
    private static final String[] GAME={"Як на ПК","Вимкнено","Увімкнено"};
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
        note("Знайдіть годинник або під’єднайте його до роутера.",false);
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
            LinearLayout c=card(p,"3  ·  Поверніть телефон до роутера");
            hint(c,"Годиннику потрібно до 25 секунд. Виберіть на телефоні ту саму домашню мережу. Діапазон 5 ГГц підходить, якщо роутер дозволяє зв’язок між пристроями.");
            button(c,"Відкрити Wi-Fi телефона","systemRouter",true);
            hint(c,"Після повернення запуститься пошук. Якщо на дисплеї знову MiniCast, повторіть перший крок.");
        }
        if(!ap)existing(p,router);
        LinearLayout c=card(p,"1  ·  Під’єднайтеся до MiniCast");
        hint(c,"Для нового місця або першого запуску виберіть на телефоні "+(expected.isEmpty()?"мережу MiniCast-XXXXXX":expected)+
                ". Введіть 8 цифр з дисплея. Якщо Android запитає, залишайтеся в цій мережі без інтернету.");
        button(c,"Відкрити Wi-Fi телефона","systemAP",ap);
        button(c,"Я в MiniCast  ·  Перевірити","ap",!ap);
        c=card(p,"2  ·  Виберіть домашню мережу");
        hint(c,"Після перевірки MiniCast тут з’явиться список мереж 2,4 ГГц. Приготуйте пароль роутера.");
        if(!router)hint(c,"Потім поверніть телефон до домашньої мережі й знайдіть годинник.");
        if(ap)existing(p,false);
    }
    private void existing(LinearLayout p,boolean router){
        LinearLayout c=card(p,router?"4  ·  Знайдіть годинник":"Уже в одній мережі?");
        hint(c,"Пошук працює через локальний Wi-Fi. Якщо немає відповіді, введіть IP або виконайте кроки нижче.");
        button(c,"Знайти годинник","find",true);
        replies=stack();add(c,replies,0);
        address=input(c,"IP годинника",InputType.TYPE_CLASS_NUMBER|InputType.TYPE_NUMBER_FLAG_DECIMAL);
        address.setKeyListener(DigitsKeyListener.getInstance("0123456789."));
        address.setFilters(new InputFilter[]{new InputFilter.LengthFilter(15)});
        address.setText(initial);
        address.setHint("Наприклад, 192.168.1.42");
        button(c,"Під’єднати за IP","address",false);
    }
    private void networkPage(){
        LinearLayout p=pages[WIFI];
        p.removeAllViews();
        LinearLayout c;
        if(unit.ap){
            c=card(p,"2  ·  Wi-Fi годинника");
            hint(c,"Під’єднано до "+unit.name+". Знайдіть мережу 2,4 ГГц або введіть її назву вручну. Рекомендовано WPA2-Personal.");
            button(c,"Знайти мережі 2,4 ГГц","networks",false);
            networks=stack();add(c,networks,0);
            ssid=input(c,"Назва мережі",InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
            ssid.setFilters(new InputFilter[]{new InputFilter.LengthFilter(32)});
            password=input(c,"Пароль роутера  ·  8–63 байти",InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_VARIATION_PASSWORD|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
            password.setFilters(new InputFilter[]{new InputFilter.LengthFilter(63)});
            trusted=check(c,"Я звірив назву "+unit.name+" на дисплеї та у Wi-Fi телефона",false);
            hint(c,"Вводьте пароль лише у власній точці MiniCast. Застосунок його не зберігає. Годинник отримує пароль через локальний HTTP і запам’ятовує після підключення.");
            button(c,"Під’єднати до роутера","join",true);
            hint(c,"Або залишайтеся в MiniCast для прямої трансляції чи показу циферблата.");
        }else{
            c=card(p,"Локальна мережа");
            hint(c,unit.name+"  ·  "+unit.ip+"\nКерувати дисплеєм може кожен у цій мережі. Використовуйте довірений Wi-Fi.");
            button(c,"Змінити мережу годинника","askDirect",false);
            hint(c,"Для зміни роутера годинник спершу ввімкне власну точку доступу MiniCast.");
        }
        c=card(p,"З’єднання");
        button(c,"Показати IP на годиннику","home",false);
        hint(c,"Це призупиняє потік. Щоб відновити його, виберіть пристрій у «Джерелах».");
        button(c,"Пошук та інший годинник","other",false);
    }

    private void sourcePage(){
        LinearLayout p=pages[SOURCES];
        LinearLayout c=card(p,"Джерело сигналу");
        sourceMode=hint(c,"Оновлюємо список…");
        button(c,"Автовибір","pick:auto",false);
        button(c,"Циферблат  ·  Пауза","pick:pause",false);
        hint(c,"За ручного вибору годинник чекає на цей пристрій. Пауза вмикає циферблат. Дозвіл Android на показ залишається активним до зупинки трансляції.");
        c=card(p,"Доступні пристрої");
        devices=stack();add(c,devices,0);
        button(c,"Оновити список","sources",false);
        hint(c,"Список оновлюється кожні 5 секунд. Запустіть MiniCast Live на ПК або дозвольте показ у MiniCast Mirror на телефоні.");
    }
    private void sources(JSONObject result)throws JSONException{
        String serialized=result.toString();
        if(serialized.equals(sourceCache))return;
        JSONArray a=result.getJSONArray("sources");
        if(a.length()>10)throw new JSONException("sources");
        String mode=result.getString("mode"), active=result.getString("active");
        String policy="pause".equals(mode)?"Циферблат":("auto".equals(mode)?"Автовибір":"Ручний вибір");
        boolean online=false;
        devices.removeAllViews();
        for(int i=0;i<a.length();i++){
            JSONObject item=a.getJSONObject(i);
            String id=item.getString("id"),label=item.getString("name"),kind=item.getString("kind");
            if(!SourceProtocol.validId(id)||!SourceProtocol.validName(label))continue;
            String type="pc".equals(kind)?"ПК":"android".equals(kind)?"Android":"Браузер";
            boolean selected=id.equals(active);
            if(selected)online=true;
            button(devices,(selected?"✓  ":"")+type+"  ·  \u2068"+label+"\u2069\n"+id.substring(10),"pick:"+id,selected);
        }
        if(devices.getChildCount()==0)hint(devices,"Немає активних джерел.");
        sourceMode.setText(policy+"  ·  "+a.length()+" у мережі"+(!active.isEmpty()&&!online?"\nВибраний пристрій від’єднався.":""));
        sourceCache=serialized;
    }

    private void desktopPage(JSONObject data)throws JSONException{
        LinearLayout c=card(pages[DESKTOP],"Показники ПК");
        if(!unit.pc){
            hint(c,"Для вибору дизайну на годиннику потрібна прошивка 0.3.2.");
            return;
        }
        hint(c,"Для всіх ПК з MiniCast Live 0.8 або новішою версією. Виберіть потрібний ПК у «Джерелах».");
        layout=spinner(c,"Макет",LAYOUTS);
        game=spinner(c,"Автоматичний ігровий режим",GAME);
        reflectPC(data);
        hint(c,"Коли гра на передньому плані, автоматичний режим вмикає макет з FPS. Вибраний вручну макет «Гра» залишається активним завжди.");
        button(c,"Зберегти для ПК","pc",true);
        hint(c,"Зміни не перемикають джерело та не знімають паузу. Кольори й набір показників задаються на ПК.");
        button(c,"До джерел","tab2",false);
    }
    private void reflectPC(JSONObject d)throws JSONException{
        int l=d.getInt("layout"),g=d.getInt("game");
        PanelPolicy.pc(l,g);
        layout.setSelection(l+1); game.setSelection(g+1);
    }

    private void photoPage(){
        LinearLayout c=card(pages[PHOTO],"Фото з галереї");
        hint(c,"На годинник потрапить лише квадратний кадр 240 × 240. Оригінал та його метадані не передаються.");
        image=new ImageView(this);
        image.setContentDescription("Кадр для годинника");
        image.setScaleType(ImageView.ScaleType.FIT_CENTER);
        image.setVisibility(View.GONE);
        c.addView(image, FULL,dp(220));
        button(c,"Вибрати фото","gallery",false);
        crop=check(c,"Заповнити квадрат по центру",true);
        crop.setOnCheckedChangeListener(new CompoundButton.OnCheckedChangeListener(){
            @Override public void onCheckedChanged(CompoundButton b,boolean value){renderPhoto();}
        });
        send=button(c,"Показати фото на годиннику","askPhoto",true);
        send.setVisibility(View.GONE);
        hint(c,"Фото замінить потік приблизно на 15 секунд, потім з’явиться циферблат. Щоб повернути показники ПК, знову виберіть його в «Джерелах».");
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
            note("Введіть пароль вибраної мережі.",false);return;
        }
        if(tag.startsWith("pick:")){request("select",tag.substring(5),null);return;}
        switch(tag){
            case "find": request("find",null,null);return;
            case "ap": request("connect",AP,null);return;
            case "address":
                String ip=address.getText().toString().trim();
                if(MainActivity.privateIp(ip))request("connect",ip,null);
                else note("Введіть локальну IPv4-адресу без порту.",true);
                return;
            case "systemRouter":case "systemAP":
                if(MirrorService.running){note("Спершу зупиніть трансляцію телефона.",true);return;}
                returning="systemAP".equals(tag)?"ap":"router";
                try{startActivity(new Intent(Settings.ACTION_WIFI_SETTINGS));}
                catch(RuntimeException unavailable){
                    returning="";
                    note("Відкрийте Wi-Fi в системних налаштуваннях вручну.",true);
                }
                return;
        }
        if(unit==null)return;
        switch(tag){
            case "other":
                confirm("Змінити годинник?","Незбережені зміни в панелі буде скасовано. Мережа годинника не зміниться.","До пошуку","forget");
                return;
            case "forget":
                initial=unit.ip;expected="";setup("start");
                request("find",null,null);return;
            case "askDirect":
                confirm("Змінити Wi-Fi?","Годинник від’єднається від роутера. Потік зупиниться. Після цього виберіть "+unit.name+" на телефоні.","Увімкнути MiniCast","direct");
                return;
            case "direct":case "join":
                if(MirrorService.running){note("Спершу зупиніть трансляцію телефона.",true);return;}
                if("join".equals(tag)){
                    if(!unit.ap || trusted==null || !trusted.isChecked()){
                        note("Звірте назву мережі MiniCast на дисплеї та підтвердьте вибір.",true);
                        return;
                    }
                    if(!PanelPolicy.ssid(ssid.getText().toString())){
                        note("Назва Wi-Fi має містити від 1 до 32 байтів.",true);return;
                    }
                    byte[] bytes;
                    try{bytes=PanelPolicy.join(ssid.getText().toString(),password.getText());}
                    catch(IllegalArgumentException bad){note("Пароль має містити від 8 до 63 байтів.",true);return;}
                    password.getText().clear();
                    trusted.setChecked(false);
                    request(tag,null,bytes);
                }else request(tag,"1",null);
                return;
            case "home":case "sources":case "networks":case "dial":case "time":case "clock":
                request(tag,"1",null);return;
            case "pc": request(tag,PanelPolicy.pc(layout.getSelectedItemPosition()-1,game.getSelectedItemPosition()-1),null);return;
            case "style":
                try{request(tag,editor.style(),null);}
                catch(IllegalArgumentException e){note("Перевірте координати. Широта від −90 до 90, довгота від −180 до 180.",true);}
                return;
            case "reset":
                editor.reset();
                note("Повернуто налаштування з годинника.",false);return;
            case "brightness":request(tag,String.valueOf(editor.level()),null);return;
            case "askWeather":
                if(!editor.allowForecast()){note("Увімкніть погоду й збережіть вибране місто.",true);return;}
                confirm("Оновити прогноз?","Телефон передасть збережені координати "
                        +PanelPolicy.decimal(editor.lat)+", "+PanelPolicy.decimal(editor.lon)
                        +" сервісу Open-Meteo та надішле прогноз годиннику.","Оновити","forecast");
                return;
            case "forecast":request(tag,null,new int[]{editor.lat,editor.lon});return;
            case "gallery":
                if(MirrorService.running){note("Спершу зупиніть трансляцію, щоб не показати приватні фото.",true);return;}
                try{startActivityForResult(new Intent(Intent.ACTION_GET_CONTENT).setType("image/*")
                        .addCategory(Intent.CATEGORY_OPENABLE).putExtra(Intent.EXTRA_LOCAL_ONLY,true),PICK_IMAGE);}
                catch(RuntimeException e){note("Галерея на телефоні недоступна.",true);}
                return;
            case "askPhoto":
                confirm("Показати фото?","Дисплей "+unit.name+" перемкнеться на вибране фото. Зображення передається локально через HTTP.","Показати","photo");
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
            note("find".equals(op)?"Шукаємо годинник у Wi-Fi…":
                    "connect".equals(op)?"Перевіряємо MiniCast "+arg+"…":
                    "networks".equals(op)?"Шукаємо мережі 2,4 ГГц…":
                    "decode".equals(op)?"Готуємо кадр…":"Зв’язуємося з годинником…",false);
        }
        worker.execute(new Runnable(){
            @Override public void run(){
                final Reply r=new Reply();
                try{ execute(r,clock,op,arg,extra); }
                catch(ClockLink.LostReply e){r.handoff=true;r.error="Втрачено зв’язок.";}
                catch(ClockLink.Problem e){r.error=e.getMessage();}
                catch(JSONException|IllegalArgumentException e){
                    r.error="decode".equals(op)?"Це фото не вдалося відкрити. Виберіть інше.":
                            "Невідомий формат відповіді. Перевірте IP і версію MiniCast.";
                }catch(IOException|RuntimeException e){
                    r.error="decode".equals(op)?"Не вдалося прочитати фото. Виберіть інше.":
                            "Немає відповіді. Перевірте Wi-Fi та повторіть пошук.";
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
                                    note("Відповідь не надійшла. Перевірте дисплей за 25 секунд.",true);
                                }else note(r.error,true);
                            }else apply(op,arg,r);
                        }catch(JSONException|IllegalArgumentException e){
                            if("connect".equals(op))setup("start");
                            note("Не вдалося прочитати налаштування годинника.",true);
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
                        throw new ClockLink.Problem("Місто змінилося. Оновіть налаштування.");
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
                    note("Знайдено кілька годинників. Виберіть потрібну адресу.",false);
                }
                return;
            case "connect":
                if(!expected.isEmpty()&&!expected.equals(r.link.name)){
                    note("Це "+r.link.name+". Очікуємо "+expected+". Перевірте мережу або поверніться до трансляції.",true);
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
                note(unit.ap?"Мережу MiniCast перевірено. Знайдіть свій роутер.":"Під’єднано. Для трансляції поверніться до «Екран».",false);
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
                note(points.isEmpty()?"Мереж не знайдено. Введіть назву вручну.":"Виберіть мережу й введіть її пароль.",false);return;
            case "direct":case "join":
                afterWifi(op);
                note("join".equals(op)?"Запит прийнято. Зачекайте до 25 секунд і перевірте дисплей.":"Під’єднайте телефон до точки MiniCast.",false);return;
            case "select":case "sources":case "poll":
                sources(r.data);
                note("select".equals(op)?"Джерело оновлено.":"Список джерел актуальний.",false);return;
            case "style":case "dial":case "clock":case "time":case "forecast":
                editor.load(r.data,"style".equals(op));
                if("style".equals(op))note("Циферблат збережено. Потік призупинено.",false);
                else if("clock".equals(op))note("Показуємо збережений циферблат.",false);
                else if("dial".equals(op))note("Дані оновлено. Для завантаження дизайну натисніть «Скасувати зміни».",false);
                else if("time".equals(op))note("ntp".equals(r.data.optString("sync"))?"Час уже звірено з мережею.":"Час звірено з телефоном.",false);
                else note("Прогноз оновлено через телефон.",false);
                return;
            case "brightness":note("Яскравість змінено до перезапуску.",false);return;
            case "home":note("Дані з’єднання на дисплеї. Потік призупинено.",false);return;
            case "pc":reflectPC(r.data);note("Параметри ПК збережено.",false);return;
            case "decode":decoded=r.photo;renderPhoto();note("Перевірте кадрування перед показом.",false);return;
            case "photo":note("Годинник отримав фото. Для повернення потоку відкрийте «Джерела».",false);
        }
    }
}
