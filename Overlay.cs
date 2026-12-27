// Unturned 用オーバーレイ (タイマー + マップ)
// 画面の手前にウィンドウを重ねるだけで、ゲームのメモリや通信には触れません。
// 地図 / GPS との連動だけは、ゲーム公式のモジュール機能 (GameLink.cs) を使います。
// GitHub Actions で Windows 標準の C# 5 コンパイラを使ってビルドします (.github/workflows/build.yml)。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Xml.Serialization;

[assembly: System.Reflection.AssemblyTitle("Unturned Overlay")]
[assembly: System.Reflection.AssemblyProduct("Unturned Overlay")]
[assembly: System.Reflection.AssemblyCompany("wakusandazo")]
[assembly: System.Reflection.AssemblyDescription("Unturned timer and map overlay - https://github.com/wakusandazo/unturned-overlay")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.1.0.0")]

namespace UnturnedOverlay
{
    // ---------------- 保存データ ----------------
    public class TimerItem
    {
        public string Name = "タイマー";
        public int Seconds = 300;
        public long EndUtcTicks = 0;   // 0 = 停止中
        public bool Notified = false;
        public string Source = "";   // サーバー設定から作ったときの項目名
        public bool Repeat = false;
        public int Trigger = 0;       // 自動で開始: 0 なし 1 死亡 2 救援物資 3 夜 4 朝 5 ゲーム参加 6 町を離れた
        public string Origin = "";   // "SP" = シングルプレイ設定と自動で同期

        [XmlIgnore]
        public bool Running { get { return EndUtcTicks != 0; } }

        public double Remaining()
        {
            return new TimeSpan(EndUtcTicks - DateTime.UtcNow.Ticks).TotalSeconds;
        }
        public void Start()
        {
            EndUtcTicks = DateTime.UtcNow.AddSeconds(Seconds).Ticks;
            Notified = false;
        }
        public void Stop() { EndUtcTicks = 0; Notified = false; }

        // 停止中・終了後なら開始、動作中なら停止
        public void Toggle()
        {
            if (Running && Remaining() > 0) Stop(); else Start();
        }
    }

    public class Pin
    {
        public double X;   // 画像内の位置 (0～1)
        public double Y;
        public string Name = "";
        public int Color = unchecked((int)0xFFFF5050);
        public string Kind = "";      // "death" / "drop" = 自動で立てたピン
        public long ExpireUtcTicks = 0;   // 0 = 消えない
    }

    public class MapItem
    {
        public string Name = "";
        public string FilePath = "";
        public double Zoom = 1;
        public double CenterX = 0.5;
        public double CenterY = 0.5;
        public List<Pin> Pins = new List<Pin>();
    }

    public class Config
    {
        public string KeyEdit = "F8";
        public string KeyMap = "F9";
        public string KeyTimer = "F10";
        public string KeyStart1 = "Ctrl+F1";
        public string KeyStart2 = "Ctrl+F2";
        public string KeyStart3 = "Ctrl+F3";
        public string KeyStart4 = "Ctrl+F4";
        public int ShowMode = 0;       // 0: ゲームが手前のときだけ  1: ゲームの起動中  2: 常に
        public bool HideIdle = true;
        public bool HideIdleMigrated = false;
        public bool HideInMenus = true;
        public bool OnlyPlaying = true;
        public bool ShowAreas = true;
        public bool AreaBuildings = true;
        public bool ShowBosses = true;
        public bool LeaveTriggerAdded = false;
        public int Volume = 60;
        public int SoundType = 0;
        public bool AutoUpdate = true;
        public int LastVersion = 0;    // 最後に動いた版
        public bool ShowPlaces = true;
        public bool ShowMarkers = true;
        public bool DeathPin = true;
        public bool DeathMap = true;
        public bool DropPin = true;
        public bool DeathTimerAdded = false;
        public long LastDeathId = 0;
        public long LastDropId = 0;
        public long DeathMapUntil = 0;
        public string DeathLevel = "";
        public int NightMode = 2;          // 0: オフ  1: オン  2: 自動
        public int NightStrength = 60;
        public bool MatchGameColors = true;
        public bool GameDark = true;       // 連携で最後に受け取ったゲームの配色
        public string GameBg = "E6E6E6";
        public string GameFont = "E6E6E6";
        public string CustomFill = "0C0C0C";
        public string CustomFont = "E6E6E6";
        public bool FollowWindow = true;
        public int GameX = 0;
        public int GameY = 0;
        public int GameW = 0;
        public int GameH = 0;
        public bool LinkMap = true;
        public bool FollowPlayer = true;
        public int GpsImage = 0;           // 0: 衛星写真  1: 地図 (両方持っているとき)
        public bool SoundInBackground = true;
        public int AutoResetSeconds = 30;
        public int TimerScale = 100;
        public bool AskedAutoStart = false;
        public bool SpAuto = true;
        public int SpMode = 0;         // 0: 自動  1: Easy  2: Normal  3: Hard
        public bool SpInitialized = false;
        public List<string> SpKeys = new List<string>();
        public bool ShowTimers = true;
        public bool ShowMap = true;
        public bool Sound = true;
        public int TimerOpacity = 85;
        public int MapOpacity = 80;
        public int TimerX = 20;
        public int TimerY = 120;
        public int MapX = -1;          // -1 = 初回は右上に置く
        public int MapY = 40;
        public int MapSizeW = 0;
        public int MapSizeH = 0;
        public int CurrentMap = -1;
        public List<TimerItem> Timers = new List<TimerItem>();
        public List<MapItem> Maps = new List<MapItem>();

        static string FilePath
        {
            get
            {
                // exe をどこに置いても同じ設定を使う
                return Path.Combine(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "UnturnedOverlay"), "config.xml");
            }
        }

        static Config CreateDefault()
        {
            Config c = new Config();
            c.Timers.Add(NewTimer("リスポーン", 5 * 60));
            c.Timers.Add(NewTimer("作物", 30 * 60));
            c.Timers.Add(NewTimer("拠点の確認", 60 * 60));
            return c;
        }

        static TimerItem NewTimer(string name, int seconds)
        {
            TimerItem t = new TimerItem();
            t.Name = name;
            t.Seconds = seconds;
            return t;
        }

        public static Config Load()
        {
            if (!File.Exists(FilePath)) return CreateDefault();
            try
            {
                XmlSerializer xs = new XmlSerializer(typeof(Config));
                using (FileStream fs = File.OpenRead(FilePath))
                {
                    return (Config)xs.Deserialize(fs);
                }
            }
            catch (Exception)
            {
                // 壊れた設定は残しておき、初期設定で起動する
                try { File.Copy(FilePath, FilePath + ".broken", true); }
                catch (Exception) { }
                return CreateDefault();
            }
        }

        public bool Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                string tmp = FilePath + ".tmp";
                XmlSerializer xs = new XmlSerializer(typeof(Config));
                using (FileStream fs = File.Create(tmp))
                {
                    xs.Serialize(fs, this);
                }
                File.Copy(tmp, FilePath, true);
                File.Delete(tmp);
                return true;
            }
            catch (Exception) { return false; }
        }
    }

    // ---------------- Windows API ----------------
    static class Native
    {
        public const int WS_EX_TRANSPARENT = 0x20;
        public const int WS_EX_TOOLWINDOW = 0x80;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; }
        public delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hWnd, int idObject, int idChild, uint thread, uint time);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")]
        public static extern bool GetClientRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")]
        public static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);
        [DllImport("user32.dll")]
        public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")]
        public static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("shell32.dll")]
        public static extern int SHQueryUserNotificationState(out int state);
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);

        public static void DarkTitleBar(IntPtr hWnd)
        {
            try { int on = 1; DwmSetWindowAttribute(hWnd, 20, ref on, 4); }
            catch (Exception) { }
        }

        public static Rectangle ClientArea(IntPtr hWnd)
        {
            RECT r;
            POINT p = new POINT();
            if (!GetClientRect(hWnd, out r) || !ClientToScreen(hWnd, ref p)) return Rectangle.Empty;
            return new Rectangle(p.X, p.Y, r.Right, r.Bottom);
        }

        public static void KeepOnTop(IntPtr hWnd)
        {
            // HWND_TOPMOST, NOSIZE | NOMOVE | NOACTIVATE
            SetWindowPos(hWnd, new IntPtr(-1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
        }
    }

    // ---------------- 配色 (Unturned の画面に合わせた箱型デザイン + ナイトモード) ----------------
    static class Theme
    {
        public static bool Night;
        public static int Strength = 60;
        public static Color BaseFill = Color.FromArgb(12, 12, 12);
        public static Color BaseBorder = Color.FromArgb(125, 125, 125);
        public static Color BaseText = Color.FromArgb(230, 230, 230);
        public static readonly Color Key = Color.FromArgb(1, 0, 1);   // この色の部分は透明になる

        public static Color Parse(string hex, Color fallback)
        {
            int v;
            if (hex != null && hex.Length == 6
                && int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v))
                return Color.FromArgb((v >> 16) & 255, (v >> 8) & 255, v & 255);
            return fallback;
        }

        public static string ToHex(Color c)
        {
            return c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
        }

        public static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        // ナイトモードでは暗く、青みを抑えた色にする
        public static Color Shade(Color c)
        {
            if (!Night) return c;
            double k = Math.Max(0, Math.Min(100, Strength)) / 100.0;
            return Color.FromArgb((int)(c.R * (1 - 0.35 * k)), (int)(c.G * (1 - 0.55 * k)), (int)(c.B * (1 - 0.75 * k)));
        }

        static Color Solid(Color c) { return c.ToArgb() == Key.ToArgb() ? Color.Black : c; }

        public static Color Fill { get { return Solid(Shade(BaseFill)); } }
        public static Color Border { get { return Solid(Shade(BaseBorder)); } }
        public static Color Text { get { return Shade(BaseText); } }
        public static Color SubText { get { return Shade(Mix(BaseText, BaseFill, 0.35)); } }
        public static Color Running { get { return Shade(Color.FromArgb(48, 98, 44)); } }
        public static Color Soon { get { return Shade(Color.FromArgb(160, 100, 24)); } }
        public static Color Alert { get { return Shade(Color.FromArgb(205, 52, 42)); } }
        public static Color AlertDim { get { return Shade(Color.FromArgb(120, 35, 30)); } }

        // 角を 1px 欠いた、細い枠つきの箱
        public static void DrawBox(Graphics g, Rectangle r, Color fill)
        {
            using (SolidBrush b = new SolidBrush(fill)) g.FillRectangle(b, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
            DrawFrame(g, r);
        }

        public static void DrawFrame(Graphics g, Rectangle r)
        {
            using (SolidBrush b = new SolidBrush(Border))
            {
                g.FillRectangle(b, r.X + 1, r.Y, r.Width - 2, 1);
                g.FillRectangle(b, r.X + 1, r.Bottom - 1, r.Width - 2, 1);
                g.FillRectangle(b, r.X, r.Y + 1, 1, r.Height - 2);
                g.FillRectangle(b, r.Right - 1, r.Y + 1, 1, r.Height - 2);
            }
        }

        public static void DrawText(Graphics g, string text, Font font, Rectangle r, Color color, TextFormatFlags flags)
        {
            Rectangle shadow = r;
            shadow.Offset(1, 1);
            TextRenderer.DrawText(g, text, font, shadow, Color.Black, flags);
            TextRenderer.DrawText(g, text, font, r, color, flags);
        }

        // 設定画面と入力画面
        public static void StyleWindow(Form f)
        {
            f.BackColor = Color.FromArgb(24, 24, 24);
            f.ForeColor = Shade(Color.FromArgb(230, 230, 230));
            Native.DarkTitleBar(f.Handle);
            StyleChildren(f);
        }

        static void StyleChildren(Control parent)
        {
            Color box = Color.FromArgb(42, 42, 42);
            foreach (Control c in parent.Controls)
            {
                Button b = c as Button;
                ComboBox combo = c as ComboBox;
                if (b != null)
                {
                    b.FlatStyle = FlatStyle.Flat;
                    b.BackColor = Color.FromArgb(14, 14, 14);
                    b.FlatAppearance.BorderColor = Color.FromArgb(120, 120, 120);
                    b.FlatAppearance.MouseOverBackColor = Color.FromArgb(60, 60, 60);
                }
                else if (combo != null)
                {
                    combo.FlatStyle = FlatStyle.Flat;
                    combo.BackColor = box;
                    combo.ForeColor = parent.ForeColor;
                }
                else if (c is ListBox || c is TextBox || c is NumericUpDown)
                {
                    c.BackColor = box;
                    c.ForeColor = parent.ForeColor;
                }
                else if (c is TrackBar) c.BackColor = Color.FromArgb(24, 24, 24);
                if (!(c is NumericUpDown)) StyleChildren(c);
            }
        }
    }

    // ---------------- ゲーム連携 (モジュールからの受信) ----------------
    class LinkPoint
    {
        public long Id;
        public double X, Y;
        public bool HasPosition, Self;
        public string Name = "", Color = "";
    }

    // 再出現の範囲 (地図上の位置は 0～1)
    class LinkArea
    {
        public bool Zombie;
        public double X0, Y0, X1, Y1, Seconds;
        public List<double[]> Boxes = new List<double[]>();   // 建物ごとの範囲
        public int State;      // 1 = 条件成立、0 = Seconds は残り、-1 = Seconds は経過
    }

    class GameLink
    {
        const int Port = 47123;
        readonly UdpClient udp;
        DateTime lastSeen = DateTime.MinValue;

        public bool Playing, Chart, Gps, HasPosition, Night, Exclusive, Menu, KnowsMenu, Dark = true;
        public string Level = "", Bg = "", FontColor = "";
        public double X, Y, Yaw, Despawn;
        public int Version;
        public LinkPoint Death;
        public bool Server;               // シングルプレイ (このPCがサーバー役) か
        public long LeftId, BackId;       // 最後に町などのエリアを離れた時刻、そこへ戻った時刻
        public List<LinkPoint> Bosses = new List<LinkPoint>();
        public List<LinkArea> Areas = new List<LinkArea>();
        public string MapExtra = "";      // 地名とマーカーの元の文字列 (変化の検出用)
        public List<LinkPoint> Drops = new List<LinkPoint>();
        public List<LinkPoint> Markers = new List<LinkPoint>();
        public List<LinkPoint> Places = new List<LinkPoint>();
        IPEndPoint game;

        public GameLink()
        {
            // このPCの中 (127.0.0.1) からしか受け取らない
            try { udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, Port)); }
            catch (Exception) { udp = null; }
        }

        public bool Ready { get { return udp != null; } }
        public double SeenAgo { get { return (DateTime.UtcNow - lastSeen).TotalSeconds; } }
        public bool Alive { get { return SeenAgo < 10; } }

        public void Close() { if (udp != null) udp.Close(); }

        // 新しい情報が届いていれば読み取って true を返す
        public bool Poll()
        {
            if (udp == null) return false;
            byte[] data = null;
            try
            {
                while (udp.Available > 0)
                {
                    IPEndPoint from = null;
                    data = udp.Receive(ref from);
                    game = from;
                }
                if (data == null) return false;
                return Read(Encoding.UTF8.GetString(data));
            }
            catch (Exception) { return false; }
        }

        // 自分のマーカーを置く (null なら消す)
        public void SendMarker(double? x, double? y)
        {
            if (udp == null || game == null || !Alive) return;
            string text = x.HasValue && y.HasValue
                ? "MARK " + x.Value.ToString("0.00000", CultureInfo.InvariantCulture) + " " + y.Value.ToString("0.00000", CultureInfo.InvariantCulture)
                : "MARK";
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(text);
                udp.Send(data, data.Length, game);
            }
            catch (Exception) { }
        }

        static LinkPoint Point(string xs, string ys)
        {
            LinkPoint p = new LinkPoint();
            p.HasPosition = double.TryParse(xs, NumberStyles.Float, CultureInfo.InvariantCulture, out p.X)
                && double.TryParse(ys, NumberStyles.Float, CultureInfo.InvariantCulture, out p.Y);
            return p;
        }

        void ReadPoint(string key, string value)
        {
            if (key == "death" || key == "drop")
            {
                string[] a = value.Split(',');
                LinkPoint p = a.Length == 3 ? Point(a[1], a[2]) : new LinkPoint();
                if (!long.TryParse(a[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out p.Id)) return;
                if (key == "death") Death = p; else if (p.HasPosition) Drops.Add(p);
            }
            else if (key == "marker")
            {
                string[] a = value.Split(new char[] { ',' }, 5);
                if (a.Length < 5) return;
                LinkPoint p = Point(a[0], a[1]);
                p.Color = a[2];
                p.Self = a[3] == "1";
                p.Name = a[4];
                if (p.HasPosition) Markers.Add(p);
            }
            else if (key == "area")
            {
                string[] parts = value.Split('|');
                string[] a = parts[0].Split(',');
                double[] n = new double[6];
                if (a.Length != 7) return;
                for (int i = 0; i < 6; i++)
                    if (!double.TryParse(a[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i])) return;
                LinkArea p = new LinkArea();
                p.Zombie = a[0] == "zombie";
                p.X0 = n[0]; p.Y0 = n[1]; p.X1 = n[2]; p.Y1 = n[3];
                p.State = (int)n[4];
                p.Seconds = n[5];
                for (int k = 1; k < parts.Length; k++)
                {
                    string[] t = parts[k].Split(',');
                    double[] box = new double[4];
                    bool good = t.Length == 4;
                    for (int i = 0; good && i < 4; i++)
                        good = double.TryParse(t[i], NumberStyles.Float, CultureInfo.InvariantCulture, out box[i]);
                    if (good) p.Boxes.Add(box);
                }
                Areas.Add(p);
            }
            else if (key == "place" || key == "boss")
            {
                string[] a = value.Split(new char[] { ',' }, 3);
                if (a.Length < 3) return;
                LinkPoint p = Point(a[0], a[1]);
                p.Name = a[2];
                if (p.HasPosition) (key == "boss" ? Bosses : Places).Add(p);
            }
        }

        bool Read(string text)
        {
            string[] lines = text.Split('\n');
            if (lines[0] != "UOL1") return false;
            Dictionary<string, string> v = new Dictionary<string, string>();
            Death = null;
            Drops.Clear();
            Markers.Clear();
            Places.Clear();
            Areas.Clear();
            Bosses.Clear();
            StringBuilder extra = new StringBuilder();
            foreach (string line in lines)
            {
                int i = line.IndexOf('=');
                if (i <= 0) continue;
                string key = line.Substring(0, i), value = line.Substring(i + 1);
                if (key == "marker" || key == "place" || key == "boss") extra.Append(line).Append('|');
                if (key == "death" || key == "drop" || key == "marker" || key == "place" || key == "area" || key == "boss") ReadPoint(key, value);
                else v[key] = value;
            }
            MapExtra = extra.ToString();
            double number;
            Version = Number(v, "version", out number) ? (int)number : 0;
            Despawn = Number(v, "despawn", out number) ? number : 0;
            Server = Flag(v, "server");
            long id;
            LeftId = long.TryParse(Str(v, "left"), NumberStyles.Integer, CultureInfo.InvariantCulture, out id) ? id : 0;
            BackId = long.TryParse(Str(v, "back"), NumberStyles.Integer, CultureInfo.InvariantCulture, out id) ? id : 0;
            Playing = Flag(v, "play");
            Chart = Flag(v, "chart");
            Gps = Flag(v, "gps");
            Night = Flag(v, "night");
            Exclusive = Flag(v, "exclusive");
            KnowsMenu = v.ContainsKey("menu");   // 古い連携モジュールは送ってこない
            Menu = Flag(v, "menu");
            Dark = Flag(v, "dark");
            Bg = Str(v, "bg");
            FontColor = Str(v, "font");
            Level = Str(v, "level");
            HasPosition = Flag(v, "pos") && Number(v, "x", out X) && Number(v, "y", out Y) && Number(v, "yaw", out Yaw);
            lastSeen = DateTime.UtcNow;
            return true;
        }

        static string Str(Dictionary<string, string> v, string key)
        {
            string r;
            return v.TryGetValue(key, out r) ? r : "";
        }

        static bool Flag(Dictionary<string, string> v, string key) { return Str(v, key) == "1"; }

        static bool Number(Dictionary<string, string> v, string key, out double n)
        {
            return double.TryParse(Str(v, key), NumberStyles.Float, CultureInfo.InvariantCulture, out n)
                && !double.IsNaN(n) && !double.IsInfinity(n);
        }
    }

    // ---------------- アップデート ----------------
    // GitHub の最新リリースを確認し、「更新する」が押されたら新しい exe を取ってきて起動する。
    // GitHub が示す SHA-256 と一致しなければ使わない。新しい版が動き出すまで、今の版は終わらない。
    class UpdateInfo
    {
        public int Version;
        public string Name = "";       // 例: 1.2.3
        public string Url = "", Sha256 = "";
        public string Changes = "";
    }

    static class SelfUpdate
    {
        public const string Name = "1.1.0";
        public static readonly int Version = ToNumber(Name);   // 新しさの比較用

        // "v1.2.3" を 1002003 にする。v17 までの整数だけの版は 17 のまま (1.0.0 より古い扱いになる)
        public static int ToNumber(string text)
        {
            string[] p = text.TrimStart('v').Split('.');
            int[] n = new int[3];
            if (p.Length != 1 && p.Length != 3) throw new FormatException(text);
            for (int i = 0; i < p.Length; i++)
            {
                n[i] = int.Parse(p[i], NumberStyles.None, CultureInfo.InvariantCulture);
                if (n[i] > 999) throw new FormatException(text);
            }
            return p.Length == 1 ? n[0] : n[0] * 1000000 + n[1] * 1000 + n[2];
        }
        const string Latest = "https://api.github.com/repos/wakusandazo/unturned-overlay/releases/latest";
        const string DownloadPrefix = "https://github.com/wakusandazo/unturned-overlay/releases/download/";

        public static string Home
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "UnturnedOverlay"); }
        }

        // いつも使う exe の場所 (自動起動もここを指す)
        public static string HomeExe { get { return Path.Combine(Home, "UnturnedOverlay.exe"); } }

        static HttpWebRequest Request(string url)
        {
            // 古い .NET の初期設定では GitHub につながらないので、TLS 1.2 を指定する
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            HttpWebRequest q = (HttpWebRequest)WebRequest.Create(url);
            q.UserAgent = "UnturnedOverlay";
            q.Timeout = 15000;
            q.ReadWriteTimeout = 15000;
            return q;
        }

        // 新しい版を取ってきて起動する。成功したら null
        public static string Start(UpdateInfo info)
        {
            try
            {
                MemoryStream m = new MemoryStream();
                using (WebResponse a = Request(info.Url).GetResponse())
                using (Stream s = a.GetResponseStream())
                {
                    byte[] buffer = new byte[16384];
                    int n;
                    while ((n = s.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        m.Write(buffer, 0, n);
                        if (m.Length > 20000000) return "ファイルが大きすぎます。";
                    }
                }
                byte[] data = m.ToArray();
                using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                {
                    string got = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
                    if (!string.Equals(got, info.Sha256, StringComparison.OrdinalIgnoreCase))
                        return "ダウンロードしたファイルが GitHub の記録と一致しませんでした。";
                }
                Directory.CreateDirectory(Home);
                string exe = Path.Combine(Home, "UnturnedOverlay-v" + info.Name + ".exe");
                File.WriteAllBytes(exe, data);
                Process.Start(exe, "/tray");
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        // 自分をいつもの場所に置く。前の版の終了を待つことがあるので、できるまで何度か呼ばれる
        public static bool Settle()
        {
            string me = Application.ExecutablePath;
            try
            {
                if (!string.Equals(me, HomeExe, StringComparison.OrdinalIgnoreCase))
                {
                    Directory.CreateDirectory(Home);
                    File.Copy(me, HomeExe, true);
                }
                foreach (string f in Directory.GetFiles(Home, "UnturnedOverlay-v*.exe"))
                    if (!string.Equals(f, me, StringComparison.OrdinalIgnoreCase)) File.Delete(f);
                return true;
            }
            catch (Exception) { return false; }
        }

        // 今より新しい版があれば返す。reached = つながったか
        public static UpdateInfo Find(out bool reached)
        {
            reached = false;
            try
            {
                HttpWebRequest q = Request(Latest);
                q.Accept = "application/vnd.github+json";
                string text;
                using (WebResponse a = q.GetResponse())
                using (StreamReader r = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) text = r.ReadToEnd();
                Dictionary<string, object> root = new System.Web.Script.Serialization.JavaScriptSerializer()
                    .DeserializeObject(text) as Dictionary<string, object>;
                UpdateInfo info = new UpdateInfo();
                info.Name = ((string)root["tag_name"]).TrimStart('v');
                info.Version = ToNumber(info.Name);
                info.Changes = root["body"] as string ?? "";
                foreach (object x in (object[])root["assets"])
                {
                    Dictionary<string, object> asset = (Dictionary<string, object>)x;
                    string url = (string)asset["browser_download_url"];
                    string digest = asset.ContainsKey("digest") ? asset["digest"] as string : null;
                    if (digest == null || !digest.StartsWith("sha256:")) continue;
                    if (url.StartsWith(DownloadPrefix, StringComparison.Ordinal) && url.EndsWith("/UnturnedOverlay.exe", StringComparison.Ordinal))
                    {
                        info.Url = url;
                        info.Sha256 = digest.Substring(7);
                    }
                }
                reached = true;
                return info.Version > Version && info.Url != "" ? info : null;
            }
            catch (Exception) { return null; }
        }
    }

    // ---------------- 通知音 (音量を変えられるように、その場で波形を作る) ----------------
    static class SoundBox
    {
        public static readonly string[] Names = { "ピピピ", "ベル", "低い音" };
        static System.Media.SoundPlayer player;   // 再生中に解放されないように持っておく

        public static void Play(int type, int volume)
        {
            if (volume <= 0) return;
            try
            {
                player = new System.Media.SoundPlayer(new MemoryStream(Build(type, Math.Min(100, volume) / 100.0)));
                player.Play();
            }
            catch (Exception) { }
        }

        static byte[] Build(int type, double volume)
        {
            const int Rate = 22050;
            double length = type == 1 ? 1.8 : 1.2;
            int n = (int)(Rate * length);
            MemoryStream m = new MemoryStream();
            BinaryWriter w = new BinaryWriter(m);
            w.Write(Encoding.ASCII.GetBytes("RIFF"));
            w.Write(36 + n * 2);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(Rate);
            w.Write(Rate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data"));
            w.Write(n * 2);
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / Rate, v;
                if (type == 1)
                    v = (Math.Sin(2 * Math.PI * 880 * t) * 0.6 + Math.Sin(2 * Math.PI * 2217 * t) * 0.3) * Math.Exp(-3 * t);
                else
                {
                    double beat = t % 0.4;   // 0.4 秒ごとに 3 回
                    double shape = beat < 0.22 ? Math.Min(1, Math.Min(beat, 0.22 - beat) * 100) : 0;
                    v = Math.Sin(2 * Math.PI * (type == 2 ? 330 : 1175) * t) * shape * 0.8;
                }
                // 音量の感じ方に合わせて 2 乗で効かせる
                w.Write((short)(v * volume * volume * 30000));
            }
            w.Flush();
            return m.ToArray();
        }
    }

    // Unturned の Preferences.json にある画面モードの上書き設定 (1 = ボーダーレス全画面、-1 = 上書きなし)
    static class BorderlessSetting
    {
        static readonly Regex Entry = new Regex("(\"Override_Fullscreen_Mode\"\\s*:\\s*)(-?\\d+)");

        static string FilePath
        {
            get
            {
                string game = SteamFolder.Find("Unturned");
                return game == null ? null : Path.Combine(game, "Preferences.json");
            }
        }

        public static bool Enabled
        {
            get
            {
                try
                {
                    string file = FilePath;
                    if (file == null || !File.Exists(file)) return false;
                    Match m = Entry.Match(File.ReadAllText(file));
                    return m.Success && m.Groups[2].Value == "1";
                }
                catch (Exception) { return false; }
            }
        }

        // 成功したら null、失敗したら理由を返す
        public static string Set(bool on)
        {
            try
            {
                string file = FilePath;
                if (file == null || !File.Exists(file))
                    return "Unturned の設定ファイル (Preferences.json) が見つかりません。\nゲームを一度起動して終了してから、もう一度試してください。";
                string text = File.ReadAllText(file);
                if (!Entry.IsMatch(text))
                    return "Preferences.json に画面モードの項目が見つかりませんでした。";
                string changed = Entry.Replace(text, "${1}" + (on ? "1" : "-1"), 1);
                if (changed != text) File.WriteAllText(file, changed, new UTF8Encoding(false));
                return null;
            }
            catch (Exception ex) { return "画面モードを変更できませんでした。\n" + ex.Message; }
        }
    }

    // 連携モジュールを作って Unturned\Modules に入れる / 外す
    static class LinkInstaller
    {
        public const int LinkVersion = 17;     // GameLink.cs を変えたときだけ上げる
        const int LoaderVersion = 1;           // GameLinkLoader.cs を変えたときだけ上げる
        const string ModuleName = "UnturnedOverlayLink";
        const string LoaderName = "UnturnedOverlayLoader";

        static string Folder
        {
            get
            {
                string game = SteamFolder.Find("Unturned");
                return game == null ? null : Path.Combine(Path.Combine(game, "Modules"), ModuleName);
            }
        }

        static string ModuleFile(string folder) { return Path.Combine(folder, ModuleName + ".module"); }
        static string PayloadList(string folder) { return Path.Combine(folder, "payload.txt"); }
        static string LoaderMark { get { return "\"1.1.0." + LoaderVersion + "\""; } }
        static string PayloadPrefix { get { return ModuleName + "_" + LinkVersion + "_"; } }

        public static bool Installed
        {
            get
            {
                string f = Folder;
                return f != null && File.Exists(ModuleFile(f));
            }
        }

        static bool LoaderReady(string folder)
        {
            return File.Exists(ModuleFile(folder)) && File.ReadAllText(ModuleFile(folder)).Contains(LoaderMark)
                && File.Exists(Path.Combine(folder, LoaderName + ".dll"));
        }

        static bool PayloadReady(string folder)
        {
            if (!File.Exists(PayloadList(folder))) return false;
            string name = File.ReadAllText(PayloadList(folder)).Trim();
            return name.StartsWith(PayloadPrefix) && File.Exists(Path.Combine(folder, name));
        }

        public static bool UpToDate
        {
            get
            {
                try { return LoaderReady(Folder) && PayloadReady(Folder); }
                catch (Exception) { return false; }
            }
        }

        // 成功したら null、失敗したら理由を返す。ゲームが起動中でも使える
        public static string Install()
        {
            string temp = null;
            try
            {
                string folder = Folder;
                string managed = SteamFolder.Find(@"Unturned\Unturned_Data\Managed");
                if (folder == null || managed == null) return "Unturned のフォルダーが見つかりません。";
                temp = Path.Combine(Path.GetTempPath(), "UnturnedOverlay_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(temp);
                bool loader = !LoaderReady(folder), payload = !PayloadReady(folder);
                // 同じ名前の部品は読み直してもらえないので、毎回違う名前にする
                string payloadName = PayloadPrefix + DateTime.UtcNow.Ticks;
                string error = null;
                if (loader) error = Compile(temp, managed, "GameLinkLoader.cs", LoaderName);
                if (error == null && payload) error = Compile(temp, managed, "GameLink.cs", payloadName);
                if (error != null) return error;

                Directory.CreateDirectory(folder);
                if (payload)
                {
                    File.Copy(Path.Combine(temp, payloadName + ".dll"), Path.Combine(folder, payloadName + ".bytes"), true);
                    File.WriteAllText(PayloadList(folder), payloadName + ".bytes");   // 最後に書く (読み込み役への合図)
                    foreach (string old in Directory.GetFiles(folder, ModuleName + "_*.bytes"))
                        if (Path.GetFileName(old) != payloadName + ".bytes") TryDelete(old);
                }
                if (loader)
                {
                    File.Copy(Path.Combine(temp, LoaderName + ".dll"), Path.Combine(folder, LoaderName + ".dll"), true);
                    File.WriteAllText(ModuleFile(folder),
                        "{\r\n  \"IsEnabled\": true,\r\n  \"Name\": \"" + ModuleName + "\",\r\n  \"Version\": " + LoaderMark + ",\r\n"
                        + "  \"Dependencies\": [],\r\n  \"Assemblies\": [ { \"Path\": \"/" + LoaderName
                        + ".dll\", \"Role\": \"Client\", \"Load_As_Byte_Array\": true } ]\r\n}\r\n");
                }
                TryDelete(Path.Combine(folder, ModuleName + ".dll"));   // v13 までの形
                return null;
            }
            catch (Exception ex) { return "連携モジュールを入れられませんでした。\n" + ex.Message; }
            finally
            {
                try { if (temp != null) Directory.Delete(temp, true); }
                catch (Exception) { }
            }
        }

        static void TryDelete(string file)
        {
            try { File.Delete(file); }
            catch (Exception) { }   // 起動中のゲームが使っているときは、次の機会に消す
        }

        static string Compile(string temp, string managed, string sourceName, string name)
        {
            string csc = Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "csc.exe");
            if (!File.Exists(csc)) return "Windows のコンパイラ (csc.exe) が見つかりません。";
            string source = Path.Combine(temp, sourceName);
            using (Stream input = typeof(LinkInstaller).Assembly.GetManifestResourceStream(sourceName))
            using (FileStream output = File.Create(source)) input.CopyTo(output);

            string dll = Path.Combine(temp, name + ".dll");
            StringBuilder args = new StringBuilder();
            args.AppendLine("/nologo /utf8output /nostdlib+ /target:library /optimize+ /codepage:65001");
            args.AppendLine("/out:\"" + dll + "\"");
            // ゲームの部品どうしが参照し合っているので、同じフォルダーの DLL をすべて渡す
            foreach (string file in Directory.GetFiles(managed, "*.dll"))
                args.AppendLine("/r:\"" + file + "\"");
            args.AppendLine("\"" + source + "\"");
            string rsp = Path.Combine(temp, name + ".rsp");
            File.WriteAllText(rsp, args.ToString(), Encoding.UTF8);

            ProcessStartInfo info = new ProcessStartInfo(csc, "/noconfig @\"" + rsp + "\"");
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.StandardOutputEncoding = Encoding.UTF8;
            using (Process p = Process.Start(info))
            {
                string log = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode == 0 && File.Exists(dll)) return null;
                return "連携モジュールを作れませんでした。\n\n" + (log.Length > 1200 ? log.Substring(0, 1200) : log);
            }
        }

        // 起動中なら、読み込み役が合図のファイルが消えたことに気づいて止まる
        public static string Uninstall()
        {
            try
            {
                string folder = Folder;
                if (folder == null || !Directory.Exists(folder)) return null;
                File.Delete(ModuleFile(folder));
                File.Delete(PayloadList(folder));
                foreach (string f in Directory.GetFiles(folder, "UnturnedOverlay*")) TryDelete(f);
                if (Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder);
                return null;
            }
            catch (Exception ex) { return "連携モジュールを外せませんでした。\n" + ex.Message; }
        }
    }

    static class SteamFolder
    {
        // Steam のすべてのライブラリ (別ドライブも含む) の steamapps\common
        static List<string> Commons()
        {
            List<string> result = new List<string>();
            try
            {
                string steam = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
                if (string.IsNullOrEmpty(steam)) return result;
                steam = steam.Replace('/', '\\');
                result.Add(Path.Combine(steam, @"steamapps\common"));
                string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
                if (File.Exists(vdf))
                {
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    {
                        string dir = Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), @"steamapps\common");
                        if (!result.Contains(dir)) result.Add(dir);
                    }
                }
            }
            catch (Exception) { }
            return result;
        }

        // 最初に見つかったフォルダーを返す
        public static string Find(params string[] names)
        {
            foreach (string name in names)
                foreach (string common in Commons())
                {
                    string dir = Path.Combine(common, name);
                    if (Directory.Exists(dir)) return dir;
                }
            return null;
        }
    }

    // シングルプレイの設定ファイルを探す (読むだけ)
    static class Singleplayer
    {
        // mode: 0 = 自動 (最後に更新された難易度)、1～3 = Easy / Normal / Hard
        public static string FindConfig(int mode)
        {
            string worlds = SteamFolder.Find(@"Unturned\Worlds");
            if (worlds == null) return null;
            string pattern = mode == 0 ? "Config_*Difficulty.txt"
                : "Config_" + ServerConfig.Modes[mode - 1] + "Difficulty.txt";
            string file = Newest(worlds, pattern);
            return file != null ? file : Newest(worlds, "Config.json");
        }

        static string Newest(string worlds, string pattern)
        {
            string best = null;
            DateTime bestTime = DateTime.MinValue;
            foreach (string slot in Directory.GetDirectories(worlds, "Singleplayer_*"))
                foreach (string file in Directory.GetFiles(slot, pattern))
                {
                    DateTime t = File.GetLastWriteTimeUtc(file);
                    if (best == null || t > bestTime) { best = file; bestTime = t; }
                }
            return best;
        }
    }

    // Windows へのサインイン時に常駐させる設定 (現在のユーザーだけ)
    static class AutoStart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "UnturnedOverlay";

        static string Command
        {
            get
            {
                string exe = File.Exists(SelfUpdate.HomeExe) ? SelfUpdate.HomeExe : Application.ExecutablePath;
                return "\"" + exe + "\" /tray";
            }
        }

        public static bool Enabled
        {
            get
            {
                try
                {
                    using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))
                        return k != null && k.GetValue(ValueName) != null;
                }
                catch (Exception) { return false; }
            }
        }

        public static bool Set(bool on)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(ValueName, Command);
                    else k.DeleteValue(ValueName, false);
                }
                return true;
            }
            catch (Exception) { return false; }
        }
    }

    // ---------------- サーバー設定の読み込み ----------------
    class ServerSetting
    {
        public string Key;       // 例: Items.Respawn_Time
        public string Label;
        public double[] Defaults; // Easy, Normal, Hard
        public ServerSetting(string key, string label, double easy, double normal, double hard)
        {
            Key = key;
            Label = label;
            Defaults = new double[] { easy, normal, hard };
        }
    }

    // Config.txt (現行) と Config.json (旧形式) を読むだけのクラス。ファイルは変更しない。
    class ServerConfig
    {
        public static readonly string[] Modes = { "Easy", "Normal", "Hard" };
        public static readonly ServerSetting[] Settings = {
            new ServerSetting("Items.Respawn_Time", "アイテム再出現", 50, 100, 150),
            new ServerSetting("Items.Despawn_Dropped_Time", "落とした物が消滅", 600, 600, 600),
            new ServerSetting("Items.Despawn_Natural_Time", "自然の物が消滅", 900, 900, 900),
            new ServerSetting("Vehicles.Respawn_Time", "乗り物再出現", 300, 300, 300),
            new ServerSetting("Zombies.Respawn_Day_Time", "ゾンビ再出現(昼)", 360, 360, 360),
            new ServerSetting("Zombies.Respawn_Night_Time", "ゾンビ再出現(夜)", 30, 30, 30),
            new ServerSetting("Animals.Respawn_Time", "動物再出現", 180, 180, 180)
        };

        public int GuessedMode = 1;
        readonly bool json;
        readonly Dictionary<string, double> values =
            new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        public ServerConfig(string path)
        {
            string text = File.ReadAllText(path);
            json = text.TrimStart().StartsWith("{");
            if (json) ReadJson(text); else ReadText(text);
            GuessedMode = GuessMode(path);
        }

        // 値が書かれていればそれを、空欄なら難易度ごとの初期値を返す
        public double Get(ServerSetting s, int mode, out bool isDefault)
        {
            double v;
            string key = json ? Modes[mode] + "." + s.Key : s.Key;
            isDefault = !values.TryGetValue(key, out v);
            return isDefault ? s.Defaults[mode] : v;
        }

        void Put(string key, string raw)
        {
            double v;
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) values[key] = v;
        }

        void ReadText(string text)
        {
            bool foundSection = false;
            string section = "", pending = "";
            foreach (string rawLine in text.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line == "" || line.StartsWith(">") || line.StartsWith("//") || line.StartsWith("#")) continue;
                if (line == "{")
                {
                    section = pending;
                    if (section == "Items" || section == "Zombies") foundSection = true;
                    continue;
                }
                if (line.StartsWith("}")) { section = ""; continue; }
                string[] parts = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                string name = parts[0].Trim('"');
                if (parts.Length == 1) { pending = name; continue; }
                if (parts[1] == "{")
                {
                    section = name;
                    if (section == "Items" || section == "Zombies") foundSection = true;
                    continue;
                }
                Put(section + "." + name, parts[1].Trim('"'));
            }
            if (!foundSection) throw new InvalidDataException("no sections");
        }

        void ReadJson(string text)
        {
            System.Web.Script.Serialization.JavaScriptSerializer js =
                new System.Web.Script.Serialization.JavaScriptSerializer();
            Dictionary<string, object> root = js.DeserializeObject(text) as Dictionary<string, object>;
            bool found = false;
            if (root != null)
            {
                foreach (string mode in Modes)
                {
                    if (!root.ContainsKey(mode)) continue;
                    Dictionary<string, object> sections = root[mode] as Dictionary<string, object>;
                    if (sections == null) continue;
                    found = true;
                    foreach (KeyValuePair<string, object> sec in sections)
                    {
                        Dictionary<string, object> items = sec.Value as Dictionary<string, object>;
                        if (items == null) continue;
                        foreach (KeyValuePair<string, object> kv in items)
                            Put(mode + "." + sec.Key + "." + kv.Key,
                                Convert.ToString(kv.Value, CultureInfo.InvariantCulture));
                    }
                }
            }
            if (!found) throw new InvalidDataException("no difficulty");
        }

        // ファイル名、または Server\Commands.dat の Mode から難易度を推測する
        static int GuessMode(string path)
        {
            string name = Path.GetFileName(path);
            for (int i = 0; i < Modes.Length; i++)
                if (name.IndexOf(Modes[i], StringComparison.OrdinalIgnoreCase) >= 0) return i;
            try
            {
                string commands = Path.Combine(Path.Combine(Path.GetDirectoryName(path), "Server"), "Commands.dat");
                if (File.Exists(commands))
                {
                    foreach (string line in File.ReadAllLines(commands))
                    {
                        string[] p = line.Trim().Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (p.Length < 2) continue;
                        if (!p[0].Equals("Mode", StringComparison.OrdinalIgnoreCase)
                            && !p[0].Equals("Difficulty", StringComparison.OrdinalIgnoreCase)) continue;
                        for (int i = 0; i < Modes.Length; i++)
                            if (p[1].Equals(Modes[i], StringComparison.OrdinalIgnoreCase)) return i;
                    }
                }
            }
            catch (Exception) { }
            return 1;
        }
    }

    // ---------------- ショートカットキー ----------------
    class HotkeyWindow : NativeWindow
    {
        public event Action<int> Pressed;
        readonly List<int> ids = new List<int>();

        public HotkeyWindow() { CreateHandle(new CreateParams()); }

        public bool Register(int id, string text)
        {
            if (string.IsNullOrEmpty(text)) return true;   // 未設定
            uint mods = Native.MOD_NOREPEAT;
            Keys key = Keys.None;
            foreach (string raw in text.Split('+'))
            {
                string p = raw.Trim();
                if (p == "Ctrl") mods |= Native.MOD_CONTROL;
                else if (p == "Alt") mods |= Native.MOD_ALT;
                else if (p == "Shift") mods |= Native.MOD_SHIFT;
                else
                {
                    try { key = (Keys)Enum.Parse(typeof(Keys), p, true); }
                    catch (Exception) { return false; }
                }
            }
            if (key == Keys.None) return false;
            if (!Native.RegisterHotKey(Handle, id, mods, (uint)key)) return false;
            ids.Add(id);
            return true;
        }

        public void UnregisterAll()
        {
            foreach (int id in ids) Native.UnregisterHotKey(Handle, id);
            ids.Clear();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && Pressed != null) Pressed(m.WParam.ToInt32());
            base.WndProc(ref m);
        }
    }

    // ---------------- オーバーレイ共通 ----------------
    class ToolButton
    {
        public string Text;
        public Rectangle Bounds;
        public Action OnClick;
    }

    abstract class OverlayForm : Form
    {
        protected readonly App app;
        protected float scale;
        protected Font textFont;
        protected Font smallFont;
        readonly float dpiScale;
        protected readonly List<ToolButton> buttons = new List<ToolButton>();
        protected Rectangle toolbar;
        protected static readonly Color Accent = Color.FromArgb(120, 200, 90);
        bool editing;

        protected OverlayForm(App app)
        {
            this.app = app;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpiScale = g.DpiX / 96f;
            SetScalePercent(100);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Key;
            TransparencyKey = Theme.Key;
            DoubleBuffered = true;
            TopMost = true;
        }

        protected void SetScalePercent(int percent)
        {
            scale = dpiScale * Math.Max(50, Math.Min(300, percent)) / 100f;
            if (textFont != null) textFont.Dispose();
            if (smallFont != null) smallFont.Dispose();
            textFont = new Font("Yu Gothic UI", 15 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
            smallFont = new Font("Yu Gothic UI", 12 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        protected int Px(double v) { return (int)Math.Round(v * scale); }

        public bool Editing { get { return editing; } }

        public virtual void SetEditing(bool on)
        {
            editing = on;
            UpdateStyles();      // クリック透過の切り替え
            RebuildLayout();
        }

        // 100% にするとクリック透過が効かなくなるため 99% を上限にする
        public void SetOpacityPercent(int percent)
        {
            Opacity = Math.Max(20, Math.Min(99, percent)) / 100.0;
        }

        public abstract void RebuildLayout();

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW;
                if (!editing) cp.ExStyle |= Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Alt+F4 では閉じずに隠す
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                app.HideOverlay(this);
            }
            base.OnFormClosing(e);
        }

        protected void LayoutButtons(Rectangle area, string[] texts, Action[] actions)
        {
            toolbar = area;
            buttons.Clear();
            int x = area.X + Px(4);
            for (int i = 0; i < texts.Length; i++)
            {
                int w = TextRenderer.MeasureText(texts[i], smallFont).Width + Px(8);
                ToolButton b = new ToolButton();
                b.Text = texts[i];
                b.OnClick = actions[i];
                b.Bounds = new Rectangle(x, area.Y + Px(3), w, area.Height - Px(6));
                buttons.Add(b);
                x += w + Px(4);
            }
        }

        protected ToolButton ButtonAt(Point p)
        {
            if (!editing) return null;
            foreach (ToolButton b in buttons) if (b.Bounds.Contains(p)) return b;
            return null;
        }

        protected void DrawToolbar(Graphics g)
        {
            using (SolidBrush b = new SolidBrush(Theme.Mix(Theme.Fill, Color.Gray, 0.15))) g.FillRectangle(b, toolbar);
            foreach (ToolButton t in buttons)
            {
                Theme.DrawBox(g, t.Bounds, Theme.Fill);
                Theme.DrawText(g, t.Text, smallFont, t.Bounds, Theme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        protected void DrawEditBorder(Graphics g)
        {
            using (Pen p = new Pen(Accent, 2)) g.DrawRectangle(p, 1, 1, ClientSize.Width - 2, ClientSize.Height - 2);
        }

        protected void ShowOpacityMenu(int current, Action<int> set)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            foreach (int v in new int[] { 40, 55, 70, 80, 85, 90, 100 })
            {
                int value = v;
                ToolStripMenuItem item = new ToolStripMenuItem("濃さ " + value + "%");
                item.Checked = (value == current);
                item.Click += delegate { set(value); };
                menu.Items.Add(item);
            }
            menu.Show(Cursor.Position);
        }

        public static void EnsureOnScreen(Form f)
        {
            foreach (Screen s in Screen.AllScreens)
            {
                Rectangle r = Rectangle.Intersect(s.WorkingArea, f.Bounds);
                if (r.Width >= 40 && r.Height >= 20) return;
            }
            f.Location = new Point(Screen.PrimaryScreen.WorkingArea.X + 20, Screen.PrimaryScreen.WorkingArea.Y + 40);
        }
    }

    // ---------------- タイマー ----------------
    class TimerForm : OverlayForm
    {
        bool pressed, dragging;
        List<TimerItem> shown = new List<TimerItem>();   // いま画面に出している行
        Point downScreen, downLocation;

        public TimerForm(App app) : base(app)
        {
            Text = "Unturned Overlay - Timer";
            Location = new Point(app.Cfg.TimerX, app.Cfg.TimerY);
            ApplySettings();
            EnsureOnScreen(this);
        }

        public void ApplySettings()
        {
            SetScalePercent(app.Cfg.TimerScale);
            SetOpacityPercent(app.Cfg.TimerOpacity);
            RebuildLayout();
        }

        int RowHeight { get { return Px(32); } }
        int RowPitch { get { return RowHeight + Px(4); } }

        public override void RebuildLayout()
        {
            shown = new List<TimerItem>();
            foreach (TimerItem t in app.Cfg.Timers)
                if (Editing || !app.Cfg.HideIdle || t.Running) shown.Add(t);
            int rows = Math.Max(1, shown.Count);
            int bar = Editing ? Px(30) : 0;
            ClientSize = new Size(Px(250), rows * RowPitch + bar);
            LayoutButtons(new Rectangle(0, rows * RowPitch, ClientSize.Width, bar),
                new string[] { "＋追加", "濃さ", "設定", "完了" },
                new Action[] { AddTimer, ChangeOpacity, app.OpenSettings, app.LeaveEditing });
            Invalidate();
        }

        void ChangeOpacity()
        {
            ShowOpacityMenu(app.Cfg.TimerOpacity, delegate(int v)
            {
                app.Cfg.TimerOpacity = v;
                SetOpacityPercent(v);
                app.Save();
            });
        }

        void AddTimer() { AddTimer(this); }

        public void AddTimer(Form owner)
        {
            TimerItem t = new TimerItem();
            if (EditDialog(t, owner))
            {
                app.Cfg.Timers.Add(t);
                app.TimersChanged();
            }
        }

        public void ImportServerConfig(Form owner)
        {
            string path;
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "サーバーの Config.txt を選ぶ";
                d.Filter = "Unturned の設定|Config*.txt;Config*.json|すべてのファイル|*.*";
                string dir = SteamFolder.Find(@"U3DS\Servers", @"Unturned\Servers", "Unturned");
                if (dir != null) d.InitialDirectory = dir;
                if (app.ShowModal(d, owner) != DialogResult.OK) return;
                path = d.FileName;
            }
            ServerConfig config;
            try { config = new ServerConfig(path); }
            catch (Exception)
            {
                app.ShowError("この設定ファイルは読み取れませんでした。\nサーバーのフォルダーにある Config.txt を選んでください。", owner);
                return;
            }
            using (ImportDialog d = new ImportDialog(config))
            {
                if (app.ShowModal(d, owner) != DialogResult.OK) return;
                foreach (ServerSetting s in d.Selected())
                {
                    bool isDefault;
                    int seconds = (int)Math.Round(Math.Min(359999, config.Get(s, d.Mode, out isDefault)));
                    if (seconds < 1) continue;
                    // 以前読み込んだ項目は、増やさずに時間だけ更新する
                    TimerItem target = null;
                    foreach (TimerItem t in app.Cfg.Timers) if (t.Source == s.Key && t.Origin == "") target = t;
                    if (target == null)
                    {
                        target = new TimerItem();
                        target.Name = s.Label + " (サーバー)";
                        target.Source = s.Key;
                        app.Cfg.Timers.Add(target);
                    }
                    target.Seconds = seconds;
                }
            }
            app.TimersChanged();
        }

        public bool EditDialog(TimerItem t, Form owner)
        {
            using (TimerDialog d = new TimerDialog(t))
            {
                if (app.ShowModal(d, owner) != DialogResult.OK) return false;
                t.Name = d.ItemName;
                t.Repeat = d.RepeatOn;
                t.Trigger = d.Trigger;
                if (t.Seconds != d.TotalSeconds)
                {
                    if (t.Source == "death") t.Source = "";
                    app.DetachFromSingleplayer(t);   // 手で決めた時間を優先する
                    t.Seconds = d.TotalSeconds;
                    t.Stop();
                }
                return true;
            }
        }

        public static string Format(double seconds)
        {
            int s = (int)Math.Ceiling(Math.Max(0, seconds));
            if (s >= 3600) return string.Format("{0}:{1:00}:{2:00}", s / 3600, s / 60 % 60, s % 60);
            return string.Format("{0}:{1:00}", s / 60, s % 60);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            List<TimerItem> list = shown;
            int w = ClientSize.Width;
            if (list.Count == 0)
            {
                Rectangle empty = new Rectangle(0, 0, w, RowHeight);
                Theme.DrawBox(g, empty, Theme.Fill);
                Theme.DrawText(g, "タイマーがありません", smallFont, empty, Theme.SubText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            for (int i = 0; i < list.Count; i++)
            {
                TimerItem t = list[i];
                Rectangle row = new Rectangle(0, i * RowPitch, w, RowHeight);
                Color fore = Theme.SubText;
                string right = Format(t.Seconds);
                Theme.DrawBox(g, row, Theme.Fill);
                if (t.Running)
                {
                    double rem = t.Remaining();
                    double ratio = 1;
                    Color bar;
                    fore = Theme.Text;
                    if (rem <= 0)
                    {
                        // 終了後 30 秒間は点滅
                        bool flash = rem > -30 && (Environment.TickCount / 500) % 2 == 0;
                        bar = flash ? Theme.Alert : Theme.AlertDim;
                        right = "終了";
                    }
                    else
                    {
                        ratio = Math.Min(1, rem / Math.Max(1, t.Seconds));
                        bar = rem <= 30 ? Theme.Soon : Theme.Running;
                        right = Format(rem);
                    }
                    using (SolidBrush b = new SolidBrush(bar))
                        g.FillRectangle(b, 1, row.Y + 1, (int)((w - 2) * ratio), row.Height - 2);
                }
                int timeW = Px(80);
                Rectangle nameRect = new Rectangle(Px(8), row.Y, w - timeW - Px(16), row.Height);
                Rectangle timeRect = new Rectangle(w - timeW - Px(8), row.Y, timeW, row.Height);
                Theme.DrawText(g, t.Name, textFont, nameRect, fore,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                Theme.DrawText(g, right, textFont, timeRect, fore,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            if (Editing)
            {
                DrawToolbar(g);
                DrawEditBorder(g);
            }
        }

        int RowAt(Point p)
        {
            if (p.Y < 0) return -1;
            int i = p.Y / RowPitch;
            return i < shown.Count ? i : -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            pressed = true;
            dragging = false;
            downScreen = Cursor.Position;
            downLocation = Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!pressed) return;
            Point c = Cursor.Position;
            int dx = c.X - downScreen.X, dy = c.Y - downScreen.Y;
            if (Math.Abs(dx) + Math.Abs(dy) > Px(5)) dragging = true;
            if (dragging) Location = new Point(downLocation.X + dx, downLocation.Y + dy);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right)
            {
                int r = RowAt(e.Location);
                if (r >= 0) ShowRowMenu(r);
                return;
            }
            if (e.Button != MouseButtons.Left || !pressed) return;
            pressed = false;
            if (dragging)
            {
                dragging = false;
                app.Cfg.TimerX = Left;
                app.Cfg.TimerY = Top;
                app.Save();
                return;
            }
            ToolButton b = ButtonAt(e.Location);
            if (b != null) { b.OnClick(); return; }
            int i = RowAt(e.Location);
            if (i >= 0) app.ToggleTimer(shown[i]);
        }

        void ShowRowMenu(int index)
        {
            TimerItem t = shown[index];
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("最初からスタート", null, delegate { t.Start(); app.TimersChanged(); });
            menu.Items.Add("リセット", null, delegate { t.Stop(); app.TimersChanged(); });
            menu.Items.Add("名前と時間を変更...", null, delegate { if (EditDialog(t, this)) app.TimersChanged(); });
            menu.Items.Add("上へ移動", null, delegate { app.MoveTimer(t, -1); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("削除", null, delegate { app.DeleteTimer(t); });
            menu.Show(Cursor.Position);
        }
    }

    // ---------------- マップ ----------------
    class MapForm : OverlayForm
    {
        enum DragMode { None, Press, Pan, Move, Resize }

        Bitmap image;
        string loadError = "";
        DragMode mode = DragMode.None;
        Point downScreen, downLocation;
        Size downSize;
        double downCx, downCy;
        Bitmap scaled;               // 今の拡大率で描いておいた画像 (現在地が動くたびに拡大し直さないため)
        MapItem autoItem;            // 連携中にゲームの持ち物から選んだマップ
        string autoKey = "", shownExtra = "";
        bool lastUseChart = true;
        GameLink link;
        bool hasPosition;
        double playerX, playerY, playerYaw;

        public MapForm(App app) : base(app)
        {
            Text = "Unturned Overlay - Map";
            int w = app.Cfg.MapSizeW > 0 ? app.Cfg.MapSizeW : Px(360);
            int h = app.Cfg.MapSizeH > 0 ? app.Cfg.MapSizeH : Px(360);
            ClientSize = new Size(w, h);
            if (app.Cfg.MapX == -1)
                Location = new Point(Screen.PrimaryScreen.WorkingArea.Right - w - 20, app.Cfg.MapY);
            else
                Location = new Point(app.Cfg.MapX, app.Cfg.MapY);
            SetOpacityPercent(app.Cfg.MapOpacity);
            LoadCurrent();
            RebuildLayout();
            EnsureOnScreen(this);
        }

        MapItem Current
        {
            get
            {
                if (autoItem != null) return autoItem;
                int i = app.Cfg.CurrentMap;
                return (i >= 0 && i < app.Cfg.Maps.Count) ? app.Cfg.Maps[i] : null;
            }
        }

        // 同じマップの Chart.png と Map.png は座標が同じなので、ピンを共有する
        List<Pin> Pins
        {
            get
            {
                MapItem m = Current;
                return m == null ? new List<Pin>() : PinsOf(m);
            }
        }

        List<Pin> PinsOf(MapItem m)
        {
                if (!IsGameImage(m.FilePath)) return m.Pins;
                string dir = Path.GetDirectoryName(m.FilePath);
                MapItem first = null;
                foreach (MapItem x in app.Cfg.Maps)
                {
                    if (!IsGameImage(x.FilePath)) continue;
                    if (!string.Equals(Path.GetDirectoryName(x.FilePath), dir, StringComparison.OrdinalIgnoreCase)) continue;
                    if (x.Pins.Count > 0) return x.Pins;
                    if (first == null) first = x;
                }
                return first != null ? first.Pins : m.Pins;
        }

        // 死亡地点や救援物資のピンを、そのマップに立てる
        public void AddAutoPin(string level, string kind, LinkPoint at, string name, int color, long expire)
        {
            if (!IsLocalPath(level)) return;
            try
            {
                string file = Path.GetFullPath(Path.Combine(level, "Map.png"));
                List<Pin> pins = PinsOf(app.Cfg.Maps[FindOrAdd(file, 3)]);
                if (kind == "death") pins.RemoveAll(delegate(Pin x) { return x.Kind == "death"; });
                Pin p = new Pin();
                p.Kind = kind;
                p.X = at.X;
                p.Y = at.Y;
                p.Name = name;
                p.Color = color;
                p.ExpireUtcTicks = expire;
                pins.Add(p);
                Invalidate();
            }
            catch (Exception) { }
        }

        static bool IsLocalPath(string path)
        {
            return !string.IsNullOrEmpty(path) && !path.StartsWith("\\\\") && !path.StartsWith("//");
        }

        static bool IsGameImage(string path)
        {
            string name = Path.GetFileName(path);
            return string.Equals(name, "Chart.png", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Map.png", StringComparison.OrdinalIgnoreCase);
        }

        // 連携モジュールの情報に合わせて、マップの種類と現在地を切り替える
        public void UpdateLink(GameLink link)
        {
            string key = "";
            bool useChart = false;
            this.link = link;
            if (app.Cfg.LinkMap && link.Alive && app.MapAvailable && IsLocalPath(link.Level))
            {
                // 死亡直後で地図を失っているときは、直前と同じ種類の画像を使う
                useChart = link.Chart || link.Gps ? link.Chart && (!link.Gps || app.Cfg.GpsImage == 1) : lastUseChart;
                lastUseChart = useChart;
                key = link.Level + (useChart ? "|chart" : "|map");
            }
            if (key != autoKey)
            {
                autoKey = key;
                mode = DragMode.None;
                autoItem = null;
                if (key != "")
                {
                    try
                    {
                        string file = Path.GetFullPath(Path.Combine(link.Level, useChart ? "Chart.png" : "Map.png"));
                        autoItem = app.Cfg.Maps[FindOrAdd(file, useChart ? 1 : 3)];
                    }
                    catch (Exception) { }
                }
                LoadCurrent();
                Invalidate();
            }

            string extra = key == "" ? "" : link.MapExtra + app.Cfg.ShowPlaces + app.Cfg.ShowMarkers + app.Cfg.ShowBosses + app.Cfg.AreaBuildings;
            if (key != "" && app.Cfg.ShowAreas)
                foreach (LinkArea a in link.Areas) extra += AreaText(a) + a.X0 + a.Y0;   // 残り時間は 1 秒ごとに変わる
            if (extra != shownExtra) { shownExtra = extra; Invalidate(); }

            bool show = autoItem != null && link.HasPosition;
            if (!show)
            {
                if (hasPosition) { hasPosition = false; Invalidate(); }
                return;
            }
            bool moved = !hasPosition || Math.Abs(playerX - link.X) > 0.00005 || Math.Abs(playerY - link.Y) > 0.00005
                || Math.Abs(playerYaw - link.Yaw) > 0.5;
            hasPosition = true;
            if (!moved) return;
            playerX = link.X;
            playerY = link.Y;
            playerYaw = link.Yaw;
            FollowPlayer();
            Invalidate();
        }

        // 現在地を中央にする (画像の外側は見せない)
        void FollowPlayer()
        {
            if (!hasPosition || !app.Cfg.FollowPlayer || Editing || image == null || autoItem == null) return;
            RectangleF r = ImageRect();
            autoItem.CenterX = CenterInside(playerX, ClientSize.Width / 2.0 / r.Width);
            autoItem.CenterY = CenterInside(playerY, ClientSize.Height / 2.0 / r.Height);
        }

        static double CenterInside(double v, double half)
        {
            return half >= 0.5 ? 0.5 : Clamp(v, half, 1 - half);
        }

        int FindOrAdd(string file, double zoom)
        {
            for (int i = 0; i < app.Cfg.Maps.Count; i++)
                if (string.Equals(app.Cfg.Maps[i].FilePath, file, StringComparison.OrdinalIgnoreCase)) return i;
            MapItem m = new MapItem();
            m.FilePath = file;
            m.Name = Path.GetFileName(Path.GetDirectoryName(file)) + " / " + Path.GetFileName(file);
            m.Zoom = zoom;
            app.Cfg.Maps.Add(m);
            if (app.Cfg.CurrentMap < 0) app.Cfg.CurrentMap = 0;
            return app.Cfg.Maps.Count - 1;
        }

        public override void SetEditing(bool on)
        {
            base.SetEditing(on);
            FollowPlayer();
        }

        public override void RebuildLayout()
        {
            LayoutButtons(new Rectangle(0, 0, ClientSize.Width, Editing ? Px(30) : 0),
                new string[] { "画像を開く", "切替", "全体", "濃さ", "完了" },
                new Action[] { OpenImage, SwitchMap, ResetView, ChangeOpacity, app.LeaveEditing });
            Invalidate();
        }

        void ChangeOpacity()
        {
            ShowOpacityMenu(app.Cfg.MapOpacity, delegate(int v)
            {
                app.Cfg.MapOpacity = v;
                SetOpacityPercent(v);
                app.Save();
            });
        }

        void ResetView()
        {
            MapItem m = Current;
            if (m == null) return;
            m.Zoom = 1;
            m.CenterX = 0.5;
            m.CenterY = 0.5;
            app.Save();
            Invalidate();
        }

        void OpenImage()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "マップ画像を選ぶ";
                d.Filter = "画像|*.png;*.jpg;*.jpeg;*.bmp|すべてのファイル|*.*";
                string dir = SteamFolder.Find(@"Unturned\Maps");
                if (dir != null) d.InitialDirectory = dir;
                if (app.ShowModal(d, this) != DialogResult.OK) return;

                int index = FindOrAdd(d.FileName, 1);
                SelectMap(index);
            }
        }

        void SelectMap(int index)
        {
            app.Cfg.CurrentMap = index;
            app.Save();
            LoadCurrent();
            Invalidate();
        }

        void SwitchMap()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            if (autoItem != null)
            {
                ToolStripItem note = menu.Items.Add("ゲーム連携中: 持っている地図 / GPS に合わせて自動で切り替えています");
                note.Enabled = false;
                menu.Show(Cursor.Position);
                return;
            }
            for (int i = 0; i < app.Cfg.Maps.Count; i++)
            {
                int index = i;
                ToolStripMenuItem item = new ToolStripMenuItem(app.Cfg.Maps[i].Name.Replace("&", "&&"));
                item.Checked = (i == app.Cfg.CurrentMap);
                item.Click += delegate { SelectMap(index); };
                menu.Items.Add(item);
            }
            if (Current != null)
            {
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("今のマップを一覧から外す (ピンも消えます)", null, delegate { RemoveCurrent(); });
            }
            if (menu.Items.Count == 0)
            {
                ToolStripItem none = menu.Items.Add("先に「画像を開く」で追加してください");
                none.Enabled = false;
            }
            menu.Show(Cursor.Position);
        }

        void RemoveCurrent()
        {
            MapItem m = Current;
            if (m == null) return;
            app.Cfg.Maps.Remove(m);
            SelectMap(app.Cfg.Maps.Count > 0 ? 0 : -1);
        }

        void LoadCurrent()
        {
            if (image != null) { image.Dispose(); image = null; }
            DropScaled();
            loadError = "";
            MapItem m = Current;
            if (m == null) return;
            try
            {
                using (FileStream fs = File.OpenRead(m.FilePath))
                using (Image src = Image.FromStream(fs))
                {
                    // 大きすぎる画像は長辺 4096px まで縮める
                    double k = Math.Min(1.0, 4096.0 / Math.Max(src.Width, src.Height));
                    int w = Math.Max(1, (int)(src.Width * k));
                    int h = Math.Max(1, (int)(src.Height * k));
                    Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(b))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(src, new Rectangle(0, 0, w, h));
                    }
                    image = b;
                }
            }
            catch (Exception)
            {
                loadError = "画像を開けませんでした\n" + m.FilePath;
            }
        }

        void DropScaled()
        {
            if (scaled != null) scaled.Dispose();
            scaled = null;
        }

        void DrawMapImage(Graphics g, RectangleF r)
        {
            int w = Math.Max(1, (int)Math.Round(r.Width)), h = Math.Max(1, (int)Math.Round(r.Height));
            if (mode == DragMode.Resize || (long)w * h > 9000000)
            {
                g.InterpolationMode = mode == DragMode.None ? InterpolationMode.Bilinear : InterpolationMode.Low;
                g.DrawImage(image, r);
                return;
            }
            if (scaled == null || scaled.Width != w || scaled.Height != h)
            {
                DropScaled();
                scaled = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                using (Graphics sg = Graphics.FromImage(scaled))
                {
                    sg.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    sg.PixelOffsetMode = PixelOffsetMode.Half;
                    sg.DrawImage(image, new Rectangle(0, 0, w, h));
                }
            }
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(scaled, new Rectangle((int)Math.Round(r.X), (int)Math.Round(r.Y), w, h));
        }

        // 自分の位置と向き
        void DrawPlayer(Graphics g, RectangleF r)
        {
            float x = r.X + (float)playerX * r.Width, y = r.Y + (float)playerY * r.Height;
            float s = Px(9);
            GraphicsState state = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform((float)playerYaw);
            PointF[] arrow = { new PointF(0, -s), new PointF(s * 0.75f, s * 0.8f), new PointF(0, s * 0.4f), new PointF(-s * 0.75f, s * 0.8f) };
            using (SolidBrush b = new SolidBrush(Theme.Shade(Color.FromArgb(255, 235, 90))))
            using (Pen pen = new Pen(Color.Black, Math.Max(1.5f, 1.5f * scale)))
            {
                g.FillPolygon(b, arrow);
                g.DrawPolygon(pen, arrow);
            }
            g.Restore(state);
        }

        RectangleF ImageRect()
        {
            MapItem m = Current;
            double k = Math.Min((double)ClientSize.Width / image.Width, (double)ClientSize.Height / image.Height) * m.Zoom;
            double w = image.Width * k, h = image.Height * k;
            return new RectangleF((float)(ClientSize.Width / 2.0 - m.CenterX * w),
                                  (float)(ClientSize.Height / 2.0 - m.CenterY * h), (float)w, (float)h);
        }

        static double Clamp(double v, double lo, double hi) { return Math.Max(lo, Math.Min(hi, v)); }

        Rectangle GripRect
        {
            get { int s = Px(18); return new Rectangle(ClientSize.Width - s, ClientSize.Height - s, s, s); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle whole = ClientRectangle;
            Theme.DrawBox(g, whole, Theme.Fill);
            if (Current != null && image != null)
            {
                RectangleF r = ImageRect();
                g.SetClip(new Rectangle(1, 1, whole.Width - 2, whole.Height - 2));
                DrawMapImage(g, r);
                if (Theme.Night)
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(Math.Max(0, Math.Min(100, Theme.Strength)) * 3 / 2, 0, 0, 0)))
                        g.FillRectangle(b, whole);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                bool linked = autoItem != null && link != null && link.Alive;
                if (linked && app.Cfg.ShowAreas) DrawAreas(g, r);
                if (linked && app.Cfg.ShowPlaces && link.Gps) DrawPlaces(g, r);
                foreach (Pin p in Pins) DrawPin(g, p, r);
                if (linked && app.Cfg.ShowBosses) DrawBosses(g, r);
                if (linked && app.Cfg.ShowMarkers) DrawMarkers(g, r);
                if (hasPosition) DrawPlayer(g, r);
                g.SmoothingMode = SmoothingMode.Default;
                g.ResetClip();
                Theme.DrawFrame(g, whole);
            }
            else
            {
                string msg = loadError != "" ? loadError
                    : "マップ画像がありません\n" + app.Cfg.KeyEdit + " を押して「画像を開く」から追加";
                Theme.DrawText(g, msg, smallFont, whole, Theme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
            if (Editing)
            {
                DrawToolbar(g);
                using (SolidBrush b = new SolidBrush(Accent))
                {
                    Rectangle c = GripRect;
                    g.FillPolygon(b, new Point[] {
                        new Point(c.Right, c.Top), new Point(c.Right, c.Bottom), new Point(c.Left, c.Bottom) });
                }
                DrawEditBorder(g);
            }
        }

        double AreaRemaining(LinkArea a)
        {
            if (a.State == 1) return 0;
            if (a.State == 0) return Math.Max(0, a.Seconds);
            return Math.Max(0, app.RespawnSeconds(a.Zombie) - a.Seconds);
        }

        string AreaText(LinkArea a)
        {
            double rest = AreaRemaining(a);
            if (rest > 0) return (a.Zombie ? "ゾンビ " : "アイテム ") + TimerForm.Format(rest);
            return a.Zombie ? "ゾンビ復活" : "アイテム";
        }

        // 再出現の範囲。条件が成立したら塗りつぶし、待っている間は点線の枠だけにする
        void DrawAreas(Graphics g, RectangleF r)
        {
            foreach (LinkArea a in link.Areas)
            {
                Rectangle box = Rectangle.FromLTRB((int)(r.X + a.X0 * r.Width), (int)(r.Y + a.Y0 * r.Height),
                    (int)(r.X + a.X1 * r.Width), (int)(r.Y + a.Y1 * r.Height));
                if (box.Width < 2 || box.Height < 2 || !box.IntersectsWith(ClientRectangle)) continue;
                bool ready = AreaRemaining(a) <= 0;
                Color c = Theme.Shade(a.Zombie ? Color.FromArgb(200, 90, 255) : Color.FromArgb(70, 215, 255));
                List<Rectangle> parts = new List<Rectangle>();
                if (app.Cfg.AreaBuildings)
                    foreach (double[] b in a.Boxes)
                        parts.Add(Rectangle.FromLTRB((int)(r.X + b[0] * r.Width), (int)(r.Y + b[1] * r.Height),
                            (int)(r.X + b[2] * r.Width) + 1, (int)(r.Y + b[3] * r.Height) + 1));
                bool byBuilding = parts.Count > 0;
                if (!byBuilding) parts.Add(box);
                Rectangle around = parts[0];
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(byBuilding ? 110 : 70, c)))
                using (Pen pen = new Pen(c, Math.Max(1f, scale)))
                {
                    if (!ready) pen.DashStyle = DashStyle.Dash;
                    foreach (Rectangle part in parts)
                    {
                        around = Rectangle.Union(around, part);
                        if (ready) g.FillRectangle(fill, part);
                        g.DrawRectangle(pen, part);
                    }
                }
                string text = AreaText(a);
                Size size = TextRenderer.MeasureText(text, smallFont);
                // 端にかかっているときは、見えている部分に書く。入りきらないときは枠だけ
                Rectangle view = new Rectangle(2, Editing ? Px(32) : 2, ClientSize.Width - 4, ClientSize.Height - 4);
                Rectangle seen = Rectangle.Intersect(box, view);
                if (size.Width > seen.Width || size.Height > seen.Height) continue;
                int tx = seen.X + (seen.Width - size.Width) / 2, ty = a.Zombie ? seen.Y + 1 : seen.Y + (seen.Height - size.Height) / 2;
                if (byBuilding)
                {
                    // 建物を隠さないように、すぐ下に書く
                    tx = Math.Max(view.X, Math.Min(around.X + (around.Width - size.Width) / 2, view.Right - size.Width));
                    ty = Math.Max(view.Y, Math.Min(around.Bottom + 1, view.Bottom - size.Height));
                }
                Theme.DrawText(g, text, smallFont, new Rectangle(tx, ty, size.Width, size.Height), c,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);
            }
        }

        void DrawPlaces(Graphics g, RectangleF r)
        {
            foreach (LinkPoint p in link.Places)
            {
                Size size = TextRenderer.MeasureText(p.Name, smallFont);
                Rectangle box = new Rectangle((int)(r.X + p.X * r.Width - size.Width / 2.0),
                    (int)(r.Y + p.Y * r.Height - size.Height / 2.0), size.Width, size.Height);
                if (!box.IntersectsWith(ClientRectangle)) continue;
                Theme.DrawText(g, p.Name, smallFont, box, Theme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);
            }
        }

        // ボスとメガゾンビ (赤い三角に「!」)
        void DrawBosses(Graphics g, RectangleF r)
        {
            foreach (LinkPoint p in link.Bosses)
            {
                float x = r.X + (float)p.X * r.Width, y = r.Y + (float)p.Y * r.Height, s = Px(10);
                PointF[] shape = { new PointF(x, y - s), new PointF(x + s, y + s * 0.8f), new PointF(x - s, y + s * 0.8f) };
                using (SolidBrush b = new SolidBrush(Theme.Shade(Color.FromArgb(225, 30, 40))))
                using (Pen pen = new Pen(Theme.Text, Math.Max(1.5f, 1.5f * scale)))
                {
                    g.FillPolygon(b, shape);
                    g.DrawPolygon(pen, shape);
                    g.DrawLine(pen, x, y - s * 0.35f, x, y + s * 0.25f);
                    g.DrawLine(pen, x, y + s * 0.42f, x, y + s * 0.6f);
                }
                Size size = TextRenderer.MeasureText(p.Name, smallFont);
                Rectangle label = new Rectangle((int)(x + s + Px(2)), (int)(y - size.Height / 2f), size.Width, size.Height);
                using (SolidBrush b = new SolidBrush(Theme.Fill)) g.FillRectangle(b, label);
                TextRenderer.DrawText(g, p.Name, smallFont, label, Theme.Shade(Color.FromArgb(255, 110, 100)),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        // ゲーム内のマーカー (ひし形で、自分のピンと区別する)
        void DrawMarkers(Graphics g, RectangleF r)
        {
            foreach (LinkPoint p in link.Markers)
            {
                float x = r.X + (float)p.X * r.Width, y = r.Y + (float)p.Y * r.Height, s = Px(8);
                PointF[] shape = { new PointF(x, y - s), new PointF(x + s, y), new PointF(x, y + s), new PointF(x - s, y) };
                using (SolidBrush b = new SolidBrush(Theme.Shade(Theme.Parse(p.Color, Color.White))))
                using (Pen pen = new Pen(Color.Black, Math.Max(1.5f, 1.5f * scale)))
                {
                    g.FillPolygon(b, shape);
                    g.DrawPolygon(pen, shape);
                }
                Size size = TextRenderer.MeasureText(p.Name, smallFont);
                Theme.DrawText(g, p.Name, smallFont,
                    new Rectangle((int)(x + s + Px(2)), (int)(y - size.Height / 2f), size.Width, size.Height), Theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);
            }
        }

        void DrawPin(Graphics g, Pin p, RectangleF r)
        {
            float x = r.X + (float)p.X * r.Width, y = r.Y + (float)p.Y * r.Height;
            float s = Px(6);
            using (SolidBrush b = new SolidBrush(Theme.Shade(Color.FromArgb(p.Color))))
            using (Pen pen = new Pen(Theme.Text, Math.Max(1.5f, 1.5f * scale)))
            {
                g.FillEllipse(b, x - s, y - s, s * 2, s * 2);
                g.DrawEllipse(pen, x - s, y - s, s * 2, s * 2);
            }
            if (string.IsNullOrEmpty(p.Name)) return;
            Size size = TextRenderer.MeasureText(p.Name, smallFont);
            Rectangle label = new Rectangle((int)(x + s + Px(2)), (int)(y - size.Height / 2f), size.Width, size.Height);
            using (SolidBrush b = new SolidBrush(Theme.Fill)) g.FillRectangle(b, label);
            TextRenderer.DrawText(g, p.Name, smallFont, label, Theme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        Pin PinAt(Point pt)
        {
            MapItem m = Current;
            if (m == null || image == null) return null;
            RectangleF r = ImageRect();
            List<Pin> pins = Pins;
            for (int i = pins.Count - 1; i >= 0; i--)
            {
                double dx = r.X + pins[i].X * r.Width - pt.X, dy = r.Y + pins[i].Y * r.Height - pt.Y;
                if (dx * dx + dy * dy <= Px(10) * Px(10)) return pins[i];
            }
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            downScreen = Cursor.Position;
            downLocation = Location;
            downSize = ClientSize;
            if (ButtonAt(e.Location) != null) mode = DragMode.Press;
            else if (GripRect.Contains(e.Location)) mode = DragMode.Resize;
            else if (toolbar.Contains(e.Location) || image == null) mode = DragMode.Move;
            else
            {
                mode = DragMode.Pan;
                downCx = Current.CenterX;
                downCy = Current.CenterY;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (mode == DragMode.None) Cursor = GripRect.Contains(e.Location) ? Cursors.SizeNWSE : Cursors.Default;
            Point c = Cursor.Position;
            int dx = c.X - downScreen.X, dy = c.Y - downScreen.Y;
            if (mode == DragMode.Move)
            {
                Location = new Point(downLocation.X + dx, downLocation.Y + dy);
            }
            else if (mode == DragMode.Resize)
            {
                ClientSize = new Size(Math.Max(Px(280), downSize.Width + dx), Math.Max(Px(160), downSize.Height + dy));
                RebuildLayout();
            }
            else if (mode == DragMode.Pan && Current != null && image != null)
            {
                RectangleF r = ImageRect();
                Current.CenterX = Clamp(downCx - dx / (double)r.Width, 0, 1);
                Current.CenterY = Clamp(downCy - dy / (double)r.Height, 0, 1);
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right) { ShowPinMenu(e.Location); return; }
            if (e.Button != MouseButtons.Left) return;
            DragMode was = mode;
            mode = DragMode.None;
            Invalidate();
            if (was == DragMode.Press)
            {
                ToolButton b = ButtonAt(e.Location);
                if (b != null) b.OnClick();
            }
            else if (was != DragMode.None)
            {
                app.Cfg.MapX = Left;
                app.Cfg.MapY = Top;
                app.Cfg.MapSizeW = ClientSize.Width;
                app.Cfg.MapSizeH = ClientSize.Height;
                app.Save();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            MapItem m = Current;
            if (!Editing || m == null || image == null || mode != DragMode.None) return;
            // カーソルの位置を中心に拡大・縮小する
            RectangleF r = ImageRect();
            double ix = (e.X - r.X) / r.Width, iy = (e.Y - r.Y) / r.Height;
            m.Zoom = Clamp(m.Zoom * (e.Delta > 0 ? 1.2 : 1 / 1.2), 1, 16);
            r = ImageRect();
            m.CenterX = Clamp(ix - (e.X - ClientSize.Width / 2.0) / r.Width, 0, 1);
            m.CenterY = Clamp(iy - (e.Y - ClientSize.Height / 2.0) / r.Height, 0, 1);
            Invalidate();
        }

        void ShowPinMenu(Point pt)
        {
            MapItem m = Current;
            if (m == null || image == null || toolbar.Contains(pt)) return;
            ContextMenuStrip menu = new ContextMenuStrip();
            List<Pin> pins = Pins;
            Pin hit = PinAt(pt);
            bool canMark = autoItem != null && link != null && link.Alive && (link.Chart || link.Gps);
            if (hit != null)
            {
                if (canMark) menu.Items.Add("ゲーム内のマーカーをこのピンに置く", null, delegate { link.SendMarker(hit.X, hit.Y); });
                menu.Items.Add("ピンを変更...", null, delegate { if (EditPin(hit)) { app.Save(); Invalidate(); } });
                menu.Items.Add("ピンを削除", null, delegate { pins.Remove(hit); app.Save(); Invalidate(); });
            }
            else
            {
                RectangleF r = ImageRect();
                if (!r.Contains(pt)) return;
                Pin p = new Pin();
                p.X = (pt.X - r.X) / r.Width;
                p.Y = (pt.Y - r.Y) / r.Height;
                menu.Items.Add("ここにピンを追加...", null, delegate
                {
                    if (EditPin(p)) { pins.Add(p); app.Save(); Invalidate(); }
                });
                if (canMark) menu.Items.Add("ゲーム内のマーカーをここに置く", null, delegate { link.SendMarker(p.X, p.Y); });
            }
            if (canMark)
                foreach (LinkPoint mark in link.Markers)
                    if (mark.Self)
                    {
                        menu.Items.Add("ゲーム内のマーカーを消す", null, delegate { link.SendMarker(null, null); });
                        break;
                    }
            menu.Show(Cursor.Position);
        }

        bool EditPin(Pin p)
        {
            using (PinDialog d = new PinDialog(p.Name, p.Color))
            {
                if (app.ShowModal(d, this) != DialogResult.OK) return false;
                p.Name = d.ItemName;
                p.Color = d.PinColor;
                return true;
            }
        }
    }

    // ---------------- 入力画面 ----------------
    class SmallDialog : Form
    {
        protected readonly TableLayoutPanel table = new TableLayoutPanel();

        protected SmallDialog(string title)
        {
            Text = title;
            Font = new Font("Yu Gothic UI", 10f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            table.AutoSize = true;
            table.ColumnCount = 2;
            table.Padding = new Padding(12);
            Controls.Add(table);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Theme.StyleWindow(this);
        }

        protected void AddRow(string label, Control c)
        {
            Label l = new Label();
            l.Text = label;
            l.AutoSize = true;
            l.Anchor = AnchorStyles.Left;
            table.Controls.Add(l);
            table.Controls.Add(c);
        }

        protected void AddOkCancel()
        {
            Button ok = new Button();
            ok.Text = "OK";
            ok.AutoSize = true;
            ok.DialogResult = DialogResult.OK;
            Button cancel = new Button();
            cancel.Text = "キャンセル";
            cancel.AutoSize = true;
            cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = ok;
            CancelButton = cancel;
            table.Controls.Add(ok);
            table.Controls.Add(cancel);
        }

        protected static TextBox NewTextBox(string text)
        {
            TextBox t = new TextBox();
            t.Text = text;
            t.Width = 220;
            t.MaxLength = 40;
            return t;
        }
    }

    class TimerDialog : SmallDialog
    {
        readonly TextBox name;
        readonly NumericUpDown minutes = new NumericUpDown();
        readonly NumericUpDown seconds = new NumericUpDown();
        readonly CheckBox repeat = new CheckBox();
        readonly ComboBox trigger = new ComboBox();
        public static readonly string[] Triggers = { "しない", "自分が死んだとき", "救援物資が投下されたとき", "夜になったとき", "朝になったとき", "ゲームに入ったとき", "町などのエリアを離れたとき (戻るとリセット)" };

        public bool RepeatOn { get { return repeat.Checked; } }
        public int Trigger { get { return Math.Max(0, trigger.SelectedIndex); } }

        public string ItemName { get { return name.Text.Trim() == "" ? "タイマー" : name.Text.Trim(); } }
        public int TotalSeconds { get { return Math.Max(1, (int)minutes.Value * 60 + (int)seconds.Value); } }

        public TimerDialog(TimerItem t) : base("タイマー")
        {
            int total = t.Seconds;
            name = NewTextBox(t.Name);
            repeat.Text = "終わったら最初からくり返す";
            repeat.AutoSize = true;
            repeat.Checked = t.Repeat;
            trigger.DropDownStyle = ComboBoxStyle.DropDownList;
            trigger.Width = 220;
            trigger.Items.AddRange(Triggers);
            trigger.SelectedIndex = Math.Max(0, Math.Min(Triggers.Length - 1, t.Trigger));
            minutes.Maximum = 5999;
            minutes.Value = Math.Min(5999, total / 60);
            seconds.Maximum = 59;
            seconds.Value = total % 60;
            AddRow("名前", name);
            AddRow("分", minutes);
            AddRow("秒", seconds);
            AddRow("くり返し", repeat);
            AddRow("自動で開始", trigger);
            AddOkCancel();
        }
    }

    class UpdateDialog : SmallDialog
    {
        public UpdateDialog(UpdateInfo info) : base("アップデート")
        {
            Label title = new Label();
            title.Text = "アップデートがあります！";
            title.Font = new Font("Yu Gothic UI", 15f, FontStyle.Bold);
            title.AutoSize = true;
            AddWide(title);
            Label body = new Label();
            body.Text = "v" + SelfUpdate.Name + "  →  v" + info.Name + "\n\n" + info.Changes.Trim()
                + "\n\n数秒で新しい版に切り替わります。Unturned は起動したままで大丈夫です。";
            body.AutoSize = true;
            body.MaximumSize = new Size(460, 0);
            AddWide(body);
            Button ok = new Button();
            ok.Text = "更新する";
            ok.AutoSize = true;
            ok.DialogResult = DialogResult.OK;
            Button later = new Button();
            later.Text = "あとで";
            later.AutoSize = true;
            later.DialogResult = DialogResult.Cancel;
            AcceptButton = ok;
            CancelButton = later;
            table.Controls.Add(ok);
            table.Controls.Add(later);
        }

        void AddWide(Control c)
        {
            c.Margin = new Padding(3, 3, 3, 10);
            table.Controls.Add(c);
            table.SetColumnSpan(c, 2);
        }
    }

    class ImportDialog : SmallDialog
    {
        readonly ServerConfig config;
        readonly ComboBox mode = new ComboBox();
        readonly CheckedListBox list = new CheckedListBox();

        public int Mode { get { return Math.Max(0, mode.SelectedIndex); } }

        public ImportDialog(ServerConfig config) : base("サーバー設定からタイマーを作る")
        {
            this.config = config;
            mode.DropDownStyle = ComboBoxStyle.DropDownList;
            mode.Items.AddRange(ServerConfig.Modes);
            mode.SelectedIndex = config.GuessedMode;
            list.CheckOnClick = true;
            list.Size = new Size(360, 200);
            for (int i = 0; i < ServerConfig.Settings.Length; i++) list.Items.Add("");
            FillList();
            mode.SelectedIndexChanged += delegate { FillList(); };
            AddRow("難易度", mode);
            AddRow("追加する項目", list);
            AddOkCancel();
        }

        void FillList()
        {
            for (int i = 0; i < ServerConfig.Settings.Length; i++)
            {
                ServerSetting s = ServerConfig.Settings[i];
                bool isDefault;
                double v = config.Get(s, Mode, out isDefault);
                bool wasChecked = list.GetItemChecked(i);
                list.Items[i] = s.Label + "  " + TimerForm.Format(v) + (isDefault ? "  (初期値)" : "");
                list.SetItemChecked(i, wasChecked);
            }
        }

        public List<ServerSetting> Selected()
        {
            List<ServerSetting> result = new List<ServerSetting>();
            foreach (int i in list.CheckedIndices) result.Add(ServerConfig.Settings[i]);
            return result;
        }
    }

    class PinDialog : SmallDialog
    {
        static readonly string[] Names = { "赤", "黄", "緑", "青", "紫", "白" };
        static readonly uint[] Values = { 0xFFFF5050, 0xFFFFD040, 0xFF50C860, 0xFF4AA0FF, 0xFFC070FF, 0xFFF0F0F0 };
        readonly TextBox name;
        readonly ComboBox color = new ComboBox();

        public string ItemName { get { return name.Text.Trim(); } }
        public int PinColor { get { return unchecked((int)Values[Math.Max(0, color.SelectedIndex)]); } }

        public PinDialog(string itemName, int current) : base("ピン")
        {
            name = NewTextBox(itemName);
            color.DropDownStyle = ComboBoxStyle.DropDownList;
            color.Items.AddRange(Names);
            color.SelectedIndex = 0;
            for (int i = 0; i < Values.Length; i++)
                if (unchecked((int)Values[i]) == current) color.SelectedIndex = i;
            AddRow("名前", name);
            AddRow("色", color);
            AddOkCancel();
        }
    }

    // 押したキーをそのまま記録する入力欄
    class KeyBox : TextBox
    {
        public KeyBox(string value)
        {
            Text = value;
            Width = 180;
            ReadOnly = true;
            BackColor = SystemColors.Window;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys code = keyData & Keys.KeyCode;
            if (code == Keys.Tab || code == Keys.Escape || code == Keys.Enter) return base.ProcessCmdKey(ref msg, keyData);
            if (code == Keys.Back || code == Keys.Delete) { Text = ""; return true; }
            if (code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu
                || code == Keys.LWin || code == Keys.RWin || code == Keys.ProcessKey) return true;
            bool ctrl = (keyData & Keys.Control) != 0, alt = (keyData & Keys.Alt) != 0, shift = (keyData & Keys.Shift) != 0;
            bool function = code >= Keys.F1 && code <= Keys.F24;
            // 普通の文字キー単独は、ゲームの操作を奪ってしまうので受け付けない
            if (!function && !ctrl && !alt) return true;
            Text = (ctrl ? "Ctrl+" : "") + (alt ? "Alt+" : "") + (shift ? "Shift+" : "") + code.ToString();
            return true;
        }
    }

    // ---------------- 設定画面 (変更はすぐに反映・保存される) ----------------
    class SettingsForm : Form
    {
        static readonly string[] KeyLabels = {
            "編集モード", "マップ 表示/非表示", "タイマー 表示/非表示",
            "1番目のタイマー", "2番目のタイマー", "3番目のタイマー", "4番目のタイマー" };

        readonly App app;
        readonly float k;
        readonly CheckBox showTimers = new CheckBox();
        readonly CheckBox showMap = new CheckBox();
        readonly ListBox timerList = new ListBox();
        readonly CheckedListBox spList = new CheckedListBox();
        readonly Label spStatus = new Label();
        readonly Label linkStatus = new Label();
        readonly Label screenStatus = new Label();
        readonly Panel content = new Panel();
        readonly FlowLayoutPanel nav = new FlowLayoutPanel();
        bool loading;

        public SettingsForm(App app)
        {
            this.app = app;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
            Text = "Unturned Overlay の設定";
            Font = new Font("Yu Gothic UI", 10f);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Sz(680), Sz(520));
            MinimumSize = new Size(Sz(560), Sz(420));
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;

            content.Dock = DockStyle.Fill;
            Controls.Add(content);
            nav.Dock = DockStyle.Left;
            nav.Width = Sz(140);
            nav.FlowDirection = FlowDirection.TopDown;
            nav.WrapContents = false;
            nav.Padding = new Padding(Sz(8));
            Controls.Add(nav);
            loading = true;
            BuildGeneral(AddPage("全般"));
            BuildDisplay(AddPage("表示"));
            BuildTimers(AddPage("タイマー"));
            BuildMap(AddPage("マップ・連携"));
            BuildSingleplayer(AddPage("シングルプレイ"));
            BuildKeys(AddPage("ショートカット"));
            Theme.StyleWindow(this);
            ShowPage(0);
            loading = false;
            RefreshValues();
            Activated += delegate { RefreshValues(); };
        }

        int Sz(double v) { return (int)Math.Round(v * k); }

        FlowLayoutPanel AddPage(string title)
        {
            FlowLayoutPanel p = new FlowLayoutPanel();
            p.Dock = DockStyle.Fill;
            p.FlowDirection = FlowDirection.TopDown;
            p.WrapContents = false;
            p.AutoScroll = true;
            p.Padding = new Padding(Sz(12));
            p.Visible = false;
            content.Controls.Add(p);
            int index = content.Controls.Count - 1;
            Button b = new Button();
            b.Text = title;
            b.Size = new Size(Sz(122), Sz(34));
            b.Margin = new Padding(0, 0, 0, Sz(6));
            b.Click += delegate { ShowPage(index); };
            nav.Controls.Add(b);
            return p;
        }

        void ShowPage(int index)
        {
            for (int i = 0; i < content.Controls.Count; i++)
            {
                content.Controls[i].Visible = (i == index);
                nav.Controls[i].BackColor = (i == index) ? Color.FromArgb(70, 70, 70) : Color.FromArgb(14, 14, 14);
            }
        }

        Label AddStatus(Control parent, Label l)
        {
            l.AutoSize = true;
            l.MaximumSize = new Size(Sz(480), 0);
            l.Margin = new Padding(Sz(3), Sz(6), Sz(3), Sz(6));
            parent.Controls.Add(l);
            return l;
        }

        // 0.25 秒ごとに呼ばれる
        public void UpdateStatus()
        {
            if (linkStatus.Text != app.LinkStatus) linkStatus.Text = app.LinkStatus;
            if (screenStatus.Text != app.ScreenStatus) screenStatus.Text = app.ScreenStatus;
        }

        void PickColor(bool font)
        {
            using (ColorDialog d = new ColorDialog())
            {
                d.FullOpen = true;
                d.Color = Theme.Parse(font ? app.Cfg.CustomFont : app.Cfg.CustomFill, Color.Gray);
                if (app.ShowModal(d, this) != DialogResult.OK) return;
                if (font) app.Cfg.CustomFont = Theme.ToHex(d.Color); else app.Cfg.CustomFill = Theme.ToHex(d.Color);
                app.ApplySettings();
            }
        }

        void BuildMap(Control p)
        {
            AddText(p, "地図を持っていればマップを、GPS を持っていれば現在地つきのマップを自動で表示します。"
                + "使うには、Unturned に連携モジュールを入れます。");
            FlowLayoutPanel r = AddButtonRow(p);
            AddButton(r, "ゲーム連携を入れる", delegate { app.InstallLink(this); });
            AddButton(r, "ゲーム連携を外す", delegate { app.UninstallLink(this); });
            AddStatus(p, linkStatus);
            AddText(p, "連携が動くのは、BattlEye なしで起動したときだけです。BattlEye ありでは、手動で選んだマップを表示します。");
            AddCheck(p, new CheckBox(), "持っている地図 / GPS に合わせてマップを表示する", app.Cfg.LinkMap,
                delegate(bool on) { app.Cfg.LinkMap = on; app.ApplySettings(); });
            AddCheck(p, new CheckBox(), "現在地を中央にして動かす", app.Cfg.FollowPlayer,
                delegate(bool on) { app.Cfg.FollowPlayer = on; app.ApplySettings(); });
            AddCheck(p, new CheckBox(), "GPS を持っているときに地名を表示する", app.Cfg.ShowPlaces,
                delegate(bool on) { app.Cfg.ShowPlaces = on; app.ApplySettings(); });
            AddCheck(p, new CheckBox(), "ゲーム内のマーカーを表示する (自分とグループ)", app.Cfg.ShowMarkers,
                delegate(bool on) { app.Cfg.ShowMarkers = on; app.ApplySettings(); });
            AddCheck(p, new CheckBox(), "離れた場所の再出現の範囲を表示する (紫: ゾンビ、水色: アイテム)", app.Cfg.ShowAreas,
                delegate(bool on) { app.Cfg.ShowAreas = on; app.ApplySettings(); });
            AddCheck(p, new CheckBox(), "アイテムの範囲を建物ごとに表示する (オフ: 128m の区画)", app.Cfg.AreaBuildings,
                delegate(bool on) { app.Cfg.AreaBuildings = on; app.ApplySettings(); });
            AddCheck(p, new CheckBox(), "ボスとメガゾンビの位置を表示する (シングルと PvE)", app.Cfg.ShowBosses,
                delegate(bool on) { app.Cfg.ShowBosses = on; app.ApplySettings(); });
            AddCheck(p, new CheckBox(), "死亡地点に自動でピンを立てる", app.Cfg.DeathPin,
                delegate(bool on) { app.Cfg.DeathPin = on; app.ApplySettings(); });
            AddCheck(p, new CheckBox(), "死亡後、荷物が消えるまでは地図がなくてもマップを出す", app.Cfg.DeathMap,
                delegate(bool on) { app.Cfg.DeathMap = on; app.ApplySettings(); });
            AddCheck(p, new CheckBox(), "救援物資の投下地点に自動でピンを立てる (シングルと PvE)", app.Cfg.DropPin,
                delegate(bool on) { app.Cfg.DropPin = on; app.ApplySettings(); });
            AddCombo(p, "地図と GPS を両方持っているときの画像", new string[] { "GPS の衛星写真", "地図" },
                app.Cfg.GpsImage, 220, delegate(int v) { app.Cfg.GpsImage = v; app.ApplySettings(); });
        }

        Label AddText(Control parent, string text)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.MaximumSize = new Size(Sz(480), 0);
            l.Margin = new Padding(Sz(3), Sz(6), Sz(3), Sz(4));
            parent.Controls.Add(l);
            return l;
        }

        void AddCheck(Control parent, CheckBox c, string text, bool value, Action<bool> changed)
        {
            c.Text = text;
            c.AutoSize = true;
            c.Checked = value;
            c.CheckedChanged += delegate { if (!loading) changed(c.Checked); };
            parent.Controls.Add(c);
        }

        void AddCombo(Control parent, string label, string[] items, int value, int width, Action<int> changed)
        {
            AddText(parent, label);
            ComboBox c = new ComboBox();
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.Items.AddRange(items);
            c.Width = Sz(width);
            c.SelectedIndex = Math.Max(0, Math.Min(items.Length - 1, value));
            c.SelectedIndexChanged += delegate { if (!loading) changed(c.SelectedIndex); };
            parent.Controls.Add(c);
        }

        void AddSlider(Control parent, string label, int min, int max, int value, Action<int> changed)
        {
            Label l = AddText(parent, label + ": " + value + "%");
            TrackBar t = new TrackBar();
            t.Minimum = min;
            t.Maximum = max;
            t.TickFrequency = 10;
            t.SmallChange = 5;
            t.LargeChange = 10;
            t.Width = Sz(400);
            t.Value = Math.Max(min, Math.Min(max, value));
            t.ValueChanged += delegate
            {
                l.Text = label + ": " + t.Value + "%";
                if (!loading) changed(t.Value);
            };
            parent.Controls.Add(t);
        }

        void AddButton(Control parent, string text, Action click)
        {
            Button b = new Button();
            b.Text = text;
            b.AutoSize = true;
            b.Click += delegate { click(); };
            parent.Controls.Add(b);
        }

        FlowLayoutPanel AddButtonRow(Control parent)
        {
            FlowLayoutPanel r = new FlowLayoutPanel();
            r.AutoSize = true;
            r.MaximumSize = new Size(Sz(490), 0);
            r.Margin = new Padding(0);
            parent.Controls.Add(r);
            return r;
        }

        void BuildGeneral(Control p)
        {
            CheckBox auto = new CheckBox();
            AddCheck(p, auto, "Unturned の起動に合わせて自動で表示する", AutoStart.Enabled, delegate(bool on)
            {
                if (!AutoStart.Set(on)) app.ShowError("自動起動の設定を変更できませんでした。", this);
            });
            AddText(p, "Windows の起動時から通知領域で待機し、Unturned が手前に来たら表示します。");
            AddCombo(p, "オーバーレイを表示するとき",
                new string[] { "Unturned が手前にあるときだけ", "Unturned の起動中はずっと", "常に表示" },
                app.Cfg.ShowMode, 300, delegate(int v) { app.Cfg.ShowMode = v; app.ApplySettings(); });
            AddCheck(p, new CheckBox(), "Unturned のウィンドウに合わせて位置を動かす", app.Cfg.FollowWindow,
                delegate(bool on) { app.Cfg.FollowWindow = on; app.ApplySettings(); });
            CheckBox borderless = new CheckBox();
            AddCheck(p, borderless, "フルスクリーンでも表示する (Unturned をボーダーレス全画面で動かす)", BorderlessSetting.Enabled,
                delegate(bool on)
                {
                    string error = BorderlessSetting.Set(on);
                    if (error == null) return;
                    app.ShowError(error, this);
                    loading = true;
                    borderless.Checked = BorderlessSetting.Enabled;
                    loading = false;
                });
            AddText(p, "Unturned の設定ファイルを書き換えます。次にゲームを起動したときから有効です。");
            AddStatus(p, screenStatus);
            AddCheck(p, new CheckBox(), "タイマー終了時に音を鳴らす", app.Cfg.Sound,
                delegate(bool on) { app.Cfg.Sound = on; app.ApplySettings(); });
            AddCheck(p, new CheckBox(), "ほかのウィンドウを使っているときも音を鳴らす", app.Cfg.SoundInBackground,
                delegate(bool on) { app.Cfg.SoundInBackground = on; app.ApplySettings(); });
            AddSlider(p, "音量", 0, 100, app.Cfg.Volume, delegate(int v) { app.Cfg.Volume = v; app.ApplySettings(); });
            AddCombo(p, "音の種類", SoundBox.Names, app.Cfg.SoundType, 160,
                delegate(int v) { app.Cfg.SoundType = v; app.ApplySettings(); SoundBox.Play(v, app.Cfg.Volume); });
            AddButton(p, "音を試す", delegate { SoundBox.Play(app.Cfg.SoundType, app.Cfg.Volume); });
            AddText(p, "");
            AddCheck(p, new CheckBox(), "アップデートがあったら知らせる", app.Cfg.AutoUpdate,
                delegate(bool on) { app.Cfg.AutoUpdate = on; app.ApplySettings(); });
            AddButton(p, "アップデートを確認", delegate { app.CheckUpdateNow(this); });
            AddText(p, "今の版: v" + SelfUpdate.Name);
            AddButton(p, "オーバーレイを終了する", app.Quit);
        }

        void BuildDisplay(Control p)
        {
            AddCheck(p, showTimers, "タイマーを表示する", app.Cfg.ShowTimers,
                delegate(bool on) { app.Cfg.ShowTimers = on; app.ApplySettings(); });
            AddCheck(p, showMap, "マップを表示する", app.Cfg.ShowMap,
                delegate(bool on) { app.Cfg.ShowMap = on; app.ApplySettings(); });
            AddCheck(p, new CheckBox(), "ゲームプレイ中だけ表示する (タイトルやモード選択では隠す)", app.Cfg.OnlyPlaying,
                delegate(bool on) { app.Cfg.OnlyPlaying = on; app.ApplySettings(); });
            AddCheck(p, new CheckBox(), "インベントリやメニューを開いている間は隠す", app.Cfg.HideInMenus,
                delegate(bool on) { app.Cfg.HideInMenus = on; app.ApplySettings(); });
            AddCheck(p, new CheckBox(), "動いていないタイマーは隠す", app.Cfg.HideIdle,
                delegate(bool on) { app.Cfg.HideIdle = on; app.ApplySettings(); });
            AddCombo(p, "ナイトモード", new string[] { "オフ", "オン", "自動 (連携中はゲーム内の夜、それ以外は 18～6 時)" },
                app.Cfg.NightMode, 360, delegate(int v) { app.Cfg.NightMode = v; app.ApplySettings(); });
            AddSlider(p, "ナイトモードの強さ", 0, 100, app.Cfg.NightStrength,
                delegate(int v) { app.Cfg.NightStrength = v; app.ApplySettings(); });
            AddCheck(p, new CheckBox(), "ゲームの UI の色に合わせる", app.Cfg.MatchGameColors,
                delegate(bool on) { app.Cfg.MatchGameColors = on; app.ApplySettings(); });
            FlowLayoutPanel colors = AddButtonRow(p);
            AddButton(colors, "箱の色...", delegate { PickColor(false); });
            AddButton(colors, "文字の色...", delegate { PickColor(true); });
            AddText(p, "箱と文字の色は、上のチェックを外したときに使われます。");
            AddSlider(p, "タイマーの大きさ", 70, 200, app.Cfg.TimerScale,
                delegate(int v) { app.Cfg.TimerScale = v; app.ApplySettings(); });
            AddSlider(p, "タイマーの濃さ", 20, 100, app.Cfg.TimerOpacity,
                delegate(int v) { app.Cfg.TimerOpacity = v; app.ApplySettings(); });
            AddSlider(p, "マップの濃さ", 20, 100, app.Cfg.MapOpacity,
                delegate(int v) { app.Cfg.MapOpacity = v; app.ApplySettings(); });
            FlowLayoutPanel r = AddButtonRow(p);
            AddButton(r, "位置と大きさを変える (編集モード)", app.StartEditing);
            AddButton(r, "位置を初期化", app.ResetPositions);
        }

        void BuildTimers(Control p)
        {
            timerList.Size = new Size(Sz(470), Sz(220));
            timerList.IntegralHeight = false;
            timerList.DoubleClick += delegate { EditSelected(); };
            p.Controls.Add(timerList);
            FlowLayoutPanel r = AddButtonRow(p);
            AddButton(r, "追加", delegate { app.TimerWindow.AddTimer(this); });
            AddButton(r, "変更", EditSelected);
            AddButton(r, "削除", delegate { if (SelectedTimer != null) app.DeleteTimer(SelectedTimer); });
            AddButton(r, "上へ", delegate { MoveSelected(-1); });
            AddButton(r, "下へ", delegate { MoveSelected(1); });
            AddButton(p, "サーバー設定ファイルから追加...", delegate { app.TimerWindow.ImportServerConfig(this); });
            AddText(p, "終了したタイマーを自動でリセットするまでの秒数 (0 = しない)");
            NumericUpDown n = new NumericUpDown();
            n.Maximum = 3600;
            n.Value = Math.Max(0, Math.Min(3600, app.Cfg.AutoResetSeconds));
            n.Width = Sz(100);
            n.ValueChanged += delegate { app.Cfg.AutoResetSeconds = (int)n.Value; app.ApplySettings(); };
            p.Controls.Add(n);
        }

        TimerItem SelectedTimer
        {
            get
            {
                int i = timerList.SelectedIndex;
                return i >= 0 && i < app.Cfg.Timers.Count ? app.Cfg.Timers[i] : null;
            }
        }

        void EditSelected()
        {
            TimerItem t = SelectedTimer;
            if (t != null && app.TimerWindow.EditDialog(t, this)) app.TimersChanged();
        }

        void MoveSelected(int step)
        {
            TimerItem t = SelectedTimer;
            if (t == null) return;
            app.MoveTimer(t, step);
            timerList.SelectedIndex = app.Cfg.Timers.IndexOf(t);
        }

        void BuildSingleplayer(Control p)
        {
            AddCheck(p, new CheckBox(), "シングルプレイの設定を自動で読み込む", app.Cfg.SpAuto,
                delegate(bool on) { app.Cfg.SpAuto = on; app.SyncSingleplayer(true); });
            AddCombo(p, "難易度", new string[] { "自動 (最後に更新された設定)", "Easy", "Normal", "Hard" },
                app.Cfg.SpMode, 260, delegate(int v) { app.Cfg.SpMode = v; app.SyncSingleplayer(true); });
            AddText(p, "タイマーにする項目");
            spList.CheckOnClick = true;
            spList.IntegralHeight = false;
            spList.Size = new Size(Sz(470), Sz(165));
            foreach (ServerSetting x in ServerConfig.Settings)
                spList.Items.Add(x.Label, app.Cfg.SpKeys.Contains(x.Key));
            spList.ItemCheck += delegate(object sender, ItemCheckEventArgs e)
            {
                if (loading) return;
                string key = ServerConfig.Settings[e.Index].Key;
                app.Cfg.SpKeys.Remove(key);
                if (e.NewValue == CheckState.Checked) app.Cfg.SpKeys.Add(key);
                // チェックの反映が終わってから更新する
                BeginInvoke(new Action(delegate { app.SyncSingleplayer(true); }));
            };
            p.Controls.Add(spList);
            spStatus.AutoSize = true;
            spStatus.MaximumSize = new Size(Sz(480), 0);
            spStatus.Margin = new Padding(Sz(3), Sz(8), Sz(3), Sz(4));
            p.Controls.Add(spStatus);
        }

        void BuildKeys(Control p)
        {
            AddText(p, "欄を選んで、使いたいキーを押してください。Backspace で「なし」になります。");
            TableLayoutPanel table = new TableLayoutPanel();
            table.AutoSize = true;
            table.ColumnCount = 2;
            string[] values = app.KeyValues();
            for (int i = 0; i < KeyLabels.Length; i++)
            {
                int index = i;
                Label l = new Label();
                l.Text = KeyLabels[i];
                l.AutoSize = true;
                l.Anchor = AnchorStyles.Left;
                KeyBox b = new KeyBox(values[i]);
                b.Width = Sz(200);
                b.TextChanged += delegate { app.SetKey(index, b.Text); };
                table.Controls.Add(l);
                table.Controls.Add(b);
            }
            p.Controls.Add(table);
        }

        // ほかの場所で変わった値を画面に反映する
        public void RefreshValues()
        {
            loading = true;
            showTimers.Checked = app.Cfg.ShowTimers;
            showMap.Checked = app.Cfg.ShowMap;
            int selected = timerList.SelectedIndex;
            timerList.BeginUpdate();
            timerList.Items.Clear();
            foreach (TimerItem t in app.Cfg.Timers)
                timerList.Items.Add(TimerForm.Format(t.Seconds) + "   " + t.Name + (t.Origin == "SP" ? "   [シングル自動]" : "")
                    + (t.Repeat ? "   [くり返し]" : "") + (t.Trigger > 0 && t.Trigger < TimerDialog.Triggers.Length ? "   [" + TimerDialog.Triggers[t.Trigger] + "]" : ""));
            timerList.SelectedIndex = Math.Min(selected, timerList.Items.Count - 1);
            timerList.EndUpdate();
            for (int i = 0; i < ServerConfig.Settings.Length; i++)
                spList.SetItemChecked(i, app.Cfg.SpKeys.Contains(ServerConfig.Settings[i].Key));
            spStatus.Text = app.SpStatus;
            UpdateStatus();
            loading = false;
        }
    }

    // ---------------- 本体 ----------------
    class App : ApplicationContext
    {
        enum Focus { Game, Own, Other }

        const string GameProcess = "Unturned";

        public readonly Config Cfg;
        public string SpStatus = "";
        readonly TimerForm timers;
        readonly MapForm map;
        readonly HotkeyWindow hotkeys = new HotkeyWindow();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Timer clock = new Timer();
        readonly System.Threading.EventWaitHandle openSignal, quitSignal;
        readonly GameLink link = new GameLink();
        readonly Timer linkClock = new Timer();
        readonly Native.WinEventProc foregroundProc;   // 解放されないように持っておく
        readonly IntPtr foregroundHook;
        IntPtr gameWindow = IntPtr.Zero;
        bool linkInstalled, exclusiveSeen, exclusiveWarned;
        bool lockSeen, cursorFree;
        uint gamePid;
        long lastLeftId, lastBackId;
        int centeredCount;
        public string ScreenStatus = "";
        readonly uint ownPid;
        SettingsForm settings;
        Focus focus = Focus.Other;
        uint lastPid;
        bool lastPidIsGame, gameRunning;
        bool editing, modal, saveWarned, dirty, hotkeysOn;
        int ticks, awayTicks;
        volatile UpdateInfo onlineUpdate;
        DateTime nextOnlineCheck = DateTime.MinValue;
        bool linkSeen, wasPlaying, wasNight, moduleUpdateTried, updateShown, settled;
        volatile string moduleProblem;
        DateTime updateStarted = DateTime.MinValue;
        string spStamp = "", keyWarning = "";
        IntPtr previousWindow = IntPtr.Zero;

        public App(bool quiet, Config config, System.Threading.EventWaitHandle openSignal, System.Threading.EventWaitHandle quitSignal)
        {
            this.openSignal = openSignal;
            this.quitSignal = quitSignal;
            using (Process me = Process.GetCurrentProcess()) ownPid = (uint)me.Id;
            Cfg = config;
            bool updated = Cfg.LastVersion > 0 && Cfg.LastVersion < SelfUpdate.Version;
            Cfg.LastVersion = SelfUpdate.Version;
            if (!Cfg.SpInitialized)
            {
                Cfg.SpInitialized = true;
                Cfg.SpKeys.Add("Items.Respawn_Time");
                Cfg.SpKeys.Add("Vehicles.Respawn_Time");
                Cfg.SpKeys.Add("Zombies.Respawn_Day_Time");
            }
            if (!Cfg.HideIdleMigrated)
            {
                // 1.0.1: 動いていないタイマーは隠すのを標準にする (前の版の設定も 1 回だけ切り替える)
                Cfg.HideIdleMigrated = true;
                Cfg.HideIdle = true;
                if (Cfg.AutoResetSeconds == 0) Cfg.AutoResetSeconds = 30;
            }
            if (!Cfg.DeathTimerAdded)
            {
                Cfg.DeathTimerAdded = true;
                TimerItem t = new TimerItem();
                t.Name = "荷物が消えるまで";
                t.Seconds = 600;
                t.Trigger = 1;
                t.Source = "death";
                Cfg.Timers.Add(t);
            }
            timers = new TimerForm(this);
            map = new MapForm(this);

            tray.Icon = SystemIcons.Application;
            tray.Text = "Unturned Overlay";
            tray.ContextMenuStrip = BuildTrayMenu();
            tray.DoubleClick += delegate { OpenSettings(); };
            tray.Visible = true;

            hotkeys.Pressed += OnHotkey;
            SyncSingleplayer(true);
            if (!Cfg.LeaveTriggerAdded)
            {
                Cfg.LeaveTriggerAdded = true;
                foreach (TimerItem t in Cfg.Timers)
                    if (t.Trigger == 0 && (t.Source == "Items.Respawn_Time" || t.Source == "Zombies.Respawn_Day_Time")) t.Trigger = 6;
            }

            // フォルダーを移動したときのために登録先を今の場所に合わせる
            if (AutoStart.Enabled) AutoStart.Set(true);
            else if (!quiet && !Cfg.AskedAutoStart)
            {
                DialogResult r = MessageBox.Show(
                    "Unturned を起動したら自動で表示されるようにしますか?\n\n"
                    + "「はい」を選ぶと、Windows の起動時から通知領域で待機します。あとから設定画面で変更できます。",
                    "Unturned Overlay", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r == DialogResult.Yes && !AutoStart.Set(true)) ShowError("自動起動を設定できませんでした。", null);
            }
            if (!quiet) Cfg.AskedAutoStart = true;
            Save();

            linkInstalled = LinkInstaller.Installed;
            UpdateTheme();
            // 手前のウィンドウが変わった瞬間に知らせてもらう (ゲームには何も読み込ませない方式)
            foregroundProc = OnForeground;
            foregroundHook = Native.SetWinEventHook(3, 3, IntPtr.Zero, foregroundProc, 0, 0, 0);
            linkClock.Interval = 100;
            linkClock.Tick += delegate { WatchCursor(); if (link.Poll()) OnLink(); };
            linkClock.Start();

            clock.Interval = 250;
            clock.Tick += OnTick;
            clock.Start();
            if (updated) tray.ShowBalloonTip(5000, "Unturned Overlay", "v" + SelfUpdate.Name + " に更新しました。", ToolTipIcon.Info);
            if (!quiet) OpenSettings();
        }

        public TimerForm TimerWindow { get { return timers; } }

        ContextMenuStrip BuildTrayMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.Items.Add("設定...", null, delegate { OpenSettings(); });
            m.Items.Add("編集モード 開始/終了", null, delegate { ToggleEditing(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("終了", null, delegate { Quit(); });
            return m;
        }

        public void OpenSettings()
        {
            if (modal) return;
            EndEditing(false);
            if (settings == null)
            {
                settings = new SettingsForm(this);
                settings.FormClosed += delegate { settings = null; };
                settings.Show();
            }
            if (settings.WindowState == FormWindowState.Minimized) settings.WindowState = FormWindowState.Normal;
            settings.Activate();
        }

        // ---- 手前のウィンドウの判定 (プロセス名を見るだけ) ----
        void UpdateFocus()
        {
            if (Cfg.ShowMode == 1 && ticks % 8 == 0)
            {
                gameRunning = GameIsRunning();
            }
            IntPtr window = Native.GetForegroundWindow();
            if (window == IntPtr.Zero) return;   // 切り替えの途中
            uint pid;
            Native.GetWindowThreadProcessId(window, out pid);
            if (pid == ownPid) { focus = Focus.Own; return; }
            if (pid != lastPid)
            {
                lastPid = pid;
                lastPidIsGame = false;
                try
                {
                    using (Process p = Process.GetProcessById((int)pid))
                        lastPidIsGame = string.Equals(p.ProcessName, GameProcess, StringComparison.OrdinalIgnoreCase);
                }
                catch (Exception) { }
            }
            focus = lastPidIsGame ? Focus.Game : Focus.Other;
            if (focus == Focus.Game)
            {
                gameWindow = window;
                if (gamePid != pid) { gamePid = pid; lockSeen = false; }   // ゲームを起動し直したら判定もやり直す
            }
        }

        void OnForeground(IntPtr hook, uint evt, IntPtr hWnd, int idObject, int idChild, uint thread, uint time)
        {
            UpdateFocus();
            if (focus == Focus.Game) FollowGame();
            UpdateVisibility();
            Raise();
        }

        void Raise()
        {
            if (editing || modal || focus == Focus.Own) return;
            if (timers.Visible) Native.KeepOnTop(timers.Handle);
            if (map.Visible) Native.KeepOnTop(map.Handle);
        }

        // ゲームのウィンドウが動いたり大きさが変わったりしたら、同じ見た目の位置についていく
        void FollowGame()
        {
            if (!Cfg.FollowWindow || editing || modal) return;
            Rectangle now = Native.ClientArea(gameWindow);
            if (now.Width < 400 || now.Height < 300) return;
            Rectangle old = new Rectangle(Cfg.GameX, Cfg.GameY, Cfg.GameW, Cfg.GameH);
            if (now == old) return;
            FollowOne(timers, old, now);
            FollowOne(map, old, now);
            Cfg.GameX = now.X;
            Cfg.GameY = now.Y;
            Cfg.GameW = now.Width;
            Cfg.GameH = now.Height;
            SavePositions();
        }

        static void FollowOne(Form f, Rectangle old, Rectangle now)
        {
            Rectangle b = f.Bounds;
            if (old.Width > 0)
            {
                if (!old.IntersectsWith(b)) return;   // わざとゲームの外に置いてある
                // 近いほうの端からの距離を保つ
                b.X = b.X + b.Width / 2 < old.X + old.Width / 2 ? now.X + (b.X - old.X) : now.Right - (old.Right - b.X);
                b.Y = b.Y + b.Height / 2 < old.Y + old.Height / 2 ? now.Y + (b.Y - old.Y) : now.Bottom - (old.Bottom - b.Y);
            }
            b.X = Math.Max(now.X, Math.Min(b.X, now.Right - b.Width));
            b.Y = Math.Max(now.Y, Math.Min(b.Y, now.Bottom - b.Height));
            f.Location = b.Location;
        }

        void SavePositions()
        {
            Cfg.TimerX = timers.Left;
            Cfg.TimerY = timers.Top;
            Cfg.MapX = map.Left;
            Cfg.MapY = map.Top;
            dirty = true;
        }

        // 排他フルスクリーンでは、外からのウィンドウを重ねられないので知らせる
        void CheckFullscreen()
        {
            if (focus == Focus.Game && ticks % 8 == 0)
            {
                int state;
                bool exclusive = link.Alive ? link.Exclusive
                    : Native.SHQueryUserNotificationState(out state) == 0 && state == 3;
                if (exclusive) exclusiveSeen = true;
                ScreenStatus = exclusive
                    ? "Unturned が排他フルスクリーンで動いています。上の「フルスクリーンでも表示する」をオンにして、ゲームを再起動してください。"
                    : "";
            }
            else if (focus != Focus.Game && exclusiveSeen && !exclusiveWarned)
            {
                exclusiveWarned = true;
                tray.ShowBalloonTip(10000, "オーバーレイが隠れる画面モードです",
                    "Unturned が排他フルスクリーンです。設定の「全般」で「フルスクリーンでも表示する」をオンにして、ゲームを再起動してください。", ToolTipIcon.Warning);
            }
        }

        // 連携がないときの判定。操作中はマウスが画面中央に固定され、メニューを開くと自由に動く。
        // 中央に固定された状態を一度も確認できていない間は、誤って隠さないよう何もしない。
        void WatchCursor()
        {
            if (focus != Focus.Game || editing) { centeredCount = 0; return; }
            Rectangle area = Native.ClientArea(gameWindow);
            Native.POINT p;
            if (area.Width <= 0 || !Native.GetCursorPos(out p)) return;
            bool centered = Math.Abs(p.X - (area.X + area.Width / 2)) <= 2 && Math.Abs(p.Y - (area.Y + area.Height / 2)) <= 2;
            centeredCount = centered ? centeredCount + 1 : 0;
            if (centeredCount >= 10) lockSeen = true;
            bool free = lockSeen && !centered;
            if (free == cursorFree) return;
            cursorFree = free;
            UpdateVisibility();
        }

        // タイトル、モード選択、読み込み中ではなく、実際に遊んでいるか
        bool InPlay()
        {
            if (!Cfg.OnlyPlaying || Cfg.ShowMode == 2 || focus == Focus.Own) return true;
            if (link.Alive) return link.Playing;
            if (link.SeenAgo < 180) return false;   // 読み込み中はゲームが止まり、連絡が途切れる
            return lockSeen && !cursorFree;         // 連携なし: 視点操作 (マウスの固定) が始まっているか
        }

        bool MenuOpen()
        {
            if (!Cfg.HideInMenus || focus != Focus.Game) return false;
            if (link.Alive && link.KnowsMenu) return link.Playing && link.Menu;
            return cursorFree;
        }

        // ---- ゲーム連携 ----
        void OnLink()
        {
            if (Cfg.GameDark != link.Dark || Cfg.GameBg != link.Bg || Cfg.GameFont != link.FontColor)
            {
                Cfg.GameDark = link.Dark;
                Cfg.GameBg = link.Bg;
                Cfg.GameFont = link.FontColor;
                dirty = true;
            }
            UpdateTheme();
            WatchEvents();
            map.UpdateLink(link);
            UpdateVisibility();
        }

        bool DeathMapActive
        {
            get { return Cfg.DeathMap && DateTime.UtcNow.Ticks < Cfg.DeathMapUntil && Cfg.DeathLevel == link.Level; }
        }

        public bool MapAvailable
        {
            get { return link.Playing && (link.Chart || link.Gps || DeathMapActive); }
        }

        // ゲーム内の出来事に合わせてピンを立て、自動開始のタイマーを動かす
        void WatchEvents()
        {
            bool first = !linkSeen;   // つながった直後の状態は、出来事として扱わない
            linkSeen = true;
            if (link.Playing)
            {
                if (!wasPlaying && !first) StartTriggered(5);
                if (wasPlaying && link.Night != wasNight) StartTriggered(link.Night ? 3 : 4);
                wasNight = link.Night;
            }
            if (link.Playing && !first && link.LeftId > lastLeftId) StartTriggered(6);
            if (link.Playing && !first && link.BackId > lastBackId && link.BackId > link.LeftId) StopTriggered(6);   // 戻ってきたらリセット
            if (link.Playing)
            {
                lastLeftId = Math.Max(lastLeftId, link.LeftId);
                lastBackId = Math.Max(lastBackId, link.BackId);
            }
            wasPlaying = link.Playing;
            if (!link.Playing) return;

            long now = DateTime.UtcNow.Ticks;
            if (link.Death != null && link.Death.Id > Cfg.LastDeathId)
            {
                Cfg.LastDeathId = link.Death.Id;
                double seconds = link.Despawn >= 1 ? Math.Min(359999, link.Despawn) : 600;
                long expire = link.Death.Id + (long)(seconds * TimeSpan.TicksPerSecond);
                foreach (TimerItem t in Cfg.Timers) if (t.Source == "death") t.Seconds = (int)seconds;
                if (now < expire && link.Death.HasPosition)
                {
                    if (Cfg.DeathPin)
                        map.AddAutoPin(link.Level, "death", link.Death, "死亡地点 " + DateTime.Now.ToString("H:mm"),
                            unchecked((int)0xFFFF5050), expire);
                    Cfg.DeathMapUntil = expire;
                    Cfg.DeathLevel = link.Level;
                }
                if (now - link.Death.Id < 10 * TimeSpan.TicksPerSecond) StartTriggered(1);
                dirty = true;
            }
            long newest = Cfg.LastDropId;
            foreach (LinkPoint d in link.Drops)
            {
                if (d.Id <= Cfg.LastDropId) continue;
                newest = Math.Max(newest, d.Id);
                if (Cfg.DropPin)
                    map.AddAutoPin(link.Level, "drop", d, "救援物資 " + DateTime.Now.ToString("H:mm"),
                        unchecked((int)0xFFFFD040), now + 20 * TimeSpan.TicksPerMinute);
            }
            if (newest > Cfg.LastDropId)
            {
                Cfg.LastDropId = newest;
                StartTriggered(2);
                dirty = true;
            }
        }

        void StopTriggered(int trigger)
        {
            bool any = false;
            foreach (TimerItem t in Cfg.Timers)
                if (t.Trigger == trigger && t.Running) { t.Stop(); any = true; }
            if (any) TimersChanged();
        }

        void StartTriggered(int trigger)
        {
            bool any = false;
            foreach (TimerItem t in Cfg.Timers)
            {
                if (t.Trigger != trigger) continue;
                // シングルのゾンビは時間では復活しない (入り直すと復活する) ので、タイマーは動かさない
                if (trigger == 6 && link.Server && t.Source.StartsWith("Zombies.")) continue;
                t.Start();
                any = true;
            }
            if (any) TimersChanged();
        }

        // サーバーに参加中の目安の秒数。サーバー設定を読み込んだタイマーがあれば、その時間を使う
        public double RespawnSeconds(bool zombie)
        {
            string key = zombie ? "Zombies.Respawn_Day_Time" : "Items.Respawn_Time";
            foreach (TimerItem t in Cfg.Timers) if (t.Source == key && t.Origin == "") return t.Seconds;
            return zombie ? 360 : 100;
        }

        void RemoveExpiredPins()
        {
            long now = DateTime.UtcNow.Ticks;
            int removed = 0;
            foreach (MapItem m in Cfg.Maps)
                removed += m.Pins.RemoveAll(delegate(Pin p) { return p.ExpireUtcTicks != 0 && p.ExpireUtcTicks < now; });
            if (removed == 0) return;
            dirty = true;
            map.Invalidate();
        }

        // ---- 自動更新 (ゲーム中と操作中は行わない) ----
        void CheckUpdates()
        {
            if (modal || editing) return;
            if (!moduleUpdateTried && linkInstalled)
            {
                moduleUpdateTried = true;
                // ゲームが起動したままでもよい。作るのに数秒かかるので裏で行う
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    if (!LinkInstaller.UpToDate) moduleProblem = LinkInstaller.Install();
                });
            }
            if (focus == Focus.Game) return;   // 遊んでいる最中には画面を出さない
            if (moduleProblem != null)
            {
                string problem = moduleProblem;
                moduleProblem = null;
                ShowError(problem, settings);
                return;
            }
            if (updateStarted != DateTime.MinValue && DateTime.UtcNow > updateStarted.AddSeconds(25))
            {
                // 新しい版が動き出せば、この版は終わっているはず
                updateStarted = DateTime.MinValue;
                ShowError("新しい版が起動しませんでした。ウイルス対策ソフトに止められた可能性があります。\n今の版はそのまま使えます。", settings);
                return;
            }
            if (!Cfg.AutoUpdate || updateShown) return;
            if (DateTime.UtcNow >= nextOnlineCheck)
            {
                nextOnlineCheck = DateTime.UtcNow.AddHours(6);
                // 通信で画面が止まらないように裏で確認し、結果は次の回に受け取る
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    bool reached;
                    onlineUpdate = SelfUpdate.Find(out reached);
                });
            }
            UpdateInfo info = onlineUpdate;
            if (info == null) return;
            updateShown = true;   // 「あとで」を選んだら、次に起動するまで聞かない
            OfferUpdate(info, settings);
        }

        void OfferUpdate(UpdateInfo info, Form owner)
        {
            using (UpdateDialog d = new UpdateDialog(info))
                if (ShowModal(d, owner) != DialogResult.OK) return;
            Save();
            Cursor.Current = Cursors.WaitCursor;
            string error = SelfUpdate.Start(info);
            Cursor.Current = Cursors.Default;
            if (error != null) ShowError("アップデートできませんでした。今の版はそのまま使えます。\n\n" + error, owner);
            else updateStarted = DateTime.UtcNow;   // 新しい版が動き出すと、終了の合図が来る
        }

        public void CheckUpdateNow(Form owner)
        {
            bool reached;
            Cursor.Current = Cursors.WaitCursor;
            UpdateInfo info = SelfUpdate.Find(out reached);
            Cursor.Current = Cursors.Default;
            if (info == null && !reached) ShowMessage("GitHub の更新情報を取得できませんでした。\n今の版: v" + SelfUpdate.Name, owner);
            else if (info == null) ShowMessage("今の版 (v" + SelfUpdate.Name + ") が最新です。", owner);
            else OfferUpdate(info, owner);
        }

        void UpdateTheme()
        {
            bool night = Cfg.NightMode == 1;
            if (Cfg.NightMode == 2)
            {
                int hour = DateTime.Now.Hour;
                night = link.Alive && link.Playing ? link.Night : (hour >= 18 || hour < 6);
            }
            Color fill, border, text;
            if (Cfg.MatchGameColors)
            {
                Color tint = Theme.Parse(Cfg.GameBg, Color.FromArgb(230, 230, 230));
                fill = Cfg.GameDark ? Color.FromArgb(12, 12, 12) : Theme.Mix(tint, Color.Black, 0.2);
                border = Cfg.GameDark ? Theme.Mix(tint, Color.Black, 0.45) : Color.FromArgb(40, 40, 40);
                text = Theme.Parse(Cfg.GameFont, Color.FromArgb(230, 230, 230));
            }
            else
            {
                fill = Theme.Parse(Cfg.CustomFill, Color.FromArgb(12, 12, 12));
                text = Theme.Parse(Cfg.CustomFont, Color.FromArgb(230, 230, 230));
                border = Theme.Mix(fill, text, 0.5);
            }
            if (night == Theme.Night && Cfg.NightStrength == Theme.Strength
                && fill == Theme.BaseFill && border == Theme.BaseBorder && text == Theme.BaseText) return;
            Theme.Night = night;
            Theme.Strength = Cfg.NightStrength;
            Theme.BaseFill = fill;
            Theme.BaseBorder = border;
            Theme.BaseText = text;
            timers.Invalidate();
            map.Invalidate();
        }

        public string LinkStatus
        {
            get
            {
                if (!link.Ready) return "状態: ほかのソフトが通信口を使用中のため、連携できません。";
                if (link.Alive)
                {
                    if (link.Version < 14) return "状態: 接続中 (古い版)。次に Unturned を起動すると新しくなり、それ以降は起動したまま更新できます。";
                    if (link.Version < LinkInstaller.LinkVersion) return "状態: 接続中 (新しい版に切り替えています)";
                    if (!link.Playing) return "状態: 接続中 (ゲームに入ると地図を確認します)";
                    if (link.Gps) return "状態: 接続中 (GPS あり" + (link.HasPosition ? "" : "、この難易度では現在地は出ません") + ")";
                    return link.Chart ? "状態: 接続中 (地図あり)" : "状態: 接続中 (地図も GPS も持っていません)";
                }
                return linkInstalled ? "状態: 導入済み (Unturned からの接続待ち)" : "状態: 未導入";
            }
        }

        bool GameIsRunning()
        {
            Process[] found = Process.GetProcessesByName(GameProcess);
            bool running = found.Length > 0;
            foreach (Process p in found) p.Dispose();
            return running;
        }

        public void InstallLink(Form owner)
        {
            string error;
            Cursor.Current = Cursors.WaitCursor;
            try { error = LinkInstaller.Install(); }
            finally { Cursor.Current = Cursors.Default; }
            linkInstalled = LinkInstaller.Installed;
            if (error != null) { ShowError(error, owner); return; }
            if (link.Alive && link.Version >= 14) ShowMessage("ゲーム連携を新しくしました。数秒で切り替わります。", owner);
            else ShowMessage("ゲーム連携を入れました。\n\n次に Steam で Unturned を BattlEye なしで起動すると、自動でつながります。", owner);
        }

        public void UninstallLink(Form owner)
        {
            string error = LinkInstaller.Uninstall();
            linkInstalled = LinkInstaller.Installed;
            if (error != null) ShowError(error, owner); else ShowMessage("ゲーム連携を外しました。", owner);
        }

        void ShowMessage(string message, IWin32Window owner)
        {
            modal = true;
            try { MessageBox.Show(owner, message, "Unturned Overlay", MessageBoxButtons.OK, MessageBoxIcon.Information); }
            finally { modal = false; }
        }

        bool Allowed()
        {
            if (Cfg.ShowMode == 2) return true;
            if (focus == Focus.Game) return true;
            // 編集中や設定画面を開いているときは、ゲームがなくても見えるようにする
            if (focus == Focus.Own && (editing || modal || settings != null)) return true;
            return Cfg.ShowMode == 1 && gameRunning;
        }

        void UpdateVisibility()
        {
            bool ok = editing || (Allowed() && !MenuOpen() && InPlay());
            bool any = editing || !Cfg.HideIdle;
            foreach (TimerItem t in Cfg.Timers) if (t.Running) any = true;
            bool showTimers = ok && Cfg.ShowTimers && any;
            bool showMap = ok && Cfg.ShowMap;
            // 連携中は、地図か GPS を持っているときだけマップを出す
            if (!editing && Cfg.LinkMap && link.Alive && !MapAvailable) showMap = false;
            if (timers.Visible != showTimers) timers.Visible = showTimers;
            if (map.Visible != showMap) map.Visible = showMap;
        }

        // ---- ショートカットキー (使える場面だけ登録し、ほかのソフトの邪魔をしない) ----
        public string[] KeyValues()
        {
            return new string[] { Cfg.KeyEdit, Cfg.KeyMap, Cfg.KeyTimer,
                Cfg.KeyStart1, Cfg.KeyStart2, Cfg.KeyStart3, Cfg.KeyStart4 };
        }

        public void SetKey(int index, string value)
        {
            if (index == 0) Cfg.KeyEdit = value;
            else if (index == 1) Cfg.KeyMap = value;
            else if (index == 2) Cfg.KeyTimer = value;
            else if (index == 3) Cfg.KeyStart1 = value;
            else if (index == 4) Cfg.KeyStart2 = value;
            else if (index == 5) Cfg.KeyStart3 = value;
            else Cfg.KeyStart4 = value;
            hotkeys.UnregisterAll();
            hotkeysOn = false;
            dirty = true;
            map.Invalidate();
        }

        void UpdateHotkeys()
        {
            bool settingsActive = focus == Focus.Own && settings != null && !editing;
            bool want = !modal && !settingsActive && (editing || Allowed());
            if (want == hotkeysOn) return;
            hotkeysOn = want;
            hotkeys.UnregisterAll();
            if (!want) return;
            string[] keys = KeyValues();
            List<string> failed = new List<string>();
            for (int i = 0; i < keys.Length; i++)
                if (!hotkeys.Register(i + 1, keys[i])) failed.Add(keys[i]);
            string text = string.Join(", ", failed.ToArray());
            if (text != "" && text != keyWarning)
                tray.ShowBalloonTip(8000, "使えないショートカットキーがあります",
                    text + " は重複しているか、ほかのソフトが使用中です。設定画面で変更できます。", ToolTipIcon.Warning);
            keyWarning = text;
        }

        void OnHotkey(int id)
        {
            if (modal) return;
            if (id == 1) ToggleEditing();
            else if (id == 2) { Cfg.ShowMap = !Cfg.ShowMap; ApplySettings(); }
            else if (id == 3) { Cfg.ShowTimers = !Cfg.ShowTimers; ApplySettings(); }
            else if (id - 4 < Cfg.Timers.Count) ToggleTimer(Cfg.Timers[id - 4]);
        }

        // ---- タイマーの操作 ----
        public void ToggleTimer(TimerItem t)
        {
            t.Toggle();
            TimersChanged();
        }

        public void MoveTimer(TimerItem t, int step)
        {
            int i = Cfg.Timers.IndexOf(t);
            int to = i + step;
            if (i < 0 || to < 0 || to >= Cfg.Timers.Count) return;
            Cfg.Timers.RemoveAt(i);
            Cfg.Timers.Insert(to, t);
            TimersChanged();
        }

        public void DeleteTimer(TimerItem t)
        {
            DetachFromSingleplayer(t);
            Cfg.Timers.Remove(t);
            TimersChanged();
        }

        // 消した・手で変えたタイマーが、自動読み込みで元に戻らないようにする
        public void DetachFromSingleplayer(TimerItem t)
        {
            if (t.Origin != "SP") return;
            Cfg.SpKeys.Remove(t.Source);
            t.Origin = "";
            t.Source = "";
        }

        public void TimersChanged()
        {
            Save();
            timers.RebuildLayout();
            UpdateVisibility();
            if (settings != null) settings.RefreshValues();
        }

        // ---- シングルプレイ設定の自動読み込み ----
        public void SyncSingleplayer(bool force)
        {
            if (!Cfg.SpAuto)
            {
                spStamp = "";
                SetSpStatus("自動読み込みはオフです。");
                if (force) dirty = true;
                return;
            }
            try
            {
                string file = Singleplayer.FindConfig(Cfg.SpMode);
                if (file == null)
                {
                    SetSpStatus("シングルプレイの設定ファイルが見つかりません。");
                    return;
                }
                string stamp = file + "|" + File.GetLastWriteTimeUtc(file).Ticks;
                if (!force && stamp == spStamp) return;

                ServerConfig config = new ServerConfig(file);
                int mode = Cfg.SpMode > 0 ? Cfg.SpMode - 1 : config.GuessedMode;
                Cfg.Timers.RemoveAll(delegate(TimerItem t) { return t.Origin == "SP" && !Cfg.SpKeys.Contains(t.Source); });
                foreach (ServerSetting x in ServerConfig.Settings)
                {
                    if (!Cfg.SpKeys.Contains(x.Key)) continue;
                    bool isDefault;
                    int seconds = (int)Math.Round(Math.Min(359999, config.Get(x, mode, out isDefault)));
                    if (seconds < 1) continue;
                    TimerItem target = null;
                    foreach (TimerItem t in Cfg.Timers) if (t.Origin == "SP" && t.Source == x.Key) target = t;
                    if (target == null)
                    {
                        target = new TimerItem();
                        target.Name = x.Label;
                        target.Source = x.Key;
                        target.Origin = "SP";
                        if (x.Key == "Items.Respawn_Time" || x.Key == "Zombies.Respawn_Day_Time") target.Trigger = 6;
                        Cfg.Timers.Add(target);
                    }
                    target.Seconds = seconds;
                }
                spStamp = stamp;
                SpStatus = "読み込み中のファイル: " + Path.GetFileName(Path.GetDirectoryName(file)) + "\\"
                    + Path.GetFileName(file) + " (" + ServerConfig.Modes[mode] + ")";
                TimersChanged();
            }
            catch (Exception)
            {
                // ゲームが書き込み中のことがあるので、次の確認でもう一度読む
                SetSpStatus("設定ファイルを読み取れませんでした。数秒後にもう一度試します。");
            }
        }

        void SetSpStatus(string text)
        {
            if (SpStatus == text) return;
            SpStatus = text;
            if (settings != null) settings.RefreshValues();
        }

        // ---- 編集モード ----
        void ToggleEditing()
        {
            if (editing) LeaveEditing(); else StartEditing();
        }

        public void StartEditing()
        {
            if (modal || editing) return;
            previousWindow = Native.GetForegroundWindow();
            if (settings != null) settings.Close();
            editing = true;
            awayTicks = 0;
            if (!Cfg.ShowTimers && !Cfg.ShowMap)
            {
                Cfg.ShowTimers = true;
                Cfg.ShowMap = true;
            }
            timers.SetEditing(true);
            map.SetEditing(true);
            UpdateVisibility();
            Form target = Cfg.ShowMap ? (Form)map : (Form)timers;
            Native.SetForegroundWindow(target.Handle);
            target.Activate();
        }

        public void LeaveEditing() { EndEditing(true); }

        void EndEditing(bool restoreWindow)
        {
            if (!editing) return;
            editing = false;
            timers.SetEditing(false);
            map.SetEditing(false);
            Save();
            // 編集前に使っていたウィンドウ (ゲーム) に戻す
            if (restoreWindow && previousWindow != IntPtr.Zero && Native.IsWindow(previousWindow))
                Native.SetForegroundWindow(previousWindow);
        }

        public void HideOverlay(OverlayForm f)
        {
            if (f == map) Cfg.ShowMap = false; else Cfg.ShowTimers = false;
            ApplySettings();
        }

        public void ApplySettings()
        {
            dirty = true;
            timers.ApplySettings();
            map.SetOpacityPercent(Cfg.MapOpacity);
            UpdateTheme();
            map.UpdateLink(link);
            UpdateVisibility();
        }

        public void ResetPositions()
        {
            Rectangle area = Cfg.FollowWindow && Cfg.GameW > 0
                ? new Rectangle(Cfg.GameX, Cfg.GameY, Cfg.GameW, Cfg.GameH) : Screen.PrimaryScreen.WorkingArea;
            timers.Location = new Point(area.X + 20, area.Y + 120);
            map.Location = new Point(area.Right - map.Width - 20, area.Y + 40);
            OverlayForm.EnsureOnScreen(map);
            SavePositions();
        }

        // ---- ダイアログ ----
        public DialogResult ShowModal(Form d, IWin32Window owner)
        {
            modal = true;
            try { return d.ShowDialog(owner); }
            finally { modal = false; }
        }

        public DialogResult ShowModal(CommonDialog d, IWin32Window owner)
        {
            modal = true;
            try { return d.ShowDialog(owner); }
            finally { modal = false; }
        }

        public void ShowError(string message, IWin32Window owner)
        {
            modal = true;
            try { MessageBox.Show(owner, message, "Unturned Overlay", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            finally { modal = false; }
        }

        // ---- 0.25 秒ごとの処理 ----
        void OnTick(object sender, EventArgs e)
        {
            ticks++;
            if (quitSignal.WaitOne(0)) { modal = false; Quit(); return; }   // 新しい版が起動したとき
            if (openSignal.WaitOne(0)) OpenSettings();   // exe をもう一度開いたとき
            UpdateFocus();

            // 編集中に別のソフトへ切り替えたら編集を終える
            if (editing && !modal && focus == Focus.Other)
            {
                if (++awayTicks >= 4) EndEditing(false);
            }
            else awayTicks = 0;

            bool active = false, ended = false, reset = false;
            foreach (TimerItem t in Cfg.Timers)
            {
                if (!t.Running) continue;
                active = true;
                double rem = t.Remaining();
                if (rem > 0) continue;
                if (t.Repeat)
                {
                    // 閉じていた間に過ぎた回数も飛ばして、次の区切りへ進める
                    long step = Math.Max(1, t.Seconds) * TimeSpan.TicksPerSecond;
                    long late = DateTime.UtcNow.Ticks - t.EndUtcTicks;
                    t.EndUtcTicks += (late / step + 1) * step;
                    ended = true;
                }
                else if (!t.Notified)
                {
                    t.Notified = true;
                    ended = true;
                }
                else if (Cfg.AutoResetSeconds > 0 && rem <= -Cfg.AutoResetSeconds)
                {
                    t.Stop();
                    reset = true;
                }
            }
            if (reset) TimersChanged();
            else if (ended) Save();
            if (active && timers.Visible) timers.Invalidate();
            if (ended && Cfg.Sound && (Cfg.SoundInBackground || focus != Focus.Other))
                SoundBox.Play(Cfg.SoundType, Cfg.Volume);

            // 5 秒ごとにシングルプレイ設定の変更を確認する
            if (!modal && Cfg.SpAuto && ticks % 20 == 0) SyncSingleplayer(false);
            if (dirty && ticks % 4 == 0) Save();

            UpdateVisibility();
            UpdateHotkeys();
            if (focus == Focus.Game) FollowGame();
            if (focus == Focus.Game || ticks % 8 == 0) Raise();
            CheckFullscreen();
            if (ticks % 4 == 0)
            {
                UpdateTheme();
                map.UpdateLink(link);   // 接続が切れたときに手動のマップへ戻す
            }
            if (settings != null) settings.UpdateStatus();
            if (ticks % 20 == 0) RemoveExpiredPins();
            if (!settled && ticks % 8 == 4)
            {
                settled = SelfUpdate.Settle() || ticks > 200;
                if (settled && AutoStart.Enabled) AutoStart.Set(true);   // 登録先を、いつもの場所に合わせる
            }
            if (ticks % 20 == 10) CheckUpdates();   // 最後に呼ぶ (更新すると終了するため)
        }

        public void Save()
        {
            dirty = false;
            if (Cfg.Save() || saveWarned) return;
            saveWarned = true;
            tray.ShowBalloonTip(8000, "設定を保存できません",
                "ドキュメントの UnturnedOverlay フォルダーに書き込めません。", ToolTipIcon.Warning);
        }

        public void Quit()
        {
            if (modal) return;
            Save();
            clock.Stop();
            linkClock.Stop();
            link.Close();
            if (foregroundHook != IntPtr.Zero) Native.UnhookWinEvent(foregroundHook);
            hotkeys.UnregisterAll();
            tray.Visible = false;
            tray.Dispose();
            ExitThread();
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool quiet = args.Length > 0 && args[0] == "/tray";
            Config config = Config.Load();
            bool first;
            using (System.Threading.EventWaitHandle open = new System.Threading.EventWaitHandle(
                false, System.Threading.EventResetMode.AutoReset, "UnturnedOverlay_OpenSettings"))
            using (System.Threading.EventWaitHandle quit = new System.Threading.EventWaitHandle(
                false, System.Threading.EventResetMode.AutoReset, "UnturnedOverlay_Quit"))
            using (System.Threading.Mutex mutex = new System.Threading.Mutex(true, "UnturnedOverlay_SingleInstance", out first))
            {
                if (!first && config.LastVersion < SelfUpdate.Version)
                {
                    // 前の版が動いていたら、終わってもらってから引き継ぐ
                    quit.Set();
                    try { first = mutex.WaitOne(8000); }
                    catch (System.Threading.AbandonedMutexException) { first = true; }
                    if (!first)
                    {
                        MessageBox.Show("前の版が動いています。画面右下の通知領域のアイコンを右クリックして終了してから、もう一度開いてください。", "Unturned Overlay");
                        return;
                    }
                    config = Config.Load();   // 前の版が終わるときに保存した内容
                }
                if (!first)
                {
                    open.Set();   // 起動済みなら、そちらの設定画面を開く
                    return;
                }
                quit.Reset();
                Native.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new App(quiet, config, open, quit));
                mutex.ReleaseMutex();
            }
        }
    }
}
