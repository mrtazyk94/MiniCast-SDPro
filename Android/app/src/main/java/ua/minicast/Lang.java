package ua.minicast;

import android.content.Context;
import android.content.SharedPreferences;

/**
 * Shared by the three native screens and the projection service.
 * Keep this independent from the system locale, the clock and protocol values.
 */
final class Lang {
    private static final String PREFS = "appearance";
    static final String KEY = "language";
    private static volatile boolean english;

    private Lang() {}

    static SharedPreferences preferences(Context context) {
        return context.getSharedPreferences(PREFS, Context.MODE_PRIVATE);
    }

    static void init(Context context) { load(preferences(context)); }

    static void load(SharedPreferences prefs) {
        english = "en".equals(prefs.getString(KEY, "uk"));
    }

    static void choose(SharedPreferences prefs, boolean useEnglish) {
        english = useEnglish;
        prefs.edit().putString(KEY, useEnglish ? "en" : "uk").apply();
    }

    static boolean english() { return english; }

    static String text(String uk, String en) { return english ? en : uk; }

    // A live notification may stay onscreen for hours without a status change.
    // Keep both variants so a language change can redraw it without a new grant.
    static final class Message {
        private final String uk, en;
        Message(String uk, String en) { this.uk = uk; this.en = en; }
        String value() { return text(uk, en); }
    }
}
