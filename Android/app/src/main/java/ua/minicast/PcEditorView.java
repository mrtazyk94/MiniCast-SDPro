package ua.minicast;

import android.content.res.ColorStateList;
import android.graphics.*;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.os.Build;
import android.view.*;
import android.widget.*;
import static ua.minicast.Lang.text;
import static ua.minicast.PcArt.*;

/** All controls are native. Only the sample clock is drawn on Canvas. */
final class PcEditorView implements View.OnClickListener {
    static final int INK=0xff11282e, MUTED=0xff53696e, GREEN=0xff007462, LINE=0xffd8e1e1,
            BG=0xfff3f5f4, PAPER=Color.WHITE, DARK=0xff0d282d, SOFT=0xffe1f5ed, RED=0xffa43922;
    private final PcEditorActivity ui;
    final String[] styles={text("Пульс","Pulse"),text("Плитки","Tiles"),text("Фокус","Focus"),text("Орбіта","Orbit"),text("Гра","Game")};
    private final String[] themes={text("Лагуна","Lagoon"),text("Ірис","Iris"),text("Бурштин","Amber"),
            text("М’ята","Mint"),text("Папір","Paper"),text("Графіт","Graphite")};
    final String[] metrics={
            text("Приховати","Hide"),text("Температура CPU","CPU temperature"),text("Температура SSD","SSD temperature"),
            text("Температура GPU","GPU temperature"),text("Завантаження CPU","CPU load"),text("Завантаження GPU","GPU load"),
            text("Пам’ять RAM, %","RAM load, %"),text("Зайнято RAM","RAM used"),text("Вільно RAM","RAM free"),
            text("Усього RAM","Total RAM"),text("Вільно на диску ОС","OS drive free"),text("Заряд батареї","Battery"),
            text("Мережа · прийом","Download"),text("Мережа · віддача","Upload"),text("Час роботи ПК","PC uptime"),
            text("Час із секундами","Time with seconds"),text("Дата","Date"),text("FPS у грі","Game FPS")
    };
    private final Button[] stylesUI=new Button[5],numbers=new Button[6],keys=new Button[6],colors=new Button[6];
    private final LinearLayout[] rows=new LinearLayout[6];
    private final TextView status,connection,activeTitle;
    private final Button undo,background,connect,save,secondarySave,localLoad;
    private final CheckBox tint,autoGame;
    private final PcPreview preview;
    private final int margin;
    private final boolean compact;
    private final ScrollView scroll;
    private final LinearLayout page;
    private final TextView savedState;
    final PcBoardView board;
    private final Button boardTab,classicTab;
    private final LinearLayout classicGroup,boardGroup;
    private LinearLayout section;
    private final CheckBox enabled;
    private boolean syncing;

