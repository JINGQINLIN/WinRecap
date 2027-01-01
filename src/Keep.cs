using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace WinRecap
{
    // 系统日志里的一天
    class SysDay
    {
        public double[] Counts = new double[6]; public double[] Awake; public Dictionary<string, int> Failed = new Dictionary<string, int>();
        public const int Boots = 0, Standbys = 1, Dirty = 2, Updates = 3, Crashes = 4, Hangs = 5;
        // 日志会从头被清掉，同一天再读只会更少，所以每项取大的
        public void Merge(SysDay o)
        {
            for (int i = 0; i < 6; i++) Counts[i] = Math.Max(Counts[i], o.Counts[i]); if (o.Awake != null) Awake = Awake == null ? o.Awake.ToArray() : Awake.Select((v, h) => Math.Max(v, o.Awake[h])).ToArray();
            foreach (var f in o.Failed) { int n; Failed.TryGetValue(f.Key, out n); Failed[f.Key] = Math.Max(n, f.Value); }
        }
    }
    class Software { public string Name, Version = "", Installed = "", First = "", Last = ""; public int Changes; }

    // Windows 的日志只留几周，这里每天抄一份下来，年底才有完整的一年
    class SysLog
    {
        public SortedDictionary<string, SysDay> Days = new SortedDictionary<string, SysDay>(StringComparer.Ordinal); public Dictionary<string, Software> Soft = new Dictionary<string, Software>(); public string PowerFrom = "", CrashFrom = "";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string FileOf(Store s) { return Path.Combine(s.DataDir, "system.tsv"); }
        static string Clean(string s) { return new string((s ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim(); }
        public static string Early(string a, string b) { return a == "" ? b : b == "" || string.CompareOrdinal(a, b) < 0 ? a : b; }
        public SysDay Of(string date) { SysDay d; if (!Days.TryGetValue(date, out d)) Days[date] = d = new SysDay(); return d; }

        public static SysLog Load(Store s)
        {
            var r = new SysLog(); if (!File.Exists(FileOf(s))) return r; DateTime t; double v;
            foreach (string l in File.ReadAllLines(FileOf(s), Encoding.UTF8))
            {
                string[] f = l.Split('\t'); Func<string, bool> date = x => DateTime.TryParseExact(x, "yyyy-MM-dd", Inv, DateTimeStyles.None, out t); Func<string, double> num = x => double.TryParse(x, NumberStyles.Float, Inv, out v) && v >= 0 && v < 1e9 ? v : 0;
                if (f[0] == "S" && f.Length == 8 && date(f[1])) r.Of(f[1]).Counts = f.Skip(2).Select(num).ToArray();
                else if (f[0] == "A" && f.Length == 3 && date(f[1])) { var h = f[2].Split(','); if (h.Length == 24) r.Of(f[1]).Awake = h.Select(x => Math.Min(60, num(x))).ToArray(); }
                else if (f[0] == "E" && f.Length == 4 && date(f[1])) r.Of(f[1]).Failed[f[2]] = (int)num(f[3]);
                else if (f[0] == "F" && f.Length == 3 && date(f[2])) { if (f[1] == "power") r.PowerFrom = f[2]; else if (f[1] == "crash") r.CrashFrom = f[2]; }
                else if (f[0] == "N" && f.Length == 7 && f[1] != "") r.Soft[f[1]] = new Software { Name = f[1], Installed = f[2], First = f[3], Last = f[4], Version = f[5], Changes = (int)num(f[6]) };
            }
            return r;
        }
        public void Save(Store s)
        {
            var sb = new StringBuilder("# S 日期 开机 待机 意外断电 系统更新 崩溃 卡死\n# A 日期 24小时亮屏分钟\n# E 日期 出错的程序 次数\n# F 记录起点\n# N 软件 安装日期 首次看到 最后看到 版本 版本变化次数\n");
            if (PowerFrom != "") sb.Append("F\tpower\t" + PowerFrom + "\n"); if (CrashFrom != "") sb.Append("F\tcrash\t" + CrashFrom + "\n");
            foreach (var d in Days)
            {
                if (d.Value.Counts.Any(v => v > 0)) sb.Append("S\t" + d.Key + "\t" + string.Join("\t", d.Value.Counts.Select(v => v.ToString("0", Inv))) + "\n"); if (d.Value.Awake != null) sb.Append("A\t" + d.Key + "\t" + string.Join(",", d.Value.Awake.Select(v => v.ToString("0.#", Inv))) + "\n");
                foreach (var f in d.Value.Failed) sb.Append("E\t" + d.Key + "\t" + Clean(f.Key) + "\t" + f.Value + "\n");
            }
            foreach (var n in Soft.Values.OrderBy(n => n.First, StringComparer.Ordinal).ThenBy(n => n.Name, StringComparer.Ordinal)) sb.Append("N\t" + string.Join("\t", Clean(n.Name), n.Installed, n.First, n.Last, Clean(n.Version), n.Changes) + "\n");
            string tmp = FileOf(s) + ".tmp"; Store.WriteThrough(tmp, sb.ToString()); Store.Swap(tmp, FileOf(s));
        }

        // 卸载的软件不再出现，它的“最后看到”就停在那一天
        public void See(IEnumerable<Software> now, string date)
        {
            foreach (var n in now) { string name = Clean(n.Name), ver = Clean(n.Version); Software o; if (name == "") continue; if (!Soft.TryGetValue(name, out o)) Soft[name] = o = new Software { Name = name, First = date, Version = ver }; if (o.Version != ver) { o.Changes++; o.Version = ver; } if (n.Installed != "") o.Installed = n.Installed; o.Last = date; }
        }
        public void Take(SystemHistory h) { foreach (var d in h.Daily) Of(d.Key).Merge(d.Value); PowerFrom = Early(PowerFrom, h.PowerFrom); CrashFrom = Early(CrashFrom, h.CrashFrom); }
        public bool Hide(ICollection<string> keys)
        {
            bool any = false; foreach (var d in Days.Values) foreach (string k in d.Failed.Keys.Where(k => keys.Contains(k.ToLowerInvariant())).ToList()) { int n; d.Failed.TryGetValue("已隐藏", out n); d.Failed["已隐藏"] = n + d.Failed[k]; d.Failed.Remove(k); any = true; } return any;
        }
        public static void Purge(Store s, ICollection<string> keys) { if (!File.Exists(FileOf(s))) return; var l = Load(s); if (l.Hide(keys)) l.Save(s); }
        public static void Restore(Store from, Store to)
        {
            if (!File.Exists(FileOf(from))) return; var a = Load(to); var b = Load(from); foreach (var d in b.Days) a.Of(d.Key).Merge(d.Value); a.PowerFrom = Early(a.PowerFrom, b.PowerFrom); a.CrashFrom = Early(a.CrashFrom, b.CrashFrom);
            foreach (var n in b.Soft.Values) { Software o; if (!a.Soft.TryGetValue(n.Name, out o)) a.Soft[n.Name] = n; else { o.First = Early(o.First, n.First); o.Changes = Math.Max(o.Changes, n.Changes); } } a.Save(to);
        }

        // 第一次把日志里剩下的全部抄下来，之后只读最近几天。用户删除过记录的，不再抄删除以前的
        public static void Run(Store s, DateTime now)
        {
            DiskLog.Background(); var set = new Settings(s.SettingsFile); var log = Load(s); DateTime from = log.Days.Count == 0 ? now.Date.AddYears(-1) : DateTime.ParseExact(log.Days.Keys.Last(), "yyyy-MM-dd", Inv).AddDays(-2); long ticks;
            if (long.TryParse(set.Get("wiped", ""), out ticks) && ticks > 0 && ticks < DateTime.MaxValue.Ticks) { DateTime cut = new DateTime(ticks, DateTimeKind.Utc).ToLocalTime(); if (cut > from) from = cut; }
            var h = SystemHistory.Events(from, now.AddMinutes(1), s.Hidden()); var soft = SystemHistory.ListSoftware(); log = Load(s); log.Take(h); if (soft.Count > 0) log.See(soft, now.ToString("yyyy-MM-dd")); if (new Settings(s.SettingsFile).Get("wiped", "") == set.Get("wiped", "")) log.Save(s); // 期间用户可能删除了全部记录
        }

        // 报告里把抄下来的和现读的合在一起
        public void Fill(SystemHistory h, DateTime from, DateTime to)
        {
            string a = from.ToString("yyyy-MM-dd"), b = to.ToString("yyyy-MM-dd"); Func<string, bool> inside = d => string.CompareOrdinal(d, a) >= 0 && string.CompareOrdinal(d, b) < 0; var all = new SortedDictionary<string, SysDay>(StringComparer.Ordinal);
            foreach (var d in Days.Concat(h.Daily).Where(d => inside(d.Key))) { SysDay x; if (!all.TryGetValue(d.Key, out x)) all[d.Key] = x = new SysDay(); x.Merge(d.Value); }
            Func<int, int> sum = i => (int)all.Values.Sum(d => d.Counts[i]); h.Boots = sum(0); h.Standbys = sum(1); h.DirtyStops = sum(2); h.Updates = sum(3); h.Crashes = sum(4); h.Hangs = sum(5); foreach (var d in all) if (d.Value.Awake != null) h.Awake[d.Key] = d.Value.Awake;
            h.CrashBy = all.Values.SelectMany(d => d.Failed).GroupBy(f => f.Key).ToDictionary(g => g.Key, g => g.Sum(f => f.Value)); h.PowerFrom = Early(PowerFrom, h.PowerFrom); h.CrashFrom = Early(CrashFrom, h.CrashFrom);
            foreach (var n in Soft.Values) if (n.Installed != "" && inside(n.Installed) && !h.Present.Contains(n.Name)) { int c; h.Installs.TryGetValue(n.Installed, out c); h.Installs[n.Installed] = c + 1; h.InstallCount++; } // 装过又卸掉的
        }
    }

    // 显卡平均占用。计数器给出的是两次读取之间的平均值，所以一分钟读一次就够
    class GpuMeter
    {
        PerfReader reader; double[] got; int busy; DateTime asked = DateTime.MinValue;
        public void Look(Day day, int hour, DateTime utc, bool skip)
        {
            double[] v = System.Threading.Interlocked.Exchange(ref got, null); if (v != null) { day.Hourly("gpu.sum")[hour] += v[0] * v[1]; day.Hourly("gpu.secs")[hour] += v[1]; double[] m = day.Hourly("gpu.max"); m[hour] = Math.Max(m[hour], v[0]); }
            if (skip) { asked = DateTime.MinValue; return; } double gap = (utc - asked).TotalSeconds; if (gap >= 0 && gap < 60 || System.Threading.Interlocked.Exchange(ref busy, 1) == 1) return; asked = utc; bool use = gap >= 0 && gap < 120;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { if (reader == null) { reader = new PerfReader(true); return; } double p = reader.GpuBusy(); if (use && p >= 0) System.Threading.Interlocked.Exchange(ref got, new[] { p, gap }); } catch (Exception) { } finally { System.Threading.Interlocked.Exchange(ref busy, 0); } });
        }
    }

    // 每次停留多久：同一个程序连续用了多长时间才换。中间闪过的系统界面不算打断
    class StayWatch
    {
        public static readonly double[] Steps = { 10, 30, 60, 300, 900, 3600 }; string app; double secs;
        public void Look(Day day, string key, int hour, double dt) { if (key == null || Category.SystemParts.Contains(key)) return; if (key != app) { End(day, hour); app = key; } secs += dt; }
        public void End(Day day, int hour) { if (app != null && secs > 0) { int i = 0; while (i < Steps.Length && secs >= Steps[i]) i++; day.Hourly("stay." + i)[hour]++; } app = null; secs = 0; }
    }
}
