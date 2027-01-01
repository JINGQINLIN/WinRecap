using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;

namespace WinRecap
{
    // 安装包入口：主程序作为资源内嵌在里面
    static class SetupProgram
    {
        [STAThread]
        static int Main(string[] args)
        {
            Native.SetProcessDPIAware();
            try
            {
                byte[] exe; using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("WinRecap.exe")) using (var m = new MemoryStream()) { s.CopyTo(m); exe = m.ToArray(); }
                var store = new Store(Program.DefaultRoot); int d = Array.IndexOf(args, "--dir");
                if (args.Contains("/S") || args.Contains("--silent")) { Installer.Install(store, exe, d >= 0 && d + 1 < args.Length ? Path.GetFullPath(args[d + 1]) : Installer.InstalledDir() ?? Installer.DefaultDir, !args.Contains("--no-autostart"), args.Contains("--desktop")); return 0; }
                Ui.Setup(store); Ui.App.Run(Ui.SetupWindow(exe)); return 0;
            }
            catch (Exception e) { if (!args.Contains("/S") && !args.Contains("--silent")) Ui.Fail(new Store(Program.DefaultRoot), e.Message); return 1; }
        }
    }
}
