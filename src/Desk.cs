using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace WinRecap
{
    // 一个程序的窗口在一块屏幕上待过的地方。位置只精确到 48×27 格
    class Land { public const int W = 48, H = 27; public double Full; public Dictionary<string, double> Spots = new Dictionary<string, double>(); }
    class Core { public int Class, Threads; public double Busy, Total; }

    // 窗口的寿命和位置。只看窗口属于哪个程序，不读标题
    class WindowWatch
    {
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct MONITOR { public int Size; public RECT All, Work; public int Flags; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITOR i);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);

        class Win { public string App; public DateTime Born; public bool Old; }
        readonly Dictionary<IntPtr, Win> live = new Dictionary<IntPtr, Win>(); bool primed;
        public static readonly double[] Steps = { 10, 60, 600, 3600, 21600, 86400 }; // 寿命分成七档
        public static int Step(double secs) { int i = 0; while (i < Steps.Length && secs >= Steps[i]) i++; return i; }
        public void Forget() { live.Clear(); primed = false; }

        public void Look(Day day, ICollection<string> hidden, DateTime now) { Look(day, hidden, now, Native.Windows(), Native.WindowAlive, AppOf); }
        // 开始记录前就在的窗口不知道何时打开，只从看到它的那一刻算起，不足一小时的不计
        public void Look(Day day, ICollection<string> hidden, DateTime now, List<IntPtr> open, Func<IntPtr, bool> alive, Func<IntPtr, string> app)
        {
            foreach (IntPtr h in live.Keys.Where(h => !alive(h)).ToList())
            {
                Win w = live[h]; live.Remove(h); if (w.App == null || hidden.Contains(w.App)) continue; double age = (now - w.Born).TotalSeconds; if (age < 0 || w.Old && age < 3600) continue; double[] v = day.LifeOf(w.App); v[Step(age)]++; v[7] = Math.Max(v[7], age);
            }
            foreach (IntPtr h in open) if (!live.ContainsKey(h)) { string k = app(h); live[h] = new Win { App = k == null || Category.SystemParts.Contains(k) ? null : k, Born = now, Old = !primed }; }
            primed = true;
        }
        // 还开着的窗口也参与“活得最久”
        public void Age(Day day, ICollection<string> hidden, DateTime now) { foreach (Win w in live.Values) { double age = (now - w.Born).TotalSeconds; if (w.App == null || age < 3600 || hidden.Contains(w.App)) continue; double[] v = day.LifeOf(w.App); v[7] = Math.Max(v[7], age); } }
        static string AppOf(IntPtr h) { uint pid; Native.GetWindowThreadProcessId(h, out pid); string p = Native.ForegroundPath(h, pid); return p == null ? null : Path.GetFileName(p).ToLowerInvariant(); }

        public static void Stand(Day day, string app, IntPtr h, double dt)
        {
            RECT r; var m = new MONITOR(); m.Size = Marshal.SizeOf(m); if (h == IntPtr.Zero || IsIconic(h) || !GetWindowRect(h, out r) || !GetMonitorInfo(MonitorFromWindow(h, 2), ref m)) return;
            Stand(day.LandOf(app, (m.Flags & 1) != 0), new[] { r.L - m.All.L, r.T - m.All.T, r.R - m.All.L, r.B - m.All.T }, m.All.R - m.All.L, m.All.B - m.All.T, dt);
        }
        public static void Stand(Land land, int[] r, int sw, int sh, double dt)
        {
            if (sw <= 0 || sh <= 0) return; Func<int, int, int, int> cell = (v, size, n) => Math.Max(0, Math.Min(n, (int)Math.Round((double)v * n / size))); int x = cell(r[0], sw, Land.W), y = cell(r[1], sh, Land.H), x2 = cell(r[2], sw, Land.W), y2 = cell(r[3], sh, Land.H); if (x2 <= x || y2 <= y) return;
            if ((x2 - x) >= Land.W * .95 && (y2 - y) >= Land.H * .9) { land.Full += dt; return; } string k = x + "," + y + "," + (x2 - x) + "," + (y2 - y); double old; land.Spots.TryGetValue(k, out old); land.Spots[k] = old + dt;
        }
    }

    // 每个核心各忙了多久。读的是系统从开机起的累计值，两次相减
    class CoreMeter
    {
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int kind, [Out] long[] data, int size, out int got);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetLogicalProcessorInformationEx(int kind, byte[] data, ref int size);
        double[][] last; int[] owner, kind; // 每个线程属于哪个核心，每个核心的能效等级
        void Map(int threads)
        {
            owner = Enumerable.Range(0, threads).ToArray(); kind = new int[threads]; int size = 0; GetLogicalProcessorInformationEx(0, null, ref size); var b = new byte[Math.Max(size, 1)]; if (size == 0 || !GetLogicalProcessorInformationEx(0, b, ref size)) return;
            var own = new int[threads]; for (int i = 0; i < threads; i++) own[i] = -1; int core = 0;
            for (int at = 0; at + 8 <= size;)
            {
                int len = BitConverter.ToInt32(b, at + 4); if (len <= 0) return; ulong mask = IntPtr.Size == 8 ? BitConverter.ToUInt64(b, at + 32) : BitConverter.ToUInt32(b, at + 32); int group = BitConverter.ToUInt16(b, at + 32 + IntPtr.Size); bool any = false;
                if (group == 0) for (int i = 0; i < Math.Min(64, threads); i++) if ((mask >> i & 1) != 0) { own[i] = core; any = true; } if (any) kind[core++] = b[at + 9]; at += len;
            }
            if (own.All(o => o >= 0)) owner = own; else kind = new int[threads];
        }
        static double[][] Read()
        {
            int n = Math.Min(64, Environment.ProcessorCount), got; var v = new long[n * 6]; if (NtQuerySystemInformation(8, v, n * 48, out got) != 0) return null; n = got / 48; // 空闲、内核（含空闲）、用户、延迟、中断、次数
            return Enumerable.Range(0, n).Select(i => new[] { (v[i * 6 + 1] + v[i * 6 + 2] - v[i * 6]) / 1e7, (v[i * 6 + 1] + v[i * 6 + 2]) / 1e7 }).ToArray();
        }
        public void Look(Day day, bool record)
        {
            var now = Read(); var was = last; last = now; if (now == null || was == null || was.Length != now.Length || !record) return; if (owner == null || owner.Length != now.Length) Map(now.Length);
            for (int i = 0; i < now.Length; i++) { double busy = now[i][0] - was[i][0], all = now[i][1] - was[i][1]; if (all <= 0 || busy < 0) continue; Core c = day.CoreOf(owner[i]); c.Class = kind[owner[i]]; c.Threads = owner.Count(o => o == owner[i]); c.Busy += busy; c.Total += all; }
        }
    }

    // 回收站里有多少东西。每 10 分钟在后台线程问一次系统
    class BinWatch
    {
        [StructLayout(LayoutKind.Sequential)] struct BIN { public int Size; public long Bytes, Items; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref BIN b);
        double[] got; double items = -1, mb; DateTime asked = DateTime.MinValue;
        public void Look(Day day, int hour, DateTime utc)
        {
            double[] v = System.Threading.Interlocked.Exchange(ref got, null); if (v != null) Count(day, hour, v[0], v[1]); if (Math.Abs((utc - asked).TotalMinutes) < 10) return; asked = utc;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { var b = new BIN { Size = Marshal.SizeOf(typeof(BIN)) }; if (SHQueryRecycleBin(null, ref b) == 0) System.Threading.Interlocked.Exchange(ref got, new[] { (double)b.Items, b.Bytes / 1048576.0 }); });
        }
        public void Count(Day day, int hour, double n, double size)
        {
            day.Hourly("bin.seen.max")[hour] = 1; double[] a = day.Hourly("bin.items.max"), b = day.Hourly("bin.mb.max"); a[hour] = Math.Max(a[hour], n); b[hour] = Math.Max(b[hour], size); if (items > 0 && n == 0) { day.Hourly("bin.empty")[hour]++; day.Hourly("bin.out")[hour] += mb; } items = n; mb = size;
        }
    }

    // 硬盘地层：各常用文件夹里的文件按最后修改的年份累加，只有大小和数量。每次扫描整份替换，另外每月留一份，年底能看它怎么变厚
    class Strata
    {
        public string Date = ""; public SortedDictionary<string, double[]> Rows = new SortedDictionary<string, double[]>(StringComparer.Ordinal); // 文件夹\t年份：字节、数量
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public void Add(string folder, int year, double bytes) { string k = folder + "\t" + year; double[] v; if (!Rows.TryGetValue(k, out v)) Rows[k] = v = new double[2]; v[0] += bytes; v[1]++; }
        public static string FileOf(Store s) { return Path.Combine(s.DataDir, "strata.tsv"); }
        public void Save(Store s) { foreach (string f in new[] { FileOf(s), Path.Combine(s.DataDir, "strata-" + Date.Substring(0, 7) + ".tsv") }) Write(f); }
        void Write(string f) { string tmp = f + ".tmp"; Store.WriteThrough(tmp, "# L 日期 文件夹 年份 字节 文件数\n" + string.Concat(Rows.Select(r => "L\t" + Date + "\t" + r.Key + "\t" + r.Value[0].ToString("0", Inv) + "\t" + r.Value[1].ToString("0", Inv) + "\n"))); Store.Swap(tmp, f); }
        public static Strata Load(Store s)
        {
            if (!File.Exists(FileOf(s))) return null; var r = new Strata(); foreach (string l in File.ReadAllLines(FileOf(s), Encoding.UTF8)) { string[] f = l.Split('\t'); int y; double a, b; if (f.Length == 6 && f[0] == "L" && int.TryParse(f[3], out y) && y > 1970 && y < 3000 && double.TryParse(f[4], NumberStyles.Float, Inv, out a) && double.TryParse(f[5], NumberStyles.Float, Inv, out b) && a >= 0 && b > 0) { r.Date = f[1]; r.Rows[f[2] + "\t" + y] = new[] { a, b }; } } return r.Rows.Count == 0 ? null : r;
        }
    }
}
