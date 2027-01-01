using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace WinRecap
{
    // 24 小时刻度盘，应用和报告共用的主视觉
    class Dial : FrameworkElement
    {
        public static readonly DependencyProperty GrowProperty = DependencyProperty.Register("Grow", typeof(double), typeof(Dial), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public double[] Values = new double[24]; public Func<int, Tuple<string, string>> Core; // 盘心的两行字，-1 表示没有指着哪个钟点
        readonly double[] bump = new double[24], speed = new double[24], phase = Enumerable.Range(0, 24).Select(i => Motion.Vary(.28)).ToArray(); double near = -1; TimeSpan last; bool live;
        public Dial()
        {
            MouseMove += (o, e) => { var p = e.GetPosition(this); double x = p.X - ActualWidth / 2, y = p.Y - ActualHeight / 2; near = (Math.Atan2(x, -y) / (2 * Math.PI) * 24 + 24) % 24; if (Core != null) InvalidateVisual(); Wake(); }; MouseLeave += delegate { near = -1; if (Core != null) InvalidateVisual(); Wake(); }; Unloaded += delegate { Sleep(); };
        }
        void Wake() { if (live || !Motion.On) return; live = true; last = TimeSpan.Zero; CompositionTarget.Rendering += Step; }
        void Sleep() { if (live) { live = false; CompositionTarget.Rendering -= Step; } }
        // 每根刻度是一个带阻尼的弹簧，松紧略有不同。都静下来就停止刷新
        void Step(object o, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime; if (now == last) return; double dt = last == TimeSpan.Zero ? .016 : Math.Min(.033, (now - last).TotalSeconds), busy = 0; last = now;
            for (int i = 0; i < 24; i++) { double d = Math.Abs(i + .5 - near); d = Math.Min(d, 24 - d); double want = near < 0 ? 0 : Math.Exp(-d * d / 2.2); speed[i] += ((want - bump[i]) * 190 * phase[i] - speed[i] * 11) * dt; bump[i] += speed[i] * dt; busy += Math.Abs(speed[i]) + Math.Abs(want - bump[i]); }
            InvalidateVisual(); if (busy < .02) Sleep();
        }
        public void Animate() { if (Motion.On) BeginAnimation(GrowProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(1300))); } // 匀速推进，每根刻度在画的时候各自弹出
        protected override void OnRender(DrawingContext g)
        {
            double s = Math.Min(ActualWidth, ActualHeight), r0 = s * .27, r1 = s * .455, max = Math.Max(1, Values.Max()), grow = (double)GetValue(GrowProperty); var c = new Point(ActualWidth / 2, ActualHeight / 2); int peak = Array.IndexOf(Values, Values.Max());
            for (int h = 0; h < 24; h++)
            {
                double a = (h + .5) / 24 * 2 * Math.PI; Func<double, Point> at = r => new Point(c.X + r * Math.Sin(a), c.Y - r * Math.Cos(a));
                double push = s * .028 * bump[h]; if (h == 0) g.DrawEllipse(Brushes.Transparent, null, c, r1, r1); g.DrawLine(P("Track", s), at(r0 + push), at(r1 + push)); if (Values[h] <= 0) continue;
                g.DrawLine(P(h == peak ? "Accent" : "AccentSoft", s), at(r0 + push), at(r0 + push + (r1 - r0) * Values[h] / max * Spring.Curve((grow * 1.6 - h / 24.0 * .6) * phase[h] + grow * grow * .4)));
            }
            if (Core == null) return; var say = Core(near < 0 ? -1 : (int)near % 24); if (say == null) return; var a1 = Text(say.Item1, 21, "Ink", true); var a2 = Text(say.Item2, 12, "Ink2", false); double top = c.Y - (a1.Height + a2.Height) / 2; g.DrawText(a1, new Point(c.X - a1.Width / 2, top)); g.DrawText(a2, new Point(c.X - a2.Width / 2, top + a1.Height));
        }
        FormattedText Text(string s, double size, string brush, bool bold) { return new FormattedText(s, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface((FontFamily)FindResource("Body"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, (Brush)FindResource(brush), VisualTreeHelper.GetDpi(this).PixelsPerDip); }
        Pen P(string key, double s) { return new Pen((Brush)FindResource(key), s * .034) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; }
    }

    static partial class Ui
    {
        public static Application App; static Store store; static Settings set;

        public static int Run(Store s, string page, bool launch)
        {
            store = s; bool first; string id = Program.Id(s.Root);
            using (var close = Installer.UiQuitSignal(s)) using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\WinRecap-show-" + id)) using (var m = new Mutex(true, @"Local\WinRecap-ui-" + id, out first))
            {
                if (!first) { show.Set(); return 0; } // 已有窗口，让它到前面来
                Setup(s);
                bool ready = set.Get("onboarded", "") != "";
                if (ready && launch) Installer.StartTray(store);
                Window w = ready ? Home(page) : Onboarding();
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                close.Reset(); t.Tick += delegate { if (close.WaitOne(0)) { App.Shutdown(); return; } if (show.WaitOne(0) && App.MainWindow != null) { if (App.MainWindow.WindowState == WindowState.Minimized) App.MainWindow.WindowState = WindowState.Normal; App.MainWindow.Activate(); } }; t.Start();
                App.Run(w); m.ReleaseMutex(); return 0;
            }
        }

        public static void Setup(Store s)
        {
            if (SynchronizationContext.Current == null) SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext()); // 异步操作完成后回到界面线程
            store = s; set = new Settings(s.SettingsFile); Lang.Load(set); if (App == null) { App = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; EventManager.RegisterClassHandler(typeof(CheckBox), System.Windows.Controls.Primitives.ToggleButton.CheckedEvent, new RoutedEventHandler(Slide)); EventManager.RegisterClassHandler(typeof(CheckBox), System.Windows.Controls.Primitives.ToggleButton.UncheckedEvent, new RoutedEventHandler(Slide)); Motion.Press(); App.DispatcherUnhandledException += (o, e) => { e.Handled = true; Tell(App.MainWindow, e.Exception.Message); }; } // 出错时提示原因，不让窗口直接崩掉
            App.Resources.MergedDictionaries.Clear(); App.Resources.MergedDictionaries.Add((ResourceDictionary)Xaml("theme.xaml"));
            Theme(WantDark());
        }
        static string Look { get { string v = set.Get("theme", ""); return v == "light" || v == "dark" ? v : ""; } } // 空表示跟随系统
        static bool WantDark()
        {
            if (Look != "") return Look == "dark"; object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1); return v is int && (int)v == 0;
        }
        static bool dark; static Accent tint;
        public static void Theme(bool d)
        {
            dark = d; tint = Accent.Of(set); string[] k = { "Page", "Surface", "Sunk", "Ink", "Ink2", "Line", "Off", "Track", "Accent", "AccentSoft" };
            string[] c = d ? new[] { "#16181C", "#1E2025", "#2C2F36", "#F0F1F3", "#A3A8B2", "#30333A", "#565B65", "#3D414A", tint.Main(true), tint.Soft(true) } : new[] { "#F4F5F7", "#FFFFFF", "#EDEFF2", "#17191D", "#5F6672", "#E6E8EC", "#B4BAC4", "#DDE1E7", tint.Main(false), tint.Soft(false) };
            for (int i = 0; i < k.Length; i++) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c[i])); b.Freeze(); App.Resources[k[i]] = b; }
        }
        static object Xaml(string n) { using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(n)) return XamlReader.Load(s); }
        static string L(string zh, string en) { return Lang.T(zh, en); }
        static T F<T>(Window w, string n) where T : class { return (T)w.FindName(n); }

        static Window Open(string xaml)
        {
            var w = (Window)Xaml(xaml); F<Button>(w, "Min").Click += delegate { w.WindowState = WindowState.Minimized; }; F<Button>(w, "Close").Click += delegate { w.Close(); }; F<Button>(w, "Min").ToolTip = L("最小化", "Minimize"); F<Button>(w, "Close").ToolTip = L("关闭", "Close");
            Dress(w); return w;
        }

        static void Dress(Window w)
        {
            w.SourceInitialized += delegate { IntPtr h = new WindowInteropHelper(w).Handle; int round = 2, hide = 1; Native.DwmSetWindowAttribute(h, 33, ref round, 4); Frame(w); Native.DwmSetWindowAttribute(h, 13, ref hide, 4); };
            w.ContentRendered += delegate { w.Dispatcher.BeginInvoke(new Action(delegate { int show = 0; Native.DwmSetWindowAttribute(new WindowInteropHelper(w).Handle, 13, ref show, 4); }), DispatcherPriority.ContextIdle); }; // 画好第一帧再露出来，否则会先闪一块灰底
            w.Icon = Logo();
        }

        static void Frame(Window w) { int dk = dark ? 1 : 0; Native.DwmSetWindowAttribute(new WindowInteropHelper(w).Handle, 20, ref dk, 4); }
        static ImageSource Logo()
        {
            using (var b = Brand.Draw(128, System.Drawing.Color.FromArgb(37, 125, 224))) { IntPtr i = b.GetHicon(); try { return Imaging.CreateBitmapSourceFromHIcon(i, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions()); } finally { Native.DestroyIcon(i); } }
        }

        // ---------- 小部件 ----------
        static TextBlock T(string s, double size = 14, string brush = "Ink", bool bold = false)
        {
            var t = new TextBlock { Text = s, FontSize = size, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal }; t.SetResourceReference(TextBlock.ForegroundProperty, brush); if (size >= 20) t.SetResourceReference(TextBlock.FontFamilyProperty, "Display"); return t;
        }
        static FrameworkElement At(FrameworkElement e, double l, double t, double r, double b) { e.Margin = new Thickness(l, t, r, b); return e; }
        static StackPanel Stack(params UIElement[] a) { var p = new StackPanel(); foreach (var x in a) p.Children.Add(x); return p; }
        // 开关的滑动动画只在状态改变时播放，页面刚打开时直接处于最终位置
        static void Slide(object o, RoutedEventArgs e)
        {
            var c = (CheckBox)o; var k = c.IsLoaded ? c.Template.FindName("K", c) as UIElement : null; if (k == null || !SystemParameters.ClientAreaAnimation) return;
            var m = new TranslateTransform(); k.RenderTransform = m; m.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(c.IsChecked == true ? -20 : 20, 0, TimeSpan.FromMilliseconds(520)) { EasingFunction = new Spring() });
            var stretch = new DoubleAnimationUsingKeyFrames(); stretch.KeyFrames.Add(new EasingDoubleKeyFrame(22, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90)))); stretch.KeyFrames.Add(new EasingDoubleKeyFrame(16, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(420)), new Spring())); ((FrameworkElement)k).BeginAnimation(FrameworkElement.WidthProperty, stretch); // 滑动时圆点拉长一下
        }
        static CheckBox Switch(string name, bool on, Action<bool> changed)
        {
            var c = new CheckBox { IsChecked = on }; c.SetResourceReference(FrameworkElement.StyleProperty, "Switch"); AutomationProperties.SetName(c, name); c.Checked += delegate { changed(true); }; c.Unchecked += delegate { changed(false); }; return c;
        }
        static Button B(string text, string style, Action click) { var b = new Button { Content = text }; b.SetResourceReference(FrameworkElement.StyleProperty, style); b.Click += delegate { click(); }; return b; }
        static Border Row(string glyph, string title, string detail, UIElement right, double pad = 13)
        {
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = glyph == null ? new GridLength(0) : new GridLength(38) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (glyph != null) { var i = T(glyph, 18, "Ink2"); i.SetResourceReference(TextBlock.FontFamilyProperty, "Icons"); i.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(i); }
            var s = Stack(T(title, 14, "Ink", true)); if (!string.IsNullOrEmpty(detail)) s.Children.Add(At(T(detail, 13, "Ink2"), 0, 2, 16, 0)); s.Margin = new Thickness(0, 0, 16, 0); s.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(s, 1); g.Children.Add(s);
            if (right != null) { Grid.SetColumn(right, 2); g.Children.Add(right); }
            var b = new Border { Child = g, Padding = new Thickness(0, pad, 4, pad), BorderThickness = new Thickness(0, 0, 0, 1) }; b.SetResourceReference(Border.BorderBrushProperty, "Line"); return b;
        }
        static T Hint<T>(T e, string text) where T : FrameworkElement { e.ToolTip = text; ToolTipService.SetInitialShowDelay(e, 350); AutomationProperties.SetHelpText(e, text); return e; }
        static FrameworkElement Title(string s) { return At(T(s, 28, "Ink", true), 0, 0, 0, 18); }
        static Border Segments(string name, string[] labels, int current, Action<int> pick)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal }; string group = Guid.NewGuid().ToString();
            for (int i = 0; i < labels.Length; i++) { int n = i; var r = new RadioButton { Content = labels[i], GroupName = group, IsChecked = i == current }; r.SetResourceReference(FrameworkElement.StyleProperty, "Seg"); r.Checked += delegate { pick(n); }; p.Children.Add(r); }
            var pill = new Border { CornerRadius = new CornerRadius(5) }; pill.SetResourceReference(Border.BackgroundProperty, "Surface"); var both = new Grid(); both.Children.Add(pill); both.Children.Add(p); var place = Motion.Follow(pill, both, () => p.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true), true);
            foreach (RadioButton r in p.Children) r.Checked += delegate { place(true); }; p.Loaded += delegate { place(false); }; p.SizeChanged += delegate { place(false); };
            var b = new Border { Child = both, CornerRadius = new CornerRadius(7), Padding = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(p, name); b.SetResourceReference(Border.BackgroundProperty, "Sunk"); return b;
        }
        static string When(PeriodKind k, TimeSpan time) { DateTime e = Period.Of(k, DateTime.Now).End + time; return L(e.Month + " 月 " + e.Day + " 日 " + e.ToString("H:mm"), e.ToString("MMM d, H:mm", System.Globalization.CultureInfo.InvariantCulture)); }
        static StackPanel Pair(string text, UIElement right) { var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; var t = T(text, 13, "Ink2"); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 16, 0); p.Children.Add(t); p.Children.Add(right); return p; }

        // ---------- 引导 ----------
        public static Window Onboarding()
        {
            var w = Open("onboarding.xaml"); int step = 0; var time = TimeSpan.FromHours(9); bool auto = Installer.InstalledDir() == null || Installer.AutoStart(), done = false, again = false;
            var scopes = Scope.All.ToDictionary(s => s.Key, s => s.Default); var plans = Enum.GetValues(typeof(PeriodKind)).Cast<PeriodKind>().ToDictionary(k => k, k => true);
            var dial = new Dial { Values = new double[] { 8, 3, 0, 0, 0, 0, 0, 6, 18, 38, 46, 40, 20, 24, 42, 48, 44, 34, 18, 28, 44, 52, 40, 22 } }; F<Grid>(w, "DialHost").Children.Add(dial); w.Loaded += delegate { dial.Animate(); };

            var p1 = Stack(T(L("看见你和电脑\n的一年", "Your year\nwith your PC"), 42, "Ink", true), At(T(L("周报、月报、季报、年报，自动写好。\n数据只留在这台电脑。", "Weekly, monthly, quarterly and yearly reports, written for you.\nThe data stays on this PC."), 16, "Ink2"), 0, 20, 0, 0)); p1.VerticalAlignment = VerticalAlignment.Center;
            var list = new StackPanel(); foreach (Scope s in Scope.All.Where(s => !s.Plus)) { Scope x = s; list.Children.Add(Hint(Row(s.Glyph, s.Title, null, Switch(s.Title, s.Default, v => scopes[x.Key] = v), 8.5), s.Detail)); }
            var p2 = new DockPanel(); var h2 = Title(L("记录哪些", "What to record")); DockPanel.SetDock(h2, Dock.Top); p2.Children.Add(h2); p2.Children.Add(new ScrollViewer { Content = At(list, 0, 0, 12, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false });
            var p3 = Stack(Title(L("何时收到报告", "When to get reports"))); string[] when = { L("每周一", "Mondays"), L("每月 1 日", "1st of the month"), L("每季度首日", "First day of the quarter"), L("每年 1 月 1 日", "January 1") };
            foreach (PeriodKind k in plans.Keys.ToList()) { PeriodKind x = k; p3.Children.Add(Row(null, Period.NameOf(k), null, Pair(when[(int)k], Switch(Period.NameOf(k), true, v => plans[x] = v)))); }
            p3.Children.Add(Hint(Row(null, L("提醒时间", "Reminder time"), null, TimeBox(time, v => time = v), 9), L("没开机时，顺延到下次使用", "If the PC is off, you are reminded the next time you use it"))); p3.Children.Add(Row(null, L("开机启动", "Start with Windows"), null, Switch(L("开机启动", "Start with Windows"), auto, v => auto = v)));

            var pages = new FrameworkElement[] { p1, p2, p3 }; 
            Button next = F<Button>(w, "Next"), back = F<Button>(w, "Back"); back.Content = L("上一步", "Back"); var dots = F<StackPanel>(w, "Dots"); var host = F<Grid>(w, "Pages"); foreach (var p in pages) host.Children.Add(p);
            Action show = delegate
            {
                for (int i = 0; i < 3; i++) pages[i].Visibility = i == step ? Visibility.Visible : Visibility.Collapsed;
                if (w.IsLoaded) Motion.Stagger(pages[step]);
                back.Visibility = step == 0 ? Visibility.Collapsed : Visibility.Visible; next.Content = step == 0 ? L("开始", "Start") : step == 1 ? L("继续", "Next") : L("开始记录", "Start recording");
                dots.Children.Clear(); for (int i = 0; i < 3; i++) { var e = new Rectangle { Width = i == step ? 20 : 6, Height = 6, RadiusX = 3, RadiusY = 3, Margin = new Thickness(0, 0, 6, 0) }; e.SetResourceReference(Shape.FillProperty, i == step ? "Accent" : "Off"); dots.Children.Add(e); }
            };
            w.Tag = (Action<int>)(n => { step = n; show(); });
            back.Click += delegate { step--; show(); };
            next.Click += delegate
            {
                if (step < 2) { step++; show(); return; }
                try
                {
                    store.Create(); var v = new List<string> { "seen", Installer.Version, "lang", Lang.Code, "onboarded", DateTime.Now.ToString("yyyy-MM-dd"), "plan.time", Clock(time) };
                    foreach (var s in scopes.Where(s => !Scope.All.First(x => x.Key == s.Key).Plus)) v.AddRange(new[] { "scope." + s.Key, s.Value ? "1" : "0" }); foreach (var p in plans) v.AddRange(new[] { "plan." + p.Key, p.Value ? "1" : "0" }); v.AddRange(Period.Baseline(DateTime.Now));
                    set.Set(v.ToArray()); Installer.SetAutoStart(Installer.Self, auto); Installer.StartTray(store);
                }
                catch (Exception e) { Tell(w, L("设置没有完成：", "Setup did not finish: ") + e.Message); return; }
                done = true; var main = Home("overview"); App.MainWindow = main; main.Show(); w.Close();
            };
            w.Closed += delegate { if (!done && !again) App.Shutdown(); }; show();
            var lang = F<Button>(w, "Language"); lang.Visibility = Visibility.Visible; lang.Content = L("English", "中文"); // 只在内存里切换，完成设置时才写入
            lang.Click += delegate { Lang.En = !Lang.En; again = true; var n = Onboarding(); n.WindowStartupLocation = WindowStartupLocation.Manual; n.Left = w.Left; n.Top = w.Top; App.MainWindow = n; n.Show(); w.Close(); }; return w;
        }

        // ---------- 主窗口 ----------
        public static Window Home(string page)
        {
            var w = Open("main.xaml"); var host = F<ContentControl>(w, "Page"); var nav = F<StackPanel>(w, "Nav"); string current = "";
            var pages = new[] { Tuple.Create("overview", "\uE80F", new[] { "概览", "Overview" }), Tuple.Create("ai", "\uE99A", new[] { "AI", "AI" }), Tuple.Create("perf", "\uEC4A", new[] { "性能", "Performance" }), Tuple.Create("reports", "\uE8A5", new[] { "报告", "Reports" }), Tuple.Create("settings", "\uE713", new[] { "设置", "Settings" }) }; var tabs = new[] { "general", "scope", "plan", "privacy", "about" }; int tab = 0; var items = new List<RadioButton>(); if (page != "overview" && !tabs.Contains(page) && !pages.Any(p => p.Item1 == page)) page = "overview";
            Action<string> go = null; var place = Motion.Follow(F<Border>(w, "Pill"), F<Grid>(w, "Side"), () => items.FirstOrDefault(r => r.IsChecked == true), false); w.Loaded += delegate { place(false); }; F<Grid>(w, "Side").SizeChanged += delegate { place(false); };
            w.ContentRendered += delegate { if (current == "overview") { arriving = true; host.Content = Overview(go); arriving = false; } Motion.Stagger(host.Content);
                string seen = set.Get("seen", ""); if (seen != Installer.Version && !set.On("demo", false)) { set.Set("seen", Installer.Version); var news = Change.Since(seen); if (news.Count > 0) News(w, news); } }; // 窗口露出来时内容再入场
            var build = new Dictionary<string, Func<UIElement>> { { "overview", () => Overview(go) }, { "ai", () => AiPage(w) }, { "perf", () => PerfPage(w) }, { "reports", () => Reports(w) }, { "settings", () => SettingsPage(tab, i => { tab = i; }, i => SettingsTab(w, tabs[i], go)) } };
            go = p => { if (tabs.Contains(p)) { tab = Array.IndexOf(tabs, p); p = "settings"; } bool same = current == p; current = p; arriving = !same && w.IsLoaded; host.Content = build[p](); if (arriving) Motion.Stagger(host.Content); arriving = false; if (!same) F<ScrollViewer>(w, "Scroll").ScrollToTop(); foreach (var r in items) if ((string)r.CommandParameter == p) r.IsChecked = true; place(true); };
            foreach (var p in pages) { string k = p.Item1; var r = new RadioButton { Tag = p.Item2, CommandParameter = k, GroupName = "nav" }; r.SetResourceReference(FrameworkElement.StyleProperty, "Nav"); r.Checked += delegate { if (current != k) go(k); }; items.Add(r); if (k == "settings") F<Border>(w, "NavEnd").Child = r; else nav.Children.Add(r); }
            w.Tag = go; F<Image>(w, "Logo").Source = Logo(); F<Button>(w, "Max").Click += delegate { w.WindowState = w.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; };
            w.StateChanged += delegate { F<Grid>(w, "Root").Margin = new Thickness(w.WindowState == WindowState.Maximized ? 7 : 0); };

            var rec = F<CheckBox>(w, "Recording"); Action status = delegate
            {
                bool run = Installer.TrayRunning(store) || set.On("demo", false), on = run && !set.On("paused", false); rec.IsChecked = on;
                F<TextBlock>(w, "Status").Text = on ? L("正在记录", "Recording") : run ? L("已暂停", "Paused") : L("未运行", "Not running");
            };
            var up = F<Button>(w, "Update"); bool updating = false; Action offer = delegate { if (updating) return; string v = Updater.Available(set); up.Visibility = v == null ? Visibility.Collapsed : Visibility.Visible; up.Content = L("更新到 ", "Update to ") + v; };
            up.Click += delegate { updating = true; RunUpdate(up, s => up.Content = s, delegate { updating = false; }); };
            rec.Click += delegate { bool on = rec.IsChecked == true; set.Set("paused", on ? "0" : "1"); if (on) Installer.StartTray(store); };
            Action words = delegate
            {
                for (int i = 0; i < pages.Length; i++) items[i].Content = L(pages[i].Item3[0], pages[i].Item3[1]);
                F<Button>(w, "Min").ToolTip = L("最小化", "Minimize"); F<Button>(w, "Max").ToolTip = L("最大化", "Maximize"); F<Button>(w, "Close").ToolTip = L("关闭窗口，后台继续记录", "Close the window. Recording continues"); F<Button>(w, "AskNo").Content = L("取消", "Cancel"); AutomationProperties.SetName(rec, L("记录", "Recording")); status(); offer();
            };
            string spoken = Lang.Code; Action restyle = delegate { if (WantDark() != dark || Accent.Of(set) != tint) { Theme(WantDark()); Frame(w); go(current); } if (Lang.Code != spoken) { spoken = Lang.Code; words(); go(current); } }; Restyle = restyle;
            UserPreferenceChangedEventHandler system = delegate { w.Dispatcher.BeginInvoke(restyle); }; SystemEvents.UserPreferenceChanged += system; w.Closed += delegate { SystemEvents.UserPreferenceChanged -= system; };
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; int n = 0;
            t.Tick += delegate { try { if (set.Changed()) set.Load(); } catch (IOException) { } status(); offer(); if (++n % 10 == 0 && current == "overview" && w.WindowState != WindowState.Minimized) host.Content = Overview(go); }; t.Start();
            w.Closed += delegate { t.Stop(); App.Shutdown(); }; words(); go(page); return w;
        }

        static bool arriving; // 正在切换到新页面，只有这时才播放入场动画，定时刷新不播
        // ---------- 设置 ----------
        static Action Restyle; // 语言或外观改变后刷新主窗口
        static UIElement SettingsPage(int tab, Action<int> picked, Func<int, UIElement> build)
        {
            var body = new ContentControl { Focusable = false, Content = build(tab), Margin = new Thickness(0, 10, 0, 0) };
            return Stack(Title(L("设置", "Settings")), Segments(L("设置", "Settings"), new[] { L("通用", "General"), L("记录", "Recording"), L("报告", "Reports"), L("数据", "Data"), L("关于", "About") }, tab, i => { picked(i); body.Content = build(i); Motion.Stagger(body.Content); }), body);
        }
        static UIElement SettingsTab(Window w, string name, Action<string> go)
        {
            switch (name) { case "scope": return ScopePage(w, go); case "plan": return PlanPage(w); case "privacy": return Privacy(w, go); case "about": return About(w); default: return General(); }
        }
        // 折叠的一行：右侧显示摘要，点开才列出内容。刷新页面后保持展开状态
        static readonly HashSet<string> unfolded = new HashSet<string>();
        static UIElement Fold(string key, string title, string summary, StackPanel body)
        {
            var arrow = T("", 10, "Ink2"); arrow.SetResourceReference(TextBlock.FontFamilyProperty, "Icons"); arrow.VerticalAlignment = VerticalAlignment.Center; arrow.Margin = new Thickness(10, 1, 0, 0); var c = new StackPanel { Orientation = Orientation.Horizontal }; c.Children.Add(T(summary, 14, "Ink")); c.Children.Add(arrow); var inner = At(body, 20, 0, 0, 0);
            arrow.Text = "\uE70D"; inner.Visibility = unfolded.Contains(key) ? Visibility.Visible : Visibility.Collapsed; Motion.Turn(arrow, unfolded.Contains(key) ? 180 : 0, false);
            var b = B("", "Quiet", delegate { bool open = !unfolded.Remove(key); if (open) unfolded.Add(key); Motion.Turn(arrow, open ? 180 : 0, true); Motion.Unfold(inner, open); }); b.Content = c; AutomationProperties.SetName(b, title); return Stack(Row(null, title, null, b), inner);
        }
        static Border Choice(string title, string[] labels, int current, Action<int> pick) { return Row(null, title, null, Segments(title, labels, current, pick), 10); }
        static UIElement General()
        {
            var looks = new[] { "", "light", "dark" };
            var dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (Accent a in Accent.All) { Accent x = a; string n = L(a.Name[0], a.Name[1]); var r = new RadioButton { GroupName = "accent", IsChecked = a == Accent.Of(set), Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(a.Main(dark))), ToolTip = n }; AutomationProperties.SetName(r, n); r.SetResourceReference(FrameworkElement.StyleProperty, "Swatch"); r.Checked += delegate { set.Set("accent", x.Key); Restyle(); }; dots.Children.Add(r); }
            return Stack(Choice(L("外观", "Appearance"), new[] { L("跟随系统", "System"), L("浅色", "Light"), L("深色", "Dark") }, Array.IndexOf(looks, Look), i => { set.Set("theme", looks[i]); Restyle(); }),
                Row(null, L("主题色", "Accent colour"), null, dots),
                Choice(L("语言", "Language"), new[] { "中文", "English" }, Lang.En ? 1 : 0, i => { if (Lang.En != (i == 1)) { Lang.Toggle(set); Restyle(); } }),
                Row(null, L("开机启动", "Start with Windows"), null, Switch(L("开机启动", "Start with Windows"), Installer.AutoStart(), v => Installer.SetAutoStart(Installer.Self, v))));
        }
        static UIElement About(Window w)
        {
            const string home = "https://github.com/JINGQINLIN/WinRecap"; Func<string, Button> link = u => B(L("打开", "Open"), "Quiet", delegate { Process.Start(u); });
            var name = Stack(T("WinRecap", 26, "Ink", true), T(Installer.Version, 14, "Ink2")); name.VerticalAlignment = VerticalAlignment.Center; name.Margin = new Thickness(18, 0, 0, 0);
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 22, 0, 20) }; head.Children.Add(new Image { Source = Logo(), Width = 64, Height = 64 }); head.Children.Add(name);
            return Stack(head, UpdateRows(), Row(null, L("更新内容", "What's new"), null, B(L("查看", "View"), "Quiet", delegate { News(w, Change.All()); })), Row(null, L("项目主页", "Project page"), null, link(home)), Row(null, L("反馈", "Feedback"), null, link(home + "/issues")), Row(null, L("许可证", "License"), null, T("MIT", 14, "Ink2")));
        }

        static UIElement ScopePage(Window w, Action<string> go)
        {
            var p = new StackPanel(); Func<Scope, UIElement> line = s => Hint(Row(s.Glyph, s.Title, null, Switch(s.Title, set.Scope(s.Key), v => set.Set("scope." + s.Key, v ? "1" : "0"))), s.Detail);
            foreach (Scope s in Scope.All.Where(s => !s.Plus)) p.Children.Add(line(s));
            // 增强报告：打开前说清楚会多记什么；关闭后可以把已有的一起删掉
            var extra = new StackPanel(); foreach (Scope s in Scope.All.Where(s => s.Plus)) extra.Children.Add(line(s)); bool on = set.On("plus", false); extra.Visibility = on ? Visibility.Visible : Visibility.Collapsed; extra.Margin = new Thickness(20, 0, 0, 0); CheckBox main = null; bool quiet = false; Action<bool> show = v => { quiet = true; main.IsChecked = v; quiet = false; };
            main = Switch(L("增强报告", "Enhanced reports"), on, v =>
            {
                if (quiet) return; if (!v) { set.Set("plus", "0"); Motion.Unfold(extra, false); if (store.HasPlus) Ask(w, L("同时删除已收集的内容？", "Delete what was collected too?"), L("键盘习惯、暴躁点击和鼠标画。无法恢复。", "Keyboard habits, rage clicks and mouse painting. This cannot be undone."), L("删除", "Delete"), delegate { set.Set("plus.wiped", DateTime.UtcNow.Ticks.ToString()); store.DeletePlus(); }, L("保留", "Keep")); return; }
                show(false); Ask(w, L("开启增强报告？", "Turn on enhanced reports?"), L("会额外记录：\n· 每个键每天按了几次，每小时和每个程序里各敲了多少\n· 在同一处连续快速点击的次数\n· 鼠标在屏幕上经过的位置\n\n不记录打了什么字、按键的先后顺序和屏幕内容，全部只留在这台电脑。杀毒软件可能会提醒程序在监听键盘。", "This also records:\n· how often each key is pressed per day, and how much you type per hour and per program\n· repeated fast clicks on one spot\n· where the mouse passes on screen\n\nIt never records what you type, the order of keys, or the screen. Everything stays on this PC. Antivirus software may warn that the program listens to the keyboard."), L("开启", "Turn on"), delegate { set.Set("plus", "1"); show(true); Refill(extra, line); Motion.Unfold(extra, true); });
            });
            p.Children.Add(At((FrameworkElement)Row("\uE794", L("增强报告", "Enhanced reports"), null, main), 0, 22, 0, 0)); p.Children.Add(extra); return p;
        }

        static void Refill(StackPanel p, Func<Scope, UIElement> line) { p.Children.Clear(); foreach (Scope s in Scope.All.Where(s => s.Plus)) p.Children.Add(line(s)); }
        static UIElement PlanPage(Window w)
        {
            var chips = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; var next = T("", 14, "Ink2"); next.VerticalAlignment = VerticalAlignment.Center;
            Action fill = delegate { var p = Enum.GetValues(typeof(PeriodKind)).Cast<PeriodKind>().Where(set.Plan).Select(k => Period.Of(k, DateTime.Now)).OrderBy(x => x.End).FirstOrDefault(); next.Text = p == null ? L("无", "None") : p.Name + " · " + When(p.Kind, set.Time); };
            string[] names = { L("周", "Week"), L("月", "Month"), L("季", "Quarter"), L("年", "Year") };
            foreach (PeriodKind k in Enum.GetValues(typeof(PeriodKind)))
            {
                PeriodKind x = k; var c = new System.Windows.Controls.Primitives.ToggleButton { Content = names[(int)k], IsChecked = set.Plan(k) }; c.SetResourceReference(FrameworkElement.StyleProperty, "Chip"); AutomationProperties.SetName(c, Period.NameOf(k));
                c.Click += delegate { set.Set("plan." + x, c.IsChecked == true ? "1" : "0", "done." + x, Period.Of(x, DateTime.Now).Prev().Key); fill(); }; chips.Children.Add(c);
            }
            fill(); return Stack(Row(null, L("自动生成", "Create automatically"), null, chips), Hint(Row(null, L("提醒时间", "Reminder time"), null, TimeBox(set.Time, v => { set.Set("plan.time", Clock(v)); fill(); })), L("没开机时，顺延到下次使用", "If the PC is off, you are reminded the next time you use it")), Row(null, L("下一份", "Next"), null, next, 16), Keep(w));
        }

        // ---------- 更新 ----------
        // 下载完成后由新版本接手：它会关掉这个窗口，替换程序，再重新打开
        static async void RunUpdate(Button b, Action<string> say, Action failed)
        {
            b.IsEnabled = false; say(L("正在下载…", "Downloading…")); string v = Updater.Available(set), file = null, err = null;
            await Task.Run(delegate { try { file = Updater.Download(v); Updater.Launch(file, store, true); } catch (Exception e) { err = e.Message; } });
            if (err == null) { say(L("正在更新…", "Updating…")); return; }
            b.IsEnabled = true; failed(); Tell(App.MainWindow, err);
        }
        static UIElement UpdateRows()
        {
            Button b = null; Action show = delegate { string v = Updater.Available(set); b.Content = v == null ? L("检查更新", "Check for updates") : L("更新到 ", "Update to ") + v; };
            b = B("", "Quiet", async delegate
            {
                if (Updater.Available(set) != null) { RunUpdate(b, s => b.Content = s, show); return; }
                b.IsEnabled = false; b.Content = L("正在检查…", "Checking…"); string err = null; await Task.Run(delegate { try { Updater.Check(store); } catch (Exception e) { err = e.Message; } });
                b.IsEnabled = true; set.Load(); show(); if (err != null) Tell(App.MainWindow, err); else if (Updater.Available(set) == null) b.Content = L("已是最新", "Up to date");
            }); show();
            return Stack(Row(null, L("更新", "Updates"), null, b), Row(null, L("自动检查更新", "Check for updates automatically"), null, Switch(L("自动检查更新", "Check for updates automatically"), set.On("update.auto", true), v => set.Set("update.auto", v ? "1" : "0"))));
        }

        static UIElement Privacy(Window w, Action<string> go)
        {
            var p = new StackPanel(); UIElement wipe;
            p.Children.Add(Row(null, L("记录文件", "Record files"), null, B(L("打开文件夹", "Open folder"), "Quiet", delegate { Process.Start(Native.Explorer, "\"" + store.DataDir + "\""); })));
            wipe = (Row(null, L("删除全部记录", "Delete all records"), null, B(L("删除…", "Delete…"), "Quiet", delegate { Ask(w, L("删除全部记录？", "Delete all records?"), L("无法恢复。已生成的报告会保留。", "This cannot be undone. Reports you already have are kept."), L("永久删除", "Delete permanently"), delegate { store.DeleteData(); set.Set("wiped", DateTime.UtcNow.Ticks.ToString(), "ai.since", DateTime.Now.ToString("yyyy-MM-dd")); go("privacy"); }); })));
            Button save = null; save = B(L("立即备份", "Back up now"), "Quiet", delegate { try { store.Backup(); go("privacy"); } catch (Exception e) { Tell(w, e.Message); } });
            var copies = new StackPanel(); string latest = L("无", "None");
            foreach (string b in store.Backups())
            {
                string dir = b; DateTime? t = Store.BackupTime(b); if (t == null) continue; string when = L(t.Value.Month + " 月 " + t.Value.Day + " 日 " + t.Value.ToString("H:mm"), t.Value.ToString("MMM d, H:mm", System.Globalization.CultureInfo.InvariantCulture)); Button back = null; latest = when;
                back = B(L("恢复", "Restore"), "Quiet", delegate
                {
                    Ask(w, L("恢复到 " + when + "？", "Restore from " + when + "?"), L("设置会换回当时的，之后的记录会保留。", "Settings go back to that time. Later records are kept."), L("恢复", "Restore"), async delegate
                    {
                        back.IsEnabled = false; back.Content = L("正在恢复…", "Restoring…"); string err = null; await Task.Run(delegate { try { Installer.WithoutTray(store, delegate { store.Backup(dir); store.Restore(dir); }); } catch (Exception e) { err = e.Message; } });
                        set.Load(); Lang.Load(set); Restyle(); go("privacy"); Tell(w, err ?? L("已恢复", "Restored"));
                    });
                }); copies.Children.Insert(0, Row(null, when, null, back, 9));
            }
            save.HorizontalAlignment = HorizontalAlignment.Left; copies.Children.Add(At(save, 0, 14, 0, 14)); p.Children.Add(Fold("backup", L("备份", "Backups"), latest, copies));
            var hidden = store.Hidden(); var seen = new Dictionary<string, AppUse>(); foreach (var d in store.LoadRange(DateTime.Today.AddDays(-30), DateTime.MaxValue)) foreach (var a in d.Apps) { if (a.Key == Day.HiddenKey || Category.SystemParts.Contains(a.Key)) continue; AppUse u; if (!seen.TryGetValue(a.Key, out u)) seen[a.Key] = u = new AppUse { Name = a.Value.Name }; u.Add(a.Value); }
            var hides = new StackPanel(); int seenHidden = hidden.Count;
            foreach (string h in hidden.OrderBy(x => x)) { string k = h; hides.Children.Add(Row(null, h, null, B(L("取消隐藏", "Unhide"), "Quiet", delegate { store.RemoveHidden(k); go("privacy"); }), 9)); }
            foreach (var a in seen.Where(x => !hidden.Contains(x.Key)).OrderByDescending(x => x.Value.Hours.Sum()).Take(30)) { string k = a.Key, n = Lang.Term(a.Value.Name); hides.Children.Add(Row(null, n, null, B(L("隐藏", "Hide"), "Quiet", delegate { Ask(w, L("隐藏“" + n + "”？", "Hide " + n + "?"), L("历史记录里的名称会一并抹去，无法找回。", "The name is also removed from past records and cannot be brought back."), L("隐藏", "Hide"), delegate { store.AddHidden(k); store.PurgeHidden(store.Hidden()); go("privacy"); }); }), 9)); }
            p.Children.Add(Fold("hidden", L("隐藏程序", "Hidden programs"), seenHidden == 0 ? L("无", "None") : L(seenHidden + " 个", seenHidden.ToString()), hides)); p.Children.Add(wipe);
            return p;
        }

        // ---------- 提示 ----------
        // 主窗口里从底部浮出一条，几秒后自己收起；其他窗口用同样风格的小窗
        static DispatcherTimer snack;
        public static void Tell(Window w, string text)
        {
            var s = w == null || !w.IsVisible ? null : F<Border>(w, "Snack"); if (s == null) { Notice(w, text); return; }
            F<TextBlock>(w, "SnackText").Text = text; s.Visibility = Visibility.Visible; Motion.Rise(s, 0, 60); if (snack != null) snack.Stop(); var t = snack = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Min(9, 3 + text.Length * .07)) };
            Action hide = delegate { t.Stop(); if (!Motion.On) { s.Visibility = Visibility.Collapsed; return; } var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)); a.Completed += delegate { if (snack == t) s.Visibility = Visibility.Collapsed; }; s.BeginAnimation(UIElement.OpacityProperty, a); }; t.Tick += delegate { hide(); }; t.Start();
        }
        static void Notice(Window owner, string text)
        {
            var w = new Window { Title = "WinRecap", Width = 420, SizeToContent = SizeToContent.Height, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = owner == null, UseLayoutRounding = true, Icon = Logo(), WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner }; if (owner != null && owner.IsVisible) w.Owner = owner; w.SetResourceReference(Control.FontFamilyProperty, "Body");
            var ok = B(L("好", "OK"), "Primary", delegate { w.Close(); }); ok.HorizontalAlignment = HorizontalAlignment.Right; ok.MinWidth = 88; ok.IsDefault = ok.IsCancel = true; ok.Margin = new Thickness(0, 22, 0, 0); var name = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) }; name.Children.Add(new Image { Source = Logo(), Width = 20, Height = 20, Margin = new Thickness(0, 0, 10, 0) }); name.Children.Add(T("WinRecap", 15, "Ink", true));
            var card = new Border { Child = Stack(name, T(text, 14, "Ink2"), ok), CornerRadius = new CornerRadius(14), Padding = new Thickness(26, 24, 26, 22), Margin = new Thickness(24), BorderThickness = new Thickness(1), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 26, ShadowDepth = 6, Direction = 270, Opacity = .24 } }; card.SetResourceReference(Border.BackgroundProperty, "Surface"); card.SetResourceReference(Border.BorderBrushProperty, "Line");
            w.Content = card; card.MouseLeftButtonDown += delegate { w.DragMove(); }; w.Loaded += delegate { Motion.Pop(card, .9); ok.Focus(); }; w.ShowDialog();
        }
        // 界面还没建立时的出错提示。连自己的小窗都画不出来，才用系统的
        public static void Fail(Store s, string text) { try { Setup(s); Notice(null, text); } catch (Exception) { MessageBox.Show(text, "WinRecap"); } }

        // 更新后第一次打开时显示，平时在“关于”里看
        static void News(Window w, List<Change> list)
        {
            var o = F<Grid>(w, "News"); var p = F<StackPanel>(w, "NewsList"); var ok = F<Button>(w, "NewsOk"); bool one = list.Count == 1; F<TextBlock>(w, "NewsTitle").Text = one ? "WinRecap " + list[0].Version : L("更新内容", "What's new"); ok.Content = L("好", "OK"); p.Children.Clear();
            foreach (var c in list)
            {
                if (!one) p.Children.Add(At(T(c.Version, 15, "Ink", true), 0, 18, 0, 2));
                foreach (string s in c.Lines) { var g = new Grid { Margin = new Thickness(0, 11, 0, 0) }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Lang.En ? 78 : 50) }); g.ColumnDefinitions.Add(new ColumnDefinition()); int cut = s.IndexOfAny(new[] { '：', ':' }); var kind = T(s.Substring(0, cut), 12, "Ink2", true); var tag = new Border { Child = kind, CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 1, 7, 2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; tag.SetResourceReference(Border.BackgroundProperty, "Sunk"); g.Children.Add(tag); var t = T(s.Substring(cut + 1).Trim(), 14); Grid.SetColumn(t, 1); g.Children.Add(t); p.Children.Add(g); }
            }
            RoutedEventHandler click = null; KeyEventHandler esc = null; Action end = delegate { ok.Click -= click; w.PreviewKeyDown -= esc; o.Visibility = Visibility.Collapsed; }; click = delegate { end(); }; esc = delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; end(); } }; ok.Click += click; w.PreviewKeyDown += esc;
            o.Visibility = Visibility.Visible; if (Motion.On) o.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140))); Motion.Pop((FrameworkElement)o.Children[0], .9); Motion.Stagger(p); ok.Focus();
        }

        static void Ask(Window w, string title, string body, string yes, Action ok, string keep = null, Action cancel = null)
        {
            var o = F<Grid>(w, "Overlay"); var b = F<Button>(w, "AskYes"); var no = F<Button>(w, "AskNo"); F<TextBlock>(w, "AskTitle").Text = title; F<TextBlock>(w, "AskBody").Text = body; b.Content = yes; no.Content = keep ?? L("取消", "Cancel"); o.Visibility = Visibility.Visible; if (Motion.On) o.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140))); Motion.Pop((FrameworkElement)o.Children[0], .9); no.Focus();
            RoutedEventHandler y = null, n = null; KeyEventHandler esc = null; Action end = delegate { b.Click -= y; no.Click -= n; w.PreviewKeyDown -= esc; o.Visibility = Visibility.Collapsed; };
            y = delegate { end(); try { ok(); } catch (IOException e) { Tell(w, e.Message); } }; n = delegate { end(); if (cancel != null) cancel(); }; esc = delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; n(null, null); } }; b.Click += y; no.Click += n; w.PreviewKeyDown += esc;
        }
    }
}
