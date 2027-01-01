using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace WinRecap
{
    class AppUse
    {
        public string Name = "", Hint = "";
        public int Opens;
        public double Longest;
        public double[] Hours = new double[24];
        public void Add(AppUse o)
        {
            Opens += o.Opens; Longest = Math.Max(Longest, o.Longest);
            for (int h = 0; h < 24; h++) Hours[h] += o.Hours[h];
        }
    }

    // 一天的汇总。只有按小时的合计，没有逐条的时间线。
    class Day
    {
        public const int Active = 0, Idle = 1, Switches = 2, Clicks = 3, Wheel = 4, Meters = 5, Copies = 6, Down = 7, Up = 8, Battery = 9, Sound = 10, Volume = 11, Mic = 12, Cam = 13, Cpu = 14, Mem = 15, LoadSecs = 16, Screens = 17, Usb = 18, Watch = 19, Fields = 20, MinFields = 10;
        public const string HiddenKey = "(hidden)", SystemKey = "(system)";
        // 数据格式版本。旧列的含义和数量不能改，新数据用新的行类型；改了就加一，旧程序遇到更高的版本不会写入
        public const int Format = 3;
        public int ReadFormat = Format;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public string Date = "", First = "", Last = "", Late = "";
        public int Unlocks;
        public double[][] Hours = Enumerable.Range(0, 24).Select(i => new double[Fields]).ToArray();
        public Dictionary<string, AppUse> Apps = new Dictionary<string, AppUse>();

        // 第 3 版新增。X：任意名称的 24 小时数值，名称以 .max 结尾的取最大，其余累加；P：两个程序之间来回切换的次数；R：程序的处理器秒数和发声秒数
        public Dictionary<string, double[]> Extra = new Dictionary<string, double[]>(), Load = new Dictionary<string, double[]>(); public Dictionary<string, int> Pairs = new Dictionary<string, int>(); public Dictionary<string, double[]> Stuck = new Dictionary<string, double[]>(); // W：程序的系统转圈秒数、未响应秒数、未响应次数
        // L：各程序的窗口按寿命分七档的个数和最长寿命；T：程序的窗口占满屏幕的秒数和其余停留位置，程序后面的 1 表示主屏幕；C：处理器各核心的能效等级、线程数、忙碌秒数和总秒数
        // I：各程序里的点击、滚动、复制次数和鼠标米数；U：各程序的内存峰值 MB、读取和写入 MB（含网络和管道）
        public Dictionary<string, double[]> Hands = new Dictionary<string, double[]>(), Usage = new Dictionary<string, double[]>();
        public Dictionary<string, double[]> Life = new Dictionary<string, double[]>(); public Dictionary<string, Land> Lands = new Dictionary<string, Land>(); public SortedDictionary<int, Core> Cores = new SortedDictionary<int, Core>();
        public string FirstApp = "", LastApp = ""; public List<string> Unknown = new List<string>(); // 不认识的行原样写回

        public Day(string date) { Date = date; }
        public double[] Hourly(string key) { double[] v; if (!Extra.TryGetValue(key, out v)) Extra[key] = v = new double[24]; return v; }
        public double Sum(string key) { double[] v; return !Extra.TryGetValue(key, out v) ? 0 : key.EndsWith(".max") ? v.Max() : v.Sum(); }
        public double[] LoadOf(string key) { double[] v; if (!Load.TryGetValue(key, out v)) Load[key] = v = new double[2]; return v; }
        public double[] StuckOf(string key) { double[] v; if (!Stuck.TryGetValue(key, out v)) Stuck[key] = v = new double[3]; return v; }
        static double[] Get(Dictionary<string, double[]> d, string key, int n) { double[] v; if (!d.TryGetValue(key, out v)) d[key] = v = new double[n]; return v; }
        public double[] HandsOf(string key) { return Get(Hands, key, 4); }
        public double[] UsageOf(string key) { return Get(Usage, key, 3); }
        public double[] LifeOf(string key) { double[] v; if (!Life.TryGetValue(key, out v)) Life[key] = v = new double[8]; return v; }
        public Land LandOf(string key, bool main) { Land v; key += main ? "\t1" : "\t0"; if (!Lands.TryGetValue(key, out v)) Lands[key] = v = new Land(); return v; }
        public Core CoreOf(int i) { Core v; if (!Cores.TryGetValue(i, out v)) Cores[i] = v = new Core(); return v; }
        public void Pair(string a, string b) { string k = string.CompareOrdinal(a, b) < 0 ? a + "\t" + b : b + "\t" + a; int n; Pairs.TryGetValue(k, out n); Pairs[k] = n + 1; }

        public void Touch(DateTime t)
        {
            string s = t.ToString("HH:mm", Inv);
            if (t.Hour < 5) Late = s; else { if (First == "") First = s; Last = s; }
        }

        public AppUse App(string key, string name, string hint)
        {
            AppUse a;
            if (!Apps.TryGetValue(key, out a)) Apps[key] = a = new AppUse { Name = name, Hint = hint };
            return a;
        }

        // 显示时把零碎的系统程序并成一项；文件里仍是原样。用户自己分过类的不动
        public void Tidy(IDictionary<string, string> custom)
        {
            foreach (string k in Apps.Keys.Where(k => Category.SystemParts.Contains(k) && !custom.ContainsKey(k)).ToList()) { AppUse a = Apps[k]; Apps.Remove(k); App(SystemKey, "系统组件", "").Add(a); }
        }

        // 把指定程序并入“已隐藏”，名称不再保留
        public bool Hide(ICollection<string> keys)
        {
            bool changed = false;
            foreach (string k in Apps.Keys.Where(keys.Contains).ToList())
            {
                AppUse a = Apps[k]; Apps.Remove(k); App(HiddenKey, "已隐藏", "").Add(a); changed = true;
            }
            foreach (string k in Pairs.Keys.Where(k => k.Split('\t').Any(keys.Contains)).ToList()) { Pairs.Remove(k); changed = true; }
            foreach (string k in Load.Keys.Where(keys.Contains).ToList()) { Load.Remove(k); changed = true; }
            foreach (string k in Stuck.Keys.Where(keys.Contains).ToList()) { Stuck.Remove(k); changed = true; }
            foreach (var m in new[] { Hands, Usage }) foreach (string k in m.Keys.Where(keys.Contains).ToList()) { m.Remove(k); changed = true; }
            foreach (string k in Life.Keys.Where(keys.Contains).ToList()) { Life.Remove(k); changed = true; }
            foreach (string k in Lands.Keys.Where(k => keys.Contains(k.Split('\t')[0])).ToList()) { Lands.Remove(k); changed = true; }
            if (keys.Contains(FirstApp)) { FirstApp = ""; changed = true; } if (keys.Contains(LastApp)) { LastApp = ""; changed = true; }
            return changed;
        }

        static string Clean(string s) { return new string((s ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim(); }
        static string N(double v) { return Math.Round(v, 2).ToString("0.##", Inv); }
        static double P(string s)
        {
            double v; return double.TryParse(s, NumberStyles.Float, Inv, out v) && v >= 0 && !double.IsInfinity(v) ? v : 0;
        }

        public string Serialize()
        {
            var sb = new StringBuilder("# WinRecap v" + Format + "\t" + Date + "\n# H 小时 活跃秒 空闲秒 切换 点击 滚轮 鼠标米 复制 下载MB 上传MB 电池秒 有声秒 音量累计 麦克风秒 摄像头秒 处理器累计 内存累计 负载秒 外接屏秒 U盘次数 全屏观看秒\n# A 程序 名称 提示 打开次数 最长连续秒 24小时活跃秒\n");
            sb.Append("M\tfirst\t" + First + "\nM\tlast\t" + Last + "\nM\tlate\t" + Late + "\nM\tunlocks\t" + Unlocks + "\n");
            for (int h = 0; h < 24; h++) if (Hours[h].Any(v => v > 0)) sb.Append("H\t" + h + "\t" + string.Join("\t", Hours[h].Select(N)) + "\n");
            foreach (var a in Apps.OrderByDescending(x => x.Value.Hours.Sum()))
                sb.Append("A\t" + Clean(a.Key) + "\t" + Clean(a.Value.Name) + "\t" + a.Value.Hint + "\t" + a.Value.Opens + "\t" + N(a.Value.Longest) + "\t" + string.Join(",", a.Value.Hours.Select(N)) + "\n");
            if (FirstApp != "") sb.Append("M\tfirstapp\t" + Clean(FirstApp) + "\n"); if (LastApp != "") sb.Append("M\tlastapp\t" + Clean(LastApp) + "\n");
            foreach (var x in Extra.OrderBy(x => x.Key, StringComparer.Ordinal)) if (x.Value.Any(v => v > 0)) sb.Append("X\t" + Clean(x.Key) + "\t" + string.Join(",", x.Value.Select(N)) + "\n");
            foreach (var p in Pairs.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal).Take(40)) sb.Append("P\t" + p.Key + "\t" + p.Value + "\n");
            foreach (var l in Load.Where(l => l.Value[0] >= 20 || l.Value[1] >= 5).OrderByDescending(l => l.Value[0] + l.Value[1]).Take(40)) sb.Append("R\t" + Clean(l.Key) + "\t" + N(l.Value[0]) + "\t" + N(l.Value[1]) + "\n");
            foreach (var l in Stuck.Where(l => l.Value.Any(v => v > 0)).OrderByDescending(l => l.Value.Sum())) sb.Append("W\t" + Clean(l.Key) + "\t" + string.Join("\t", l.Value.Select(N)) + "\n");
            foreach (var l in Life.Where(l => l.Value.Any(v => v > 0)).OrderByDescending(l => l.Value.Take(7).Sum())) sb.Append("L\t" + Clean(l.Key) + "\t" + string.Join("\t", l.Value.Select(N)) + "\n");
            foreach (var l in Lands.Where(l => l.Value.Full + l.Value.Spots.Values.Sum() >= 30).OrderByDescending(l => l.Value.Full + l.Value.Spots.Values.Sum()).Take(16)) sb.Append("T\t" + l.Key + "\t" + N(l.Value.Full) + "\t" + string.Join(";", l.Value.Spots.OrderByDescending(x => x.Value).Take(12).Select(x => x.Key + ":" + N(x.Value))) + "\n");
            foreach (var l in Hands.Where(l => l.Value.Any(v => v >= 1)).OrderByDescending(l => l.Value[0]).Take(40)) sb.Append("I\t" + Clean(l.Key) + "\t" + string.Join("\t", l.Value.Select(N)) + "\n");
            foreach (var l in Usage.Where(l => l.Value[0] >= 50 || l.Value[1] + l.Value[2] >= 50).OrderByDescending(l => l.Value[0] + (l.Value[1] + l.Value[2]) / 10).Take(40)) sb.Append("U\t" + Clean(l.Key) + "\t" + string.Join("\t", l.Value.Select(v => v.ToString("0", Inv))) + "\n");
            foreach (var c in Cores) sb.Append("C\t" + c.Key + "\t" + c.Value.Class + "\t" + c.Value.Threads + "\t" + N(c.Value.Busy) + "\t" + N(c.Value.Total) + "\n");
            foreach (string u in Unknown) sb.Append(u + "\n");
            return sb.ToString();
        }

        public static Day Parse(string date, IEnumerable<string> lines)
        {
            var d = new Day(date);
            foreach (string line in lines)
            {
                string[] f = line.Split('\t'); int h, v0;
                if (f[0].StartsWith("# WinRecap v")) { if (int.TryParse(f[0].Substring(12), out v0)) d.ReadFormat = v0; continue; }
                if (f[0] == "M" && f.Length == 3)
                {
                    if (f[1] == "unlocks") d.Unlocks = (int)Math.Min(P(f[2]), 1e6); else if (f[1] == "firstapp") d.FirstApp = f[2]; else if (f[1] == "lastapp") d.LastApp = f[2];
                    DateTime t; if (!DateTime.TryParseExact(f[2], "HH:mm", Inv, DateTimeStyles.None, out t)) continue;
                    if (f[1] == "first") d.First = f[2]; else if (f[1] == "last") d.Last = f[2]; else if (f[1] == "late") d.Late = f[2];
                }
                else if (f[0] == "H" && f.Length >= 2 + MinFields && int.TryParse(f[1], out h) && h >= 0 && h < 24)
                    for (int i = 0; i < Math.Min(Fields, f.Length - 2); i++) d.Hours[h][i] = P(f[i + 2]);
                else if (f[0] == "A" && f.Length == 7)
                {
                    string[] v = f[6].Split(','); if (v.Length != 24) continue;
                    d.Apps[f[1]] = new AppUse { Name = f[2], Hint = f[3], Opens = (int)Math.Min(P(f[4]), 1e6), Longest = P(f[5]), Hours = v.Select(P).ToArray() };
                }
                // breaks、headset、chip 不够准，已经不用
                else if (f[0] == "X" && f.Length == 3 && f[1] != "breaks" && f[1] != "headset" && f[1] != "chip") { string[] v = f[2].Split(','); if (v.Length == 24) d.Extra[f[1]] = v.Select(P).ToArray(); }
                else if (f[0] == "P" && f.Length == 4) d.Pairs[f[1] + "\t" + f[2]] = (int)Math.Min(P(f[3]), 1e6);
                else if (f[0] == "W" && f.Length == 5) d.Stuck[f[1]] = new[] { P(f[2]), P(f[3]), P(f[4]) };
                else if (f[0] == "R" && f.Length == 4) d.Load[f[1]] = new[] { P(f[2]), P(f[3]) };
                else if (f[0] == "I" && f.Length == 6) d.Hands[f[1]] = f.Skip(2).Select(P).ToArray();
                else if (f[0] == "U" && f.Length == 5) d.Usage[f[1]] = f.Skip(2).Select(P).ToArray();
                else if (f[0] == "L" && f.Length == 10) d.Life[f[1]] = f.Skip(2).Select(P).ToArray();
                else if (f[0] == "T" && f.Length == 5) { var l = new Land { Full = P(f[3]) }; foreach (string s in f[4].Split(';')) { string[] x = s.Split(':'), q = x[0].Split(','); if (x.Length == 2 && q.Length == 4 && q.All(n => int.TryParse(n, out h) && h >= 0 && h <= Land.W)) l.Spots[x[0]] = P(x[1]); } d.Lands[f[1] + "\t" + (f[2] == "1" ? "1" : "0")] = l; }
                else if (f[0] == "C" && f.Length == 6 && int.TryParse(f[1], out h) && h >= 0 && h < 1024) d.Cores[h] = new Core { Class = (int)Math.Min(P(f[2]), 255), Threads = (int)Math.Min(P(f[3]), 64), Busy = P(f[4]), Total = P(f[5]) };
                else if (f[0].Length == 1 && "MHAXPRWLTCIU".IndexOf(f[0][0]) < 0 && char.IsUpper(f[0][0])) d.Unknown.Add(line);
            }
            return d;
        }
    }

    partial class Store
    {
        public readonly string Root, DataDir;
        public string HideFile { get { return Pick("隐藏名单.txt", "hidden.txt"); } }
        public string CategoryFile { get { return Pick("自定义分类.txt", "categories.txt"); } }
        public string ReportDir { get { return Pick("报告", "Reports"); } }
        // 文件名按首次使用时的语言定，之后切换语言也沿用
        string Pick(string zh, string en) { string a = Path.Combine(Root, zh), b = Path.Combine(Root, en); return File.Exists(a) || Directory.Exists(a) ? a : File.Exists(b) || Directory.Exists(b) || Lang.En ? b : a; }
        public string SettingsFile { get { return Path.Combine(Root, "settings.ini"); } }

        public Store(string root)
        {
            Root = Path.GetFullPath(root); if (Root.Length > 3) Root = Root.TrimEnd('\\', '/'); DataDir = Path.Combine(Root, "data");
        }

        // 只允许当前用户、系统和管理员访问，放到其他盘也一样
        public void Create()
        {
            if (!Directory.Exists(Root))
            {
                var acl = new DirectorySecurity(); acl.SetAccessRuleProtection(true, false);
                foreach (var id in new IdentityReference[] { WindowsIdentity.GetCurrent().User, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null) })
                    acl.AddAccessRule(new FileSystemAccessRule(id, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                Directory.CreateDirectory(Root, acl);
            }
            Directory.CreateDirectory(DataDir);
            if (!File.Exists(HideFile)) File.WriteAllText(HideFile, Lang.T("# 每行一个程序文件名，例如 game.exe。保存后一分钟内生效，历史记录里的名称也会一并抹去。\r\n", "# One program file name per line, such as game.exe. Takes effect within a minute and also removes the name from past records.\r\n"), Encoding.UTF8);
            if (!File.Exists(CategoryFile)) File.WriteAllText(CategoryFile, Lang.T("# 每行一条：程序文件名=分类\r\n# 可用分类：开发 浏览 沟通 办公 创作 影音 游戏 工具 其他\r\n# 例如 myapp.exe=办公\r\n", "# One per line: program file name=category\r\n# Categories: Development, Browsing, Communication, Office, Creative, Media, Games, Utilities, Other\r\n# For example myapp.exe=Office\r\n"), Encoding.UTF8);
        }

        static IEnumerable<string> Lines(string file)
        {
            return File.Exists(file) ? File.ReadAllLines(file).Select(l => l.Trim()).Where(l => l != "" && !l.StartsWith("#")) : new string[0];
        }
        public HashSet<string> Hidden() { return new HashSet<string>(Lines(HideFile).Select(l => l.ToLowerInvariant())); }
        public Dictionary<string, string> Categories()
        {
            var r = new Dictionary<string, string>();
            foreach (string l in Lines(CategoryFile)) { int i = l.LastIndexOf('='); if (i > 0) r[l.Substring(0, i).Trim().ToLowerInvariant()] = Lang.Back(l.Substring(i + 1).Trim()); }
            return r;
        }

        string FileOf(string date) { return Path.Combine(DataDir, date + ".tsv"); }
        public Day Load(string date)
        {
            string f = FileOf(date); string[] l = File.Exists(f) ? File.ReadAllLines(f, Encoding.UTF8) : new string[0];
            if (l.Length > 0 && !l.Any(x => x.StartsWith("#") || x.StartsWith("H\t") || x.StartsWith("M\t") || x.StartsWith("A\t"))) try { File.Copy(f, f + ".bad", true); } catch (IOException) { } catch (UnauthorizedAccessException) { } // 整个文件都读不懂，留一份再继续
            return Day.Parse(date, l);
        }

        // 先写临时文件再替换，断电也不会留下半个文件
        public void Save(Day d)
        {
            if (d.ReadFormat > Day.Format) return; // 由更新的版本写入，覆盖会丢数据
            string f = FileOf(d.Date), tmp = f + ".tmp";
            WriteThrough(tmp, d.Serialize());
            Swap(tmp, f);
        }
        // 确认写进磁盘再替换，否则断电后可能只剩一个空文件
        public static void WriteThrough(string file, string text) { byte[] b = new UTF8Encoding(false).GetBytes(text); using (var s = new FileStream(file, FileMode.Create, FileAccess.Write)) { s.Write(b, 0, b.Length); s.Flush(true); } }
        public static void Swap(string tmp, string f) { Retry(delegate { if (File.Exists(f)) File.Replace(tmp, f, null); else File.Move(tmp, f); }); }
        // 杀毒软件等会短暂占用刚写完的文件，稍等再试
        public static void Retry(Action a) { for (int i = 0; ; i++) try { a(); return; } catch (IOException) { if (i == 5) throw; System.Threading.Thread.Sleep(50); } }

        public List<Day> LoadRange(DateTime from, DateTime to)
        {
            var r = new List<Day>(); if (!Directory.Exists(DataDir)) return r;
            foreach (string f in Directory.GetFiles(DataDir, "*.tsv").OrderBy(x => x))
            {
                string n = Path.GetFileNameWithoutExtension(f); DateTime t;
                if (DateTime.TryParseExact(n, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && t >= from && t < to) r.Add(Load(n));
            }
            return r;
        }

        public void PurgeHidden(HashSet<string> hidden) { foreach (Day d in LoadRange(DateTime.MinValue, DateTime.MaxValue)) if (d.Hide(hidden)) Save(d); PurgePlus(hidden); SysLog.Purge(this, hidden); foreach (string b in Backups()) new Store(b).PurgeHidden(hidden); }
        public void AddHidden(string exe) { if (!Hidden().Contains(exe)) File.AppendAllText(HideFile, exe + "\r\n", Encoding.UTF8); }
        public void RemoveHidden(string exe) { File.WriteAllLines(HideFile, File.ReadAllLines(HideFile).Where(l => l.Trim().ToLowerInvariant() != exe), Encoding.UTF8); }
        public void DeleteData() { foreach (string f in Directory.GetFiles(DataDir, "*.tsv*")) { string one = f; Retry(delegate { File.Delete(one); }); } if (Directory.Exists(PlusDir)) Retry(delegate { Directory.Delete(PlusDir, true); }); foreach (string b in Backups()) { string one = b; Retry(delegate { Directory.Delete(one, true); }); } }

        // ---------- 备份 ----------
        // 更新前留一份记录和设置，目录结构和数据目录相同，复制回去就能恢复。隐藏程序和删除记录时，备份里的也一起处理
        const int KeepBackups = 3;
        public string BackupDir { get { return Pick("备份", "Backups"); } }
        public List<string> Backups() { return Directory.Exists(BackupDir) ? Directory.GetDirectories(BackupDir).OrderBy(x => x, StringComparer.Ordinal).ToList() : new List<string>(); }
        public void Backup(string keep = null)
        {
            if (!File.Exists(SettingsFile) || !Directory.Exists(DataDir)) return; // 还没开始用
            string to = Path.Combine(BackupDir, DateTime.Now.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture)), tmp = to + ".tmp"; Directory.CreateDirectory(Path.Combine(tmp, "data"));
            foreach (string f in new[] { SettingsFile, HideFile, CategoryFile }.Where(File.Exists)) File.Copy(f, Path.Combine(tmp, Path.GetFileName(f)), true);
            foreach (string f in Directory.GetFiles(DataDir, "*.tsv")) File.Copy(f, Path.Combine(tmp, "data", Path.GetFileName(f)), true);
            CopyPlus(Path.Combine(tmp, "data"), true); if (Directory.Exists(to)) Directory.Delete(to, true); Directory.Move(tmp, to);
            var all = Backups(); foreach (string b in all.Take(all.Count - KeepBackups).Where(b => b != keep)) try { Directory.Delete(b, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        public static DateTime? BackupTime(string dir) { DateTime t; return DateTime.TryParseExact(Path.GetFileName(dir), "yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : (DateTime?)null; }

        // 恢复只补不减：同一天取记录更完整的那份，备份之后的日子不受影响；已隐藏的程序仍然隐藏
        public void Restore(string dir)
        {
            var b = new Store(dir); var old = new Settings(b.SettingsFile); int format; if (int.TryParse(old.Get("format", ""), out format) && format > Day.Format) throw new InvalidOperationException(Lang.T("这份备份由更新版本的 WinRecap 保存，请先更新程序。", "This backup was saved by a newer version of WinRecap. Update the program first."));
            Create(); Func<Day, double> total = d => d.Hours.Sum(h => h[Day.Active] + h[Day.Idle]);
            foreach (Day d in b.LoadRange(DateTime.MinValue, DateTime.MaxValue)) if (total(d) > total(Load(d.Date))) Save(d);
            Ai.Restore(b, this); DiskLog.Restore(b, this); SysLog.Restore(b, this); if (new Settings(SettingsFile).On("plus", false)) b.CopyPlus(DataDir, false); // 已经关掉增强报告的，不把旧内容带回来
            if (File.Exists(b.CategoryFile)) File.Copy(b.CategoryFile, CategoryFile, true); foreach (string h in b.Hidden()) AddHidden(h); var hidden = Hidden(); if (hidden.Count > 0) PurgeHidden(hidden);
            // 运行状态保持现在的，否则会重复生成报告或重复提醒
            var state = new[] { "done.", "notify", "update.latest", "update.checked", "wiped", "ai.since", "format", "seen", "plus" }; var pairs = old.Keys.Where(k => !state.Any(k.StartsWith)).SelectMany(k => new[] { k, old.Get(k, "") }).ToArray(); if (pairs.Length > 0) new Settings(SettingsFile).Set(pairs);
        }
    }

    static class Category
    {
        public static readonly string[] Names = { "开发", "浏览", "沟通", "办公", "创作", "影音", "游戏", "工具", "其他" };
        static readonly Dictionary<string, string> Map = new Dictionary<string, string>();
        public static readonly HashSet<string> SystemParts = new HashSet<string>("shellhost shellexperiencehost startmenuexperiencehost searchhost searchapp searchui applicationframehost openwith pickerhost credentialuibroker consent lockapp logonui winlogon textinputhost ctfmon rundll32 dllhost sihost taskhostw runtimebroker backgroundtaskhost smartscreen werfault dwm csrss conhost userinit useroobebroker systemsettingsbroker systemsettingsadminflows".Split(' ').Select(n => n + ".exe"));
        static Category()
        {
            Map[Day.SystemKey] = "工具";
            Add("开发", "code devenv rider64 idea64 pycharm64 webstorm64 clion64 goland64 cursor windsurf trae windowsterminal wt openconsole cmd powershell pwsh powershell_ise mintty git-bash sublime_text notepad++ android-studio studio64 docker_desktop postman dbeaver navicat datagrip64 claude codex unity unrealeditor vmware virtualbox githubdesktop sourcetree fork hbuilderx wechatdevtools matlab rstudio arduino_ide");
            Add("浏览", "chrome msedge firefox brave opera vivaldi arc 360se 360chrome 360chromex qqbrowser sogouexplorer quark zen iexplore doubao chatgpt perplexity");
            Add("沟通", "weixin wechat wechatappex qq tim dingtalk feishu lark wxwork telegram discord slack teams ms-teams zoom wemeetapp outlook olk thunderbird foxmail whatsapp skype signal");
            Add("办公", "winword excel powerpnt onenote wps et wpp wpspdf acrobat acrord32 sumatrapdf foxitpdfreader notepad obsidian notion typora evernote yinxiang zotero xmind logseq visio winproj onenoteim");
            Add("创作", "photoshop illustrator afterfx indesign lightroom audition blender figma jianyingpro capcut resolve obs64 obs32 clipstudiopaint krita gimp-2.10 inkscape cinema4d maya 3dsmax sketchup acad comfyui mspaint canva");
            Add("影音", "cloudmusic qqmusic spotify kugou kwmusic applemusic potplayermini64 potplayermini vlc mpv mpc-hc64 bilibili 哔哩哔哩 iqiyi qiyiclient youku tencentvideo qqlive microsoft.media.player video.ui foobar2000 douyin netease wmplayer photos");
            Add("游戏", "steam steamwebhelper epicgameslauncher wegame battle.net riotclientux leagueclientux league cs2 dota2 yuanshen genshinimpact starrail zenlesszonezero valorant-win64-shipping minecraft gameoverlayui xboxpcapp narakabladepoint");
            Map["adobe premiere pro.exe"] = "创作";
            Add("工具", "explorer taskmgr systemsettings applicationframehost searchhost startmenuexperiencehost shellexperiencehost mmc regedit 7zfm winrar bandizip everything snipaste snippingtool powertoys screenclippinghost calculatorapp clash-verge geek uninstalltool cpuz hwinfo64 msiafterburner winstore.app baidunetdisk thunder idman control lockapp");
        }
        static void Add(string cat, string names) { foreach (string n in names.Split(' ')) Map[n + ".exe"] = cat; }

        public static string Of(string key, string hint, Dictionary<string, string> custom)
        {
            string c;
            if (custom != null && custom.TryGetValue(key, out c) && Names.Contains(c)) return c;
            if (hint == "game") return "游戏";
            return Map.TryGetValue(key, out c) ? c : "其他";
        }
        public static string HintOf(string path)
        {
            string p = path.ToLowerInvariant();
            return p.Contains("\\steamapps\\common\\") || p.Contains("\\epic games\\") || p.Contains("\\xboxgames\\") || p.Contains("\\wegameapps\\") ? "game" : "";
        }
        public static string FriendlyName(string path)
        {
            string file = Path.GetFileNameWithoutExtension(path);
            try
            {
                string s = (System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription ?? "").Trim();
                return s == "" || s.Length > 48 ? file : s;
            }
            catch (Exception) { return file; }
        }
    }
}
