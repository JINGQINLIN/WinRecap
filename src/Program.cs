using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("WinRecap")]
[assembly: AssemblyProduct("WinRecap")]
[assembly: AssemblyDescription("WinRecap")]
[assembly: AssemblyVersion("0.7.0.0")]

namespace WinRecap
{
    static class Program
    {
        static void Say(string s)
        {
            s = s.Replace("\n", Environment.NewLine) + Environment.NewLine; if (Native.ConsoleWrite(s)) return;
            byte[] b = new UTF8Encoding(false).GetBytes(s); // 重定向到文件或管道
            using (Stream o = Console.OpenStandardOutput()) { o.Write(b, 0, b.Length); o.Flush(); }
        }
        static string Option(string[] a, string name) { int i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
        public static string Id(string path)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToLowerInvariant())), 0, 8);
        }

        public static string DefaultRoot { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "WinRecap"); } }

        [STAThread]
        static int Main(string[] args)
        {
            Native.SetProcessDPIAware();
            var store = new Store(Option(args, "--data") ?? Environment.GetEnvironmentVariable("WINRECAP_HOME") ?? DefaultRoot);
            Lang.Load(new Settings(store.SettingsFile)); if (Option(args, "--lang") != null) Lang.Only(Option(args, "--lang"));
            string cmd = args.Length > 0 && !args[0].StartsWith("--") ? args[0] : "";
            bool windowed = cmd == "" || cmd == "view" || cmd == "ui" || cmd == "update" || cmd == "apply" || cmd == "uninstall" && !args.Contains("--silent") || args.Contains("--open");
            try
            {
                if (cmd == "check") { if (!new Settings(store.SettingsFile).On("demo", false)) Updater.Check(store); return 0; }
                if (cmd == "update") { Updater.Launch(Updater.Download(Updater.Check(store)), store, args.Contains("--show")); return 0; }
                if (cmd == "apply" && Option(args, "--to") != null) { Updater.Apply(store, Path.GetFullPath(Option(args, "--to")), args.Contains("--show")); return 0; }
                int format; if (cmd != "uninstall" && cmd != "help" && int.TryParse(new Settings(store.SettingsFile).Get("format", ""), out format) && format > Day.Format) { windowed = true; throw new InvalidOperationException(Lang.T("这些记录由更新版本的 WinRecap 保存，请先更新程序。", "These records were saved by a newer version of WinRecap. Update the program first.")); }
                if (args.Contains("--tray")) return Tray(store);
                if (cmd == "" || cmd == "ui") return Ui.Run(store, cmd == "ui" && args.Length > 1 && !args[1].StartsWith("--") ? args[1] : "overview", cmd == "");
                if (cmd == "toast" && args.Length > 1) return Ui.RunToast(store, args[1].Split(','));
                if (cmd == "view" && args.Length > 1) return Ui.RunView(store, args[1], args.Contains("--play"));
                if (cmd == "uninstall")
                {
                    if (Installer.Relaunch(args)) return 0;
                    if (args.Contains("--silent")) { Installer.Uninstall(store, args.Contains("--purge")); return 0; }
                    Ui.Setup(store); Ui.App.Run(Ui.UninstallWindow()); return 0;
                }
                Native.AttachConsole(-1);
                if (cmd == "report") return MakeReport(store, args);
                if (cmd == "ai")
                {
                    store.Create(); if (!new Settings(store.SettingsFile).Scope("ai")) return 0; var failed = new List<string>(); var rows = Ai.Scan(store, AiSource.Local(), failed);
                    Say(Ai.Detect(store, AiSource.Local()).Count(t => t.Found.Count > 0) + Lang.T(" 个 AI 工具，", " AI tools, ") + rows.Sum(r => r.Rounds) + Lang.T(" 轮对话，", " turns, ") + Ai.Big(rows.Sum(r => r.Total)) + Lang.T(" Token", " tokens") + (failed.Count > 0 ? Lang.T("\n未能读取：", "\nCould not read: ") + string.Join(Lang.Sep, failed) : "")); return 0;
                }
                if (cmd == "keep") { store.Create(); if (new Settings(store.SettingsFile).Scope("history") && !new Settings(store.SettingsFile).On("demo", false)) SysLog.Run(store, DateTime.Now); return 0; }
                if (cmd == "disk") { store.Create(); if (new Settings(store.SettingsFile).Scope("disk") && !new Settings(store.SettingsFile).On("demo", false)) DiskLog.Scan(store, DateTime.Now); return 0; }
                if (cmd == "demo" && Option(args, "--home") != null)
                {
                    string home = Path.GetFullPath(Option(args, "--home")); if (Directory.Exists(home) && Directory.EnumerateFileSystemEntries(home).Any()) { Say(Lang.T("文件夹不是空的，请换一个：", "The folder is not empty, choose another: ") + home); return 2; } // 避免覆盖真实记录
                    Demo.Home(new Store(home), DateTime.Now); Say(Lang.T("演示数据已写入：", "Sample data written to: ") + home + Lang.T("\n打开：", "\nOpen it with: ") + "WinRecap.exe --data \"" + home + "\""); return 0;
                }
                if (cmd == "demo") return MakeDemo(Option(args, "--out") ?? "demo");
                Say(Lang.T("用法：\n  WinRecap.exe                     打开主窗口，首次运行进入引导\n  WinRecap.exe --tray              只启动后台采集\n  WinRecap.exe report [--period week|month|quarter|year] [--date 2026-12-26] [--out 文件夹] [--open]\n  WinRecap.exe ai                  更新 AI 用量\n  WinRecap.exe demo [--out 文件夹]    用示例数据生成四种报告\n  WinRecap.exe demo --home 文件夹   生成一套可以直接打开的示例数据\n  WinRecap.exe view 报告文件         在应用窗口里打开报告\n  WinRecap.exe update              更新到最新版本\n  WinRecap.exe uninstall           卸载\n  通用选项：--data 文件夹             数据位置，默认 用户目录\\WinRecap\n            --lang zh|en              这次使用的语言",
                    "Usage:\n  WinRecap.exe                     Open the main window\n  WinRecap.exe --tray              Start recording in the background\n  WinRecap.exe report [--period week|month|quarter|year] [--date 2026-12-26] [--out folder] [--open]\n  WinRecap.exe ai                  Update AI usage\n  WinRecap.exe demo [--out folder]    Write four reports from sample data\n  WinRecap.exe demo --home folder  Write a set of sample data you can open\n  WinRecap.exe view report         Open a report in the app\n  WinRecap.exe update              Update to the latest version\n  WinRecap.exe uninstall           Uninstall\n  Options: --data folder           Data location, WinRecap in your user folder by default\n           --lang zh|en            Language for this run"));
                return cmd == "help" ? 0 : 2;
            }
            catch (Exception e)
            {
                if (windowed) Ui.Fail(store, e.Message); else Say(Lang.T("出错了：", "Something went wrong: ") + e.Message);
                return 1;
            }
        }

        static int Tray(Store store)
        {
            store.Create(); if (new Settings(store.SettingsFile).Get("onboarded", "") == "" || new Settings(store.SettingsFile).On("demo", false)) return 0; // 没有同意过，或是演示数据，都不采集
            bool first;
            using (var mutex = new Mutex(true, @"Local\WinRecap-" + Id(store.Root), out first)) using (var quit = Installer.QuitSignal(store))
            {
                if (!first) return 0;
                quit.Reset(); var set = new Settings(store.SettingsFile); if (set.Get("format", "") != Day.Format.ToString()) set.Set("format", Day.Format.ToString()); Application.EnableVisualStyles();
                using (new Collector(store, quit)) Application.Run();
                mutex.ReleaseMutex(); return 0;
            }
        }

        static int MakeReport(Store store, string[] args)
        {
            PeriodKind kind; DateTime date, now = DateTime.Now;
            if (!Enum.TryParse(Option(args, "--period") ?? "year", out kind) || !Enum.IsDefined(typeof(PeriodKind), kind)) { Say(Lang.T("周期只能是 week、month、quarter 或 year", "The period must be week, month, quarter or year")); return 2; }
            if (Option(args, "--date") == null) date = now; else if (!DateTime.TryParse(Option(args, "--date"), out date) || date.Year < 2000 || date > now) { Say(Lang.T("日期不正确", "The date is not valid")); return 2; }
            string text; var e = Generate(store, Period.Of(kind, date), now, Option(args, "--out"), out text);
            if (e == null) { Say(Lang.T("这段时间没有数据", "No data for this period")); return 3; }
            Say(text + Lang.T("\n报告已生成：", "\nReport written to: ") + e.File); if (args.Contains("--open")) Process.Start(new ProcessStartInfo(Installer.Self, "view \"" + e.File + "\" --data \"" + store.Root + "\"") { UseShellExecute = false });
            return 0;
        }

        public static ReportEntry Generate(Store store, Period p, DateTime now, string dir, out string info)
        {
            AiReport ai = null;
            var set = new Settings(store.SettingsFile); var hidden = store.Hidden(); var custom = store.Categories(); Period q = p.Prev();
            List<Day> days = store.LoadRange(p.Start, p.End), prev = store.LoadRange(q.Start, now < p.End ? q.Start.AddDays((now.Date - p.Start).TotalDays + 1) : q.End); // 未结束的周期只和同期比
            foreach (var d in days.Concat(prev)) { d.Hide(hidden); d.Tidy(custom); } Report.Tint = Accent.Of(set).Key; days.RemoveAll(d => d.Hours.All(h => h.All(v => v == 0)));
            var sys = set.On("demo", false) ? Demo.System(p) : SystemHistory.Read(p.Start, p.End, set.Scope("history"), set.Scope("files"), hidden, custom);
            if (!set.On("demo", false) && set.Scope("history")) SysLog.Load(store).Fill(sys, p.Start, p.End);
            var plus = store.PlusRange(p.Start, p.End); foreach (var x in plus) x.Hide(hidden);
            info = Lang.T("采集数据 " + days.Count + " 天，系统日志 " + sys.Awake.Count + " 天，电池记录 " + sys.Battery.Count + " 段", "Recorded data: " + days.Count + " days, event log: " + sys.Awake.Count + " days, battery entries: " + sys.Battery.Count) + (sys.Skipped.Count > 0 ? Lang.T("\n未能读取：", "\nCould not read: ") + string.Join(Lang.Sep, sys.Skipped) : "");
            if (set.Scope("ai"))
            {
                store.Create(); var src = AiSource.Local(); var failed = new List<string>(); var rows = Ai.Scan(store, src, failed); if (failed.Count > 0) info += Lang.T("\n未能读取 AI 用量：", "\nCould not read AI usage: ") + string.Join(Lang.Sep, failed);
                Func<DateTime, DateTime, List<AiUse>> cut = (a, b) => rows.Where(r => string.CompareOrdinal(r.Date, a.ToString("yyyy-MM-dd")) >= 0 && string.CompareOrdinal(r.Date, b.ToString("yyyy-MM-dd")) < 0).ToList();
                var cur = cut(p.Start, p.End); ai = new AiReport { Rows = cur, Prev = cut(q.Start, now < p.End ? q.Start.AddDays((now.Date - p.Start).TotalDays + 1) : q.End), Tools = Ai.Summarize(Ai.Detect(store, src), cur, days, hidden) };
            }
            if (days.Count == 0 && sys.Awake.Count == 0 && sys.Battery.Count == 0 && (ai == null || ai.Rows.Count == 0)) return null;
            bool own = dir == null; if (own) { store.Create(); dir = store.ReportDir; }
            var e = new ReportEntry { Key = p.Key, KindName = p.Name, Title = p.Title, File = Path.GetFullPath(Report.Write(dir, p, now, days, prev, sys, ai, custom, DiskLog.Range(store, p.Start, p.End), plus, Strata.Load(store))), Created = now.ToString("yyyy-MM-dd HH:mm"), Headline = Report.Headline(p, days, prev, sys), Partial = now < p.End };
            if (own) { ReportIndex.Add(store, e); ReportIndex.Trim(store, set.KeepMonths, now, e.Key); } return e;
        }

        static int MakeDemo(string dir)
        {
            var all = Demo.Days(2026); var now = new DateTime(2027, 1, 5);
            foreach (var p in new[] { Period.Of(PeriodKind.week, new DateTime(2026, 11, 18)), Period.Of(PeriodKind.month, new DateTime(2026, 11, 1)), Period.Of(PeriodKind.quarter, new DateTime(2026, 11, 1)), Period.Of(PeriodKind.year, new DateTime(2026, 1, 1)) })
            {
                Period q = p.Prev(); Func<Period, List<Day>> take = x => all.Where(d => { DateTime t = DateTime.Parse(d.Date); return t >= x.Start && t < x.End; }).ToList();
                Say(Path.GetFullPath(Report.Write(dir, p, now, take(p), take(q), Demo.System(p), Demo.AiData(p, take(p)), null, Demo.Disk(2026).Where(d => { DateTime t = DateTime.Parse(d.Date); return t >= p.Start && t < p.End; }).ToList(), Demo.PlusDays(take(p)), Demo.Rock(2026))));
            }
            return 0;
        }
    }
}
