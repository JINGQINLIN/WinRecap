using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WinRecap
{
    // 刻度仪表，和刻度盘同一套视觉语言
    class Gauge : FrameworkElement
    {
        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register("Value", typeof(double), typeof(Gauge), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        bool first = true;
        public void To(double v) { if (!SystemParameters.ClientAreaAnimation) { SetValue(ValueProperty, v); return; } var a = Motion.To(v, first ? 1200 : 700); Timeline.SetDesiredFrameRate(a, first ? 60 : 30); first = false; BeginAnimation(ValueProperty, a); }
        protected override void OnRender(DrawingContext g)
        {
            const int n = 45; double s = Math.Min(ActualWidth, ActualHeight), v = (double)GetValue(ValueProperty) / 100 * n; var c = new Point(ActualWidth / 2, ActualHeight / 2); Color a = Paint.Of(this, "AccentSoft"), b = Paint.Of(this, "Accent"), off = Paint.Of(this, "Track");
            for (int i = 0; i < n; i++)
            {
                double t = (-135 + 270.0 * i / (n - 1)) * Math.PI / 180, lit = Math.Max(0, Math.Min(1, v - i)); Color on = Paint.Mix(a, b, (double)i / (n - 1)); var p = new Pen(new SolidColorBrush(Paint.Mix(off, on, lit)), s * .021) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                g.DrawLine(p, new Point(c.X + s * .4 * Math.Sin(t), c.Y - s * .4 * Math.Cos(t)), new Point(c.X + s * .475 * Math.Sin(t), c.Y - s * .475 * Math.Cos(t)));
            }
        }
    }

    // 最近 60 秒的曲线，最多两条，共用一个纵轴；鼠标移上去看某一秒的数值
    class Trend : FrameworkElement
    {
        public const int Points = 61; public List<double>[] Series; public double Max; public Func<double, string> Text; int hover = -1; const double Top = 8, Bottom = 20;
        // 新的一秒从右边滑进来
        static readonly DependencyProperty ShiftProperty = DependencyProperty.Register("Shift", typeof(double), typeof(Trend), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public void Advance() { if (!Motion.On) { InvalidateVisual(); return; } var a = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(600)) { EasingFunction = new Glide() }; Timeline.SetDesiredFrameRate(a, 30); BeginAnimation(ShiftProperty, a); }
        public Trend() { Height = 170; Cursor = Cursors.Cross; MouseMove += (o, e) => { hover = (int)Math.Round(e.GetPosition(this).X / Math.Max(1, ActualWidth) * (Points - 1)); InvalidateVisual(); }; MouseLeave += delegate { hover = -1; InvalidateVisual(); }; }
        // 没有固定上限时，取能容纳数据的整数刻度
        static double Nice(double v) { double u = 1024; while (u * 1000 < v) u *= 1024; double k = v / u; foreach (double s in new[] { 1, 2, 5, 10, 20, 50, 100, 200, 500, 1000.0 }) if (k <= s) return s * u; return v; }
        FormattedText F(string s, string brush, double size = 11) { return new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface((FontFamily)FindResource("Body"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, (Brush)FindResource(brush), VisualTreeHelper.GetDpi(this).PixelsPerDip); }
        protected override void OnRender(DrawingContext g)
        {
            double w = ActualWidth, h = ActualHeight - Bottom, max = Max > 0 ? Max : Nice(Series.SelectMany(s => s).DefaultIfEmpty(0).Max()); g.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight)); var grid = new Pen((Brush)FindResource("Line"), 1);
            double shift = hover >= 0 ? 0 : (double)GetValue(ShiftProperty); Func<int, double, Point> at = (i, v) => new Point((i + shift) * w / (Points - 1), h - (h - Top) * Math.Min(1, v / max)); for (int i = 0; i <= 2; i++) { double y = Math.Round(Top + (h - Top) * i / 2) + .5; g.DrawLine(grid, new Point(0, y), new Point(w, y)); }
            g.PushClip(new RectangleGeometry(new Rect(0, 0, w, h + 2)));
            for (int k = Series.Length - 1; k >= 0; k--)
            {
                var s = Series[k]; if (s.Count < 2) continue; Color c = Paint.Of(this, k == 0 ? "Accent" : "Ink2"); int from = Points - s.Count; var line = new StreamGeometry(); var area = new StreamGeometry();
                using (var p = line.Open()) { p.BeginFigure(at(from, s[0]), false, false); p.PolyLineTo(s.Skip(1).Select((v, i) => at(from + i + 1, v)).ToList(), true, true); }
                using (var p = area.Open()) { p.BeginFigure(at(from, 0), true, true); p.PolyLineTo(s.Select((v, i) => at(from + i, v)).Concat(new[] { at(Points - 1, 0) }).ToList(), false, false); }
                g.DrawGeometry(new LinearGradientBrush(Color.FromArgb(k == 0 ? (byte)60 : (byte)30, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B), 90), null, area); g.DrawGeometry(null, new Pen(new SolidColorBrush(c), 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, line);
            }
            g.Pop(); var top = F(Text(max), "Ink2"); g.DrawText(top, new Point(0, Top + 3)); var a = F(Lang.T("60 秒前", "60 s ago"), "Ink2"); g.DrawText(a, new Point(0, h + 5)); var b = F(Lang.T("现在", "Now"), "Ink2"); g.DrawText(b, new Point(w - b.Width, h + 5));
            if (hover < 0 || hover >= Points || hover < Points - Series[0].Count) return; double x = at(hover, 0).X; g.DrawLine(new Pen((Brush)FindResource("Off"), 1), new Point(x, Top), new Point(x, h)); var parts = new List<string>();
            for (int k = 0; k < Series.Length; k++) { double v = Series[k][hover - (Points - Series[k].Count)]; g.DrawEllipse(new SolidColorBrush(Paint.Of(this, k == 0 ? "Accent" : "Ink2")), new Pen((Brush)FindResource("Surface"), 2), at(hover, v), 5, 5); parts.Add((Series.Length > 1 ? k == 0 ? "↓ " : "↑ " : "") + Text(v)); }
            var tip = F(string.Join("   ", parts), "Ink", 12); double tx = Math.Max(0, Math.Min(w - tip.Width - 16, x + 10)); g.DrawRoundedRectangle((Brush)FindResource("Sunk"), null, new Rect(tx, Top + 4, tip.Width + 16, tip.Height + 8), 6, 6); g.DrawText(tip, new Point(tx + 8, Top + 8));
        }
    }

    // 每个逻辑处理器一根柱子
    class CoreBars : FrameworkElement
    {
        public double[] Values = new double[0]; public CoreBars() { Height = 54; }
        protected override void OnRender(DrawingContext g)
        {
            int n = Values.Length; if (n == 0) return; double gap = n > 48 ? 2 : 6, w = (ActualWidth - gap * (n - 1)) / n, r = Math.Min(4, w / 2), h = ActualHeight; var off = (Brush)FindResource("Track"); var on = (Brush)FindResource("Accent"); if (w <= 0) return;
            for (int i = 0; i < n; i++) { double x = i * (w + gap), t = h * Values[i] / 100; var clip = new RectangleGeometry(new Rect(x, 0, w, h), r, r); g.DrawGeometry(off, null, clip); g.PushClip(clip); g.DrawRectangle(on, null, new Rect(x, h - t, w, t)); g.Pop(); }
        }
    }

    static class Paint
    {
        public static Color Of(FrameworkElement e, string key) { return ((SolidColorBrush)e.FindResource(key)).Color; }
        public static Color Mix(Color a, Color b, double t) { return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t)); }
    }

    static partial class Ui
    {
        static string Bytes(double v) { string[] u = { "B", "KB", "MB", "GB", "TB" }; int i = 0; while (v >= 1000 && i < 4) { v /= 1024; i++; } return v.ToString(i == 0 || v >= 100 ? "0" : v >= 10 ? "0.#" : "0.##", CultureInfo.InvariantCulture) + " " + u[i]; }
        static string Rate(double v) { return Bytes(v) + "/s"; }
        static string Pct(double v) { return v.ToString(v < 10 && v > 0 ? "0.#" : "0", CultureInfo.InvariantCulture) + "%"; }
        static string Num(double v) { return v.ToString("#,0", CultureInfo.InvariantCulture); }
        static string Span(TimeSpan t) { return t.TotalDays >= 1 ? L((int)t.TotalDays + " 天 " + t.Hours + " 小时", (int)t.TotalDays + " d " + t.Hours + " h") : L(t.Hours + " 小时 " + t.Minutes + " 分钟", t.Hours + " h " + t.Minutes + " min"); }
        static int perfPick; static bool perfMemory; // 切换页面后保留选择

        // 数值网格：名称在上，数值在下。只在项目变化时重建，平时只换文字
        class Facts
        {
            public readonly Grid View = new Grid { Margin = new Thickness(0, 6, 0, 0) }; readonly List<TextBlock> values = new List<TextBlock>(); string shape = "";
            public void Show(List<string[]> items)
            {
                items = items.Where(i => !string.IsNullOrEmpty(i[1])).ToList(); string s = string.Join("|", items.Select(i => i[0]));
                if (s != shape)
                {
                    shape = s; values.Clear(); View.Children.Clear(); View.RowDefinitions.Clear(); View.ColumnDefinitions.Clear(); for (int i = 0; i < 4; i++) View.ColumnDefinitions.Add(new ColumnDefinition());
                    for (int i = 0; i < items.Count; i++) { if (i % 4 == 0) View.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); var v = T("", 17, "Ink", true); v.TextWrapping = TextWrapping.NoWrap; v.TextTrimming = TextTrimming.CharacterEllipsis; values.Add(v); var c = At(Stack(T(items[i][0], 12, "Ink2"), v), 0, 14, 12, 0); Grid.SetRow(c, i / 4); Grid.SetColumn(c, i % 4); View.Children.Add(c); }
                }
                for (int i = 0; i < items.Count; i++) if (values[i].Text != items[i][1]) values[i].Text = items[i][1];
            }
        }

        static int perfTab; static IEnumerable<Part> Parts(DependencyObject o) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var c = VisualTreeHelper.GetChild(o, i); var p = c as Part; if (p != null) yield return p; else foreach (var x in Parts(c)) yield return x; } }
        static UIElement PerfPage(Window w)
        {
            var page = new StackPanel(); var root = new StackPanel(); var config = new StackPanel(); config.Children.Add(At(T(L("正在读取…", "Reading…"), 14, "Ink2"), 5, 0, 0, 0)); var head = new Grid(); head.Children.Add(Title(L("性能", "Performance"))); page.Children.Add(head); page.Children.Add(root); page.Children.Add(config);
            Action<bool> side = move => { root.Visibility = perfTab == 0 ? Visibility.Visible : Visibility.Collapsed; config.Visibility = perfTab == 1 ? Visibility.Visible : Visibility.Collapsed; if (!move) return; Motion.Stagger(perfTab == 0 ? root : config); if (perfTab == 1) foreach (var p in Parts(config)) p.Enter(80); };
            var tabs = Segments(L("性能", "Performance"), new[] { L("实时", "Live"), L("配置", "Specs") }, perfTab, i => { perfTab = i; side(true); }); tabs.HorizontalAlignment = HorizontalAlignment.Right; tabs.VerticalAlignment = VerticalAlignment.Top; tabs.Margin = new Thickness(0, 4, 0, 0); head.Children.Add(tabs); side(false);
            string[] names = { L("处理器", "CPU"), L("显卡", "GPU"), L("内存", "Memory"), L("硬盘", "Disk") }; var history = Enumerable.Range(0, 6).Select(i => new List<double>()).ToArray(); PerfSample now = null; Specs spec = null; bool alive = true, ticked = false; Action paint = null;

            // 四个仪表，点选后下方显示对应的详情
            var dials = new Grid(); var gauges = new Gauge[4]; var reads = new TextBlock[4]; string group = Guid.NewGuid().ToString();
            for (int i = 0; i < 4; i++)
            {
                int n = i; dials.ColumnDefinitions.Add(new ColumnDefinition()); var g = gauges[i] = new Gauge { Width = 132, Height = 132 }; var v = reads[i] = T("–", 30, "Ink", true); v.HorizontalAlignment = HorizontalAlignment.Center; v.VerticalAlignment = VerticalAlignment.Center; var name = T(names[i], 13, "Ink2"); name.HorizontalAlignment = HorizontalAlignment.Center; name.VerticalAlignment = VerticalAlignment.Bottom; name.Margin = new Thickness(0, 0, 0, 6);
                var face = new Grid(); face.Children.Add(g); face.Children.Add(v); face.Children.Add(name); var r = new RadioButton { Content = face, GroupName = group, IsChecked = i == perfPick, Margin = new Thickness(i == 0 ? 0 : 5, 0, i == 3 ? 0 : 5, 0) }; AutomationProperties.SetName(r, names[i]); r.SetResourceReference(FrameworkElement.StyleProperty, "Card"); r.Checked += delegate { perfPick = n; paint(); }; Grid.SetColumn(r, i); dials.Children.Add(r);
            }
            root.Children.Add(dials);

            var device = T("", 17, "Ink", true); device.TextTrimming = TextTrimming.CharacterEllipsis; device.TextWrapping = TextWrapping.NoWrap; var chart = new Trend { Text = Pct, Max = 100 }; var cores = new CoreBars(); var facts = new Facts(); var drives = new StackPanel();
            root.Children.Add(At(device, 0, 26, 0, 8)); root.Children.Add(chart); root.Children.Add(At(cores, 0, 14, 0, 0)); root.Children.Add(facts.View); root.Children.Add(At(drives, 0, 16, 0, 0));

            // 网络
            var down = T("", 14, "Ink", true); var rise = T("", 14, "Ink", true); Func<string, string, TextBlock, StackPanel> key = (brush, label, val) => { var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Bottom }; var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 1, 7, 0) }; dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, brush); p.Children.Add(dot); p.Children.Add(At(T(label, 13, "Ink2"), 0, 0, 7, 0)); p.Children.Add(val); return p; };
            var legend = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; legend.Children.Add(key("Accent", L("下载", "Down"), down)); legend.Children.Add(key("Ink2", L("上传", "Up"), rise)); var nh = new Grid(); nh.Children.Add(T(L("网络", "Network"), 17, "Ink", true)); nh.Children.Add(legend);
            var traffic = new Trend { Text = Rate, Series = new[] { history[4], history[5] }, Height = 130 }; var link = T("", 13, "Ink2"); root.Children.Add(At(nh, 0, 36, 0, 2)); root.Children.Add(At(link, 0, 0, 0, 8)); root.Children.Add(traffic);

            // 进程
            var ph = new Grid(); ph.Children.Add(T(L("进程", "Processes"), 17, "Ink", true)); var by = Segments(L("排序", "Sort by"), new[] { names[0], names[2] }, perfMemory ? 1 : 0, i => { perfMemory = i == 1; paint(); }); by.HorizontalAlignment = HorizontalAlignment.Right; ph.Children.Add(by); root.Children.Add(At(ph, 0, 36, 0, 6));
            var rows = Enumerable.Range(0, 6).Select(i => new ProcRow()).ToList(); foreach (var r in rows) root.Children.Add(r.View); var known = new Dictionary<string, string>(); foreach (var d in store.LoadRange(DateTime.Today.AddDays(-7), DateTime.MaxValue)) foreach (var a in d.Apps) known[a.Key] = a.Value.Name; var hidden = store.Hidden();

            // 配置
            Button copy = null; var list = new List<string[]>(); Action<PerfSample> rig = null;

            paint = delegate
            {
                chart.Series = new[] { history[perfPick] }; if (ticked) chart.Advance(); else chart.InvalidateVisual(); if (now == null) return; var s = now; double[] v = { s.Cpu, s.Gpu, s.Mem, s.Disk }; for (int i = 0; i < 4; i++) { gauges[i].To(v[i]); reads[i].Text = Math.Round(v[i]) + "%"; }
                if (rig != null && perfTab == 1) rig(s); cores.Visibility = perfPick == 0 ? Visibility.Visible : Visibility.Collapsed; cores.Values = s.Cores; cores.InvalidateVisual(); drives.Visibility = perfPick == 3 ? Visibility.Visible : Visibility.Collapsed; var f = new List<string[]>(); Action<string, string, string> add = (zh, en, t) => f.Add(new[] { L(zh, en), t }); var c = spec ?? new Specs();
                if (perfPick == 0)
                {
                    device.Text = c.Cpu; add("频率", "Clock", s.Clock > 0 ? (s.Clock / 1000).ToString("0.00") + " GHz" : ""); add("基准频率", "Base clock", c.BaseClock > 0 ? (c.BaseClock / 1000).ToString("0.00") + " GHz" : ""); add("功耗", "Power", s.Power > 0 ? s.Power.ToString("0.0") + " W" : "");
                    add("核心 / 线程", "Cores / threads", c.Cores > 0 ? c.Cores + " / " + c.Threads : ""); add("缓存 L2 / L3", "Cache L2 / L3", c.L3 > 0 ? c.L2.ToString("0.#") + " / " + c.L3.ToString("0.#") + " MB" : ""); add("进程 / 线程", "Processes / threads", Num(s.Processes) + " / " + Num(s.Threads)); add("句柄", "Handles", Num(s.Handles));
                }
                else if (perfPick == 1)
                {
                    var g = s.Gpus.OrderByDescending(x => x.Busy).ThenByDescending(x => x.Total).FirstOrDefault() ?? new GpuLoad(); device.Text = g.Name ?? L("没有检测到显卡", "No GPU found"); Func<string, string> eng = p => { var m = g.Engines.Where(x => x.Key.StartsWith(p, StringComparison.OrdinalIgnoreCase)).Select(x => x.Value).ToList(); return m.Count == 0 ? "" : Pct(m.Max()); };
                    add("3D", "3D", eng("3D")); add("计算", "Compute", eng("Compute")); add("视频", "Video", eng("Video")); add("复制", "Copy", eng("Copy")); add("专用显存", "Dedicated memory", Bytes(g.Used) + " / " + Bytes(g.Total)); add("共享显存", "Shared memory", Bytes(g.Shared)); add("驱动", "Driver", s.Gpus.Count == 1 ? c.Driver : "");
                }
                else if (perfPick == 2)
                {
                    device.Text = c.Memory; add("使用中", "In use", Bytes(s.MemTotal - s.MemFree)); add("可用", "Available", Bytes(s.MemFree)); add("已提交", "Committed", Bytes(s.Commit) + " / " + Bytes(s.CommitLimit)); add("系统缓存", "System cache", Bytes(s.Cache)); add("分页池", "Paged pool", Bytes(s.Paged)); add("非分页池", "Non-paged pool", Bytes(s.Nonpaged)); add("类型", "Type", c.MemoryKind); add("频率", "Speed", c.MemorySpeed);
                }
                else
                {
                    var d = s.Disks.OrderByDescending(x => x.Busy).FirstOrDefault() ?? new DiskLoad(); string[] m; if (!c.Disks.TryGetValue(d.Index, out m)) m = new[] { d.Letters, "", "", "" }; device.Text = m[0]; add("读取", "Read", Rate(d.Read)); add("写入", "Write", Rate(d.Write)); add("响应时间", "Response time", d.Latency.ToString("0.0#") + " ms"); add("健康", "Health", m[3]); add("类型", "Type", m[1]); add("容量", "Capacity", m[2]); add("分区", "Volumes", d.Letters);
                    if (drives.Children.Count == 0) foreach (var x in DriveInfo.GetDrives()) try { if (x.DriveType == DriveType.Fixed && x.IsReady) { double used = x.TotalSize - x.TotalFreeSpace; var r = new ProcRow(); r.Set(x.Name.TrimEnd('\\') + "  " + x.VolumeLabel, used / x.TotalSize, Bytes(used) + " / " + Bytes(x.TotalSize)); drives.Children.Add(r.View); } } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                facts.Show(f); down.Text = Rate(s.Down); rise.Text = Rate(s.Up); if (ticked) traffic.Advance(); ticked = false; link.Text = s.Adapter + (s.Link > 0 ? " · " + (s.Link >= 1e9 ? (s.Link / 1e9).ToString("0.#") + " Gbps" : (s.Link / 1e6).ToString("0") + " Mbps") : "");
                var top = s.Procs.Where(x => !hidden.Contains(x.Key)).OrderByDescending(x => perfMemory ? x.Memory : x.Cpu).ThenByDescending(x => x.Memory).Take(rows.Count).ToList(); double most = perfMemory ? Math.Max(1, top.Select(x => x.Memory).DefaultIfEmpty(0).Max()) : 100;
                for (int i = 0; i < rows.Count; i++) { rows[i].View.Visibility = i < top.Count ? Visibility.Visible : Visibility.Hidden; if (i >= top.Count) continue; var x = top[i]; string t; if (!known.TryGetValue(x.Key, out t)) t = x.Key == "system" ? L("系统内核", "System kernel") : x.Key.EndsWith(".exe") ? x.Key.Substring(0, x.Key.Length - 4) : x.Key; rows[i].Set(Lang.Term(t) + (x.Count > 1 ? "  × " + x.Count : ""), (perfMemory ? x.Memory : x.Cpu) / most, perfMemory ? Bytes(x.Memory) : x.Cpu.ToString("0.0") + "%"); }
            };
            Action configure = delegate
            {
                Action<string, string, string> add = (zh, en, t) => { if (!string.IsNullOrWhiteSpace(t)) list.Add(new[] { L(zh, en), t }); }; add("整机", "Computer", spec.Machine); add("系统", "Windows", spec.Os); add("处理器", "CPU", spec.Cpu); add("显卡", "GPU", string.Join(Lang.Sep, now.Gpus.Select(g => g.Name).Distinct())); add("内存", "Memory", spec.Memory);
                foreach (var d in spec.Disks.OrderBy(x => x.Key)) add("硬盘", "Disk", d.Value[0] + " · " + d.Value[1]); add("主板", "Motherboard", spec.Board); add("BIOS", "BIOS", spec.Bios); add("屏幕", "Display", spec.Screen); add("电池", "Battery", spec.Battery);
                rig = Config(config, spec, now, b => { copy = b; b.Click += delegate { try { Clipboard.SetText(string.Join("\r\n", list.Select(x => x[0] + "\t" + x[1]))); copy.Content = L("已复制", "Copied"); } catch (System.Runtime.InteropServices.ExternalException) { } }; });
            };
            page.Loaded += async delegate
            {
                PerfReader reader = null;
                try
                {
                    var specs = Task.Run(() => Specs.Load()); reader = await Task.Run(() => new PerfReader()); await Task.Delay(350);
                    while (alive)
                    {
                        if (w.WindowState != WindowState.Minimized)
                        {
                            var s = await Task.Run(() => reader.Read()); if (!alive) break; now = s; double[] v = { s.Cpu, s.Gpu, s.Mem, s.Disk, s.Down, s.Up }; for (int i = 0; i < 6; i++) { history[i].Add(v[i]); if (history[i].Count > Trend.Points) history[i].RemoveAt(0); }
                            if (spec == null && specs.IsCompleted) { spec = specs.Status == TaskStatus.RanToCompletion ? specs.Result : new Specs(); configure(); rig(s); if (perfTab == 1) Motion.Stagger(config); } ticked = true; paint();
                        }
                        await Task.Delay(1000);
                    }
                }
                catch (System.ComponentModel.Win32Exception e) { device.Text = e.Message; }
                finally { if (reader != null) reader.Dispose(); }
            };
            page.Unloaded += delegate { alive = false; }; paint(); return page;
        }

        // 名称、横条、数值，和概览里的程序列表同一样式
        class ProcRow
        {
            public readonly Grid View = new Grid { Height = 34 }; readonly TextBlock name = T(""), value = T("", 14, "Ink2"); readonly Border fill = new Border { CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left }; readonly Grid bar = new Grid { Height = 8 }; double part;
            public ProcRow()
            {
                View.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) }); View.ColumnDefinitions.Add(new ColumnDefinition()); View.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) }); name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis; name.VerticalAlignment = value.VerticalAlignment = VerticalAlignment.Center; name.Margin = new Thickness(0, 0, 14, 0); value.TextAlignment = TextAlignment.Right;
                var track = new Border { CornerRadius = new CornerRadius(4) }; track.SetResourceReference(Border.BackgroundProperty, "Track"); fill.SetResourceReference(Border.BackgroundProperty, "Accent"); bar.Children.Add(track); bar.Children.Add(fill); bar.SizeChanged += delegate { fill.BeginAnimation(FrameworkElement.WidthProperty, null); fill.Width = bar.ActualWidth * part; }; Grid.SetColumn(bar, 1); Grid.SetColumn(value, 2); View.Children.Add(name); View.Children.Add(bar); View.Children.Add(value);
            }
            public void Set(string n, double p, string v) { name.Text = n; value.Text = v; part = Math.Max(0, Math.Min(1, p)); double to = bar.ActualWidth * part; if (Motion.On && bar.ActualWidth > 0) { var a = Motion.To(to, 520, new Glide()); Timeline.SetDesiredFrameRate(a, 30); fill.BeginAnimation(FrameworkElement.WidthProperty, a); } else fill.Width = to; }
        }
    }
}
