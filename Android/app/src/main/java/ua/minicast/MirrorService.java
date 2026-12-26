package ua.minicast;

import android.app.Activity;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.ServiceInfo;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.Typeface;
import android.graphics.PixelFormat;
import android.graphics.Point;
import android.graphics.Rect;
import android.hardware.display.DisplayManager;
import android.hardware.display.VirtualDisplay;
import android.media.Image;
import android.media.ImageReader;
import android.media.projection.MediaProjection;
import android.media.projection.MediaProjectionManager;
import android.os.Build;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.os.SystemClock;
import android.view.Display;

import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import org.json.JSONException;
import org.json.JSONObject;

/** An explicit, single-consent session. No recording, storage or audio. */
public final class MirrorService extends Service implements SharedPreferences.OnSharedPreferenceChangeListener {
    public static final String ACTION_STATUS = "ua.minicast.STATUS";
    public static final String ACTION_STOP = "ua.minicast.STOP";
    public static final String ACTION_TEST = "ua.minicast.TEST";
    public static final String ACTION_SELECT = "ua.minicast.SELECT";
    public static volatile boolean running;
    static volatile boolean hasSources;
    static volatile int currentCap = FrameRate.DEFAULT;
    static volatile String currentAddress, lastStatus = "";

    private static final String CHANNEL = "minicast.projection";
    private static final int SIDE = ScreenPixels.SIDE;
    private static final long REFRESH_MS = 5000, BLANK_MS = 1100;
    private enum Kind { WAITING, SCREEN, CHECKING_BLACK, BLACK, HIDDEN, TEST }
    private Kind lastKind = Kind.WAITING;
    private volatile int generation;
    private boolean contentVisible = true, testRequested;
    private long refreshAt, testUntil, blackSince = -1;
    private long queuedAt = Long.MAX_VALUE;
    private byte[] bars, hint;
    private final Handler main = new Handler(Looper.getMainLooper());
    private final ExecutorService worker = Executors.newSingleThreadExecutor();
    private final byte[] rgb565 = new byte[SIDE * SIDE * 2];
    private byte[] rgba = new byte[0];
    private DisplayManager displays;
    private MediaProjection projection;
    private VirtualDisplay mirror;
    private ImageReader reader;
    private Image pending;
    private String ip, pin;
    private Lang.Message accessError = new Lang.Message("Перевірте PIN годинника й запустіть показ ще раз.", "Check the clock PIN and start mirroring again.");
    private int interval;
    private final FrameRate rate = new FrameRate();
    private int shownRate = -1;
    private Lang.Message screenMessage;
    private boolean crop, busy;
    private long nextFrame, nextRegistration;
    private SourceProtocol source;
    private boolean allowed, selectRequested;
    private volatile boolean closed;
    private volatile HttpURLConnection connection;

    private Lang.Message liveMessage;
    private boolean cardsInEnglish;

    @Override public void onCreate() {
        super.onCreate();
        Lang.init(this);
        Lang.preferences(this).registerOnSharedPreferenceChangeListener(this);
    }

    @Override public void onSharedPreferenceChanged(SharedPreferences prefs, String key) {
        if (!Lang.KEY.equals(key) || closed) return;
        Lang.load(prefs);
        if (running && liveMessage != null) publish(liveMessage.value());
    }

    @Override public IBinder onBind(Intent intent) { return null; }

