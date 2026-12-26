using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace WinRecap
{
    // 只取指定路径的标量值，其余内容（包括对话正文）直接跳过，不会解码或保留
    class JsonPick
    {
        readonly string s; readonly string[] want; int i; readonly Dictionary<string, string> got = new Dictionary<string, string>();
        JsonPick(string text, string[] paths) { s = text; want = paths; }
        public static Dictionary<string, string> Read(string text, params string[] paths)
        {
            var p = new JsonPick(text, paths); try { p.Value("", 0); } catch (FormatException) { } catch (IndexOutOfRangeException) { } catch (ArgumentOutOfRangeException) { } return p.got;
        }
        bool Live(string path) { foreach (string w in want) if (path == "" || w.Length > path.Length && w.StartsWith(path, StringComparison.Ordinal) && (w[path.Length] == '.' || w[path.Length] == '[')) return true; return false; }
        void Space() { while (i < s.Length && s[i] <= ' ') i++; }
        // 跳到字符串结尾之后，返回起点
        int Skip() { int a = ++i; while (s[i] != '"') i += s[i] == '\\' ? 2 : 1; i++; return a; }
        void Value(string path, int depth)
        {
            if (depth > 200) throw new FormatException(); Space(); char c = s[i];
            if (c == '{' || c == '[')
            {
                bool obj = c == '{', live = path != null && Live(path); char end = obj ? '}' : ']'; i++; Space(); if (s[i] == end) { i++; return; }
                while (true)
                {
                    string next = null; Space();
                    if (obj) { int a = Skip(); if (live) next = (path == "" ? "" : path + ".") + s.Substring(a, i - 1 - a); Space(); if (s[i++] != ':') throw new FormatException(); } else if (live) next = path + "[]";
                    Value(next, depth + 1); Space(); char d = s[i++]; if (d == end) return; if (d != ',') throw new FormatException();
                }
            }
            bool take = path != null && Array.IndexOf(want, path) >= 0 && !got.ContainsKey(path);
            if (c == '"') { int a = Skip(); if (take) got[path] = s.Substring(a, i - 1 - a); return; }
            int b = i; while (i < s.Length && ",}] \r\n\t".IndexOf(s[i]) < 0) i++; if (b == i) throw new FormatException(); if (take) got[path] = s.Substring(b, i - b);
        }
    }

    // Windows 自带的 SQLite，只读打开
    class Sqlite : IDisposable
    {
        const string Dll = "winsqlite3.dll"; IntPtr db;
        [DllImport(Dll)] static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Dll)] static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport(Dll)] static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int n, out IntPtr st, IntPtr tail);
        [DllImport(Dll)] static extern int sqlite3_step(IntPtr st);
        [DllImport(Dll)] static extern IntPtr sqlite3_column_text(IntPtr st, int i);
        [DllImport(Dll)] static extern int sqlite3_column_bytes(IntPtr st, int i);
        [DllImport(Dll)] static extern int sqlite3_column_count(IntPtr st);
        [DllImport(Dll)] static extern int sqlite3_finalize(IntPtr st);
        [DllImport(Dll)] static extern int sqlite3_close(IntPtr db);
        public Sqlite(string file)
        {
            int e = sqlite3_open_v2(Encoding.UTF8.GetBytes(file + "\0"), out db, 1, IntPtr.Zero); if (e != 0) { Dispose(); throw new IOException(Lang.T("无法读取数据库", "Could not read the database")); } sqlite3_busy_timeout(db, 3000);
        }
        public IEnumerable<string[]> Query(string sql)
        {
            IntPtr st; if (sqlite3_prepare_v2(db, Encoding.UTF8.GetBytes(sql + "\0"), -1, out st, IntPtr.Zero) != 0) throw new IOException(Lang.T("数据库结构不匹配", "Unexpected database layout"));
            try
            {
                int n = sqlite3_column_count(st), e;
                while ((e = sqlite3_step(st)) == 100)
                {
                    var r = new string[n];
                    for (int c = 0; c < n; c++) { IntPtr p = sqlite3_column_text(st, c); if (p == IntPtr.Zero) { r[c] = ""; continue; } var b = new byte[sqlite3_column_bytes(st, c)]; Marshal.Copy(p, b, 0, b.Length); r[c] = Encoding.UTF8.GetString(b); }
                    yield return r;
                }
                if (e != 101) throw new IOException(Lang.T("数据库读取中断", "Reading the database was interrupted"));
            }
            finally { sqlite3_finalize(st); }
        }
        public void Dispose() { if (db != IntPtr.Zero) sqlite3_close(db); db = IntPtr.Zero; }
    }

    // 某天、某工具、某模型的合计
    class AiUse
    {
        public string Date, Tool, Model = ""; public double Rounds, Sessions, In, Out, CacheRead, CacheWrite, Total; public double[] Hours = new double[24];
        public string Key { get { return Date + "\t" + Tool + "\t" + Model; } }
        public void Merge(AiUse o, Func<double, double, double> f)
        {
            Rounds = f(Rounds, o.Rounds); Sessions = f(Sessions, o.Sessions); In = f(In, o.In); Out = f(Out, o.Out); CacheRead = f(CacheRead, o.CacheRead); CacheWrite = f(CacheWrite, o.CacheWrite); Total = f(Total, o.Total);
            for (int h = 0; h < 24; h++) Hours[h] = f(Hours[h], o.Hours[h]);
        }
    }

    class AiTally
    {
        public readonly Dictionary<string, AiUse> Rows = new Dictionary<string, AiUse>(); readonly HashSet<string> sessions = new HashSet<string>(); public readonly HashSet<string> Seen = new HashSet<string>();
        public AiUse Row(DateTime t, string tool, string model)
        {
            var u = new AiUse { Date = t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Tool = tool, Model = Clean(model) }; AiUse r; if (!Rows.TryGetValue(u.Key, out r)) Rows[u.Key] = r = u; return r;
        }
        public void Round(DateTime t, string tool, string session)
        {
            var r = Row(t, tool, ""); r.Rounds++; r.Hours[t.Hour]++; if (sessions.Add(r.Date + tool + session)) r.Sessions++;
        }
        static string Clean(string m) { m = m ?? ""; return m == "<synthetic>" || m == "default" ? "" : new string(m.Where(c => c > ' ' && c < 127).Take(60).ToArray()); }
    }

    static class AiReaders
    {
        static double N(Dictionary<string, string> d, string k) { string s; double v; return d.TryGetValue(k, out s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0 && v < 1e12 ? v : 0; }
        static string S(Dictionary<string, string> d, string k) { string s; return d.TryGetValue(k, out s) ? s : ""; }
        static double N(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0 ? v : 0; }
        static bool Iso(string s, out DateTime t) { return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t) && t.Year > 2000 ? (t = t.ToLocalTime()).Year > 2000 : false; }
        static DateTime Unix(double v) { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(v > 1e11 ? v / 1000 : v).ToLocalTime(); }
        static IEnumerable<string> Files(string dir, string pattern)
        {
            var q = new Stack<string>(); if (Directory.Exists(dir)) q.Push(dir);
            while (q.Count > 0) { string d = q.Pop(); string[] f, s; try { f = Directory.GetFiles(d, pattern); s = Directory.GetDirectories(d); } catch (UnauthorizedAccessException) { continue; } catch (IOException) { continue; } foreach (string x in f) yield return x; foreach (string x in s) if ((File.GetAttributes(x) & FileAttributes.ReparsePoint) == 0) q.Push(x); }
        }
        static StreamReader Open(string f) { return new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16), Encoding.UTF8); }

        // Claude Code 及采用同样日志格式的工具
        public static void Transcripts(string dir, string tool, DateTime since, AiTally t)
        {
            var best = new Dictionary<string, double[]>();
            foreach (string f in Files(dir, "*.jsonl"))
            {
                if (File.GetLastWriteTime(f) < since) continue;
                using (var r = Open(f)) for (string l; (l = r.ReadLine()) != null; )
                {
                    bool a = l.Contains("\"type\":\"assistant\"") && l.Contains("\"usage\":{"), u = !a && l.Contains("\"type\":\"user\""); if (!a && !u) continue; DateTime at;
                    if (a)
                    {
                        var d = JsonPick.Read(l, "type", "timestamp", "requestId", "message.id", "message.model", "message.usage.input_tokens", "message.usage.output_tokens", "message.usage.cache_read_input_tokens", "message.usage.cache_creation_input_tokens");
                        if (S(d, "type") != "assistant" || !Iso(S(d, "timestamp"), out at)) continue;
                        string id = tool + S(d, "message.id") + S(d, "requestId"); var v = new[] { N(d, "message.usage.input_tokens"), N(d, "message.usage.output_tokens"), N(d, "message.usage.cache_read_input_tokens"), N(d, "message.usage.cache_creation_input_tokens") };
                        double[] o; if (!best.TryGetValue(id, out o)) best[id] = o = new double[4]; // 同一条回复会分多次写入，取最终值
                        var g = new double[4]; for (int k = 0; k < 4; k++) { g[k] = Math.Max(0, v[k] - o[k]); o[k] = Math.Max(o[k], v[k]); } double sum = g.Sum(); if (sum <= 0) continue;
                        var row = t.Row(at, tool, S(d, "message.model")); row.In += g[0]; row.Out += g[1]; row.CacheRead += g[2]; row.CacheWrite += g[3]; row.Total += sum;
                    }
                    else
                    {
                        var d = JsonPick.Read(l, "type", "timestamp", "uuid", "sessionId", "isMeta", "isSidechain", "origin.kind", "message.content", "message.content[].type"); string kind = S(d, "message.content[].type"), from = S(d, "origin.kind");
                        if (S(d, "type") != "user" || S(d, "isMeta") == "true" || S(d, "isSidechain") == "true" || kind == "tool_result" || kind == "" && !d.ContainsKey("message.content") || from != "" && from != "human" || !Iso(S(d, "timestamp"), out at) || !t.Seen.Add(tool + S(d, "uuid"))) continue;
                        t.Round(at, tool, S(d, "sessionId"));
                    }
                }
            }
        }

        // Codex：总量来自会话表，按每天的轮次分摊到日期
        public static void Codex(string home, AiTally t)
        {
            string root = Path.Combine(home, ".codex"); if (!Directory.Exists(root)) return; var threads = new Dictionary<string, string[]>(); var turns = new Dictionary<string, List<DateTime>>(); bool any = false; IOException last = null;
            foreach (string f in new[] { root, Path.Combine(root, "sqlite") }.Where(Directory.Exists).SelectMany(d => Directory.GetFiles(d, "state_*.sqlite")))
                try { using (var q = new Sqlite(f)) foreach (var r in q.Query("SELECT id, tokens_used, ifnull(model,''), updated_at, source LIKE '%subagent%' FROM threads")) { string[] o; if (!threads.TryGetValue(r[0], out o) || N(r[1]) > N(o[1])) threads[r[0]] = r; } any = true; } catch (IOException e) { last = e; }
            if (!any) { if (last != null) throw last; return; }
            foreach (string f in Directory.GetFiles(root, "thread_history_*.sqlite"))
                try { using (var q = new Sqlite(f)) foreach (var r in q.Query("SELECT thread_id, started_at FROM thread_turns WHERE started_at > 0")) { List<DateTime> l; if (!turns.TryGetValue(r[0], out l)) turns[r[0]] = l = new List<DateTime>(); l.Add(Unix(N(r[1]))); } } catch (IOException) { }
            foreach (var th in threads.Values)
            {
                List<DateTime> l; double tok = N(th[1]); if (!turns.TryGetValue(th[0], out l)) l = new List<DateTime> { Unix(N(th[3])) };
                foreach (DateTime at in l) { if (at.Year < 2020) continue; if (tok > 0) t.Row(at, "codex", th[2]).Total += tok / l.Count; if (th[4] != "1") t.Round(at, "codex", th[0]); }
            }
        }

        public static void Cursor(string appData, AiTally t)
        {
            string f = Path.Combine(appData, @"Cursor\User\globalStorage\state.vscdb"); if (!File.Exists(f)) return; DateTime at;
            using (var q = new Sqlite(f)) foreach (var r in q.Query("SELECT substr(key,10,36), json_extract(value,'$.createdAt'), json_extract(value,'$.modelInfo.modelName') FROM cursorDiskKV WHERE key>='bubbleId:' AND key<'bubbleId;' AND json_valid(value) AND json_extract(value,'$.type')=1"))
            {
                double ms = N(r[1]); if (ms > 1e9) at = Unix(ms); else if (!Iso(r[1], out at)) continue; // 早期记录没有时间，无法归入日期
                t.Round(at, "cursor", r[0]);
            }
        }

        public static void OpenCode(string home, AiTally t)
        {
            string f = Path.Combine(home, @".local\share\opencode\opencode.db"); if (!File.Exists(f)) return;
            using (var q = new Sqlite(f)) foreach (var r in q.Query("SELECT json_extract(data,'$.role'), time_created, session_id, json_extract(data,'$.modelID'), json_extract(data,'$.tokens.input'), json_extract(data,'$.tokens.output'), json_extract(data,'$.tokens.reasoning'), json_extract(data,'$.tokens.cache.read'), json_extract(data,'$.tokens.cache.write') FROM message WHERE json_valid(data)"))
            {
                DateTime at = Unix(N(r[1])); if (r[0] == "user") { t.Round(at, "opencode", r[2]); continue; } if (r[0] != "assistant") continue;
                var u = t.Row(at, "opencode", r[3]); double i = N(r[4]), o = N(r[5]) + N(r[6]), cr = N(r[7]), cw = N(r[8]); u.In += i; u.Out += o; u.CacheRead += cr; u.CacheWrite += cw; u.Total += i + o + cr + cw;
            }
        }

        public static void Gemini(string home, DateTime since, AiTally t)
        {
            foreach (string f in Files(Path.Combine(home, @".gemini\tmp"), "session-*.json*"))
            {
                if (File.GetLastWriteTime(f) < since) continue; string text; using (var r = Open(f)) text = r.ReadToEnd(); string session = Path.GetFileNameWithoutExtension(f);
                foreach (string m in f.EndsWith(".jsonl") ? text.Split('\n') : Items(text, "messages"))
                {
                    var d = JsonPick.Read(m, "id", "type", "timestamp", "model", "tokens.input", "tokens.output", "tokens.cached", "tokens.thoughts", "tokens.total"); DateTime at; if (!Iso(S(d, "timestamp"), out at) || !t.Seen.Add("gemini" + session + S(d, "id") + S(d, "timestamp"))) continue;
                    if (S(d, "type") == "user") t.Round(at, "gemini", session);
                    else if (N(d, "tokens.total") > 0) { var u = t.Row(at, "gemini", S(d, "model")); double c = Math.Min(N(d, "tokens.cached"), N(d, "tokens.input")); u.In += N(d, "tokens.input") - c; u.CacheRead += c; u.Out += N(d, "tokens.output") + N(d, "tokens.thoughts"); u.Total += N(d, "tokens.total"); }
                }
            }
        }

        public static void LmStudio(string home, AiTally t)
        {
            foreach (string f in Files(Path.Combine(home, @".lmstudio\conversations"), "*.json"))
            {
                string text; using (var r = Open(f)) text = r.ReadToEnd(); var d = JsonPick.Read(text, "createdAt"); double ms = N(d, "createdAt"); if (ms <= 0) continue; DateTime at = Unix(ms);
                foreach (string m in Items(text, "messages")) if (S(JsonPick.Read(m, "versions[].role"), "versions[].role") == "user") t.Round(at, "lmstudio", f);
            }
        }

        // 切出顶层数组里的每个对象
        public static IEnumerable<string> Items(string s, string name)
        {
            int i = s.IndexOf("\"" + name + "\""); if (i < 0 || (i = s.IndexOf('[', i)) < 0) yield break; int depth = 0, start = 0;
            for (i++; i < s.Length; i++)
            {
                char c = s[i]; if (c == '"') { for (i++; i < s.Length && s[i] != '"'; i++) if (s[i] == '\\') i++; continue; }
                if (c == '{' || c == '[') { if (depth++ == 0) start = i; } else if (c == '}' || c == ']') { if (depth == 0) yield break; if (--depth == 0) yield return s.Substring(start, i - start + 1); }
            }
        }
    }
}
