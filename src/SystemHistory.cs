using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Win32;

namespace WinRecap
{
    class BatteryPeriod { public DateTime Start, End; public double Full, Design, ActiveMin, OnBatteryMin, Energy, Standby, StandbyMin, FullMin; public bool Changed; } // Energy、Standby：使用和待机放出的毫瓦时；FullMin：充满估计能用多久；Changed：换过电池
    class ProgramUse { public string Name, Cat; public int Runs; public double Minutes; }

    // Windows 自己已经留下的记录。只读，不需要管理员权限；任何一项读不到都会跳过。
    class SystemHistory
    {
        public string Os = "", Cpu = "", InstallDate = "";
        public double RamGb;
        public List<BatteryPeriod> Battery = new List<BatteryPeriod>();
        public SortedDictionary<string, double[]> Awake = new SortedDictionary<string, double[]>();
        public int Boots, Standbys, DirtyStops, Updates, Crashes, Hangs, InstallCount;
        public string PowerFrom = "", CrashFrom = "";
        public Dictionary<string, int> CrashBy = new Dictionary<string, int>();
        public SortedDictionary<string, int> Installs = new SortedDictionary<string, int>(); // 按天
        public Dictionary<string, int> FileTypes = new Dictionary<string, int>();
        public int Downloads, Screenshots; public double DownloadGb;
        public List<ProgramUse> Programs = new List<ProgramUse>();
        public int ChargeCap; // 充电上限，0 表示没有发现
        public List<string> Skipped = new List<string>();

        public SortedDictionary<string, SysDay> Daily = new SortedDictionary<string, SysDay>(StringComparer.Ordinal); public HashSet<string> Present = new HashSet<string>(); // 按天的明细；现在还装着的软件
        SysDay On(DateTime t) { string d = t.ToString("yyyy-MM-dd"); SysDay x; if (!Daily.TryGetValue(d, out x)) Daily[d] = x = new SysDay(); return x; }
        // 只读开关机和程序错误，用于每天留存
        public static SystemHistory Events(DateTime from, DateTime to, HashSet<string> hidden) { var s = new SystemHistory(); s.Try("电源事件", delegate { s.ReadPower(from, to); }); s.Try("崩溃记录", delegate { s.ReadCrashes(from, to, hidden); }); return s; }

        public static SystemHistory Read(DateTime from, DateTime to, bool history, bool files, HashSet<string> hidden, Dictionary<string, string> custom)
        {
            var s = new SystemHistory();
            s.Try("系统信息", s.ReadInfo);
            if (history)
            {
                s.Try("电池报告", delegate { s.ReadBattery(from, to); });
                s.Try("电源事件", delegate { s.ReadPower(from, to); });
                s.Try("崩溃记录", delegate { s.ReadCrashes(from, to, hidden); });
                s.Try("软件安装", delegate { s.ReadInstalls(from, to); });
                s.Try("程序使用统计", delegate { s.ReadPrograms(hidden, custom); });
            }
            if (files) s.Try("下载与截图", delegate { s.ReadFiles(from, to); });
            return s;
        }
        void Try(string what, Action a) { try { a(); } catch (Exception e) { Skipped.Add(Lang.Term(what) + " (" + e.GetType().Name + ")"); } }