    @SuppressWarnings("deprecation")
    @Override public int onStartCommand(Intent intent, int flags, int id) {
        if (intent == null || ACTION_STOP.equals(intent.getAction())) {
            finish(Lang.text("Трансляцію зупинено.", "Mirroring stopped."));
            return START_NOT_STICKY;
        }
        if (ACTION_TEST.equals(intent.getAction())) {
            if (!closed && projection != null && running) {
                if (allowed) {
                    testRequested = true;
                    schedule();
                } else status(new Lang.Message("Щоб побачити тест, спочатку виберіть цей телефон.", "Select this phone first to see the test."));
            } else if (projection == null) stopSelf();
            return START_NOT_STICKY;
        }
        if (ACTION_SELECT.equals(intent.getAction())) {
            if (!closed && projection != null && source != null && running) {
                selectRequested = true;
                status(new Lang.Message("Вибираємо цей телефон…", "Selecting this phone…"));
                schedule();
            } else if (projection == null) {
                stopSelf();
            }
            return START_NOT_STICKY;
        }
        if (closed || projection != null) return START_NOT_STICKY;
        try {
            ip = intent.getStringExtra("ip");
            boolean open = intent.getBooleanExtra("open", false);
            pin = open ? SourceProtocol.OPEN_HEADER : intent.getStringExtra("pin");
            if (open) accessError = new Lang.Message("Годинник відхилив запит. Перевірте IP та перезапустіть трансляцію.", "The clock rejected the request. Check the IP and restart mirroring.");
            crop = intent.getBooleanExtra("crop", false);
            int fps = intent.getIntExtra("fps", FrameRate.DEFAULT);
            currentCap = FrameRate.capAt(FrameRate.indexOf(fps));
            interval = FrameRate.intervalMs(currentCap);
            int code = intent.getIntExtra("resultCode", Activity.RESULT_CANCELED);
            Intent data = intent.getParcelableExtra("data");
            if (!privateAddress(ip) || pin == null || !pin.matches("[0-9]{8}")) {
                finish(Lang.text("Перевірте локальну IP-адресу та PIN годинника.", "Check the local IP address and clock PIN."));
                return START_NOT_STICKY;
            }
            if (code != Activity.RESULT_OK || data == null) {
                finish(Lang.text("Потрібен дозвіл Android на показ екрана.", "Android screen sharing permission is required."));
                return START_NOT_STICKY;
            }
            startForeground(1, notification(Lang.text("Готуємо показ екрана…", "Preparing to share your screen…")), ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION);
            projection = getSystemService(MediaProjectionManager.class).getMediaProjection(code, data);
            if (projection == null) throw new IllegalStateException();
            projection.registerCallback(projectionEvents, main);
            if (intent.getBooleanExtra("multi", false))
                source = new SourceProtocol(intent.getStringExtra("id"), intent.getStringExtra("name"));
            allowed = source == null; // legacy firmware only
            displays = getSystemService(DisplayManager.class);
            if (Build.VERSION.SDK_INT < 34) displays.registerDisplayListener(rotation, main);
            measureScreen();
            hasSources = source != null;
            currentAddress = ip;
            running = true;
            status(source == null ? new Lang.Message("Очікуємо на перший кадр…", "Waiting for the first frame…") : new Lang.Message("Додаємо телефон до списку джерел…", "Adding phone to the source list…"));
            schedule();
        } catch (RuntimeException error) {
            finish(Lang.text("Android не запустив показ екрана. Запитайте дозвіл ще раз.", "Android could not start screen sharing. Request permission again."));
        }
        return START_NOT_STICKY;
    }

    private static boolean privateAddress(String ip) {
        if (ip == null || ip.length() > 15) return false;
        String[] parts = ip.split("\\.", -1);
        if (parts.length != 4) return false;
        for (String s : parts) {
            if (!s.matches("0|[1-9][0-9]{0,2}") || Integer.parseInt(s) > 255) return false;
        }
        int a = Integer.parseInt(parts[0]), b = Integer.parseInt(parts[1]);
        return a == 10 || (a == 172 && b >= 16 && b <= 31) || (a == 192 && b == 168);
    }

    private Notification notification(String message) {
        NotificationManager manager = getSystemService(NotificationManager.class);
        manager.createNotificationChannel(new NotificationChannel(
                CHANNEL, Lang.text("Показ екрана", "Screen sharing"), NotificationManager.IMPORTANCE_LOW));
        int flags = PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT;
        PendingIntent stop = PendingIntent.getService(this, 1,
                new Intent(this, MirrorService.class).setAction(ACTION_STOP), flags);
        Notification.Builder builder = new Notification.Builder(this, CHANNEL)
                .setSmallIcon(android.R.drawable.ic_menu_share)
                .setContentTitle(Lang.text("MiniCast · доступ до екрана", "MiniCast · screen access"))
                .setContentText(message)
                .setStyle(new Notification.BigTextStyle().bigText(message))
                .setOngoing(true)
                .setOnlyAlertOnce(true)
                .addAction(new Notification.Action.Builder(
                        android.graphics.drawable.Icon.createWithResource(this,
                                android.R.drawable.ic_media_pause), Lang.text("Зупинити", "Stop"), stop).build());
        Intent launch = getPackageManager().getLaunchIntentForPackage(getPackageName());
        if (launch != null) builder.setContentIntent(PendingIntent.getActivity(this, 2, launch, flags));
        if (Build.VERSION.SDK_INT >= 31) {
            builder.setForegroundServiceBehavior(Notification.FOREGROUND_SERVICE_IMMEDIATE);
        }
        return builder.build();
    }