    PcEditorView(final PcEditorActivity ui){
        this.ui=ui;
        int width=ui.getResources().getConfiguration().screenWidthDp;
        float font=ui.getResources().getConfiguration().fontScale;
        margin=Math.max(width<360?10:16,(width-510)/2);
        compact=width<360||font>=1.17f;
        LinearLayout root=stack();root.setBackgroundColor(BG);
        root.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        root.setImportantForContentCapture(View.IMPORTANT_FOR_CONTENT_CAPTURE_NO_EXCLUDE_DESCENDANTS);
        Window window=ui.getWindow();
        window.addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        window.setStatusBarColor(BG);window.setNavigationBarColor(PAPER);
        window.getDecorView().setSystemUiVisibility(View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR|View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR);
        if(Build.VERSION.SDK_INT>=35)root.setOnApplyWindowInsetsListener(new View.OnApplyWindowInsetsListener(){
            @Override public WindowInsets onApplyWindowInsets(View v,WindowInsets insets){
                Insets bounds=insets.getInsets(WindowInsets.Type.systemBars()|WindowInsets.Type.displayCutout()|WindowInsets.Type.ime());
                v.setPadding(bounds.left,bounds.top,bounds.right,bounds.bottom);return insets;
            }
        });

        LinearLayout head=row();pad(head,margin,7,margin,5);
        Button back=button("‹","back",false);back.setTextSize(28);pad(back,0,0,0,0);
        back.setContentDescription(text("Назад","Back"));head.addView(back,dp(46),dp(46));
        TextView title=label(text("Мої екрани","My displays"),compact?18:21,INK,true);
        pad(title,9,0,4,0);head.addView(title,weight(1));
        undo=button(text("↶  Скасувати дію","↶  Undo"),"undo",false);
        undo.setTextSize(13);undo.setMaxWidth(dp(compact?104:133));
        head.addView(undo);root.addView(head,-1,-2);

        scroll=new ScrollView(ui);
        page=stack();pad(page,margin,0,margin,22);scroll.addView(page);
        section=page;
        root.addView(scroll,new LinearLayout.LayoutParams(-1,0,1));

        LinearLayout session=card(null,PAPER);
        LinearLayout line=row();add(session,line,0);
        connection=label("",14,INK,true);pad(connection,0,0,7,0);line.addView(connection,weight(1));
        connect=button(text("Під’єднати ПК","Connect PC"),"connect",true);
        connect.setMaxWidth(dp(compact?125:158));line.addView(connect);
        savedState=label("",13,MUTED,false);add(session,savedState,5);
        LinearLayout tabs=row();add(page,tabs,10);
        boardTab=button(text("Конструктор","Builder"),"tabBoard",false);
        classicTab=button(text("5 макетів ПК","5 PC layouts"),"tabClassic",false);
        weighted(tabs,boardTab,1,6);weighted(tabs,classicTab,1,6);
        enabled=check(page,text("Власний екран у Live","Use my custom page in Live"),"board.toggle");
        boardGroup=stack();add(page,boardGroup,0);section=boardGroup;
        board=new PcBoardView(this,ui,width-2*margin,compact);
        classicGroup=stack();add(page,classicGroup,0);section=classicGroup;

        LinearLayout stage=card(null,DARK);
        LinearLayout info=row();add(stage,info,0);
        activeTitle=label("",18,PAPER,true);info.addView(activeTitle,weight(1));
        info.addView(label(text("Приклад · 240 × 240","Sample · 240 × 240"),12,0xffabdfd2,false));
        preview=new PcPreview(ui,new PcPreview.Listener(){
            public void selected(int slot){ui.action("metric"+slot);}
            public void swap(int a,int b){ui.swap(a,b);}
        });
        int side=Math.max(175,Math.min(238,width-2*margin-66));
        LinearLayout.LayoutParams pp=new LinearLayout.LayoutParams(dp(side),dp(side));
        pp.gravity=Gravity.CENTER_HORIZONTAL;pp.topMargin=dp(11);stage.addView(preview,pp);
        TextView hint=label(text("Торкніться показника, щоб замінити його. Перетягніть на іншу позицію, щоб поміняти місцями.",
                "Tap a reading to change it. Drag it onto another slot to swap them."),13,0xffbfdfd8,false);
        hint.setGravity(Gravity.CENTER);add(stage,hint,9);
        LinearLayout nav=row();add(stage,nav,10);
        for(int i=0;i<5;i++){
            if(i==3&&compact){nav=row();add(stage,nav,5);}
            Button b=stylesUI[i]=button(styles[i],"style"+i,false);
            b.setTextSize(compact?14:13);pad(b,1,6,1,6);
            weighted(nav,b,1,4);
        }

        LinearLayout metricsBox=card(text("Показники","Metrics"),PAPER);
        for(int i=0;i<6;i++){
            LinearLayout r=rows[i]=row();add(metricsBox,r,5);
            pad(r,1,2,1,2);
            Button n=numbers[i]=button(String.valueOf(i+1),"slot"+i,false);
            n.setTextSize(13);pad(n,0,0,0,0);n.setContentDescription(text("Підсвітити позицію ","Highlight slot ")+(i+1));
            r.addView(n,dp(29),dp(43));
            Button k=keys[i]=button("","metric"+i,false);
            k.setTextSize(compact?13:14);k.setGravity(Gravity.START|Gravity.CENTER_VERTICAL);
            k.setBackgroundColor(Color.TRANSPARENT);pad(k,6,4,3,4);
            r.addView(k,weight(1));
            Button color=colors[i]=button("","color"+i,false);
            pad(color,0,0,0,0);color.setTextSize(17);
            r.addView(color,dp(37),dp(40));
            for(int d=-1;d<=1;d+=2){
                Button move=button(d<0?"↑":"↓",(d<0?"up":"down")+i,false);
                move.setTextSize(20);move.setBackgroundColor(Color.TRANSPARENT);pad(move,0,0,0,0);
                move.setContentDescription((d<0?text("Вище","Move up"):text("Нижче","Move down"))+" · "+(i+1));
                boolean valid=i+d>=0&&i+d<6;move.setEnabled(valid);move.setAlpha(valid?1f:.22f);
                r.addView(move,dp(compact?34:38),dp(46));
            }
        }
        add(metricsBox,label(text("Колір переміщується разом із показником. Якщо температура GPU не займає окрему позицію, вона з’явиться біля навантаження GPU.",
                "Colors move with their readings. GPU temperature appears next to GPU load unless it has its own slot."),13,MUTED,false),9);

        LinearLayout palette=card(text("Кольори","Colors"),PAPER);
        for(int i=0;i<6;i+=3){
            LinearLayout group=row();add(palette,group,7);
            for(int j=i;j<i+3;j++){
                int[] colors=PcBook.PALETTES[j];
                LinearLayout chip=stack();
                chip.setBackground(shape(opaque(colors[0]),12,LINE));pad(chip,5,9,5,9);
                TextView caption=label(themes[j],13,opaque(ink(colors[0])),true);
                caption.setGravity(Gravity.CENTER);add(chip,caption,0);
                LinearLayout swatches=row();add(chip,swatches,6);
                for(int a=1;a<7;a++){
                    View dot=new View(ui);dot.setBackground(shape(opaque(colors[a]),4,0));
                    LinearLayout.LayoutParams size=new LinearLayout.LayoutParams(0,dp(10),1);
                    if(a>1)size.leftMargin=dp(2);swatches.addView(dot,size);
                }
                chip.setTag("theme"+j);chip.setOnClickListener(this);chip.setFocusable(true);
                chip.setContentDescription(text("Палітра ","Palette ")+themes[j]);
                weighted(group,chip,1,5);
            }
        }
        background=button("","background",false);add(palette,background,10);
        tint=check(palette,text("Фарбувати й числа","Tint numbers too"),"tint");
        add(palette,label(text("Торкніться кольорової кнопки в рядку або кольору тла для вибору RGB чи HEX. Контраст тексту коригується автоматично.",
                "Tap a slot color or the background to choose RGB or hex. Text contrast adjusts automatically."),13,MUTED,false),4);
        add(palette,button(text("Відновити макет","Reset layout"),"default",false),11);

        LinearLayout behavior=card(text("Ігровий режим","Game mode"),PAPER);
        autoGame=check(behavior,text("Автоматично вмикати «Гру» за FPS","Auto-switch to Game when FPS is detected"),"game");
        add(behavior,label(text("Коли макет уже містить FPS, він залишається на екрані. Щоб використовувати вибір ПК на годиннику, у «ПК і гра» оберіть «Як на ПК».",
                "Layouts with an FPS reading stay on screen. To follow these preferences, choose “As on PC” on the clock’s PC & game tab."),13,MUTED,false),2);
        section=page;
        LinearLayout files=card(text("Копія на телефоні","On this phone"),PAPER);
        add(files,label(text("Макети ПК й власні сторінки зберігаються в одному файлі JSON. Для обміну власними сторінками потрібна Live 0.11 або новіша.",
                "Keep PC layouts and custom pages together in one JSON file. Sharing custom pages requires Live 0.11 or later."),13,MUTED,false),6);
        secondarySave=button(text("Зберегти на телефоні","Save on phone"),"localSave",false);
        localLoad=button(text("Відкрити з телефона","Open phone copy"),"localLoad",false);
        add(files,secondarySave,9);add(files,localLoad,7);
        LinearLayout exchange=row();add(files,exchange,7);
        weighted(exchange,button(text("Імпорт JSON","Import JSON"),"import",false),1,6);
        weighted(exchange,button(text("Експорт JSON","Export JSON"),"export",false),1,6);

        LinearLayout dock=stack();dock.setBackgroundColor(PAPER);pad(dock,margin,8,margin,10);
        status=label("",13,GREEN,false);
        status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);add(dock,status,0);
        save=button("","save",true);add(dock,save,6);root.addView(dock,-1,-2);
        ui.setContentView(root);
    }
    boolean gridVisible(){return boardGroup.getVisibility()==View.VISIBLE;}
    void tab(boolean grid){
        boardGroup.setVisibility(grid?View.VISIBLE:View.GONE);
        classicGroup.setVisibility(grid?View.GONE:View.VISIBLE);
        setTab(boardTab,grid);setTab(classicTab,!grid);
    }
    private void setTab(Button tab,boolean active){
        tab.setSelected(active);tab.setBackground(shape(active?DARK:PAPER,12,active?DARK:LINE));
        tab.setTextColor(active?PAPER:INK);
    }
    void sync(PcBook book,int selected,boolean canUndo){
        syncing=true;
        boolean custom=book.board!=null&&book.board.enabled;
        enabled.setChecked(custom);
        enabled.setText(custom?text("У Live працюватиме власна сторінка","Live will use the custom page"):
                text("Замінити макети й авторежим гри в Live власною сторінкою","Use a custom page instead of PC layouts and auto Game mode in Live"));
        board.show(book.board);
        PcBook.Design d=book.current();
        activeTitle.setText(styles[book.active]);
        for(int i=0;i<5;i++){
            boolean live=book.active==i;
            stylesUI[i].setSelected(live);
            stylesUI[i].setTextColor(live?DARK:0xffd6ebe7);
            stylesUI[i].setBackground(shape(live?0xffaeefd8:0xff224044,10,0));
        }
        preview.show(d,selected);
        for(int i=0;i<6;i++){
            boolean hit=selected==i;
            rows[i].setBackground(shape(hit?SOFT:BG,13,0));
            numbers[i].setBackground(shape(hit?GREEN:BG,12,0));
            numbers[i].setTextColor(hit?PAPER:MUTED);
            String label=metrics[PcBook.metric(d.keys[i])];
            keys[i].setText(label+"  ▾");
            keys[i].setTextColor("off".equals(d.keys[i])?MUTED:INK);
            keys[i].setContentDescription(text("Показник ","Metric ")+(i+1)+" · "+label);
            int color=d.colors[i];
            colors[i].setBackground(shape(opaque(color),12,0x240d282d));
            colors[i].setText("✎");colors[i].setTextColor(opaque(ink(color)));
            colors[i].setContentDescription(text("Колір ","Color ")+(i+1)+" · "+PcBook.hex(color));
        }
        background.setBackground(shape(opaque(d.background),12,LINE));
        background.setTextColor(opaque(ink(d.background)));
        background.setText(text("Тло   ","Background   ")+PcBook.hex(d.background)+"    ✎");
        tint.setChecked(d.tint);autoGame.setChecked(book.autoGame);
        enable(undo,canUndo);
        syncing=false;
    }
    void session(String name,boolean dirty,boolean changedOnPC,boolean hasCopy,boolean saving,boolean canConnect){
        boolean online=name!=null;
        connection.setText(online?text("Під’єднано\n","Connected\n")+"\u2068"+name+"\u2069":text("Локальний макет","Local layout"));
        connection.setTextColor(online?GREEN:INK);
        connect.setText(online?text("Від’єднати","Disconnect"):text("Під’єднати ПК","Connect PC"));
        connect.setTextColor(online?GREEN:PAPER);
        connect.setBackground(shape(online?SOFT:GREEN,12,0));
        String state=online?(changedOnPC?text("Зміни ще не застосовано на ПК.","Not yet applied to this PC."):
                text("Макети збігаються з налаштуваннями ПК.","Layouts match this PC.")):
                (canConnect?text("Завантажте макети з ПК або працюйте без нього.","Load layouts from a PC or edit offline."):
                text("Для підключення відкрийте редактор у панелі годинника.","To connect, open the editor from the clock settings."));
        if(dirty)state=text("Є незбережені зміни. ","Unsaved changes. ")+state;
        savedState.setText(state);
        secondarySave.setVisibility(online?View.VISIBLE:View.GONE);
        save.setText(online?text("Застосувати на ПК","Apply to PC"):text("Зберегти на телефоні","Save on phone"));
        enable(save,!saving);
        board.saving(saving);
        enable(connect,!saving);enable(localLoad,hasCopy);
    }
    void top(){scroll.smoothScrollTo(0,0);}
    void focusBoard(){scroll.smoothScrollTo(0,boardGroup.getTop());}
    void note(String s,boolean error){
        status.setText(s);status.setTextColor(error?RED:GREEN);
    }
    void enable(View v,boolean on){v.setEnabled(on);v.setAlpha(on?1f:.5f);}
    @Override public void onClick(View v){ui.action((String)v.getTag());}
    int dp(int v){return Math.round(ui.getResources().getDisplayMetrics().density*v);}
    LinearLayout row(){LinearLayout v=new LinearLayout(ui);v.setGravity(Gravity.CENTER_VERTICAL);return v;}
    LinearLayout stack(){LinearLayout v=row();v.setOrientation(LinearLayout.VERTICAL);return v;}
    void pad(View v,int l,int t,int r,int b){v.setPadding(dp(l),dp(t),dp(r),dp(b));}
    LinearLayout.LayoutParams weight(float w){return new LinearLayout.LayoutParams(0,-2,w);}
    void weighted(LinearLayout p,View v,float w,int gap){
        LinearLayout.LayoutParams l=weight(w);if(p.getChildCount()>0)l.leftMargin=dp(gap);p.addView(v,l);
    }
    void add(LinearLayout p,View v,int gap){
        LinearLayout.LayoutParams l=new LinearLayout.LayoutParams(-1,-2);l.topMargin=dp(gap);p.addView(v,l);
    }
    GradientDrawable shape(int bg,int radius,int border){
        GradientDrawable g=new GradientDrawable();g.setColor(bg);g.setCornerRadius(dp(radius));
        if(border!=0)g.setStroke(dp(1),border);return g;
    }
    LinearLayout card(String title,int color){
        LinearLayout c=stack();
        int gap=compact?9:12;pad(c,gap,12,gap,12);
        c.setBackground(shape(color,19,color==PAPER?LINE:0));add(section,c,10);
        if(title!=null)add(c,label(title,18,INK,true),0);
        return c;
    }
    TextView label(String s,int size,int color,boolean bold){
        TextView t=new TextView(ui);t.setText(s);t.setTextColor(color);t.setTextSize(size);
        if(bold)t.setTypeface(Typeface.DEFAULT_BOLD);
        t.setLineSpacing(0,1.06f);return t;
    }
    Button button(String title,String tag,boolean primary){
        Button b=new Button(ui);b.setAllCaps(false);b.setText(title);b.setTag(tag);b.setTextSize(15);
        b.setTypeface(Typeface.DEFAULT_BOLD);b.setTextColor(primary?PAPER:GREEN);
        b.setMinimumWidth(0);b.setMinWidth(0);b.setMinHeight(dp(48));b.setStateListAnimator(null);
        b.setBackground(new RippleDrawable(ColorStateList.valueOf(0x24007462),shape(primary?GREEN:SOFT,12,0),null));
        pad(b,8,7,8,7);b.setOnClickListener(this);return b;
    }
    private CheckBox check(LinearLayout p,String title,final String tag){
        CheckBox b=new CheckBox(ui);
        b.setText(title);b.setTextColor(INK);b.setTextSize(15);b.setMinHeight(dp(48));
        b.setSaveEnabled(false);b.setButtonTintList(ColorStateList.valueOf(GREEN));
        b.setOnCheckedChangeListener(new CompoundButton.OnCheckedChangeListener(){
            @Override public void onCheckedChanged(CompoundButton button,boolean value){
                if(!syncing)ui.action(tag);
            }
        });
        add(p,b,6);return b;
    }
}
