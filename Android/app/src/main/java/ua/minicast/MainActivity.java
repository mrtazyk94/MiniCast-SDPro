package ua.minicast;

import android.Manifest;
import android.app.Activity;
import android.app.AlertDialog;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.DialogInterface;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.content.res.ColorStateList;
import android.graphics.Color;
import android.graphics.Insets;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.graphics.drawable.StateListDrawable;
import android.media.projection.MediaProjectionManager;
import android.os.Build;
import android.os.Bundle;
import android.text.InputType;
import android.text.method.DigitsKeyListener;
import android.view.Gravity;
import android.view.View;
import android.view.WindowInsets;
import android.view.WindowManager;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.RadioButton;
import android.widget.RadioGroup;
import android.widget.ScrollView;
import android.widget.TextView;

import org.json.JSONException;
import org.json.JSONObject;

import java.io.IOException;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.util.List;

/** One user-initiated session at a time. Never persist a PIN or projection grant. */
public final class MainActivity extends Activity {
    private static final int NOTIFY = 11, CAPTURE = 12, PANEL = 13;
    private static final int INK = 0xff11282e, MUTED = 0xff53696e, LINE = 0xffd8e1e1;
    private static final int DARK = 0xff0d282d, GREEN = 0xff007462, MINT = 0xffaeefd8;
    private static final int BG = 0xfff3f5f4, PAPER = Color.WHITE, RED = 0xffa43922;
    private static final int FULL = LinearLayout.LayoutParams.MATCH_PARENT;
    private static final int WRAP = LinearLayout.LayoutParams.WRAP_CONTENT;
    private static String ready() { return Lang.text("Для першого запуску натисніть «Налаштувати годинник і Wi-Fi».", "Tap Set up clock and Wi-Fi to get started."); }
    private static String live() { return Lang.text("Дозвіл на показ активний.", "Screen sharing permission is active."); }
    private static String guide() { return Lang.text("Під’єднайтеся до мережі годинника. Для тесту виберіть ", "Join the same network as the clock. To test, choose ")
            + Lang.text("в Android Галерею або весь екран. Вікно MiniCast захищене й у трансляції буде темним.", "Gallery or your entire screen in Android. The MiniCast window is protected and appears dark when shared."); }

    private enum State { IDLE, SEARCHING, CHECKING, NOTIFICATIONS, CONSENT, STARTING, ACTIVE, STOPPING }
    private State state = State.IDLE;
    private EditText ip, pin, alias;
    private LinearLayout secret;
    private boolean openClock;
    private RadioGroup framing, rates, language;
    private Button action, choose, panel, editor, search, test, home;
    private TextView status, frameTip, guide;
    private ScrollView scroll;
    private AlertDialog clocks;
    private int checkId;
    private boolean askedNotifications, multi;
    private SharedPreferences prefs;
    private String target;

    private final BroadcastReceiver updates = new BroadcastReceiver() {
        @Override public void onReceive(Context context, Intent intent) {
            if (!MirrorService.ACTION_STATUS.equals(intent.getAction())) return;
            if (state != State.STARTING && state != State.ACTIVE && state != State.STOPPING) return;
            boolean active = intent.getBooleanExtra("active", false);
            if (active && state == State.STOPPING) return;
            if (MirrorService.running != active) return;
            String message = active ? MirrorService.lastStatus : intent.getStringExtra("message");
            if (message == null || message.trim().isEmpty()) {
                message = active ? live() : Lang.text("Трансляцію зупинено.", "Mirroring stopped.");
            }
            setState(active ? State.ACTIVE : State.IDLE, message, false);
        }
    };

