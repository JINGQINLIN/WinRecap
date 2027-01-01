using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WinRecap
{
    // 配置页里的部件图：照着部件本身画，亮起来的部分是实时占用
    class Part : FrameworkElement
    {
        public static readonly DependencyProperty GrowProperty = DependencyProperty.Register("Grow", typeof(double), typeof(Part), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public string Kind; public int Count = 1; public double Ratio = 1.6; public double[] Live = new double[0]; DrawingContext g; double grow;
        public void Enter(int delay) { if (!Motion.On) return; var a = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(1100)) { BeginTime = TimeSpan.FromMilliseconds(delay), FillBehavior = FillBehavior.Stop }; BeginAnimation(GrowProperty, a); }
        public void Show(params double[] live) { Live = live; InvalidateVisual(); }
        double Of(int i) { return i < Live.Length ? Math.Max(0, Math.Min(1, Live[i])) : 0; }
        Brush B(string a, string b = null, double k = 0) { var c = new SolidColorBrush(b == null ? Paint.Of(this, a) : Paint.Mix(Paint.Of(this, a), Paint.Of(this, b), Math.Max(0, Math.Min(1, k)))); c.Freeze(); return c; }
        void Box(Brush b, double x, double y, double w, double h, double r, Pen p = null) { if (w > 0 && h > 0) g.DrawRoundedRectangle(b, p, new Rect(x, y, w, h), r, r); }
        double In(double at) { return Spring.Curve((grow * 1.7 - at * .7)); } // 各部分依次出现
        protected override void OnRender(DrawingContext dc)
        {
            g = dc; grow = (double)GetValue(GrowProperty); double w = ActualWidth, h = ActualHeight; switch (Kind) { case "chip": Chip(w, h); break; case "gpu": Gpu(w, h); break; case "ram": Ram(w, h); break; case "ssd": Ssd(w, h); break; case "battery": Cell(w, h); break; case "screen": Screen(w, h); break; case "board": Board(w, h); break; case "laptop": Laptop(w, h); break; default: Tower(w, h); break; }
        }
        // 处理器：一格一个核心，越亮越忙
        void Chip(double w, double h)
        {
            double s = Math.Min(w, h), x = (w - s) / 2, y = (h - s) / 2, b = s * .78, m = s * .11; for (int i = 0; i < 7; i++) { double at = m + b * (.1 + .8 * i / 6) - s * .018; Brush pin = B("Off"); Box(pin, x + at, y, s * .036, s * .1, s * .01); Box(pin, x + at, y + s * .9, s * .036, s * .1, s * .01); Box(pin, x, y + at, s * .1, s * .036, s * .01); Box(pin, x + s * .9, y + at, s * .1, s * .036, s * .01); }
            Box(B("Track", "Ink2", .28), x + m, y + m, b, b, s * .09); int n = Math.Max(1, Count), cols = Enumerable.Range((int)Math.Ceiling(Math.Sqrt(n)), 4).FirstOrDefault(q => n % q == 0), rows = 0; if (cols == 0 || cols > n) cols = (int)Math.Ceiling(Math.Sqrt(n)); rows = (int)Math.Ceiling((double)n / cols); double area = b * .78, gap = area * .07, cw = (area - gap * (cols - 1)) / cols, ch = (area - gap * (rows - 1)) / rows, x0 = x + m + b * .11, y0 = y + m + b * .11;
            for (int i = 0; i < n; i++) { double k = In((double)i / n); if (k <= 0) continue; double cx = x0 + i % cols * (cw + gap) + cw / 2, cy = y0 + i / cols * (ch + gap) + ch / 2; Box(B("AccentSoft", "Accent", .12 + Of(i) * 1.3), cx - cw * k / 2, cy - ch * k / 2, cw * k, ch * k, Math.Min(cw, ch) * .18); }
        }
        // 显卡：一片小单元，占用越高亮得越多
        void Gpu(double w, double h)
        {
            double bw = Math.Min(w, h * 1.5), bh = bw / 1.5, x = (w - bw) / 2, y = (h - bh) / 2; Box(B("Track", "Ink2", .28), x, y, bw, bh, bh * .11); const int cols = 9, rows = 6; double p = bh * .12, gw = (bw - p * 2) / cols, gh = (bh - p * 2) / rows; int lit = (int)Math.Round(Of(0) * cols * rows);
            for (int i = 0; i < cols * rows; i++) { int order = (i * 23 + 7) % (cols * rows); double k = In((double)i / (cols * rows)); if (k > 0) Box(order < lit ? B("Accent") : B("AccentSoft", "Track", .25), x + p + i % cols * gw + gw * .5 * (1 - k * .74), y + p + i / cols * gh + gh * .5 * (1 - k * .74), gw * .74 * k, gh * .74 * k, gh * .16); }
        }
        // 内存条：颗粒从左到右亮起，就是用掉的比例
        void Ram(double w, double h)
        {
            int n = Math.Max(1, Math.Min(4, Count)); double gap = h * .09, sh = Math.Min((h - gap * (n - 1)) / n, w * .27), y0 = (h - sh * n - gap * (n - 1)) / 2;
            for (int j = 0; j < n; j++)
            {
                double y = y0 + j * (sh + gap); Box(B("Track", "Ink2", .28), 0, y, w, sh * .84, sh * .1); for (int i = 0; i < 22; i++) if (i != 12) Box(B("Off"), w * .035 + i * w * .0425, y + sh * .86, w * .026, sh * .14, 1); const int c = 8; double cw = w * .93 / c;
                for (int i = 0; i < c; i++) { double k = In((i + j * .5) / c), part = Math.Max(0, Math.Min(1, Of(0) * c - i)); if (k > 0) Box(B("AccentSoft", "Accent", part), w * .035 + i * cw + cw * .09, y + sh * (.42 - .25 * k), cw * .82, sh * .5 * k, sh * .06); }
            }
        }
        void Ssd(double w, double h)
        {
            double bw = Math.Min(w, h * 3.1), bh = bw / 3.1, x = (w - bw) / 2, y = (h - bh) / 2; Box(B("Track", "Ink2", .28), x + bw * .03, y, bw * .97, bh, bh * .09); for (int i = 0; i < 6; i++) if (i != 1) Box(B("Off"), x, y + bh * (.1 + i * .135), bw * .045, bh * .09, 1); g.DrawEllipse(B("Sunk"), null, new Point(x + bw, y + bh / 2), bh * .12, bh * .12);
            double cw = bw * .255; for (int i = 0; i < 3; i++) { double k = In(i / 3.0), part = Math.Max(0, Math.Min(1, Of(0) * 3 - i)), cx = x + bw * .1 + i * cw * 1.09; if (k <= 0) continue; Box(B("AccentSoft"), cx, y + bh * .17, cw * k, bh * .66, bh * .07); Box(B("Accent"), cx, y + bh * .17, cw * k * part, bh * .66, bh * .07); }
        }
        void Cell(double w, double h)
        {
            double bw = Math.Min(w, h * 2.1), bh = bw / 2.1, x = (w - bw) / 2, y = (h - bh) / 2; var pen = new Pen(B("Off"), bh * .05); Box(null, x, y, bw * .93, bh, bh * .2, pen); Box(B("Off"), x + bw * .95, y + bh * .3, bw * .05, bh * .4, bh * .06); double p = bh * .11; Box(B("Accent"), x + p, y + p, (bw * .93 - p * 2) * Of(0) * In(0), bh - p * 2, bh * .12);
        }
        void Screen(double w, double h)
        {
            double sh = Math.Min(h * .8, w / Ratio), sw = sh * Ratio, x = (w - sw) / 2, y = (h - sh * 1.24) / 2; Box(B("Ink2", "Track", .2), w / 2 - sw * .05, y + sh, sw * .1, sh * .17, 0); Box(B("Ink2", "Track", .2), w / 2 - sw * .2, y + sh * 1.17, sw * .4, sh * .055, sh * .027); Box(B("Track", "Ink2", .45), x, y, sw, sh, sh * .06); double b = sh * .045; Glass(x + b, y + b, sw - b * 2, sh - b * 2, sh * .03);
        }
        void Board(double w, double h)
        {
            double s = Math.Min(w, h * 1.15), sh = s / 1.15, x = (w - s) / 2, y = (h - sh) / 2; Box(B("Track", "Ink2", .28), x, y, s, sh, s * .05); double k = In(0), l = In(.5); Box(B("Accent"), x + s * .2, y + sh * .16, s * .27 * k, sh * .32 * k, s * .03); for (int i = 0; i < 4; i++) Box(B("AccentSoft"), x + s * (.6 + i * .07), y + sh * .14, s * .035, sh * .4 * l, 2); for (int i = 0; i < 3; i++) Box(B(i == 0 ? "AccentSoft" : "Off"), x + s * .12, y + sh * (.64 + i * .1), s * (i == 1 ? .34 : .52) * l, sh * .045, 2); g.DrawEllipse(B("Off"), null, new Point(x + s * .82, y + sh * .76), s * .055, s * .055);
        }
        // 屏幕里的画面，用主题色铺几道波浪
        void Glass(double x, double y, double w, double h, double r)
        {
            g.PushClip(new RectangleGeometry(new Rect(x, y, w, h), r, r)); g.DrawRectangle(B("AccentSoft", "Surface", .35), null, new Rect(x, y, w, h)); double k = In(.1);
            for (int j = 0; j < 3; j++) { var f = new StreamGeometry(); using (var c = f.Open()) { c.BeginFigure(new Point(x, y + h), true, true); for (int i = 0; i <= 30; i++) { double u = i / 30.0; c.LineTo(new Point(x + w * u, y + h * (1.05 - k * (.62 - j * .2) - .11 * Math.Sin(u * 4.6 + j * 1.9) * k)), true, true); } c.LineTo(new Point(x + w, y + h), true, true); } f.Freeze(); g.DrawGeometry(B("AccentSoft", "Accent", .3 + j * .35), null, f); } g.Pop();
        }
        void Laptop(double w, double h)
        {
            double sh = Math.Min(h * .82, w * .8 / Ratio), sw = sh * Ratio, x = (w - sw) / 2, y = (h - sh * 1.14) / 2, b = sh * .04; Box(B("Ink", "Ink2", .35), x, y, sw, sh + sh * .03, sh * .055); Glass(x + b, y + b, sw - b * 2, sh - b * 2, sh * .025); double bw = Math.Min(w, sw * 1.24), bx = (w - bw) / 2; Box(B("Off", "Ink2", .25), bx, y + sh * 1.02, bw, sh * .085, sh * .04); Box(B("Ink2"), w / 2 - bw * .08, y + sh * 1.02, bw * .16, sh * .028, sh * .014);
        }
        void Tower(double w, double h)
        {
            double th = h * .92, tw = th * .46, x = w * .5 - tw * 1.55, y = (h - th) / 2; Box(B("Ink", "Ink2", .35), x, y, tw, th, th * .04); Glass(x + tw * .1, y + th * .08, tw * .8, th * .66, th * .03); g.DrawEllipse(B("Accent"), null, new Point(x + tw * .5, y + th * .86), tw * .07, tw * .07); double sh = th * .62, sw = Math.Min(sh * Ratio, w - (x + tw) - w * .06), sx = x + tw + w * .05; Box(B("Ink2"), sx + sw * .44, y + sh + th * .06, sw * .12, th * .2, 0); Box(B("Ink2"), sx + sw * .3, y + th * .95, sw * .4, th * .04, th * .02); Box(B("Ink", "Ink2", .35), sx, y + th * .08, sw, sh, th * .03); Glass(sx + th * .025, y + th * .105, sw - th * .05, sh - th * .05, th * .015);
        }
    }

    static partial class Ui
    {
        static string Short(string s) { return Regex.Replace(Regex.Replace(s ?? "", @"\s+(w/|with)\s.*$|\s+CPU\b|\s*@.*$|\s+\d+-Core Processor$|\s+Processor$", "", RegexOptions.IgnoreCase), @"^\d+th Gen ", "").Replace("RYZEN", "Ryzen").Replace("+", "\u2060+").Trim(); } // 加号不和前面的字分行
        static string Maker(string s) { foreach (var x in new[] { "ASUSTeK COMPUTER INC.|ASUS", "Micro-Star International Co., Ltd.|MSI", "Hewlett-Packard|HP", "LENOVO|Lenovo", "Dell Inc.|Dell", "Gigabyte Technology Co., Ltd.|Gigabyte", "Microsoft Corporation|Microsoft", "SAMSUNG ELECTRONICS CO., LTD.|Samsung" }) { var p = x.Split('|'); if (s.StartsWith(p[0], StringComparison.OrdinalIgnoreCase)) return p[1] + s.Substring(p[0].Length); } return s; }

        // 配置页。返回的动作每秒调用一次，让部件图跟着实时占用变化
        static Action<PerfSample> Config(StackPanel body, Specs c, PerfSample first, Action<Button> copy)
        {
            body.Children.Clear(); var parts = new List<Part>(); var live = new List<Action<PerfSample>>(); var size = Regex.Match(c.Screen, @"(\d+) × (\d+)"); double ratio = size.Success ? Math.Max(1.2, Math.Min(2.4, double.Parse(size.Groups[1].Value, CultureInfo.InvariantCulture) / double.Parse(size.Groups[2].Value, CultureInfo.InvariantCulture))) : 1.6; bool laptop = c.Battery != "";
            Func<UIElement, double, Border> card = (e, h) => { var b = new Border { Child = e, CornerRadius = new CornerRadius(14), Padding = new Thickness(20, 17, 20, 17), Height = h, Margin = new Thickness(5) }; b.SetResourceReference(Border.BackgroundProperty, "Sunk"); return b; };
            // 整机
            var hero = new Grid(); hero.ColumnDefinitions.Add(new ColumnDefinition()); hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(270) }); var art = new Part { Kind = laptop ? "laptop" : "tower", Ratio = ratio, Margin = new Thickness(10, 4, 0, 4) }; parts.Add(art); Grid.SetColumn(art, 1); var up = T("", 13, "Ink2"); var act = B(L("复制配置", "Copy specs"), "Quiet", delegate { }); act.SetResourceReference(Control.BackgroundProperty, "Surface"); act.HorizontalAlignment = HorizontalAlignment.Left; act.Margin = new Thickness(0, 18, 0, 0); copy(act);
            var name = Maker(c.Machine); var words = Stack(T(name == "" ? L("这台电脑", "This PC") : name, 26, "Ink", true), At(T(c.Os, 14, "Ink2"), 0, 6, 0, 0), At(up, 0, 2, 0, 0), act); words.VerticalAlignment = VerticalAlignment.Center; hero.Children.Add(words); hero.Children.Add(art); live.Add(s => up.Text = L("已运行 ", "Up ") + Span(Specs.Uptime)); var top = card(hero, 214); top.Padding = new Thickness(26, 18, 22, 18); body.Children.Add(top);

            var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition()); body.Children.Add(grid); int n = 0;
            Action<string, string, string, Part, double> add = (label, big, small, part, wide) =>
            {
                if (string.IsNullOrWhiteSpace(big)) return; var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(wide) }); var t = T(big, big.Length > 22 ? 16 : 20, "Ink", true); t.MaxHeight = 54; t.TextTrimming = TextTrimming.CharacterEllipsis; var d = T(small, 13, "Ink2"); d.MaxHeight = 40; d.TextTrimming = TextTrimming.CharacterEllipsis; var left = new DockPanel { LastChildFill = false }; var l = T(label, 13, "Ink2"); DockPanel.SetDock(l, Dock.Top); DockPanel.SetDock(d, Dock.Bottom); DockPanel.SetDock(t, Dock.Bottom); left.Children.Add(l); left.Children.Add(d); left.Children.Add(t); g.Children.Add(left); part.Margin = new Thickness(14, 2, 0, 2); Grid.SetColumn(part, 1); g.Children.Add(part); parts.Add(part);
                var b = card(g, 150); if (big.Length > 30 || small.Length > 40) b.ToolTip = big + "\n" + small; if (n % 2 == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Grid.SetRow(b, n / 2); Grid.SetColumn(b, n % 2); grid.Children.Add(b); n++;
            };
            Func<string[], string> dot = a => string.Join(" · ", a.Where(x => !string.IsNullOrEmpty(x)));
            var chip = new Part { Kind = "chip", Count = Math.Min(64, Math.Max(1, c.Cores)) }; live.Add(s => { int k = chip.Count, per = Math.Max(1, s.Cores.Length / k); chip.Show(Enumerable.Range(0, k).Select(i => s.Cores.Skip(s.Cores.Length == 0 ? 0 : i * s.Cores.Length / k).Take(per).DefaultIfEmpty(0).Average() / 100).ToArray()); });
            add(L("处理器", "CPU"), Short(c.Cpu), dot(new[] { c.Cores > 0 ? L(c.Cores + " 核 " + c.Threads + " 线程", c.Cores + " cores, " + c.Threads + " threads") : "", c.BaseClock > 0 ? (c.BaseClock / 1000).ToString("0.0#") + " GHz" : "" }), chip, 116);
            foreach (var x in first.Gpus.GroupBy(q => q.Name).Select(q => q.First()).Take(2)) { var v = x; var part = new Part { Kind = "gpu" }; live.Add(s => { var m = s.Gpus.FirstOrDefault(q => q.Luid == v.Luid); part.Show(m == null ? 0 : m.Busy / 100); }); add(L("显卡", "GPU"), v.Name, v.Total >= 1e9 ? L("专用显存 ", "") + Bytes(v.Total) + L("", " dedicated memory") : first.Gpus.Count == 1 && c.Driver != "" ? L("驱动 ", "Driver ") + c.Driver : "", part, 130); }
            var ram = new Part { Kind = "ram", Count = c.Sticks > 2 && c.MemoryKind.StartsWith("LP") ? 1 : c.Sticks }; live.Add(s => ram.Show(s.Mem / 100)); string gb = Regex.Match(c.Memory, @"^\d+ GB").Value; add(L("内存", "Memory"), gb, dot(new[] { c.MemoryKind, c.MemorySpeed }), ram, 138);
            var hz = Regex.Match(c.Screen, @"[\d.]+ Hz$").Value; add(L("屏幕", "Display"), c.Screen.Replace(hz, hz == "" ? " " : "").Trim(), hz, new Part { Kind = "screen", Ratio = ratio }, 128);
            foreach (var x in c.Disks.OrderBy(q => q.Key).Take(4))
            {
                var part = new Part { Kind = "ssd" }; var where = first.Disks.FirstOrDefault(q => q.Index == x.Key); double all = 0, used = 0; if (where != null) foreach (Match m in Regex.Matches(where.Letters, "[A-Z]:")) try { var dr = new DriveInfo(m.Value); if (dr.IsReady) { all += dr.TotalSize; used += dr.TotalSize - dr.TotalFreeSpace; } } catch (IOException) { } catch (UnauthorizedAccessException) { }
                part.Live = new[] { all > 0 ? used / all : 0 }; add(L("硬盘", "Disk") + (where != null && where.Letters != "" ? "  " + where.Letters : ""), x.Value[2], dot(new[] { x.Value[0], x.Value[1] }), part, 138);
            }
            if (laptop) { var part = new Part { Kind = "battery" }; var now = System.Windows.Forms.SystemInformation.PowerStatus; part.Live = new[] { (double)now.BatteryLifePercent }; add(L("电池", "Battery"), c.Battery, L("现在 ", "Now ") + Math.Round(now.BatteryLifePercent * 100) + "%", part, 116); live.Add(s => part.Show(System.Windows.Forms.SystemInformation.PowerStatus.BatteryLifePercent)); }
            add(L("主板", "Motherboard"), Maker(c.Board), c.Bios == "" ? "" : "BIOS " + c.Bios, new Part { Kind = "board" }, 116);
            if (n % 2 == 1) Grid.SetColumnSpan((UIElement)grid.Children[n - 1], 2); body.Margin = new Thickness(-5, 0, -5, 0); int at = 0; foreach (var p in parts) p.Enter(120 + at++ * 60); return s => { foreach (var a in live) a(s); };
        }
    }
}