    private void status(Lang.Message message) {
        liveMessage = message;
        publish(message.value());
    }

    private void publish(String message) {
        if (running && message.equals(lastStatus)) return;
        lastStatus = message;
        if (running) {
            try { getSystemService(NotificationManager.class).notify(1, notification(message)); }
            catch (SecurityException ignored) { /* Notifications may have been declined. */ }
        }
        sendBroadcast(new Intent(ACTION_STATUS).setPackage(getPackageName())
                .putExtra("message", message).putExtra("active", running));
    }

    private final MediaProjection.Callback projectionEvents = new MediaProjection.Callback() {
        @Override public void onStop() { finish(Lang.text("Android завершив показ екрана.", "Android ended screen sharing.")); }
        @Override public void onCapturedContentVisibilityChanged(boolean visible) {
            if (closed || contentVisible == visible) return;
            contentVisible = visible;
            invalidateFrames();
            schedule();
        }
        @Override public void onCapturedContentResize(int width, int height) {
            if (!closed && width > 0 && height > 0) {
                try { attach(width, height); schedule(); }
                catch (RuntimeException ex) { finish(Lang.text("Не вдалося змінити розмір зображення.", "Could not resize the image.")); }
            }
        }
    };

    // Before API 34 there is no individual-app selection or resize callback.
    private final DisplayManager.DisplayListener rotation = new DisplayManager.DisplayListener() {
        @Override public void onDisplayAdded(int id) {}
        @Override public void onDisplayRemoved(int id) {}
        @Override public void onDisplayChanged(int id) {
            if (!closed && id == Display.DEFAULT_DISPLAY) {
                try { measureScreen(); schedule(); }
                catch (RuntimeException ex) { finish(Lang.text("Не вдалося повернути зображення.", "Could not rotate the image.")); }
            }
        }
    };

    @SuppressWarnings("deprecation")
    private void measureScreen() {
        Point p = new Point();
        displays.getDisplay(Display.DEFAULT_DISPLAY).getRealSize(p);
        attach(p.x, p.y);
    }

    private void attach(int width, int height) {
        // Keep the short edge at 240 for crop, or the long edge for fit.
        // Very narrow windows have a hard cap on surface memory.
        int limiting = crop ? Math.min(width, height) : Math.max(width, height);
        double scale = Math.min(1.0, Math.min((double) SIDE / limiting,
                720.0 / Math.max(width, height)));
        int w = Math.max(2, 2 * (int) Math.round(width * scale / 2));
        int h = Math.max(2, 2 * (int) Math.round(height * scale / 2));
        if (reader != null && reader.getWidth() == w && reader.getHeight() == h) return;
        invalidateFrames();
        if (mirror != null) mirror.setSurface(null);
        closeReader();
        // One retained image and two slots for acquireLatestImage().
        reader = ImageReader.newInstance(w, h, PixelFormat.RGBA_8888, 3);
        reader.setOnImageAvailableListener(images, main);
        int density = getResources().getConfiguration().densityDpi;
        if (mirror == null) {
            mirror = projection.createVirtualDisplay("MiniCast", w, h, density,
                    DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR,
                    allowed ? reader.getSurface() : null, null, main);
            if (mirror == null) throw new IllegalStateException();
        } else {
            // A consent token permits exactly one createVirtualDisplay() call.
            mirror.resize(w, h, density);
            if (allowed) mirror.setSurface(reader.getSurface());
        }
    }

    // A permission token is single-use. Detach the recording surface while
    // waiting, then reuse the same virtual display when the clock selects us.
    private boolean setAllowed(boolean grant) {
        if (closed) return false;
        if (allowed == grant) return true;
        try {
            allowed = grant;
            invalidateFrames();
            if (!grant) {
                mirror.setSurface(null);
            } else {
                Image stale = reader.acquireLatestImage();
                if (stale != null) stale.close();
                mirror.setSurface(reader.getSurface());
            }
            return true;
        } catch (RuntimeException e) {
            finish(Lang.text("Android не зміг змінити стан трансляції. Дайте дозвіл ще раз.", "Android could not change the mirroring state. Grant permission again."));
            return false;
        }
    }

