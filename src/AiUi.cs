using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WinRecap
{
    // 画图部件的公共部分：入场进度、文字、提示
    abstract class Sketch : FrameworkElement
    {
        public static readonly DependencyProperty GrowProperty = DependencyProperty.Register("Grow", typeof(double), typeof(Sketch), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
        protected double Grow { get { return (double)GetValue(GrowProperty); } } protected int Hover = -1;
        public void Enter(int delay = 0) { if (Motion.On) BeginAnimation(GrowProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(1200)) { BeginTime = TimeSpan.FromMilliseconds(delay), FillBehavior = FillBehavior.Stop }); }
        protected Sketch() { MouseMove += (o, e) => Point(Hit(e.GetPosition(this))); MouseLeave += delegate { Point(-1); }; }
        void Point(int i) { if (i == Hover) return; Hover = i; InvalidateVisual(); } protected abstract int Hit(Point p);
        protected double In(double at) { return Spring.Curve(Grow * 1.7 - at * .7); }
        protected Brush B(string k) { return (Brush)FindResource(k); }
        protected Brush Mix(string a, string b, double t) { var s = new SolidColorBrush(Paint.Mix(Paint.Of(this, a), Paint.Of(this, b), t)); s.Freeze(); return s; }
        protected FormattedText F(string s, double size, Brush b, bool bold = false, double max = 0) { var f = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface((FontFamily)FindResource("Body"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip); if (max > 0) { f.MaxTextWidth = max; f.MaxLineCount = 1; f.Trimming = TextTrimming.CharacterEllipsis; } return f; }
        protected void Tip(DrawingContext g, string text, double x, double y) { var t = F(text, 12, B("Surface")); double w = t.Width + 20, h = t.Height + 12; x = Math.Max(0, Math.Min(ActualWidth - w, x - w / 2)); y = Math.Max(0, Math.Min(ActualHeight - h, y)); g.DrawRoundedRectangle(B("Ink"), null, new Rect(x, y, w, h), 7, 7); g.DrawText(t, new Point(x + 10, y + 6)); }
    }

    // 每个工具一个气泡，越大用得越多
    class Bubbles : Sketch
    {
        class Ball { public string Name, Tip; public double R, X, Y; }
        List<Ball> balls = new List<Ball>();
        // 大的先放中间，其余沿螺旋线找到第一个不相碰的位置
        public void Set(IEnumerable<Tuple<string, double, string>> items)
        {
            balls.Clear(); foreach (var i in items.OrderByDescending(x => x.Item2).Take(12))
            {
                var b = new Ball { Name = i.Item1, Tip = i.Item3, R = Math.Sqrt(Math.Max(.012, i.Item2)) }; for (double t = 0; ; t += .12) { b.X = t * .018 * Math.Cos(t) * 1.25; b.Y = t * .018 * Math.Sin(t); if (balls.All(o => Math.Sqrt((o.X - b.X) * (o.X - b.X) + (o.Y - b.Y) * (o.Y - b.Y)) >= o.R + b.R + .025)) break; } balls.Add(b);
            }
            if (balls.Count == 0) return; double x0 = balls.Min(b => b.X - b.R), x1 = balls.Max(b => b.X + b.R), y0 = balls.Min(b => b.Y - b.R), y1 = balls.Max(b => b.Y + b.R); foreach (var b in balls) { b.X -= (x0 + x1) / 2; b.Y -= (y0 + y1) / 2; } wide = x1 - x0; tall = y1 - y0; InvalidateVisual();
        }
        double wide = 1, tall = 1; double Scale { get { return Math.Min(ActualWidth / wide, ActualHeight / tall) * .96; } }
        protected override int Hit(Point p) { double k = Scale; return balls.FindIndex(b => Math.Pow(p.X - ActualWidth / 2 - b.X * k, 2) + Math.Pow(p.Y - ActualHeight / 2 - b.Y * k, 2) <= b.R * b.R * k * k); }
        protected override void OnRender(DrawingContext g)
        {
            g.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight)); double k = Scale; for (int i = 0; i < balls.Count; i++)
            {
                var b = balls[i]; double q = In((double)i / balls.Count), r = b.R * k * q * (i == Hover ? 1.05 : 1); if (r <= 1) continue; var c = new Point(ActualWidth / 2 + b.X * k, ActualHeight / 2 + b.Y * k); double tone = i == 0 ? 1 : i % 3 == 1 ? .62 : i % 3 == 2 ? .32 : .8; g.DrawEllipse(Mix("AccentSoft", "Accent", tone), null, c, r, r);
                g.DrawEllipse(new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)), null, new Point(c.X - r * .36, c.Y - r * .42), r * .2, r * .14); if (r < 13) continue; double z = Math.Min(15, Math.Max(10, r * .34)); var t = F(r > 24 ? b.Name : b.Name.Substring(0, 1), z, tone > .5 || Paint.Of(this, "Ink").R > 128 ? Brushes.White : B("Ink"), true, r * 1.75); g.DrawText(t, new Point(c.X - t.Width / 2, c.Y - t.Height / 2));
            }
            if (Hover >= 0 && Hover < balls.Count) { var b = balls[Hover]; Tip(g, b.Name + "  " + b.Tip, ActualWidth / 2 + b.X * k, ActualHeight / 2 + b.Y * k - b.R * k - 32); }
        }
    }

    // 每天或每周一根柱子
    class Columns : Sketch
    {
        public double[] Values = new double[0]; public string[] Tips = new string[0], Marks = new string[0]; public Func<double, string> Text = v => v.ToString(); public int Star = -1; const double Foot = 22, Head = 20;
        protected override int Hit(Point p) { int n = Values.Length; return n == 0 ? -1 : Math.Max(0, Math.Min(n - 1, (int)(p.X / Math.Max(1, ActualWidth) * n))); }
        protected override void OnRender(DrawingContext g)
        {
            double w = ActualWidth, h = ActualHeight - Foot; int n = Values.Length; g.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight)); if (n == 0) return; double max = Math.Max(1, Values.Max()), slot = w / n, bar = Math.Min(30, slot * .68), last = -99; int peak = Star >= 0 ? Star : Array.IndexOf(Values, Values.Max());
            for (int i = 0; i < n; i++)
            {
                double x = (i + .5) * slot, full = (h - Head) * Values[i] / max, z = Math.Max(Values[i] > 0 ? 3 : 2, full * In((double)i / n)); g.DrawRoundedRectangle(Values[i] <= 0 ? B("Track") : i == Hover || Hover < 0 && i == peak ? B("Accent") : B("AccentSoft"), null, new Rect(x - bar / 2, h - z, bar, z), Math.Min(4, bar / 2), Math.Min(4, bar / 2));
                if (i < Marks.Length && !string.IsNullOrEmpty(Marks[i])) { var t = F(Marks[i], 11, B("Ink2")); double at = Math.Max(0, Math.Min(w - t.Width, x - t.Width / 2)); if (at > last + 3) { g.DrawText(t, new Point(at, h + 6)); last = at + t.Width; } }
            }
            if (Hover >= 0 && Hover < Tips.Length) Tip(g, Tips[Hover], (Hover + .5) * slot, h - (h - Head) * Values[Hover] / max - 34); else if (Values[peak] > 0 && Grow > .7) { var t = F(Text(Values[peak]), 12, B("Ink"), true); g.DrawText(t, new Point(Math.Max(0, Math.Min(w - t.Width, (peak + .5) * slot - t.Width / 2)), h - (h - Head) * Values[peak] / max - 18)); }
        }
    }

    static partial class Ui
    {
        public static Func<List<string>, Tuple<List<AiTool>, List<AiUse>>> AiLoad = failed => { var src = AiSource.Local(); return Tuple.Create(Ai.Detect(store, src), Ai.Scan(store, src, failed)); };
        static int aiSpan = 1; // 记住上次看的范围
        static Border Panel(UIElement e, double left = 0, double right = 0) { var b = new Border { Child = e, CornerRadius = new CornerRadius(14), Padding = new Thickness(22, 18, 22, 20), Margin = new Thickness(left, 0, right, 10) }; b.SetResourceReference(Border.BackgroundProperty, "Sunk"); return b; }
        static Grid Two(UIElement a, UIElement b) { var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetColumn(b, 1); g.Children.Add(a); g.Children.Add(b); return g; }

        static UIElement AiPage(Window w)
        {
            var p = new StackPanel(); var head = new Grid(); head.Children.Add(Title("AI")); p.Children.Add(head); var body = new StackPanel();
            if (!set.Scope("ai")) { p.Children.Add(Row("\uE99A", L("AI 用量", "AI usage"), null, Switch(L("AI 用量", "AI usage"), false, v => { set.Set("scope.ai", "1"); F<ContentControl>(w, "Page").Content = AiPage(w); }))); return p; }
            int[] spans = { 7, 30, 90, 365 }; Tuple<List<AiTool>, List<AiUse>> data = null; var wait = T(L("正在检测…", "Looking…"), 14, "Ink2"); var notes = new List<string>(); Action fill = null;
            var seg = Segments(L("时间范围", "Time range"), new[] { L("7 天", "7 days"), L("30 天", "30 days"), L("90 天", "90 days"), L("一年", "1 year") }, aiSpan, i => { aiSpan = i; if (data != null) { fill(); Motion.Stagger(body); } }); seg.HorizontalAlignment = HorizontalAlignment.Right; seg.VerticalAlignment = VerticalAlignment.Top; seg.Margin = new Thickness(0, 4, 0, 0); head.Children.Add(seg); body.Children.Add(wait); p.Children.Add(body);
            fill = delegate
            {
                body.Children.Clear(); int days = spans[aiSpan]; DateTime today = DateTime.Today, from = today.AddDays(1 - days); string a = from.ToString("yyyy-MM-dd"), b = today.AddDays(1).ToString("yyyy-MM-dd"), c = from.AddDays(-days).ToString("yyyy-MM-dd"); Func<string, string, List<AiUse>> cut = (x, y) => data.Item2.Where(u => string.CompareOrdinal(u.Date, x) >= 0 && string.CompareOrdinal(u.Date, y) < 0).ToList();
                var use = cut(a, b); var sum = Ai.Summarize(data.Item1, use, store.LoadRange(from, today.AddDays(1)), store.Hidden()); var ids = new HashSet<string>(sum.Select(x => x.Tool.Id)); use = use.Where(u => ids.Contains(u.Tool)).ToList(); var old = cut(c, a).Where(u => ids.Contains(u.Tool)).ToList(); double total = use.Sum(u => u.Total), rounds = use.Sum(u => u.Rounds), before = total > 0 ? old.Sum(u => u.Total) : old.Sum(u => u.Rounds), nowV = total > 0 ? total : rounds; bool token = total > 0;
                var seen = sum.Where(x => x.Total + x.Rounds > 0 || x.Minutes >= 1).ToList(); var idle = sum.Except(seen).ToList();

                // 总量和气泡
                var big = T("", 48, "Ink", true); big.TextWrapping = TextWrapping.NoWrap; big.Inlines.Add(new System.Windows.Documents.Run(Ai.Big(nowV)) { FontSize = 48 }); big.Inlines.Add(new System.Windows.Documents.Run(token ? " Token" : L(" 轮", " turns")) { FontSize = 17 }); string than = before <= 0 || nowV <= 0 ? "" : nowV >= before * 2 ? L("是前 " + days + " 天的 " + (nowV / before).ToString("0.#") + " 倍", (nowV / before).ToString("0.#") + " times the " + days + " days before") : L("比前 " + days + " 天" + (nowV >= before ? "多 " : "少 ") + Math.Round(Math.Abs(nowV / before - 1) * 100) + "%", Math.Round(Math.Abs(nowV / before - 1) * 100) + "% " + (nowV >= before ? "more" : "less") + " than the " + days + " days before");
                var left = Stack(T(nowV > 0 ? L("AI 处理了", "AI went through") : L("这段时间没有用量", "No usage in this period"), 14, "Ink2")); if (nowV > 0) { left.Children.Add(big); left.Children.Add(T(than, 13, "Ink2")); } var mini = new Grid { Margin = new Thickness(0, 22, 0, 0) }; string[] k = { L("对话", "Turns"), L("会话", "Sessions"), L("活跃天数", "Active days") }, v = { Ai.Big(rounds), Ai.Big(use.Sum(u => u.Sessions)), use.Where(u => u.Rounds + u.Total > 0).Select(u => u.Date).Distinct().Count().ToString() };
                for (int i = 0; i < 3; i++) { mini.ColumnDefinitions.Add(new ColumnDefinition()); var m = Stack(T(v[i], 20, "Ink", true), T(k[i], 12, "Ink2")); Grid.SetColumn(m, i); mini.Children.Add(m); } left.Children.Add(mini); left.VerticalAlignment = VerticalAlignment.Center;
                var balls = new Bubbles { Height = 214, Margin = new Thickness(18, 0, 0, 0) }; double most = Math.Max(1, sum.Max(x => x.Total)), talk = Math.Max(1, sum.Max(x => x.Rounds)), mins = Math.Max(1, sum.Max(x => x.Minutes)); Func<Ai.Summary, string> say = x => { var parts = new List<string>(); if (x.Total > 0) parts.Add(Ai.Big(x.Total) + " Token"); if (x.Rounds > 0) parts.Add(Ai.Big(x.Rounds) + L(" 轮", " turns")); if (x.Minutes >= 1) parts.Add(Report.Hours(x.Minutes)); return string.Join(" · ", parts); };
                balls.Set(seen.Select(x => Tuple.Create(Lang.Term(x.Tool.Name), x.Total > 0 ? x.Total / most : x.Rounds > 0 ? .2 * x.Rounds / talk : .12 * x.Minutes / mins, say(x)))); var hero = Two(left, balls); hero.ColumnDefinitions[0].Width = new GridLength(1.02, GridUnitType.Star); body.Children.Add(Panel(hero)); balls.Enter(80);

                if (nowV > 0)
                {
                    // 每天，一年时按周
                    int step = days > 90 ? 7 : 1, n = (int)Math.Ceiling((double)days / step); DateTime start = today.AddDays(1 - n * step); var col = new double[n]; foreach (var u in use) { int i = (int)(DateTime.ParseExact(u.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture) - start).TotalDays / step; if (i >= 0 && i < n) col[i] += token ? u.Total : u.Rounds; }
                    Func<DateTime, string> md = d => L(d.Month + " 月 " + d.Day + " 日", d.ToString("MMM d", CultureInfo.InvariantCulture)); var chart = new Columns { Height = 168, Values = col, Text = Ai.Big, Tips = col.Select((x, i) => md(start.AddDays(i * step)) + (step > 1 ? L("起一周", ", the week") : "") + "  " + (x > 0 ? Ai.Big(x) : L("没有用", "none"))).ToArray(), Marks = col.Select((x, i) => { var d = start.AddDays(i * step); return n <= 7 ? md(d) : step > 1 ? d.Day <= 7 ? L(d.Month + " 月", d.ToString("MMM", CultureInfo.InvariantCulture)) : "" : i % (n / 5) == 0 || i == n - 1 ? md(d) : ""; }).ToArray() };
                    int top = Array.IndexOf(col, col.Max()); body.Children.Add(Panel(Stack(T(step > 1 ? L("每周", "By week") : L("每天", "By day"), 13, "Ink2"), At(T(L(md(start.AddDays(top * step)) + (step > 1 ? "起的那周" : "") + "用得最多", (step > 1 ? "The week of " : "") + md(start.AddDays(top * step)) + " was the busiest"), 17, "Ink", true), 0, 2, 0, 6), chart))); chart.Enter(160);

                    // 几点找 AI、Token 的构成
                    var hours = Enumerable.Range(0, 24).Select(h => use.Sum(u => u.Hours[h])).ToArray(); UIElement when = null, mix = null;
                    if (hours.Sum() > 0) { var dial = new Dial { Width = 148, Height = 148, Values = hours, Margin = new Thickness(0, 12, 0, 0) }; int ph = Array.IndexOf(hours, hours.Max()); when = Stack(T(L("什么时候找 AI", "When you turn to AI"), 13, "Ink2"), At(T(L(ph + " 点最常开口", "Mostly around " + ph + ":00"), 17, "Ink", true), 0, 2, 0, 0), dial); dial.Animate(); }
                    double input = use.Sum(u => u.In), output = use.Sum(u => u.Out), read = use.Sum(u => u.CacheRead), write = use.Sum(u => u.CacheWrite), known = input + output + read + write; if (known > 0)
                    {
                        var parts = new[] { Tuple.Create(L("重读上下文", "Context re-read"), read, 1.0), Tuple.Create(L("新记下的上下文", "New context"), write, .68), Tuple.Create(L("你输入的", "Your input"), input, .4), Tuple.Create(L("AI 写出的", "Written by AI"), output, .12) }.Where(x => x.Item2 > 0).ToList(); var bar = new Grid { Height = 26, Margin = new Thickness(0, 16, -3, 12) }; var key = new StackPanel();
                        for (int i = 0; i < parts.Count; i++) { var x = parts[i]; var brush = new SolidColorBrush(Paint.Mix(((SolidColorBrush)App.Resources["AccentSoft"]).Color, ((SolidColorBrush)App.Resources["Accent"]).Color, x.Item3)); bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(.02, x.Item2 / known), GridUnitType.Star) }); var piece = new Border { Background = brush, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 3, 0), ToolTip = x.Item1 + "  " + Ai.Big(x.Item2) }; Grid.SetColumn(piece, i); bar.Children.Add(piece); Motion.Grow(piece, 240 + i * 70); double pc = x.Item2 / known * 100; var line = new DockPanel { Margin = new Thickness(0, 4, 0, 0) }; var dot = new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(3), Background = brush, Margin = new Thickness(0, 1, 9, 0) }; var val = T(Ai.Big(x.Item2) + "  " + (pc < 1 ? "<1%" : Math.Round(pc) + "%"), 13, "Ink"); DockPanel.SetDock(val, Dock.Right); line.Children.Add(dot); line.Children.Add(val); line.Children.Add(T(x.Item1, 13, "Ink2")); key.Children.Add(line); }
                        mix = Stack(T(L("Token 花在哪", "Where the tokens go") + (known < total * .98 ? " · " + string.Join(Lang.Sep, sum.Where(x => use.Any(u => u.Tool == x.Tool.Id && u.In + u.Out + u.CacheRead + u.CacheWrite > 0)).Take(3).Select(x => Lang.Term(x.Tool.Name))) : ""), 13, "Ink2"), At(T(L(Math.Round(read / known * 100) + "% 是在重读上下文", Math.Round(read / known * 100) + "% is re-reading context"), 17, "Ink", true), 0, 2, 0, 0), bar, key);
                    }
                    if (when != null && mix != null) body.Children.Add(Two(Panel(when, 0, 5), Panel(mix, 5, 0))); else if (when != null || mix != null) body.Children.Add(Panel(when ?? mix));
                }

                // 工具和模型
                Func<string, string, string, double, int, UIElement> line9 = (name, note, val, part, i) =>
                {
                    var g = new Grid { Margin = new Thickness(0, 9, 0, 0) }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) }); g.ColumnDefinitions.Add(new ColumnDefinition()); var mark = new Border { Width = 29, Height = 29, CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center }; mark.SetResourceReference(Border.BackgroundProperty, i == 0 ? "Accent" : "AccentSoft"); var letter = T(name.Substring(0, 1).ToUpperInvariant(), 13, "Ink", true); if (i == 0 || dark) letter.Foreground = Brushes.White; letter.HorizontalAlignment = HorizontalAlignment.Center; letter.VerticalAlignment = VerticalAlignment.Center; mark.Child = letter; g.Children.Add(mark);
                    var t = T(name, 14, "Ink", true); t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; var q = T(val, 13, "Ink2"); q.TextWrapping = TextWrapping.NoWrap; q.Margin = new Thickness(10, 1, 0, 0); DockPanel.SetDock(q, Dock.Right); var upper = new DockPanel(); upper.Children.Add(q); upper.Children.Add(t); var track = new Border { Height = 5, CornerRadius = new CornerRadius(3) }; track.SetResourceReference(Border.BackgroundProperty, "Track"); var on = new Border { CornerRadius = new CornerRadius(3) }; on.SetResourceReference(Border.BackgroundProperty, "Accent"); var fillBar = new Grid(); fillBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(.015, part), GridUnitType.Star) }); fillBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, 1 - part), GridUnitType.Star) }); fillBar.Children.Add(on); track.Child = part > 0 ? fillBar : null; if (part > 0) Motion.Grow(on, 200 + i * 60); var r = Stack(upper); r.VerticalAlignment = VerticalAlignment.Center; if (part > 0) r.Children.Add(At(track, 0, 6, 0, 0)); g.MinHeight = 30; Grid.SetColumn(r, 1); g.Children.Add(r); return note == "" ? g : Hint(g, note);
                };
                var tools = Stack(T(L("工具", "Tools"), 13, "Ink2")); int at = 0; foreach (var x in seen.Take(7)) tools.Children.Add(line9(Lang.Term(x.Tool.Name), Lang.Term(x.Tool.Kind) + " · " + say(x), x.Total > 0 ? Ai.Big(x.Total) : x.Rounds > 0 ? Ai.Big(x.Rounds) + L(" 轮", " turns") : Report.Hours(x.Minutes), x.Total / most, at++));
                var models = use.Where(u => u.Model != "" && u.Total > 0).GroupBy(u => u.Model).Select(g => new { g.Key, V = g.Sum(u => u.Total) }).OrderByDescending(x => x.V).Take(7).ToList(); var second = Stack(T(L("模型", "Models"), 13, "Ink2")); at = 0; foreach (var x in models) second.Children.Add(line9(x.Key, "", Ai.Big(x.V), x.V / models[0].V, at++)); if (seen.Count > 0) body.Children.Add(models.Count > 0 ? (UIElement)Two(Panel(tools, 0, 5), Panel(second, 5, 0)) : Panel(tools));

                // 装了但没有记录的，只列名字
                if (idle.Count > 0) { var chips = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; foreach (var x in idle) { var t = T(Lang.Term(x.Tool.Name), 13, "Ink2"); var chip = new Border { Child = t, CornerRadius = new CornerRadius(13), Padding = new Thickness(12, 4, 12, 5), Margin = new Thickness(0, 0, 8, 8) }; chip.SetResourceReference(Border.BackgroundProperty, "Sunk"); chips.Children.Add(Hint(chip, Lang.Term(x.Tool.Kind) + " · " + Lang.List(x.Tool.Found))); } body.Children.Add(At(T(L("也装了，这段时间没有记录", "Also installed, nothing recorded"), 13, "Ink2"), 2, 12, 0, 0)); body.Children.Add(chips); }
                if (notes.Count > 0) body.Children.Add(At(T(L("未能读取：", "Could not read: ") + string.Join(Lang.Sep, notes), 13, "Ink2"), 2, 10, 0, 0));
            };
            Action load = async delegate { string err = null; await Task.Run(delegate { try { data = AiLoad(notes); } catch (Exception e) { err = e.Message; } }); if (err != null) { wait.Text = L("没有完成：", "Did not finish: ") + err; return; } fill(); Motion.Stagger(body); }; load(); return p;
        }

        // ---------- 滚动保留 ----------
        // 画出最近两年：留下的是实色，会清理的是灰色
        class Shelf : Sketch
        {
            public int Months; static readonly string[] Zh = { "年报", "季报", "月报", "周报" }, En = { "Yearly", "Quarterly", "Monthly", "Weekly" };
            protected override int Hit(Point p) { return -1; }
            protected override void OnRender(DrawingContext g)
            {
                const double label = 62, row = 22, gap = 9; double w = ActualWidth - label; int[] n = { 2, 8, 24, 104 }; for (int r = 0; r < 4; r++)
                {
                    double y = r * (row + gap); var t = F(Lang.T(Zh[r], En[r]), 13, B("Ink2")); g.DrawText(t, new Point(0, y + (row - t.Height) / 2)); double s = w / n[r], air = r == 3 ? 1.4 : 4; for (int i = 0; i < n[r]; i++) { bool stay = r < 2 || Months == 0 || (n[r] - i) * 24.0 / n[r] <= Months + .01; double k = In((double)i / n[r]); g.DrawRoundedRectangle(stay ? Mix("AccentSoft", "Accent", r < 2 ? .35 : .85) : Mix("Sunk", "Off", .38), null, new Rect(label + i * s + air / 2, y + row * (1 - k) / 2, Math.Max(1, s - air), Math.Max(0, row * k)), r == 3 ? 1.5 : 4, r == 3 ? 1.5 : 4); }
                }
                var a = F(Lang.T("2 年前", "2 years ago"), 11, B("Ink2")); g.DrawText(a, new Point(label, 4 * (row + gap) - 2)); var b = F(Lang.T("现在", "Now"), 11, B("Ink2")); g.DrawText(b, new Point(ActualWidth - b.Width, 4 * (row + gap) - 2));
            }
        }
        static UIElement Keep(Window w)
        {
            int[] n = { 3, 6, 12 }; int months = set.KeepMonths; bool quiet = false; var art = new Shelf { Height = 140, Months = months == 0 ? 6 : months }; var say = At(T("", 14, "Ink"), 0, 0, 0, 16) as TextBlock; var body = new StackPanel(); var panel = Panel(body); panel.Margin = new Thickness(0, 14, 0, 0); CheckBox on = null; Border pick = null; Action words = null, seg = null;
            words = delegate { say.Text = L("周报和月报留最近" + (months == 12 ? "一年" : months == 6 ? "半年" : " 3 个月") + "，年报和季报一直留着", "Weekly and monthly reports stay for " + (months == 12 ? "a year" : months + " months") + ". Yearly and quarterly ones always stay"); };
            Action<int, Action> change = (v, undo) =>
            {
                Action put = delegate { months = v; set.Set("report.months", v.ToString()); ReportIndex.Trim(store, v, DateTime.Now); if (v > 0) { art.Months = v; art.InvalidateVisual(); words(); } quiet = true; on.IsChecked = v > 0; quiet = false; if ((panel.Visibility == Visibility.Visible) != v > 0) { Motion.Unfold(panel, v > 0); if (v > 0) art.Enter(120); } };
                int more = v == 0 ? 0 : ReportIndex.Extra(store, v, DateTime.Now).Count; if (more == 0) { put(); return; }
                Ask(w, L("清理 " + more + " 份旧报告？", "Clear " + more + " old report" + (more == 1 ? "" : "s") + "?"), L("会移到回收站。记录还在，之后可以重新生成。", "They go to the Recycle Bin. The records stay, so you can create them again."), L("清理", "Clear"), put, null, undo);
            };
            seg = delegate { pick = Segments(L("保留多久", "Keep for"), new[] { L("3 个月", "3 months"), L("半年", "6 months"), L("一年", "1 year") }, Math.Max(0, Array.IndexOf(n, months == 0 ? 6 : months)), i => { if (n[i] != months) change(n[i], delegate { body.Children.Remove(pick); seg(); }); }); pick.Margin = new Thickness(0, 0, 0, 16); pick.SetResourceReference(Border.BackgroundProperty, "Track"); body.Children.Insert(0, pick); };
            body.Children.Add(say); body.Children.Add(art); seg(); if (months > 0) words(); panel.Visibility = months > 0 ? Visibility.Visible : Visibility.Collapsed;
            on = Switch(L("自动清理旧报告", "Clear old reports automatically"), months > 0, v => { if (quiet) return; change(v ? 6 : 0, delegate { quiet = true; on.IsChecked = false; quiet = false; }); });
            return Stack(Row(null, L("自动清理旧报告", "Clear old reports automatically"), null, on), panel);
        }
    }
}