    @Override protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        Lang.init(this);
        // Do not include the pairing screen in a recording or the recent-apps snapshot.
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        getWindow().setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
        getWindow().getDecorView().setSystemUiVisibility(View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR
                | View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR);
        getWindow().setStatusBarColor(BG);
        getWindow().setNavigationBarColor(PAPER);
        prefs = getSharedPreferences("source", MODE_PRIVATE);
        makeScreen();
        IntentFilter filter = new IntentFilter(MirrorService.ACTION_STATUS);
        if (Build.VERSION.SDK_INT >= 33) registerReceiver(updates, filter, Context.RECEIVER_NOT_EXPORTED);
        else registerReceiver(updates, filter);
        if (MirrorService.running) setState(State.ACTIVE, MirrorService.lastStatus, false);
        else setState(State.IDLE, ready(), false);
    }

    @Override protected void onResume() {
        super.onResume();
        if (MirrorService.running && state != State.STOPPING)
            setState(State.ACTIVE, MirrorService.lastStatus, false);
        if (!MirrorService.running && (state == State.ACTIVE || state == State.STOPPING)) {
            setState(State.IDLE, Lang.text("Трансляцію зупинено.", "Mirroring stopped."), false);
        }
    }

    @Override protected void onPause() {
        if (state == State.CHECKING || state == State.SEARCHING) {
            checkId++;
            dismissClocks();
            setState(State.IDLE, Lang.text("Перевірку перервано. Спробуйте ще раз.", "Check interrupted. Try again."), false);
        }
        super.onPause();
    }

    @Override protected void onDestroy() {
        checkId++;
        dismissClocks();
        unregisterReceiver(updates);
        super.onDestroy();
    }

    private void setState(State next, String message, boolean error) {
        boolean changed = next != state;
        state = next;
        status.setTextColor(error ? RED : next == State.ACTIVE ? GREEN : MUTED);
        status.setText(message);
        choose.setVisibility(next == State.ACTIVE && MirrorService.hasSources ? View.VISIBLE : View.GONE);
        panel.setEnabled(next == State.IDLE || next == State.ACTIVE);
        panel.setAlpha(panel.isEnabled() ? 1f : .65f);
        editor.setEnabled(panel.isEnabled());
        editor.setAlpha(panel.getAlpha());
        for (int i = 0; i < language.getChildCount(); i++)
            language.getChildAt(i).setEnabled(panel.isEnabled());
        language.setAlpha(panel.getAlpha());
        if (!changed && action.getText().length() > 0) return;
        boolean idle = next == State.IDLE;
        boolean active = next == State.ACTIVE;
        boolean stop = next == State.STARTING || next == State.ACTIVE;
        if (idle) target = null;
        search.setVisibility(active ? View.GONE : View.VISIBLE);
        search.setEnabled(idle);
        search.setAlpha(idle ? 1f : .65f);
        test.setVisibility(active ? View.VISIBLE : View.GONE);
        home.setVisibility(active ? View.VISIBLE : View.GONE);
        if (active) {
            guide.setText((MirrorService.hasSources
                    ? Lang.text("Якщо вибрано ПК, натисніть «Показувати з цього телефона». ", "If a PC is selected, tap Show this phone. ") : "")
                    + Lang.text("MiniCast приховує своє вікно. Для показу всього екрана перейдіть на головний екран. ", "MiniCast hides its own window. For full-screen mirroring, go to the home screen. ")
                    + Lang.text("Якщо вибрали один застосунок, відкрийте його знову, наприклад Галерею.", "If you chose a single app, reopen it, for example Gallery."));
            scroll.post(new Runnable() {
                @Override public void run() { scroll.scrollTo(0, 0); }
            });
        } else guide.setText(guide());
        ip.setEnabled(idle);
        pin.setEnabled(idle);
        alias.setEnabled(idle);
        for (RadioGroup group : new RadioGroup[]{framing, rates}) {
            for (int i = 0; i < group.getChildCount(); i++) group.getChildAt(i).setEnabled(idle);
            group.setAlpha(idle ? 1f : .65f);
        }
        action.setEnabled(idle || stop);
        action.setAlpha(action.isEnabled() ? 1f : .7f);
        action.setBackground(new RippleDrawable(ColorStateList.valueOf(0x33ffffff),
                shape(stop ? RED : GREEN, 14, 0), null));
        action.setText(idle ? Lang.text("Почати трансляцію", "Start mirroring") : stop ? Lang.text("Зупинити трансляцію", "Stop mirroring")
                : next == State.SEARCHING ? Lang.text("Шукаємо годинник…", "Looking for a clock…")
                : next == State.CHECKING ? Lang.text("Перевіряємо зв’язок…", "Checking connection…")
                : next == State.STOPPING ? Lang.text("Зупиняємо…", "Stopping…") : Lang.text("Очікуємо на дозвіл…", "Waiting for permission…"));
    }

    // Only canonical RFC 1918 IPv4 literals, never a hostname, URL or port.
    static boolean privateIp(String value) {
        if (value.length() > 15) return false;
        String[] parts = value.split("\\.", -1);
        if (parts.length != 4) return false;
        int[] octets = new int[4];
        for (int i = 0; i < 4; i++) {
            if (!parts[i].matches("0|[1-9][0-9]{0,2}")) return false;
            octets[i] = Integer.parseInt(parts[i]);
            if (octets[i] > 255) return false;
        }
        return octets[0] == 10 || (octets[0] == 192 && octets[1] == 168)
                || (octets[0] == 172 && octets[1] >= 16 && octets[1] <= 31);
    }

    // GET never sends the PIN. Limit both the response size and the time spent waiting.
    private static int identify(Context context, String address) throws IOException, JSONException {
        HttpURLConnection connection = LocalLink.open(context, new URL("http://" + address + "/api/info"));
        try {
            connection.setRequestMethod("GET");
            connection.setInstanceFollowRedirects(false);
            connection.setUseCaches(false);
            connection.setConnectTimeout(3000);
            connection.setReadTimeout(3000);
            connection.setRequestProperty("Accept", "application/json");
            connection.setRequestProperty("Connection", "close");
            if (connection.getResponseCode() != 200) return 0;
            byte[] bytes = new byte[2048];
            int size = 0;
            long deadline = android.os.SystemClock.elapsedRealtime() + 4000;
            try (InputStream input = connection.getInputStream()) {
                while (size < bytes.length) {
                    if (android.os.SystemClock.elapsedRealtime() > deadline) throw new IOException();
                    int count = input.read(bytes, size, bytes.length - size);
                    if (count < 0) break;
                    size += count;
                }
            }
            if (size == bytes.length) return 0;
            JSONObject info = new JSONObject(new String(bytes, 0, size, StandardCharsets.UTF_8));
            return SourceProtocol.detect(info.opt("device"), info.opt("side"), info.optString("version", ""),
                    info.opt("sources"), info.opt("faces"), info.opt("pinRequired"));
        } finally {
            connection.disconnect();
        }
    }

    private void dismissClocks() {
        if (clocks != null) {
            clocks.dismiss();
            clocks = null;
        }
    }

    private boolean current(int id, State expected) {
        return id == checkId && state == expected && !isFinishing() && !isDestroyed();
    }

    private void searchClocks() {
        if (state != State.IDLE) return;
        hideKeyboard();
        int id = ++checkId;
        setState(State.SEARCHING, Lang.text("Шукаємо MiniCast у цій мережі Wi-Fi…", "Looking for MiniCast on this Wi-Fi network…"), false);
        new Thread(new Runnable() {
            @Override public void run() {
                List<String> found = ClockFinder.find(getApplicationContext());
                runOnUiThread(new Runnable() {
                    @Override public void run() { showClocks(id, found); }
                });
            }
        }, "MiniCast-find").start();
    }

    private void showClocks(int id, List<String> found) {
        if (!current(id, State.SEARCHING)) return;
        if (found.isEmpty()) {
            setState(State.IDLE, Lang.text("Немає відповіді. Введіть IP або натисніть «Налаштувати годинник і Wi-Fi».", "No response. Enter the IP address or tap Set up clock and Wi-Fi."), true);
            scroll.smoothScrollTo(0,0);
        } else if (found.size() == 1) {
            checkAddress(found.get(0), false);
        } else {
            clocks = new AlertDialog.Builder(this)
                    .setTitle(Lang.text("Виберіть годинник MiniCast", "Choose a MiniCast clock"))
                    .setItems(found.toArray(new String[0]), new DialogInterface.OnClickListener() {
                        @Override public void onClick(DialogInterface dialog, int which) {
                            if (!current(id, State.SEARCHING)) return;
                            clocks = null;
                            checkAddress(found.get(which), false);
                        }
                    })
                    .setNegativeButton(Lang.text("Скасувати", "Cancel"), new DialogInterface.OnClickListener() {
                        @Override public void onClick(DialogInterface dialog, int which) { cancelSearch(id); }
                    })
                    .setOnCancelListener(new DialogInterface.OnCancelListener() {
                        @Override public void onCancel(DialogInterface dialog) { cancelSearch(id); }
                    })
                    .create();
            clocks.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
            clocks.show();
        }
    }

    private void cancelSearch(int id) {
        if (!current(id, State.SEARCHING)) return;
        clocks = null;
        setState(State.IDLE, ready(), false);
    }

    private void hideKeyboard() {
        InputMethodManager ime = getSystemService(InputMethodManager.class);
        if (ime != null) ime.hideSoftInputFromWindow(ip.getWindowToken(), 0);
    }

    private void startCheck() {
        final String address = ip.getText().toString().trim();
        if (!privateIp(address)) {
            ip.requestFocus();
            setState(State.IDLE, Lang.text("Введіть локальну IPv4-адресу без http:// і порту.", "Enter a local IPv4 address without http:// or a port."), true);
            return;
        }
        if (!SourceProtocol.validName(alias.getText().toString().trim())) {
            alias.requestFocus();
            setState(State.IDLE, Lang.text("Введіть назву телефона до 48 байтів. Це до 24 українських літер.", "Enter a phone name of up to 48 bytes, or up to 48 English letters."), true);
            return;
        }
        hideKeyboard();
        checkAddress(address, true);
    }

    // Discovery only fills in a verified address. Always verify again on explicit Start.
    private void checkAddress(String address, boolean start) {
        setState(State.CHECKING, Lang.text("Перевіряємо MiniCast за адресою ", "Checking MiniCast at ") + address + "…", false);
        final int id = ++checkId;
        new Thread(new Runnable() {
            @Override public void run() {
                String problem = null;
                int protocol = 0;
                try {
                    protocol = identify(getApplicationContext(), address);
                    if (protocol == 0) problem = Lang.text("Перевірте IP та прошивку. Потрібен MiniCast 240 × 240.", "Check the IP and firmware. MiniCast 240 × 240 is required.");
                } catch (JSONException e) {
                    problem = Lang.text("За цією адресою не знайдено MiniCast. Перевірте IP та прошивку.", "No MiniCast found at this address. Check the IP and firmware.");
                } catch (IOException | RuntimeException e) {
                    problem = Lang.text("Немає відповіді. Перевірте IP та підключення до Wi-Fi годинника.", "No response. Check the IP address and your connection to the clock’s Wi-Fi.");
                }
                final String error = problem;
                final boolean open = protocol == SourceProtocol.OPEN;
                final boolean supportsSources = protocol == SourceProtocol.SOURCES || open;
                runOnUiThread(new Runnable() {
                    @Override public void run() {
                        if (!current(id, State.CHECKING)) return;
                        if (error != null) { setState(State.IDLE, error, true); return; }
                        if (!start) ip.setText(address);
                        openClock = open;
                        multi = supportsSources;
                        secret.setVisibility(open ? View.GONE : View.VISIBLE);
                        if (open) pin.getText().clear();
                        if (!start) {
                            setState(State.IDLE, Lang.text("Знайдено MiniCast ", "Found MiniCast ") + address + ". "
                                    + (open ? Lang.text("Натисніть «Почати трансляцію».", "Tap Start mirroring.") : Lang.text("Введіть PIN з дисплея.", "Enter the PIN from the display.")), false);
                            return;
                        }
                        if (!open && !pin.getText().toString().matches("[0-9]{8}")) {
                            setState(State.IDLE, Lang.text("Ця версія MiniCast потребує 8 цифр PIN. Введіть код з дисплея й натисніть «Почати трансляцію».", "This MiniCast version requires an 8-digit PIN. Enter the code from the display and tap Start mirroring."), false);
                            pin.requestFocus();
                            return;
                        }
                        target = address;
                        askPermission();
                    }
                });
            }
        }, "MiniCast-info").start();
    }

    private void askPermission() {
        if (Build.VERSION.SDK_INT >= 33 && !askedNotifications
                && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) {
            askedNotifications = true;
            setState(State.NOTIFICATIONS, Lang.text("Сповіщення дасть змогу швидко зупинити трансляцію.", "A notification lets you stop mirroring quickly."), false);
            requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS}, NOTIFY);
        } else {
            askCapture();
        }
    }

    @Override public void onRequestPermissionsResult(int code, String[] permissions, int[] results) {
        super.onRequestPermissionsResult(code, permissions, results);
        // Notification permission is optional. Android always asks separately for projection.
        if (code == NOTIFY && state == State.NOTIFICATIONS) askCapture();
    }

    private void askCapture() {
        setState(State.CONSENT, Lang.text("Виберіть застосунок, який хочете показати на годиннику.", "Choose the app you want to show on the clock."), false);
        try {
            MediaProjectionManager manager = getSystemService(MediaProjectionManager.class);
            startActivityForResult(manager.createScreenCaptureIntent(), CAPTURE);
        } catch (RuntimeException e) {
            setState(State.IDLE, Lang.text("Android не дозволяє передавати екран на цьому пристрої.", "Android does not allow screen sharing on this device."), true);
        }
    }

    @Override protected void onActivityResult(int code, int resultCode, Intent data) {
        super.onActivityResult(code, resultCode, data);
        if (code == PANEL && resultCode == RESULT_OK && data != null && state == State.IDLE) {
            String selected = data.getStringExtra("ip");
            if (selected != null && privateIp(selected)) {
                ip.setText(selected);
                setState(State.IDLE, Lang.text("Годинник ", "Clock ") + selected + Lang.text(" вибрано для трансляції.", " selected for mirroring."), false);
            }
            return;
        }
        if (code != CAPTURE || state != State.CONSENT || target == null) return;
        if (resultCode != RESULT_OK || data == null) {
            setState(State.IDLE, Lang.text("Дозвіл скасовано. Трансляція не почалася.", "Permission canceled. Mirroring did not start."), false);
            return;
        }
        boolean crop = framing.getCheckedRadioButtonId() == framing.getChildAt(1).getId();
        int selected = rates.indexOfChild(rates.findViewById(rates.getCheckedRadioButtonId()));
        int fps = FrameRate.capAt(selected);
        Intent service = new Intent(this, MirrorService.class)
                .putExtra("ip", target).putExtra("open", openClock)
                .putExtra("pin", openClock ? SourceProtocol.OPEN_HEADER : pin.getText().toString())
                .putExtra("resultCode", resultCode).putExtra("data", data)
                .putExtra("crop", crop).putExtra("fps", fps).putExtra("multi", multi);
        String name = alias.getText().toString().trim();
        String sourceId = prefs.getString("id", "");
        if (!SourceProtocol.validId(sourceId)) sourceId = SourceProtocol.newId();
        prefs.edit().putString("id", sourceId).putString("name", name).apply();
        service.putExtra("id", sourceId).putExtra("name", name);
        pin.getText().clear();
        setState(State.STARTING, Lang.text("Починаємо трансляцію…", "Starting mirroring…"), false);
        try {
            startForegroundService(service);
        } catch (RuntimeException e) {
            setState(State.IDLE, Lang.text("Не вдалося запустити трансляцію. Спробуйте ще раз.", "Could not start mirroring. Try again."), true);
        }
    }

    private void stopCapture() {
        setState(State.STOPPING, Lang.text("Зупиняємо трансляцію…", "Stopping mirroring…"), false);
        if (!stopService(new Intent(this, MirrorService.class))) {
            setState(State.IDLE, Lang.text("Трансляцію зупинено.", "Mirroring stopped."), false);
        }
    }

    private void openPanel() {
        String address = state == State.ACTIVE ? MirrorService.currentAddress : ip.getText().toString().trim();
        hideKeyboard();
        pin.getText().clear();
        startActivityForResult(new Intent(this, ClockActivity.class)
                .putExtra("ip", address != null && privateIp(address) ? address : ""), PANEL);
    }

    private void selectPhone() {
        if (state != State.ACTIVE || !MirrorService.running || !MirrorService.hasSources) return;
        try {
            startService(new Intent(this, MirrorService.class).setAction(MirrorService.ACTION_SELECT));
        } catch (RuntimeException e) {
            setState(state, Lang.text("Не вдалося вибрати цей телефон. Повторіть спробу.", "Could not select this phone. Please try again."), true);
        }
    }

    private void testColors() {
        if (state != State.ACTIVE || !MirrorService.running) return;
        try {
            startService(new Intent(this, MirrorService.class).setAction(MirrorService.ACTION_TEST));
        } catch (RuntimeException e) {
            setState(state, Lang.text("Не вдалося запустити тест кольорів.", "Could not start the color test."), true);
        }
    }

    private void showHome() {
        if (state != State.ACTIVE || !MirrorService.running) return;
        try {
            startActivity(new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME)
                    .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
        } catch (RuntimeException e) {
            setState(state, Lang.text("Перейдіть на головний екран жестом або системною кнопкою.", "Use the system button or gesture to go to the home screen."), false);
        }
    }

    // Only replace the view tree. The service, MediaProjection, clock selection
    // and receiver stay alive. Never stash the PIN or capture grant in preferences.
    private void changeLanguage(boolean english) {
        if (english == Lang.english() || (state != State.IDLE && state != State.ACTIVE)) return;
        hideKeyboard();
        String address = ip.getText().toString(), name = alias.getText().toString();
        int frame = framing.indexOfChild(framing.findViewById(framing.getCheckedRadioButtonId()));
        int rate = rates.indexOfChild(rates.findViewById(rates.getCheckedRadioButtonId()));
        boolean needsPin = secret.getVisibility() == View.VISIBLE;
        EditText previousPin = pin;
        Lang.choose(Lang.preferences(this), english);
        makeScreen();
        ip.setText(address);
        alias.setText(name);
        if (needsPin) {
            secret.setVisibility(View.VISIBLE);
            pin.setText(previousPin.getText());
        }
        previousPin.getText().clear();
        if (frame >= 0) framing.check(framing.getChildAt(frame).getId());
        if (rate >= 0) rates.check(rates.getChildAt(rate).getId());
        if (MirrorService.running) setState(State.ACTIVE, MirrorService.lastStatus, false);
        else setState(State.IDLE, ready(), false);
    }

    private void makeScreen() {
        final int width = getResources().getConfiguration().screenWidthDp;
        boolean compact = width < 360 || getResources().getConfiguration().fontScale > 1.12f;
        int margin = Math.max(width < 360 ? 12 : 18, (width - 500) / 2);
        LinearLayout root = stack();
        root.setBackgroundColor(BG);
        root.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        root.setImportantForContentCapture(View.IMPORTANT_FOR_CONTENT_CAPTURE_NO_EXCLUDE_DESCENDANTS);
        if (Build.VERSION.SDK_INT >= 35) {
            root.setOnApplyWindowInsetsListener(new View.OnApplyWindowInsetsListener() {
                @Override public WindowInsets onApplyWindowInsets(View v, WindowInsets insets) {
                    Insets safe = insets.getInsets(WindowInsets.Type.systemBars()
                            | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime());
                    v.setPadding(safe.left, safe.top, safe.right, safe.bottom);
                    return insets;
                }
            });
        }
        scroll = new ScrollView(this);
        root.addView(scroll, new LinearLayout.LayoutParams(FULL, 0, 1));
        LinearLayout page = stack();
        pad(page, margin, 18, margin, 14);
        scroll.addView(page);

        LinearLayout brand = row();
        LinearLayout mark = row();
        mark.setGravity(Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL);
        pad(mark, 0, 0, 0, 8);
        mark.setBackground(shape(DARK, 10, 0));
        for (int i = 0; i < 3; i++) {
            View bar = new View(this);
            bar.setBackground(shape(MINT, 1, 0));
            LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(dp(4), dp(8 + 5 * i));
            if (i > 0) p.leftMargin = dp(3);
            mark.addView(bar, p);
        }
        brand.addView(mark, dp(34), dp(34));
        TextView title = label("MiniCast Mirror", compact ? 17 : 20, INK, true);
        title.setLetterSpacing(-.035f);
        pad(title, 10, 0, 4, 0);
        brand.addView(title, weighted(1));
        TextView display = label("240 × 240", 13, GREEN, true);
        display.setBackground(shape(0xffdbf3e9, 18, 0));
        pad(display, 11, 6, 11, 6);
        brand.addView(display);
        page.addView(brand);
        language = choices(new String[]{"Українська", "English"}, Lang.english() ? 1 : 0);
        language.setContentDescription(Lang.text("Мова застосунку", "App language"));
        language.setOnCheckedChangeListener(new RadioGroup.OnCheckedChangeListener() {
            @Override public void onCheckedChanged(RadioGroup group, int selected) {
                if (group == language && selected != View.NO_ID)
                    changeLanguage(selected == group.getChildAt(1).getId());
            }
        });
        add(page, language, 12);

        panel = secondary(Lang.text("Налаштувати годинник і Wi-Fi  →", "Set up clock and Wi-Fi  →"));
        panel.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { openPanel(); }
        });
        add(page, panel, 16);
        add(page, label(Lang.text("Покрокове підключення до роутера, циферблати, погода, джерела, фото й показники ПК.", "Set up Wi-Fi, clock faces, weather, sources, photos and PC metrics."), 13, MUTED, false), 7);
        editor = secondary(Lang.text("Редагувати макети на телефоні", "Edit PC layouts on phone"));
        editor.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) {
                hideKeyboard();
                pin.getText().clear();
                startActivity(new Intent(MainActivity.this, PcEditorActivity.class));
            }
        });
        add(page, editor, 10);
        LinearLayout intro = stack();
        intro.setBackground(shape(DARK, 20, 0));
        pad(intro, 18, 14, 18, 16);
        intro.addView(label(Lang.text("Екран телефона", "Phone screen"), 24, PAPER, true));
        guide = label(guide(), 14, 0xffd0e9e4, false);
        add(intro, guide, 4);
        search = secondary(Lang.text("Знайти годинник у Wi-Fi", "Find clock on Wi-Fi"));
        search.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { searchClocks(); }
        });
        add(intro, search, 12);
        choose = secondary(Lang.text("Показувати з цього телефона", "Show this phone"));
        choose.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { selectPhone(); }
        });
        add(intro, choose, 12);
        test = secondary(Lang.text("Тест кольорів · 4 с", "Color test · 4 s"));
        test.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { testColors(); }
        });
        add(intro, test, 8);
        home = secondary(Lang.text("На головний екран", "Go to home screen"));
        home.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { showHome(); }
        });
        add(intro, home, 8);
        add(page, intro, 16);
        LinearLayout controls = stack();
        controls.setBackground(shape(PAPER, 20, LINE));
        pad(controls, 16, 16, 16, 16);
        add(page, controls, 12);
        ip = field(false, false);
        pin = field(true, false);
        alias = field(false, true);
        if (MirrorService.running && MirrorService.currentAddress != null) ip.setText(MirrorService.currentAddress);
        LinearLayout inputs = compact ? stack() : row();
        LinearLayout address = labeled(Lang.text("IP годинника", "Clock IP address"), ip);
        secret = labeled(Lang.text("PIN з екрана", "Display PIN"), pin);
        secret.setVisibility(View.GONE);
        ip.addTextChangedListener(new android.text.TextWatcher() {
            @Override public void beforeTextChanged(CharSequence s, int start, int count, int after) {}
            @Override public void onTextChanged(CharSequence s, int start, int before, int count) {}
            @Override public void afterTextChanged(android.text.Editable value) {
                pin.getText().clear();
                secret.setVisibility(View.GONE);
                openClock = false;
                if (state == State.IDLE) setState(State.IDLE, ready(), false);
            }
        });
        if (compact) {
            inputs.addView(address);
            add(inputs, secret, 10);
        } else {
            inputs.addView(address, weighted(1.45f));
            LinearLayout.LayoutParams size = weighted(1);
            size.leftMargin = dp(10);
            inputs.addView(secret, size);
        }
        controls.addView(inputs);
        add(controls, labeled(Lang.text("Назва телефона в списку джерел", "Phone name in the source list"), alias), 12);
        add(controls, label(Lang.text("Після дозволу на показ телефон доступний для вибору на годиннику. ", "After you grant screen sharing permission, your phone appears in the clock’s source list. ")
                + Lang.text("У режимі очікування кадри не передаються.", "No frames are sent while waiting."), 13, MUTED, false), 8);
        add(controls, label(Lang.text("Кадрування", "Framing"), 14, INK, true), 16);
        framing = choices(new String[]{Lang.text("Вмістити", "Fit"), Lang.text("Заповнити", "Fill")}, 0);
        add(controls, framing, 6);
        frameTip = label(Lang.text("Увесь кадр із полями.", "Show the full image with borders."), 13, MUTED, false);
        add(controls, frameTip, 5);
        framing.setOnCheckedChangeListener(new RadioGroup.OnCheckedChangeListener() {
            @Override public void onCheckedChanged(RadioGroup group, int checked) {
                frameTip.setText(checked == group.getChildAt(0).getId()
                        ? Lang.text("Увесь кадр із полями.", "Show the full image with borders.") : Lang.text("У центрі залишиться квадрат. Краї буде обрізано.", "Keep a square in the center and crop the edges."));
            }
        });
        add(controls, label(Lang.text("Ліміт кадрів за секунду", "Frame rate limit (FPS)"), 14, INK, true), 14);
        int cap = MirrorService.running ? MirrorService.currentCap : FrameRate.DEFAULT;
        rates = choices(FrameRate.labels(), FrameRate.indexOf(cap));
        add(controls, rates, 6);
        add(controls, label(Lang.text(
                "Для відео спробуйте 8 або 12 FPS. Це верхня межа. Під час руху сповіщення показує, скільки кадрів прийняв годинник за секунду.",
                "For video, try 8 or 12 FPS. These are limits. During motion, the notification shows how many frames the clock accepts per second."),
                13, MUTED, false), 5);

        add(page, label(Lang.text("За можливості виберіть лише один застосунок. Під час показу всього екрана ", "Share a single app when possible. Sharing your entire screen ")
                + Lang.text("видно й сповіщення. Не показуйте приватні дані. Використовуйте довірену мережу Wi-Fi, ", "also shows notifications. Keep private information off screen. Use trusted Wi-Fi ")
                + Lang.text("адже HTTP не шифрує кадри. Панель без PIN доступна всім у мережі.", "because HTTP does not encrypt frames. Anyone on the network can access a panel without a PIN."), 13, MUTED, false), 12);

        LinearLayout dock = stack();
        dock.setBackgroundColor(PAPER);
        pad(dock, margin, 10, margin, 14);
        status = label("", 14, MUTED, false);
        status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        dock.addView(status);
        action = new Button(this);
        action.setAllCaps(false);
        action.setTextSize(16);
        action.setTextColor(PAPER);
        action.setTypeface(Typeface.DEFAULT_BOLD);
        action.setMinHeight(dp(52));
        action.setStateListAnimator(null);
        action.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) {
                if (state == State.IDLE) startCheck();
                else if (state == State.ACTIVE || state == State.STARTING) stopCapture();
            }
        });
        add(dock, action, 9);
        root.addView(dock, FULL, WRAP);
        setContentView(root);
    }

    private Button secondary(String text) {
        Button button = new Button(this);
        button.setText(text);
        button.setAllCaps(false);
        button.setTextSize(15);
        button.setTypeface(Typeface.DEFAULT_BOLD);
        button.setMinHeight(dp(48));
        button.setTextColor(GREEN);
        button.setStateListAnimator(null);
        button.setBackground(new RippleDrawable(ColorStateList.valueOf(0x22007462),
                shape(0xffe5f6f0, 12, 0), null));
        pad(button, 9, 8, 9, 8);
        return button;
    }

    private EditText field(boolean secret, boolean name) {
        EditText field = new EditText(this);
        field.setSingleLine(true);
        field.setSaveEnabled(false);
        field.setTextSize(16);
        field.setTextColor(INK);
        field.setHintTextColor(MUTED);
        field.setId(View.generateViewId());
        field.setMinHeight(dp(50));
        pad(field, 10, 6, 10, 6);
        StateListDrawable bg = new StateListDrawable();
        bg.addState(new int[]{android.R.attr.state_focused}, shape(PAPER, 11, GREEN));
        bg.addState(new int[0], shape(PAPER, 11, LINE));
        field.setBackground(bg);
        field.setImeOptions(EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING
                | (secret ? EditorInfo.IME_ACTION_DONE : EditorInfo.IME_ACTION_NEXT));
        if (name) {
            field.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
            String saved = prefs.getString("name", "");
            field.setText(SourceProtocol.validName(saved) ? saved : SourceProtocol.defaultName(Build.MODEL));
            field.setSelectAllOnFocus(true);
        } else if (secret) {
            field.setInputType(InputType.TYPE_CLASS_NUMBER | InputType.TYPE_NUMBER_VARIATION_PASSWORD);
            field.setHint(Lang.text("8 цифр", "8 digits"));
        } else {
            field.setKeyListener(DigitsKeyListener.getInstance("0123456789."));
            field.setRawInputType(InputType.TYPE_CLASS_NUMBER | InputType.TYPE_NUMBER_FLAG_DECIMAL);
            field.setText("192.168.4.1");
            field.setSelectAllOnFocus(true);
        }
        return field;
    }

    private LinearLayout labeled(String name, EditText input) {
        LinearLayout wrapper = stack();
        TextView caption = label(name, 13, MUTED, true);
        caption.setLabelFor(input.getId());
        wrapper.addView(caption);
        add(wrapper, input, 5);
        return wrapper;
    }

    private RadioGroup choices(String[] options, int selected) {
        RadioGroup group = new RadioGroup(this);
        group.setOrientation(LinearLayout.HORIZONTAL);
        group.setBackground(shape(0xffedf2f2, 13, 0));
        pad(group, 4, 4, 4, 4);
        int[][] states = {{android.R.attr.state_checked}, {}};
        for (String option : options) {
            RadioButton item = new RadioButton(this);
            item.setId(View.generateViewId());
            item.setText(option);
            item.setTextSize(14);
            item.setButtonDrawable(null);
            item.setTypeface(Typeface.DEFAULT_BOLD);
            item.setGravity(Gravity.CENTER);
            item.setMinHeight(dp(44));
            pad(item, 3, 4, 3, 4);
            item.setTextColor(new ColorStateList(states, new int[]{GREEN, MUTED}));
            StateListDrawable bg = new StateListDrawable();
            bg.addState(states[0], shape(PAPER, 10, 0xff9dcabc));
            bg.addState(states[1], shape(Color.TRANSPARENT, 10, 0));
            item.setBackground(bg);
            group.addView(item, new RadioGroup.LayoutParams(0, WRAP, 1));
        }
        group.check(group.getChildAt(selected).getId());
        return group;
    }

    private TextView label(String value, int size, int color, boolean bold) {
        TextView text = new TextView(this);
        text.setText(value);
        text.setTextColor(color);
        text.setTextSize(size);
        text.setLineSpacing(0, 1.07f);
        if (bold) text.setTypeface(Typeface.DEFAULT_BOLD);
        return text;
    }

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }

    private GradientDrawable shape(int color, int radius, int outline) {
        GradientDrawable bg = new GradientDrawable();
        bg.setColor(color);
        bg.setCornerRadius(dp(radius));
        if (outline != 0) bg.setStroke(dp(1), outline);
        return bg;
    }

    private LinearLayout stack() {
        LinearLayout layout = new LinearLayout(this);
        layout.setOrientation(LinearLayout.VERTICAL);
        return layout;
    }

    private LinearLayout row() {
        LinearLayout layout = new LinearLayout(this);
        layout.setGravity(Gravity.CENTER_VERTICAL);
        return layout;
    }

    private void pad(View view, int left, int top, int right, int bottom) {
        view.setPadding(dp(left), dp(top), dp(right), dp(bottom));
    }

    private void add(LinearLayout parent, View view, int gap) {
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(FULL, WRAP);
        lp.topMargin = dp(gap);
        parent.addView(view, lp);
    }

    private LinearLayout.LayoutParams weighted(float weight) {
        return new LinearLayout.LayoutParams(0, WRAP, weight);
    }
}
