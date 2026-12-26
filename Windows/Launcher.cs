// MiniCast desktop bridge. Build with Start.cmd (.NET Framework, C# 5).
// Only the local page may forward requests to the fixed device endpoints below.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Net.Sockets;
using System.Text;
using System.Threading;

internal static class Launcher
{
    const int MaxHeaders = 8192, MaxReply = 32768, FrameSize = 240 * 240 * 2;
    static readonly Encoding Ascii = Encoding.ASCII;
    static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    static readonly SemaphoreSlim Slots = new SemaphoreSlim(8);
    static byte[] page;
    static string host, origin;

    static int Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            if (args.Length < 1 || !File.Exists(args[0]))
            {
                Console.Error.WriteLine("Розпакуйте весь архів MiniCast. Не знайдено web\\index.html.");
                return 1;
            }
            page = Utf8.GetBytes(File.ReadAllText(args[0], Utf8));
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.ExclusiveAddressUse = true;
            listener.Start();
            host = listener.LocalEndpoint.ToString();
            origin = "http://" + host;
            Console.WriteLine("MiniCast   " + origin + "/");
            Console.WriteLine("Щоб зупинити панель, закрийте це вікно або натисніть Ctrl+C.");
            if (Array.IndexOf(args, "--no-browser") < 0)
            {
                try { Process.Start(new ProcessStartInfo(origin + "/") { UseShellExecute = true }); }
                catch { Console.WriteLine("Відкрийте в браузері адресу вище."); }
            }
            while (true)
            {
                Slots.Wait();
                var client = listener.AcceptTcpClient();
                ThreadPool.QueueUserWorkItem(Serve, client);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("MiniCast — " + ex.Message);
            return 1;
        }
    }

    static void Serve(object state)
    {
        try
        {
            using (var client = (TcpClient)state)
            {
                client.ReceiveTimeout = 5000;
                client.SendTimeout = 5000;
                client.NoDelay = true;
                using (var stream = client.GetStream())
                {
                    try { Handle(stream); }
                    catch (InvalidDataException) { Error(stream, 400); }
                    // On early rejections Windows may reset a connection with unread
                    // input. Let the browser receive the error before disposal.
                    client.Client.Shutdown(SocketShutdown.Send);
                    if (stream.DataAvailable)
                    {
                        byte[] discard = new byte[4096];
                        int left = FrameSize + MaxHeaders;
                        while (left > 0 && stream.DataAvailable)
                        {
                            int n = stream.Read(discard, 0, Math.Min(left, discard.Length));
                            if (n == 0) break;
                            left -= n;
                        }
                    }
                }
            }
        }
        catch (IOException) { }        // Browser cancelled the request or timed out.
        catch (SocketException) { }
        finally { Slots.Release(); }
    }

    // Read the headers in blocks. Any payload bytes received with the last
    // header block stay in the buffer and must become the start of the frame.
    static void Handle(NetworkStream stream)
    {
        byte[] buf = new byte[MaxHeaders];
        int used = 0, start = 0;
        var elapsed = Stopwatch.StartNew();
        while (start == 0)
        {
            if (used == buf.Length || elapsed.ElapsedMilliseconds > 5000) throw new InvalidDataException();
            int n = stream.Read(buf, used, buf.Length - used);
            if (n == 0) return;
            int check = Math.Max(3, used);
            used += n;
            for (int i = check; i < used; i++)
            {
                if (buf[i - 3] == 13 && buf[i - 2] == 10 && buf[i - 1] == 13 && buf[i] == 10)
                {
                    start = i + 1;
                    break;
                }
            }
        }
        string[] lines = Ascii.GetString(buf, 0, start - 4).Split(new[] { "\r\n" }, StringSplitOptions.None);
        string[] req = lines[0].Split(' ');
        if (req.Length != 3 || (req[2] != "HTTP/1.1" && req[2] != "HTTP/1.0")) throw new InvalidDataException();
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < lines.Length; i++)
        {
            int pos = lines[i].IndexOf(':');
            if (pos <= 0) throw new InvalidDataException();
            string key = lines[i].Substring(0, pos);
            if (key.Trim() != key || headers.ContainsKey(key)) throw new InvalidDataException();
            headers[key] = lines[i].Substring(pos + 1).Trim();
        }

        string value;
        bool post = req[0] == "POST";
        if (!headers.TryGetValue("Host", out value) || value != host ||
            (headers.TryGetValue("Origin", out value) ? value != origin : post))
        {
            Error(stream, 403);
            return;
        }
        if (!post && req[0] != "GET") { Error(stream, 405); return; }
        if (headers.ContainsKey("Transfer-Encoding") || headers.ContainsKey("Expect"))
            throw new InvalidDataException();
        int length = 0;
        if (headers.TryGetValue("Content-Length", out value) &&
            !Int32.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out length))
            throw new InvalidDataException();
        if (!post && length != 0) throw new InvalidDataException();
        if (req[1] == "/" && !post) { Reply(stream, 200, page, true); return; }
        if (headers.TryGetValue("Sec-Fetch-Site", out value) && value != "same-origin")
        {
            Error(stream, 403);
            return;
        }
        if (req[1] == "/pc/metrics")
        {
            if (post) { Error(stream, 405); return; }
            string metrics;
            try { metrics = Metrics.Json(); }
            catch (Exception) { Error(stream, 503); return; }
            Reply(stream, 200, Utf8.GetBytes(metrics), false);
            return;
        }

        string[] parts = req[1].Split('/');
        if (parts.Length != 5 || parts[0] != "" || parts[1] != "device" || !IsPrivateAddress(parts[2]))
        {
            Error(stream, 404);
            return;
        }
        string path = "/" + parts[3] + "/" + parts[4];
        bool snapshot = path == "/stock/snapshot";
        int minimum, maximum;
        switch (path)
        {
            case "/stock/info": minimum = maximum = 0; break;
            case "/stock/snapshot": minimum = 1; maximum = 96 * 1024; break;
            case "/api/info": case "/theme/list": minimum = maximum = 0; break;
            case "/api/frame": minimum = maximum = FrameSize; break;
            case "/api/source": minimum = 22; maximum = 69; break;
            case "/api/select": case "/api/leave": minimum = maximum = 16; break;
            case "/api/clock": minimum = maximum = 4; break;
            case "/api/brightness": minimum = 1; maximum = 3; break;
            case "/api/home": minimum = maximum = 1; break;
            default: Error(stream, 404); return;
        }
        if (post != (maximum > 0)) { Error(stream, 405); return; }
        string sourceId;
        if (headers.TryGetValue("X-Source", out sourceId) &&
            (path != "/api/frame" || !ValidId(sourceId))) throw new InvalidDataException();
        if (snapshot)
        {
            if (!headers.TryGetValue("X-Action", out value) || value != "snapshot" ||
                headers.ContainsKey("X-Pin"))
            {
                Reply(stream, 403, Utf8.GetBytes(Stock.Reject("Для фото потрібна окрема команда надсилання.")), false);
                return;
            }
            if (!headers.TryGetValue("Content-Type", out value) ||
                !String.Equals(value, "image/jpeg", StringComparison.OrdinalIgnoreCase) ||
                length < minimum || length > maximum)
            {
                Reply(stream, 400, Utf8.GetBytes(Stock.Reject("Потрібне зображення JPEG до 96 КіБ.")), false);
                return;
            }
        }
        if (length < minimum || length > maximum || used - start > length) throw new InvalidDataException();
        string pin = null;
        if (post && !snapshot && (!headers.TryGetValue("X-Pin", out pin) || pin.Length != 8 || !Digits(pin)))
        {
            Error(stream, 403);
            return;
        }
        byte[] payload = new byte[length];
        int filled = used - start;
        Buffer.BlockCopy(buf, start, payload, 0, filled);
        while (filled < length)
        {
            if (elapsed.ElapsedMilliseconds > 5000) throw new InvalidDataException();
            int n = stream.Read(payload, filled, length - filled);
            if (n == 0) return;
            filled += n;
        }
        if (snapshot || path == "/stock/info")
        {
            int code;
            string json = Stock.Run(parts[2], snapshot ? payload : null, out code);
            Reply(stream, code, Utf8.GetBytes(json), false);
            return;
        }
        if (path == "/api/source")
        {
            string name;
            // 16 ASCII hex digits, LF, the literal client type "web", LF, 1..48 bytes.
            if (!ValidId(Ascii.GetString(payload, 0, 16)) || Ascii.GetString(payload, 16, 5) != "\nweb\n")
                throw new InvalidDataException();
            try { name = Utf8.GetString(payload, 21, length - 21); }
            catch (DecoderFallbackException) { throw new InvalidDataException(); }
            if (String.IsNullOrWhiteSpace(name)) throw new InvalidDataException();
            foreach (char c in name) if (Char.IsControl(c)) throw new InvalidDataException();
        }
        else if (path == "/api/select" || path == "/api/leave")
        {
            if (!ValidId(Ascii.GetString(payload))) throw new InvalidDataException();
        }
        else if (post && length != FrameSize && !Digits(Ascii.GetString(payload))) throw new InvalidDataException();
        Forward(stream, "http://" + parts[2] + ":80" + path, pin, payload, sourceId);
    }

    static bool ValidId(string id)
    {
        if (id == null || id.Length != 16) return false;
        foreach (char c in id)
            if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f')) return false;
        return true;
    }

    static bool Digits(string s)
    {
        foreach (char c in s) if (c < '0' || c > '9') return false;
        return s.Length > 0;
    }

    static bool IsPrivateAddress(string address)
    {
        string[] parts = address.Split('.');
        if (parts.Length != 4) return false;
        byte[] bytes = new byte[4];
        for (int i = 0; i < 4; i++)
        {
            string s = parts[i];
            if (s.Length > 3 || !Digits(s) || (s.Length > 1 && s[0] == '0') ||
                !Byte.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out bytes[i])) return false;
        }
        return bytes[0] == 10 || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
               || (bytes[0] == 192 && bytes[1] == 168);
    }

    static void Forward(NetworkStream stream, string url, string pin, byte[] payload, string sourceId)
    {
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.Proxy = null;
        request.UseDefaultCredentials = false;
        request.AllowAutoRedirect = false;
        request.KeepAlive = false;
        request.Timeout = 7000;
        request.ReadWriteTimeout = 5000;
        request.MaximumResponseHeadersLength = 8;
        request.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
        request.ServicePoint.Expect100Continue = false;
        request.ServicePoint.UseNagleAlgorithm = false;
        int status;
        byte[] result;
        try
        {
            if (pin != null)
            {
                request.Method = "POST";
                request.Headers["X-Pin"] = pin;
                if (sourceId != null) request.Headers["X-Source"] = sourceId;
                request.ContentType = "application/octet-stream";
                request.ContentLength = payload.Length;
                using (var output = request.GetRequestStream()) output.Write(payload, 0, payload.Length);
            }
            HttpWebResponse response;
            try { response = (HttpWebResponse)request.GetResponse(); }
            catch (WebException ex)
            {
                response = ex.Response as HttpWebResponse;
                if (response == null) throw;
            }
            using (response)
            using (var input = response.GetResponseStream())
            using (var memory = new MemoryStream())
            {
                status = (int)response.StatusCode;
                if (response.ContentLength > MaxReply) throw new IOException();
                byte[] buf = new byte[2048];
                var elapsed = Stopwatch.StartNew();
                int n;
                while ((n = input.Read(buf, 0, buf.Length)) != 0)
                {
                    if (memory.Length + n > MaxReply || elapsed.ElapsedMilliseconds > 7000) throw new IOException();
                    memory.Write(buf, 0, n);
                }
                result = memory.ToArray();
            }
        }
        catch (WebException ex)
        {
            Error(stream, ex.Status == WebExceptionStatus.Timeout ? 504 : 502);
            return;
        }
        catch (IOException) { Error(stream, 502); return; }
        finally { request.Abort(); }
        // Never relay Location, Set-Cookie or active content from another host.
        Reply(stream, status, result, false);
    }

    static void Error(NetworkStream stream, int code)
    {
        Reply(stream, code, Ascii.GetBytes("{\"error\":\"bridge_" + code + "\"}"), false);
    }

    static void Reply(NetworkStream stream, int code, byte[] payload, bool html)
    {
        string headers = "HTTP/1.1 " + code + (code == 200 ? " OK" : " MiniCast") + "\r\n"
            + "Connection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\n"
            + "X-Frame-Options: DENY\r\nCross-Origin-Resource-Policy: same-origin\r\n"
            + "Content-Security-Policy: frame-ancestors 'none'; base-uri 'none'; object-src 'none'\r\n"
            + "Referrer-Policy: same-origin\r\nContent-Type: "
            + (html ? "text/html" : "application/json") + "; charset=utf-8\r\n"
            + "Content-Length: " + payload.Length + "\r\n\r\n";
        byte[] bytes = Ascii.GetBytes(headers);
        stream.Write(bytes, 0, bytes.Length);
        stream.Write(payload, 0, payload.Length);
    }
}
