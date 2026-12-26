using System;
using System.Collections.Generic;
using System.Linq;

namespace WinRecap
{
    // 虚构数据，用于预览和测试
    static class Demo
    {
        public static List<AiUse> AiRows(int year)
        {
            var r = new Random(11); var l = new List<AiUse>(); string[][] tools = { new[] { "claude-code", "claude-opus-5-6", "9", "1" }, new[] { "codex", "gpt-6.2-sol", "6", "0.8" }, new[] { "cursor", "", "5", "0" }, new[] { "gemini", "gemini-3-pro", "2", "0.4" } };
            for (var t = new DateTime(year, 1, 1); t.Year == year; t = t.AddDays(1)) foreach (var x in tools)
            {
                bool off = t.DayOfWeek == DayOfWeek.Saturday || t.DayOfWeek == DayOfWeek.Sunday; if (r.NextDouble() < (off ? .7 : .25)) continue; double rounds = Math.Ceiling(int.Parse(x[2]) * r.NextDouble() * (0.35 + t.Month / 7.0)), k = rounds * double.Parse(x[3], global::System.Globalization.CultureInfo.InvariantCulture);
                var u = new AiUse { Date = t.ToString("yyyy-MM-dd"), Tool = x[0], Rounds = rounds, Sessions = Math.Ceiling(rounds / 5) }; for (int i = 0; i < rounds; i++) u.Hours[new[] { 9, 10, 10, 11, 14, 15, 15, 16, 17, 20, 21, 21, 22, 23 }[r.Next(14)]]++; l.Add(u); if (k <= 0) continue;
                var v = new AiUse { Date = u.Date, Tool = x[0], Model = x[0] == "claude-code" && r.NextDouble() < .25 ? "claude-sonnet-5-6" : x[1], In = k * 900, Out = k * 5200, CacheWrite = k * 21000, CacheRead = k * (180000 + r.Next(160000)) }; v.Total = v.In + v.Out + v.CacheRead + v.CacheWrite; if (x[0] == "codex") v.In = v.Out = v.CacheRead = v.CacheWrite = 0; l.Add(v);
            }
            return l;
        }
        public static List<AiTool> AiTools()
        {
            var on = new Dictionary<string, string> { { "claude-code", "命令行" }, { "codex", "应用" }, { "cursor", "应用" }, { "gemini", "命令行" }, { "claude", "应用" }, { "doubao", "应用" }, { "lmstudio", "应用" }, { "ghcopilot", "扩展" } }; var all = AiTool.Catalog(); foreach (var t in all) if (on.ContainsKey(t.Id)) t.Found.Add(on[t.Id]); return all;
        }
        public static AiReport AiData(Period p, List<Day> days)
        {
            var all = AiRows(2026); Func<Period, List<AiUse>> cut = x => all.Where(u => { DateTime t = DateTime.Parse(u.Date); return t >= x.Start && t < x.End; }).ToList(); var cur = cut(p); return new AiReport { Rows = cur, Prev = cut(p.Prev()), Tools = Ai.Summarize(AiTools(), cur, days, new HashSet<string>()) };
        }

        class App_ { public string Exe, Name, Hint = ""; public Func<int, bool, int, double> Weight; }
        static App_ P(string exe, string name, Func<int, bool, int, double> w, string hint = "") { return new App_ { Exe = exe, Name = name, Weight = w, Hint = hint }; }

