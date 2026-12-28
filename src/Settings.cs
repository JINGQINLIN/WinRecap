using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace WinRecap
{
    class Scope
    {
        public string Key, Glyph; public string[] Name, About; public bool Default; // 中文、英文
        public string Title { get { return Lang.T(Name[0], Name[1]); } }
        public string Detail { get { return Lang.T(About[0], About[1]); } }
        public static readonly Scope[] All = {
            new Scope { Key = "apps", Glyph = "\uE71D", Name = new[] { "程序使用时长", "Program usage time" }, About = new[] { "前台程序的名称和时长", "Names and time of foreground programs" }, Default = true },
            new Scope { Key = "ai", Glyph = "\uE99A", Name = new[] { "AI 用量", "AI usage" }, About = new[] { "从 AI 工具的本地记录里读取轮次和 Token 数量，跳过对话内容", "Turns and token counts from the local records of AI tools, skipping the conversations" }, Default = true },
            new Scope { Key = "input", Glyph = "\uE962", Name = new[] { "鼠标与复制次数", "Mouse and copy counts" }, About = new[] { "点击、滚动、移动距离和复制的次数，不含复制内容", "Clicks, scrolls, distance and number of copies, never what was copied" }, Default = true },
            new Scope { Key = "sound", Glyph = "\uE767", Name = new[] { "声音时长", "Time with sound" }, About = new[] { "扬声器有声音的时长和平均音量，不录音", "How long the speakers were playing and the average volume. Nothing is recorded" }, Default = true },
            new Scope { Key = "network", Glyph = "\uE774", Name = new[] { "网络流量总量", "Network traffic" }, About = new[] { "下载和上传的总量，不含访问对象", "Total downloaded and uploaded, not where it went" }, Default = true },
            new Scope { Key = "load", Glyph = "\uE9D9", Name = new[] { "处理器与内存", "CPU and memory" }, About = new[] { "平均占用", "Average load" }, Default = true },
            new Scope { Key = "device", Glyph = "\uE7F4", Name = new[] { "电源、屏幕与外设", "Power, displays and devices" }, About = new[] { "电池供电、外接屏、U 盘和解锁次数", "Battery time, external displays, USB drives and unlocks" }, Default = true },
            new Scope { Key = "history", Glyph = "\uE81C", Name = new[] { "系统日志", "Windows event log" }, About = new[] { "生成报告时读取电池报告、开关机、崩溃和软件安装记录", "Battery report, startups, crashes and installs, read when a report is made" }, Default = true },
            new Scope { Key = "meeting", Glyph = "\uE720", Name = new[] { "麦克风与摄像头时长", "Microphone and camera time" }, About = new[] { "被占用的时长，不含声音和画面", "How long they were in use, never sound or picture" }, Default = false },
            new Scope { Key = "files", Glyph = "\uE896", Name = new[] { "下载与截图数量", "Downloads and screenshots" }, About = new[] { "文件数量和类型，不含文件名", "Number and type of files, never file names" }, Default = false } };
    }

    // 纯文本设置。界面和采集器是两个进程，写入时先重新读取再合并。
    class Settings
    {
        readonly string file; Dictionary<string, string> v = new Dictionary<string, string>();
        public DateTime Stamp;
        public Settings(string path) { file = path; Load(); }

        public void Load()
        {
            var n = new Dictionary<string, string>();
            if (File.Exists(file))
            {
                Stamp = File.GetLastWriteTimeUtc(file);
                foreach (string l in File.ReadAllLines(file, Encoding.UTF8)) { int i = l.IndexOf('='); if (i > 0 && l[0] != '#') n[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim(); }
            }
            v = n;
        }
        public bool Changed() { return File.Exists(file) && File.GetLastWriteTimeUtc(file) != Stamp; }
        public string Get(string k, string d) { string s; return v.TryGetValue(k, out s) ? s : d; }
        public List<string> Keys { get { return v.Keys.ToList(); } }
        public bool On(string k, bool d) { return Get(k, d ? "1" : "0") == "1"; }
        public bool Scope(string key) { var s = WinRecap.Scope.All.First(x => x.Key == key); return On("scope." + key, s.Default); }
        public bool Plan(PeriodKind k) { return On("plan." + k, true); }
        public TimeSpan Time { get { TimeSpan t; return ParseTime(Get("plan.time", "9:00"), out t) ? t : TimeSpan.FromHours(9); } }
        public static bool ParseTime(string s, out TimeSpan t)
        {
            DateTime d; bool ok = DateTime.TryParseExact((s ?? "").Trim().Replace('：', ':'), new[] { "H:mm", "HH:mm", "%H", "HH", "Hmm", "HHmm" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out d); t = d.TimeOfDay; return ok;
        }

        public void Set(params string[] pairs)
        {
            using (var m = new Mutex(false, @"Local\WinRecap-settings-" + Program.Id(file)))
            {
                try { m.WaitOne(3000); } catch (AbandonedMutexException) { }
                try
                {
                    Load(); for (int i = 0; i < pairs.Length; i += 2) v[pairs[i]] = pairs[i + 1].Replace('\n', ' ').Replace('\r', ' ');
                    string tmp = file + ".tmp"; Store.WriteThrough(tmp, string.Concat(v.OrderBy(x => x.Key).Select(x => x.Key + "=" + x.Value + "\r\n")));
                    Store.Swap(tmp, file);
                    Stamp = File.GetLastWriteTimeUtc(file);
                }
                finally { try { m.ReleaseMutex(); } catch (ApplicationException) { } }
            }
        }
    }

    enum PeriodKind { week, month, quarter, year }

    class Period
    {
        public PeriodKind Kind; public DateTime Start, End; // End 不含当天
        public static string NameOf(PeriodKind k) { return new[] { Lang.T("周报", "Weekly report"), Lang.T("月报", "Monthly report"), Lang.T("季报", "Quarterly report"), Lang.T("年报", "Yearly report") }[(int)k]; }
        public string Name { get { return NameOf(Kind); } }

        public static Period Of(PeriodKind k, DateTime t)
        {
            t = t.Date; DateTime a = k == PeriodKind.week ? t.AddDays(-(((int)t.DayOfWeek + 6) % 7)) : k == PeriodKind.month ? new DateTime(t.Year, t.Month, 1) : k == PeriodKind.quarter ? new DateTime(t.Year, (t.Month - 1) / 3 * 3 + 1, 1) : new DateTime(t.Year, 1, 1);
            return new Period { Kind = k, Start = a, End = k == PeriodKind.week ? a.AddDays(7) : k == PeriodKind.month ? a.AddMonths(1) : k == PeriodKind.quarter ? a.AddMonths(3) : a.AddYears(1) };
        }
        public Period Prev() { return Of(Kind, Start.AddDays(-1)); }
        int WeekYear { get { return Start.AddDays(3).Year; } }
        int Week { get { return (Start.AddDays(3).DayOfYear - 1) / 7 + 1; } } // ISO 8601：周一开始，周四所在年份
        public string Key
        {
            get
            {
                switch (Kind)
                {
                    case PeriodKind.week: return WeekYear + "-W" + Week.ToString("00");
                    case PeriodKind.month: return Start.ToString("yyyy-MM", CultureInfo.InvariantCulture);
                    case PeriodKind.quarter: return Start.Year + "-Q" + ((Start.Month + 2) / 3);
                    default: return Start.Year.ToString();
                }
            }
        }
        public string Title
        {
            get
            {
                switch (Kind)
                {
                    case PeriodKind.week: return Lang.T(WeekYear + " 年第 " + Week + " 周", "Week " + Week + ", " + WeekYear);
                    case PeriodKind.month: return Lang.T(Start.Year + " 年 " + Start.Month + " 月", Start.ToString("MMMM yyyy", CultureInfo.InvariantCulture));
                    case PeriodKind.quarter: return Lang.T(Start.Year + " 年第" + "一二三四"[(Start.Month - 1) / 3] + "季度", "Q" + (Start.Month + 2) / 3 + " " + Start.Year);
                    default: return Lang.T(Start.Year + " 年", Start.Year.ToString());
                }
            }
        }
        public string PrevName { get { return new[] { Lang.T("上周", "the previous week"), Lang.T("上月", "the previous month"), Lang.T("上季度", "the previous quarter"), Lang.T("去年", "the previous year") }[(int)Kind]; } }

        // 由编号还原周期，例如 2026-W51；不认识的返回 null
        public static Period FromKey(string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(key, @"^(20\d\d)(-W(\d\d)|-Q([1-4])|-(\d\d))?$"); if (!m.Success) return null; int y = int.Parse(m.Groups[1].Value); Func<int, int> n = i => int.Parse(m.Groups[i].Value);
            Period p = m.Groups[3].Success ? n(3) < 1 || n(3) > 53 ? null : Of(PeriodKind.week, new DateTime(y, 1, 4).AddDays(7 * (n(3) - 1))) : m.Groups[4].Success ? Of(PeriodKind.quarter, new DateTime(y, n(4) * 3, 1)) : m.Groups[5].Success ? n(5) < 1 || n(5) > 12 ? null : Of(PeriodKind.month, new DateTime(y, n(5), 1)) : Of(PeriodKind.year, new DateTime(y, 1, 1));
            return p;
        }

        // 到时间且还没生成过的报告。错过多期时只补最近一期。
        public static List<Period> Due(Settings s, DateTime now)
        {
            var r = new List<Period>();
            foreach (PeriodKind k in Enum.GetValues(typeof(PeriodKind)))
            {
                Period p = Of(k, now).Prev();
                if (s.Plan(k) && s.Get("done." + k, "") != p.Key && now >= p.End + s.Time) r.Add(p);
            }
            return r;
        }
        // 刚启用时，把之前的周期视为已处理，避免一开机就补一堆空报告
        public static string[] Baseline(DateTime now)
        {
            return Enum.GetValues(typeof(PeriodKind)).Cast<PeriodKind>().SelectMany(k => new[] { "done." + k, Of(k, now).Prev().Key }).ToArray();
        }
    }
}
