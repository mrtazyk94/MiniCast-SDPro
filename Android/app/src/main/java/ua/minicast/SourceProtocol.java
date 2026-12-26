package ua.minicast;

import java.io.IOException;
import java.net.HttpURLConnection;
import java.nio.charset.StandardCharsets;
import java.security.SecureRandom;

/** Session policy independent of Android screen capture and network discovery. */
final class SourceProtocol {
    static final long INTERVAL = 2200;
    static final int UNKNOWN = 0, LEGACY = 1, SOURCES = 2, OPEN = 3;
    static final String OPEN_HEADER = "00000000";
    static final String REGISTER = "/api/source", SELECT = "/api/select";
    static final String FRAME = "/api/frame", LEAVE = "/api/leave";
    final String id;
    final byte[] identifier, registration;

    SourceProtocol(String id, String name) {
        if (!validId(id) || !validName(name)) throw new IllegalArgumentException();
        this.id = id;
        identifier = id.getBytes(StandardCharsets.US_ASCII);
        registration = (id + "\nandroid\n" + name).getBytes(StandardCharsets.UTF_8);
    }

    static String newId() {
        byte[] bytes = new byte[8];
        new SecureRandom().nextBytes(bytes);
        StringBuilder id = new StringBuilder(16);
        for (byte b : bytes) {
            id.append(Character.forDigit((b & 255) >>> 4, 16));
            id.append(Character.forDigit(b & 15, 16));
        }
        return id.toString();
    }

    static boolean validId(String id) {
        return id != null && id.matches("[0-9a-f]{16}");
    }

    static boolean validName(String name) {
        if (name == null || name.trim().isEmpty() || name.length() > 48) return false;
        for (int i = 0; i < name.length(); ) {
            int cp = name.codePointAt(i);
            if (Character.isISOControl(cp) || cp == 0x2028 || cp == 0x2029 ||
                    (cp >= 0xd800 && cp <= 0xdfff)) return false;
            i += Character.charCount(cp);
        }
        return name.getBytes(StandardCharsets.UTF_8).length <= 48;
    }

    static String defaultName(String model) {
        String s = model == null ? "" : model.trim();
        while (!s.isEmpty() && s.getBytes(StandardCharsets.UTF_8).length > 48)
            s = s.substring(0, s.offsetByCodePoints(s.length(), -1));
        return validName(s) ? s.trim() : "Android";
    }

    static boolean legacy(String version) {
        return version != null && version.matches("0\\.1\\.[0-9]+");
    }

    boolean permitted(boolean allowed, String active, String mode) {
        return allowed && id.equals(active) && ("auto".equals(mode) || "manual".equals(mode));
    }

    // An open panel is explicit. An older clock still requires a user-entered PIN.
    static int detect(Object device, Object side, String version, Object sources, Object faces,
                      Object pinRequired) {
        if (!"MiniCast".equals(device) || !Integer.valueOf(240).equals(side)) return UNKNOWN;
        if (Boolean.TRUE.equals(sources)) {
            if (("0.3.1".equals(version) || "0.3.2".equals(version) || "0.4.0".equals(version))
                    && Boolean.TRUE.equals(faces) && Boolean.FALSE.equals(pinRequired))
                return OPEN;
            return SOURCES;
        }
        return legacy(version) ? LEGACY : UNKNOWN;
    }

    static void configurePost(HttpURLConnection http, String path, String pin,
                              SourceProtocol source, int count) throws IOException {
        if (!FRAME.equals(path) && (source == null ||
            !(REGISTER.equals(path) || SELECT.equals(path) || LEAVE.equals(path))))
            throw new IOException("Непідтримувана команда");
        http.setConnectTimeout(LEAVE.equals(path) ? 1200 : 3000);
        http.setReadTimeout(FRAME.equals(path) ? 7000 : LEAVE.equals(path) ? 1400 : 3500);
        http.setInstanceFollowRedirects(false);
        http.setUseCaches(false);
        http.setDoOutput(true);
        http.setRequestMethod("POST");
        http.setRequestProperty("X-Pin", pin);
        if (source != null && FRAME.equals(path)) http.setRequestProperty("X-Source", source.id);
        http.setRequestProperty("Content-Type", "application/octet-stream");
        http.setRequestProperty("Connection", "close");
        http.setFixedLengthStreamingMode(count);
    }
}
