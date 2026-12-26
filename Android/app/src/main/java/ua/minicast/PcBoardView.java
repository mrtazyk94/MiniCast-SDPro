package ua.minicast;

import android.app.AlertDialog;
import android.view.*;
import android.widget.*;
import java.util.Arrays;
import static ua.minicast.Lang.text;
import static ua.minicast.PcArt.*;
import static ua.minicast.PcBoard.*;
import static ua.minicast.PcEditorView.*;

/** Touch editor for one page at a time. Each edit commits an independent draft
 * into the existing PC layout history. Clock transfer always uses a page copy. */
final class PcBoardView implements PcBoardPreview.Listener {
    private final PcEditorActivity ui;
    private final PcEditorView editor;
    private final PcBoardPreview preview;
    private final Button[] pages=new Button[3],styles=new Button[3],adjust=new Button[8];
    private final TextView[] numbers=new TextView[4];
    private final Button onClock,choose,kind,color,plus,remove,swap,background;
    private final TextView help;
    private final String[] options={
        text("Час без секунд","Time without seconds"),text("Стрілочний годинник","Analog clock"),
        text("День тижня","Day of week"),text("Погода й температура","Weather and temperature"),
        text("Відчувається як","Feels like"),text("Вологість","Humidity"),text("Швидкість вітру","Wind speed"),
        text("Мінімум за день","Daily low"),text("Максимум за день","Daily high"),
        text("Схід сонця","Sunrise"),text("Захід сонця","Sunset")
    };
    // Present time and weather together, then PC-only readings.
    private final String[] keys={"time","clock","analog","date","weekday","weather","feels","humidity","wind",
            "low","high","sunrise","sunset","fps","cpuTemp","gpuTemp","ssdTemp","cpu","gpu","ram","ramUsed",
            "ramFree","ramTotal","diskFree","battery","netIn","netOut","uptime"};
    private final String[] labels=new String[keys.length];
    private final String[] sizeLabels={text("Стовпець","Column"),text("Рядок","Row"),
            text("Ширина","Width"),text("Висота","Height")};
    private final String[] presets={text("Мікс","Mix"),text("Стрілки","Analog"),text("Гра","Game"),
            text("Один блок","Single tile")};
    private final String[] themes={text("Лагуна","Lagoon"),text("Ірис","Iris"),text("Бурштин","Amber"),
            text("М’ята","Mint"),text("Папір","Paper"),text("Графіт","Graphite")};
    private final PcBoard defaults=new PcBoard();
    private PcBoard board;
    private int index;
    private final boolean compact;

