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

        public static void Write(byte[] exe, string dir)
        {
            Directory.CreateDirectory(dir); string t = Path.Combine(dir, Exe), tmp = t + ".new"; File.WriteAllBytes(tmp, exe);
            for (int i = 0; ; i++) try { if (File.Exists(t)) File.Replace(tmp, t, null); else File.Move(tmp, t); return; } catch (IOException) { if (i == 20) { File.Delete(tmp); throw; } Thread.Sleep(250); }
        }
        static void Link(string link, string target)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic l = shell.CreateShortcut(link); l.TargetPath = target; l.WorkingDirectory = Path.GetDirectoryName(target); l.Description = Lang.T("电脑使用报告", "PC usage reports"); l.Save();
        }

        public static string Install(Store s, byte[] exe, string dir, bool auto, bool desktop)
        {
            string old = InstalledDir(); StopAll(s); Write(exe, dir); string t = Path.Combine(dir, Exe);
            if (old != null && !string.Equals(Path.GetFullPath(old).TrimEnd('\\'), Path.GetFullPath(dir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) RemoveProgram(old); // 换了位置，清掉旧的
             Link(MenuLink, t); if (desktop) Link(DesktopLink, t); SetAutoStart(t, auto);
            using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", Name); k.SetValue("DisplayVersion", Version); k.SetValue("DisplayIcon", t); k.SetValue("Publisher", "WinRecap contributors"); k.SetValue("InstallLocation", dir); k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd")); k.SetValue("EstimatedSize", exe.Length / 1024);
                k.SetValue("UninstallString", "\"" + t + "\" uninstall"); k.SetValue("QuietUninstallString", "\"" + t + "\" uninstall --silent"); k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1);
            }
            return t;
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
            string dir = InstalledDir(); StopAll(s); SetAutoStart("", false); foreach (string l in new[] { MenuLink, DesktopLink }) if (File.Exists(l)) File.Delete(l);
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
        public static void StopAll(Store s)
        {
            if (TrayRunning(s)) using (var q = QuitSignal(s)) q.Set(); if (Running(s, "ui-")) using (var q = UiQuitSignal(s)) q.Set();
            for (int i = 0; i < 40 && (TrayRunning(s) || Running(s, "ui-")); i++) Thread.Sleep(150);
            string dir = InstalledDir(); if (dir == null) return; // 报告窗口和弹窗没有后台任务，直接关掉
            foreach (var p in Process.GetProcessesByName(Name)) using (p) try { if (p.Id != Process.GetCurrentProcess().Id && p.MainModule.FileName.Equals(Path.Combine(dir, Exe), StringComparison.OrdinalIgnoreCase)) { p.CloseMainWindow(); if (!p.WaitForExit(1500)) p.Kill(); p.WaitForExit(2000); } } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
        }
        public static void StartTray(Store s)
        {
            if (!TrayRunning(s)) Process.Start(new ProcessStartInfo(Self, "--tray --data \"" + s.Root + "\"") { UseShellExecute = false });
        }
    }
}