    private final ImageReader.OnImageAvailableListener images =
            new ImageReader.OnImageAvailableListener() {
        @Override public void onImageAvailable(ImageReader source) {
            if (closed || source != reader) return;
            try {
                Image latest = source.acquireLatestImage();
                if (latest == null) return;
                if (!allowed || !contentVisible) { latest.close(); return; }
                if (pending != null) pending.close();
                pending = latest;
                schedule();
            } catch (RuntimeException ex) {
                finish(Lang.text("Android не зміг передати кадр.", "Android could not send a frame."));
            }
        }
    };

    // A change of surface, visibility, permission or selected source revokes
    // the cached frame, pending image and any late result from the old worker.
    private void invalidateFrames() {
        generation++;
        rate.reset();
        main.removeCallbacks(pump);
        queuedAt = Long.MAX_VALUE;
        if (pending != null) { pending.close(); pending = null; }
        testRequested = false;
        testUntil = nextFrame = 0;
        lastKind = Kind.WAITING;
        blackSince = -1;
        refreshAt = SystemClock.uptimeMillis() + (contentVisible ? 2400 : 0);
    }

    // A single timed pump keeps the receiver alive even when ImageReader
    // emits no new image on a static screen. Registration stays independent.
    private void schedule() {
        if (closed || busy) return;
        long now = SystemClock.uptimeMillis();
        if (source != null && (selectRequested || now >= nextRegistration)) {
            main.removeCallbacks(pump);
            queuedAt = Long.MAX_VALUE;
            register();
            return;
        }
        if (!allowed) return;
        long due = testRequested ? now : pending != null ? nextFrame : refreshAt;
        if (!testRequested && testUntil > now) due = testUntil;
        due = Math.max(now, due);
        // Do not continually postpone an already queued pump on 120 Hz screens.
        if (queuedAt <= due) return;
        main.removeCallbacks(pump);
        queuedAt = due;
        main.postAtTime(pump, due);
    }

    private final Runnable pump = new Runnable() {
        @Override public void run() {
            queuedAt = Long.MAX_VALUE;
            if (closed || !allowed || busy) return;
            long now = SystemClock.uptimeMillis();
            if (source != null && (selectRequested || now >= nextRegistration)) {
                schedule();
                return;
            }
            if (testRequested) {
                testRequested = false;
                submit(Kind.TEST, 0, 0, null);
                return;
            }
            if (now < testUntil) { schedule(); return; }
            testUntil = 0;
            if (pending == null) {
                // The worker owns rgb565 until it has finished. Only a confirmed
                // screen of this same generation may be sent again.
                Kind k = !contentVisible ? Kind.HIDDEN :
                        lastKind == Kind.SCREEN ? Kind.SCREEN : Kind.BLACK;
                submit(k, 0, 0, null);
                return;
            }
            Image image = pending;
            pending = null;
            try {
                Image.Plane plane = image.getPlanes()[0];
                ByteBuffer pixels = plane.getBuffer();
                int row = plane.getRowStride(), step = plane.getPixelStride();
                Rect rect = new Rect(image.getCropRect());
                int bytes = pixels.remaining();
                if (!ScreenPixels.valid(bytes, row, step, rect.left, rect.top, rect.width(), rect.height()))
                    throw new IllegalStateException();
                if (rgba.length < bytes) rgba = new byte[bytes];
                pixels.get(rgba, 0, bytes);
                submit(Kind.SCREEN, row, step, rect);
            } catch (RuntimeException ex) {
                finish(Lang.text("Цей формат зображення не підтримується.", "This image format is not supported."));
            } finally {
                image.close();
            }
        }
    };

    private void submit(final Kind kind, final int row, final int step, final Rect rect) {
        busy = true;
        nextFrame = SystemClock.uptimeMillis() + interval;
        final int version = generation;
        final long since = blackSince;
        worker.execute(new Runnable() {
            @Override public void run() { sendFrame(kind, row, step, rect, version, since); }
        });
    }

    private static final class HttpError extends IOException {
        final int code;
        HttpError(int code) { this.code = code; }
    }

