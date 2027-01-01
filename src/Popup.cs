using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shell;
using System.Windows.Threading;

namespace WinRecap
{
    static partial class Ui
    {
        public static void Launch(string args) { Process.Start(new ProcessStartInfo(Installer.Self, args + " --data \"" + store.Root + "\"") { UseShellExecute = false }); }
        static void ShowReport(ReportEntry e, bool play = false) { Launch("view " + e.Key + (play ? " --play" : "")); }

        // ---------- 报告窗口 ----------
        public static Window Report_(string file, string title, bool play = false)
        {
            var area = SystemParameters.WorkArea; // 大小跟随屏幕，留出桌面
            var w = new Window { Title = title, Width = Math.Max(640, Math.Min(1080, area.Width * .58)), Height = Math.Max(520, Math.Min(780, area.Height * .76)), MinWidth = 420, MinHeight = 400, WindowStyle = WindowStyle.None, WindowStartupLocation = WindowStartupLocation.CenterScreen, UseLayoutRounding = true };
            Action<bool> paint = d => w.Background = new SolidColorBrush(d ? Color.FromRgb(0x19, 0x19, 0x19) : Colors.White); paint(dark); Dress(w); WindowChrome.SetWindowChrome(w, new WindowChrome { CaptionHeight = 0, GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), ResizeBorderThickness = new Thickness(5) });
            // 工具栏和窗口按钮都在页面里；四周留 4 像素用来拖动改变大小
            var web = new WebHost(Path.Combine(store.Root, "webview"), file, dark, Look, Accent.Of(set).Key, play); var host = new Border { Child = web, Margin = new Thickness(4) }; w.Content = host; web.Failed += delegate { Process.Start(file); w.Close(); }; // 没有运行时就退回默认浏览器
            web.Message += m =>
            {
                if (m.StartsWith("card:")) { try { Report.SaveCard(file, m); } catch (IOException e) { Tell(w, e.Message); } catch (UnauthorizedAccessException e) { Tell(w, e.Message); } return; }
                if (m.StartsWith("wall:")) { try { bool put; string f = Report.SaveWall(file, m, out put); if (f == null) return; if (!put) Process.Start(Native.Explorer, "/select,\"" + f + "\""); else if (!Native.Wallpaper(f)) Tell(w, L("没能设为桌面，图片已保存在 ", "Could not set the wallpaper. The picture is saved at ") + f); } catch (IOException e) { Tell(w, e.Message); } catch (UnauthorizedAccessException e) { Tell(w, e.Message); } return; }
                if (m.StartsWith("cards:")) { string at = Report.CardDir(file, m.Substring(6)); if (System.Text.RegularExpressions.Regex.IsMatch(m, "^cards:[0-9]{4}$") && Directory.Exists(at)) Process.Start(Native.Explorer, "\"" + at + "\""); return; }
                switch (m)
                {
                    case "min": w.WindowState = WindowState.Minimized; break;
                    case "max": w.WindowState = w.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; break;
                    case "close": w.Close(); break;
                    case "drag": Native.ReleaseCapture(); Native.SendMessage(new WindowInteropHelper(w).Handle, 0xA1, (IntPtr)2, IntPtr.Zero); break;
                    case "folder": Process.Start(Native.Explorer, "/select,\"" + file + "\""); break;
                    case "dark": case "light": paint(m == "dark"); break;
                }
            };
            w.StateChanged += delegate { host.Margin = new Thickness(w.WindowState == WindowState.Maximized ? 7 : 4); }; return w;
        }

