package ua.minicast;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.DialogInterface;
import android.content.res.ColorStateList;
import android.graphics.Color;
import android.graphics.Insets;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.os.Build;
import android.os.Bundle;
import android.view.*;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import android.widget.*;

/** Small, accessible native controls shared by the settings pages. */
abstract class PanelBase extends Activity implements View.OnClickListener {
    static final int FULL=-1, WRAP=-2, INK=0xff11282e, GRAY=0xff53696e, LINE=0xffd8e1e1,
            DARK=0xff0d282d, GREEN=0xff007462, SOFT=0xffe2f5ed, PAPER=Color.WHITE,
            BG=0xfff3f5f4, RED=0xffa43922;
    static final int WIFI=0,DIAL=1,SOURCES=2,DESKTOP=3,PHOTO=4;
    final LinearLayout[] pages=new LinearLayout[PHOTO+1];
    private final Button[] tabs=new Button[PHOTO+1];
    private LinearLayout bar;
    private ScrollView scroll;
    private TextView status,identity;
    private ProgressBar load;
    private FrameLayout busyCover;
    private View cover;
    private int margin;
    int tab=WIFI;
    boolean busy;
    AlertDialog dialog;

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        Lang.init(this);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        getWindow().getDecorView().setSystemUiVisibility(View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR
                | View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR);
        getWindow().setStatusBarColor(BG);
        getWindow().setNavigationBarColor(PAPER);
        int width=getResources().getConfiguration().screenWidthDp;
        margin=Math.max(width<360?12:16,(width-508)/2);
        LinearLayout root=stack();
        root.setBackgroundColor(BG);
        root.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        root.setImportantForContentCapture(View.IMPORTANT_FOR_CONTENT_CAPTURE_NO_EXCLUDE_DESCENDANTS);
        if (Build.VERSION.SDK_INT>=35) root.setOnApplyWindowInsetsListener(new View.OnApplyWindowInsetsListener(){
            @Override public WindowInsets onApplyWindowInsets(View view,WindowInsets insets) {
                Insets safe=insets.getInsets(WindowInsets.Type.systemBars()|WindowInsets.Type.displayCutout()|WindowInsets.Type.ime());
                view.setPadding(safe.left,safe.top,safe.right,safe.bottom);
                return insets;
            }
        });
        LinearLayout top=row();
        pad(top,margin,8,margin,6);
        Button back=btn(Lang.text("‹  Екран", "‹  Screen"),"back",false);
        back.setContentDescription(Lang.text("Назад до трансляції", "Back to mirroring"));
        top.addView(back);
        identity=text("MiniCast",15,INK,true);
        identity.setGravity(Gravity.END);
        pad(identity,8,0,0,0);
        top.addView(identity,new LinearLayout.LayoutParams(0,WRAP,1));
        root.addView(top,FULL,WRAP);

        bar=stack();
        pad(bar,margin,0,margin,0);
        boolean wrap=width-2*margin<460*getResources().getConfiguration().fontScale;
        LinearLayout nav=row();add(bar,nav,0);
        float[] weights={.76f,1.23f,1.05f,1f,1f};
        String[] labels={"Wi-Fi",Lang.text("Циферблат", "Clock face"),Lang.text("Джерела", "Sources"),Lang.text("ПК і гра", "PC & game"),Lang.text("Фото", "Photo")};
        for(int i=0;i<labels.length;i++) {
            if(i==3&&wrap){nav=row();add(bar,nav,5);}
            tabs[i]=btn(labels[i],"tab"+i,false);
            tabs[i].setTextSize(14);
            pad(tabs[i],3,7,3,7);
            LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(0,WRAP,weights[i]);
            if(nav.getChildCount()>0)lp.leftMargin=dp(5);
            nav.addView(tabs[i],lp);
        }
        root.addView(bar,FULL,WRAP);
        busyCover=new FrameLayout(this);
        root.addView(busyCover,new LinearLayout.LayoutParams(FULL,0,1));
        scroll=new ScrollView(this);
        busyCover.addView(scroll,FULL,FULL);
        LinearLayout content=stack();
        pad(content,margin,0,margin,18);
        scroll.addView(content);
        for(int i=0;i<pages.length;i++) {
            pages[i]=stack();
            content.addView(pages[i],FULL,WRAP);
        }
        cover=new View(this);
        cover.setClickable(true);
        cover.setBackgroundColor(0x40f3f5f4);
        cover.setVisibility(View.GONE);
        busyCover.addView(cover,FULL,FULL);

