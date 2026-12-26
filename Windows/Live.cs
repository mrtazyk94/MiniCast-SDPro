using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using CancellationToken = System.Threading.CancellationToken;
using CancellationTokenSource = System.Threading.CancellationTokenSource;

internal sealed partial class Live : Form
{
    const string AccessPoint = "192.168.4.1";
    const string LegacyVersion = "0.1.1", MultiVersion = "0.2.0", FacesVersion = "0.3.0", PublicVersion = "0.3.1";
    const string LayoutVersion = "0.3.2", BoardVersion="0.4.0";
    static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    static readonly Color Ink = Color.FromArgb(16, 42, 47);
    static readonly Color Green = Color.FromArgb(0, 109, 91);
    static readonly Color Paper = Color.FromArgb(243, 246, 245);
    static readonly Color Muted = Color.FromArgb(78, 101, 108);
    readonly PictureBox preview = new PictureBox();
    readonly CastSession cast = new CastSession();
    readonly CastPace pace = new CastPace();
    readonly Button castButton = new Button { Enabled=false,UseMnemonic=false };
    readonly Button language = new Button();
    readonly Func<Dictionary<string,object>> readMetrics;
    CancellationTokenSource castCancel;
    string normalTitle, castHost, castUnit;
    readonly Label caption = new Label(), count = new Label(), state = new Label(), thermals = new Label();
    readonly Label addressCaption = new Label();
    readonly LinkLabel targetLabel = new LinkLabel { UseMnemonic=false };
    readonly TextBox entry = new TextBox(), address = new TextBox(), pcName = new TextBox();
    readonly Button toggle = new Button(), takeOver = new Button(), sources = new Button(), saveName = new Button();
    readonly ContextMenuStrip sourceMenu = new ContextMenuStrip();
    readonly Timer timer = new Timer();
    readonly Timer localRefresh = new Timer { Interval=1000 };
    int lastDraw;
    string pin, host, unit;
    CancellationTokenSource session;
    volatile bool playing, closing;
    bool busy;
    long confirmed;
    static LocalPair.Data ownClock;
    bool automatic;
    string designPath;
    DeskBook book;
    DeskSelection clockSelection = DeskSelection.Local;
    readonly Button edit = new Button();
    Profile profile;
    string command;
    int failures;
    bool multi, faces, needPin, publicClock, pcLayouts;
    ClockPanel panel;
    bool offered, pendingStart;

    internal static bool ValidId(string id)
    {
        if (id == null || id.Length != 16) return false;
        foreach (char c in id) if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
        return true;
    }

    internal static bool ValidName(string value)
    {
        if (String.IsNullOrWhiteSpace(value) || value.Length > 48) return false;
        foreach (char c in value)
            if (char.IsControl(c) || c == '\u2028' || c == '\u2029' ||
                Char.GetUnicodeCategory(c) == UnicodeCategory.Format) return false;
        try { return Utf8.GetByteCount(value) <= 48; }
        catch (EncoderFallbackException) { return false; }
    }

    // This file contains only the public source ID and its display name.
    internal sealed class Profile
    {
        readonly string file;
        public readonly string Id;
        public string Name { get; private set; }

        Profile(string path, string id, string name) { file = path; Id = id; Name = name; }

        static Profile Read(string path)
        {
            if (!File.Exists(path)) return null;
            if (new FileInfo(path).Length > 256) throw new InvalidDataException();
            string[] lines = File.ReadAllLines(path, Utf8);
            if (lines.Length != 2 || !ValidId(lines[0]) || !ValidName(lines[1])) throw new InvalidDataException();
            return new Profile(path, lines[0], lines[1]);
        }

        public static Profile Open(string folder, string defaultName)
        {
            if (String.IsNullOrEmpty(folder)) throw new IOException();
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "live-source-v1.txt");
            Profile existing = Read(path);
            if (existing != null) return existing;
            var bytes = new byte[8];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            string id = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
            string name = ValidName(defaultName) ? defaultName : UiLang.T("Мій ПК");
            var created = new Profile(path, id, name);
            try { created.Save(name, true); }
            catch (IOException)
            {
                existing = Read(path); // A second instance may have finished first.
                if (existing == null) throw;
                return existing;
            }
            return created;
        }

        public void Rename(string name) { Save(name, false); }

