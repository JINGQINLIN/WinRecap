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
            Func<DateTime, string> phase = t => t.Month == 2 && t.Day >= 14 && t.Day <= 23 ? "holiday" : t.Month == 10 && t.Day <= 7 ? "holiday" : t.Month == 7 && t.Day >= 11 && t.Day <= 19 ? "away" : t.Month == 6 && t.Day <= 18 ? "sprint" : t.Month >= 3 && t.Month <= 6 ? "build" : t.Month >= 8 && t.Month <= 10 ? "design" : t.Month == 12 ? "wrap" : "normal"; string ph = ""; int trash = 30;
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
                if (d.Apps.Count == 0) continue; d.Unlocks = r.Next(3, 13); days.Add(d); var q2 = new Random(t.DayOfYear * 7 + year); var order = d.Apps.OrderByDescending(a => a.Value.Hours.Sum()).Select(a => a.Key).ToList();
                for (int i = 0; i < Math.Min(6, order.Count); i++) for (int j = i + 1; j < Math.Min(6, order.Count); j++) { int n = q2.Next(2, 34) / (i + j); if (n > 0) d.Pairs[string.CompareOrdinal(order[i], order[j]) < 0 ? order[i] + "\t" + order[j] : order[j] + "\t" + order[i]] = n; }
                d.FirstApp = q2.NextDouble() < .58 ? "weixin.exe" : order[q2.Next(Math.Min(3, order.Count))]; d.LastApp = q2.NextDouble() < .44 ? "bilibili.exe" : order[q2.Next(Math.Min(3, order.Count))];
                for (int h = 0; h < 24; h++) { double act = d.Hours[h][Day.Active]; if (act <= 0) continue; d.Hourly("windows.max")[h] = q2.Next(5, 24) + (ph == "sprint" ? 9 : 0); }
                foreach (string k in order.Take(8)) { d.LoadOf(k)[0] = d.Apps[k].Hours.Sum() * (.1 + q2.NextDouble() * .5); if (k == "cloudmusic.exe" || k == "bilibili.exe" || k == "wemeetapp.exe" || k == "steam_game.exe") d.LoadOf(k)[1] = d.Apps[k].Hours.Sum() * (k == "cloudmusic.exe" ? 9 : .9); } d.LoadOf("example-sync.exe")[0] = 900 + q2.Next(1500); foreach (string k in order.Take(5)) if (q2.NextDouble() < .6) d.StuckOf(k)[0] = q2.Next(2, 40); if (q2.NextDouble() < .12) { var z = d.StuckOf(new[] { "wemeetapp.exe", "jianyingpro.exe", "powerpnt.exe" }[q2.Next(3)]); z[1] = q2.Next(6, 70); z[2] = q2.Next(1, 3); }
                foreach (string k in order.Take(9)) { double[] life = d.LifeOf(k); double[] mix = k == "explorer.exe" ? new[] { 9, 12, 5, 1.2, .2, 0, 0 } : k == "code.exe" ? new[] { .3, .5, 1, 1.2, 1, .5, .06 } : k == "msedge.exe" ? new[] { 3, 4, 4, 2, .8, .2, .02 } : new[] { .8, 1, 1.4, .9, .5, .12, .01 }; for (int i = 0; i < 7; i++) life[i] = Math.Floor(mix[i] * 2 * q2.NextDouble()) + (q2.NextDouble() < mix[i] % 1 ? 1 : 0); life[7] = k == "code.exe" && t.DayOfYear % 90 == 80 ? 86400 * 11.4 : 3600 * (1 + q2.NextDouble() * 30); }
                foreach (var z in new[] { new object[] { "code.exe", "5,2,26,20", "8,3,24,19", .5 }, new object[] { "msedge.exe", "24,1,23,23", "20,2,26,22", .45 }, new object[] { "weixin.exe", "1,11,15,13", "2,12,14,12", .1 }, new object[] { "windowsterminal.exe", "4,18,24,8", "6,17,22,9", .1 }, new object[] { "cloudmusic.exe", "33,18,14,8", "32,17,14,9", .05 }, new object[] { "obsidian.exe", "0,0,16,12", "1,1,15,12", .1 } }) if (d.Apps.ContainsKey((string)z[0])) { var land = d.LandOf((string)z[0], true); double use = d.Apps[(string)z[0]].Hours.Sum(); land.Full = Math.Round(use * (double)z[3]); land.Spots[(string)z[1]] = Math.Round(use * .3); land.Spots[(string)z[2]] = Math.Round(use * .2); }
                double busy = d.Hours.Sum(h => h[Day.Active]); for (int i = 0; i < 14; i++) { var c = d.CoreOf(i); c.Class = i < 6 ? 1 : 0; c.Threads = i < 6 ? 2 : 1; c.Total = busy * c.Threads; c.Busy = c.Total * new[] { .21, .13, .17, .11, .26, .09, .07, .062, .055, .058, .03, .024, .011, .006 }[i] * (.7 + q2.NextDouble() * .6); }
                double charge = 80; for (int h = 0; h < 24; h++) { if (d.Hours[h][Day.Active] <= 0) continue; bool away = d.Hours[h][Day.Battery] > 0; double was = charge; charge = away ? Math.Max(18, charge - 9 - q2.NextDouble() * 9) : Math.Min(80, charge + 34); d.Hourly("power.high.max")[h] = Math.Round(Math.Max(was, charge)); d.Hourly("power.used.max")[h] = 100 - Math.Round(Math.Min(was, charge)); if (away && was >= 79) d.Hourly("power.unplug")[h] = 1; if (!away && was < 79) d.Hourly("power.plug")[h] = 1; } d.Hourly("power.cap.max")[12] = 80;
                trash += q2.Next(0, 14); bool emptied = trash > 260 || t.Month == 9 && t.Day == 13; int hour = Array.FindIndex(d.Hours, h => h[Day.Active] > 0); d.Hourly("bin.seen.max")[hour] = 1; d.Hourly("bin.items.max")[hour] = trash; d.Hourly("bin.mb.max")[hour] = trash * 21; if (emptied) { d.Hourly("bin.empty")[hour] = 1; d.Hourly("bin.out")[hour] = trash * 21; trash = 0; }
            }
            // 冲刺周里最长的一次专注
            var peak = days.FirstOrDefault(x => x.Date == year + "-06-10"); if (peak != null) peak.Apps["code.exe"].Longest = 9420; return days;
        }

        // 磁盘：平时慢慢变满，六月装了大东西，九月大扫除
        public static List<DiskDay> Disk(int year)
        {
            var r = new Random(8); var l = new List<DiskDay>(); double c = 238, d = 610, dl = 24, desk = 9, app = 61, prog = 48, vid = 120, docs = 18;
            for (var t = new DateTime(year, 1, 1); t.Year == year; t = t.AddDays(1))
            {
                double g = r.NextDouble() * .9, h = r.NextDouble() * .5; c += g + h - .42; dl += g * .6; app += h * .5; docs += .02; if (t.Month == 6 && t.Day == 6) { c += 46; prog += 46; } if (t.Month == 9 && t.Day == 13) { c -= 118; dl -= 74; app -= 31; prog -= 13; } if (r.NextDouble() < .06) { double v = r.Next(4, 22); d += v; vid += v; } if (t.Month == 11 && t.Day == 21) { d -= 160; vid -= 160; } if (r.NextDouble() < .03) { double v = Math.Min(dl * .5, r.Next(3, 14)); c -= v; dl -= v; }
                var x = new DiskDay { Date = t.ToString("yyyy-MM-dd") }; x.Volumes["C:"] = new[] { 512e9, (512 - Math.Min(500, c)) * 1e9 }; x.Volumes["D:"] = new[] { 1000e9, (1000 - Math.Min(980, d)) * 1e9 }; foreach (var f in new Dictionary<string, double> { { "downloads", dl }, { "desktop", desk }, { "appdata", app }, { "programs", prog }, { "videos", vid }, { "documents", docs } }) x.Folders[f.Key] = Math.Max(1, f.Value) * 1e9; l.Add(x);
            }
            return l;
        }
        // 文件的年份：越近的年份越多，中间有一年拍了很多照片
        public static Strata Rock(int year)
        {
            var r = new Random(6); var s = new Strata { Date = year + "-12-30" }; var kind = new Dictionary<string, double> { { "documents", 1.2 }, { "pictures", 7 }, { "videos", 16 }, { "downloads", 9 }, { "desktop", 3 }, { "music", 1.4 } }; for (int y = year - 14; y <= year; y++) foreach (var k in kind) { double age = year - y, g = k.Value * Math.Exp(-age / 4.5) * (.5 + r.NextDouble()) * (y == year - 8 && k.Key == "pictures" ? 9 : y == year - 11 ? .1 : 1); if (age > 9 && k.Key == "videos" || g < .01) continue; s.Rows[k.Key + "\t" + y] = new[] { g * 1e9, Math.Ceiling(g * (k.Key == "documents" ? 300 : k.Key == "pictures" ? 210 : k.Key == "videos" ? 4 : 28)) }; } return s;
        }
        public static List<Plus> PlusDays(List<Day> days)
        {
            var r = new Random(4); const string freq = "EEEETTTAAAOOOIIINNNSSSHHRRDDLLUUCMFYWGPBVKXQJZ"; var l = new List<Plus>(); Func<double> gauss = () => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
            double[][] spots = { new[] { .5, .45, .17, .16 }, new[] { .16, .5, .05, .24 }, new[] { .5, .965, .18, .012 }, new[] { .955, .04, .03, .02 }, new[] { .4, .06, .2, .02 }, new[] { .985, .5, .006, .24 }, new[] { .72, .62, .08, .12 } };
            foreach (var d in days)
            {
                var p = new Plus(d.Date); double min = d.Hours.Sum(h => h[Day.Active]) / 60; int n = (int)(min * (14 + r.NextDouble() * 10)); for (int i = 0; i < n; i++) p.Key(freq[r.Next(freq.Length)].ToString()); foreach (var k in new Dictionary<string, double> { { "Space", .16 }, { "Backspace", .09 }, { "Enter", .05 }, { "Shift", .04 }, { "Ctrl", .05 }, { "Tab", .015 }, { "Alt", .012 }, { "Esc", .008 }, { ",", .02 }, { ".", .02 }, { "Left", .01 }, { "Down", .02 }, { "Up", .014 }, { "Right", .01 }, { "1", .012 }, { "2", .01 }, { "0", .009 }, { "3", .007 }, { "-", .008 }, { ";", .006 }, { "/", .006 }, { "Ctrl+S", .008 }, { "Ctrl+C", .007 }, { "Ctrl+V", .009 }, { "Ctrl+Z", .006 }, { "Alt+Tab", .009 }, { "Win", .003 }, { "Delete", .004 }, { "Caps", .002 }, { "F5", .002 } }) p.Keys[k.Key] = (int)(n * k.Value * (.7 + r.NextDouble() * .6));
                int px = 64, py = 36; for (int i = 0; i < min / 2.2; i++) { var s = spots[r.Next(10) < 5 ? 0 : r.Next(spots.Length)]; int x = Math.Max(0, Math.Min(Plus.W - 1, (int)((s[0] + gauss() * s[2]) * Plus.W))), y = Math.Max(0, Math.Min(Plus.H - 1, (int)((s[1] + gauss() * s[3]) * Plus.H))), m = Math.Max(1, Math.Max(Math.Abs(x - px), Math.Abs(y - py))); double bend = gauss() * m * .12; for (int q = 1; q <= m; q++) { double u = (double)q / m, off = Math.Sin(u * Math.PI) * bend; int cx = Math.Max(0, Math.Min(Plus.W - 1, (int)(px + (x - px) * u + off * .5))), cy = Math.Max(0, Math.Min(Plus.H - 1, (int)(py + (y - py) * u - off))); p.Trail[cy * Plus.W + cx]++; } p.Clicks[y * Plus.W + x]++; px = x; py = y; }
                if (r.NextDouble() < .3) p.Rage[new[] { "msedge.exe", "wemeetapp.exe", "explorer.exe", "figma.exe" }[r.Next(4)]] = r.Next(1, 4); l.Add(p);
            }
            return l;
        }

        // 写出一套完整的演示环境：WinRecap.exe demo --home 文件夹，然后 WinRecap.exe --data 文件夹
        public static void Home(Store s, DateTime now)
        {
            bool early = now.Month <= 3; int first = early ? now.Year - 1 : now.Year; string today = now.ToString("yyyy-MM-dd"); // 年初时带上去年，不然几乎是空的
            s.Create(); var made = (early ? Days(first) : new List<Day>()).Concat(Days(now)).ToList(); foreach (var d in made) s.Save(d); foreach (var x in PlusDays(made)) s.SavePlus(x); DiskLog.Save(s, Enumerable.Range(first, now.Year - first + 1).SelectMany(y => Disk(y)).Where(d => string.CompareOrdinal(d.Date, today) <= 0)); Rock(first).Save(s); var set = new Settings(s.SettingsFile); var v = new List<string> { "onboarded", now.ToString("yyyy-MM-dd"), "demo", "1", "plan.time", "9:00", "scope.meeting", "1", "scope.files", "1", "plus", "1" }; v.AddRange(Period.Baseline(now)); set.Set(v.ToArray());
            Ai.Save(s, Enumerable.Range(first, now.Year - first + 1).SelectMany(AiRows).Where(u => string.CompareOrdinal(u.Date, today) <= 0), now); string info; var list = new List<Period>(); foreach (var q in new[] { Period.Of(PeriodKind.quarter, now).Prev(), Period.Of(PeriodKind.month, now).Prev(), Period.Of(PeriodKind.week, now).Prev().Prev(), Period.Of(PeriodKind.week, now).Prev() }) if (q.Start.Year >= first) list.Add(q);
            foreach (var p in list) { var at = p.End.AddHours(9); Program.Generate(s, p, at, null, out info); } Program.Generate(s, Period.Of(PeriodKind.year, new DateTime(first, 1, 1)), now, null, out info);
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
            for (var t = new DateTime(year, 1, 5); t.Year == year; t = t.AddDays(7)) { full -= r.Next(0, 210); s.Battery.Add(new BatteryPeriod { Start = t, End = t.AddDays(7), Full = full, Design = 73000, ActiveMin = 7 * (380 + r.Next(0, 240)), OnBatteryMin = 7 * r.Next(40, 160) }); var b = s.Battery.Last(); double away = t.Month == 7 ? 2.6 : t.Month < 3 ? .5 : 1; b.OnBatteryMin *= away; b.Energy = b.OnBatteryMin * 155; b.Standby = r.Next(900, 5200); b.StandbyMin = r.Next(200, 2000); b.FullMin = 400 - t.DayOfYear * .08; if (t.Month == 9 && t.Day < 29 || t.Month == 10 && t.Day < 20) b.Full = Math.Round(full * .8); } s.ChargeCap = 80;
            for (var t = new DateTime(year, 10, 20); t.Year == year; t = t.AddDays(1)) s.Awake[t.ToString("yyyy-MM-dd")] = Enumerable.Range(0, 24).Select(h => h < 8 && h > 0 ? 0.0 : (double)r.Next(5, 60)).ToArray();
            s.CrashBy["星海旅人.exe"] = 18; s.CrashBy["renderer.exe"] = 13; s.CrashBy["example-sync.exe"] = 9; s.CrashBy["updater.exe"] = 7;
            string[] n = { "Visual Studio Code", "Google Chrome", "微信", "Windows Terminal", "星海旅人", "Figma", "Obsidian" }, c = { "开发", "浏览", "沟通", "开发", "游戏", "创作", "办公" };
            for (int i = 0; i < n.Length; i++) s.Programs.Add(new ProgramUse { Name = n[i], Cat = c[i], Runs = 900 - i * 90 + r.Next(80), Minutes = 41000 / (i + 1.3) });
            return s;
        }
    }
}
