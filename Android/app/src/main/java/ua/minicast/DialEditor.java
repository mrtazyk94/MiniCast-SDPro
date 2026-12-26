package ua.minicast;

import android.graphics.*;
import android.os.SystemClock;
import android.text.InputType;
import android.text.method.DigitsKeyListener;
import android.view.View;
import android.widget.*;
import java.util.*;
import org.json.JSONObject;
import org.json.JSONException;

import static ua.minicast.PanelPolicy.*;

final class DialEditor {
    private final PanelBase ui;
    private final Spinner face,palette,rotation,city;
    private final CheckBox seconds,weather;
    private final EditText latitude,longitude;
    private final LinearLayout custom,location;
    private final TextView light,summary;
    private final SeekBar brightness;
    private final Preview preview;
    private JSONObject saved;
    private long stamp;
    int lat,lon;

    DialEditor(PanelBase ui, LinearLayout page, JSONObject dial) throws JSONException {
        this.ui=ui;
        LinearLayout c=ui.card(page,null);
        c.setBackground(ui.shape(PanelBase.DARK,20,0));
        TextView title=ui.text(Lang.text("Ескіз циферблата", "Clock face preview"),16,Color.WHITE,true);
        title.setGravity(android.view.Gravity.CENTER);
        ui.add(c,title,0);
        preview=new Preview();
        preview.setContentDescription(Lang.text("Ескіз вибраного дизайну", "Preview of the selected design"));
        LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(PanelBase.FULL,ui.dp(194));
        p.topMargin=ui.dp(12);
        c.addView(preview,p);
        summary=ui.text("",14,0xffcaeee4,false);
        summary.setGravity(android.view.Gravity.CENTER);
        ui.add(c,summary,12);
        c=ui.card(page,Lang.text("Оформлення", "Appearance"));
        face=ui.spinner(c,Lang.text("Циферблат", "Clock face"),Lang.english()?FACES_EN:FACES);
        palette=ui.spinner(c,Lang.text("Палітра", "Palette"),Lang.english()?PALETTES_EN:PALETTES);
        seconds=ui.check(c,Lang.text("Показувати секунди", "Show seconds"),true);
        rotation=ui.spinner(c,Lang.text("Зміна дизайну", "Rotate clock faces"),new String[]{Lang.text("Без зміни", "Off"),Lang.text("Кожні 10 с", "Every 10 seconds"),Lang.text("Кожні 15 с", "Every 15 seconds"),Lang.text("Кожні 30 с", "Every 30 seconds"),Lang.text("Щохвилини", "Every minute"),Lang.text("Кожні 5 хв", "Every 5 minutes")});
        brightness=new SeekBar(ui);
        brightness.setMin(5);brightness.setMax(100);
        brightness.setSaveEnabled(false);
        brightness.setMinimumHeight(ui.dp(44));
        light=ui.caption(c,Lang.text("Яскравість", "Brightness"),brightness);
        ui.button(c,Lang.text("Застосувати тільки яскравість", "Apply brightness only"),"brightness",false);
        ui.hint(c,Lang.text("Тимчасова яскравість діє до перезапуску. Щоб зберегти її, збережіть циферблат.", "Temporary brightness lasts until restart. Save the clock face to keep it."));
        c=ui.card(page,Lang.text("Погода й час", "Weather and time"));
        weather=ui.check(c,Lang.text("Прогноз і схід сонця", "Forecast and sunrise"),true);
        location=ui.stack();
        ui.add(c,location,0);
        city=ui.spinner(location,Lang.text("Місто", "City"),Lang.english()?CITIES_EN:CITIES);
        custom=ui.stack();
        ui.add(location,custom,0);
        int type=InputType.TYPE_CLASS_NUMBER|InputType.TYPE_NUMBER_FLAG_DECIMAL|InputType.TYPE_NUMBER_FLAG_SIGNED;
        latitude=ui.input(custom,Lang.text("Широта  ·  від −90 до 90", "Latitude  ·  −90 to 90"),type);
        longitude=ui.input(custom,Lang.text("Довгота  ·  від −180 до 180", "Longitude  ·  −180 to 180"),type);
        for(EditText field:new EditText[]{latitude,longitude}){
            field.setKeyListener(DigitsKeyListener.getInstance("0123456789-+.,"));
            field.setRawInputType(type);
        }
        ui.hint(location,Lang.text("Годинник запитує прогноз для вибраних координат в Open-Meteo приблизно кожні 20 хвилин без трансляції.", "When idle, the clock requests a forecast from Open-Meteo for the selected coordinates about every 20 minutes."));
        ui.hint(c,Lang.text("Часовий пояс годинника — Київ. Нові дані з мережі мають пріоритет над часом телефона.", "The clock uses Kyiv time. Fresh network time takes precedence over your phone’s time."));
        c=ui.card(page,Lang.text("Показ на дисплеї", "Clock display"));
        ui.hint(c,Lang.text("Збереження призупиняє потік і вмикає цей циферблат. Для повернення до ПК відкрийте «Джерела».", "Saving pauses streaming and shows this clock face. Open Sources to switch back to the PC."));
        ui.button(c,Lang.text("Зберегти й показати", "Save and show"),"style",true);
        ui.button(c,Lang.text("Скасувати зміни", "Discard changes"),"reset",false);
        ui.button(c,Lang.text("Показати збережений циферблат", "Show saved clock face"),"clock",false);
        ui.button(c,Lang.text("Звірити час із телефоном", "Sync time with phone"),"time",false);
        ui.button(c,Lang.text("Отримати погоду через телефон", "Get weather via phone"),"askWeather",false);
        ui.hint(c,Lang.text("Для погоди через телефон спочатку збережіть місто. Цей запит використовує інтернет телефона.", "Save the city first. This request uses your phone’s internet connection."));
        ui.button(c,Lang.text("Оновити дані з годинника", "Refresh data from clock"),"dial",false);

        final AdapterView.OnItemSelectedListener changed=new AdapterView.OnItemSelectedListener(){
            @Override public void onItemSelected(AdapterView<?> parent, View v,int pos,long id){reflect();}
            @Override public void onNothingSelected(AdapterView<?> parent){}
        };
        face.setOnItemSelectedListener(changed);
        palette.setOnItemSelectedListener(changed);
        city.setOnItemSelectedListener(changed);
        CompoundButton.OnCheckedChangeListener toggled=new CompoundButton.OnCheckedChangeListener(){
            @Override public void onCheckedChanged(CompoundButton b,boolean checked){reflect();}
        };
        weather.setOnCheckedChangeListener(toggled);
        seconds.setOnCheckedChangeListener(toggled);
        brightness.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener(){
            public void onProgressChanged(SeekBar b,int n,boolean fromUser){reflect();}
            public void onStartTrackingTouch(SeekBar b){}
            public void onStopTrackingTouch(SeekBar b){}
        });
        load(dial,true);
    }

    static int coord(JSONObject d,String name)throws JSONException {
        double value=d.getDouble(name);
        if(!Double.isFinite(value)||Math.abs(value)>("lat".equals(name)?90:180))throw new JSONException("coordinate");
        return (int)Math.round(100000*value);
    }
    void load(JSONObject d,boolean apply) throws JSONException {
        int y=coord(d,"lat"),x=coord(d,"lon");
        PanelPolicy.style(d.getInt("face"),d.getInt("palette"),d.getBoolean("seconds"),d.getInt("rotation"),
                d.getInt("brightness"),d.getBoolean("enabled"),y,x);
        saved=d;lat=y;lon=x;stamp=SystemClock.elapsedRealtime();
        String sync="ntp".equals(d.optString("sync"))?Lang.text("час із мережі", "network time"):d.optLong("time")>0?Lang.text("час із телефона", "phone time"):Lang.text("час не звірено", "time not synced");
        String wx=!d.getBoolean("enabled")?Lang.text("Погоду вимкнено", "Weather off"):
                d.optBoolean("weather")?(d.optBoolean("stale")?Lang.text("Застарілі дані · ", "Out of date · "):"")+d.optInt("temp")+" °C  ·  "+d.optInt("age")/60+Lang.text(" хв тому", " min ago"):
                "error".equals(d.optString("status"))?Lang.text("Немає зв’язку з Open-Meteo", "Cannot reach Open-Meteo"):Lang.text("Очікуємо прогноз", "Waiting for forecast");
        summary.setText(Lang.text("Київ  ·  ", "Kyiv  ·  ")+sync+"\n"+wx);
        if(apply)reset();else reflect();
    }
    void reset(){
        face.setSelection(saved.optInt("face"));
        palette.setSelection(saved.optInt("palette"));
        seconds.setChecked(saved.optBoolean("seconds"));
        rotation.setSelection(PanelPolicy.rotation(saved.optInt("rotation")));
        brightness.setProgress(saved.optInt("brightness"));
        weather.setChecked(saved.optBoolean("enabled"));
        city.setSelection(city(lat,lon));
        latitude.setText(decimal(lat)); longitude.setText(decimal(lon));
        reflect();
    }
    private void reflect(){
        custom.setVisibility(city.getSelectedItemPosition()==PLACES.length?View.VISIBLE:View.GONE);
        location.setVisibility(weather.isChecked()?View.VISIBLE:View.GONE);
        light.setText(Lang.text("Яскравість  ·  ", "Brightness  ·  ")+level()+" %");
        preview.setAlpha(0.54f+level()*.0046f);
        preview.invalidate();
    }
    int level(){return brightness.getProgress();}
    private int[] point() {
        int selected=city.getSelectedItemPosition();
        if(selected>=0&&selected<PLACES.length)return PLACES[selected];
        return new int[]{coordinate(latitude.getText().toString(),90),coordinate(longitude.getText().toString(),180)};
    }
    boolean same(){
        try{int[] p=point();return lat==p[0]&&lon==p[1];}
        catch(IllegalArgumentException e){return false;}
    }
    boolean allowForecast(){return weather.isChecked()&&saved.optBoolean("enabled")&&same();}
    String style(){
        int[] point=weather.isChecked()?point():new int[]{lat,lon};
        return PanelPolicy.style(face.getSelectedItemPosition(),palette.getSelectedItemPosition(),seconds.isChecked(),
                ROTATION[rotation.getSelectedItemPosition()],level(),weather.isChecked(),point[0],point[1]);
    }

    private static final int[][] COLORS={
            {0xff061917,0xff103431,0xfff3fff9,0xff9cbdb7,0xff50f1bc,0xffffd17c},
            {0xff091730,0xff152b50,0xfff2f8ff,0xff90b5de,0xff67c9ff,0xffffd084},
            {0xff21110e,0xff402420,0xfffff7e9,0xffd4aa96,0xffff934d,0xffffde80},
            {0xfff2f4f0,0xffe3eae6,0xff152627,0xff57706c,0xff007660,0xffca6000}
    };
    static String hm(int min){return String.format(Locale.ROOT,"%02d:%02d",min/60,min%60);}
    private final class Preview extends View {
        final Paint p=new Paint(Paint.ANTI_ALIAS_FLAG);
        Preview(){super(ui);p.setTextAlign(Paint.Align.CENTER);p.setTypeface(Typeface.DEFAULT_BOLD);p.setStrokeCap(Paint.Cap.ROUND);}
        void label(Canvas c,String s,float x,float y,int size,int color){
            p.setColor(color);p.setTextSize(size);c.drawText(s,x,y-(p.ascent()+p.descent())/2,p);
        }
        void hand(Canvas c,double n,int len,int width,int color){
            p.setColor(color);p.setStrokeWidth(width);
            c.drawLine(120,120,(float)(120+Math.sin(n*Math.PI/30)*len),(float)(120-Math.cos(n*Math.PI/30)*len),p);
        }
        @Override protected void onDraw(Canvas c){
            if(saved==null)return;
            long now=SystemClock.elapsedRealtime(),epoch=saved.optLong("time");
            Calendar t=Calendar.getInstance(TimeZone.getTimeZone(epoch>0?"UTC":"Europe/Kiev"));
            if(epoch>0)t.setTimeInMillis((epoch+saved.optLong("offset"))*1000+now-stamp);
            int h=t.get(Calendar.HOUR_OF_DAY),m=t.get(Calendar.MINUTE),s=t.get(Calendar.SECOND);
            String time=hm(h*60+m),sec=String.format(Locale.ROOT,"%02d",s);
            String date=String.format(Locale.ROOT,"%02d.%02d.%04d",t.get(Calendar.DAY_OF_MONTH),t.get(Calendar.MONTH)+1,t.get(Calendar.YEAR));
            int[] k=COLORS[Math.max(0,palette.getSelectedItemPosition())];
            int f=face.getSelectedItemPosition();
            boolean ss=seconds.isChecked(),wx=weather.isChecked()&&saved.optBoolean("weather")&&same();
            float side=Math.min(getWidth(),getHeight());
            c.save();c.translate((getWidth()-side)/2,(getHeight()-side)/2);
            c.scale(side/240,side/240);
            p.setColor(k[0]);c.drawRoundRect(0,0,240,240,15,15,p);
            if(f==1){
                for(int i=0;i<60;i++){
                    p.setColor(i%5==0?k[4]:k[3]);p.setStrokeWidth(i%5==0?4:1);
                    c.drawLine(120,9,120,i%5==0?21:14,p);c.rotate(6,120,120);
                }
                label(c,"12",120,39,19,k[2]); label(c,"6",120,201,19,k[2]);
                label(c,"9",39,120,19,k[2]); label(c,"3",201,120,19,k[2]);
                label(c,date.substring(0,5),120,166,13,k[3]);
                hand(c,5*h+m/12.,52,8,k[2]);hand(c,m,82,5,k[4]);if(ss)hand(c,s,94,2,k[5]);
                p.setColor(k[5]);c.drawCircle(120,120,5,p);
            }else if(f==0||f==4){
                label(c,date,120,32,19,k[2]);
                for(int n=0;n<2;n++){
                    int x=9+114*n;
                    if(f==4){p.setColor(k[1]);c.drawRoundRect(x,61,x+108,179,13,13,p);}
                    label(c,n==0?time.substring(0,2):time.substring(3),x+54,120,77,n==0?k[2]:k[4]);
                    if(f==4){p.setColor(k[0]);c.drawRect(x,119,x+108,122,p);}
                }
                if(f==0)label(c,":",120,116,42,k[5]);
                String bottom=wx&&f==0?saved.optInt("temp")+" °C":"";
                label(c,bottom+(ss?(bottom.isEmpty()?"":"     ")+sec+Lang.text(" с", " s"):""),120,207,21,k[5]);
            }else{
                label(c,(f==2?Lang.text("ПОГОДА", "WEATHER"):Lang.text("СОНЦЕ", "SUN"))+"   "+time+(ss?":"+sec:""),120,28,17,k[4]);
                if(!wx)label(c,weather.isChecked()?Lang.text("НЕМАЄ ДАНИХ", "NO DATA"):Lang.text("ПОГОДУ ВИМКНЕНО", "WEATHER OFF"),120,121,17,k[3]);
                else if(f==2){
                    label(c,saved.optInt("temp")+"°",120,94,60,k[2]);
                    label(c,Lang.text("Відчувається як ", "Feels like ")+saved.optInt("feels")+"°",120,148,16,k[3]);
                    label(c,saved.optInt("humidity")+"%     "+saved.optInt("wind")+Lang.text(" км/год", " km/h"),120,199,19,k[4]);
                }else{
                    int a=saved.optInt("sunrise"),b=saved.optInt("sunset");
                    for(int n=0;n<=60;n++){p.setColor(k[5]);c.drawCircle(24+3.2f*n,137-67*(float)Math.sin(n*Math.PI/60),2,p);}
                    label(c,b>a?hm(a)+"            "+hm(b):"—",120,160,19,k[2]);
                    label(c,b>a?Lang.text("День   ", "Daylight   ")+hm(b-a):Lang.text("Немає даних", "No data"),120,205,17,k[4]);
                }
            }
            c.restore();
            if(isShown())postInvalidateDelayed(1000);
        }
    }
}
