using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace WinRecap
{
    // 更新内容。软件里的窗口和 GitHub 发布页用同一份 changes.txt，每行是“中文|英文”
    class Change
    {
        public string Version; public List<string> Lines = new List<string>();
        public static List<Change> All()
        {
            var r = new List<Change>(); using (var s = new StreamReader(System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("changes.txt"), Encoding.UTF8))
                for (string l; (l = s.ReadLine()) != null;) { l = l.Trim(); if (l.StartsWith("## ")) r.Add(new Change { Version = l.Substring(3) }); else if (l != "" && r.Count > 0) { string[] f = l.Split('|'); r[r.Count - 1].Lines.Add(Lang.T(f[0], f[f.Length - 1])); } }
            return r;
        }
        // 上次看过的版本之后的内容；不知道看到哪里时只给当前版本
        public static List<Change> Since(string seen) { Version v; return System.Version.TryParse(seen, out v) ? All().Where(c => new Version(c.Version) > v).ToList() : All().Take(1).ToList(); }
    }

    // 检查和下载新版本。整个程序只有这个文件会联网，只从下面的地址下载，不上传任何内容。
    static class Updater
    {
        public static string Base = "https://github.com/JINGQINLIN/WinRecap/releases/"; // 只有测试会改
        const string Asset = "WinRecap.exe", Sums = "SHA256SUMS.txt", TempPrefix = "WinRecap-update-"; const int MaxBytes = 32 << 20;

        // 版本号会拼进下载地址，所以只接受 1.2.3 这种写法
        static Version Parse(string v) { return Regex.IsMatch(v ?? "", @"^\d{1,4}\.\d{1,4}\.\d{1,4}$") ? new Version(v) : null; }
        public static bool Newer(string v) { Version n = Parse(v); return n != null && n > new Version(Installer.Version); }
        public static string Available(Settings s) { string v = s.Get("update.latest", ""); return Newer(v) ? v : null; }

        static bool Trusted(Uri u) { return u.AbsoluteUri.StartsWith(Base, StringComparison.Ordinal) || u.Scheme == "https" && (u.Host == "github.com" || u.Host.EndsWith(".githubusercontent.com")); }
        static HttpWebResponse Get(string url, bool follow)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            var q = (HttpWebRequest)WebRequest.Create(url); q.UserAgent = "WinRecap"; q.AllowAutoRedirect = follow; q.Timeout = q.ReadWriteTimeout = 20000;
            HttpWebResponse r; try { r = (HttpWebResponse)q.GetResponse(); } catch (WebException e) { throw new IOException(Lang.T("连不上 GitHub，稍后再试", "Could not reach GitHub. Try again later"), e); }
            if (!Trusted(r.ResponseUri)) { r.Dispose(); throw new IOException(Lang.T("更新地址不正确", "Unexpected download address")); }
            return r;
        }
        static byte[] Bytes(string url)
        {
            try
            {
                using (var r = Get(url, true)) using (var s = r.GetResponseStream()) using (var m = new MemoryStream())
                {
                    var b = new byte[65536]; int n; while ((n = s.Read(b, 0, b.Length)) > 0) { m.Write(b, 0, n); if (m.Length > MaxBytes) throw new IOException(Lang.T("下载的文件过大", "The download is too large")); }
                    return m.ToArray();
                }
            }
            catch (WebException e) { throw new IOException(Lang.T("下载中断，再试一次", "The download was interrupted. Try again"), e); }
        }

        // releases/latest 会跳转到最新版的标签页，从跳转地址里读出版本号
        public static string Latest()
        {
            using (var r = Get(Base + "latest", false))
            {
                string to = r.Headers["Location"] ?? ""; if (to.EndsWith("/releases")) return Installer.Version; // 还没有发布过任何版本
                var m = Regex.Match(to, @"/releases/tag/v([\d.]+)$"); if (!m.Success || Parse(m.Groups[1].Value) == null) throw new IOException(Lang.T("暂时查不到新版本", "Could not check for a new version"));
                return m.Groups[1].Value;
            }
        }
        // 查到的版本存进设置，托盘和主窗口据此提示
        public static string Check(Store s)
        {
            string v = Latest(); new Settings(s.SettingsFile).Set("update.latest", v, "update.checked", DateTime.Now.ToString("s")); return v;
        }

        public static string Download(string version)
        {
            if (!Newer(version)) throw new IOException(Lang.T("已经是最新版本", "Already up to date"));
            foreach (string old in Directory.GetDirectories(Path.GetTempPath(), TempPrefix + "*")) try { Directory.Delete(old, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            string from = Base + "download/v" + version + "/", want = Encoding.UTF8.GetString(Bytes(from + Sums)).Split('\n').Select(l => l.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)).Where(f => f.Length == 2 && f[1] == Asset).Select(f => f[0].ToLowerInvariant()).FirstOrDefault();
            byte[] exe = Bytes(from + Asset); string got; using (var sha = SHA256.Create()) got = BitConverter.ToString(sha.ComputeHash(exe)).Replace("-", "").ToLowerInvariant();
            if (want != got) throw new IOException(Lang.T("下载的文件不完整，请重试", "The download did not match its checksum. Try again"));
            string dir = Path.Combine(Path.GetTempPath(), TempPrefix + Guid.NewGuid().ToString("N")), file = Path.Combine(dir, Asset); Directory.CreateDirectory(dir); File.WriteAllBytes(file, exe);
            if (FileVersionInfo.GetVersionInfo(file).FileVersion != version + ".0") throw new IOException(Lang.T("下载的版本不正确", "The download is not the expected version")); // 否则会反复提示更新
            return file;
        }

        // 由下载好的新版本来替换旧版本，这样它能在这台电脑上运行也得到了确认
        public static void Launch(string file, Store s, bool open)
        {
            Process.Start(new ProcessStartInfo(file, "apply --to \"" + Installer.Self + "\" --data \"" + s.Root + "\" --lang " + Lang.Code + (open ? " --show" : "")) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(file) }).Dispose();
        }

        public static void Apply(Store s, string target, bool open)
        {
            bool first; using (var m = new Mutex(true, @"Local\WinRecap-apply-" + Program.Id(target), out first))
            {
                if (!first) return; if (!File.Exists(target)) throw new FileNotFoundException(Lang.T("找不到要更新的程序", "The program to update was not found"));
                Installer.Replace(s, File.ReadAllBytes(Installer.Self), target, open); m.ReleaseMutex();
            }
        }
    }
}
