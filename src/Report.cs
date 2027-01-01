using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace WinRecap
{
    static class Report
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // 序列化为可安全嵌入 <script> 的 JSON
        public static string Json(object v)
        {
            if (v == null) return "null";
            if (v is bool) return (bool)v ? "true" : "false";
            if (v is int) return ((int)v).ToString(Inv);
            if (v is double) return Math.Round((double)v, 2).ToString("0.##", Inv);
            var s = v as string;
            if (s != null)
            {
                var sb = new StringBuilder("\"");
                foreach (char c in s) if (c < 32 || "\"\\<>&\u2028\u2029".IndexOf(c) >= 0 || char.IsSurrogate(c)) sb.AppendFormat("\\u{0:x4}", (int)c); else sb.Append(c);
                return sb.Append('"').ToString();
            }
            var d = v as IDictionary<string, object>;
            if (d != null) return "{" + string.Join(",", d.Select(p => Json(p.Key) + ":" + Json(p.Value))) + "}";
            return "[" + string.Join(",", ((System.Collections.IEnumerable)v).Cast<object>().Select(Json)) + "]";
        }
        static object[] A(params object[] a) { return a; }

        static object Days(List<Day> days, Dictionary<string, string> custom, Dictionary<string, int> index, List<object> info)
        {
            var r = new List<object>();
            foreach (Day d in days)
            {
                var use = new Dictionary<int, AppUse>();
                foreach (var a in d.Apps)
                {
                    if (a.Value.Hours.Sum() < 1) continue;
                    string cat = a.Key == Day.HiddenKey ? "其他" : Category.Of(a.Key, a.Value.Hint, custom);
                    string id = a.Key; int i;
                    if (!index.TryGetValue(id, out i)) { index[id] = i = info.Count; info.Add(A(a.Value.Name, cat)); }
                    AppUse sum; if (!use.TryGetValue(i, out sum)) use[i] = sum = new AppUse(); sum.Add(a.Value);
                }
                var hours = new List<object>();
                for (int h = 0; h < 24; h++) if (d.Hours[h].Any(v => v > 0)) hours.Add(new object[] { h }.Concat(d.Hours[h].Select(v => (object)v)).ToArray());
                r.Add(new Dictionary<string, object> { { "d", d.Date }, { "late", d.Late }, { "un", d.Unlocks }, { "h", hours },
                    { "a", use.Select(u => A(u.Key, u.Value.Opens, Math.Round(u.Value.Longest), u.Value.Hours.Select((v, h) => new { v, h }).Where(x => x.v >= 1).SelectMany(x => new object[] { x.h, Math.Round(x.v) }).ToArray())).ToArray() } });
            }
            return r;
        }

        // 第 3 版记录的汇总：程序往来、久坐、声音来源、能耗。没有这些记录时不写
        static object More(List<Day> days)
        {
            var got = days.Where(d => d.Pairs.Count > 0 || d.Extra.Count > 0 || d.Load.Count > 0 || d.Stuck.Count > 0).ToList(); if (got.Count == 0) return null;
            var names = new Dictionary<string, string>(); foreach (var a in got.SelectMany(d => d.Apps)) names[a.Key] = a.Value.Name; Func<string, string> name = k => { string n; return names.TryGetValue(k, out n) ? n : k == Day.HiddenKey ? "已隐藏" : k.EndsWith(".exe") ? k.Substring(0, k.Length - 4) : k; };
            var pairs = got.SelectMany(d => d.Pairs).GroupBy(p => p.Key).Select(g => new { K = g.Key.Split('\t'), N = g.Sum(x => x.Value) }).OrderByDescending(x => x.N).Take(8).Select(x => (object)A(name(x.K[0]), name(x.K[1]), x.N)).ToArray();
            Func<int, object[]> load = i => got.SelectMany(d => d.Load).Where(l => l.Value[i] > 0 && !Category.SystemParts.Contains(l.Key)).GroupBy(l => l.Key).Select(g => new { g.Key, V = g.Sum(x => x.Value[i]) }).OrderByDescending(x => x.V).Take(8).Select(x => (object)A(name(x.Key), Math.Round(x.V))).ToArray();
            Func<Func<Day, string>, object[]> often = f => got.Where(d => f(d) != "").GroupBy(f).OrderByDescending(g => g.Count()).Take(3).Select(g => (object)A(name(g.Key), g.Count())).ToArray();
            var win = got.OrderByDescending(d => d.Sum("windows.max")).First();
            return new Dictionary<string, object> { { "days", got.Count }, { "from", got.Min(d => d.Date) }, { "pairs", pairs }, { "cpu", load(0) }, { "sound", load(1) }, { "first", often(d => d.FirstApp) }, { "last", often(d => d.LastApp) }, { "stuck", got.SelectMany(d => d.Stuck).GroupBy(l => l.Key).Select(g => new { g.Key, V = Enumerable.Range(0, 3).Select(i => g.Sum(x => x.Value[i])).ToArray() }).OrderByDescending(x => x.V[1]).ThenByDescending(x => x.V[0]).Take(10).Select(x => (object)A(name(x.Key), Math.Round(x.V[0]), Math.Round(x.V[1]), Math.Round(x.V[2]))).ToArray() }, { "wait", Math.Round(got.Sum(d => d.Stuck.Values.Sum(v => v[0]))) }, { "windows", A((int)win.Sum("windows.max"), win.Date) } };
        }

        static Func<string, string> Names(List<Day> days) { var names = new Dictionary<string, string>(); foreach (var a in days.SelectMany(d => d.Apps)) names[a.Key] = a.Value.Name; return k => { string n; return names.TryGetValue(k, out n) ? n : k == Day.HiddenKey ? "已隐藏" : k.EndsWith(".exe") ? k.Substring(0, k.Length - 4) : k; }; }
        // 窗口的寿命和领地、每个核心的忙闲、回收站。没有记录的部分为 null
        static object DeskJson(List<Day> days)
        {
            var name = Names(days); var life = days.SelectMany(d => d.Life).GroupBy(l => l.Key).Select(g => new { g.Key, V = Enumerable.Range(0, 8).Select(i => i == 7 ? g.Max(x => x.Value[7]) : g.Sum(x => x.Value[i])).ToArray() }).ToList(); double born = life.Sum(l => l.V.Take(7).Sum());
            var cores = days.SelectMany(d => d.Cores).GroupBy(c => c.Key).OrderBy(g => g.Key).Select(g => new { g.Key, K = g.Last().Value.Class, T = g.Last().Value.Threads, B = g.Sum(x => x.Value.Busy), A = g.Sum(x => x.Value.Total) }).Where(c => c.A > 0).ToList(); var bin = days.Where(d => d.Sum("bin.seen.max") > 0).ToList();
            var got = days.Where(d => d.Life.Count > 0 || d.Lands.Count > 0 || d.Cores.Count > 0 || d.Sum("bin.seen.max") > 0).ToList(); if (got.Count == 0) return null;
            return new Dictionary<string, object> { { "from", got.Min(d => d.Date) }, { "life", born < 1 ? null : new Dictionary<string, object> { { "sum", Enumerable.Range(0, 7).Select(i => (object)life.Sum(l => l.V[i])).ToArray() }, { "apps", life.OrderByDescending(l => l.V[7]).Take(6).Union(life.OrderByDescending(l => l.V.Take(7).Sum()).Take(10)).Select(l => (object)new object[] { name(l.Key) }.Concat(l.V.Select(v => (object)Math.Round(v))).ToArray()).ToArray() } } },
                { "land", LandJson(days, name) }, { "cores", cores.Count < 2 ? null : cores.Select(c => (object)A(c.Key, c.K, c.T, Math.Round(100 * c.B / c.A, 2), Math.Round(c.B / Math.Max(1, c.T)))).ToArray() },
                { "bin", bin.Count == 0 ? null : bin.Select(d => (object)A(d.Date, d.Sum("bin.items.max"), Math.Round(d.Sum("bin.mb.max"), 1), d.Sum("bin.empty"), Math.Round(d.Sum("bin.out"), 1))).ToArray() } };
        }
        // 每一格归停留最久的程序。铺满屏幕的不参与，否则一家独占；有多块屏幕时取用得最多的那块
        static object LandJson(List<Day> days, Func<string, string> name)
        {
            var all = days.SelectMany(d => d.Lands).GroupBy(l => l.Key.Split('\t')[1]).OrderByDescending(g => g.Sum(l => l.Value.Full + l.Value.Spots.Values.Sum())).FirstOrDefault(); if (all == null) return null; double full = all.Sum(l => l.Value.Full), spot = all.Sum(l => l.Value.Spots.Values.Sum()); if (spot < 1800) return null;
            var apps = all.GroupBy(l => l.Key.Split('\t')[0]).Select(g => { var v = new double[Land.W * Land.H]; foreach (var s in g.SelectMany(l => l.Value.Spots)) { int[] q = s.Key.Split(',').Select(int.Parse).ToArray(); for (int y = q[1]; y < Math.Min(Land.H, q[1] + q[3]); y++) for (int x = q[0]; x < Math.Min(Land.W, q[0] + q[2]); x++) v[y * Land.W + x] += s.Value; } return new { g.Key, V = v, S = g.Sum(l => l.Value.Spots.Values.Sum()) }; }).OrderByDescending(a => a.S).Take(8).ToList();
            var own = new byte[Land.W * Land.H]; var on = new byte[own.Length]; double top = Math.Max(1, apps.Max(a => a.V.Max())); for (int i = 0; i < own.Length; i++) { int best = Enumerable.Range(0, apps.Count).OrderByDescending(a => apps[a].V[i]).First(); double v = apps[best].V[i]; if (v < 60) continue; own[i] = (byte)(best + 1); on[i] = (byte)Math.Round(255 * Math.Sqrt(v / top)); }
            return new Dictionary<string, object> { { "w", Land.W }, { "h", Land.H }, { "full", Math.Round(100 * full / (full + spot)) }, { "apps", apps.Select((a, i) => (object)A(name(a.Key), Math.Round(a.S), own.Count(o => o == i + 1))).ToArray() }, { "own", Convert.ToBase64String(own) }, { "on", Convert.ToBase64String(on) } };
        }
        // 不足 100 MB 的年份多半是压缩包和工具里自带的旧日期，不单独成层
        // 每天都记到的充电上限取最常见的，没有记录时用电池报告里看出来的
        static int Cap(List<Day> days, SystemHistory sys) { var l = days.Select(d => SystemHistory.Snap(d.Sum("power.cap.max"))).Where(v => v > 0).GroupBy(v => v).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key).FirstOrDefault(); return l == null ? sys.ChargeCap : l.Key; }
        static object PowerJson(List<Day> days)
        {
            var got = days.Where(d => d.Sum("power.high.max") > 0).ToList(); if (got.Count == 0) return null; Func<Day, string, int, double> at = (d, k, h) => { double[] v; return d.Extra.TryGetValue(k, out v) ? v[h] : 0; };
            return got.Select(d => (object)A(d.Date, Enumerable.Range(0, 24).Where(h => at(d, "power.high.max", h) > 0).SelectMany(h => new object[] { h, 100 - at(d, "power.used.max", h), at(d, "power.high.max", h), at(d, "power.plug", h), at(d, "power.unplug", h) }).ToArray())).ToArray();
        }
        static object StrataJson(Strata s) { if (s == null) return null; var big = new HashSet<string>(s.Rows.GroupBy(r => r.Key.Split('\t')[1]).Where(g => g.Sum(r => r.Value[0]) >= 1e8).Select(g => g.Key)); return big.Count == 0 ? null : new Dictionary<string, object> { { "date", s.Date }, { "rows", s.Rows.Where(r => big.Contains(r.Key.Split('\t')[1])).Select(r => (object)A(r.Key.Split('\t')[0], int.Parse(r.Key.Split('\t')[1]), Math.Round(r.Value[0] / 1e9, 2), r.Value[1])).ToArray() } }; }

        static object DiskJson(List<DiskDay> disk)
        {
            if (disk == null || disk.Count == 0) return null; Func<double, double> gb = v => Math.Round(v / 1e9, 1);
            return new Dictionary<string, object> { { "vols", disk.SelectMany(d => d.Volumes.Keys).Distinct().OrderBy(k => k).Select(k => (object)A(k, disk.Where(d => d.Volumes.ContainsKey(k)).Select(d => (object)A(d.Date, gb(d.Volumes[k][0]), gb(d.Volumes[k][1]))).ToArray())).ToArray() },
                { "folders", disk.Where(d => d.Folders.Count > 0).Select(d => (object)A(d.Date, d.Folders.ToDictionary(f => f.Key, f => (object)gb(f.Value)))).ToArray() } };
        }
        static object PlusJson(List<Plus> plus, List<Day> days)
        {
            if (plus == null || plus.Count == 0) return null; var names = new Dictionary<string, string>(); foreach (var a in days.SelectMany(d => d.Apps)) names[a.Key] = a.Value.Name; Func<string, string> name = k => { string n; return names.TryGetValue(k, out n) ? n : k.EndsWith(".exe") ? k.Substring(0, k.Length - 4) : k; };
            Func<Func<Plus, int[]>, string> grid = f => { var g = new double[Plus.W * Plus.H]; foreach (var p in plus) { var v = f(p); for (int i = 0; i < g.Length; i++) g[i] += v[i]; } var some = g.Where(v => v > 0).OrderBy(v => v).ToArray(); if (some.Length < 50) return ""; double top = some[(int)(some.Length * .995)]; return Convert.ToBase64String(g.Select(v => (byte)Math.Round(255 * Math.Sqrt(Math.Min(1, v / top)))).ToArray()); }; // 开方后细节更清楚
            // 生长过程：按时间切成最多 16 段，每段都是到那天为止的累积，亮度标准和最后一张相同
            var grow = new List<object>(); if (plus.Count >= 6) { var g = new double[Plus.W * Plus.H]; var end = new double[g.Length]; foreach (var p in plus) for (int i = 0; i < g.Length; i++) end[i] += p.Trail[i]; var some = end.Where(v => v > 0).OrderBy(v => v).ToArray(); int n = Math.Min(16, plus.Count), at = 0; if (some.Length >= 50) { double top = some[(int)(some.Length * .995)]; for (int k = 1; k <= n; k++) { int to = plus.Count * k / n; for (; at < to; at++) for (int i = 0; i < g.Length; i++) g[i] += plus[at].Trail[i]; grow.Add(A(plus[to - 1].Date, Convert.ToBase64String(g.Select(v => (byte)Math.Round(255 * Math.Sqrt(Math.Min(1, v / top)))).ToArray()))); } } }
            return new Dictionary<string, object> { { "days", plus.Count }, { "grow", grow }, { "from", plus.Min(p => p.Date) }, { "keys", plus.SelectMany(p => p.Keys).GroupBy(k => k.Key).ToDictionary(g => g.Key, g => (object)g.Sum(x => x.Value)) }, { "rage", plus.SelectMany(p => p.Rage).GroupBy(k => k.Key).Select(g => new { g.Key, N = g.Sum(x => x.Value) }).OrderByDescending(x => x.N).Take(8).Select(x => (object)A(name(x.Key), x.N)).ToArray() }, { "w", Plus.W }, { "h", Plus.H }, { "trail", grid(p => p.Trail) }, { "clicks", grid(p => p.Clicks) } };
        }

        static object AiJson(AiReport ai)
        {
            if (ai == null) return null; var index = new Dictionary<string, int>(); var tools = new List<object[]>(); Func<string, int> of = id =>
            {
                var t = ai.Tools.FirstOrDefault(x => x.Tool.Id == id); string kind = t == null ? "其他" : t.Tool.Kind, key = id; int i;
                if (!index.TryGetValue(key, out i)) { index[key] = i = tools.Count; tools.Add(A(t == null ? id : t.Tool.Name, kind, "", 0.0)); } return i;
            };
            foreach (var t in ai.Tools) { int i = of(t.Tool.Id); tools[i][3] = (double)tools[i][3] + t.Minutes; } var shown = new HashSet<string>(ai.Tools.Select(t => t.Tool.Id));
            var rows = ai.Rows.Where(u => shown.Contains(u.Tool)).Select(u => (object)A(u.Date, of(u.Tool), u.Model, u.Rounds, u.Sessions, u.In, u.Out, u.CacheRead, u.CacheWrite, u.Total, u.Hours.Select((v, h) => new { v, h }).Where(x => x.v > 0).SelectMany(x => new object[] { x.h, x.v }).ToArray())).ToArray();
            var old = ai.Prev.Where(u => shown.Contains(u.Tool)).ToList(); return new Dictionary<string, object> { { "count", ai.Tools.Count(t => t.Tool.Found.Count > 0) }, { "tools", tools }, { "rows", rows }, { "prev", A(old.Sum(u => u.Rounds), old.Sum(u => u.Total)) } };
        }

        public static string Tint = "blue"; // 单独用浏览器打开时的主题色
        public static string Build(Period p, DateTime now, List<Day> days, List<Day> prev, SystemHistory sys, AiReport ai, Dictionary<string, string> custom, List<DiskDay> disk = null, List<Plus> plus = null, Strata rock = null)
        {
            var info = new List<object>(); var index = new Dictionary<string, int>(); object cur = Days(days, custom, index, info), old = Days(prev, custom, index, info);
            DateTime last = (now < p.End ? now.Date : p.End.AddDays(-1));
            var sj = new Dictionary<string, object> {
                { "os", sys.Os }, { "cpu", sys.Cpu }, { "ram", sys.RamGb }, { "installed", sys.InstallDate },
                { "batt", sys.Battery.Select(b => A(b.Start.ToString("yyyy-MM-dd", Inv), b.End.ToString("yyyy-MM-dd", Inv), b.Full, b.Design, b.ActiveMin, b.OnBatteryMin, (b.End - b.Start).TotalDays, b.Energy, b.Standby, Math.Round(b.StandbyMin), Math.Round(b.FullMin), b.Changed ? 1 : 0)) }, { "cap", Cap(days, sys) },
                { "awake", sys.Awake.ToDictionary(x => x.Key, x => (object)x.Value.Select(v => (object)Math.Round(v, 1))) },
                { "boots", sys.Boots }, { "standbys", sys.Standbys }, { "dirty", sys.DirtyStops }, { "updates", sys.Updates }, { "crashes", sys.Crashes }, { "hangs", sys.Hangs },
                { "powerFrom", sys.PowerFrom }, { "crashFrom", sys.CrashFrom }, { "installs", sys.Installs.ToDictionary(x => x.Key, x => (object)x.Value) }, { "installCount", sys.InstallCount },
                { "crashBy", sys.CrashBy.OrderByDescending(x => x.Value).Take(6).Select(x => (object)A(x.Key, x.Value)).ToArray() },
                { "programs", sys.Programs.Take(40).Select(x => (object)A(x.Name, x.Cat, x.Runs, x.Minutes)).ToArray() },
                { "downloads", sys.Downloads }, { "downloadGb", sys.DownloadGb }, { "shots", sys.Screenshots }, { "types", sys.FileTypes.OrderByDescending(x => x.Value).Select(x => (object)A(x.Key, x.Value)).ToArray() } };
            var pj = new Dictionary<string, object> { { "kind", p.Kind.ToString() }, { "key", p.Key }, { "from", p.Start.ToString("yyyy-MM-dd", Inv) }, { "to", last.ToString("yyyy-MM-dd", Inv) }, { "partial", now < p.End } };
            string json = Json(new Dictionary<string, object> { { "p", pj }, { "cats", Category.Names }, { "apps", info }, { "days", cur }, { "prev", old }, { "more", More(days) }, { "disk", DiskJson(disk) }, { "plus", PlusJson(plus, days) }, { "desk", DeskJson(days) }, { "strata", StrataJson(rock) }, { "power", PowerJson(days) }, { "ai", AiJson(ai) }, { "sys", sj } }); json = json.Substring(0, json.Length - 1) + ",\"accent\":" + Json(Tint) + ",\"lang\":" + Json(Lang.Code) + ",\"terms\":" + Json(Lang.Used(json)) + "}";
            return Page(p.Name + " · " + p.Title, json, p.Kind == PeriodKind.year && days.Count > 0);
        }
        static string Page(string title, string json, bool recap)
        {
            string html, js = "", scenes; using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("scenes.js"), Encoding.UTF8)) scenes = r.ReadToEnd(); using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("template.html"), Encoding.UTF8)) html = r.ReadToEnd(); if (recap) using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("recap.js"), Encoding.UTF8)) js = r.ReadToEnd();
            return html.Replace("__SCENES__", scenes).Replace("__RECAP__", js).Replace("__ACCENTS__", Accent.Css()).Replace("__TITLE__", title).Replace("__DATA__", json);
        }

        public static string Hours(double min) { return min < 60 ? Math.Round(min) + Lang.T(" 分钟", " min") : (min / 60).ToString(min >= 6000 ? "#,0" : "0.#", Inv) + Lang.T(" 小时", " h"); }
        static double Minutes(List<Day> d) { return d.Sum(x => x.Hours.Sum(h => h[Day.Active])) / 60; }

        // 开始记录以前的亮屏时间，年报里和电池报告取多的。算法和报告页面里的 whole 相同，两处数字才一致
        public static double Before(Period p, List<Day> days, SystemHistory sys)
        {
            string first = days.Count == 0 ? null : days.Min(d => d.Date); double log = sys.Awake.Where(x => first == null || string.CompareOrdinal(x.Key, first) < 0).Sum(x => x.Value.Sum()); if (p.Kind != PeriodKind.year) return log;
            DateTime at = first == null ? DateTime.MaxValue : DateTime.ParseExact(first, "yyyy-MM-dd", Inv); double span, batt = 0;
            foreach (var b in sys.Battery.Where(b => b.Start.Date < at)) { span = Math.Max(1, (b.End - b.Start).TotalDays); batt += b.ActiveMin * (b.End.Date > at ? Math.Min(1, (at - b.Start.Date).TotalDays / span) : 1); }
            return Math.Max(log, batt);
        }
        // 存数字，显示时再写成句子：used|本期分钟|上期分钟；mixed|分钟 含估算；awake|分钟 是旧版本写的
        public static string Headline(Period p, List<Day> days, List<Day> prev, SystemHistory sys)
        {
            double before = Before(p, days, sys); if (before > 0) return "mixed|" + Math.Round(before + Minutes(days), 1).ToString(Inv);
            return days.Count == 0 ? "awake|" + Math.Round(sys.Awake.Sum(x => x.Value.Sum())).ToString(Inv) : "used|" + Math.Round(Minutes(days), 1).ToString(Inv) + "|" + Math.Round(Minutes(prev), 1).ToString(Inv);
        }
        public static string Headline(Period p, string saved)
        {
            string[] f = saved.Split('|'); double cur, old = 0; if (f.Length < 2 || !double.TryParse(f[1], NumberStyles.Float, Inv, out cur)) return saved; // 旧版本存的是整句
            if (f[0] == "mixed") return Lang.T("和电脑相处 " + Hours(cur), Hours(cur) + " with your PC");
            if (f[0] == "awake") return Lang.T("亮屏 " + Hours(cur), "Screen on for " + Hours(cur));
            string s = Lang.T("使用 " + Hours(cur), Hours(cur) + " used"), by = f.Length > 2 && double.TryParse(f[2], NumberStyles.Float, Inv, out old) ? Hours(Math.Abs(cur - old)) : "";
            if (old > 0 && Math.Abs(cur - old) >= 1) s += Lang.T("，比" + p.PrevName + (cur > old ? "多 " : "少 ") + by, ", " + by + (cur > old ? " more" : " less") + " than " + p.PrevName);
            return s;
        }

        // 旧报告只取出数据，换上现在的页面，这样更新软件后界面一致。认不出的文件不动
        public static void Refresh(string file)
        {
            {
                string f = file; if (!File.Exists(f)) return; string old = File.ReadAllText(f, Encoding.UTF8); const string open = "<script id=\"data\" type=\"application/json\">"; int a = old.IndexOf(open, StringComparison.Ordinal), b = a < 0 ? -1 : old.IndexOf("</script>", a, StringComparison.Ordinal); if (b < 0) return;
                string json = old.Substring(a + open.Length, b - a - open.Length), title = System.Text.RegularExpressions.Regex.Match(old, "<title>([^<]*)</title>").Groups[1].Value; if (!json.StartsWith("{\"p\":{") || !json.EndsWith("}") || json.Contains("<")) return;
                string now = Page(title, json, json.StartsWith("{\"p\":{\"kind\":\"year\"") && !json.Contains("\"days\":[],\"prev\"")); if (now == old) return;
                string tmp = f + ".tmp"; Store.WriteThrough(tmp, now); Store.Swap(tmp, f);
            }
        }

        // 回顾里挑好的卡片，存到报告旁边的文件夹。第一张之前清掉上次保存的，免得混在一起
        public static string CardDir(string report, string key) { return Path.Combine(Path.GetDirectoryName(report), Lang.T("回顾_", "Recap_") + key); }
        public static bool SaveCard(string report, string message)
        {
            var m = System.Text.RegularExpressions.Regex.Match(message.Length > 40 ? message.Substring(0, 40) : message, @"^card:([0-9]{4}):([0-9]{2}):"); if (!m.Success || message.Length > 12 << 20) return false;
            byte[] png; try { png = Convert.FromBase64String(message.Substring(m.Length)); } catch (FormatException) { return false; } if (png.Length < 8 || png[0] != 0x89 || png[1] != 'P' || png[2] != 'N' || png[3] != 'G') return false;
            string dir = CardDir(report, m.Groups[1].Value); Directory.CreateDirectory(dir); if (m.Groups[2].Value == "01") foreach (string f in Directory.GetFiles(dir, "*.png")) if (System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f), @"^\d\d\.png$")) File.Delete(f);
            File.WriteAllBytes(Path.Combine(dir, m.Groups[2].Value + ".png"), png); return true;
        }

        // 壁纸存到报告旁边。消息形如 wall:set:city:2026:图片
        public static string SaveWall(string report, string message, out bool set)
        {
            set = false; var m = System.Text.RegularExpressions.Regex.Match(message.Length > 60 ? message.Substring(0, 60) : message, @"^wall:(save|set):(art|city|strata|meadow):([0-9A-Z-]{4,10}):"); if (!m.Success || message.Length > 60 << 20) return null; set = m.Groups[1].Value == "set";
            byte[] png; try { png = Convert.FromBase64String(message.Substring(m.Length)); } catch (FormatException) { return null; } if (png.Length < 8 || png[0] != 0x89 || png[1] != 'P' || png[2] != 'N' || png[3] != 'G') return null;
            string name = new Dictionary<string, string> { { "art", Lang.T("鼠标画", "Mouse painting") }, { "city", Lang.T("程序城市", "Program city") }, { "strata", Lang.T("硬盘地层", "Disk strata") }, { "meadow", Lang.T("窗口草地", "Window meadow") } }[m.Groups[2].Value], dir = Path.Combine(Path.GetDirectoryName(report), Lang.T("壁纸", "Wallpapers")), f = Path.Combine(dir, name + "_" + m.Groups[3].Value + ".png"); Directory.CreateDirectory(dir); File.WriteAllBytes(f, png); return f;
        }

        public static string Write(string dir, Period p, DateTime now, List<Day> days, List<Day> prev, SystemHistory sys, AiReport ai, Dictionary<string, string> custom, List<DiskDay> disk, List<Plus> plus, Strata rock = null)
        {
            Directory.CreateDirectory(dir); string f = Path.Combine(dir, Lang.T(p.Name, p.Name.Split(' ')[0]) + "_" + p.Key + ".html"); var utf8 = new UTF8Encoding(false);
            File.WriteAllText(f, Build(p, now, days, prev, sys, ai, custom, disk, plus, rock), utf8);
            return f;
        }
    }

    class AiReport { public List<Ai.Summary> Tools; public List<AiUse> Rows, Prev; }

    class ReportEntry { public string Key, KindName, Title, File, Created, Headline, Summary; public bool Partial; }

    // 报告目录，供主窗口和通知使用
    static class ReportIndex
    {
        static string PathOf(Store s) { return Path.Combine(s.ReportDir, "index.tsv"); }
        // 0.4 版会同时生成一份分享版，删除报告时一并清掉
        static string ShareFile(string f) { string n = Path.GetFileNameWithoutExtension(f); return Path.Combine(Path.GetDirectoryName(f), n + (n[0] < 128 ? "_share" : "_分享版") + ".html"); }
        public static List<ReportEntry> Load(Store s)
        {
            if (!File.Exists(PathOf(s))) return new List<ReportEntry>();
            return File.ReadAllLines(PathOf(s), Encoding.UTF8).Select(l => l.Split('\t')).Where(f => f.Length == 7 && f[0].Length > 0 && f[0].All(c => c < 128 && (char.IsLetterOrDigit(c) || c == '-')))
                .Select(f => Show(new ReportEntry { Key = f[0], KindName = f[1], Title = f[2], File = Path.Combine(s.ReportDir, Path.GetFileName(f[3])), Created = f[4], Headline = f[5], Summary = f[5], Partial = f[6] == "1" }))
                .Where(e => File.Exists(e.File)).OrderByDescending(e => e.Created).ToList();
        }
        // 报告移到回收站；从回顾里存下来的图片保留
        public static void Remove(Store s, ReportEntry e)
        {
            foreach (string f in new[] { e.File, ShareFile(e.File) }) if (File.Exists(f)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); Save(s, Load(s).Where(x => x.Key != e.Key));
        }
        // 结束得比 months 个月更早的周报和月报。季报和年报很少，一直留着；刚生成的那份不动
        public static List<ReportEntry> Extra(Store s, int months, DateTime now, string spare = null)
        {
            return months <= 0 ? new List<ReportEntry>() : Load(s).Where(e => { var p = Period.FromKey(e.Key); return p != null && e.Key != spare && (p.Kind == PeriodKind.week || p.Kind == PeriodKind.month) && p.End <= now.Date.AddMonths(-months); }).ToList();
        }
        public static void Trim(Store s, int months, DateTime now, string spare = null) { foreach (var e in Extra(s, months, now, spare)) try { Remove(s, e); } catch (IOException) { } catch (UnauthorizedAccessException) { } catch (OperationCanceledException) { } } // 被占用的下次再清
        // 列表里的文字按当前语言现算
        static ReportEntry Show(ReportEntry e)
        {
            var p = Period.FromKey(e.Key); if (p == null) return e; e.KindName = p.Name; e.Title = p.Title; e.Summary = Report.Headline(p, e.Headline); return e;
        }
        public static void Add(Store s, ReportEntry e)
        {
            var all = Load(s).Where(x => x.Key != e.Key).ToList(); all.Insert(0, e);
            Save(s, all);
        }
        static void Save(Store s, IEnumerable<ReportEntry> all)
        {
            File.WriteAllLines(PathOf(s), all.Select(x => string.Join("\t", x.Key, x.KindName, x.Title, Path.GetFileName(x.File), x.Created, x.Headline, x.Partial ? "1" : "0")), new UTF8Encoding(false));
        }
    }
}
