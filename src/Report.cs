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

        static object Days(List<Day> days, Dictionary<string, string> custom, bool share, Dictionary<string, int> index, List<object> info)
        {
            var r = new List<object>();
            foreach (Day d in days)
            {
                var use = new Dictionary<int, AppUse>();
                foreach (var a in d.Apps)
                {
                    if (a.Value.Hours.Sum() < 1) continue;
                    string cat = a.Key == Day.HiddenKey ? "其他" : Category.Of(a.Key, a.Value.Hint, custom);
                    string id = share ? cat : a.Key; int i; // 分享版只留下分类，程序名不写进文件
                    if (!index.TryGetValue(id, out i)) { index[id] = i = info.Count; info.Add(A(share ? cat : a.Value.Name, cat)); }
                    AppUse sum; if (!use.TryGetValue(i, out sum)) use[i] = sum = new AppUse(); sum.Add(a.Value);
                }
                var hours = new List<object>();
                for (int h = 0; h < 24; h++) if (d.Hours[h].Any(v => v > 0)) hours.Add(new object[] { h }.Concat(d.Hours[h].Select(v => (object)v)).ToArray());
                r.Add(new Dictionary<string, object> { { "d", d.Date }, { "late", d.Late }, { "un", d.Unlocks }, { "h", hours },
                    { "a", use.Select(u => A(u.Key, u.Value.Opens, Math.Round(u.Value.Longest), u.Value.Hours.Select((v, h) => new { v, h }).Where(x => x.v >= 1).SelectMany(x => new object[] { x.h, Math.Round(x.v) }).ToArray())).ToArray() } });
            }
            return r;
        }

        static object AiJson(AiReport ai, bool share)
        {
            if (ai == null) return null; var index = new Dictionary<string, int>(); var tools = new List<object[]>(); Func<string, int> of = id =>
            {
                var t = ai.Tools.FirstOrDefault(x => x.Tool.Id == id); string kind = t == null ? "其他" : t.Tool.Kind, key = share ? kind : id; int i; // 分享版只留类别
                if (!index.TryGetValue(key, out i)) { index[key] = i = tools.Count; tools.Add(A(share ? kind : t == null ? id : t.Tool.Name, kind, share || t == null ? "" : "", 0.0)); } return i;
            };
            foreach (var t in ai.Tools) { int i = of(t.Tool.Id); tools[i][3] = (double)tools[i][3] + t.Minutes; } var shown = new HashSet<string>(ai.Tools.Select(t => t.Tool.Id));
            var rows = ai.Rows.Where(u => shown.Contains(u.Tool)).Select(u => (object)A(u.Date, of(u.Tool), share ? "" : u.Model, u.Rounds, u.Sessions, u.In, u.Out, u.CacheRead, u.CacheWrite, u.Total, u.Hours.Select((v, h) => new { v, h }).Where(x => x.v > 0).SelectMany(x => new object[] { x.h, x.v }).ToArray())).ToArray();
            var old = ai.Prev.Where(u => shown.Contains(u.Tool)).ToList(); return new Dictionary<string, object> { { "count", ai.Tools.Count(t => t.Tool.Found.Count > 0) }, { "tools", tools }, { "rows", rows }, { "prev", A(old.Sum(u => u.Rounds), old.Sum(u => u.Total)) } };
        }

        public static string Tint = "blue"; // 单独用浏览器打开时的主题色
        public static string Build(Period p, DateTime now, List<Day> days, List<Day> prev, SystemHistory sys, AiReport ai, Dictionary<string, string> custom, bool share)
        {
            var info = new List<object>(); var index = new Dictionary<string, int>(); object cur = Days(days, custom, share, index, info), old = Days(prev, custom, share, index, info);
            DateTime last = (now < p.End ? now.Date : p.End.AddDays(-1));
            var sj = new Dictionary<string, object> {
                { "os", sys.Os }, { "cpu", share ? "" : sys.Cpu }, { "ram", share ? 0 : sys.RamGb }, { "installed", sys.InstallDate },
                { "batt", sys.Battery.Select(b => A(b.Start.ToString("yyyy-MM-dd", Inv), b.End.ToString("yyyy-MM-dd", Inv), b.Full, b.Design, b.ActiveMin, b.OnBatteryMin, (b.End - b.Start).TotalDays)) },
                { "awake", sys.Awake.ToDictionary(x => x.Key, x => (object)x.Value.Select(v => (object)Math.Round(v, 1))) },
                { "boots", sys.Boots }, { "standbys", sys.Standbys }, { "dirty", sys.DirtyStops }, { "updates", sys.Updates }, { "crashes", sys.Crashes }, { "hangs", sys.Hangs },
                { "powerFrom", sys.PowerFrom }, { "crashFrom", sys.CrashFrom }, { "installs", sys.Installs.ToDictionary(x => x.Key, x => (object)x.Value) }, { "installCount", sys.InstallCount },
                { "crashBy", share ? A() : sys.CrashBy.OrderByDescending(x => x.Value).Take(6).Select(x => (object)A(x.Key, x.Value)).ToArray() },
                { "programs", share ? A() : sys.Programs.Take(40).Select(x => (object)A(x.Name, x.Cat, x.Runs, x.Minutes)).ToArray() },
                { "downloads", sys.Downloads }, { "downloadGb", sys.DownloadGb }, { "shots", sys.Screenshots }, { "types", sys.FileTypes.OrderByDescending(x => x.Value).Select(x => (object)A(x.Key, x.Value)).ToArray() } };
            var pj = new Dictionary<string, object> { { "kind", p.Kind.ToString() }, { "key", p.Key }, { "from", p.Start.ToString("yyyy-MM-dd", Inv) }, { "to", last.ToString("yyyy-MM-dd", Inv) }, { "partial", now < p.End } };
            string json = Json(new Dictionary<string, object> { { "p", pj }, { "share", share }, { "cats", Category.Names }, { "apps", info }, { "days", cur }, { "prev", old }, { "ai", AiJson(ai, share) }, { "sys", sj } }); json = json.Substring(0, json.Length - 1) + ",\"accent\":" + Json(Tint) + ",\"lang\":" + Json(Lang.Code) + ",\"terms\":" + Json(Lang.Used(json)) + "}";
            string html; using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("template.html"), Encoding.UTF8)) html = r.ReadToEnd();
            return html.Replace("__ACCENTS__", Accent.Css()).Replace("__TITLE__", p.Name + " · " + p.Title).Replace("__DATA__", json);
        }

        public static string Hours(double min) { return min < 60 ? Math.Round(min) + Lang.T(" 分钟", " min") : (min / 60).ToString(min >= 6000 ? "#,0" : "0.#", Inv) + Lang.T(" 小时", " h"); }
        static double Minutes(List<Day> d) { return d.Sum(x => x.Hours.Sum(h => h[Day.Active])) / 60; }

        // 存数字，显示时再写成句子：used|本期分钟|上期分钟，或 awake|分钟
        public static string Headline(List<Day> days, List<Day> prev, SystemHistory sys)
        {
            return days.Count == 0 ? "awake|" + Math.Round(sys.Awake.Sum(x => x.Value.Sum())).ToString(Inv) : "used|" + Math.Round(Minutes(days), 1).ToString(Inv) + "|" + Math.Round(Minutes(prev), 1).ToString(Inv);
        }
        public static string Headline(Period p, string saved)
        {
            string[] f = saved.Split('|'); double cur, old = 0; if (f.Length < 2 || !double.TryParse(f[1], NumberStyles.Float, Inv, out cur)) return saved; // 旧版本存的是整句
            if (f[0] == "awake") return Lang.T("亮屏 " + Hours(cur), "Screen on for " + Hours(cur));
            string s = Lang.T("使用 " + Hours(cur), Hours(cur) + " used"), by = f.Length > 2 && double.TryParse(f[2], NumberStyles.Float, Inv, out old) ? Hours(Math.Abs(cur - old)) : "";
            if (old > 0 && Math.Abs(cur - old) >= 1) s += Lang.T("，比" + p.PrevName + (cur > old ? "多 " : "少 ") + by, ", " + by + (cur > old ? " more" : " less") + " than " + p.PrevName);
            return s;
        }

        // 每次同时写出完整版和分享版
        public static string Write(string dir, Period p, DateTime now, List<Day> days, List<Day> prev, SystemHistory sys, AiReport ai, Dictionary<string, string> custom)
        {
            Directory.CreateDirectory(dir); string f = Path.Combine(dir, Lang.T(p.Name, p.Name.Split(' ')[0]) + "_" + p.Key + ".html"); var utf8 = new UTF8Encoding(false);
            File.WriteAllText(f, Build(p, now, days, prev, sys, ai, custom, false), utf8);
            File.WriteAllText(ReportIndex.ShareFile(f), Build(p, now, days, prev, sys, ai, custom, true), utf8);
            return f;
        }
    }

    class AiReport { public List<Ai.Summary> Tools; public List<AiUse> Rows, Prev; }

    class ReportEntry { public string Key, KindName, Title, File, Created, Headline, Summary; public bool Partial; }

    // 报告目录，供主窗口和通知使用
    static class ReportIndex
    {
        static string PathOf(Store s) { return Path.Combine(s.ReportDir, "index.tsv"); }
        public static string ShareFile(string f) { string n = Path.GetFileNameWithoutExtension(f); return Path.Combine(Path.GetDirectoryName(f), n + (n[0] < 128 ? "_share" : "_分享版") + ".html"); }
        public static List<ReportEntry> Load(Store s)
        {
            if (!File.Exists(PathOf(s))) return new List<ReportEntry>();
            return File.ReadAllLines(PathOf(s), Encoding.UTF8).Select(l => l.Split('\t')).Where(f => f.Length == 7 && f[0].Length > 0 && f[0].All(c => c < 128 && (char.IsLetterOrDigit(c) || c == '-')))
                .Select(f => Show(new ReportEntry { Key = f[0], KindName = f[1], Title = f[2], File = Path.Combine(s.ReportDir, Path.GetFileName(f[3])), Created = f[4], Headline = f[5], Summary = f[5], Partial = f[6] == "1" }))
                .Where(e => File.Exists(e.File)).OrderByDescending(e => e.Created).ToList();
        }
        // 列表里的文字按当前语言现算
        static ReportEntry Show(ReportEntry e)
        {
            var p = Period.FromKey(e.Key); if (p == null) return e; e.KindName = p.Name; e.Title = p.Title; e.Summary = Report.Headline(p, e.Headline); return e;
        }
        public static void Add(Store s, ReportEntry e)
        {
            var all = Load(s).Where(x => x.Key != e.Key).ToList(); all.Insert(0, e);
            File.WriteAllLines(PathOf(s), all.Select(x => string.Join("\t", x.Key, x.KindName, x.Title, Path.GetFileName(x.File), x.Created, x.Headline, x.Partial ? "1" : "0")), new UTF8Encoding(false));
        }
    }
}