    private String post(String path, byte[] body) throws IOException {
        return post(path, body, generation);
    }

    private String post(String path, byte[] body, int expected) throws IOException {
        boolean leave = SourceProtocol.LEAVE.equals(path);
        if (closed && !leave) throw new IOException();
        HttpURLConnection http = LocalLink.open(this, new URL("http://" + ip + path));
        if (!leave) connection = http;
        try {
            if (closed && !leave) throw new IOException();
            SourceProtocol.configurePost(http, path, pin, source, body.length);
            try (OutputStream out = http.getOutputStream()) {
                if ((closed && !leave) || (SourceProtocol.FRAME.equals(path) && expected != generation)) throw new IOException();
                out.write(body);
            }
            int code = http.getResponseCode();
            if (code < 200 || code >= 300) throw new HttpError(code);
            if (!SourceProtocol.REGISTER.equals(path)) return "";
            byte[] bytes = new byte[2048];
            long deadline = SystemClock.elapsedRealtime() + 4000;
            try (InputStream in = http.getInputStream()) {
                int used = 0;
                while (used < bytes.length && SystemClock.elapsedRealtime() < deadline && !closed) {
                    int n = in.read(bytes, used, bytes.length - used);
                    if (n < 0) return new String(bytes, 0, used, StandardCharsets.UTF_8);
                    used += n;
                }
            }
            throw new IOException();
        } finally {
            if (!leave) connection = null;
            http.disconnect();
        }
    }

    // The same single worker serializes source updates and frames. A static
    // screen also sends these heartbeats, independently of ImageReader events.
    private final Runnable heartbeat = new Runnable() {
        @Override public void run() { schedule(); }
    };

    private void register() {
        final boolean choose = selectRequested;
        selectRequested = false;
        busy = true;
        main.removeCallbacks(heartbeat);
        worker.execute(new Runnable() {
            @Override public void run() {
                boolean grant = false, fatal = false;
                Lang.Message message;
                try {
                    String response = post(SourceProtocol.REGISTER, source.registration);
                    if (choose) {
                        // Only an explicit tap issues a selection. Never replay it on retry.
                        post(SourceProtocol.SELECT, source.identifier);
                        response = post(SourceProtocol.REGISTER, source.registration);
                    }
                    JSONObject value = new JSONObject(response);
                    Object allowedValue = value.get("allowed"), active = value.get("active");
                    Object mode = value.get("mode");
                    if (!(allowedValue instanceof Boolean) || !(active instanceof String)
                            || !(mode instanceof String)) throw new IOException();
                    grant = source.permitted((Boolean)allowedValue, (String)active, (String)mode);
                    message = grant ? new Lang.Message("Телефон вибрано. Відкрийте потрібний застосунок.", "Phone selected. Open the app you want to share.")
                            : "pause".equals(mode) ? new Lang.Message("Показ на паузі. Телефон готовий, кадри не передаються.", "Paused. Phone ready, no frames sent.")
                            : ((String)active).isEmpty() ? new Lang.Message("Телефон готовий. Виберіть джерело показу.", "Phone ready. Choose a display source.")
                            : new Lang.Message("Вибрано інше джерело. Телефон готовий, кадри не передаються.", "Another source is selected. Phone ready, no frames sent.");
                } catch (HttpError ex) {
                    fatal = ex.code == 401 || ex.code == 403;
                    message = fatal ? accessError
                            : new Lang.Message("Годинник не підтвердив вибір. Кадри не передаються. Повторюємо перевірку…", "The clock did not confirm the selection. No frames sent. Checking again…");
                } catch (IOException | JSONException | RuntimeException ex) {
                    message = new Lang.Message("Немає зв’язку з годинником. Кадри не передаються. Перевіряємо Wi-Fi…", "Cannot reach the clock. No frames sent. Checking Wi-Fi…");
                }
                final boolean selected = grant, stop = fatal;
                final Lang.Message text = message;
                main.post(new Runnable() {
                    @Override public void run() {
                        if (closed) return;
                        busy = false;
                        if (stop) { finish(text.value()); return; }
                        if (!setAllowed(selected)) return;
                        if (!selected) status(text);
                        else if (testUntil <= SystemClock.uptimeMillis()) report(lastKind);
                        // A slow registration should not immediately preempt the frame again.
                        nextRegistration = SystemClock.uptimeMillis() + SourceProtocol.INTERVAL;
                        main.postAtTime(heartbeat, nextRegistration);
                        schedule();
                    }
                });
            }
        });
    }