        LinearLayout dock=stack();
        pad(dock,margin,6,margin,10);
        dock.setBackgroundColor(PAPER);
        load=new ProgressBar(this,null,android.R.attr.progressBarStyleHorizontal);
        load.setIndeterminate(true);
        load.setIndeterminateTintList(ColorStateList.valueOf(GREEN));
        load.setVisibility(View.INVISIBLE);
        dock.addView(load,FULL,dp(4));
        status=text("",14,GRAY,false);
        status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        add(dock,status,4);
        root.addView(dock,FULL,WRAP);
        setContentView(root);
        showIdentity(null);
        select(WIFI);
    }

    void showIdentity(ClockLink unit) {
        identity.setText(unit==null?Lang.text("MiniCast  ·  Підключення", "MiniCast  ·  Setup"):unit.name+"  ·  "+unit.version+"\n"+unit.ip);
        bar.setVisibility(unit==null?View.GONE:View.VISIBLE);
    }
    void progress(boolean state) {
        busy=state;
        cover.setVisibility(state?View.VISIBLE:View.GONE);
        load.setVisibility(state?View.VISIBLE:View.INVISIBLE);
    }
    void note(String message,boolean error) {
        if(!message.contentEquals(status.getText()))status.setText(message);
        status.setTextColor(error?RED:GREEN);
    }
    void select(final int index) {
        hideKeyboard();
        tab=index;
        for(int i=0;i<pages.length;i++) {
            pages[i].setVisibility(i==index?View.VISIBLE:View.GONE);
            tabs[i].setSelected(i==index);
            tabs[i].setTextColor(i==index?PAPER:GRAY);
            tabs[i].setBackground(shape(i==index?DARK:PAPER,14,0));
        }
        scroll.scrollTo(0,0);
    }
    void hideKeyboard(){
        InputMethodManager ime=getSystemService(InputMethodManager.class);
        if(ime!=null&&scroll.getWindowToken()!=null)ime.hideSoftInputFromWindow(scroll.getWindowToken(),0);
    }
    void confirm(String title,String question,String label,final String action) {
        dismiss();
        dialog=new AlertDialog.Builder(this).setTitle(title).setMessage(question)
                .setNegativeButton(Lang.text("Скасувати", "Cancel"),null)
                .setPositiveButton(label,new DialogInterface.OnClickListener(){
                    @Override public void onClick(DialogInterface d,int which) { command(action); }
                }).create();
        dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        dialog.show();
    }
    void dismiss(){ if(dialog!=null){dialog.dismiss();dialog=null;} }
    abstract void command(String tag);
    @Override public void onClick(View v){ if(v.isShown())command((String)v.getTag()); }

    int dp(int n){return Math.round(n*getResources().getDisplayMetrics().density);}
    void pad(View v,int l,int t,int r,int b){v.setPadding(dp(l),dp(t),dp(r),dp(b));}
    LinearLayout row(){LinearLayout v=new LinearLayout(this);v.setGravity(Gravity.CENTER_VERTICAL);return v;}
    LinearLayout stack(){LinearLayout v=row();v.setOrientation(LinearLayout.VERTICAL);return v;}
    GradientDrawable shape(int color,int radius,int border){
        GradientDrawable g=new GradientDrawable();
        g.setColor(color);
        g.setCornerRadius(dp(radius));
        if(border!=0)g.setStroke(dp(1),border);
        return g;
    }
    void add(LinearLayout parent,View child,int gap){
        LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(FULL,WRAP);
        p.topMargin=dp(gap);
        parent.addView(child,p);
    }
    LinearLayout card(LinearLayout page,String title) {
        LinearLayout c=stack();
        c.setBackground(shape(PAPER,20,LINE));
        pad(c,16,15,16,16);
        add(page,c,12);
        if(title!=null)add(c,text(title,19,INK,true),0);
        return c;
    }
    TextView text(String s,int size,int color,boolean bold){
        TextView t=new TextView(this);
        t.setText(s); t.setTextColor(color); t.setTextSize(size);
        if(bold)t.setTypeface(Typeface.DEFAULT_BOLD);
        t.setLineSpacing(0,1.06f);
        return t;
    }
    TextView hint(LinearLayout parent,String message){
        TextView t=text(message,14,GRAY,false);
        add(parent,t,7);return t;
    }
    Button btn(String title,String command,boolean primary){
        Button b=new Button(this);
        b.setText(title);b.setAllCaps(false);b.setTag(command);
        b.setTextSize(15);b.setTypeface(Typeface.DEFAULT_BOLD);
        b.setTextColor(primary?PAPER:GREEN);
        b.setMinHeight(dp(48));b.setMinWidth(0);
        b.setStateListAnimator(null);
        b.setBackground(new RippleDrawable(ColorStateList.valueOf(0x18007462),shape(primary?GREEN:SOFT,13,0),null));
        pad(b,12,9,12,9);
        b.setOnClickListener(this);
        return b;
    }
    Button button(LinearLayout parent,String s,String action,boolean primary) {
        Button b=btn(s,action,primary);
        add(parent,b,10);
        return b;
    }
    TextView caption(LinearLayout c,String title,View v) {
        TextView t=text(title,13,GRAY,true);
        if(v.getId()==View.NO_ID)v.setId(View.generateViewId());
        t.setLabelFor(v.getId());
        add(c,t,13);add(c,v,4);
        return t;
    }
    EditText input(LinearLayout c,String label,int type){
        EditText e=new EditText(this);
        e.setSingleLine(true);
        e.setSaveEnabled(false);
        e.setTextColor(INK);e.setTextSize(16);
        e.setInputType(type);
        e.setImeOptions(EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING|EditorInfo.IME_ACTION_DONE);
        e.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        e.setBackground(shape(PAPER,12,LINE));
        e.setMinHeight(dp(48));pad(e,12,6,12,6);
        caption(c,label,e);
        return e;
    }
    Spinner spinner(LinearLayout c,String label,String[] options) {
        Spinner s=new Spinner(this,Spinner.MODE_DIALOG);
        s.setPrompt(label);s.setMinimumHeight(dp(48));s.setSaveEnabled(false);
        ArrayAdapter<String> adapter=new ArrayAdapter<>(this,android.R.layout.simple_spinner_item,options);
        adapter.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item);
        s.setAdapter(adapter);
        caption(c,label,s);return s;
    }
    CheckBox check(LinearLayout c,String label,boolean checked) {
        CheckBox b=new CheckBox(this);
        b.setText(label);b.setTextColor(INK);b.setTextSize(15);b.setChecked(checked);
        b.setButtonTintList(ColorStateList.valueOf(GREEN));b.setMinHeight(dp(48));b.setSaveEnabled(false);
        add(c,b,5);return b;
    }
}
