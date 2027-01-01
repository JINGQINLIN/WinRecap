using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WinRecap;

static class Tests
{
    static int failed;
    static void Check(string name, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + name); if (!ok) failed++; }

    static int Main(string[] args)
    {
        Lang.Only("zh");
        string root = Path.Combine(Path.GetTempPath(), "winrecap-test-" + Guid.NewGuid().ToString("N"));
        try { Storage(root); } finally { if (Directory.Exists(root)) Clean(root); }
        Recording(); Habits(); Enhanced(); DiskSpace(); Desk(); Keeping();
        Reports(); Languages(); History(); Periods(); AiUsage(); Upgrades(); Updates(); Privacy(args[0]);
        Console.WriteLine(failed == 0 ? "all passed" : failed + " failed"); return failed;
    }

    static void Clean(string dir) { for (int i = 0; ; i++) try { if (Directory.Exists(dir)) Directory.Delete(dir, true); return; } catch (IOException) { if (i == 20) throw; System.Threading.Thread.Sleep(100); } }

    static void Storage(string root)
    {
        var s = new Store(root); s.Create(); var d = new Day("2026-03-01");
        d.Hours[9][Day.Active] = 123.45; d.Hours[9][Day.Clicks] = 7; d.Touch(new DateTime(2026, 3, 1, 9, 5, 0)); d.Touch(new DateTime(2026, 3, 1, 2, 30, 0)); d.Unlocks = 3;
        AppUse a = d.App("a.exe", "名\t称\n<b>", ""); a.Hours[9] = 100; a.Opens = 2; a.Longest = 60; d.App("b.exe", "B", "").Hours[9] = 20;
        s.Save(d); s.Save(d); Day r = s.Load("2026-03-01");
        Check("round trip", r.Hours[9][Day.Active] == 123.45 && r.Hours[9][Day.Clicks] == 7 && r.First == "09:05" && r.Late == "02:30" && r.Unlocks == 3 && r.Apps["a.exe"].Opens == 2);
        var n3 = new Day("2026-03-05"); n3.Pair("b.exe", "a.exe"); n3.Pair("a.exe", "b.exe"); n3.Pair("a.exe", "c.exe"); n3.Hourly("other")[9] = 30; n3.Hourly("windows.max")[9] = 5; n3.Hourly("windows.max")[10] = 8; n3.LoadOf("a.exe")[0] = 50; n3.LoadOf("b.exe")[1] = 40; n3.LoadOf("tiny.exe")[0] = 1; n3.FirstApp = "a.exe"; n3.LastApp = "b.exe";
        var b3 = Day.Parse(n3.Date, (n3.Serialize() + "Z\tfuture\t1\n").Split('\n')); Check("new records round trip", b3.Pairs["a.exe\tb.exe"] == 2 && b3.Sum("other") == 30 && b3.Sum("windows.max") == 8 && b3.Load["a.exe"][0] == 50 && b3.Load["b.exe"][1] == 40 && !b3.Load.ContainsKey("tiny.exe") && b3.FirstApp == "a.exe" && b3.LastApp == "b.exe"); Check("rows from later versions are kept", b3.Serialize().Contains("Z\tfuture\t1"));
        Check("hiding also cleans the new records", b3.Hide(new HashSet<string> { "a.exe" }) && !b3.Serialize().Contains("a.exe") && b3.Load.ContainsKey("b.exe") && b3.LastApp == "b.exe"); Check("version 2 files still load", Day.Parse("2026-01-01", new[] { "# WinRecap v2\t2026-01-01", "H\t9\t" + string.Join("\t", Enumerable.Repeat("1", 20)) }).Hours[9][Day.Active] == 1);
        Check("control characters cannot break the format", r.Apps.Count == 2 && r.Apps["a.exe"].Name == "名 称 <b>");
        for (int i = 0; i < 20 && Directory.GetFiles(s.DataDir).Length > 1; i++) System.Threading.Thread.Sleep(100); Check("no temp file left", Directory.GetFiles(s.DataDir).Length == 1);
        string held = Path.Combine(s.DataDir, "2026-03-01.tsv"); var hold = File.Open(held, FileMode.Open, FileAccess.Read, FileShare.None); var free = new System.Threading.Timer(delegate { hold.Dispose(); }, null, 120, -1); bool saved = true; try { s.Save(d); } catch (IOException) { saved = false; } free.Dispose(); hold.Dispose(); Check("a briefly held file is retried", saved);
        s.PurgeHidden(new HashSet<string> { "a.exe" }); string text = File.ReadAllText(Path.Combine(s.DataDir, "2026-03-01.tsv"));
        Check("hiding erases the name from old files", !text.Contains("a.exe") && !text.Contains("名 称") && s.Load("2026-03-01").Apps[Day.HiddenKey].Hours[9] == 100);
        Day bad = Day.Parse("2026-01-01", new[] { "", "H\t99\t1", "H\tx", "A\tz", "M\tfirst\t<script>", "H\t3\t-5\tNaN\t1\t1\t1\t1\t1\t1\t1\t1" });
        Check("malformed lines are ignored", bad.Apps.Count == 0 && bad.First == "" && bad.Hours[3][0] == 0 && bad.Hours[3][1] == 0 && bad.Hours[3][2] == 1);
        var acl = Directory.GetAccessControl(root); int rules = acl.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)).Count;
        Check("folder is restricted to user, system, admins", acl.AreAccessRulesProtected && rules == 3);
        Day v1 = Day.Parse("2026-01-01", new[] { "H\t9\t1\t2\t3\t4\t5\t6\t7\t8\t9\t10" }); Check("version 1 files still load", v1.Hours[9][Day.Battery] == 10 && v1.Hours[9][Day.Sound] == 0);
        s.AddHidden("x.exe"); bool added = s.Hidden().Contains("x.exe"); s.RemoveHidden("x.exe"); Check("hidden list add and remove", added && s.Hidden().Count == 0);
        var a1 = new Settings(s.SettingsFile); var a2 = new Settings(s.SettingsFile); a1.Set("plan.time", "18:20"); a2.Set("paused", "1"); a1.Load(); Check("two processes do not overwrite each other", a1.Time == new TimeSpan(18, 20, 0) && a1.On("paused", false));
        Check("sensitive scopes are off by default", !a1.Scope("meeting") && !a1.Scope("files") && a1.Scope("apps"));
        string app = Path.Combine(root, "app"); Installer.Write(new byte[] { 1 }, app); Installer.Write(new byte[] { 2, 3 }, app); Check("install replaces the old program", File.ReadAllBytes(Path.Combine(app, "WinRecap.exe")).Length == 2 && Directory.GetFiles(app).Length == 1);
        Directory.CreateDirectory(s.ReportDir); File.WriteAllText(Path.Combine(s.ReportDir, "r.html"), "not a report"); foreach (string hl in new[] { "旧", "新" }) ReportIndex.Add(s, new ReportEntry { Key = "2026-W01", KindName = "周报", Title = "t", File = Path.Combine(s.ReportDir, "r.html"), Created = "2026-01-05 09:00", Headline = hl });
        Check("report index replaces the same period", ReportIndex.Load(s).Count == 1 && ReportIndex.Load(s)[0].Headline == "新");
        Check("trailing slash in the data path is harmless", new Store(root + "\\").Root == root && Program.Id(new Store(root + "\\").Root) == Program.Id(root));
        File.AppendAllText(Path.Combine(s.ReportDir, "index.tsv"), "x\" --evil\t周报\tt\tr.html\t2027\th\t0\n"); Check("tampered report entries are ignored", ReportIndex.Load(s).Count == 1);
        string rep = Path.Combine(s.ReportDir, "r.html"); Report.Refresh(rep); Check("unknown files are not rewritten", File.ReadAllText(rep) == "not a report");
        foreach (string key in new[] { "2026-W02", "2026-W03", "2026-W04", "2026-01", "2026-02" }) { string one = Path.Combine(s.ReportDir, key + ".html"); File.WriteAllText(one, "x"); ReportIndex.Add(s, new ReportEntry { Key = key, KindName = "", Title = "", File = one, Created = "2026-05-01 09:00", Headline = "" }); }
        foreach (string key in new[] { "2025", "2025-Q1" }) { string one = Path.Combine(s.ReportDir, key + ".html"); File.WriteAllText(one, "x"); ReportIndex.Add(s, new ReportEntry { Key = key, KindName = "", Title = "", File = one, Created = "2026-05-01 09:00", Headline = "" }); }
        Func<int, string, string> extra = (keep, spare) => string.Join(",", ReportIndex.Extra(s, keep, new DateTime(2026, 4, 20), spare).Select(e => e.Key).OrderBy(x => x)); Check("all reports are kept by default", a1.KeepMonths == 0 && extra(0, null) == ""); Check("only old weekly and monthly reports are cleared, never the new one", extra(3, null) == "2026-W01,2026-W02,2026-W03" && extra(3, "2026-W01") == "2026-W02,2026-W03" && extra(2, null) == "2026-01,2026-W01,2026-W02,2026-W03,2026-W04" && extra(12, null) == ""); foreach (var e in ReportIndex.Load(s).Where(e => e.Key != "2026-W01").ToList()) File.Delete(e.File);
        ReportIndex.Remove(s, ReportIndex.Load(s)[0]); Check("a report can be deleted", !File.Exists(rep) && ReportIndex.Load(s).Count == 0);
        s.DeleteData(); Check("delete removes all records", Directory.GetFiles(s.DataDir).Length == 0);
    }

    // 真正运行采集器几秒，确认计时器在走、记录会落盘；文件被占用时不崩溃，释放后能恢复
    static void Recording()
    {
        string root = Path.Combine(Path.GetTempPath(), "winrecap-run-" + Guid.NewGuid().ToString("N")); var s = new Store(root); s.Create(); string file = Path.Combine(s.DataDir, DateTime.Now.ToString("yyyy-MM-dd") + ".tsv");
        Action<double> run = secs => { var end = DateTime.UtcNow.AddSeconds(secs); while (DateTime.UtcNow < end) { System.Windows.Forms.Application.DoEvents(); System.Threading.Thread.Sleep(20); } };
        Func<double> total = () => s.LoadRange(DateTime.Today.AddDays(-1), DateTime.MaxValue).Sum(d => d.Hours.Sum(h => h[Day.Active] + h[Day.Idle]));
        try
        {
            new Settings(s.SettingsFile).Set("scope.ai", "0", "scope.input", "0", "plan.week", "0", "plan.month", "0", "plan.quarter", "0", "plan.year", "0"); double first;
            using (var quit = Installer.QuitSignal(s))
            {
                using (new Collector(s, quit)) run(4.5); first = total(); Check("the collector really records", File.Exists(file) && first >= 2 && first <= 6);
                using (var c = new Collector(s, quit)) { using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { run(1.5); c.SaveNow(); } run(1.5); } Check("a locked file neither crashes nor loses the day", total() > first + 1);
            }
        }
        finally { Clean(root); }
    }

    // 来回切换：直接推进采集器的内部时钟，不必真等
    static void Habits()
    {
        string root = Path.Combine(Path.GetTempPath(), "winrecap-habit-" + Guid.NewGuid().ToString("N")); var s = new Store(root); s.Create(); var all = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance; var t = typeof(Collector);
        try
        {
            using (var quit = Installer.QuitSignal(s)) using (var c = new Collector(s, quit))
            {
                Action<string, object> put = (n, v) => t.GetField(n, all).SetValue(c, v); var day = new Day("2026-03-02"); put("day", day); var at = new DateTime(2026, 3, 2, 10, 0, 0);
                Action<string, double> use = (k, secs) => { put("key", k); put("runKey", k); put("run", secs); t.GetMethod("Flow", all).Invoke(c, new object[] { at }); };
                use("a.exe", 9); use("shellhost.exe", 1); use("b.exe", 1); use("a.exe", 1); use(Day.HiddenKey, 9); use("c.exe", 9);
                Check("back and forth ignores system windows and hidden programs", day.Pairs.Count == 2 && day.Pairs["a.exe\tb.exe"] == 2 && day.Pairs["a.exe\tc.exe"] == 1); Check("first and last programs need a real stay", day.FirstApp == "a.exe" && day.LastApp == "c.exe");
                put("day", new Day(DateTime.Now.ToString("yyyy-MM-dd")));
            }
        }
        finally { Clean(root); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetRegisteredRawInputDevices([System.Runtime.InteropServices.Out] Native.RAWINPUTDEVICE[] d, ref int n, int size);
    static bool KeyboardOn() { int n = 16; var d = new Native.RAWINPUTDEVICE[n]; int got = GetRegisteredRawInputDevices(d, ref n, System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.RAWINPUTDEVICE))); return got > 0 && d.Take(got).Any(x => x.UsagePage == 1 && x.Usage == 6); }
    static void Enhanced()
    {
        string root = Path.Combine(Path.GetTempPath(), "winrecap-plus-" + Guid.NewGuid().ToString("N")); var s = new Store(root); s.Create(); var set = new Settings(s.SettingsFile);
        try
        {
            Check("enhanced items are off until the mode is on", !set.Scope("keys") && !set.Scope("rage") && !set.Scope("trail")); var p = new Plus("2026-03-02"); var w = new PlusWatch(IntPtr.Zero) { Trail = true, Rage = true };
            Action<int> tap = k => { w.OnKey(k, false, p); w.OnKey(k, false, p); w.OnKey(k, true, p); }; tap(65); tap(65); tap(66); w.OnKey(17, false, p); tap(90); w.OnKey(17, true, p); tap(90); tap(8); tap(250);
            Check("keys are counted once per press", p.Keys["A"] == 2 && p.Keys["B"] == 1 && p.Keys["Z"] == 2 && p.Keys["Ctrl+Z"] == 1 && p.Keys["Ctrl"] == 1 && p.Keys["Backspace"] == 1 && p.Keys["Other"] == 1);
            var at = new System.Drawing.Point(300, 300); var t0 = DateTime.UtcNow; for (int i = 0; i < 9; i++) w.OnClick(at, t0.AddMilliseconds(i * 150), "a.exe", false, p); for (int i = 0; i < 9; i++) w.OnClick(at, t0.AddSeconds(10 + i), "a.exe", false, p); for (int i = 0; i < 9; i++) w.OnClick(at, t0.AddSeconds(30).AddMilliseconds(i * 100), "game.exe", true, p); for (int i = 0; i < 9; i++) w.OnClick(new System.Drawing.Point(300 + i * 90, 300), t0.AddSeconds(50).AddMilliseconds(i * 100), "b.exe", false, p);
            Check("rage clicks need speed, one spot and no game", p.Rage.Count == 1 && p.Rage["a.exe"] == 1); w.OnMove(new System.Drawing.Point(10, 10), p); w.OnMove(new System.Drawing.Point(600, 10), p); Check("mouse trails are continuous", p.Trail.Count(v => v > 0) >= 590 * Plus.W / System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(10, 10)).Bounds.Width && p.Clicks.Sum() == 36);
            s.SavePlus(p); var b = s.LoadPlus("2026-03-02"); Check("enhanced data round trips", b.Keys["Ctrl+Z"] == 1 && b.Rage["a.exe"] == 1 && b.Trail.SequenceEqual(p.Trail) && b.Clicks.SequenceEqual(p.Clicks)); string text = File.ReadAllText(Directory.GetFiles(Path.Combine(s.DataDir, "plus"))[0]); Check("no order of keys is kept", text.Split('\n').Count(l => l.StartsWith("K\tA\t")) == 1 && !text.Contains("AAB"));
            set.Set("onboarded", "2026-03-01"); s.Backup(); s.PurgeHidden(new HashSet<string> { "a.exe" }); var copy = new Store(s.Backups()[0]); Check("hiding cleans enhanced data and its backups", s.LoadPlus("2026-03-02").Rage.Count == 0 && copy.LoadPlus("2026-03-02").Rage.Count == 0 && copy.LoadPlus("2026-03-02").Keys.Count > 0);
            s.DeletePlus(); Check("turning it off can remove everything", !s.HasPlus && s.Backups().Count == 1);
            using (var quit = Installer.QuitSignal(s)) using (var c = new Collector(s, quit)) { var apply = typeof(Collector).GetMethod("Apply", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); var inner = (Settings)typeof(Collector).GetField("set", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(c); bool before = KeyboardOn(); inner.Set("plus", "1"); apply.Invoke(c, null); bool during = KeyboardOn(); inner.Set("plus", "0"); apply.Invoke(c, null); Check("the keyboard is only listened to while the mode is on", !before && during && !KeyboardOn()); }
        }
        finally { Clean(root); }
    }
    static void DiskSpace()
    {
        string root = Path.Combine(Path.GetTempPath(), "winrecap-disk-" + Guid.NewGuid().ToString("N")); var s = new Store(root); s.Create(); string big = Path.Combine(root, "x", "y"); Directory.CreateDirectory(big);
        try
        {
            File.WriteAllBytes(Path.Combine(big, "a.bin"), new byte[70000]); File.WriteAllBytes(Path.Combine(root, "x", "b.bin"), new byte[1234]); Check("folder sizes are exact", DiskLog.Size(Path.Combine(root, "x")) == 71234);
            Func<string, double, DiskDay> day = (d, free) => { var v = new DiskDay { Date = d }; v.Volumes["C:"] = new[] { 1000.0, free }; v.Folders["desktop"] = 5; return v; }; DiskLog.Save(s, new[] { day("2026-03-01", 400), day("2026-03-02", 300) }); var r = DiskLog.Range(s, new DateTime(2026, 3, 2), new DateTime(2026, 4, 1)); Check("disk history round trips", r.Count == 1 && r[0].Volumes["C:"][1] == 300 && r[0].Folders["desktop"] == 5);
            var o = new Store(Path.Combine(root, "other")); o.Create(); DiskLog.Save(o, new[] { day("2026-02-01", 900), day("2026-03-01", 1) }); DiskLog.Restore(o, s); var all = DiskLog.Load(s); Check("restore only fills missing disk days", all.Count == 3 && all["2026-03-01"].Volumes["C:"][1] == 400);
            var f = new Day("2026-03-01"); f.StuckOf("a.exe")[1] = 12; f.StuckOf("a.exe")[2] = 1; f = Day.Parse(f.Date, f.Serialize().Split('\n')); Check("freezes round trip and can be hidden", f.Stuck["a.exe"][1] == 12 && f.Hide(new HashSet<string> { "a.exe" }) && f.Stuck.Count == 0);
        }
        finally { Clean(root); }
    }

    static void Keeping()
    {
        string root = Path.Combine(Path.GetTempPath(), "winrecap-keep-" + Guid.NewGuid().ToString("N")); var s = new Store(root); s.Create();
        try
        {
            Func<int, int, SystemHistory> seen = (boots, crashes) => { var h = new SystemHistory { PowerFrom = "2026-03-01", CrashFrom = "2026-03-02" }; var x = new SysDay(); x.Counts[SysDay.Boots] = boots; x.Counts[SysDay.Crashes] = crashes; if (crashes > 0) x.Failed["Bad.exe"] = crashes; x.Awake = new double[24]; x.Awake[9] = boots * 10; h.Daily["2026-03-02"] = x; return h; };
            var l = new SysLog(); l.Take(seen(3, 2)); l.See(new[] { new Software { Name = "A\tB", Version = "1", Installed = "2026-03-02" }, new Software { Name = "Gone", Installed = "2026-03-02" } }, "2026-03-02"); l.Save(s); l = SysLog.Load(s); l.Take(seen(1, 0)); l.See(new[] { new Software { Name = "A B", Version = "2" } }, "2026-03-09"); l.Save(s); l = SysLog.Load(s);
            Check("system records survive a shrinking event log", l.Days["2026-03-02"].Counts[SysDay.Boots] == 3 && l.Days["2026-03-02"].Failed["Bad.exe"] == 2 && l.Days["2026-03-02"].Awake[9] == 30 && l.PowerFrom == "2026-03-01"); Check("removed software keeps its last day", l.Soft.Count == 2 && l.Soft["A B"].Last == "2026-03-09" && l.Soft["A B"].Changes == 1 && l.Soft["A B"].Installed == "2026-03-02" && l.Soft["Gone"].Last == "2026-03-02");
            var live = new SystemHistory(); live.Present.Add("A B"); live.Installs["2026-03-02"] = 1; live.InstallCount = 1; l.Fill(live, new DateTime(2026, 3, 1), new DateTime(2026, 4, 1)); Check("reports use the kept records", live.Boots == 3 && live.Crashes == 2 && live.CrashBy["Bad.exe"] == 2 && live.InstallCount == 2 && live.Awake["2026-03-02"][9] == 30); var other = new SystemHistory(); l.Fill(other, new DateTime(2026, 4, 1), new DateTime(2026, 5, 1)); Check("kept records stay in their period", other.Boots == 0 && other.InstallCount == 0);
            s.PurgeHidden(new HashSet<string> { "bad.exe" }); Check("hiding cleans the kept errors", !File.ReadAllText(Path.Combine(s.DataDir, "system.tsv")).Contains("Bad.exe") && SysLog.Load(s).Days["2026-03-02"].Failed["已隐藏"] == 2);
            var o = new Store(Path.Combine(root, "other")); o.Create(); SysLog.Restore(s, o); Check("restore brings system records back", SysLog.Load(o).Days["2026-03-02"].Counts[SysDay.Boots] == 3 && SysLog.Load(o).Soft.Count == 2);
            var st = new StayWatch(); var d = new Day("2026-03-02"); for (int i = 0; i < 5; i++) st.Look(d, "a.exe", 9, 1); st.Look(d, "shellhost.exe", 9, 1); for (int i = 0; i < 6; i++) st.Look(d, "a.exe", 9, 1); for (int i = 0; i < 40; i++) st.Look(d, "b.exe", 9, 1); st.End(d, 9); st.End(d, 9); Check("stays are sorted by length", d.Sum("stay.1") == 1 && d.Sum("stay.2") == 1 && Enumerable.Range(0, 7).Sum(i => d.Sum("stay." + i)) == 2);
            d.HandsOf("a.exe")[0] = 5; d.UsageOf("a.exe")[0] = 900; var r = Day.Parse(d.Date, d.Serialize().Split('\n')); Check("per-program records round trip and can be hidden", r.Hands["a.exe"][0] == 5 && r.Usage["a.exe"][0] == 900 && r.Serialize() == d.Serialize() && r.Hide(new HashSet<string> { "a.exe" }) && r.Hands.Count + r.Usage.Count == 0);
            var p = new Plus("2026-03-02"); var w = new PlusWatch(IntPtr.Zero); var t0 = new DateTime(2026, 3, 2, 10, 59, 30); Action<double, string, bool> tap = (sec, app, game) => { w.OnKey(65, false, p, app, game, t0.AddSeconds(sec)); w.OnKey(65, true, p); }; for (int i = 0; i < 20; i++) tap(i * 2, "a.exe", false); for (int i = 0; i < 90; i++) tap(200 + i * .2, "g.exe", true); tap(400, null, false); p = Plus.Parse(p.Date, p.Serialize().Split('\n'));
            Check("typing is counted per hour, program and best minute", p.ByHour[10] == 15 && p.ByHour[11] == 96 && p.Typed["a.exe"] == 20 && p.Typed.Count == 2 && p.Peak == 20 && p.Hide(new HashSet<string> { "a.exe" }) && !p.Serialize().Contains("a.exe"));
            Check("files are sorted by type", DiskLog.Kind("x.JPG") == "image" && DiskLog.Kind("a.tar.gz") == "archive" && DiskLog.Kind("noext") == "other" && DiskLog.Kind("app.ts") == "code"); string dir = Path.Combine(root, "desk"); Directory.CreateDirectory(Path.Combine(dir, "sub")); File.WriteAllText(Path.Combine(dir, "a"), ""); File.WriteAllText(Path.Combine(dir, "h"), ""); File.SetAttributes(Path.Combine(dir, "h"), FileAttributes.Hidden); Check("desktop items are counted without hidden ones", DiskLog.Count(dir) == 2);
            var k = new DiskDay { Date = "2026-03-02" }; k.Items["desktop"] = 7; k.Kinds["image"] = new[] { 50.0, 2 }; DiskLog.Save(s, new[] { k }); var k2 = DiskLog.Load(s)["2026-03-02"]; Check("item counts and types round trip", k2.Items["desktop"] == 7 && k2.Kinds["image"][1] == 2); foreach (string m in new[] { "2026-03-02", "2026-04-02" }) { var rock = new Strata { Date = m }; rock.Add("desktop", 2020, 10); rock.Save(s); } Check("strata are kept every month", Directory.GetFiles(s.DataDir, "strata*.tsv").Length == 3);
        }
        finally { Clean(root); }
    }

    static void Desk()
    {
        var none = new HashSet<string>(); var d = new Day("2026-03-01"); var w = new WindowWatch(); var open = new List<IntPtr>(); var t = new DateTime(2026, 3, 1, 1, 0, 0); Func<IntPtr, string> app = h => h == (IntPtr)9 ? "shellhost.exe" : h == (IntPtr)8 ? "secret.exe" : "a.exe"; Action<double, int[]> at = (s, l) => { open = l.Select(i => (IntPtr)i).ToList(); w.Look(d, new HashSet<string> { "secret.exe" }, t.AddSeconds(s), open, open.Contains, app); };
        at(0, new[] { 1 }); at(5, new[] { 1, 2, 9, 8 }); at(9, new[] { 1, 3 }); at(400, new[] { 3 }); at(100000, new int[0]);
        Check("windows are sorted by how long they lived", d.Life.Count == 1 && d.Life["a.exe"][0] == 1 && d.Life["a.exe"][6] == 1 && d.Life["a.exe"].Take(7).Sum() == 2 && d.Life["a.exe"][7] == 99991);
        var l0 = d.LandOf("a.exe", true); WindowWatch.Stand(l0, new[] { -8, -8, 1928, 1040 }, 1920, 1080, 5); WindowWatch.Stand(l0, new[] { 0, 0, 960, 540 }, 1920, 1080, 40); WindowWatch.Stand(l0, new[] { 3, 2, 962, 541 }, 1920, 1080, 40); WindowWatch.Stand(l0, new[] { 3000, 0, 3500, 500 }, 1920, 1080, 40); Check("window spots are coarse and full screen is kept apart", l0.Full == 5 && l0.Spots.Count == 1 && l0.Spots["0,0,24,14"] == 80);
        var c = d.CoreOf(3); c.Class = 1; c.Threads = 2; c.Busy = 12.5; c.Total = 100; var b = new BinWatch(); b.Count(d, 9, 5, 20); b.Count(d, 9, 8, 30); b.Count(d, 10, 0, 0); b.Count(d, 11, 0, 0); Check("emptying the bin counts once", d.Sum("bin.empty") == 1 && d.Sum("bin.out") == 30 && d.Sum("bin.items.max") == 8);
        var r = Day.Parse(d.Date, d.Serialize().Split('\n')); Check("desk records round trip", r.Unknown.Count == 0 && r.Life["a.exe"].SequenceEqual(d.Life["a.exe"]) && r.Lands["a.exe\t1"].Spots["0,0,24,14"] == 80 && r.Cores[3].Busy == 12.5 && r.Cores[3].Class == 1 && r.Serialize() == d.Serialize()); Check("hiding cleans windows too", r.Hide(new HashSet<string> { "a.exe" }) && r.Life.Count == 0 && r.Lands.Count == 0 && !r.Serialize().Contains("a.exe"));
        var m = new CoreMeter(); var live = new Day("2026-03-02"); m.Look(live, true); System.Threading.Thread.Sleep(300); m.Look(live, true); Check("every core is measured", live.Cores.Values.Sum(x => x.Threads) == Environment.ProcessorCount && live.Cores.Values.All(x => x.Busy >= 0 && x.Busy <= x.Total + .05 && x.Total > .1));
        string root = Path.Combine(Path.GetTempPath(), "winrecap-desk-" + Guid.NewGuid().ToString("N")); var s0 = new Store(root); s0.Create();
        try
        {
            string old = Path.Combine(root, "old.txt"), fresh = Path.Combine(root, "new.txt"); File.WriteAllBytes(old, new byte[100]); File.WriteAllBytes(fresh, new byte[50]); File.SetLastWriteTimeUtc(old, new DateTime(2009, 6, 1)); var got = new List<string>(); DiskLog.Size(root, (n, y, f9) => got.Add(y + ":" + n)); Check("files are layered by year", got.Contains("2009:100") && got.Contains(DateTime.UtcNow.Year + ":50"));
            var k = new Strata { Date = "2026-03-01" }; k.Add("desktop", 2009, 100); k.Add("desktop", 2009, 20); k.Save(s0); Check("strata round trip without file names", Strata.Load(s0).Rows["desktop\t2009"].SequenceEqual(new[] { 120.0, 2 }) && s0.LoadRange(DateTime.MinValue, DateTime.MaxValue).Count == 0);
            string png = Convert.ToBase64String(new byte[] { 0x89, 80, 78, 71, 13, 10, 26, 10, 0 }), page = Path.Combine(root, "r.html"); bool set; string f = Report.SaveWall(page, "wall:save:city:2026-W01:" + png, out set); Check("wallpapers are saved next to the report", f != null && File.Exists(f) && !set); Check("odd wallpaper messages are refused", new[] { "wall:set:..\\x:2026:" + png, "wall:run:city:2026:" + png, "wall:set:city:../..:" + png, "wall:set:city:2026:!!" }.All(x => Report.SaveWall(page, x, out set) == null)); s0.DeleteData(); Check("delete removes strata", Strata.Load(s0) == null);
        }
        finally { Clean(root); }
    }

    static void Reports()
    {
        var days = Demo.Days(2026); var sys = Demo.System(2026); var year = Period.Of(PeriodKind.year, new DateTime(2026, 1, 1)); DateTime now = new DateTime(2027, 1, 2); var none = new List<Day>(); var ai = Demo.AiData(year, days); days[0].App("evil.exe", "</script><img src=x>", "").Hours[1] = 500;
        string full = Report.Build(year, now, days, none, sys, ai, null);
        Check("full report has names", full.Contains("Visual Studio Code"));
        Check("report carries every accent", Accent.All.All(x => full.Contains(x.Ramp[0].ToLowerInvariant())) && !full.Contains("__"));
        var few = new Day("2026-03-10"); few.Hours[9][Day.Active] = 3600; var est = new SystemHistory(); foreach (string k in new[] { "2026-03-08", "2026-03-10" }) { var hs = new double[24]; hs[9] = 60; est.Awake[k] = hs; } var march = Period.Of(PeriodKind.month, new DateTime(2026, 3, 1));
        Check("screen time only fills in before the first record", Report.Headline(march, new List<Day> { few }, none, est) == "mixed|120" && Report.Headline(march, new List<Day> { few }, none, new SystemHistory()) == "used|60|0" && Report.Headline(march, "mixed|120") == "和电脑相处 2 小时");
        Check("names are escaped", !full.Contains("<img src=x>"));
        Check("only yearly reports carry the recap", full.Contains("const Recap=") && !full.Contains("__RECAP__") && !Report.Build(Period.Of(PeriodKind.month, new DateTime(2026, 5, 1)), now, days, none, sys, ai, null).Contains("const Recap="));
        string kept = Path.Combine(Path.GetTempPath(), "winrecap-old-" + Guid.NewGuid().ToString("N") + ".html"); int da = full.IndexOf("<script id=\"data\""); string body = full.Substring(da, full.IndexOf("</script>", da) - da);
        try { File.WriteAllText(kept, "<title>年报 · 2026 年</title><p>old look</p>" + body + "</script>"); Report.Refresh(kept); string redone = File.ReadAllText(kept); Check("old reports get the new look and keep their data", redone.Contains(body) && !redone.Contains("old look") && redone.Contains("const Recap=") && redone.Contains("<title>年报 · 2026 年</title>")); } finally { File.Delete(kept); }
        string cards = Path.Combine(Path.GetTempPath(), "winrecap-card-" + Guid.NewGuid().ToString("N")), at = Path.Combine(cards, "r.html"), dir = Report.CardDir(at, "2026"), png = Convert.ToBase64String(new byte[] { 0x89, 80, 78, 71, 13, 10, 26, 10, 0 });
        try
        {
            Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "09.png"), ""); File.WriteAllText(Path.Combine(dir, "mine.png"), "");
            Check("cards are saved next to the report", Report.SaveCard(at, "card:2026:01:" + png) && Report.SaveCard(at, "card:2026:02:" + png) && string.Join(",", Directory.GetFiles(dir).Select(Path.GetFileName).OrderBy(x => x)) == "01.png,02.png,mine.png");
            Check("odd card messages are refused", new[] { "card:..\\x:01:" + png, "card:2026:1/:" + png, "card:2026:03:!!", "card:2026:03:" + Convert.ToBase64String(new byte[20]), "card:" }.All(m => !Report.SaveCard(at, m)) && Directory.GetFiles(cards, "*", SearchOption.AllDirectories).Length == 3);
        }
        finally { Clean(cards); }
        Check("report cannot load anything", full.Contains("default-src 'none'") && !full.Contains("http://") && !full.Contains("https://"));
        var custom = new Dictionary<string, string> { { "code.exe", "办公" } };
        Check("custom category", Category.Of("code.exe", "", custom) == "办公" && Category.Of("code.exe", "", null) == "开发" && Category.Of("x.exe", "game", null) == "游戏");
    }

    static void Languages()
    {
        foreach (string k in new[] { "2026-W01", "2026-W51", "2020-W53", "2026-11", "2026-Q4", "2026" }) Check("period key " + k + " reads back", Period.FromKey(k) != null && Period.FromKey(k).Key == k);
        Check("bad period keys are ignored", new[] { "", "x", "2026-13", "2026-W00", "2026-Q5", "1999" }.All(k => Period.FromKey(k) == null));
        var q = Period.FromKey("2026-W51"); Check("headline in Chinese", Report.Headline(q, "used|2772|2586") == "使用 46.2 小时，比上周多 3.1 小时"); Lang.Only("en");
        try
        {
            Check("headline in English", Report.Headline(q, "used|2772|2586") == "46.2 h used, 3.1 h more than the previous week" && q.Name == "Weekly report" && q.Title == "Week 51, 2026"); Check("old headlines are kept", Report.Headline(q, "使用 1 小时") == "使用 1 小时");
            Check("no Chinese left in settings", Scope.All.All(x => (x.Title + x.Detail).All(c => c < 0x3000))); Check("category names work both ways", Category.Names.All(c => Lang.Term(c) != c && Lang.Back(Lang.Term(c)) == c));
            string root = Path.Combine(Path.GetTempPath(), "winrecap-lang-" + Guid.NewGuid().ToString("N")); try { var s = new Store(root); s.Create(); File.AppendAllText(s.CategoryFile, "a.exe=office"); Lang.Only("zh"); Check("file names stay after switching", s.CategoryFile.EndsWith("categories.txt") && s.HideFile.EndsWith("hidden.txt") && s.Categories()["a.exe"] == "办公"); } finally { Clean(root); }
        }
        finally { Lang.Only("zh"); }
    }

    static KeyValuePair<DateTime, bool> M(int d, int h, int m, bool on) { return new KeyValuePair<DateTime, bool>(new DateTime(2026, 5, d, h, m, 0), on); }
    static void History()
    {
        var a = SystemHistory.AwakeHours(new List<KeyValuePair<DateTime, bool>> { M(1, 23, 30, true), M(2, 1, 15, false), M(2, 8, 0, false), M(3, 1, 0, true), M(4, 9, 0, false) });
        Check("awake time splits across hours and midnight", a["2026-05-01"][23] == 30 && a["2026-05-02"][0] == 60 && a["2026-05-02"][1] == 15);
        Check("implausible gaps are dropped", !a.ContainsKey("2026-05-03") && a["2026-05-02"].Sum() == 75);
        var b = SystemHistory.ParseBattery("<R><HistoryEntry LocalStartDate='2026-05-25T08:00:00' LocalEndDate='2026-06-01T08:00:00' DesignCapacity='73000' FullChargeCapacity='72000' ActiveAcTime='PT2H' ActiveDcTime='PT30M'/><HistoryEntry LocalStartDate='2025-01-01T00:00:00' LocalEndDate='2025-01-02T00:00:00'/><HistoryEntry LocalStartDate='bad'/></R>", new DateTime(2026, 1, 1), new DateTime(2027, 1, 1));
        Check("battery history", b.Count == 1 && b[0].ActiveMin == 150 && b[0].OnBatteryMin == 30);
        var c = SystemHistory.ParseBattery("<R><HistoryEntry LocalStartDate='2026-05-25T08:00:00' LocalEndDate='2026-05-25T10:00:00' ActiveAcTime='PT5H'/></R>", new DateTime(2026, 1, 1), new DateTime(2027, 1, 1));
        Check("active time never exceeds the period", c[0].ActiveMin == 120);
        Func<string, string, string> usage = (at, level) => "<UsageEntry LocalTimestamp='2026-05-" + at + ":00:00' Ac='1' ChargeCapacity='" + level + "' FullChargeCapacity='1000'/>"; Check("a charge limit is recognised", SystemHistory.ParseCap("<R>" + usage("01T08", "792") + usage("01T20", "795") + usage("02T08", "795") + "</R>") == 80 && SystemHistory.ParseCap("<R>" + usage("01T08", "792") + usage("01T20", "1000") + usage("02T08", "1000") + "</R>") == 0 && SystemHistory.ParseCap("<R>" + usage("01T08", "500") + usage("01T10", "500") + "</R>") == 0);
        var weeks = Ui.Periods(PeriodKind.week, 2026); Check("the report map covers a whole year", weeks.Count == 53 && weeks[0].Key == "2026-W01" && Ui.Periods(PeriodKind.week, 2027).Count == 52 && Ui.Periods(PeriodKind.week, 2027)[0].Key == "2027-W01" && Ui.Periods(PeriodKind.month, 2026).Count == 12 && Ui.Periods(PeriodKind.quarter, 2026).Count == 4 && Ui.Periods(PeriodKind.year, 2026).Count == 1);
        Func<Type, string, int> slot = (t, n) => Array.IndexOf(t.GetMethods().OrderBy(m => m.MetadataToken).Select(m => m.Name).ToArray(), n) + 1;
        Check("webview interface order matches the SDK", slot(typeof(WebHost.IController), "SetVisible") == 2 && slot(typeof(WebHost.IController), "SetBounds") == 4 && slot(typeof(WebHost.IController), "Close") == 22 && slot(typeof(WebHost.IController), "GetWebView") == 23 && slot(typeof(WebHost.IWebView), "Navigate") == 3 && slot(typeof(WebHost.IWebView), "AddMessage") == 32 && slot(typeof(WebHost.ISettings), "SetHostObjects") == 14 && slot(typeof(WebHost.ISettings8), "SetReputationCheck") == 34);
        Check("rot13", SystemHistory.Rot13("Pbqr.rkr") == "Code.exe");
    }

    static void AiUsage()
    {
        var j = JsonPick.Read("{\"a\":{\"text\":\"x \\\"n\\\":9 }\",\"n\":5,\"l\":[{\"n\":7,\"type\":\"tool_result\"},{\"type\":\"z\"}]},\"n\":\"q\"}", "a.n", "n", "a.l[].type");
        Check("json picker skips text and keeps paths apart", j.Count == 3 && j["a.n"] == "5" && j["n"] == "q" && j["a.l[].type"] == "tool_result"); Check("broken json does not throw", JsonPick.Read("{\"a\":{\"b\":\"", "a.b").Count == 0);
        string root = Path.Combine(Path.GetTempPath(), "winrecap-ai-" + Guid.NewGuid().ToString("N")), home = Path.Combine(root, "home"), log = Path.Combine(home, @".claude\projects\p\s.jsonl"); Directory.CreateDirectory(Path.GetDirectoryName(log));
        try
        {
            Func<string, int, int, string> msg = (id, o, day) => "{\"type\":\"assistant\",\"timestamp\":\"2026-05-0" + day + "T04:00:00Z\",\"requestId\":\"r\",\"message\":{\"id\":\"" + id + "\",\"model\":\"claude-opus-5-6\",\"content\":[{\"type\":\"text\",\"text\":\"SECRET \\\"usage\\\":{\"}],\"usage\":{\"input_tokens\":10,\"cache_creation_input_tokens\":20,\"cache_read_input_tokens\":30,\"output_tokens\":" + o + "}}}";
            Func<string, string, string> user = (id, extra) => "{\"type\":\"user\",\"timestamp\":\"2026-05-01T04:00:00Z\",\"uuid\":\"" + id + "\",\"sessionId\":\"s\"," + extra + "}";
            File.WriteAllLines(log, new[] { msg("m1", 1, 1), msg("m1", 40, 1), msg("m2", 5, 2), user("u1", "\"message\":{\"content\":\"SECRET\"}"), user("u1", "\"message\":{\"content\":\"SECRET\"}"), user("u2", "\"message\":{\"content\":[{\"type\":\"tool_result\"}]}"), user("u3", "\"isMeta\":true,\"message\":{\"content\":\"x\"}"), "not json \"type\":\"user\"" });
            var src = new AiSource { Home = home, AppData = root, Path = Path.Combine(root, "bin") + ";C:\\bad|path", Installed = () => new[] { new[] { "Cursor (User)", "" }, new[] { "Foo AI", @"C:\x\foo.exe" }, new[] { "Paint", "" }, new[] { "通义灵码", "" } }, Packages = () => new[] { "Claude_1.0_x64__abc" } };
            Directory.CreateDirectory(Path.Combine(root, "bin")); File.WriteAllText(Path.Combine(root, @"bin\claude.cmd"), ""); Directory.CreateDirectory(Path.Combine(home, @".vscode\extensions\github.copilot-1.2.3"));
            var on = Ai.Detect(src).Where(t => t.Found.Count > 0).ToDictionary(t => t.Name, t => string.Join(",", t.Found));
            Check("detects apps, store apps, commands, extensions", on.Count == 6 && on["Cursor"] == "应用" && on["Claude"] == "应用" && on["Claude Code"] == "命令行" && on["GitHub Copilot"] == "扩展" && on.ContainsKey("Foo AI") && on.ContainsKey("通义灵码") && !on.ContainsKey("通义千问"));
            var s = new Store(Path.Combine(root, "store")); s.Create(); var bad = new List<string>(); var rows = Ai.Scan(s, src, bad); var d1 = rows.Single(u => u.Date == "2026-05-01" && u.Model != ""); var d0 = rows.Single(u => u.Model == "");
            Check("streamed replies are counted once at their final size", d1.Out == 40 && d1.Total == 100 && rows.Sum(u => u.Total) == 165); Check("only real prompts count as rounds", d0.Rounds == 1 && d0.Sessions == 1 && d0.Hours.Sum() == 1);
            Check("archive has numbers only", bad.Count == 0 && !File.ReadAllText(Path.Combine(s.DataDir, "ai-usage.tsv")).Contains("SECRET"));
            File.Delete(log); string f = Path.Combine(s.DataDir, "ai-usage.tsv"); File.WriteAllText(f, File.ReadAllText(f).Replace("#scan\t20", "#scan\t19")); Check("numbers survive after the tool deletes its logs", Ai.Scan(s, src, bad).Sum(u => u.Total) == 165);
            var t1 = new AiTally(); t1.Row(new DateTime(2026, 5, 1), "codex", "m").Total = 100; var first = Ai.Combine(new List<AiUse>(), t1); var t2 = new AiTally(); t2.Row(new DateTime(2026, 5, 1), "codex", "m").Total = 60; t2.Row(new DateTime(2026, 5, 2), "codex", "m").Total = 60; Check("reallocated usage is not counted twice", Ai.Combine(first, t2).Sum(u => u.Total) == 120);
            new Settings(s.SettingsFile).Set("ai.since", "2026-05-02"); File.WriteAllText(f, File.ReadAllText(f).Replace("#scan\t20", "#scan\t19")); Check("a scan cannot bring back deleted days", Ai.Scan(s, src, bad).All(u => u.Date == "2026-05-02"));
            s.DeleteData(); Check("delete also removes the ai archive", !File.Exists(f));
        }
        finally { Clean(root); }
    }

    static void Periods()
    {
        Func<PeriodKind, string, string> key = (k, d) => Period.Of(k, DateTime.Parse(d)).Key;
        Check("ISO weeks at year edges", key(PeriodKind.week, "2027-01-01") == "2026-W53" && key(PeriodKind.week, "2024-12-30") == "2025-W01" && key(PeriodKind.week, "2026-12-26") == "2026-W52");
        Check("month, quarter, year", key(PeriodKind.month, "2026-12-26") == "2026-12" && key(PeriodKind.quarter, "2026-12-26") == "2026-Q4" && Period.Of(PeriodKind.quarter, DateTime.Parse("2026-02-01")).Prev().Key == "2025-Q4" && Period.Of(PeriodKind.year, DateTime.Parse("2026-02-01")).End == new DateTime(2027, 1, 1));
        string f = Path.Combine(Path.GetTempPath(), "winrecap-" + Guid.NewGuid().ToString("N") + ".ini");
        try
        {
            var s = new Settings(f); s.Set(Period.Baseline(new DateTime(2026, 12, 26))); Func<DateTime, string> due = t => string.Join(",", Period.Due(s, t).Select(p => p.Key));
            Check("nothing due right after setup", due(new DateTime(2026, 12, 26, 12, 0, 0)) == "" && due(new DateTime(2026, 12, 27, 23, 0, 0)) == "");
            Check("weekly report waits for the chosen hour", due(new DateTime(2026, 12, 28, 8, 59, 0)) == "" && due(new DateTime(2026, 12, 28, 9, 0, 0)) == "2026-W52");
            s.Set("plan.time", "21:45"); Check("custom time to the minute", due(new DateTime(2026, 12, 28, 21, 44, 0)) == "" && due(new DateTime(2026, 12, 28, 21, 45, 0)) == "2026-W52"); s.Set("plan.time", "9:00");
            TimeSpan pt; Check("time input is forgiving but safe", Settings.ParseTime("7：05", out pt) && pt == new TimeSpan(7, 5, 0) && Settings.ParseTime("0830", out pt) && pt == new TimeSpan(8, 30, 0) && !Settings.ParseTime("25:00", out pt) && !Settings.ParseTime("abc", out pt));
            s.Set("done.week", "2026-W52"); Check("a report is made only once", due(new DateTime(2026, 12, 28, 10, 0, 0)) == "");
            Check("new year brings month, quarter and year", due(new DateTime(2027, 1, 1, 9, 0, 0)) == "2026-12,2026-Q4,2026");
            Check("late start catches up", due(new DateTime(2027, 1, 20, 7, 0, 0)) == "2027-W02,2026-12,2026-Q4,2026");
            s.Set("plan.week", "0", "plan.month", "0", "plan.quarter", "0", "plan.year", "0"); Check("disabled plans stay silent", due(new DateTime(2027, 1, 20)) == "");
        }
        finally { File.Delete(f); }
    }

    // 更新不能弄丢数据：备份、旧格式、比自己新的格式
    static void Upgrades()
    {
        string root = Path.Combine(Path.GetTempPath(), "winrecap-up-" + Guid.NewGuid().ToString("N")); var s = new Store(root);
        try
        {
            s.Create(); var d = new Day("2026-03-01"); d.App("a.exe", "Secret", "").Hours[9] = 100; s.Save(d); string f = Path.Combine(s.DataDir, "2026-03-01.tsv");
            s.Backup(); Check("nothing to back up before first use", !Directory.Exists(s.BackupDir));
            new Settings(s.SettingsFile).Set("onboarded", "2026-03-01", "future.key", "1"); Check("unknown settings are kept", new Settings(s.SettingsFile).Get("future.key", "") == "1");
            s.Backup(); string b = Directory.GetDirectories(s.BackupDir).Single(); var copy = new Store(b); Check("a backup holds records and settings", copy.Load("2026-03-01").Apps["a.exe"].Hours[9] == 100 && new Settings(copy.SettingsFile).Get("onboarded", "") == "2026-03-01" && File.Exists(copy.HideFile));
            s.PurgeHidden(new HashSet<string> { "a.exe" }); Check("hiding also cleans backups", !File.ReadAllText(Path.Combine(copy.DataDir, "2026-03-01.tsv")).Contains("Secret"));
            foreach (string n in new[] { "2020-01-01_000000", "2020-01-02_000000", "2020-01-03_000000" }) Directory.CreateDirectory(Path.Combine(s.BackupDir, n)); Directory.Delete(b, true); s.Backup(); var left = Directory.GetDirectories(s.BackupDir).Select(Path.GetFileName).OrderBy(x => x).ToList(); Check("only recent backups are kept", left.Count == 3 && left[0] == "2020-01-02_000000");
            string next = "# WinRecap v" + (Day.Format + 1) + "\t2026-03-01\nA\ta.exe\tA\t\t1\t1\t" + string.Join(",", new int[24]) + "\tnew\n"; File.WriteAllText(f, next); s.Save(s.Load("2026-03-01")); s.PurgeHidden(new HashSet<string> { "a.exe" }); Check("files from a newer version are never rewritten", File.ReadAllText(f) == next);
            File.WriteAllBytes(f, new byte[4096]); Check("an unreadable file is set aside", s.Load("2026-03-01").Apps.Count == 0 && File.Exists(f + ".bad"));
            var r = new Store(Path.Combine(root, "restore")); r.Create(); Action<string, double> put = (day, secs) => { var x = new Day(day); x.Hours[9][Day.Active] = secs; x.App("a.exe", "A", "").Hours[9] = secs; r.Save(x); }; Func<string, double> got = day => r.Load(day).Hours[9][Day.Active];
            var uses = new AiUse { Date = "2026-03-01", Tool = "codex", Model = "m", Total = 500 }; Ai.Save(r, new[] { uses }, new DateTime(2026, 3, 1)); put("2026-03-01", 100); put("2026-03-02", 50); new Settings(r.SettingsFile).Set("accent", "green", "done.week", "2026-W09"); r.Backup(); string kept = r.Backups().Single();
            Check("backup names are dates", Store.BackupTime(kept) != null && Store.BackupTime("x") == null);
            File.Delete(Path.Combine(r.DataDir, "2026-03-01.tsv")); put("2026-03-02", 80); put("2026-03-03", 30); Ai.Save(r, new AiUse[0], new DateTime(2026, 3, 9)); new Settings(r.SettingsFile).Set("accent", "rose", "done.week", "2026-W10"); r.AddHidden("a.exe"); r.Restore(kept); var rs = new Settings(r.SettingsFile); DateTime scan; var uu = Ai.Load(r, out scan);
            Check("restore brings back lost days and keeps newer ones", got("2026-03-01") == 100 && got("2026-03-02") == 80 && got("2026-03-03") == 30); Check("restore brings back settings but not run state", rs.Get("accent", "") == "green" && rs.Get("done.week", "") == "2026-W10"); Check("restore never unhides a program", r.Hidden().Contains("a.exe") && !r.Load("2026-03-01").Apps.ContainsKey("a.exe")); Check("restore brings back ai usage and rescans from then", uu.Count == 1 && uu[0].Total == 500 && scan == new DateTime(2026, 3, 1));
            var tidy = new Day("2026-03-01"); foreach (string n in new[] { "searchhost.exe", "openwith.exe", "shellhost.exe", "code.exe" }) { var u = tidy.App(n, n, ""); u.Hours[9] = 10; u.Opens = 1; } tidy.Tidy(new Dictionary<string, string> { { "shellhost.exe", "办公" } });
            Check("system pieces become one entry", tidy.Apps.Count == 3 && tidy.Apps[Day.SystemKey].Hours[9] == 20 && tidy.Apps[Day.SystemKey].Opens == 2 && tidy.Apps.ContainsKey("shellhost.exe") && Category.Of(Day.SystemKey, "", null) == "工具");
            s.DeleteData(); Check("delete also removes backups", Directory.GetDirectories(s.BackupDir).Length == 0 && Directory.GetFiles(s.DataDir).Length == 0);
        }
        finally { Clean(root); }
    }

    // 用本机的假发布页检查更新逻辑，不访问外网
    static void Updates()
    {
        string real = Updater.Base; Check("updates come from the project's own releases", real == "https://github.com/JINGQINLIN/WinRecap/releases/");
        var notes = Change.All(); Check("this version has release notes", notes[0].Version == Installer.Version && notes.All(c => c.Lines.Count > 0)); Check("every note starts with its kind", notes.SelectMany(c => c.Lines).All(l => new[] { "新增：", "改进：", "修复：" }.Any(l.StartsWith))); Check("only unseen notes are shown", Change.Since("0.4.2").All(c => new Version(c.Version) > new Version("0.4.2")) && Change.Since(Installer.Version).Count == 0 && Change.Since("").Count == 1);
        Lang.Only("en"); try { Check("release notes are translated", Change.All().SelectMany(c => c.Lines).All(l => l.All(x => x < 0x3000))); } finally { Lang.Only("zh"); }
        Check("version numbers are strict", Updater.Newer("99.0.0") && !Updater.Newer(Installer.Version) && !Updater.Newer("0.0.1") && !Updater.Newer("99.0") && !Updater.Newer("99.0.0/../x") && !Updater.Newer(null));
        var web = new System.Net.HttpListener(); int port = 0; for (int i = 0; port == 0; i++) try { int p = 20000 + new Random().Next(20000); web.Prefixes.Clear(); web.Prefixes.Add("http://localhost:" + p + "/"); web.Start(); port = p; } catch (System.Net.HttpListenerException) { if (i == 5) throw; web = new System.Net.HttpListener(); }
        byte[] file = { 1, 2, 3 }; string sums = "", where = "tag/v99.0.0"; var asked = new List<string>();
        var loop = new System.Threading.Thread(delegate()
        {
            try
            {
                while (true)
                {
                    var c = web.GetContext(); string u = c.Request.Url.AbsolutePath; lock (asked) asked.Add(c.Request.HttpMethod + " " + u + c.Request.Url.Query); byte[] body = new byte[0];
                    if (u.EndsWith("/latest")) { c.Response.StatusCode = 302; c.Response.RedirectLocation = Updater.Base + where; } else if (u.EndsWith("SHA256SUMS.txt")) body = System.Text.Encoding.UTF8.GetBytes(sums); else if (u.EndsWith("/WinRecap.exe")) body = file; else c.Response.StatusCode = 404;
                    c.Response.OutputStream.Write(body, 0, body.Length); c.Response.Close();
                }
            }
            catch (System.Net.HttpListenerException) { } catch (ObjectDisposedException) { } catch (InvalidOperationException) { }
        }) { IsBackground = true }; loop.Start();
        Func<Action, bool> fails = a => { try { a(); return false; } catch (IOException) { return true; } };
        string root = Path.Combine(Path.GetTempPath(), "winrecap-web-" + Guid.NewGuid().ToString("N")); var s = new Store(root);
        try
        {
            Updater.Base = "http://localhost:" + port + "/x/tree/releases/"; s.Create();
            where = "tag/v99.0.0"; Check("the latest version is read from the redirect", Updater.Check(s) == "99.0.0" && Updater.Available(new Settings(s.SettingsFile)) == "99.0.0");
            sums = new string('0', 64) + "  WinRecap.exe\n"; Check("a wrong checksum is refused", fails(() => Updater.Download("99.0.0"))); sums = ""; Check("a missing checksum is refused", fails(() => Updater.Download("99.0.0")));
            using (var sha = System.Security.Cryptography.SHA256.Create()) sums = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant() + "  WinRecap.exe\r\n"; Check("a file of another version is refused", fails(() => Updater.Download("99.0.0")));
            where = "tag/nightly"; Check("an odd tag is refused", fails(() => Updater.Check(s)));
            Check("requests carry nothing about the user", asked.Count > 0 && asked.All(x => System.Text.RegularExpressions.Regex.IsMatch(x, @"^GET /x/tree/releases/(latest|download/v99\.0\.0/(WinRecap\.exe|SHA256SUMS\.txt))$")));
            web.Stop(); Check("being offline is reported, not fatal", fails(() => Updater.Latest()));
        }
        finally { Updater.Base = real; web.Close(); if (Directory.Exists(root)) Clean(root); }
    }

    // 隐私承诺由测试把关：源码里出现这些能力就算失败
    static void Privacy(string src)
    {
        string net = File.ReadAllText(Path.Combine(src, "Updater.cs")), code = string.Join("\n", Directory.GetFiles(src, "*.cs").Where(f => Path.GetFileName(f) != "Updater.cs").Select(File.ReadAllText)), plain = string.Join("\n", Directory.GetFiles(src, "*.cs").Where(f => Path.GetFileName(f) != "Plus.cs").Select(File.ReadAllText)); // 只有 Updater.cs 可以联网，只有 Plus.cs 可以监听键盘
        Check("only the enhanced mode can listen to the keyboard", !plain.Contains("Usage = 6") && !plain.Contains("Usage = 0x06") && !plain.Contains("Usage = 0x6"));
        Check("system libraries load from System32 only", code.Contains("DefaultDllImportSearchPaths(DllImportSearchPath.System32)")); Check("no program is started by bare name", !System.Text.RegularExpressions.Regex.IsMatch(code, "Process\\.Start\\(\"[a-z]+\\.exe"));
        foreach (string api in new[] { "GetWindowText", "MainWindowTitle", "SetWindowsHookEx", "GetAsyncKeyState", "GetKeyState", "GetKeyboardState", "GetClipboardData", "Clipboard.Get", "CopyFromScreen", "BitBlt", "PrintWindow", "WebClient", "HttpClient", "WebRequest", "TcpClient", "UdpClient", "System.Net.Sockets", "HttpListener", "IAudioCaptureClient", "MediaCapture", "waveIn" })
            Check("source never uses " + api, !code.Contains(api));
        foreach (string api in new[] { "GetRequestStream", ".Method", "Upload", "POST", "LoadRange", "Hidden()", "ReadAllLines" }) Check("the updater never uses " + api, !net.Contains(api));
    }
}