    private Lang.Message screenStatus() {
        int measured = rate.tenths(SystemClock.uptimeMillis());
        if (shownRate != measured) {
            shownRate = measured;
            if (measured == 0) {
                screenMessage = new Lang.Message("Годинник показує екран цього телефона.",
                        "The clock is showing this phone’s screen.");
            } else {
                String fps = (measured / 10) + "." + (measured % 10);
                screenMessage = new Lang.Message("Годинник приймає " + fps.replace('.', ',')
                        + " FPS  ·  Ліміт " + currentCap + " FPS",
                        "Clock receiving " + fps + " FPS  ·  Limit " + currentCap + " FPS");
            }
        }
        return screenMessage;
    }

    private void report(Kind kind) {
        switch (kind) {
            case SCREEN: status(screenStatus()); break;
            case TEST: status(new Lang.Message("Тест кольорів на годиннику. За 4 секунди показ відновиться.", "Color test on the clock. Mirroring resumes in 4 seconds.")); break;
            case BLACK: status(new Lang.Message("Кадр темний. Відкрийте Галерею або виберіть іншу програму замість MiniCast.", "Dark frame. Open Gallery or share another app instead of MiniCast.")); break;
            case HIDDEN: status(new Lang.Message("Вибране вікно приховане. Відкрийте його знову.", "The selected window is hidden. Open it again.")); break;
            default: status(new Lang.Message("Телефон вибрано. Відкрийте потрібний застосунок.", "Phone selected. Open the app you want to share."));
        }
    }

    // Rendered only on the serial worker, never over the last captured pixels.
    private byte[] card(boolean test) {
        // These caches are owned by the frame worker. Never clear them from
        // the preferences listener on the UI thread while an upload is active.
        boolean english = Lang.english();
        if (cardsInEnglish != english) {
            cardsInEnglish = english;
            bars = hint = null;
        }
        if (test && bars != null) return bars;
        if (!test && hint != null) return hint;
        Bitmap image = Bitmap.createBitmap(SIDE, SIDE, Bitmap.Config.ARGB_8888);
        try {
            Canvas c = new Canvas(image);
            Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
            c.drawColor(0xff102538);
            int[] colors = { 0xffff526d, 0xffffce58, 0xff51e69b, 0xff54d4ff, 0xffaa91fa };
            for (int i = 0; i < colors.length; ++i) {
                p.setColor(colors[i]);
                c.drawRect(i * 48, 0, (i+1)*48, test ? 132 : 15, p);
            }
            p.setTextAlign(Paint.Align.CENTER);
            p.setTypeface(Typeface.DEFAULT_BOLD);
            p.setColor(0xff6ef9c4);
            p.setTextSize(19f);
            c.drawText("MiniCast", 120, test ? 166 : 49, p);
            p.setColor(0xffffffff);
            if (test) {
                p.setTextSize(23f);
                c.drawText(english ? "Color test" : "Тест кольорів", 120, 204, p);
            } else {
                p.setTextSize(24f);
                c.drawText(english ? "Open another" : "Відкрийте іншу", 120, 97, p);
                c.drawText(english ? "app" : "програму", 120, 126, p);
                p.setTextSize(17f);
                p.setColor(0xffffce58);
                c.drawText(english ? "Try Gallery" : "Наприклад, Галерею", 120, 166, p);
                p.setColor(0xffbcdaef);
                p.setTextSize(15f);
                c.drawText(english ? "MiniCast is protected" : "Екран MiniCast захищено", 120, 210, p);
            }
            int[] raw = new int[SIDE * SIDE];
            image.getPixels(raw, 0, SIDE, 0, 0, SIDE, SIDE);
            byte[] result = new byte[ScreenPixels.SIZE];
            ScreenPixels.packArgb(raw, result);
            if (test) bars = result; else hint = result;
            return result;
        } finally { image.recycle(); }
    }

