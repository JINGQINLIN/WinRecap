using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace WinRecap
{
    // 增强报告的一天。默认不收集，单独存放在 data\plus，关闭时可以整体删除
    class Plus
    {
        public const int W = 128, H = 72; // 鼠标位置只精确到这么多格，叠加后看不出先后
        public string Date; public Dictionary<string, int> Keys = new Dictionary<string, int>(), Rage = new Dictionary<string, int>(); public int[] Trail = new int[W * H], Clicks = new int[W * H];
        public int[] ByHour = new int[24]; public Dictionary<string, int> Typed = new Dictionary<string, int>(); public int Peak; // 每小时和每个程序里的按键数，最快的一分钟按了几下（不含游戏）
        public Plus(string date) { Date = date; }
        public void Type(string app, int hour) { ByHour[hour]++; if (app != null) Add(Typed, app, 1); }
        static void Add(Dictionary<string, int> d, string k, int n) { int v; d.TryGetValue(k, out v); d[k] = v + n; }
        public void Key(string k) { Add(Keys, k, 1); }
        public void Angry(string app) { Add(Rage, app, 1); }
        public bool Empty { get { return Keys.Count == 0 && Rage.Count == 0 && Trail.All(v => v == 0) && Clicks.All(v => v == 0); } }
        public bool Hide(ICollection<string> keys) { bool any = false; foreach (var d in new[] { Rage, Typed }) foreach (string k in d.Keys.Where(keys.Contains).ToList()) any |= d.Remove(k); return any; }
        static string Grid(int[] g) { return string.Join(",", g.Select((v, i) => new { v, i }).Where(x => x.v > 0).Select(x => x.i + ":" + x.v)); }
        public string Serialize()
        {
            var sb = new StringBuilder("# WinRecap plus v1\t" + Date + "\n# K 按键 次数，不含先后顺序\n# R 程序 连续快速点击次数\n# G 位置格子 经过或点击次数\n# H 每小时按键数\n# T 程序 按键数\n# M 最快一分钟的按键数\n"); foreach (var k in Keys.OrderBy(k => k.Key, StringComparer.Ordinal)) sb.Append("K\t" + k.Key + "\t" + k.Value + "\n"); foreach (var k in Rage.OrderByDescending(k => k.Value)) sb.Append("R\t" + k.Key.Replace('\t', ' ') + "\t" + k.Value + "\n");
            if (ByHour.Any(v => v > 0)) sb.Append("H\tkeys\t" + string.Join(",", ByHour) + "\n"); foreach (var k in Typed.OrderByDescending(k => k.Value)) sb.Append("T\t" + k.Key.Replace('\t', ' ') + "\t" + k.Value + "\n"); if (Peak > 0) sb.Append("M\tpeak\t" + Peak + "\n");
            if (Trail.Any(v => v > 0)) sb.Append("G\ttrail\t" + Grid(Trail) + "\n"); if (Clicks.Any(v => v > 0)) sb.Append("G\tclicks\t" + Grid(Clicks) + "\n"); return sb.ToString();
        }
        public static Plus Parse(string date, IEnumerable<string> lines)
        {
            var p = new Plus(date); foreach (string l in lines)
            {
                string[] f = l.Split('\t'); int n; if (f.Length != 3) continue; if ((f[0] == "K" || f[0] == "R" || f[0] == "T") && int.TryParse(f[2], NumberStyles.None, CultureInfo.InvariantCulture, out n)) (f[0] == "K" ? p.Keys : f[0] == "R" ? p.Rage : p.Typed)[f[1]] = n; else if (f[0] == "M" && f[1] == "peak" && int.TryParse(f[2], NumberStyles.None, CultureInfo.InvariantCulture, out n)) p.Peak = n; else if (f[0] == "H" && f[1] == "keys") { var h = f[2].Split(','); if (h.Length == 24) p.ByHour = h.Select(x => int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out n) ? n : 0).ToArray(); }
                else if (f[0] == "G" && (f[1] == "trail" || f[1] == "clicks")) foreach (string c in f[2].Split(',')) { string[] x = c.Split(':'); int i; if (x.Length == 2 && int.TryParse(x[0], out i) && i >= 0 && i < W * H && int.TryParse(x[1], out n) && n > 0) (f[1] == "trail" ? p.Trail : p.Clicks)[i] = n; }
            }
            return p;
        }
    }

    partial class Store
    {
        string PlusDir { get { return Path.Combine(DataDir, "plus"); } }
        string PlusFile(string date) { return Path.Combine(PlusDir, date + ".tsv"); }
        public Plus LoadPlus(string date) { string f = PlusFile(date); return Plus.Parse(date, File.Exists(f) ? File.ReadAllLines(f, Encoding.UTF8) : new string[0]); }
        public void SavePlus(Plus p) { if (p.Empty) return; Directory.CreateDirectory(PlusDir); string f = PlusFile(p.Date), tmp = f + ".tmp"; WriteThrough(tmp, p.Serialize()); Swap(tmp, f); }
        public List<Plus> PlusRange(DateTime from, DateTime to)
        {
            var r = new List<Plus>(); DateTime t; if (Directory.Exists(PlusDir)) foreach (string f in Directory.GetFiles(PlusDir, "*.tsv").OrderBy(x => x)) if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && t >= from && t < to) r.Add(LoadPlus(Path.GetFileNameWithoutExtension(f))); return r;
        }
        public bool HasPlus { get { return Directory.Exists(PlusDir) || Backups().Any(b => new Store(b).HasPlus); } }
        public void DeletePlus() { if (Directory.Exists(PlusDir)) Retry(delegate { Directory.Delete(PlusDir, true); }); foreach (string b in Backups()) new Store(b).DeletePlus(); }
        void PurgePlus(HashSet<string> hidden) { foreach (Plus p in PlusRange(DateTime.MinValue, DateTime.MaxValue)) if (p.Hide(hidden)) { if (p.Empty) File.Delete(PlusFile(p.Date)); else SavePlus(p); } }
        void CopyPlus(string to, bool replace) { if (!Directory.Exists(PlusDir)) return; string dir = Path.Combine(to, "plus"); Directory.CreateDirectory(dir); foreach (string f in Directory.GetFiles(PlusDir, "*.tsv")) { string t = Path.Combine(dir, Path.GetFileName(f)); if (replace || !File.Exists(t) || new FileInfo(t).Length < new FileInfo(f).Length) File.Copy(f, t, true); } }
    }

    // 增强报告的采集，全部在这个文件里。没有开启时一个监听都不注册
    class PlusWatch
    {
        [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(Native.RAWINPUTDEVICE[] d, uint n, uint size);
        readonly IntPtr window; bool keys; readonly bool[] down = new bool[256]; readonly List<KeyValuePair<DateTime, Point>> clicks = new List<KeyValuePair<DateTime, Point>>(); int lastCell = -1; Rectangle screen;
        public bool Trail, Rage; public bool Listening { get { return keys; } }
        public PlusWatch(IntPtr hwnd) { window = hwnd; }
        public void Keyboard(bool on)
        {
            if (on == keys) return; keys = on; Array.Clear(down, 0, 256); // 键盘是 0x06，只在这里注册
            RegisterRawInputDevices(new[] { new Native.RAWINPUTDEVICE { UsagePage = 1, Usage = 6, Flags = on ? 0x100u : 1u, Target = on ? window : IntPtr.Zero } }, 1, (uint)Marshal.SizeOf(typeof(Native.RAWINPUTDEVICE)));
        }

        static readonly Dictionary<int, string> Names = MakeNames();
        static Dictionary<int, string> MakeNames()
        {
            var d = new Dictionary<int, string> { { 8, "Backspace" }, { 9, "Tab" }, { 13, "Enter" }, { 16, "Shift" }, { 160, "Shift" }, { 161, "Shift" }, { 17, "Ctrl" }, { 162, "Ctrl" }, { 163, "Ctrl" }, { 18, "Alt" }, { 164, "Alt" }, { 165, "Alt" }, { 91, "Win" }, { 92, "Win" }, { 20, "Caps" }, { 27, "Esc" }, { 32, "Space" }, { 33, "PgUp" }, { 34, "PgDn" }, { 35, "End" }, { 36, "Home" }, { 37, "Left" }, { 38, "Up" }, { 39, "Right" }, { 40, "Down" }, { 45, "Insert" }, { 46, "Delete" }, { 186, ";" }, { 187, "=" }, { 188, "," }, { 189, "-" }, { 190, "." }, { 191, "/" }, { 192, "`" }, { 219, "[" }, { 220, "\\" }, { 221, "]" }, { 222, "'" } };
            for (int i = 48; i <= 57; i++) d[i] = ((char)i).ToString(); for (int i = 65; i <= 90; i++) d[i] = ((char)i).ToString(); for (int i = 96; i <= 111; i++) d[i] = "Num"; for (int i = 112; i <= 123; i++) d[i] = "F" + (i - 111); return d;
        }
        // 只在按下的那一刻加一，长按不重复算。按过什么、先后如何都不留
        readonly Queue<DateTime> minute = new Queue<DateTime>(); // 只在内存里留最近一分钟的时刻，用来找最快的一分钟
        public void OnKey(int vkey, bool up, Plus p, string app = null, bool game = false, DateTime? at = null)
        {
            if (vkey <= 0 || vkey > 254) return; if (up) { down[vkey] = false; return; } if (down[vkey]) return; down[vkey] = true; string n; p.Key(Names.TryGetValue(vkey, out n) ? n : "Other"); DateTime t = at ?? DateTime.Now; p.Type(app, t.Hour); if (game) minute.Clear(); else { minute.Enqueue(t); while (minute.Count > 0 && (t - minute.Peek()).TotalSeconds >= 60) minute.Dequeue(); p.Peak = Math.Max(p.Peak, minute.Count); }
            bool ctrl = down[17] || down[162] || down[163], alt = down[18] || down[164] || down[165]; if (ctrl && !alt && n != null && n.Length == 1 && "ZYSCVXAF".Contains(n)) p.Key("Ctrl+" + n); if (alt && vkey == 9) p.Key("Alt+Tab");
        }

        int Cell(Point c) { if (!screen.Contains(c)) { screen = Screen.FromPoint(c).Bounds; lastCell = -1; } int x = Math.Max(0, Math.Min(Plus.W - 1, (c.X - screen.X) * Plus.W / screen.Width)), y = Math.Max(0, Math.Min(Plus.H - 1, (c.Y - screen.Y) * Plus.H / screen.Height)); return y * Plus.W + x; }
        // 两次采样之间经过的格子也算上，线条才连得起来
        public void OnMove(Point c, Plus p)
        {
            if (!Trail) return; int b = Cell(c), a = lastCell; lastCell = b; if (a == b) return; if (a < 0) { p.Trail[b]++; return; }
            int x0 = a % Plus.W, y0 = a / Plus.W, x1 = b % Plus.W, y1 = b / Plus.W, n = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)); for (int i = 1; i <= n; i++) p.Trail[(int)Math.Round(y0 + (y1 - y0) * (double)i / n) * Plus.W + (int)Math.Round(x0 + (x1 - x0) * (double)i / n)]++;
        }
        // 2 秒内在同一处点了 5 下以上，算一次暴躁点击。游戏里不算
        public void OnClick(Point c, DateTime t, string app, bool game, Plus p)
        {
            if (Trail) p.Clicks[Cell(c)]++; if (!Rage || game || app == null) { clicks.Clear(); return; }
            clicks.RemoveAll(k => (t - k.Key).TotalSeconds > 2 || Math.Abs(k.Value.X - c.X) > 40 || Math.Abs(k.Value.Y - c.Y) > 40); clicks.Add(new KeyValuePair<DateTime, Point>(t, c)); if (clicks.Count == 5) p.Angry(app); // 继续点还是同一次
        }
    }
}
