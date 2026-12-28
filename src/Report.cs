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
        public static string Build(Period p, DateTime now, List<Day> days, List<Day> prev, SystemHistory sys, AiReport ai, Dictionary<string, string> custom)
        {
            var info = new List<object>(); var index = new Dictionary<string, int>(); object cur = Days(days, custom, index, info), old = Days(prev, custom, index, info);
            DateTime last = (now < p.End ? now.Date : p.End.AddDays(-1));
            var sj = new Dictionary<string, object> {
                { "os", sys.Os }, { "cpu", sys.Cpu }, { "ram", sys.RamGb }, { "installed", sys.InstallDate },
                { "batt", sys.Battery.Select(b => A(b.Start.ToString("yyyy-MM-dd", Inv), b.End.ToString("yyyy-MM-dd", Inv), b.Full, b.Design, b.ActiveMin, b.OnBatteryMin, (b.End - b.Start).TotalDays)) },
                { "awake", sys.Awake.ToDictionary(x => x.Key, x => (object)x.Value.Select(v => (object)Math.Round(v, 1))) },
                { "boots", sys.Boots }, { "standbys", sys.Standbys }, { "dirty", sys.DirtyStops }, { "updates", sys.Updates }, { "crashes", sys.Crashes }, { "hangs", sys.Hangs },
                { "powerFrom", sys.PowerFrom }, { "crashFrom", sys.CrashFrom }, { "installs", sys.Installs.ToDictionary(x => x.Key, x => (object)x.Value) }, { "installCount", sys.InstallCount },
                { "crashBy", sys.CrashBy.OrderByDescending(x => x.Value).Take(6).Select(x => (object)A(x.Key, x.Value)).ToArray() },
                { "programs", sys.Programs.Take(40).Select(x => (object)A(x.Name, x.Cat, x.Runs, x.Minutes)).ToArray() },
                { "downloads", sys.Downloads }, { "downloadGb", sys.DownloadGb }, { "shots", sys.Screenshots }, { "types", sys.FileTypes.OrderByDescending(x => x.Value).Select(x => (object)A(x.Key, x.Value)).ToArray() } };
            var pj = new Dictionary<string, object> { { "kind", p.Kind.ToString() }, { "key", p.Key }, { "from", p.Start.ToString("yyyy-MM-dd", Inv) }, { "to", last.ToString("yyyy-MM-dd", Inv) }, { "partial", now < p.End } };
            string json = Json(new Dictionary<string, object> { { "p", pj }, { "cats", Category.Names }, { "apps", info }, { "days", cur }, { "prev", old }, { "ai", AiJson(ai) }, { "sys", sj } }); json = json.Substring(0, json.Length - 1) + ",\"accent\":" + Json(Tint) + ",\"lang\":" + Json(Lang.Code) + ",\"terms\":" + Json(Lang.Used(json)) + "}";
            return Page(p.Name + " · " + p.Title, json, p.Kind == PeriodKind.year && days.Count > 0);
        }
        static string Page(string title, string json, bool recap)
        {
            string html, js = ""; using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("template.html"), Encoding.UTF8)) html = r.ReadToEnd(); if (recap) using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("recap.js"), Encoding.UTF8)) js = r.ReadToEnd();
            return html.Replace("__RECAP__", js).Replace("__ACCENTS__", Accent.Css()).Replace("__TITLE__", title).Replace("__DATA__", json);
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

        public static string Write(string dir, Period p, DateTime now, List<Day> days, List<Day> prev, SystemHistory sys, AiReport ai, Dictionary<string, string> custom)
        {
            Directory.CreateDirectory(dir); string f = Path.Combine(dir, Lang.T(p.Name, p.Name.Split(' ')[0]) + "_" + p.Key + ".html"); var utf8 = new UTF8Encoding(false);
            File.WriteAllText(f, Build(p, now, days, prev, sys, ai, custom), utf8);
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
