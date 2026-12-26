using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace WinRecap
{
    // 安装和卸载共用的单页窗口
    static partial class Ui
    {
        static readonly double[] Sample = { 8, 3, 0, 0, 0, 0, 0, 6, 18, 38, 46, 40, 20, 24, 42, 48, 44, 34, 18, 28, 44, 52, 40, 22 };

        // 窗口左上角的语言切换：保存选择，在原位置用新语言重新打开
        static void LangButton(Window w, Action before, Func<Window> again)
        {
            var b = F<Button>(w, "Language"); b.Visibility = Visibility.Visible; b.Content = Lang.T("English", "中文");
            b.Click += delegate { before(); Lang.Toggle(set); var n = again(); n.WindowStartupLocation = WindowStartupLocation.Manual; n.Left = w.Left; n.Top = w.Top; App.MainWindow = n; n.Show(); w.Tag = "again"; w.Close(); };
        }

        static void Work(Window w, Dial dial, Button go, string text, Action job, Action done)
        {
            go.IsEnabled = false; go.Content = text; F<StackPanel>(w, "Options").IsEnabled = false; F<Button>(w, "Close").IsEnabled = false;
            dial.BeginAnimation(Dial.GrowProperty, new DoubleAnimation(0, .75, TimeSpan.FromSeconds(1.1)));
            Task.Run(job).ContinueWith(t =>
            {
                go.IsEnabled = true; F<Button>(w, "Close").IsEnabled = true; if (t.Exception != null) { F<StackPanel>(w, "Options").IsEnabled = true; dial.BeginAnimation(Dial.GrowProperty, null); go.Content = L("重试", "Try again"); F<TextBlock>(w, "Sub").Text = t.Exception.InnerException.Message; return; }
                dial.BeginAnimation(Dial.GrowProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(600)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }); done();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        public static Window SetupWindow(byte[] exe)
        {
            var w = Open("setup.xaml"); var dial = new Dial { Values = Sample }; F<Grid>(w, "DialHost").Children.Add(dial); w.Loaded += delegate { dial.Animate(); };
            LangButton(w, delegate { store.Create(); }, delegate { return SetupWindow(exe); });
            string old = Installer.InstalledDir(), dir = old ?? Installer.DefaultDir; bool auto = old == null || Installer.AutoStart(), desktop = false; var go = F<Button>(w, "Go"); var o = F<StackPanel>(w, "Options");
            F<TextBlock>(w, "Heading").Text = "WinRecap"; F<TextBlock>(w, "Sub").Text = Installer.Version; go.Content = old == null ? L("安装", "Install") : L("更新", "Update");
            Button pick = null; pick = B(L("更改", "Change"), "Quiet", delegate
            {
                using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = L("选择安装位置", "Choose where to install"), SelectedPath = dir }) if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) { dir = Path.GetFileName(d.SelectedPath).Equals("WinRecap", StringComparison.OrdinalIgnoreCase) ? d.SelectedPath : Path.Combine(d.SelectedPath, "WinRecap"); pick.ToolTip = dir; }
            }); pick.ToolTip = dir;
            o.Children.Add(Row(null, L("开机启动", "Start with Windows"), null, Switch(L("开机启动", "Start with Windows"), auto, v => auto = v))); o.Children.Add(Row(null, L("桌面图标", "Desktop icon"), null, Switch(L("桌面图标", "Desktop icon"), false, v => desktop = v))); if (old == null) o.Children.Add(Hint(Row(null, L("安装位置", "Install location"), null, pick, 9), dir));
            string target = null; bool finished = false;
            go.Click += delegate
            {
                if (finished) { Process.Start(new ProcessStartInfo(target) { UseShellExecute = false }); w.Close(); return; }
                Work(w, dial, go, L("正在安装", "Installing"), delegate { target = Installer.Install(store, exe, dir, auto, desktop); }, delegate { finished = true; go.Content = L("打开", "Open"); F<TextBlock>(w, "Sub").Text = old == null ? L("已安装", "Installed") : L("已更新", "Updated"); o.Visibility = Visibility.Hidden; });
            };
            w.Closed += delegate { if (w.Tag == null) App.Shutdown(); }; return w;
        }

        public static Window UninstallWindow()
        {
            var w = Open("setup.xaml"); var dial = new Dial { Values = Sample }; F<Grid>(w, "DialHost").Children.Add(dial); bool purge = false, finished = false; var go = F<Button>(w, "Go"); var o = F<StackPanel>(w, "Options");
            F<TextBlock>(w, "Heading").Text = L("卸载 WinRecap", "Uninstall WinRecap"); go.Content = L("卸载", "Uninstall"); o.Children.Add(Hint(Row(null, L("同时删除记录和报告", "Also delete records and reports"), null, Switch(L("同时删除记录和报告", "Also delete records and reports"), false, v => purge = v)), L("移到回收站", "Moves them to the Recycle Bin")));
            go.Click += delegate { if (finished) { w.Close(); return; } Work(w, dial, go, L("正在卸载", "Uninstalling"), delegate { Installer.Uninstall(store, purge); }, delegate { finished = true; dial.Values = new double[24]; dial.InvalidateVisual(); go.Content = L("完成", "Done"); F<TextBlock>(w, "Heading").Text = L("已卸载", "Uninstalled"); F<TextBlock>(w, "Sub").Text = purge ? "" : L("记录和报告已保留", "Your records and reports were kept"); o.Visibility = Visibility.Hidden; }); };
            w.Closed += delegate { App.Shutdown(); }; return w;
        }
    }
}