        // 一位独立开发者的一年：春节和国庆放假，三到六月做产品，六月上旬冲刺，七月外出，秋天做设计，年底写总结
        public static List<Day> Days(int year) { return Days(new DateTime(year, 12, 31, 23, 59, 0)); }
        public static List<Day> Days(DateTime until)
        {
            int year = until.Year; var r = new Random(20); var days = new List<Day>(); Func<double, double, double> R = (a, b) => a + r.NextDouble() * (b - a);
            Func<DateTime, string> phase = t => t.Month == 2 && t.Day >= 14 && t.Day <= 23 ? "holiday" : t.Month == 10 && t.Day <= 7 ? "holiday" : t.Month == 7 && t.Day >= 11 && t.Day <= 19 ? "away" : t.Month == 6 && t.Day <= 18 ? "sprint" : t.Month >= 3 && t.Month <= 6 ? "build" : t.Month >= 8 && t.Month <= 10 ? "design" : t.Month == 12 ? "wrap" : "normal"; string ph = "";
            var apps = new[] {
                P("code.exe", "Visual Studio Code", (h, w, m) => (w ? 6 : 26) * (ph == "sprint" ? 1.7 : ph == "build" ? 1.35 : ph == "design" ? .7 : 1)), P("msedge.exe", "Microsoft Edge", (h, w, m) => 21), P("weixin.exe", "微信", (h, w, m) => h == 12 || h == 18 || h > 21 ? 16 : 8), P("windowsterminal.exe", "Windows Terminal", (h, w, m) => (w ? 2 : 8) * (ph == "sprint" ? 1.6 : 1)),
                P("figma.exe", "Figma", (h, w, m) => w ? 1 : ph == "design" ? 19 : 5), P("winword.exe", "Microsoft Word", (h, w, m) => ph == "wrap" ? 13 : 3), P("powerpnt.exe", "Microsoft PowerPoint", (h, w, m) => ph == "wrap" ? 9 : 2), P("obsidian.exe", "Obsidian", (h, w, m) => h < 10 || h > 21 ? 9 : 5), P("wemeetapp.exe", "腾讯会议", (h, w, m) => !w && (h == 10 || h == 15) ? 12 : 0),
                P("claude.exe", "Claude", (h, w, m) => 2 + m * .7), P("cursor.exe", "Cursor", (h, w, m) => w ? 1 : m * .55), P("cloudmusic.exe", "网易云音乐", (h, w, m) => 3), P("bilibili.exe", "哔哩哔哩", (h, w, m) => h > 18 || w ? 15 : h == 12 ? 9 : 0), P("steam_game.exe", "星露谷物语", (h, w, m) => ph == "holiday" ? (h > 13 ? 38 : 6) : h > 19 || w ? 10 : 0, "game"), P("jianyingpro.exe", "剪映专业版", (h, w, m) => w && h > 9 ? 9 : 0), P("explorer.exe", "文件资源管理器", (h, w, m) => 4) };
            double[] work = { 9, 4, 1, 0, 0, 0, 0, 5, 26, 45, 51, 46, 18, 24, 46, 52, 48, 38, 16, 26, 42, 46, 40, 24 }, rest = { 14, 7, 2, 0, 0, 0, 0, 1, 5, 14, 24, 28, 18, 24, 32, 34, 28, 22, 18, 30, 44, 50, 46, 30 };
            for (var t = new DateTime(year, 1, 1); t <= until; t = t.AddDays(1))
            {
                ph = phase(t); bool weekend = t.DayOfWeek == DayOfWeek.Saturday || t.DayOfWeek == DayOfWeek.Sunday, off = weekend || ph == "holiday" || t.Month == 1 && t.Day == 1 || t.Month == 5 && t.Day <= 3; double skip = r.NextDouble();
                if (ph == "away" && skip < .8 || off && skip < .13 || !off && skip < .015) continue;
                var d = new Day(t.ToString("yyyy-MM-dd")); double mood = R(.72, 1.12) * (ph == "sprint" ? 1.18 : ph == "away" ? .3 : 1), late = ph == "sprint" ? .75 : t.DayOfWeek == DayOfWeek.Friday || t.DayOfWeek == DayOfWeek.Saturday ? .4 : .14; bool up = r.NextDouble() < late; int focusHour = r.NextDouble() < .5 ? 10 : 15;
                for (int h = 0; h < 24; h++)
                {
                    if (t.AddHours(h) > until) break; double min = Math.Min(58, (off ? rest : work)[h] * mood * R(.65, 1.25)); if (h < 5 && !up) min = 0; else if (h < 3 && ph == "sprint") min = R(20, 50); if (min < 2) continue;
                    double[] v = d.Hours[h]; double sec = min * 60, calm = h == focusHour ? .4 : h == 21 ? .6 : h == 14 || h == 9 ? 1.35 : 1; bool meet = !off && (h == 10 || h == 15) && t.DayOfWeek != DayOfWeek.Friday && r.NextDouble() < .3;
                    v[Day.Active] = sec; v[Day.Idle] = R(60, 500); v[Day.Switches] = (int)(min * calm * R(.45, 1.05)); v[Day.Clicks] = (int)(min * R(5, 12)); v[Day.Wheel] = (int)(min * R(6, 17)); v[Day.Meters] = min * R(.5, 1.3); v[Day.Copies] = r.Next(0, 9); v[Day.Down] = min * R(1, off ? 22 : 8); v[Day.Up] = min * R(.05, 1); v[Day.Battery] = r.NextDouble() < .22 ? sec : 0;
                    v[Day.Sound] = sec * (off || h > 18 ? R(.3, .95) : R(0, .5)); v[Day.Volume] = v[Day.Sound] * R(18, 42); v[Day.LoadSecs] = sec; v[Day.Cpu] = sec * (R(7, 18) + (off && h > 18 ? 16 : 0) + (ph == "sprint" ? 7 : 0)); v[Day.Mem] = sec * R(46, 64); v[Day.Screens] = !off && h > 8 && h < 19 ? sec : 0; v[Day.Usb] = r.NextDouble() < .008 ? 1 : 0; v[Day.Watch] = off && h > 19 ? sec * R(0, .5) : 0;
                    if (meet) { v[Day.Mic] = R(1200, 2900); v[Day.Cam] = r.NextDouble() < .55 ? v[Day.Mic] : 0; } d.Touch(new DateTime(t.Year, t.Month, t.Day, h, r.Next(0, 60), 0));
                    var w = apps.Select(a => a.Weight(h, off, t.Month) * R(.25, 1.2) * (a.Exe == "wemeetapp.exe" ? (meet ? 5 : 0) : 1)).ToArray(); double sum = w.Sum();
                    for (int i = 0; i < apps.Length; i++) { double q = sec * w[i] / sum; if (q < 15) continue; AppUse a = d.App(apps[i].Exe, apps[i].Name, apps[i].Hint); a.Hours[h] = q; a.Opens += Math.Max(1, (int)(v[Day.Switches] * w[i] / sum)); a.Longest = Math.Max(a.Longest, q * R(.25, .7) * (i == 0 && h == focusHour ? 2.6 : 1)); }
                }
                if (d.Apps.Count == 0) continue; d.Unlocks = r.Next(3, 13); days.Add(d);
            }
            // 冲刺周里最长的一次专注
            var peak = days.FirstOrDefault(x => x.Date == year + "-06-10"); if (peak != null) peak.Apps["code.exe"].Longest = 9420; return days;
        }