        // ---------- 右下角弹窗 ----------
        public static Window Toast(string heading, string body, Action open, Action later)
        {
            var w = new Window { Title = "WinRecap", Width = 408, SizeToContent = SizeToContent.Height, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false, Topmost = true, ResizeMode = ResizeMode.NoResize, UseLayoutRounding = true };
            w.SetResourceReference(Control.FontFamilyProperty, "Body"); var g = new Grid { Margin = new Thickness(18, 18, 18, 16) }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var dial = new Dial { Width = 66, Height = 66, Values = Sample, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; g.Children.Add(dial);
            Action close = null; var acts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) }; acts.Children.Add(B(L("查看", "View"), "Primary", delegate { close(); open(); })); acts.Children.Add(At(Hint(B(L("稍后", "Later"), "Quiet", delegate { close(); later(); }), L("1 小时后再提醒", "Remind me in an hour")), 8, 0, 0, 0));
            var s = Stack(At(T(heading, 16, "Ink", true), 0, 0, 24, 0), At(T(body, 13, "Ink2"), 0, 3, 8, 0), acts); Grid.SetColumn(s, 1); g.Children.Add(s);
            var x = B("\uE8BB", "Chrome", delegate { close(); }); x.Width = 28; x.Height = 28; x.HorizontalAlignment = HorizontalAlignment.Right; x.VerticalAlignment = VerticalAlignment.Top; x.Margin = new Thickness(0, -8, -8, 0); Grid.SetColumn(x, 1); g.Children.Add(x);
            var b = new Border { Child = g, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Margin = new Thickness(18), Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 6, Direction = 270, Opacity = .24 } }; b.SetResourceReference(Border.BackgroundProperty, "Surface"); b.SetResourceReference(Border.BorderBrushProperty, "Line"); var move = new TranslateTransform(); b.RenderTransform = move; w.Content = b;
            var life = new DispatcherTimer { Interval = TimeSpan.FromSeconds(16) }; bool gone = false; bool animate = SystemParameters.ClientAreaAnimation;
            close = delegate { if (gone) return; gone = true; life.Stop(); if (!animate) { w.Close(); return; } var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180)); a.Completed += delegate { w.Close(); }; b.BeginAnimation(UIElement.OpacityProperty, a); move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(40, TimeSpan.FromMilliseconds(180))); };
            life.Tick += delegate { close(); }; w.MouseEnter += delegate { life.Stop(); }; w.MouseLeave += delegate { if (!gone) life.Start(); };
            w.SourceInitialized += delegate { IntPtr h = new WindowInteropHelper(w).Handle; Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x08000000 | 0x80); }; // 不抢焦点，不进 Alt+Tab
            w.Loaded += delegate
            {
                var r = SystemParameters.WorkArea; w.Left = r.Right - w.ActualWidth + 4; w.Top = r.Bottom - w.ActualHeight + 4; life.Start(); dial.Animate(); if (!animate) return;
                b.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260))); move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(120, 0, TimeSpan.FromMilliseconds(760)) { EasingFunction = new Spring() });
            };
            return w;
        }

        public static int RunToast(Store s, string[] keys)
        {
            var made = ReportIndex.Load(s).Where(x => keys.Contains(x.Key)).ToList(); if (made.Count == 0) return 0; Setup(s); bool one = made.Count == 1;
            var w = Toast(one ? made[0].KindName + L("好了", " ready") : made.Count + L(" 份报告好了", " reports ready"), one ? made[0].Title + "\n" + made[0].Summary : string.Join(Lang.Sep, made.Select(x => x.KindName)), delegate { var year = made.FirstOrDefault(x => x.Key.Length == 4); if (one || year != null) ShowReport(year ?? made[0], year != null); else Launch("ui reports"); }, delegate { set.Set("notify", string.Join(",", keys), "notify.after", DateTime.Now.AddHours(1).ToString("s")); });
            w.Closed += delegate { App.Shutdown(); }; App.Run(w); return 0;
        }
        public static int RunView(Store s, string key, bool play)
        {
            var e = ReportIndex.Load(s).FirstOrDefault(x => x.Key == key); string file = e != null ? e.File : File.Exists(key) ? Path.GetFullPath(key) : null; if (file == null) throw new FileNotFoundException(L("找不到这份报告", "This report could not be found")); s.Create(); Setup(s); if (e != null) try { Report.Refresh(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            var w = Report_(file, e != null ? e.KindName + " · " + e.Title : Path.GetFileNameWithoutExtension(file).Replace('_', ' '), play); w.Closed += delegate { App.Shutdown(); }; App.Run(w); return 0;
        }

        // 时间输入：可直接键入，也可用上下键或滚轮每次调整 30 分钟
        static Border TimeBox(TimeSpan cur, Action<TimeSpan> changed)
        {
            var box = new TextBox { Text = Clock(cur), Width = 64, FontSize = 14, TextAlignment = TextAlignment.Center, BorderThickness = new Thickness(0), Background = Brushes.Transparent, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 5 }; box.SetResourceReference(Control.ForegroundProperty, "Ink"); box.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "Ink"); System.Windows.Automation.AutomationProperties.SetName(box, L("提醒时间", "Reminder time"));
            Action<TimeSpan> put = v => { v = TimeSpan.FromMinutes(((v.TotalMinutes % 1440) + 1440) % 1440); box.Text = Clock(v); if (v != cur) { cur = v; changed(v); } }; Action read = delegate { TimeSpan v; put(Settings.ParseTime(box.Text, out v) ? v : cur); }; Action<int> step = n => put(cur + TimeSpan.FromMinutes(30 * n));
            box.LostFocus += delegate { read(); }; box.PreviewKeyDown += (o, e) => { if (e.Key == System.Windows.Input.Key.Enter) { read(); e.Handled = true; } else if (e.Key == System.Windows.Input.Key.Up) { step(1); e.Handled = true; } else if (e.Key == System.Windows.Input.Key.Down) { step(-1); e.Handled = true; } }; box.PreviewMouseWheel += (o, e) => { if (box.IsKeyboardFocused) { step(Math.Sign(e.Delta)); e.Handled = true; } };
            var p = new StackPanel { Orientation = Orientation.Horizontal }; foreach (int d in new[] { -1, 0, 1 }) { if (d == 0) { p.Children.Add(box); continue; } int n = d; var b = B(d < 0 ? "\uE949" : "\uE948", "Chrome", delegate { step(n); }); b.Width = 32; b.Height = 32; b.ToolTip = d < 0 ? L("提前 30 分钟", "30 minutes earlier") : L("推后 30 分钟", "30 minutes later"); p.Children.Add(b); }
            var r = new Border { Child = p, CornerRadius = new CornerRadius(7), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right }; r.SetResourceReference(Border.BackgroundProperty, "Sunk"); return r;
        }
        static string Clock(TimeSpan t) { return t.Hours + ":" + t.Minutes.ToString("00"); }
    }
}
