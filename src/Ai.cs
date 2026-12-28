using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace WinRecap
{
    class AiTool
    {
        public string Id, Name, Kind, Match, Appx, Cli, Ext; public string[] Exes = new string[0]; public List<string> Found = new List<string>();
        static AiTool T(string id, string name, string kind, string match, string appx, string cli, string ext, string exes) { return new AiTool { Id = id, Name = name, Kind = kind, Match = match, Appx = appx, Cli = cli, Ext = ext, Exes = exes == "" ? new string[0] : exes.Split('|') }; }

        // 名录。没收录的应用会再按名称里的 AI 字样识别一次
        public static List<AiTool> Catalog()
        {
            return new List<AiTool> {
                T("claude", "Claude", "对话", @"^Claude$", "Claude_", null, null, "claude.exe"), T("claude-code", "Claude Code", "编程", @"^Claude Code", null, "claude", "anthropic.claude-code", ""),
                T("chatgpt", "ChatGPT", "对话", @"^ChatGPT", "OpenAI.ChatGPT", null, null, "chatgpt.exe"), T("codex", "Codex", "编程", @"^(OpenAI )?Codex", "OpenAI.Codex_", "codex", "openai.chatgpt", "codex.exe"),
                T("cursor", "Cursor", "编程", @"^Cursor\b", null, "cursor", null, "cursor.exe"), T("windsurf", "Windsurf", "编程", @"^Windsurf", null, "windsurf", null, "windsurf.exe"), T("trae", "Trae", "编程", @"^Trae", null, "trae", null, "trae.exe|trae cn.exe"),
                T("qoder", "Qoder", "编程", @"^Qoder", null, "qodercli", null, "qoder.exe|qoder cn.exe"), T("codebuddy", "CodeBuddy", "编程", @"^CodeBuddy", null, "codebuddy", "tencent-cloud.coding-copilot", "codebuddy.exe|codebuddy cn.exe"), T("workbuddy", "WorkBuddy", "办公", @"^WorkBuddy", null, null, null, "workbuddy.exe"),
                T("kiro", "Kiro", "编程", @"^Kiro", null, "kiro", null, "kiro.exe"), T("antigravity", "Antigravity", "编程", @"^(Google )?Antigravity", null, "antigravity", null, "antigravity.exe"), T("opencode", "OpenCode", "编程", @"^OpenCode", null, "opencode", null, "opencode.exe"),
                T("gemini", "Gemini CLI", "编程", null, null, "gemini", "google.geminicodeassist", ""), T("qwen", "Qwen Code", "编程", null, null, "qwen", null, ""), T("aider", "Aider", "编程", null, null, "aider", null, ""), T("goose", "Goose", "编程", @"^Goose$", null, "goose", null, "goose.exe"), T("droid", "Factory Droid", "编程", @"^Factory$", null, "droid", null, "factory.exe"), T("amp", "Amp", "编程", null, null, "amp", "sourcegraph.amp", ""), T("iflow", "iFlow", "编程", null, null, "iflow", null, ""), T("openclaw", "OpenClaw", "智能体", @"^OpenClaw", null, "openclaw", null, "openclaw.exe"),
                T("ghcopilot", "GitHub Copilot", "编程", @"^GitHub Copilot", null, "copilot", "github.copilot", ""), T("continue", "Continue", "编程", null, null, null, "continue.continue", ""), T("cline", "Cline", "编程", null, null, "cline", "saoudrizwan.claude-dev", ""), T("roo", "Roo Code", "编程", null, null, null, "rooveterinaryinc.roo-cline", ""), T("kilo", "Kilo Code", "编程", null, null, "kilo", "kilocode.kilo-code", ""), T("lingma", "通义灵码", "编程", @"^(通义灵码|Lingma)", null, null, "alibaba-cloud.tongyi-lingma", "lingma.exe"), T("codegeex", "CodeGeeX", "编程", null, null, null, "aminer.codegeex", ""), T("codeium", "Codeium", "编程", null, null, null, "codeium.codeium", ""), T("tabnine", "Tabnine", "编程", null, null, null, "tabnine.tabnine-vscode", ""), T("augment", "Augment", "编程", null, null, "auggie", "augment.vscode-augment", ""),
                T("copilot", "Microsoft Copilot", "对话", @"^(Microsoft )?(365 )?Copilot$", "Microsoft.Copilot_", null, null, "copilotapp.exe|copilot.exe|mscopilot.exe"), T("doubao", "豆包", "对话", @"^(豆包|Doubao)", null, null, null, "doubao.exe"), T("kimi", "Kimi", "对话", @"^Kimi", null, "kimi", null, "kimi.exe"), T("deepseek", "DeepSeek", "对话", @"^DeepSeek", null, null, null, "deepseek.exe|deepseek harness.exe"), T("yuanbao", "腾讯元宝", "对话", @"^(腾讯)?元宝|^Yuanbao", null, null, null, "yuanbao.exe"), T("tongyi", "通义千问", "对话", @"^(通义|千问|Qwen)(?!灵码)", null, null, null, "tongyi.exe|qwen.exe|qianwen.exe"), T("wenxiaoyan", "文心一言", "对话", @"^(文心|文小言)", null, null, null, ""), T("zhipu", "智谱清言", "对话", @"^(智谱|ChatGLM|Z\.ai)", null, null, null, "chatglm.exe"), T("minimax", "MiniMax", "智能体", @"^MiniMax", null, null, null, "minimax.exe"), T("perplexity", "Perplexity", "对话", @"^Perplexity", null, null, null, "perplexity.exe"), T("poe", "Poe", "对话", @"^Poe$", null, null, null, "poe.exe"), T("grok", "Grok", "对话", @"^Grok", null, null, null, "grok.exe"), T("monica", "Monica", "对话", @"^Monica", null, null, null, "monica.exe"), T("manus", "Manus", "智能体", @"^Manus", null, null, null, "manus.exe"),
                T("cherry", "Cherry Studio", "对话", @"^Cherry Studio", null, null, null, "cherry studio.exe"), T("chatbox", "Chatbox", "对话", @"^Chatbox", null, null, null, "chatbox.exe"), T("lmstudio", "LM Studio", "本地模型", @"^LM Studio", null, "lms", null, "lm studio.exe"), T("ollama", "Ollama", "本地模型", @"^Ollama", null, "ollama", null, "ollama app.exe"), T("jan", "Jan", "本地模型", @"^Jan$", null, null, null, "jan.exe"), T("gpt4all", "GPT4All", "本地模型", @"^GPT4All", null, null, null, "chat.exe"), T("anythingllm", "AnythingLLM", "本地模型", @"^AnythingLLM", null, null, null, "anythingllm.exe"), T("msty", "Msty", "本地模型", @"^Msty", null, null, null, "msty.exe"), T("comfyui", "ComfyUI", "创作", @"^ComfyUI", null, null, null, "comfyui.exe") };
        }
    }

    class AiSource
    {
        public string Home, AppData; public Func<IEnumerable<string[]>> Installed; public Func<IEnumerable<string>> Packages; public string Path;
        public static AiSource Local()
        {
            return new AiSource { Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Path = Environment.GetEnvironmentVariable("PATH") ?? "", Installed = Uninstall, Packages = Appx };
        }
        static IEnumerable<string[]> Uninstall()
        {
            foreach (var s in new[] { Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry64), Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry32), Tuple.Create(RegistryHive.CurrentUser, RegistryView.Registry64) })
                using (var b = RegistryKey.OpenBaseKey(s.Item1, s.Item2)) using (var k = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                    if (k != null) foreach (string n in k.GetSubKeyNames()) using (var e = k.OpenSubKey(n)) { string d = e == null ? null : e.GetValue("DisplayName") as string; if (!string.IsNullOrEmpty(d) && e.GetValue("ParentKeyName") == null) yield return new[] { d.Trim(), Convert.ToString(e.GetValue("DisplayIcon")).Split(',')[0].Trim('"', ' ') }; }
        }
        static IEnumerable<string> Appx()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages")) return k == null ? new string[0] : k.GetSubKeyNames();
        }
    }

    static class Ai
    {
        static readonly Regex Guess = new Regex(@"(?<![A-Za-z])(AI|GPT|LLM|Copilot)(?![A-Za-z])|大模型|智能体|AI助手");

        public static List<AiTool> Detect(Store s, AiSource src) { return new Settings(s.SettingsFile).On("demo", false) ? Demo.AiTools() : Detect(src); }
        public static List<AiTool> Detect(AiSource src)
        {
            var all = AiTool.Catalog(); var apps = src.Installed().ToList(); var packs = src.Packages().ToList();
            var dirs = src.Path.Split(';').Where(d => d.Trim() != "").Select(d => d.Trim('"', ' ')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var ext = new[] { ".vscode", ".vscode-insiders", ".cursor", ".windsurf", ".trae", ".trae-cn", ".qoder", ".antigravity", ".kiro" }.Select(d => System.IO.Path.Combine(src.Home, d, "extensions")).Where(Directory.Exists).SelectMany(d => Directory.GetDirectories(d)).Select(d => System.IO.Path.GetFileName(d).ToLowerInvariant()).ToList();
            var used = new HashSet<string>();
            foreach (var t in all)
            {
                foreach (var a in apps) if (t.Match != null && Regex.IsMatch(a[0], t.Match, RegexOptions.IgnoreCase)) { Add(t, "应用"); used.Add(a[0]); }
                if (t.Appx != null && packs.Any(p => p.StartsWith(t.Appx, StringComparison.OrdinalIgnoreCase))) Add(t, "应用");
                if (t.Cli != null && dirs.Any(d => new[] { ".exe", ".cmd", ".bat" }.Any(e => Exists(d, t.Cli + e)))) Add(t, "命令行");
                if (t.Ext != null && ext.Any(e => e.StartsWith(t.Ext + "-"))) Add(t, "扩展");
            }
            foreach (var a in apps) if (!used.Contains(a[0]) && Guess.IsMatch(a[0]) && all.All(t => t.Name != a[0]))
            {
                var t = new AiTool { Id = "app:" + a[0], Name = a[0], Kind = "其他" }; if (a[1].EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && a[1].IndexOf("unins", StringComparison.OrdinalIgnoreCase) < 0) t.Exes = new[] { a[1].Split('\\').Last().ToLowerInvariant() }; Add(t, "应用"); all.Add(t);
            }
            return all;
        }
        static bool Exists(string d, string f) { try { return File.Exists(System.IO.Path.Combine(d, f)); } catch (ArgumentException) { return false; } }
        static void Add(AiTool t, string how) { if (!t.Found.Contains(how)) t.Found.Add(how); }

        // ---------- 存档 ----------
        // 有些工具会自动清理旧会话，所以每天把统计数字存一份，只增不减
        static string FileOf(Store s) { return System.IO.Path.Combine(s.DataDir, "ai-usage.tsv"); }
        public static List<AiUse> Load(Store s, out DateTime scanned)
        {
            scanned = DateTime.MinValue; var r = new List<AiUse>(); if (!File.Exists(FileOf(s))) return r; var inv = CultureInfo.InvariantCulture; DateTime d;
            foreach (string l in File.ReadAllLines(FileOf(s), Encoding.UTF8))
            {
                string[] f = l.Split('\t'); if (f[0] == "#scan" && f.Length == 2 && DateTime.TryParse(f[1], inv, DateTimeStyles.None, out d)) scanned = d;
                if (f.Length != 11 || !DateTime.TryParseExact(f[0], "yyyy-MM-dd", inv, DateTimeStyles.None, out d)) continue;
                Func<string, double> n = x => { double v; return double.TryParse(x, NumberStyles.Float, inv, out v) && v >= 0 && !double.IsInfinity(v) ? v : 0; }; var h = f[10].Split(',').Select(n).ToArray(); if (h.Length != 24) continue;
                r.Add(new AiUse { Date = f[0], Tool = f[1], Model = f[2], Rounds = n(f[3]), Sessions = n(f[4]), In = n(f[5]), Out = n(f[6]), CacheRead = n(f[7]), CacheWrite = n(f[8]), Total = n(f[9]), Hours = h });
            }
            return r;
        }
        public static void Save(Store s, IEnumerable<AiUse> rows, DateTime scanned)
        {
            var inv = CultureInfo.InvariantCulture; Func<double, string> n = v => Math.Round(v).ToString("0", inv); string f = FileOf(s), tmp = f + ".tmp";
            File.WriteAllLines(tmp, new[] { "#scan\t" + scanned.ToString("s", inv), "# 日期 工具 模型 轮次 会话 输入 输出 缓存读取 缓存写入 总计 24小时轮次" }.Concat(rows.OrderBy(x => x.Key, StringComparer.Ordinal).Select(u => string.Join("\t", u.Date, u.Tool, u.Model, n(u.Rounds), n(u.Sessions), n(u.In), n(u.Out), n(u.CacheRead), n(u.CacheWrite), n(u.Total), string.Join(",", u.Hours.Select(n))))), new UTF8Encoding(false));
            Store.Swap(tmp, f);
        }

        // 每个工具取用量更多的那份。取了备份就从备份的时间重新扫描，中间的用量不会漏
        public static void Restore(Store from, Store to)
        {
            using (var m = new Mutex(false, @"Local\WinRecap-ai-" + Program.Id(to.Root)))
            {
                try { if (!m.WaitOne(60000)) throw new IOException(Lang.T("正在统计 AI 用量，请稍后再试", "AI usage is being updated. Try again later")); } catch (AbandonedMutexException) { }
                try
                {
                    DateTime a, b; var old = Load(from, out a); var cur = Load(to, out b); if (old.Count == 0) return; Func<IEnumerable<AiUse>, double> size = x => x.Sum(u => u.Total + u.Rounds); var r = new List<AiUse>(); bool took = false;
                    foreach (string t in old.Concat(cur).Select(u => u.Tool).Distinct()) { var x = old.Where(u => u.Tool == t).ToList(); var y = cur.Where(u => u.Tool == t).ToList(); bool use = size(x) > size(y); took |= use; r.AddRange(use ? x : y); }
                    if (took) Save(to, r, cur.Count == 0 || a < b ? a : b);
                }
                finally { try { m.ReleaseMutex(); } catch (ApplicationException) { } }
            }
        }

        public static List<AiUse> Combine(List<AiUse> old, AiTally fresh)
        {
            var all = old.ToDictionary(u => u.Key);
            foreach (var g in fresh.Rows.Values.GroupBy(u => u.Tool))
            {
                // Codex 的用量按轮次分摊，历史日期会随会话变长而变化；来源完整时整体替换，避免重复累加
                if (g.Key == "codex" && g.Sum(u => u.Total) >= old.Where(u => u.Tool == g.Key).Sum(u => u.Total)) foreach (string k in all.Where(x => x.Value.Tool == g.Key).Select(x => x.Key).ToList()) all.Remove(k);
                foreach (var u in g) { AiUse o; if (all.TryGetValue(u.Key, out o)) o.Merge(u, Math.Max); else all[u.Key] = u; }
            }
            return all.Values.ToList();
        }

        public static List<AiUse> Scan(Store s, AiSource src, List<string> failed)
        {
            DateTime was; if (new Settings(s.SettingsFile).On("demo", false)) return Load(s, out was); // 演示环境不读取本机
            using (var m = new Mutex(false, @"Local\WinRecap-ai-" + Program.Id(s.Root)))
            {
                try { m.WaitOne(60000); } catch (AbandonedMutexException) { }
                try
                {
                    DateTime last, start = DateTime.Now; var old = Load(s, out last); if (last > start) last = DateTime.MinValue; if (start - last < TimeSpan.FromSeconds(20)) return old;
                    DateTime since = last == DateTime.MinValue ? last : last.Date.AddDays(-1); var t = new AiTally(); // 只重读近期改动过的文件；这些日期的合计仍然完整
                    Action<string, Action> run = (n, a) => { try { a(); } catch (IOException) { failed.Add(n); } catch (UnauthorizedAccessException) { failed.Add(n); } catch (DllNotFoundException) { failed.Add(n); } };
                    run("Claude Code", () => AiReaders.Transcripts(System.IO.Path.Combine(src.Home, @".claude\projects"), "claude-code", since, t)); run("Qoder", () => AiReaders.Transcripts(System.IO.Path.Combine(src.Home, @".qoder\projects"), "qoder", since, t));
                    run("Codex", () => AiReaders.Codex(src.Home, t)); run("OpenCode", () => AiReaders.OpenCode(src.Home, t)); run("Gemini CLI", () => AiReaders.Gemini(src.Home, since, t)); run("LM Studio", () => AiReaders.LmStudio(src.Home, t));
                    string db = System.IO.Path.Combine(src.AppData, @"Cursor\User\globalStorage\state.vscdb"); if (File.Exists(db) && new[] { db, db + "-wal" }.Any(f => File.Exists(f) && File.GetLastWriteTime(f) >= last)) run("Cursor", () => AiReaders.Cursor(src.AppData, t));
                    string from = new Settings(s.SettingsFile).Get("ai.since", ""); // 扫描期间用户可能刚删除了全部记录，所以存盘前再读一次
                    var all = Combine(old, t).Where(u => string.CompareOrdinal(u.Date, from) >= 0).ToList(); Save(s, all, start); return all;
                }
                finally { try { m.ReleaseMutex(); } catch (ApplicationException) { } }
            }
        }

        // ---------- 汇总 ----------
        public class Summary { public AiTool Tool; public double Rounds, Sessions, Total, Minutes; public int Opens; }
        public static List<Summary> Summarize(List<AiTool> tools, IEnumerable<AiUse> use, IEnumerable<Day> days, HashSet<string> hidden)
        {
            var by = use.GroupBy(u => u.Tool).ToDictionary(g => g.Key, g => g.ToList()); var fg = days.SelectMany(d => d.Apps).GroupBy(a => a.Key).ToDictionary(g => g.Key, g => new[] { g.Sum(a => a.Value.Hours.Sum()) / 60, g.Sum(a => a.Value.Opens) }); var r = new List<Summary>();
            foreach (var t in tools)
            {
                if (t.Exes.Any(hidden.Contains)) continue; var x = new Summary { Tool = t }; List<AiUse> l; if (by.TryGetValue(t.Id, out l)) { x.Rounds = l.Sum(u => u.Rounds); x.Sessions = l.Sum(u => u.Sessions); x.Total = l.Sum(u => u.Total); }
                foreach (string e in t.Exes) { double[] v; if (fg.TryGetValue(e, out v)) { x.Minutes += v[0]; x.Opens += (int)v[1]; } } if (t.Found.Count > 0 || x.Rounds + x.Total + x.Minutes > 0) r.Add(x);
            }
            return r.OrderByDescending(x => x.Total).ThenByDescending(x => x.Rounds).ThenByDescending(x => x.Minutes).ThenBy(x => x.Tool.Name, StringComparer.CurrentCulture).ToList();
        }
        public static string Big(double v) { if (Lang.En) return v >= 1e9 ? (v / 1e9).ToString("0.##", CultureInfo.InvariantCulture) + "B" : v >= 1e6 ? (v / 1e6).ToString("0.#", CultureInfo.InvariantCulture) + "M" : v >= 1e4 ? (v / 1e3).ToString("0", CultureInfo.InvariantCulture) + "K" : v.ToString("#,0", CultureInfo.InvariantCulture); return v >= 1e8 ? (v / 1e8).ToString("0.##", CultureInfo.InvariantCulture) + " 亿" : v >= 1e4 ? (v / 1e4).ToString(v >= 1e6 ? "#,0" : "0.#", CultureInfo.InvariantCulture) + " 万" : v.ToString("#,0", CultureInfo.InvariantCulture); }
    }
}