        // 写出一套完整的演示环境：WinRecap.exe demo --home 文件夹，然后 WinRecap.exe --data 文件夹
        public static void Home(Store s, DateTime now)
        {
            s.Create(); foreach (var d in Days(now)) s.Save(d); var set = new Settings(s.SettingsFile); var v = new List<string> { "onboarded", now.ToString("yyyy-MM-dd"), "demo", "1", "plan.time", "9:00", "scope.meeting", "1", "scope.files", "1" }; v.AddRange(Period.Baseline(now)); set.Set(v.ToArray());
            Ai.Save(s, AiRows(now.Year).Where(u => string.CompareOrdinal(u.Date, now.ToString("yyyy-MM-dd")) <= 0), now); string info; var list = new List<Period>(); foreach (var q in new[] { Period.Of(PeriodKind.quarter, now).Prev(), Period.Of(PeriodKind.month, now).Prev(), Period.Of(PeriodKind.week, now).Prev().Prev(), Period.Of(PeriodKind.week, now).Prev() }) if (q.Start.Year == now.Year) list.Add(q);
            foreach (var p in list) { var at = p.End.AddHours(9); Program.Generate(s, p, at, null, out info); } Program.Generate(s, Period.Of(PeriodKind.year, now), now, null, out info);
        }

        // 截取一个周期
        public static SystemHistory System(Period p)
        {
            var s = System(p.Start.AddDays(3).Year); if (p.Kind == PeriodKind.year) return s;
            Func<string, bool> inside = d => { DateTime t = DateTime.Parse(d); return t >= p.Start && t < p.End; }; double part = (p.End - p.Start).TotalDays / 90;
            foreach (string k in s.Awake.Keys.Where(k => !inside(k)).ToList()) s.Awake.Remove(k);
            foreach (string k in s.Installs.Keys.Where(k => !inside(k)).ToList()) s.Installs.Remove(k);
            s.InstallCount = s.Installs.Values.Sum(); s.Battery = s.Battery.Where(b => b.Start >= p.Start && b.Start < p.End).ToList(); s.Programs.Clear(); s.PowerFrom = s.CrashFrom = p.Start.ToString("yyyy-MM-dd");
            s.Boots = (int)(s.Boots * part); s.Standbys = (int)(s.Standbys * part); s.Updates = (int)(s.Updates * part); s.Crashes = (int)(s.Crashes * part); s.Hangs = (int)(s.Hangs * part); s.DirtyStops = 0; s.Downloads = (int)(s.Downloads * part / 3); s.DownloadGb *= part / 3; s.Screenshots = (int)(s.Screenshots * part / 3);
            foreach (string k in s.FileTypes.Keys.ToList()) s.FileTypes[k] = (int)(s.FileTypes[k] * part / 3); foreach (string k in s.CrashBy.Keys.ToList()) s.CrashBy[k] = Math.Max(1, (int)(s.CrashBy[k] * part));
            return s;
        }

