package ua.minicast;

import android.content.SharedPreferences;
import java.lang.reflect.Proxy;
import java.util.Arrays;
import static ua.minicast.PanelPolicy.*;

/** Host-side checks. No emulator, preferences file or network is used. */
public final class TestLanguage {
    private static int checks;
    private static void check(boolean condition) {
        if (!condition) throw new AssertionError("Language check " + checks);
        checks++;
    }

    // Fail if language persistence touches source identity, PIN or other settings.
    private static final class Store {
        String saved;
        int writes;
        private final SharedPreferences.Editor editor =
                (SharedPreferences.Editor) Proxy.newProxyInstance(getClass().getClassLoader(),
                new Class<?>[]{SharedPreferences.Editor.class}, (proxy, method, args) -> {
                    if (method.getName().equals("putString")) {
                        check("language".equals(args[0]));
                        saved = (String)args[1];
                        return proxy;
                    }
                    if (method.getName().equals("apply")) { writes++; return null; }
                    throw new AssertionError(method);
                });
        final SharedPreferences prefs =
                (SharedPreferences) Proxy.newProxyInstance(getClass().getClassLoader(),
                new Class<?>[]{SharedPreferences.class}, (proxy, method, args) -> {
                    if (method.getName().equals("edit")) return editor;
                    if (method.getName().equals("getString")) {
                        check("language".equals(args[0]));
                        return saved == null ? args[1] : saved;
                    }
                    throw new AssertionError(method);
                });
    }

    public static void main(String[] args) {
        Store first = new Store(), empty = new Store();
        Lang.Message notice = new Lang.Message("Показ екрана", "Screen sharing");
        check(!Lang.english());
        Lang.load(first.prefs);
        check(!Lang.english() && first.writes == 0);
        check(notice.value().equals("Показ екрана"));
        check(Lang.text("Сонце","Sun").equals("Сонце"));
        byte[] registration = new SourceProtocol("0123456789abcdef", "Мій Android").registration;
        String clockFace = style(3,2,true,30,85,true,4942298,2698713);

        Lang.choose(first.prefs,true);
        check(first.writes == 1 && "en".equals(first.saved));
        check(Lang.english() && notice.value().equals("Screen sharing"));
        check(Lang.text("Сонце","Sun").equals("Sun"));
        check(Arrays.equals(registration, new SourceProtocol("0123456789abcdef","Мій Android").registration));
        check(style(3,2,true,30,85,true,4942298,2698713).equals(clockFace));

        // A fresh install stays Ukrainian. Loading the original store restores English.
        Lang.load(empty.prefs);
        check(!Lang.english());
        Lang.load(first.prefs);
        check(Lang.english() && first.writes == 1);
        Lang.choose(first.prefs,false);
        check("uk".equals(first.saved) && first.writes == 2);
        check(!Lang.english() && notice.value().equals("Показ екрана"));
        first.saved = "unknown";
        Lang.load(first.prefs);
        check(!Lang.english() && first.writes == 2);

        check(CITIES_EN.length == CITIES.length && CITIES.length == PLACES.length + 1);
        check(FACES_EN.length == FACES.length && FACES_EN.length == 5);
        check(PALETTES_EN.length == PALETTES.length && PALETTES_EN.length == 4);
        check(CITIES_EN[city(4942298,2698713)].equals("Khmelnytskyi"));
        check(CITIES_EN[city(5045010,3052340)].equals("Kyiv"));
        check(CITIES_EN[city(0,0)].equals("Custom coordinates"));
        for (String[] items : new String[][]{CITIES_EN,FACES_EN,PALETTES_EN})
            for (String item : items) check(item.matches("[A-Za-z -]+"));
        System.out.println("PASS " + checks + " language and protocol checks");
    }
}
