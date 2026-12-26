package ua.minicast;

import java.nio.ByteBuffer;
import java.nio.CharBuffer;
import java.nio.charset.StandardCharsets;
import java.util.Arrays;
import java.util.Locale;

/** Values mirror DialSettings.h. No network state or credentials are kept here. */
final class PanelPolicy {
    static final String AP = "192.168.4.1";
    static final int[] ROTATION = {0,10,15,30,60,300};
    static final String[] FACES = {"Цифри","Стрілки","Погода","Сонце","Фліп"};
    static final String[] FACES_EN = {"Digital","Analog","Weather","Sun","Flip"};
    static final String[] PALETTES = {"М’ята","Океан","Бурштин","Світла"};
    static final String[] PALETTES_EN = {"Mint","Ocean","Amber","Light"};
    static final String[] CITIES = {"Хмельницький","Київ","Львів","Вінниця","Дніпро","Житомир","Запоріжжя",
            "Івано-Франківськ","Кам’янець-Подільський","Луцьк","Миколаїв","Одеса","Полтава","Рівне",
            "Тернопіль","Ужгород","Харків","Чернівці","Власні координати"};
    static final String[] CITIES_EN = {"Khmelnytskyi","Kyiv","Lviv","Vinnytsia","Dnipro","Zhytomyr","Zaporizhzhia",
            "Ivano-Frankivsk","Kamianets-Podilskyi","Lutsk","Mykolaiv","Odesa","Poltava","Rivne",
            "Ternopil","Uzhhorod","Kharkiv","Chernivtsi","Custom coordinates"};
    static final int[][] PLACES = {{4942298,2698713},{5045010,3052340},{4983970,2402970},{4923310,2846820},
            {4846470,3504620},{5025470,2865870},{4783930,3513960},{4892260,2471110},{4868330,2658330},
            {5074720,2532540},{4697500,3199460},{4648250,3072330},{4958830,3455140},{5061990,2625160},
            {4955350,2559480},{4862080,2228790},{4999350,3623040},{4829150,2594030}};

    static boolean unit(String s) {
        return s != null && s.matches("MiniCast-[0-9A-F]{6}");
    }
    static boolean direct(String ip, String mode, String id, String expected) {
        return AP.equals(ip) && "ap".equals(mode) && unit(id) && id.equals(expected);
    }
    static int city(int y, int x) {
        for (int i=0;i<PLACES.length;i++) if (PLACES[i][0]==y && PLACES[i][1]==x) return i;
        return PLACES.length;
    }
    static String decimal(int n) { return String.format(Locale.ROOT,"%.5f",n/100000.0); }
    static int coordinate(String s, int limit) {
        String str=s.trim().replace(',','.');
        if (!str.matches("[+-]?[0-9]{1,3}(\\.[0-9]{0,8})?")) throw new IllegalArgumentException();
        double value=Double.parseDouble(str);
        if (Math.abs(value)>limit) throw new IllegalArgumentException();
        return (int)Math.round(value*100000);
    }
    static int rotation(int n) {
        for (int i=0;i<ROTATION.length;i++) if (ROTATION[i]==n) return i;
        throw new IllegalArgumentException();
    }
    static String style(int face, int palette, boolean sec, int rot, int level, boolean weather, int y, int x) {
        rotation(rot);
        if (face<0 || face>=5 || palette<0 || palette>=4 || level<5 || level>100
                || y < -9000000 || y>9000000 || x < -18000000 || x>18000000) throw new IllegalArgumentException();
        return face+","+palette+","+(sec?1:0)+","+rot+","+level+","+(weather?1:0)+","+y+","+x;
    }
    static String pc(int layout, int game) {
        if (layout < -1 || layout>4 || game < -1 || game>1) throw new IllegalArgumentException();
        return layout+","+game;
    }
    static boolean ssid(String name) {
        return name != null && !name.isEmpty() && name.length()<=32 &&
                name.getBytes(StandardCharsets.UTF_8).length<=32 && !name.matches("(?s).*\\p{Cc}.*")
                && StandardCharsets.UTF_8.newEncoder().canEncode(name);
    }
    // Encode the editable directly. The caller clears both the editable and the returned byte array.
    static byte[] join(String name, CharSequence password) {
        if (!ssid(name) || password.length()>63) throw new IllegalArgumentException();
        for (int i=0;i<password.length();i++) if (Character.isISOControl(password.charAt(i))) throw new IllegalArgumentException();
        byte[] a=name.getBytes(StandardCharsets.UTF_8);
        ByteBuffer buf=ByteBuffer.allocate(96);
        try {
            buf.put(a).put((byte)10);
            if (!StandardCharsets.UTF_8.newEncoder().encode(CharBuffer.wrap(password),buf,true).isUnderflow())
                throw new IllegalArgumentException();
            int n=buf.position()-a.length-1;
            if (n<8 || n>63) throw new IllegalArgumentException();
            return Arrays.copyOf(buf.array(),buf.position());
        } finally { Arrays.fill(buf.array(),(byte)0); }
    }
}
