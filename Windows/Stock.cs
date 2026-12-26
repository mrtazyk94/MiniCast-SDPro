// SD Pro factory interface. Only explicit, rate-limited JPEG snapshots.
// The bridge never accepts a filename, destination path or theme ID from the page.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

internal sealed class Stock
{
    const int MaxReply = 32768;
    static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    static readonly string[] Names = {
        "Classic", "Weather", "Photo", "Dial", "Simple", "Weather forecast", "Flip Clock"
    };
    static readonly Dictionary<string, long> Reservations = new Dictionary<string, long>();
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = MaxReply, RecursionLimit = 8 };
    readonly string ip;
    string name;
    bool attempted;
    string failure = "Годинник не відповідає. Перевірте Wi-Fi та IP-адресу.";

    Stock(string address) { ip = address; }

    internal static string Reject(string message, bool partial = false, string name = null, int retryAfter = 0)
    {
        return new JavaScriptSerializer().Serialize(new {
            ok = false, error = message, partial = partial, name = name, retryAfter = retryAfter
        });
    }

    // All tabs using this bridge share one in-flight reservation per device.
    // Failed preflight checks release it immediately. An uncertain upload counts.
    static int Reserve(string key)
    {
        lock (Reservations)
        {
            long now = Stopwatch.GetTimestamp(), until;
            if (Reservations.TryGetValue(key, out until) && until > now)
            {
                if (until == Int64.MaxValue) return 60;
                return (int)Math.Ceiling((until - now) / (double)Stopwatch.Frequency);
            }
            var expired = new List<string>();
            foreach (var pair in Reservations) if (pair.Value <= now) expired.Add(pair.Key);
            foreach (string old in expired) Reservations.Remove(old);
            Reservations[key] = Int64.MaxValue;
            return 0;
        }
    }

    internal static string Run(string ip, byte[] jpeg, out int status)
    {
        var session = new Stock(ip);
        bool reserved = false;
        status = 200;
        try
        {
            if (jpeg != null)
            {
                status = 400;
                session.failure = "Потрібне коректне зображення JPEG розміром 240 × 240 пікселів.";
                if (!ValidJpeg(jpeg)) return Reject(session.failure);
                int wait = Reserve(ip);
                if (wait != 0)
                {
                    status = 429;
                    return Reject("Зачекайте " + wait + " с перед наступним фото.", false, null, wait);
                }
                reserved = true;
            }
            status = 502;
            session.failure = "Не вдалося прочитати теми годинника. Перевірте Wi-Fi та IP-адресу.";
            bool[] themes = session.ReadThemes();
            session.failure = "Не вдалося прочитати альбом SD Pro. Перевірте з’єднання з годинником.";
            var files = session.ReadAlbum();
            if (jpeg != null)
            {
                session.Upload(jpeg, files);
                status = 200;
                return session.json.Serialize(new {
                    ok = true, name = session.name, photo = true, enabled = true
                });
            }
            status = 200;
            return session.json.Serialize(new {
                stock = true, photos = files.Count, photo = themes[2], classic = themes[0]
            });
        }
        catch (Exception ex)
        {
            if (session.attempted)
            {
                status = 502;
                return Reject(session.failure, true, session.name, 60);
            }
            if (ex is InvalidDataException && status != 400) status = 409;
            return Reject(session.failure);
        }
        finally
        {
            if (reserved)
            {
                lock (Reservations)
                {
                    if (session.attempted) Reservations[ip] = Stopwatch.GetTimestamp() + 60L * Stopwatch.Frequency;
                    else Reservations.Remove(ip);
                }
            }
        }
    }

    // Bound the JPEG dimensions before invoking GDI+ and then validate the
    // actual image. A file extension or Content-Type alone is insufficient.
    static bool ValidJpeg(byte[] data)
    {
        int end = data.Length;
        if (end < 16 || end > 96 * 1024 || data[0] != 255 || data[1] != 216 ||
            data[end-2] != 255 || data[end-1] != 217) return false;
        int p = 2;
        bool frame = false, scan = false;
        while (p + 4 < end)
        {
            if (data[p++] != 255) return false;
            while (p < end && data[p] == 255) p++;
            if (p + 2 >= end) return false;
            int marker = data[p++], n = (data[p] << 8) + data[p+1];
            if (n < 2 || p + n > end - 2) return false;
            if (marker == 0xda) { scan = true; break; }
            if (marker >= 0xc0 && marker <= 0xcf && marker != 0xc4 && marker != 0xc8 && marker != 0xcc)
            {
                if (frame || n < 8 || data[p+2] != 8 || data[p+3] != 0 || data[p+4] != 240 ||
                    data[p+5] != 0 || data[p+6] != 240) return false;
                frame = true;
            }
            p += n;
        }
        if (!frame || !scan) return false;
        using (var memory = new MemoryStream(data, false))
        using (var image = Image.FromStream(memory, false, true))
            return image.RawFormat.Guid == ImageFormat.Jpeg.Guid && image.Width == 240 && image.Height == 240;
    }

    sealed class Photo
    {
        public int Size;
        public bool Enabled;
    }

    static void Check(bool ok)
    {
        if (!ok) throw new InvalidDataException();
    }

    bool[] ReadThemes()
    {
        string text = Exchange("/theme/list");
        if (!attempted) failure = "Сім тем SD Pro не підтверджено. Перевірте модель і режим годинника.";
        var data = json.DeserializeObject(text) as Dictionary<string, object>;
        Check(data != null && data.ContainsKey("themes") && data.ContainsKey("interval") && data["interval"] is int);
        var themes = data["themes"] as object[];
        Check(themes != null && themes.Length == Names.Length);
        bool[] enabled = new bool[Names.Length], seen = new bool[Names.Length];
        foreach (object item in themes)
        {
            var theme = item as Dictionary<string, object>;
            Check(theme != null && theme.ContainsKey("id") && theme["id"] is int &&
                  theme.ContainsKey("name") && theme.ContainsKey("enabled") && theme["enabled"] is bool);
            int id = (int)theme["id"];
            Check(id >= 0 && id < Names.Length && !seen[id] && (theme["name"] as string) == Names[id]);
            seen[id] = true;
            enabled[id] = (bool)theme["enabled"];
        }
        return enabled;
    }

    Dictionary<string, Photo> ReadAlbum()
    {
        string text = Exchange("/photo/list");
        if (!attempted) failure = "Годинник повернув невідомий формат альбому. Фото не надіслано.";
        var data = json.DeserializeObject(text) as Dictionary<string, object>;
        Check(data != null && data.ContainsKey("files") && data.ContainsKey("interval") && data["interval"] is int);
        var files = data["files"] as object[];
        Check(files != null);
        var album = new Dictionary<string, Photo>(StringComparer.OrdinalIgnoreCase);
        foreach (object item in files)
        {
            var entry = item as Dictionary<string, object>;
            Check(entry != null && entry.ContainsKey("name") && entry["name"] is string &&
                  entry.ContainsKey("size") && entry["size"] is int && (int)entry["size"] >= 0 &&
                  entry.ContainsKey("enabled") && entry["enabled"] is bool);
            string key = (string)entry["name"];
            if (key.StartsWith("/photo/", StringComparison.Ordinal)) key = key.Substring(7);
            else if (key.StartsWith("/", StringComparison.Ordinal)) key = key.Substring(1);
            Check(key.Length > 0 && key.IndexOfAny(new[] {'/', '\\', '\0'}) < 0 && !album.ContainsKey(key));
            album.Add(key, new Photo { Size = (int)entry["size"], Enabled = (bool)entry["enabled"] });
        }
        return album;
    }

    Photo Verify(int size)
    {
        var album = ReadAlbum();
        Photo entry;
        Check(album.TryGetValue(name, out entry) && entry.Size == size);
        return entry;
    }

    void Upload(byte[] jpeg, Dictionary<string, Photo> existing)
    {
        do { name = "mc" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".jpg"; }
        while (existing.ContainsKey(name));
        failure = "Не вдалося під’єднатися для надсилання фото. Перевірте мережу.";
        Exchange("/photo/upload", jpeg);
        failure = "Файл надіслано, але його ім’я та розмір в альбомі не підтверджено. Перевірте альбом вручну.";
        Photo saved = Verify(jpeg.Length);
        if (!saved.Enabled)
        {
            failure = "Фото збережено. Не вдалося підтвердити його ввімкнення в альбомі.";
            Exchange("/photo/toggle?name=" + name + "&state=1");
            Check(Verify(jpeg.Length).Enabled);
        }
        failure = "Фото збережено й увімкнено. Не вдалося перевірити тему Photo.";
        if (!ReadThemes()[2])
        {
            failure = "Фото збережено й увімкнено. Відкрийте налаштування годинника та перевірте тему Photo.";
            Exchange("/theme/toggle?id=2&state=1");
            Check(ReadThemes()[2]);
        }
    }

    // One direct IPv4 connection per operation. No redirect, retry or HTTP
    // proxy, even when the factory API uses GET for changes. HTTP/1.0 requests
    // a plain response ended by Content-Length or by closing the connection.
    string Exchange(string path, byte[] jpeg = null)
    {
        using (var socket = new TcpClient(AddressFamily.InterNetwork))
        {
            socket.SendTimeout = 7000;
            socket.ReceiveTimeout = jpeg == null ? 4500 : 10000;
            IAsyncResult connecting = socket.BeginConnect(IPAddress.Parse(ip), 80, null, null);
            using (WaitHandle ready = connecting.AsyncWaitHandle)
            {
                if (!ready.WaitOne(4000)) throw new IOException();
                socket.EndConnect(connecting);
            }
            using (var stream = new BufferedStream(socket.GetStream(), 4096))
            {
                string headers = (jpeg == null ? "GET " : "POST ") + path + " HTTP/1.0\r\nHost: " + ip +
                                 "\r\nConnection: close\r\nCache-Control: no-cache\r\n";
                if (jpeg == null) Write(stream, headers + "\r\n");
                else
                {
                    string boundary = "----MiniCast" + Guid.NewGuid().ToString("N");
                    string start = "--" + boundary + "\r\nContent-Disposition: form-data; name=\"file\"; filename=\"" +
                                   name + "\"\r\nContent-Type: image/jpeg\r\n\r\n";
                    string end = "\r\n--" + boundary + "--\r\n";
                    int length = start.Length + jpeg.Length + end.Length;
                    headers += "Content-Type: multipart/form-data; boundary=" + boundary + "\r\nContent-Length: " +
                               length.ToString(CultureInfo.InvariantCulture) + "\r\n\r\n";
                    attempted = true;
                    failure = "Годинник не підтвердив завантаження. Перевірте альбом перед наступною спробою.";
                    Write(stream, headers + start);
                    stream.Write(jpeg, 0, jpeg.Length);
                    Write(stream, end);
                }
                stream.Flush();
                return Response(stream);
            }
        }
    }

    static void Write(Stream stream, string text)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(text);
        stream.Write(bytes, 0, bytes.Length);
    }

    static string Response(Stream stream)
    {
        var elapsed = Stopwatch.StartNew();
        var header = new StringBuilder();
        while (true)
        {
            if (header.Length >= 8192 || elapsed.ElapsedMilliseconds > 11000) throw new IOException();
            int c = stream.ReadByte();
            if (c < 0) throw new IOException();
            header.Append((char)c);
            int n = header.Length;
            if (n >= 4 && c == 10 && header[n-2] == 13 && header[n-3] == 10 && header[n-4] == 13) break;
        }
        string[] lines = header.ToString().Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0) throw new IOException();
        string[] parts = lines[0].Split(' ');
        if (parts.Length < 2 || (parts[0] != "HTTP/1.0" && parts[0] != "HTTP/1.1") ||
            (parts[1] != "200" && parts[1] != "201" && parts[1] != "204")) throw new IOException();
        int length = -1;
        for (int i = 1; i < lines.Length; i++)
        {
            int colon = lines[i].IndexOf(':');
            if (colon <= 0) throw new IOException();
            string key = lines[i].Substring(0, colon).Trim().ToLowerInvariant();
            if (key == "transfer-encoding" || key == "content-encoding" || key == "location") throw new IOException();
            if (key == "content-length" && (length >= 0 || !Int32.TryParse(lines[i].Substring(colon + 1).Trim(),
                NumberStyles.None, CultureInfo.InvariantCulture, out length) || length < 0 || length > MaxReply))
                throw new IOException();
        }
        byte[] data = new byte[MaxReply + 1];
        int count = 0;
        while (count != length)
        {
            if (count > MaxReply || elapsed.ElapsedMilliseconds > 11000) throw new IOException();
            int n = stream.Read(data, count, (length < 0 ? data.Length : length) - count);
            if (n == 0) break;
            count += n;
        }
        if (count > MaxReply || (length >= 0 && count != length)) throw new IOException();
        return Utf8.GetString(data, 0, count);
    }
}