    PcBoardView(PcEditorView owner,PcEditorActivity activity,int width,boolean compact){
        this.editor=owner;this.ui=activity;this.compact=compact;
        for(int i=0;i<keys.length;i++)labels[i]=title(keys[i]);
        LinearLayout stage=owner.card(null,DARK);
        LinearLayout head=owner.row();owner.add(stage,head,0);
        head.addView(owner.label(text("Приклад · 240 × 240","Sample · 240 × 240"),13,0xffb0ddd3,true),owner.weight(1));
        onClock=button(text("На годинник","On clock"),"clock");head.addView(onClock);
        LinearLayout nav=owner.row();owner.add(stage,nav,9);
        for(int i=0;i<3;i++){
            Button b=pages[i]=button(text("Екран ","Page ")+(i+1),"page"+i);
            owner.weighted(nav,b,1,5);
        }
        preview=new PcBoardPreview(ui,this);
        int side=owner.dp(Math.min(310,Math.max(128,width-38)));
        LinearLayout.LayoutParams size=new LinearLayout.LayoutParams(side,side);
        size.gravity=Gravity.CENTER_HORIZONTAL;size.topMargin=owner.dp(12);stage.addView(preview,size);
        TextView caption=owner.label(text("Торкніться блока для вибору, ще раз для заміни. Перетягніть блок або натисніть «+» у вільній клітинці.",
                "Tap to select, tap again to change a reading. Drag a tile or tap + in an empty cell."),13,0xffc0ded8,false);
        caption.setGravity(Gravity.CENTER);owner.add(stage,caption,10);

        LinearLayout focus=owner.card(null,PAPER);
        LinearLayout toolbar=owner.row();owner.add(focus,toolbar,0);
        choose=button("","choose");owner.weighted(toolbar,choose,1.5f,6);
        plus=button("","add");owner.weighted(toolbar,plus,1.05f,6);
        LinearLayout item=owner.row();owner.add(focus,item,8);
        kind=button("","metric");kind.setGravity(Gravity.START|Gravity.CENTER_VERTICAL);
        owner.pad(kind,11,6,5,6);owner.weighted(item,kind,1,6);
        color=button("✎","color");color.setTextSize(20);LinearLayout.LayoutParams colorSize=new LinearLayout.LayoutParams(owner.dp(54),owner.dp(48));
        colorSize.leftMargin=owner.dp(6);item.addView(color,colorSize);
        help=owner.label("",13,MUTED,false);owner.add(focus,help,8);
        String[] styleNames={text("Картка","Card"),text("Без тла","Plain"),text("Заливка","Solid")};
        LinearLayout styleRow=owner.row();owner.add(focus,styleRow,10);
        for(int i=0;i<3;i++){
            styles[i]=button(styleNames[i],"style"+i);
            owner.weighted(styleRow,styles[i],1,5);
        }

        LinearLayout geometry=owner.card(text("Положення й розмір","Position and size"),PAPER);
        for(int i=0;i<4;i++){
            LinearLayout line=owner.row();owner.add(geometry,line,5);
            line.addView(owner.label(sizeLabels[i],14,INK,true),owner.weight(1));
            for(int k=0;k<2;k++){
                int n=i*2+k;
                Button b=adjust[n]=button(k==0?"−":"+","adjust"+n);
                b.setTextSize(22);owner.pad(b,0,0,0,0);
                b.setContentDescription(sizeLabels[i]+(k==0?text(" · зменшити"," · decrease"):text(" · збільшити"," · increase")));
                line.addView(b,owner.dp(46),owner.dp(46));
                if(k==0){
                    numbers[i]=owner.label("",16,INK,true);numbers[i].setGravity(Gravity.CENTER);
                    line.addView(numbers[i],owner.dp(42),owner.dp(46));
                }
            }
        }
        LinearLayout ops=owner.row();owner.add(geometry,ops,9);
        swap=button(text("Поміняти місцями","Swap tiles"),"swap");owner.weighted(ops,swap,1.3f,5);
        remove=button(text("Видалити","Remove"),"remove");owner.weighted(ops,remove,1,5);
        remove.setTextColor(RED);remove.setBackground(owner.shape(0xffffeee8,12,0));
        owner.add(geometry,owner.label(text("Якщо для збільшення бракує місця, зменште або приберіть сусідній блок. Кожен екран має 4 × 4 клітинки.",
                "To grow a tile, shrink or remove a neighboring tile first. Each page has a 4 × 4 grid."),13,MUTED,false),8);

        LinearLayout setup=owner.card(text("Оформлення сторінки","Page appearance"),PAPER);
        background=button("","background");owner.add(setup,background,8);
        LinearLayout tools=owner.row();owner.add(setup,tools,7);
        owner.weighted(tools,button(text("Палітра","Palette"),"palette"),1,5);
        owner.weighted(tools,button(text("Шаблон","Preset"),"preset"),1,5);
        owner.add(setup,owner.label(text("Зміна шаблону стосується лише вибраної сторінки. Власний екран у Live має пріоритет над макетами ПК й автопереходом у гру.",
                "A preset changes only this page. When enabled in Live, the custom page takes priority over PC layouts and automatic Game mode."),13,MUTED,false),9);
    }
    private String title(String key){
        int n=PcBook.metric(key);
        return n>0?editor.metrics[n]:options[Arrays.asList(EXTRA).indexOf(key)];
    }
    private Button button(String caption,String tag){
        Button b=editor.button(caption,"board."+tag,false);b.setTextSize(compact?13:14);
        editor.pad(b,5,6,5,6);return b;
    }
    private void selected(Button b,boolean live,boolean dark){
        b.setSelected(live);
        b.setTextColor(dark?(live?DARK:0xffd6ebe7):(live?PAPER:GREEN));
        b.setBackground(editor.shape(dark?(live?0xffaeefd8:0xff224044):(live?GREEN:SOFT),11,0));
    }
    private Page page(){return board.current();}
    private Tile tile(){return page().tiles.get(index);}
    void saving(boolean saving){editor.enable(onClock,!saving);}
    void show(PcBoard data){
        board=data==null?defaults:data;
        index=Math.min(index,page().tiles.size()-1);
        refresh();
    }
    private void refresh(){
        Tile t=tile();
        Page p=page();
        for(int i=0;i<3;i++){
            selected(pages[i],board.active==i,true);
            selected(styles[i],t.style==i,false);
        }
        preview.show(p,index);
        choose.setText(text("Блок ","Tile ")+(index+1)+" / "+p.tiles.size()+"  ▾");
        kind.setText(title(t.key)+"   ▾");
        color.setBackground(editor.shape(opaque(t.color),12,LINE));
        color.setTextColor(opaque(ink(t.color)));
        color.setContentDescription(text("Колір блока ","Tile color ")+PcBook.hex(t.color));
        background.setBackground(editor.shape(opaque(p.background),12,LINE));
        background.setTextColor(opaque(ink(p.background)));
        background.setText(text("Тло    ","Background    ")+PcBook.hex(p.background)+"    ✎");
        help.setText(needsPC(t.key)?text("Потрібні дані з Live. Без ПК значення датчика недоступне.",
                "Requires Live. This reading is unavailable without a PC."):
                usesWeather(t.key)?text("Дані для міста, вибраного на годиннику. Увімкніть прогноз погоди.",
                        "Uses the clock’s selected location. Enable weather updates on the clock."):
                text("Час і дата на ескізі беруться з телефона.","The preview uses your phone’s time and date."));
        int[] values={t.x+1,t.y+1,t.w,t.h};
        for(int i=0;i<4;i++)numbers[i].setText(""+values[i]);
        for(int i=0;i<8;i++)editor.enable(adjust[i],adjusted(p.copy(),i));
        boolean full=p.firstEmpty()==-1;
        plus.setText(full?text("+ Розділити","+ Split"):text("+ Додати","+ Add"));
        editor.enable(plus,!full||t.w*t.h>1);
        editor.enable(remove,p.tiles.size()>1);editor.enable(swap,p.tiles.size()>1);
    }
    private boolean adjusted(Page p,int n){
        Tile t=p.tiles.get(index);
        int d=n%2==0?-1:1;
        switch(n/2){
            case 0:return p.move(index,t.x+d,t.y);
            case 1:return p.move(index,t.x,t.y+d);
            case 2:return p.resize(index,t.w+d,t.h);
            default:return p.resize(index,t.w,t.h+d);
        }
    }
    private void apply(PcBoard next,int selection){
        index=selection;ui.editBoard(next);
    }
    private void fail(){
        editor.note(text("Блок не вміщується. Виберіть іншу клітинку.","This tile does not fit there. Choose another cell."),true);
    }
    @Override public void tap(int cell){
        int hit=page().at(cell%4,cell/4);
        if(hit<0)pickMetric(true,cell);
        else if(hit==index)pickMetric(false,cell);
        else{index=hit;refresh();editor.focusBoard();}
    }
    @Override public void drop(int tile,int cell,int grabX,int grabY){
        PcBoard next=board.copy();
        if(!next.current().drop(tile,cell%4,cell/4,grabX,grabY)){fail();return;}
        apply(next,tile);
    }
    private void pickMetric(boolean add,int cell){
        PcBoard original=board;
        int position=index;
        ui.show(new AlertDialog.Builder(ui).setTitle(add?text("Новий блок","Add tile"):text("Виберіть показник","Choose reading"))
                .setSingleChoiceItems(labels,add?-1:Arrays.asList(keys).indexOf(tile().key),(d,i)->{
                    d.dismiss();if(board!=original)return;
                    PcBoard next=board.copy();
                    int selected=position;
                    if(add)selected=next.current().insert(position,cell,keys[i]);
                    else next.current().tiles.get(position).key=keys[i];
                    if(selected<0){fail();return;}
                    apply(next,selected);editor.focusBoard();
                }).setNegativeButton(text("Скасувати","Cancel"),null));
    }
    private void choose(boolean exchange){
        PcBoard original=board;
        String[] list=new String[page().tiles.size()];
        for(int i=0;i<list.length;i++){
            Tile t=page().tiles.get(i);
            list[i]=(i+1)+"   "+title(t.key)+"  ·  "+t.w+" × "+t.h;
        }
        ui.show(new AlertDialog.Builder(ui).setTitle(exchange?text("З яким блоком помінятись?","Swap with which tile?"):
                text("Виберіть блок","Select a tile"))
                .setSingleChoiceItems(list,index,(dialog,which)->{
                    dialog.dismiss();if(board!=original)return;
                    if(exchange&&index!=which){PcBoard next=board.copy();next.current().swap(index,which);apply(next,index);}
                    else{index=which;refresh();}
                    editor.focusBoard();
                }).setNegativeButton(text("Скасувати","Cancel"),null));
    }
    private void template(boolean palette){
        PcBoard original=board;
        String title=palette?text("Палітра сторінки","Page palette"):text("Шаблон сторінки","Page preset");
        ui.show(new AlertDialog.Builder(ui).setTitle(title)
                .setItems(palette?themes:presets,(d,which)->{
                    d.dismiss();if(board!=original)return;
                    PcBoard next=board.copy();
                    if(palette){next.current().theme(which);apply(next,index);editor.focusBoard();return;}
                    ui.confirm(presets[which],text("Замінити всі блоки на сторінці ","Replace all tiles on page ")+(board.active+1)+"?",
                            text("Замінити","Replace"),()->{
                                if(board!=original)return;
                                next.pages[board.active]=which==3?new Page(page().background,
                                        new Tile("clock",0,0,4,4,tile().color,1)):preset(which);
                                apply(next,0);editor.focusBoard();
                            });
                }).setNegativeButton(text("Скасувати","Cancel"),null));
    }
    void action(String name){
        if("clock".equals(name)){ui.onClock(board);return;}
        if("metric".equals(name)){pickMetric(false,-1);return;}
        if("add".equals(name)){pickMetric(true,-1);return;}
        if("swap".equals(name)||"choose".equals(name)){choose("swap".equals(name));return;}
        if("palette".equals(name)||"preset".equals(name)){template("palette".equals(name));return;}
        PcBoard next=board.copy();
        Page target=next.current();
        if("toggle".equals(name)){next.enabled=!next.enabled;apply(next,index);return;}
        if("background".equals(name)||"color".equals(name)){
            boolean bg="background".equals(name);
            int position=index;
            ui.boardColor(bg?text("Тло сторінки","Page background"):title(tile().key),bg?target.background:tile().color,
                    rgb->{if(bg)target.background=rgb;else target.tiles.get(position).color=rgb;
                        apply(next,position);editor.focusBoard();});
            return;
        }
        if("remove".equals(name)){
            if(target.tiles.size()<2)return;
            target.tiles.remove(index);
            apply(next,Math.min(index,target.tiles.size()-1));editor.focusBoard();return;
        }
        int n=name.charAt(name.length()-1)-'0';
        if(name.startsWith("page")){if(next.active!=n){next.active=n;apply(next,0);}return;}
        if(name.startsWith("style")){target.tiles.get(index).style=n;apply(next,index);return;}
        if(name.startsWith("adjust")){
            if(adjusted(target,n))apply(next,index);
            else fail();
        }
    }
}