        void Save(string name, bool create)
        {
            if (!ValidName(name)) throw new ArgumentException();
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, Id + "\n" + name, Utf8);
                if (create) File.Move(temp, file);
                else File.Replace(temp, file, null);
                Name = name;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }

    [STAThread]
    public static void Main(string[] args)
    {
        UiLang.Start(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        bool designMode=args.Length==1 && args[0]=="--design";
        if (designMode) args=new string[0];
        string secret = null, destination;
        bool paired;
        bool validArguments = Options(args, out paired, out destination);
        if (validArguments && paired)
        {
            try { secret = Console.ReadLine(); }
            catch (IOException) { }
        }
        ownClock=LocalPair.Read();
        if(args.Length==0 && ownClock!=null) {
            // Start the UI immediately. The worker checks both model and paired identity before any POST.
            destination=ownClock.address;
            secret=ownClock.lanPin;
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using (var app = new Live(Valid(secret) ? secret : null, validArguments ? destination : "", args.Length==0 && ownClock!=null))
        {
            secret = null;
            app.offered=designMode;
            if (designMode) app.Shown += delegate { app.BeginInvoke(new Action(app.OpenEditor)); };
            Application.Run(app);
        }
    }

    internal static bool Options(string[] args, out bool paired, out string destination)
    {
        paired = false;
        destination = AccessPoint;
        bool specified = false;
        for (int i = 0; i < args.Length; i++)
        {
            if (!paired && args[i] == "--paired") paired = true;
            else if (!specified && args[i] == "--ip" && i + 1 < args.Length)
            {
                destination = args[++i];
                specified = true;
                if (!PrivateAddress(destination)) return false;
            }
            else return false;
        }
        return true;
    }

    internal static bool PrivateAddress(string value)
    {
        IPAddress ip;
        if (String.IsNullOrEmpty(value) || value.Length > 15 || !IPAddress.TryParse(value, out ip) ||
            ip.AddressFamily != AddressFamily.InterNetwork || ip.ToString() != value) return false;
        var bytes = ip.GetAddressBytes();
        return bytes[0] == 10 || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
               (bytes[0] == 192 && bytes[1] == 168);
    }

    static bool Valid(string s)
    {
        if (s == null || s.Length != 8) return false;
        foreach (char c in s) if (c < '0' || c > '9') return false;
        return true;
    }

    static string Temp(Dictionary<string, object> values, string name)
    {
        object n;
        if (!values.TryGetValue(name, out n) || n == null) return "—";
        double temp = Convert.ToDouble(n);
        return temp >= -20 && temp <= 150 ? temp.ToString("0", CultureInfo.InvariantCulture) : "—";
    }

    internal static Bitmap Dashboard(string json, DateTime local)
    {
        var values = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json);
        return DashboardArt.Render(DeskDesign.Default(0), values, local);
    }

    internal static byte[] Rgb565(Bitmap bmp)
    {
        if (bmp.Width != 240 || bmp.Height != 240) throw new ArgumentException();
        var data = bmp.LockBits(new Rectangle(0, 0, 240, 240), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var buffer = new byte[240 * 240 * 2];
        try
        {
            int j = 0;
            var row = new byte[240 * 4];
            for (int y = 0; y < 240; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, data.Stride * y), row, 0, row.Length);
                for (int x = 0; x < row.Length; x += 4)
                {
                    int b = row[x], g = row[x + 1], r = row[x + 2];
                    buffer[j++] = (byte)((r & 248) | (g >> 5));
                    buffer[j++] = (byte)(((g & 28) << 3) | (b >> 3));
                }
            }
        }
        finally { bmp.UnlockBits(data); }
        return buffer;
    }

    internal static IPAddress AccessPointAdapter()
    {
        byte[] subnet = IPAddress.Parse(AccessPoint).GetAddressBytes();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.NetworkInterfaceType != NetworkInterfaceType.Wireless80211 ||
                nic.OperationalStatus != OperationalStatus.Up ||
                nic.GetPhysicalAddress().GetAddressBytes().Length != 6 ||
                nic.Description.IndexOf("Virtual", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            var info = nic.GetIPProperties();
            bool gateway = false;
            foreach (var g in info.GatewayAddresses) if (g.Address.ToString() == AccessPoint) gateway = true;
            if (!gateway) continue;
            foreach (var u in info.UnicastAddresses)
            {
                if (u.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                byte[] a = u.Address.GetAddressBytes();
                if (a[0] == subnet[0] && a[1] == subnet[1] && a[2] == subnet[2] &&
                    a[3] >= 2 && a[3] <= 254) return u.Address;
            }
        }
        throw new InvalidOperationException();
    }

    internal static string Exchange(string destination, IPAddress local, byte[] frame, string code)
    {
        return Exchange(destination, local, frame == null ? "/api/info" : "/api/frame", frame, code, null, CancellationToken.None);
    }

    internal static string Exchange(string destination, IPAddress local, string path, byte[] body, string code, string sourceId, CancellationToken cancel, bool openProtocol = false)
    {
        cancel.ThrowIfCancellationRequested();
        if (!PrivateAddress(destination)) throw new InvalidDataException();
        bool send = body != null, frame = path == "/api/frame";
        if (!send && path != "/api/info") throw new InvalidDataException();
        if (send && !frame && path != "/api/source" && path != "/api/sources" && path != "/api/select" && path != "/api/leave")
            throw new InvalidDataException();
        var req = (HttpWebRequest)WebRequest.Create("http://" + destination + path);
        req.Proxy = null;
        req.AllowAutoRedirect = false;
        req.KeepAlive = false;
        req.UseDefaultCredentials = false;
        req.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
        req.Timeout = 3800;
        req.ReadWriteTimeout = 3800;
        req.ServicePoint.Expect100Continue = false;
        req.ServicePoint.BindIPEndPointDelegate = delegate(ServicePoint s, IPEndPoint remote, int retry)
        {
            if (retry > 0 || remote.Port != 80 || remote.Address.ToString() != destination) throw new IOException();
            return local == null ? null : new IPEndPoint(local, 0);
        };
        using (cancel.Register(req.Abort))
        {
        cancel.ThrowIfCancellationRequested();
        if (send)
        {
            if (!Valid(code) || (frame ? body.Length != 115200 : body.Length < 1 || body.Length > 72))
                throw new InvalidDataException();
            req.Method = "POST";
            req.ContentType = frame ? "application/octet-stream" : "text/plain; charset=utf-8";
            req.AllowWriteStreamBuffering = false;
            req.ContentLength = body.Length;
            if (openProtocol) req.Headers["X-MiniCast"] = "1";
            else req.Headers["X-Pin"] = code;
            if (sourceId != null)
            {
                if (!frame || !ValidId(sourceId)) throw new InvalidDataException();
                req.Headers["X-Source"] = sourceId;
            }
            using (var output = req.GetRequestStream()) output.Write(body, 0, body.Length);
        }
        using (var reply = (HttpWebResponse)req.GetResponse())
        {
            if (reply.StatusCode != HttpStatusCode.OK) throw new InvalidDataException();
            using (var stream = new StreamReader(reply.GetResponseStream(), Utf8, false))
            {
                var chars = new char[path == "/api/sources" || path == "/api/select" ? 8192 : 2048];
                int n = stream.ReadBlock(chars, 0, chars.Length);
                if (n == chars.Length) throw new InvalidDataException();
                return new string(chars, 0, n);
            }
        }
        }
    }

    static bool PinFree(object version)
    {
        return object.Equals(version, PublicVersion) || object.Equals(version, LayoutVersion) || object.Equals(version,BoardVersion);
    }

    static bool SourceProtocol(object version)
    {
        return object.Equals(version, MultiVersion) || object.Equals(version, FacesVersion) ||
               PinFree(version);
    }

    internal static bool IsClock(string json, bool direct)
    {
        var data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
        return data != null && data.ContainsKey("device") && object.Equals(data["device"], "MiniCast")
            && data.ContainsKey("side") && object.Equals(data["side"], 240)
            && data.ContainsKey("version") && (object.Equals(data["version"], LegacyVersion) ||
                (SourceProtocol(data["version"]) && data.ContainsKey("sources") && object.Equals(data["sources"], true)
                 && data.ContainsKey("unit") && data["unit"] is string && !String.IsNullOrEmpty((string)data["unit"])))
            && (!PinFree(data["version"]) ||
               (data.ContainsKey("pinRequired") && object.Equals(data["pinRequired"], false)))
            && data.ContainsKey("mode") && object.Equals(data["mode"], direct ? "ap" : "lan");
    }

    internal sealed class Source
    {
        public string id {get;set;}
        public string kind {get;set;}
        public string name {get;set;}
    }
    internal sealed class State
    {
        public bool? allowed {get;set;}
        public string active {get;set;}
        public string mode {get;set;}
        public Source[] sources {get;set;}
        public object layout {get;set;}
        public object game {get;set;}
    }
    internal sealed class Cycle
    {
        internal bool Multi, Faces, Sent, Fatal, Retry, NeedPin, Public, PcLayouts;
        internal DeskSelection Selection = DeskSelection.Local;
        internal State Status, List;
        internal string Message, Host, Unit;
    }
    internal delegate string Request(string path, byte[] body, string sourceId);

    internal static State ReadState(string json, bool list)
    {
        var state = new JavaScriptSerializer().Deserialize<State>(json);
        if (state == null || (state.mode != "auto" && state.mode != "manual" && state.mode != "pause") ||
            state.active == null || (state.active.Length > 0 && !ValidId(state.active)) ||
            (list ? state.sources == null : !state.allowed.HasValue)) throw new InvalidDataException();
        return state;
    }

    static void Register(Cycle cycle, Request request, byte[] hello)
    {
        cycle.Status = ReadState(request("/api/source", hello, null), false);
        if (cycle.PcLayouts)
            cycle.Selection = new DeskSelection(cycle.Status.layout,cycle.Status.game);
    }

    // Only the initial identity check is unauthenticated. Never send the PIN to a mismatched unit.
    internal static Cycle Transmit(Request request, bool direct, string expectedUnit, string id,
                                   string name, string action, byte[] frame)
    {
        string identity = request("/api/info", null, null);
        if (!IsClock(identity, direct) || (expectedUnit != null && !LocalPair.Matches(identity, expectedUnit)))
            return new Cycle { Fatal = true, Message = UiLang.T("Перевірте IP, версію та режим MiniCast ") +
                (direct ? UiLang.T("(прямий Wi-Fi).") : "(LAN).") };
        var info = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(identity);
        var cycle = new Cycle {
            Multi = SourceProtocol(info["version"]),
            Public = PinFree(info["version"]),
            PcLayouts = (object.Equals(info["version"], LayoutVersion)||object.Equals(info["version"], BoardVersion)) &&
                info.ContainsKey("pcLayouts") && object.Equals(info["pcLayouts"], true),
            Faces = (object.Equals(info["version"], FacesVersion) || PinFree(info["version"])) &&
                info.ContainsKey("faces") && object.Equals(info["faces"], true)
        };
        if (cycle.Multi)
        {
            if (!ValidId(id) || !ValidName(name))
                return new Cycle { Fatal = true, Message = UiLang.T("Не вдалося зберегти профіль ПК у LocalAppData.") };
            var hello = Utf8.GetBytes(id + "\npc\n" + name);
            Register(cycle,request,hello);
            if (action == "sources")
            {
                cycle.List = ReadState(request("/api/sources", new byte[]{49}, null), true);
                return cycle;
            }
            if (action != null)
            {
                if (!ValidId(action) && action != "auto" && action != "pause") throw new InvalidDataException();
                request("/api/select", Utf8.GetBytes(action), null);
                Register(cycle,request,hello);
            }
            if (cycle.Status.allowed != true || cycle.Status.mode == "pause") return cycle;
            if (cycle.Status.active != id) throw new InvalidDataException();
        }
        else if (action != null) return cycle;
        if (frame == null || frame.Length != 115200) throw new InvalidDataException();
        request("/api/frame", frame, cycle.Multi ? id : null);
        cycle.Sent = true;
        return cycle;
    }

    internal static Cycle HttpFailure(int code)
    {
        if (code == 401 || code == 403 || code == 429)
            return new Cycle { Fatal = true, Message = UiLang.T("Перевірте PIN на годиннику. Повторіть вхід.") };
        if (code == 409 || code == 423)
            return new Cycle { Message = UiLang.T("Екран зайнятий. Очікуємо дозволу…") };
        if (code == 503)
            return new Cycle { Message = UiLang.T("Годинник зайнятий. Чекаємо на вільне місце…") };
        return new Cycle { Retry = true, Message = UiLang.T("Зв’язок перервано. Повторюємо підключення…") };
    }

    internal static int Backoff(int failures)
    {
        return failures <= 1 ? 5000 : failures == 2 ? 8000 : 12000;
    }

    internal delegate string Transport(LocalPair.Endpoint target, string path, byte[] body, string code, string sourceId);
    internal delegate IEnumerable<LocalPair.Endpoint> FindClock(string unit, CancellationToken token);

    // A UDP reply is only an address hint. Never send a PIN, name or frame until
    // GET /api/info independently verifies the clock, version, unit and access mode.
    internal static Cycle Reconnect(string host, string code, string expected, LocalPair.Data paired,
        string source, string name, byte[] frame, string action, Transport exchange, FindClock discover, CancellationToken token,
        bool sharing = false)
    {
        bool open = false;
        try
        {
            token.ThrowIfCancellationRequested();
            // A local share grant is valid for one verified clock, at one address.
            if (sharing && (String.IsNullOrEmpty(expected) || (paired!=null && paired.ap!=expected) || action!=null))
                return HttpFailure(0);
            if (paired != null) expected = paired.ap;
            var target = new LocalPair.Endpoint(host, null);
            string info;
            if (!Probe(target, expected, exchange, token, out info))
            {
                // Never replay desktop pixels or a photo to a rediscovered endpoint.
                if (sharing) return HttpFailure(0);
                if (expected == null)
                {
                    if (info != null) return new Cycle { Fatal=true, Message=UiLang.T("Перевірте адресу та версію MiniCast.") };
                    return HttpFailure(0);
                }
                bool found = false;
                token.ThrowIfCancellationRequested();
                foreach (var next in discover(expected, token))
                {
                    token.ThrowIfCancellationRequested();
                    // A manually entered PIN belongs to one network mode only.
                    if (paired == null && (host == AccessPoint) != (next.Host == AccessPoint)) continue;
                    if (!Probe(next, expected, exchange, token, out info)) continue;
                    found = true;
                    target = next;
                    // Never replay a queued user action after a connection loss.
                    action = null;
                    break;
                }
                if (!found) return HttpFailure(0);
            }
            token.ThrowIfCancellationRequested();
            bool direct = target.Host == AccessPoint;
            var details = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(info);
            open = PinFree(details["version"]) && object.Equals(details["pinRequired"], false);
            // The private-network build still requires a non-simple request header.
            // No PIN is read, stored or transmitted to this build.
            string key = open ? "00000000" : paired == null ? code : direct ? paired.pin : paired.lanPin;
            if (!open && !Valid(key)) return new Cycle {
                NeedPin = true, Host = target.Host, Unit = LocalPair.Unit(info),
                Message = UiLang.T("Попередня прошивка. Введіть PIN з екрана годинника.")
            };
            var result = Transmit(delegate (string path, byte[] body, string id)
            {
                token.ThrowIfCancellationRequested();
                return path == "/api/info" ? info : exchange(target, path, body, key, id);
            }, direct, expected, source, name, action, frame);
            if (!result.Fatal)
            {
                result.Unit = LocalPair.Unit(info);
                result.Host = target.Host;
            }
            return result;
        }
        catch (WebException e)
        {
            using (var reply = e.Response as HttpWebResponse)
            {
                var failure = HttpFailure(reply == null ? 0 : (int)reply.StatusCode);
                if (open && failure.Fatal)
                    failure.Message = UiLang.T("Доступ до дисплея відхилено. Перевірте адресу та мережу.");
                else if (failure.Fatal) failure.NeedPin = true;
                return failure;
            }
        }
        catch (OperationCanceledException) { return new Cycle(); }
        catch (Exception) { return HttpFailure(0); }
    }

    static bool Probe(LocalPair.Endpoint target, string expected, Transport exchange, CancellationToken token, out string info)
    {
        info = null;
        if (target == null || !PrivateAddress(target.Host)) return false;
        token.ThrowIfCancellationRequested();
        try
        {
            info = exchange(target, "/api/info", null, null, null);
            return IsClock(info, target.Host == AccessPoint) && LocalPair.Unit(info) != null &&
                   (expected == null || LocalPair.Matches(info, expected));
        }
        catch (WebException e) { if (e.Response != null) e.Response.Close(); return false; }
        catch (Exception) { return false; }
    }

    // Only the personal pairing can switch automatically between LAN and setup PINs.
    // Old firmware does not advertise on UDP; allow its two known addresses.
    static IEnumerable<LocalPair.Endpoint> Alternatives(string previous, LocalPair.Data pair, string expected, CancellationToken token)
    {
        if (pair != null)
        {
            if (previous != AccessPoint)
            {
                IPAddress local = null;
                try { local = AccessPointAdapter(); } catch (Exception) { }
                if (local != null) yield return new LocalPair.Endpoint(AccessPoint, local);
            }
            if (previous != pair.address) yield return new LocalPair.Endpoint(pair.address, null);
        }
        foreach (var target in LocalPair.Discover(expected, token)) yield return target;
    }

    static Cycle Send(string previous, string code, string expected, LocalPair.Data paired,
                      string source, string name, byte[] bytes, string action, CancellationToken token,
                      bool sharing = false)
    {
        return Reconnect(previous, code, expected, paired, source, name, bytes, action,
            delegate (LocalPair.Endpoint target, string path, byte[] body, string key, string id) {
                var local = target.Host == AccessPoint ? AccessPointAdapter() : target.Local;
                return Exchange(target.Host, local, path, body, key, id, token);
            },
            delegate (string unit, CancellationToken cancel) { return Alternatives(previous, paired, unit, cancel); }, token, sharing);
    }

    void ShowImage(Bitmap bitmap)
    {
        Image old = preview.Image;
        preview.Image = bitmap;
        if (old != null) old.Dispose();
    }

    static Dictionary<string,object> Sample()
    {
        Dictionary<string, object> values = null;
        try { values = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(Metrics.Json()); }
        catch (Exception) { }
        if (values == null) values = new Dictionary<string, object>();
        foreach (string field in new[] { "cpu", "gpu", "ram" })
            if (!values.ContainsKey(field)) values[field] = null;
        DeskExtras.Sample(values);
        RtssFps.Sample(values);
        return values;
    }

    void OpenEditor()
    {
        StopCast();
        localEditOpen=true;
        try {
            using (var dialog=new DeskEditor(book, readMetrics, delegate(DeskBook edited) {
                if(edited.Custom){
                    if(MessageBox.Show(Form.ActiveForm,M("Повернутися до звичайних макетів ПК? Сторінки конструктора збережуться.","Switch back to standard PC layouts? Custom pages will be kept."),
                        "MiniCast",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
                        edited.Board.Enabled=false;
                }
                edited.Save(designPath);
                book=edited;
                DrawReadings();
            }, delegate { return clockSelection; })) dialog.ShowDialog(panel==null ? (Form)this : panel);
        }
        finally { localEditOpen=false; }
    }

    void ApplyLanguage()
    {
        if(closing)return;
        sourceMenu.Close();
        UiLang.UpdateLabels(this);
        UiLang.SelectorLabel(language,false);
        UpdateBoardButton();
        if(profile==null)pcName.Text=UiLang.T("Профіль недоступний");
        SetSelection(pcLayouts,clockSelection);
        if(cast.Active){
            normalTitle=UiLang.T("MiniCast Live 0.11.0   •   Показники ПК");
            Text="● "+cast.Caption+"   •   MiniCast Live";
            thermals.Text=UiLang.T("●  Показ на годиннику   ·   ")+cast.Caption;
        }else DrawReadings();
        if(failures>0){
            targetLabel.Text=UiLang.T("Кроки підключення  ·  ")+host;
            Status(UiLang.T("Годинник недоступний. Повторю через ")+(timer.Interval/1000)+UiLang.T(" с."),Muted);
        }else{
            targetLabel.Text=(pcLayouts?UiLang.T("Панель ПК й годинника"):faces?UiLang.T("Циферблати й погода"):UiLang.T("Панель годинника"))+"  ·  "+host;
            if(state.Text.StartsWith("Передавання активне",StringComparison.Ordinal)||state.Text.StartsWith("Streaming  •",StringComparison.Ordinal))
                Status(UiLang.T("Перевіряємо зв’язок із MiniCast…"),Muted);
        }
    }

    void OfferSetup()
    {
        if(offered || closing || !Visible || !Enabled || panel!=null)return;
        offered=true;
        BeginInvoke(new Action(OpenClock));
    }

    void OpenClock()
    {
        if(closing || !Visible || !Enabled || panel!=null)return;
        offered=true;
        StopCast();
        sourceMenu.Close();
        string selected=address.Text.Trim();
        bool known=unit!=null && publicClock && failures==0 && selected==host;
        panel=new ClockPanel(new ClockApi(),selected,unit,known,1,profile==null?null:profile.Id,
            AttachClock,DetachClock,delegate{return book;},readMetrics,OpenEditor);
        panel.LanguageChanged=ApplyLanguage;
        try {panel.ShowDialog(this);}
        finally {panel.Dispose();panel=null;}
    }

    void DetachClock()
    {
        pendingStart=false;
        EndSession();
        ResetSources();
        toggle.Enabled=!busy;
        toggle.Text=UiLang.T("Під’єднати");
        needPin=publicClock=false;
        pin=null;
        entry.Clear();
        ShowSettings(true);
        Status(UiLang.T("Підключіть годинник у розділі «Підключення»."),Muted);
    }

    void AttachClock(ClockApi.Target target)
    {
        if(closing)return;
        bool same=host==target.Host && unit==target.Unit;
        if(same && failures==0 && (playing || publicClock))return;
        DetachClock();
        if(!same)confirmed=0;
        host=address.Text=target.Host;
        unit=target.Unit;
        automatic=ownClock!=null && unit==ownClock.ap;
        publicClock=true;
        failures=0;
        if(busy)pendingStart=true;
        else StartOrPause(null,EventArgs.Empty);
    }

    void ChooseCast(object sender, EventArgs e)
    {
        if(cast.Active) { StopCast(); return; }
        if(!playing || closing || session==null || !castButton.Enabled || String.IsNullOrEmpty(unit)) return;
        string approvedHost=host, approvedUnit=unit;
        CloseMobile();
        try
        {
            if(!cast.Choose(this,approvedHost)) return;
            if(!playing || closing || session==null || host!=approvedHost || unit!=approvedUnit ||
                !castButton.Enabled || failures>0 || command!=null)
            {
                cast.Stop();
                return;
            }
            castHost=approvedHost; castUnit=approvedUnit;
            castCancel=CancellationTokenSource.CreateLinkedTokenSource(session.Token);
            pace.Reset(Environment.TickCount);
            normalTitle=Text;
            Text="● "+cast.Caption+"   •   MiniCast Live";
            castButton.Text=UiLang.T("Зупинити показ");
            castButton.BackColor=Color.FromArgb(171,50,47);
            castButton.ForeColor=Color.White;
            timer.Interval=cast.Interval;
            if(!busy) Tick(null,EventArgs.Empty);
        }
        catch(Exception) { StopCast(); Status(UiLang.T("Не вдалося розпочати показ. Спробуйте ще раз."),Muted); }
    }

    void StopCast()
    {
        bool hadCast=castCancel!=null;
        cast.Stop(); // Also invalidate an open picker when the clock changes.
        if(!hadCast) return;
        castCancel.Cancel();
        castCancel.Dispose();
        castCancel=null;
        castHost=castUnit=null;
        if(closing) return;
        Text=normalTitle;
        castButton.Text=UiLang.T("Екран і фото");
        castButton.BackColor=Color.FromArgb(218,230,229);
        castButton.ForeColor=Ink;
        timer.Interval=1000;
        if(playing && session!=null)timer.Start();
        SetSelection(pcLayouts,clockSelection);
        DrawReadings();
    }

    bool DrawReadings()
    {
        if(cast.Active)
        {
            var frame=host==castHost && unit==castUnit ? cast.Frame() : null;
            if(frame!=null)
            {
                ShowImage(frame);
                lastDraw=Environment.TickCount;
                thermals.Text=UiLang.T("●  Показ на годиннику   ·   ")+cast.Caption;
                return true;
            }
            StopCast();
            Status(cast.Error ?? UiLang.T("Показ зупинено. Годинник змінився."),Muted);
            return true;
        }
        var values=readMetrics();
        if(book.Custom){
            var data=BoardReadings(values);
            ShowImage(MixArt.Render(book.Board.Current,data,DateTime.Now));
        }else ShowImage(DashboardArt.Render(book.ForDisplay(values["fps"]!=null,clockSelection), values, DateTime.Now));
        UpdateBoardButton();
        lastDraw=Environment.TickCount;
        thermals.Text = "CPU " + Temp(values, "cpuTemp") + "°C    GPU " + Temp(values, "gpuTemp") +
            "°C    SSD " + Temp(values, "ssdTemp") + "°C" +
            (values["fps"]==null ? "" : "    " + DeskMetrics.Read("fps",values,DateTime.Now).Value + " FPS");
        return values["cpu"] != null || values["ram"] != null || values["gpu"] != null;
    }

    async void Tick(object sender, EventArgs args)
    {
        if (busy || !playing || closing || session == null) return;
        busy = true;
        bool sharing=cast.Active;
        bool moving=cast.Moving;
        int started=Environment.TickCount;
        if(moving) timer.Stop();
        var token = sharing ? castCancel.Token : session.Token;
        try
        {
            string action = command;
            command = null;
            string name = profile == null ? null : profile.Name;
            string source = profile == null ? null : profile.Id;
            string previous = host, key = pin, expected = unit;
            LocalPair.Data pair = automatic ? ownClock : null;
            bool readings = DrawReadings();
            if(token.IsCancellationRequested) return;
            byte[] bytes = Rgb565((Bitmap)preview.Image);
            Cycle cycle = await Task.Run(delegate { return ClockApi.Serial(token,()=>
                Send(previous, key, expected, pair, source, name, bytes, action, token, sharing)); });
            if (closing || !playing || token.IsCancellationRequested) return;
            if(!cycle.Sent || cycle.Host!=previous || cycle.Unit!=expected) StopCast();
            castButton.Enabled=cycle.Sent && !String.IsNullOrEmpty(cycle.Unit);
            if (cycle.Sent) confirmed++;
            if(moving && cycle.Sent && cast.Moving)pace.Confirm(Environment.TickCount);
            if (cycle.NeedPin)
            {
                string expectedClock = cycle.Unit ?? unit;
                Fail(cycle.Message);
                address.Text = host = cycle.Host ?? previous;
                unit = expectedClock;
                needPin = true;
                publicClock = false;
                ShowSettings(true);
                entry.Focus();
                return;
            }
            if (cycle.Fatal) { Fail(cycle.Message); return; }
            if (cycle.Retry)
            {
                ResetSources();
                failures = Math.Min(3, failures + 1);
                timer.Stop();
                timer.Interval = Backoff(failures);
                timer.Start();
                targetLabel.Text = UiLang.T("Кроки підключення  ·  ") + host;
                Status(UiLang.T("Годинник недоступний. Повторю через ") + (timer.Interval / 1000) + UiLang.T(" с."), Muted);
                OfferSetup();
                return;
            }
            if (cycle.Message != null)
            {
                timer.Interval = 2200;
                Status(cycle.Message, Muted);
                return;
            }
            failures = 0;
            unit = cycle.Unit;
            address.Text = host = cycle.Host;
            multi = cycle.Multi;
            faces = cycle.Faces;
            publicClock = cycle.Public;
            if(!sharing && cycle.PcLayouts)RefreshBoardWeather();
            // The current frame is already in flight when the heartbeat returns.
            // The next tick uses this selection without another request or a disk write.
            SetSelection(cycle.PcLayouts,cycle.Selection);
            if (publicClock) { needPin = false; pin = null; entry.Clear(); }
            targetLabel.Text = (pcLayouts ? UiLang.T("Панель ПК й годинника") : faces ? UiLang.T("Циферблати й погода") : UiLang.T("Панель годинника")) + "  ·  " + host;
            if(panel!=null && pcLayouts)panel.ConnectedInBackground(host,unit);
            else if(host==AccessPoint && pcLayouts)OfferSetup();
            else offered=true;
            takeOver.Enabled = sources.Enabled = multi;
            bool waiting = multi && (cycle.Status.allowed != true || cycle.Status.mode == "pause");
            if(!moving || !cast.Moving)timer.Interval = waiting ? 2200 : cast.Interval;
            if (waiting)
                Status(cycle.Status.mode == "pause" ? UiLang.T("Трансляцію призупинено. Для повернення відкрийте «Джерела».") :
                    UiLang.T("Цей ПК готовий. Виберіть його для показу."), Muted);
            else if (!readings) Status(UiLang.T("Лічильники ПК недоступні. Повторюємо зчитування…"), Color.FromArgb(154, 52, 28));
            else if (!multi) Status(UiLang.T("Передавання активне  •  MiniCast ") + LegacyVersion, Green);
            else Status(UiLang.T("Передавання активне  •  ") + (cycle.Status.mode == "auto" ? UiLang.T("Автовибір") : UiLang.T("Ручний вибір")), Green);
            if (cycle.List != null && panel==null) ShowSources(cycle.List);
        }
        catch (Exception) { if (!closing && playing && !token.IsCancellationRequested) Fail(UiLang.T("Не вдалося підготувати кадр. Спробуйте ще раз.")); }
        finally
        {
            busy = false;
            if (!closing)
            {
                toggle.Enabled = true;
                if(moving && playing && !token.IsCancellationRequested && cast.Moving)
                {
                    // A one-shot timer avoids replaying missed intervals when the
                    // receiver is slower than the requested capture rate.
                    timer.Interval=CastPace.NextDelay(cast.Interval,started,Environment.TickCount);
                    timer.Start();
                }
                if (pendingStart) {pendingStart=false;StartOrPause(null,EventArgs.Empty);}
                if (playing && command != null) Tick(null, EventArgs.Empty);
            }
        }
    }

    void Queue(string action)
    {
        if (!playing || closing || !multi) return;
        StopCast();
        castButton.Enabled=false;
        command = action;
        Status(action == "sources" ? UiLang.T("Завантажуємо список джерел…") : UiLang.T("Перемикаємо джерело…"), Muted);
        if (!busy) Tick(null, EventArgs.Empty);
    }

    void AddChoice(string title, string value, bool selected)
    {
        var item = new ToolStripMenuItem(title.Replace("&", "&&")) { Checked = selected };
        item.Click += delegate { Queue(value); };
        sourceMenu.Items.Add(item);
    }

    void ShowSources(State list)
    {
        sourceMenu.Close();
        while (sourceMenu.Items.Count != 0)
        {
            var old = sourceMenu.Items[0];
            sourceMenu.Items.RemoveAt(0);
            old.Dispose();
        }
        AddChoice(UiLang.T("Автоматичний вибір"), "auto", list.mode == "auto");
        AddChoice(faces ? UiLang.T("Автономний циферблат") : UiLang.T("Пауза для всіх джерел"), "pause", list.mode == "pause");
        sourceMenu.Items.Add(new ToolStripSeparator());
        var seen = new HashSet<string>();
        foreach (var source in list.sources)
        {
            if (source == null || !ValidId(source.id) || !ValidName(source.name) || !seen.Add(source.id)) continue;
            string type = source.id == profile.Id ? UiLang.T("цей ПК") : source.kind == "pc" ? UiLang.T("ПК") :
                source.kind == "web" ? UiLang.T("браузер") : source.kind == "phone" || source.kind == "android" ? UiLang.T("телефон") : UiLang.T("пристрій");
            string label = source.name + "  ·  " + type;
            foreach (var other in list.sources)
                if (other != null && other.id != source.id && other.kind == source.kind && other.name == source.name)
                {
                    label += "  ·  " + source.id.Substring(12);
                    break;
                }
            if (source.id == list.active && list.mode == "auto") label += UiLang.T("  •  на екрані");
            AddChoice(label, source.id, source.id == list.active && list.mode == "manual");
        }
        if (seen.Count == 0) sourceMenu.Items.Add(new ToolStripMenuItem(UiLang.T("Немає доступних джерел")) { Enabled = false });
        sourceMenu.Show(sources, new Point(sources.Width, 0), ToolStripDropDownDirection.AboveLeft);
    }

    void RenamePc(object sender, EventArgs args)
    {
        if (profile == null) return;
        if (!ValidName(pcName.Text))
        {
            MessageBox.Show(this, UiLang.T("Уведіть назву без керувальних символів, до 48 байтів UTF-8 (зазвичай до 24 українських літер)."),
                UiLang.T("Назва ПК"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try
        {
            profile.Rename(pcName.Text.Trim());
            pcName.Text = profile.Name;
            saveName.Enabled = false;
            Status(UiLang.T("Назву збережено на цьому ПК."), Green);
        }
        catch (Exception)
        {
            MessageBox.Show(this, UiLang.T("Не вдалося зберегти назву ПК. Перевірте доступ до LocalAppData."),
                UiLang.T("Назва ПК"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    void SetSelection(bool supported, DeskSelection selection)
    {
        pcLayouts=supported;
        clockSelection=supported ? selection : DeskSelection.Local;
        if(cast.Moving){
            count.ForeColor=Green;
            count.Text=(pace.Actual.HasValue ? pace.Actual.Value.ToString("0.0") : "…")+
                UiLang.Text(" кадр/с отримано   ·   ціль "," fps received   ·   target ")+
                Math.Round(1000.0/cast.Interval).ToString("0");
            return;
        }
        if(book.Custom&&!cast.Active){
            count.ForeColor=Green;
            count.Text=UiLang.Text("Екран ","Screen ")+(book.Board.Active+1)+UiLang.Text("   ·   Кадрів ","   ·   Frames ")+confirmed.ToString("N0");
            return;
        }
        count.ForeColor=clockSelection.Controlled ? Green : Muted;
        count.Text=clockSelection.Controlled
            ? UiLang.T("Керує годинник   •   Кадрів ")+confirmed.ToString("N0")
            : UiLang.T("Підтверджено кадрів   ")+confirmed.ToString("N0");
    }

    void ResetSources()
    {
        command = null;
        SetSelection(false,DeskSelection.Local);
        takeOver.Enabled = sources.Enabled = multi = false;
        sourceMenu.Close();
    }

    void EndSession()
    {
        playing = false;
        StopCast();
        castButton.Enabled=false;
        timer.Stop();
        if (session != null)
        {
            session.Cancel();
            session.Dispose();
            session = null;
        }
    }

    void Status(string text, Color color) { state.Text = text; state.ForeColor = color; }

    void ShowSettings(bool visible)
    {
        address.Visible = addressCaption.Visible = visible;
        entry.Visible = caption.Visible = visible && needPin;
        thermals.Visible = targetLabel.Visible = !visible;
        if (!visible)
            targetLabel.Text = (host == AccessPoint ? UiLang.T("Прямий Wi-Fi") : UiLang.T("Локальна мережа")) + "   •   " + host;
    }

    void Fail(string text)
    {
        EndSession();
        ResetSources();
        automatic = false;
        failures = 0;
        needPin = false;
        unit = null;
        pin = null;
        entry.Text = "";
        ShowSettings(true);
        toggle.Text = UiLang.T("Під’єднати");
        Status(text, Color.FromArgb(154, 52, 28));
    }

    void StartOrPause(object sender, EventArgs args)
    {
        if (playing)
        {
            EndSession();
            ResetSources();
            toggle.Enabled = !busy;
            toggle.Text = UiLang.T("Продовжити");
            Status(UiLang.T("Передавання з цього ПК призупинено."), Muted);
            return;
        }
        if (busy) return;
        string destination = address.Text.Trim();
        if (!PrivateAddress(destination))
        {
            Status(UiLang.T("Введіть приватну IPv4-адресу з екрана годинника."), Muted);
            address.Focus();
            return;
        }
        if (needPin && pin == null)
        {
            if (!Valid(entry.Text)) { Status(UiLang.T("Введіть 8 цифр PIN з екрана MiniCast."), Muted); entry.Focus(); return; }
            pin = entry.Text;
            entry.Clear();
            entry.ClearUndo();
        }
        if (host != destination)
        {
            confirmed = 0;
            count.Text = UiLang.T("Підтверджено кадрів   0");
        }
        host = destination;
        failures = 0;
        session = new CancellationTokenSource();
        ShowSettings(false);
        playing = true;
        toggle.Text = UiLang.T("Пауза");
        Status(UiLang.T("Перевіряємо зв’язок із MiniCast…"), Muted);
        timer.Interval = 1000;
        timer.Start();
        Tick(null, EventArgs.Empty);
    }

    void Place(Control c, string text, int x, int y, int w, int h)
    {
        c.Text = text;
        c.SetBounds(x, y, w, h);
        Controls.Add(c);
    }

    Live(string code, string destination, bool paired)
        :this(code,destination,paired,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.MachineName,Sample)
    {}

    internal Live(string code,string destination,bool paired,string root,string machineName,
                  Func<Dictionary<string,object>> metrics)
    {
        readMetrics=metrics;
        try
        {
            if (!String.IsNullOrEmpty(root))
            {
                designPath = Path.Combine(root, "MiniCast", "pc-designs-v3.json");
                profile = Profile.Open(Path.Combine(root, "MiniCast"), machineName);
            }
        }
        catch (Exception) { profile = null; }
        book=LoadDesigns(designPath);
        automatic = paired && ownClock != null;
        if (automatic) unit = ownClock.ap;
        pin = code;
        host = destination;
        Text = UiLang.T("MiniCast Live 0.11.0   •   Показники ПК");
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10);
        ForeColor = Ink;
        BackColor = Paper;
        ClientSize = new Size(368, ownClock == null ? 648 : 682);
        AutoScroll=true;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MinimizeBox = true;
        ShowInTaskbar = true;
        MaximizeBox = false;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        var title = new Label { Font = new Font("Segoe UI", 15, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
        Place(title, "MiniCast", 16, 5, 103, 34);
        language.FlatStyle=FlatStyle.Flat;
        language.FlatAppearance.BorderSize=0;
        language.Font=new Font("Segoe UI",9,FontStyle.Bold);
        language.BackColor=Color.FromArgb(218,230,229);
        language.Cursor=Cursors.Hand;
        Place(language,"",120,6,61,33);
        UiLang.Selector(language,ApplyLanguage,false);
        edit.FlatStyle = FlatStyle.Flat;
        edit.FlatAppearance.BorderSize = 0;
        edit.BackColor = Color.FromArgb(211,238,228);
        edit.ForeColor = Green;
        edit.Font = new Font("Segoe UI", 10, FontStyle.Bold);
        edit.Cursor = preview.Cursor = Cursors.Hand;
        Place(edit, UiLang.T("Дизайн екрана"), 189, 6, 163, 33);
        edit.Click += delegate { OpenEditor(); };
        preview.Click += delegate { if(book.Custom)OpenBoard();else OpenEditor(); };
        preview.SizeMode = PictureBoxSizeMode.Zoom;
        Place(preview, "", 64, 46, 240, 240);
        count.TextAlign = state.TextAlign = ContentAlignment.MiddleCenter;
        count.ForeColor = Muted;
        Place(count, UiLang.T("Підтверджено кадрів   0"), 5, 288, 358, 24);
        Place(state, "", 12, 310, 344, 42);
        thermals.TextAlign = ContentAlignment.MiddleCenter;
        thermals.Font = new Font("Segoe UI", 10, FontStyle.Bold);
        Place(thermals, "", 4, 352, 360, 36);
        targetLabel.TextAlign = ContentAlignment.MiddleCenter;
        targetLabel.LinkColor = targetLabel.VisitedLinkColor = Green;
        targetLabel.LinkClicked += delegate {OpenClock();};
        Place(targetLabel, "", 4, 386, 360, 26);
        caption.TextAlign = addressCaption.TextAlign = ContentAlignment.MiddleRight;
        Place(addressCaption, UiLang.T("IP годинника"), 16, 354, 114, 25);
        address.TextAlign = HorizontalAlignment.Center;
        Place(address, destination, 143, 354, 209, 27);
        Place(caption, UiLang.T("PIN годинника"), 16, 386, 114, 25);
        entry.UseSystemPasswordChar = true;
        entry.TextAlign = HorizontalAlignment.Center;
        entry.MaxLength = 8;
        Place(entry, "", 143, 386, 209, 27);
        var nameCaption = new Label { TextAlign = ContentAlignment.MiddleLeft };
        Place(nameCaption, UiLang.T("Назва ПК"), 16, 421, 76, 26);
        pcName.MaxLength = 48;
        pcName.Enabled = profile != null;
        Place(pcName, profile == null ? UiLang.T("Профіль недоступний") : profile.Name, 94, 422, 163, 26);
        var exit = new Button();
        var clockButton = new Button();
        var mobile = new Button();
        foreach (var b in new[] { toggle, exit, saveName, takeOver, sources, castButton, clockButton, mobile })
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = b == toggle ? Green : Color.FromArgb(218, 230, 229);
            b.ForeColor = b == toggle ? Color.White : Ink;
            b.Cursor = Cursors.Hand;
        }
        Place(saveName, UiLang.T("Зберегти"), 264, 419, 88, 31);
        Place(takeOver, UiLang.T("Показувати з цього ПК"), 16, 461, 214, 38);
        Place(sources, UiLang.T("Джерела ▾"), 238, 461, 114, 38);
        Place(toggle, UiLang.T("Під’єднати"), 16, 507, 214, 40);
        Place(exit, UiLang.T("Вийти"), 238, 507, 114, 40);
        Place(clockButton,UiLang.T("Панель годинника"),16,551,139,37);
        Place(castButton,UiLang.T("Екран і фото"),160,551,116,37);
        Place(mobile,"Android",281,551,71,37);
        mobile.Click+=delegate { StopCast(); OpenMobile(); };
        SetupBoardBar();
        clockButton.BackColor=Ink;
        clockButton.ForeColor=Color.White;
        clockButton.Click+=delegate { OpenClock(); };
        castButton.Click+=ChooseCast;
        saveName.Enabled = takeOver.Enabled = sources.Enabled = false;
        pcName.TextChanged += delegate { saveName.Enabled = profile != null && profile.Name != pcName.Text; };
        pcName.KeyDown += delegate(object sender, KeyEventArgs e) {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            if (saveName.Enabled) RenamePc(sender, EventArgs.Empty);
        };
        saveName.Click += RenamePc;
        takeOver.Click += delegate { if (profile != null) Queue(profile.Id); };
        sources.Click += delegate { Queue("sources"); };
        if(ownClock!=null){
            var showPair=new LinkLabel {TextAlign=ContentAlignment.MiddleCenter,LinkColor=Green};
            Place(showPair,UiLang.T("Показати дані підключення Wi-Fi"),14,635,340,32);
            showPair.LinkClicked += delegate {
                StopCast();
                LocalPair.ShowPair(this, ownClock, unit == ownClock.ap ? host : null, publicClock);
            };
        }
        toggle.Click += StartOrPause;
        exit.Click += delegate { Close(); };
        AcceptButton = toggle;
        timer.Interval = 1000;
        timer.Tick += Tick;
        address.TextChanged += delegate {
            if (address.Visible && address.Text.Trim() != host)
            {
                unit = null;
                pin = null;
                needPin = false;
                entry.Clear();
                ShowSettings(true);
            }
        };
        ShowSettings(!automatic && code == null);
        bool countersReady = DrawReadings();
        // Keep local readings current even during a slow connection attempt.
        // This timer never starts a transmission or alters the retry schedule.
        localRefresh.Tick += delegate {
            if (!closing && !cast.Active && Visible && Enabled && WindowState!=FormWindowState.Minimized &&
                (!playing || busy || timer.Interval>1000) && unchecked((uint)(Environment.TickCount-lastDraw))>=800)
                DrawReadings();
        };
        localRefresh.Start();
        Shown += delegate
        {
            if (automatic || pin != null) StartOrPause(null, EventArgs.Empty);
            else
            {
                if (host.Length == 0) Status(UiLang.T("Введіть IP-адресу годинника."), Muted);
                else if (!countersReady) Status(UiLang.T("Лічильники ПК недоступні. Повторимо після підключення."), Muted);
                else Status(UiLang.T("Введіть IP-адресу годинника."), Muted);
                address.Focus();
                address.SelectAll();
                OfferSetup();
            }
        };
        FormClosed += delegate
        {
            // Stop heartbeats. The receiver expires this source after 15 seconds.
            closing = true;
            CloseMobile();
            localRefresh.Dispose();
            EndSession();
            cast.Dispose();
            timer.Dispose();
            sourceMenu.Dispose();
            pin = null;
            ShowImage(null);
        };
    }
}

