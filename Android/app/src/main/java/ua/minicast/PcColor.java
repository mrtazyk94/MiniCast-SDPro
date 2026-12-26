package ua.minicast;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.DialogInterface;
import android.content.res.ColorStateList;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.text.*;
import android.view.*;
import android.view.inputmethod.EditorInfo;
import android.widget.*;
import static ua.minicast.PcArt.*;
import static ua.minicast.Lang.text;

/** Native RGB controls and strict hex entry. No draft mutation before confirmation. */
final class PcColor {
    interface OnColor { void chosen(int value); }
    final Activity ui;
    final TextView sample;
    final EditText hex;
    final SeekBar[] bars=new SeekBar[3];
    final TextView[] values=new TextView[3];
    final AlertDialog dialog;
    private boolean updating;
    private int rgb;

    PcColor(Activity owner,String title,int initial,final OnColor result){
        ui=owner;
        ScrollView scroll=new ScrollView(ui);
        LinearLayout page=new LinearLayout(ui);
        page.setOrientation(LinearLayout.VERTICAL);
        page.setPadding(dp(20),dp(8),dp(20),0);
        scroll.addView(page);
        sample=new TextView(ui);
        sample.setTextSize(18);sample.setTypeface(Typeface.MONOSPACE,Typeface.BOLD);sample.setGravity(Gravity.CENTER);
        page.addView(sample,-1,dp(60));
        hex=new EditText(ui);
        hex.setSingleLine(true);
        hex.setHint("#RRGGBB");
        hex.setTextSize(17);
        hex.setSaveEnabled(false);
        hex.setInputType(InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_FLAG_CAP_CHARACTERS|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        hex.setImeOptions(EditorInfo.IME_ACTION_DONE|EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING);
        hex.setSelectAllOnFocus(true);
        hex.setFilters(new InputFilter[]{new InputFilter.LengthFilter(12)});
        hex.setContentDescription(text("Колір у форматі HEX","Hex color"));
        page.addView(hex,-1,-2);
        hex.addTextChangedListener(new TextWatcher(){
            @Override public void beforeTextChanged(CharSequence s,int start,int count,int after){}
            @Override public void onTextChanged(CharSequence s,int start,int before,int count){}
            @Override public void afterTextChanged(Editable e){
                if(updating)return;
                try{show(PcBook.rgb(e.toString()),false);}
                catch(IllegalArgumentException invalid){sample.setText("#RRGGBB");}
            }
        });
        int[] tints={0xcc4840,0x008168,0x3269c4};
        String[] channel={text("Червоний","Red"),text("Зелений","Green"),text("Синій","Blue")};
        for(int i=0;i<3;i++){
            LinearLayout row=new LinearLayout(ui);row.setGravity(Gravity.CENTER_VERTICAL);
            TextView name=new TextView(ui);
            name.setText("RGB".substring(i,i+1));name.setTextColor(opaque(tints[i]));
            name.setTypeface(Typeface.DEFAULT_BOLD);name.setTextSize(15);
            row.addView(name,dp(24),-2);
            SeekBar b=bars[i]=new SeekBar(ui);
            b.setContentDescription(channel[i]);b.setMax(255);b.setSaveEnabled(false);
            ColorStateList tint=ColorStateList.valueOf(opaque(tints[i]));
            b.setThumbTintList(tint);b.setProgressTintList(tint);
            row.addView(b,new LinearLayout.LayoutParams(0,dp(48),1));
            values[i]=new TextView(ui);
            values[i].setGravity(Gravity.END);values[i].setTypeface(Typeface.MONOSPACE);
            row.addView(values[i],dp(46),-2);
            page.addView(row,-1,-2);
            final int shift=16-8*i;
            b.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener(){
                public void onProgressChanged(SeekBar v,int value,boolean fromUser){
                    if(!updating&&fromUser)show((rgb&~(255<<shift))|(value<<shift),true);
                }
                public void onStartTrackingTouch(SeekBar bar){}
                public void onStopTrackingTouch(SeekBar bar){}
            });
        }
        int[] swatches={0xffffff,0x55ebb7,0x65bfff,0xc6a1ff,0xe8fd6b,0x000000,0xff839b,0xffbf62,0x1552ad,0x101113};
        for(int row=0;row<2;row++){
            LinearLayout line=new LinearLayout(ui);page.addView(line,-1,-2);
            for(int col=0;col<5;col++){
                final int value=swatches[row*5+col];
                Button color=new Button(ui);color.setBackground(drawable(value));color.setContentDescription(PcBook.hex(value));
                color.setOnClickListener(new View.OnClickListener(){@Override public void onClick(View v){show(value,true);}});
                LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(0,dp(42),1);p.setMargins(dp(3),dp(3),dp(3),dp(3));
                line.addView(color,p);
            }
        }
        show(initial,true);
        dialog=new AlertDialog.Builder(ui).setTitle(title).setView(scroll)
                .setNegativeButton(text("Скасувати","Cancel"),null)
                .setPositiveButton(text("Вибрати","Choose"),null).create();
        dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        dialog.getWindow().setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE|WindowManager.LayoutParams.SOFT_INPUT_STATE_ALWAYS_HIDDEN);
        dialog.show();
        dialog.getButton(DialogInterface.BUTTON_POSITIVE).setOnClickListener(new View.OnClickListener(){
            @Override public void onClick(View v){
                int value;
                try{value=PcBook.rgb(hex.getText().toString());}
                catch(IllegalArgumentException invalid){
                    hex.setError(text("Введіть шість цифр HEX, наприклад #55EBB7.","Enter six hex digits, such as #55EBB7."));
                    hex.requestFocus();return;
                }
                dialog.dismiss();result.chosen(value);
            }
        });
    }
    private int dp(int v){return Math.round(ui.getResources().getDisplayMetrics().density*v);}
    private GradientDrawable drawable(int rgb){
        GradientDrawable bg=new GradientDrawable();bg.setColor(opaque(rgb));bg.setCornerRadius(dp(11));
        bg.setStroke(dp(1),0x220f2628);return bg;
    }
    private void show(int value,boolean replaceHex){
        updating=true;rgb=value;
        String s=PcBook.hex(rgb);
        sample.setText(s);sample.setTextColor(opaque(ink(rgb)));sample.setBackground(drawable(rgb));
        if(replaceHex){hex.setText(s);hex.setSelection(s.length());}
        for(int i=0;i<3;i++){
            int n=(value>>>(16-i*8))&255;
            bars[i].setProgress(n);values[i].setText(String.valueOf(n));
        }
        updating=false;
    }
}
