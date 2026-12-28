using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;

namespace WinRecap
{
    // 只装到当前用户，不需要管理员权限
    static class Installer
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\WinRecap", Name = "WinRecap", Exe = "WinRecap.exe";
        public static string Self { get { return Assembly.GetExecutingAssembly().Location; } }
        public static string Version { get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); } }
        public static string DefaultDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name); } }
        static string MenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk"); } }
        static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Name + ".lnk"); } }

        public static string InstalledDir()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey)) { string d = k == null ? null : k.GetValue("InstallLocation") as string; return !string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, Exe)) ? d : null; }
        }
        public static bool AutoStart() { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(Name) != null; }
        public static void SetAutoStart(string exe, bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) if (on) k.SetValue(Name, "\"" + exe + "\" --tray"); else k.DeleteValue(Name, false);
        }

        public static void Write(byte[] exe, string dir) { Directory.CreateDirectory(dir); WriteFile(exe, Path.Combine(dir, Exe)); }
        static void WriteFile(byte[] exe, string t)
        {
            string tmp = t + ".new"; File.WriteAllBytes(tmp, exe);
            for (int i = 0; ; i++) try { if (File.Exists(t)) File.Replace(tmp, t, null); else File.Move(tmp, t); return; } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; if (i == 20) { File.Delete(tmp); throw; } Thread.Sleep(250); }
        }

        // 停下旧程序，备份数据，再执行替换。不管成功与否，原来在记录的都恢复记录
        static void Swap(Store s, string exe, Action replace, Func<string> after, bool open)
        {
            bool tray = TrayRunning(s);
            try { StopAll(s, exe); s.Backup(); replace(); }
            finally
            {
                string t = after(); if (File.Exists(t)) { if (tray) Start(t, "--tray", s); if (open) Start(t, "ui overview", s); }
            }
        }
        static void Start(string exe, string args, Store s) { Process.Start(new ProcessStartInfo(exe, args + " --data \"" + s.Root + "\"") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) }).Dispose(); }

        // 程序内更新：安装版和免安装版都是原地替换
        public static void Replace(Store s, byte[] exe, string target, bool open)
        {
            Swap(s, target, delegate
            {
                WriteFile(exe, target); string dir = InstalledDir(); if (dir == null || !Same(target, Path.Combine(dir, Exe))) return;
                using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey)) { k.SetValue("DisplayVersion", Version); k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd")); k.SetValue("EstimatedSize", exe.Length / 1024); }
            }, () => target, open);
        }
        static bool Same(string a, string b) { return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
        static void Link(string link, string target)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic l = shell.CreateShortcut(link); l.TargetPath = target; l.WorkingDirectory = Path.GetDirectoryName(target); l.Description = Lang.T("电脑使用报告", "PC usage reports"); l.Save();
        }

        public static string Install(Store s, byte[] exe, string dir, bool auto, bool desktop)
        {
            string old = InstalledDir(), t = Path.Combine(dir, Exe), was = old == null ? null : Path.Combine(old, Exe); System.Version have;
            if (was != null && System.Version.TryParse(FileVersionInfo.GetVersionInfo(was).FileVersion, out have) && have > Assembly.GetExecutingAssembly().GetName().Version) throw new InvalidOperationException(Lang.T("已安装更新的版本 ", "A newer version is already installed: ") + have.ToString(3));
            Swap(s, was ?? t, delegate { Write(exe, dir); Register(exe, dir, old, auto, desktop); }, () => File.Exists(t) ? t : was ?? t, false); return t;
        }
        static void Register(byte[] exe, string dir, string old, bool auto, bool desktop)
        {
            string t = Path.Combine(dir, Exe); if (old != null && !Same(old, dir)) RemoveProgram(old); // 换了位置，清掉旧的
             Link(MenuLink, t); if (desktop) Link(DesktopLink, t); SetAutoStart(t, auto);
            using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", Name); k.SetValue("DisplayVersion", Version); k.SetValue("DisplayIcon", t); k.SetValue("Publisher", "WinRecap contributors"); k.SetValue("InstallLocation", dir); k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd")); k.SetValue("EstimatedSize", exe.Length / 1024);
                k.SetValue("UninstallString", "\"" + t + "\" uninstall"); k.SetValue("QuietUninstallString", "\"" + t + "\" uninstall --silent"); k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1);
            }
        }

        // 程序删不掉正在运行的自己，所以先复制到临时目录，再从那里卸载
        public static bool Relaunch(string[] args)
        {
            string dir = InstalledDir(); if (dir == null || !string.Equals(Path.GetFullPath(Path.GetDirectoryName(Self)), Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase)) return false;
            string t = Path.Combine(Path.GetTempPath(), "WinRecap-uninstall-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe"); File.Copy(Self, t);
            Process.Start(new ProcessStartInfo(t, string.Join(" ", args.Select(a => "\"" + a.TrimEnd('\\') + "\""))) { UseShellExecute = false }); return true;
        }

        // 只删自己的文件；目录里还有别的东西就保留
        static void RemoveProgram(string dir)
        {
            string t = Path.Combine(dir, Exe); for (int i = 0; File.Exists(t); i++) try { File.Delete(t); } catch (Exception e) { if (i == 20 || !(e is IOException || e is UnauthorizedAccessException)) throw; Thread.Sleep(250); }
            if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        }

        public static void Uninstall(Store s, bool purge)
        {
            string dir = InstalledDir(); StopAll(s, dir == null ? null : Path.Combine(dir, Exe)); SetAutoStart("", false); foreach (string l in new[] { MenuLink, DesktopLink }) if (File.Exists(l)) File.Delete(l);
            if (dir != null) RemoveProgram(dir);
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
            if (purge && Directory.Exists(s.Root) && File.Exists(s.SettingsFile)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(s.Root, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }

        // ---------- 进程协调 ----------
        static EventWaitHandle Signal(Store s, string kind) { return new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\WinRecap-" + kind + "-" + Program.Id(s.Root)); }
        public static EventWaitHandle QuitSignal(Store s) { return Signal(s, "quit"); }
        public static EventWaitHandle UiQuitSignal(Store s) { return Signal(s, "uiquit"); }
        static bool Running(Store s, string prefix) { Mutex m; if (!Mutex.TryOpenExisting(@"Local\WinRecap-" + prefix + Program.Id(s.Root), out m)) return false; m.Dispose(); return true; }
        public static bool TrayRunning(Store s) { return Running(s, ""); }
        public static void StopAll(Store s, string exe)
        {
            if (TrayRunning(s)) using (var q = QuitSignal(s)) q.Set(); if (Running(s, "ui-")) using (var q = UiQuitSignal(s)) q.Set();
            for (int i = 0; i < 40 && (TrayRunning(s) || Running(s, "ui-")); i++) Thread.Sleep(150);
            if (exe == null) return; // 报告窗口和弹窗没有后台任务，直接关掉
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe))) using (p) try { if (p.Id != Process.GetCurrentProcess().Id && Same(p.MainModule.FileName, exe)) { p.CloseMainWindow(); if (!p.WaitForExit(1500)) p.Kill(); p.WaitForExit(2000); } } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
        }
        // 暂停采集器，做完再恢复；否则它会用内存里的记录覆盖刚恢复的文件
        public static void WithoutTray(Store s, Action work)
        {
            bool tray = TrayRunning(s); if (tray) using (var q = QuitSignal(s)) q.Set(); for (int i = 0; i < 60 && TrayRunning(s); i++) Thread.Sleep(150);
            if (TrayRunning(s)) throw new IOException(Lang.T("后台记录没有停下，请重试", "Recording did not stop. Try again"));
            try { work(); } finally { if (tray) StartTray(s); }
        }
        public static void StartTray(Store s)
        {
            if (!TrayRunning(s)) Process.Start(new ProcessStartInfo(Self, "--tray --data \"" + s.Root + "\"") { UseShellExecute = false });
        }
    }
}