        public static SystemHistory System(int year)
        {
            var r = new Random(3);
            var s = new SystemHistory { Os = "Windows 11 25H2", Cpu = "示例处理器 8 核", RamGb = 32, InstallDate = year + "-01-05", Boots = 58, Standbys = 1240, DirtyStops = 3, Updates = 214, Crashes = 47, Hangs = 9, PowerFrom = year + "-10-20", CrashFrom = year + "-11-02", InstallCount = 63, Downloads = 418, DownloadGb = 73.4, Screenshots = 236 };
            for (int i = 0; i < 12; i++) s.Installs[new DateTime(year, i + 1, 6 + i).ToString("yyyy-MM-dd")] = new[] { 17, 4, 6, 3, 8, 2, 5, 4, 3, 6, 2, 3 }[i];
            s.FileTypes["文档"] = 142; s.FileTypes["图片"] = 97; s.FileTypes["压缩包"] = 71; s.FileTypes["安装包"] = 58; s.FileTypes["音视频"] = 31; s.FileTypes["其他"] = 19;
            double full = 72800;
            for (var t = new DateTime(year, 1, 5); t.Year == year; t = t.AddDays(7)) { full -= r.Next(0, 210); s.Battery.Add(new BatteryPeriod { Start = t, End = t.AddDays(7), Full = full, Design = 73000, ActiveMin = 7 * (380 + r.Next(0, 240)), OnBatteryMin = 7 * r.Next(40, 160) }); }
            for (var t = new DateTime(year, 10, 20); t.Year == year; t = t.AddDays(1)) s.Awake[t.ToString("yyyy-MM-dd")] = Enumerable.Range(0, 24).Select(h => h < 8 && h > 0 ? 0.0 : (double)r.Next(5, 60)).ToArray();
            s.CrashBy["星海旅人.exe"] = 18; s.CrashBy["renderer.exe"] = 13; s.CrashBy["example-sync.exe"] = 9; s.CrashBy["updater.exe"] = 7;
            string[] n = { "Visual Studio Code", "Google Chrome", "微信", "Windows Terminal", "星海旅人", "Figma", "Obsidian" }, c = { "开发", "浏览", "沟通", "开发", "游戏", "创作", "办公" };
            for (int i = 0; i < n.Length; i++) s.Programs.Add(new ProgramUse { Name = n[i], Cat = c[i], Runs = 900 - i * 90 + r.Next(80), Minutes = 41000 / (i + 1.3) });
            return s;
        }
    }
}