        void ReadInfo()
        {
            using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            {
                using (var v = k.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    int build; int.TryParse(v.GetValue("CurrentBuild") as string, out build);
                    Os = "Windows " + (build >= 22000 ? "11" : "10") + " " + v.GetValue("DisplayVersion");
                    InstallDate = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(Convert.ToInt64(v.GetValue("InstallDate"))).ToLocalTime().ToString("yyyy-MM-dd");
                }
                using (var c = k.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")) if (c != null) Cpu = (c.GetValue("ProcessorNameString") as string ?? "").Trim();
            }
            RamGb = Math.Round(new Microsoft.VisualBasic.Devices.ComputerInfo().TotalPhysicalMemory / 1073741824.0);
        }

        void ReadBattery(DateTime from, DateTime to)
        {
            string f = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xml");
            try
            {
                string exe = Path.Combine(Environment.SystemDirectory, "powercfg.exe");
                using (var p = Process.Start(new ProcessStartInfo(exe, "/batteryreport /xml /output \"" + f + "\"") { UseShellExecute = false, CreateNoWindow = true }))
                    if (!p.WaitForExit(20000)) { p.Kill(); return; }
                if (File.Exists(f)) { string xml = File.ReadAllText(f); Battery = ParseBattery(xml, from, to); if (to > DateTime.Now.AddDays(-3)) ChargeCap = ParseCap(xml); } // 充电上限只看得出最近几天的
            }
            finally { if (File.Exists(f)) File.Delete(f); } // 原始报告里有电脑名和序列号，用完即删
        }

        public static List<BatteryPeriod> ParseBattery(string xml, DateTime from, DateTime to)
        {
            var doc = new XmlDocument { XmlResolver = null }; doc.LoadXml(xml);
            var r = new List<BatteryPeriod>();
            foreach (XmlElement e in doc.GetElementsByTagName("HistoryEntry"))
            {
                Func<string, double> num = n => { double v; return double.TryParse(e.GetAttribute(n), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; };
                Func<string, double> min = n => { try { return XmlConvert.ToTimeSpan(e.GetAttribute(n)).TotalMinutes; } catch (FormatException) { return 0; } };
                DateTime a, b;
                if (!DateTime.TryParse(e.GetAttribute("LocalStartDate"), CultureInfo.InvariantCulture, DateTimeStyles.None, out a) || !DateTime.TryParse(e.GetAttribute("LocalEndDate"), CultureInfo.InvariantCulture, DateTimeStyles.None, out b)) continue;
                if (a < from || a >= to || b <= a) continue;
                r.Add(new BatteryPeriod { Start = a, End = b, Full = num("FullChargeCapacity"), Design = num("DesignCapacity"), ActiveMin = Math.Min((b - a).TotalMinutes, min("ActiveAcTime") + min("ActiveDcTime")), OnBatteryMin = min("ActiveDcTime"), Energy = num("ActiveDcEnergy"), Standby = num("CsDcEnergy"), StandbyMin = min("CsDcTime"), FullMin = min("EstimatedFullChargeActiveTime"), Changed = e.GetAttribute("BatteryChanged") == "1" });
            }
            return r.OrderBy(x => x.Start).ToList();
        }

        // 插着电却总停在同一个没满的位置，就是开了充电上限。平时多在 60%、80% 附近
        public static int Cap(IEnumerable<KeyValuePair<double, double>> seen)
        {
            var l = seen.Where(x => x.Key > .3 && x.Key <= 1.05 && x.Value > 0).ToList(); double all = l.Sum(x => x.Value); if (all < 6) return 0; double top = l.Max(x => x.Key); if (top > .95 || l.Where(x => x.Key >= top - .03).Sum(x => x.Value) < all * .7) return 0; return Snap(top * 100);
        }
        public static int Snap(double v) { int n = (int)Math.Round(v / 5) * 5; return Math.Abs(v - n) <= 2 ? n : (int)Math.Round(v); }
        public static int ParseCap(string xml)
        {
            var doc = new XmlDocument { XmlResolver = null }; doc.LoadXml(xml); var l = new List<Tuple<DateTime, bool, double>>();
            foreach (XmlElement e in doc.GetElementsByTagName("UsageEntry")) { DateTime t; double c, f; if (DateTime.TryParse(e.GetAttribute("LocalTimestamp"), CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && double.TryParse(e.GetAttribute("ChargeCapacity"), NumberStyles.Float, CultureInfo.InvariantCulture, out c) && double.TryParse(e.GetAttribute("FullChargeCapacity"), NumberStyles.Float, CultureInfo.InvariantCulture, out f) && f > 0) l.Add(Tuple.Create(t, e.GetAttribute("Ac") == "1", c / f)); }
            return Cap(Enumerable.Range(0, Math.Max(0, l.Count - 1)).Where(i => l[i].Item2).Select(i => new KeyValuePair<double, double>(l[i].Item3, Math.Min(48, (l[i + 1].Item1 - l[i].Item1).TotalHours))));
        }

        static IEnumerable<EventRecord> Events(string log, string filter, DateTime start, DateTime stop)
        {
            var from = start.ToUniversalTime().ToString("o"); var to = stop.ToUniversalTime().ToString("o");
            string q = "*[System[(" + filter + ") and TimeCreated[@SystemTime>='" + from + "' and @SystemTime<'" + to + "']]]";
            using (var r = new EventLogReader(new EventLogQuery(log, PathType.LogName, q)))
                for (EventRecord e; (e = r.ReadEvent()) != null; ) using (e) yield return e;
        }

        void ReadPower(DateTime from, DateTime to)
        {
            const string kp = "Provider[@Name='Microsoft-Windows-Kernel-Power'] and ", kg = "Provider[@Name='Microsoft-Windows-Kernel-General'] and ";
            var marks = new List<KeyValuePair<DateTime, bool>>();
            foreach (var e in Events("System", "(" + kp + "(EventID=41 or EventID=42 or EventID=107 or EventID=109 or EventID=506 or EventID=507)) or (" + kg + "(EventID=12 or EventID=13))", from, to))
            {
                if (e.TimeCreated == null) continue;
                DateTime t = e.TimeCreated.Value; int id = e.Id;
                if (PowerFrom == "") PowerFrom = t.ToString("yyyy-MM-dd");
                if (id == 41) { DirtyStops++; On(t).Counts[SysDay.Dirty]++; continue; }
                if (id == 12) { Boots++; On(t).Counts[SysDay.Boots]++; }
                if (id == 42 || id == 506) { Standbys++; On(t).Counts[SysDay.Standbys]++; }
                marks.Add(new KeyValuePair<DateTime, bool>(t, id == 12 || id == 107 || id == 507));
            }
            if (DateTime.Now < to && marks.Count > 0) marks.Add(new KeyValuePair<DateTime, bool>(DateTime.Now, false));
            Awake = AwakeHours(marks); foreach (var d in Awake) On(DateTime.ParseExact(d.Key, "yyyy-MM-dd", CultureInfo.InvariantCulture)).Awake = d.Value;
            Try("系统更新", delegate { foreach (var e in Events("System", "Provider[@Name='Microsoft-Windows-WindowsUpdateClient'] and EventID=19", from, to)) { Updates++; if (e.TimeCreated != null) On(e.TimeCreated.Value).Counts[SysDay.Updates]++; } });
        }

        // true=亮屏或开机，false=待机或关机。超过 20 小时的区间多半是漏记了结束事件，丢弃。
        public static SortedDictionary<string, double[]> AwakeHours(List<KeyValuePair<DateTime, bool>> marks)
        {
            var r = new SortedDictionary<string, double[]>(); DateTime? on = null;
            foreach (var m in marks.OrderBy(x => x.Key))
            {
                if (m.Value) { if (on == null) on = m.Key; continue; }
                if (on == null) continue;
                DateTime t = on.Value, end = m.Key; on = null;
                if ((end - t).TotalHours > 20) continue;
                while (t < end)
                {
                    DateTime next = t.Date.AddHours(t.Hour + 1); if (next > end) next = end;
                    string d = t.ToString("yyyy-MM-dd"); if (!r.ContainsKey(d)) r[d] = new double[24];
                    r[d][t.Hour] = Math.Min(60, r[d][t.Hour] + (next - t).TotalMinutes); t = next;
                }
            }
            return r;
        }

        void ReadCrashes(DateTime from, DateTime to, HashSet<string> hidden)
        {
            foreach (var e in Events("Application", "(Provider[@Name='Application Error'] and EventID=1000) or (Provider[@Name='Application Hang'] and EventID=1002)", from, to))
            {
                if (CrashFrom == "" && e.TimeCreated != null) CrashFrom = e.TimeCreated.Value.ToString("yyyy-MM-dd");
                if (e.Id == 1002) Hangs++; else Crashes++; SysDay day = e.TimeCreated == null ? null : On(e.TimeCreated.Value); if (day != null) day.Counts[e.Id == 1002 ? SysDay.Hangs : SysDay.Crashes]++;
                string n = e.Properties.Count > 0 ? Convert.ToString(e.Properties[0].Value) : ""; if (n == "") continue;
                if (hidden.Contains(n.ToLowerInvariant())) n = "已隐藏";
                int c; CrashBy.TryGetValue(n, out c); CrashBy[n] = c + 1; if (day != null) { day.Failed.TryGetValue(n, out c); day.Failed[n] = c + 1; }
            }
        }

        void ReadInstalls(DateTime from, DateTime to)
        {
            foreach (var x in ListSoftware()) { Present.Add(x.Name); DateTime t; if (DateTime.TryParseExact(x.Installed, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && t >= from && t < to) { int c; Installs.TryGetValue(x.Installed, out c); Installs[x.Installed] = c + 1; InstallCount++; } }
        }
        // “应用和功能”里列出的软件
        public static List<Software> ListSoftware()
        {
            var r = new List<Software>(); var seen = new HashSet<string>(); const string path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
            foreach (var src in new[] { Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry64), Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry32), Tuple.Create(RegistryHive.CurrentUser, RegistryView.Registry64) })
                using (var b = RegistryKey.OpenBaseKey(src.Item1, src.Item2)) using (var k = b.OpenSubKey(path))
                {
                    if (k == null) continue;
                    foreach (string n in k.GetSubKeyNames()) using (var s = k.OpenSubKey(n))
                    {
                        string name = s.GetValue("DisplayName") as string, date = Convert.ToString(s.GetValue("InstallDate")); DateTime t;
                        if (string.IsNullOrEmpty(name) || Convert.ToString(s.GetValue("SystemComponent")) == "1" || s.GetValue("ParentKeyName") != null || !seen.Add(name)) continue;
                        r.Add(new Software { Name = name, Version = Convert.ToString(s.GetValue("DisplayVersion")), Installed = DateTime.TryParseExact(date, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t.ToString("yyyy-MM-dd") : "" });
                    }
                }
            return r;
        }

        static readonly string[][] Types = {
            new[] { "文档", ".pdf.doc.docx.xls.xlsx.ppt.pptx.txt.md.csv.epub.wps.et" }, new[] { "图片", ".jpg.jpeg.png.gif.webp.bmp.svg.heic.psd.avif" }, new[] { "音视频", ".mp4.mkv.mov.avi.mp3.flac.wav.m4a.webm" },
            new[] { "压缩包", ".zip.rar.7z.tar.gz.iso.xz" }, new[] { "安装包", ".exe.msi.msix.apk.appx.msixbundle" } };
        // 只看数量、大小和扩展名；文件名不进入结果
        void ReadFiles(DateTime from, DateTime to)
        {
            string down = Native.KnownFolder("374DE290-123F-4565-9164-39C4925E467B"), shots = Native.KnownFolder("B7BEDE81-DF94-4682-A7D8-57A52620B86F");
            if (down != null && Directory.Exists(down)) foreach (var f in new DirectoryInfo(down).EnumerateFiles().Take(50000))
            {
                if (f.CreationTime < from || f.CreationTime >= to || f.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                Downloads++; DownloadGb += f.Length / 1073741824.0; string e = f.Extension.ToLowerInvariant() + ".", t = "其他";
                foreach (var k in Types) if (e.Length > 1 && (k[1] + ".").Contains(e)) t = k[0];
                int c; FileTypes.TryGetValue(t, out c); FileTypes[t] = c + 1;
            }
            if (shots != null && Directory.Exists(shots)) Screenshots = new DirectoryInfo(shots).EnumerateFiles().Take(50000).Count(f => f.CreationTime >= from && f.CreationTime < to && f.Extension != ".ini");
        }

        public static string Rot13(string s)
        {
            return new string(s.Select(c => c >= 'a' && c <= 'z' ? (char)((c - 'a' + 13) % 26 + 'a') : c >= 'A' && c <= 'Z' ? (char)((c - 'A' + 13) % 26 + 'A') : c).ToArray());
        }

        void ReadPrograms(HashSet<string> hidden, Dictionary<string, string> custom)
        {
            var all = new Dictionary<string, ProgramUse>();
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count"))
            {
                if (k == null) return;
                foreach (string raw in k.GetValueNames())
                {
                    byte[] b = k.GetValue(raw) as byte[]; string p = Rot13(raw);
                    if (b == null || b.Length < 68 || p.StartsWith("UEME_")) continue;
                    int runs = BitConverter.ToInt32(b, 4); double min = BitConverter.ToUInt32(b, 12) / 60000.0;
                    if (runs <= 0 && min < 1 || runs < 0 || runs > 1000000) continue;
                    Match m = Regex.Match(p, @"^(\{[0-9A-Fa-f-]+\})(\\.*)$"); if (m.Success) p = (Native.KnownFolder(m.Groups[1].Value) ?? "") + m.Groups[2].Value;
                    string key, name;
                    if (p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { key = Path.GetFileName(p).ToLowerInvariant(); name = Category.FriendlyName(p); }
                    else { name = p.Split('!')[0].Split('\\').Last(); int u = name.IndexOf('_'); if (u > 0) name = name.Substring(0, u); name = name.Split('.').Last(); key = name.ToLowerInvariant() + ".exe"; }
                    if (name == "") continue;
                    bool hide = hidden.Contains(key); if (hide) { key = Day.HiddenKey; name = "已隐藏"; }
                    ProgramUse x; if (!all.TryGetValue(key, out x)) all[key] = x = new ProgramUse { Name = name, Cat = Category.Of(key, Category.HintOf(p), custom) };
                    x.Runs += runs; x.Minutes += min;
                }
            }
            Programs = all.Values.OrderByDescending(x => x.Minutes).ThenByDescending(x => x.Runs).ToList();
        }
    }
}