    private void sendFrame(Kind kind, int row, int step, Rect rect, final int version, long since) {
        String failure = null;
        try {
            if (rect != null) {
                ScreenPixels.convert(rgba, row, step, rect.left, rect.top, rect.width(), rect.height(), crop, rgb565);
                if (ScreenPixels.blank(rgb565)) {
                    long now = SystemClock.uptimeMillis();
                    if (since < 0) since = now;
                    // Replace old content immediately; a brief fade stays black.
                    kind = now - since < BLANK_MS ? Kind.CHECKING_BLACK : Kind.BLACK;
                }
            }
            if (version == generation && !closed) {
                byte[] body = kind == Kind.SCREEN || kind == Kind.CHECKING_BLACK ? rgb565 : card(kind == Kind.TEST);
                post(SourceProtocol.FRAME, body, version);
            }
        } catch (HttpError ex) {
            if (ex.code == 403 || ex.code == 429) failure = accessError.value();
            else failure = Lang.text("Годинник відхилив кадр (HTTP ", "The clock rejected the frame (HTTP ") + ex.code + ").";
        } catch (IOException | RuntimeException ex) {
            failure = Lang.text("Зв’язок із годинником втрачено. Перевірте Wi-Fi та IP-адресу.", "Lost connection to the clock. Check Wi-Fi and the IP address.");
        }
        final String error = failure;
        final Kind sent = kind;
        final boolean fresh = sent == Kind.SCREEN && rect != null;
        final long darkAt = since;
        main.post(new Runnable() {
            @Override public void run() {
                if (closed) return;
                busy = false;
                if (version != generation) { schedule(); return; }
                if (error != null) {
                    if (source == null) { finish(error); return; }
                    // Revalidate selection before sending any more frames.
                    if (!setAllowed(false)) return;
                    status(new Lang.Message("Кадр не підтверджено. Перевіряємо вибір джерела…", "Frame not confirmed. Checking the selected source…"));
                    main.removeCallbacks(heartbeat);
                    nextRegistration = SystemClock.uptimeMillis() + 1200;
                    main.postAtTime(heartbeat, nextRegistration);
                    schedule();
                    return;
                }
                long now = SystemClock.uptimeMillis();
                // Ignore synthetic cards, keep-alive repeats, old generations
                // and rejected uploads when measuring accepted video frames.
                if (fresh) rate.delivered(now);
                else rate.reset();
                if (sent == Kind.TEST) {
                    testUntil = now + 4000;
                    refreshAt = testUntil;
                } else {
                    lastKind = sent;
                    blackSince = sent == Kind.BLACK || sent == Kind.CHECKING_BLACK ? darkAt : -1;
                    refreshAt = sent == Kind.CHECKING_BLACK ? blackSince + BLANK_MS : now + REFRESH_MS;
                }
                report(sent);
                schedule();
            }
        });
    }

    private void closeReader() {
        if (pending != null) { pending.close(); pending = null; }
        if (reader != null) {
            reader.setOnImageAvailableListener(null, null);
            reader.close();
            reader = null;
        }
    }

    private void finish(String message) {
        if (closed) return;
        boolean leave = running && source != null;
        closed = true;
        invalidateFrames();
        running = false;
        currentAddress = null;
        hasSources = false;
        main.removeCallbacksAndMessages(null);
        if (displays != null && Build.VERSION.SDK_INT < 34) displays.unregisterDisplayListener(rotation);
        if (mirror != null) mirror.release();
        closeReader();
        if (projection != null) {
            projection.unregisterCallback(projectionEvents);
            projection.stop();
        }
        final HttpURLConnection active = connection;
        if (active != null) {
            new Thread(new Runnable() {
                @Override public void run() { active.disconnect(); }
            }, "MiniCast-stop").start();
        }
        if (leave) {
            // A missing final request is handled by the receiver's 15 s TTL.
            worker.execute(new Runnable() {
                @Override public void run() {
                    if (running) return;
                    try { post(SourceProtocol.LEAVE, source.identifier); }
                    catch (IOException | RuntimeException ignored) {}
                }
            });
        }
        worker.shutdown();
        stopForeground(STOP_FOREGROUND_REMOVE);
        publish(message);
        stopSelf();
    }

    @Override public void onDestroy() {
        Lang.preferences(this).unregisterOnSharedPreferenceChangeListener(this);
        finish(Lang.text("Трансляцію зупинено.", "Mirroring stopped."));
        super.onDestroy();
    }
}
