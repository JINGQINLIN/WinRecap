using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace WinRecap
{
    // 一台显示器，今天用过的程序按时长瓜分屏幕
    class Monitor : Sketch
    {
        class Tile { public string Name, Time; public double V; public Rect R; }
        readonly List<Tile> tiles = new List<Tile>(); Size laid; const double Edge = 7, Stand = 24;
        public void Set(IEnumerable<Tuple<string, double, string>> items) { tiles.Clear(); foreach (var i in items.Where(x => x.Item2 > 0)) tiles.Add(new Tile { Name = i.Item1, V = i.Item2, Time = i.Item3 }); laid = new Size(); InvalidateVisual(); }
        static double Worst(List<double> row, double side) { double s = row.Sum(); return Math.Max(side * side * row.Max() / (s * s), s * s / (side * side * row.Min())); }
        // 每次沿短边铺一排，直到再加一块会变得太细长
        void Lay()
        {
            var now = new Size(ActualWidth, ActualHeight); if (now == laid || tiles.Count == 0) return; laid = now; var r = new Rect(Edge, Edge, Math.Max(1, now.Width - Edge * 2), Math.Max(1, now.Height - Edge * 2 - Stand)); double k = r.Width * r.Height / tiles.Sum(t => t.V); int i = 0;
            while (i < tiles.Count)
            {
                double side = Math.Max(1, Math.Min(r.Width, r.Height)); var row = new List<double> { tiles[i].V * k }; while (i + row.Count < tiles.Count) { var more = new List<double>(row) { tiles[i + row.Count].V * k }; if (Worst(more, side) > Worst(row, side)) break; row = more; }
                double deep = row.Sum() / side, at = 0; bool tall = r.Width >= r.Height; foreach (double a in row) { double len = a / deep; tiles[i++].R = tall ? new Rect(r.X, r.Y + at, deep, len) : new Rect(r.X + at, r.Y, len, deep); at += len; }
                r = tall ? new Rect(r.X + deep, r.Y, Math.Max(0, r.Width - deep), r.Height) : new Rect(r.X, r.Y + deep, r.Width, Math.Max(0, r.Height - deep));
            }
        }
        protected override int Hit(Point p) { Lay(); return tiles.FindIndex(t => t.R.Contains(p)); }
        protected override void OnRender(DrawingContext g)
        {
            Lay(); double w = ActualWidth, h = ActualHeight - Stand, mid = w / 2; var body = Mix("Track", "Ink2", .22); g.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight)); g.DrawRectangle(body, null, new Rect(mid - 20, h - 2, 40, Stand - 4)); g.DrawRoundedRectangle(body, null, new Rect(mid - 54, h + Stand - 7, 108, 7), 3.5, 3.5); g.DrawRoundedRectangle(body, null, new Rect(0, 0, w, h), 12, 12); g.DrawRoundedRectangle(B("Surface"), null, new Rect(Edge - 1, Edge - 1, w - Edge * 2 + 2, h - Edge * 2 + 2), 7, 7);
            bool night = Paint.Of(this, "Ink").R > 128; for (int i = 0; i < tiles.Count; i++)
            {
                var t = tiles[i]; double q = Math.Max(0, Math.Min(1.04, In((double)i / tiles.Count))), tone = i == 0 ? 1 : Math.Max(0, .5 - i * .1); var r = t.R; r.Inflate(-Math.Min(1.5, r.Width / 3), -Math.Min(1.5, r.Height / 3)); if (q < .05) continue; var ink = i == 0 || night ? Brushes.White : B("Ink");
                g.PushTransform(new ScaleTransform(q, q, r.X + r.Width / 2, r.Y + r.Height / 2)); g.DrawRoundedRectangle(i == Hover && i > 0 ? Mix("AccentSoft", "Accent", tone + .18) : Mix("AccentSoft", "Accent", tone), null, r, 5, 5);
                if (r.Width > 46 && r.Height > 17) { double z = i == 0 ? 15 : 12; var a = F(t.Name, z, ink, true, r.Width - 16); bool two = r.Height > z * 2 + 20; g.DrawText(a, new Point(r.X + 9, two ? r.Y + 7 : r.Y + (r.Height - a.Height) / 2)); if (two) g.DrawText(F(t.Time, 12, ink, false, r.Width - 16), new Point(r.X + 9, r.Y + 7 + a.Height)); }
                else if (r.Width > 20 && r.Height > 20) { var a = F(t.Name.Substring(0, 1), 12, ink, true); g.DrawText(a, new Point(r.X + (r.Width - a.Width) / 2, r.Y + (r.Height - a.Height) / 2)); } g.Pop();
            }
            if (Hover >= 0 && Hover < tiles.Count) { var t = tiles[Hover]; Tip(g, t.Name + "  " + t.Time, t.R.X + t.R.Width / 2, t.R.Y + t.R.Height / 2 - 14); }
        }
    }

    static partial class Ui
    {
        static StackPanel Head(string small, string big) { return Stack(T(small, 13, "Ink2"), At(T(big, 17, "Ink", true), 0, 2, 0, 14)); }

        static UIElement Overview(Action<string> go)
        {
            DateTime now = DateTime.Now, today = now.Date; var hidden = store.Hidden(); var custom = store.Categories(); var days = store.LoadRange(today.AddDays(-6), today.AddDays(1)).ToDictionary(x => x.Date); Func<DateTime, Day> of = t => { Day x; return days.TryGetValue(t.ToString("yyyy-MM-dd"), out x) ? x : new Day(t.ToString("yyyy-MM-dd")); }; Func<Day, double> used = x => x.Hours.Sum(h => h[Day.Active]) / 60;
            Day d = of(today), y = of(today.AddDays(-1)); d.Hide(hidden); d.Tidy(custom); double min = used(d), old = (y.Hours.Take(now.Hour).Sum(h => h[Day.Active]) + y.Hours[now.Hour][Day.Active] * (now.Minute / 60.0)) / 60; var p = new StackPanel(); string first = d.Hours.Take(5).Sum(h => h[Day.Active]) > 0 ? "" : d.First; // 凌晨用过的话，First 不是真正的开始

            // 今天
            var big = T("", 54, "Ink", true); big.TextWrapping = TextWrapping.NoWrap; int hh = (int)min / 60, mm = (int)min % 60; Action<string, double> add = (s, z) => big.Inlines.Add(new Run(s) { FontSize = z }); if (hh > 0) { add(hh.ToString(), 54); add(L(" 小时 ", " h "), 18); } add(mm.ToString(), 54); add(L(" 分钟", " min"), 18);
            string cmp = min < 1 ? L("刚刚开始", "Just getting started") : old >= 1 ? L("比昨天此时" + (min >= old ? "多 " : "少 ") + Report.Hours(Math.Abs(min - old)), Report.Hours(Math.Abs(min - old)) + (min >= old ? " more" : " less") + " than this time yesterday") : used(y) > 0 ? L("昨天这时候还没开始", "You had not started by this time yesterday") : "";
            var left = Stack(T(L("今天 · " + today.Month + " 月 " + today.Day + " 日 " + "周" + "日一二三四五六"[(int)today.DayOfWeek], "Today · " + today.ToString("ddd, MMM d", CultureInfo.InvariantCulture)), 14, "Ink2"), At(big, 0, 2, 0, 2)); if (cmp != "") left.Children.Add(T(cmp, 14, "Ink2")); left.VerticalAlignment = VerticalAlignment.Center;
            Func<int, double> sum = f => d.Hours.Sum(h => h[f]); double far = sum(Day.Meters); var facts = new List<Tuple<string, string>>(); if (first != "") facts.Add(Tuple.Create(first, L("开始", "Started"))); if (sum(Day.Switches) >= 1) facts.Add(Tuple.Create(sum(Day.Switches).ToString("#,0"), L("切换窗口", "Switches"))); if (sum(Day.Clicks) >= 1) facts.Add(Tuple.Create(sum(Day.Clicks).ToString("#,0"), L("点击", "Clicks"))); if (far >= 1) facts.Add(Tuple.Create(far >= 1000 ? (far / 1000).ToString("0.0") + L(" 公里", " km") : far.ToString("0") + L(" 米", " m"), L("鼠标走了", "Mouse travel")));
            if (facts.Count > 0) { var mini = new Grid { Margin = new Thickness(0, 16, 0, 0) }; for (int i = 0; i < facts.Count; i++) { mini.ColumnDefinitions.Add(new ColumnDefinition()); var m = Stack(T(facts[i].Item1, 20, "Ink", true), T(facts[i].Item2, 12, "Ink2")); Grid.SetColumn(m, i); mini.Children.Add(m); } left.Children.Add(mini); }
            var hours = d.Hours.Select(h => h[Day.Active]).ToArray(); int peak = Array.IndexOf(hours, hours.Max()); Func<int, string> clock = h => L(h + " 点", h + ":00"); var dial = new Dial { Width = 188, Height = 188, Margin = new Thickness(18, 0, 0, 0), Values = hours, Core = h => h >= 0 ? Tuple.Create(clock(h), hours[h] > 0 ? Report.Hours(hours[h] / 60) : L("没有用", "none")) : min < 1 ? null : Tuple.Create(clock(peak), L("最忙", "busiest")) };
            var hero = new Grid(); hero.ColumnDefinitions.Add(new ColumnDefinition()); hero.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); Grid.SetColumn(dial, 1); hero.Children.Add(left); hero.Children.Add(dial); p.Children.Add(Panel(hero)); if (arriving) dial.Animate();

            // 今天的屏幕
            UIElement screen = null; var apps = d.Apps.Select(a => Tuple.Create(Lang.Term(a.Value.Name), a.Value.Hours.Sum())).Where(a => a.Item2 >= 60).OrderByDescending(a => a.Item2).ToList(); if (apps.Count > 0)
            {
                var show = apps.Take(apps.Count > 6 ? 5 : 6).Select(a => Tuple.Create(a.Item1, a.Item2, Report.Hours(a.Item2 / 60))).ToList(); if (apps.Count > 6) { double rest = apps.Skip(5).Sum(a => a.Item2); show.Add(Tuple.Create(L("其他", "Others"), rest, Report.Hours(rest / 60))); }
                var art = new Monitor { Height = 218 }; art.Set(show); if (arriving) art.Enter(120); var s = Head(L("今天的屏幕", "Today's screen"), L("主角是 ", "Mostly ") + apps[0].Item1); s.Children.Add(art); screen = s;
            }

            // 最近 7 天
            var week = Enumerable.Range(0, 7).Select(i => used(of(today.AddDays(i - 6)))).ToArray(); var full = week.Take(6).Where(v => v >= 1).ToList(); UIElement seven = null; if (full.Count > 0)
            {
                Func<int, string> name = i => { var t = today.AddDays(i - 6); return i == 6 ? L("今天", "Today") : L("周" + "日一二三四五六"[(int)t.DayOfWeek], t.ToString("ddd", CultureInfo.InvariantCulture)); };
                var art = new Columns { Height = 218, Values = week, Star = 6, Text = Report.Hours, Marks = Enumerable.Range(0, 7).Select(i => i == 6 ? name(i) : Lang.En ? name(i).Substring(0, 2) : name(i).Substring(1)).ToArray(), Tips = week.Select((v, i) => name(i) + "  " + (v >= 1 ? Report.Hours(v) : L("没有用", "none"))).ToArray() }; if (arriving) art.Enter(200); var s = Head(L("最近 7 天", "Last 7 days"), L("平时一天 ", "Usually ") + Report.Hours(full.Average()) + L("", " a day")); s.Children.Add(art); seven = s;
            }
            if (screen != null && seven != null) { var g = Two(Panel(screen, 0, 5), Panel(seven, 5, 0)); g.ColumnDefinitions[0].Width = new GridLength(1.3, GridUnitType.Star); p.Children.Add(g); } else if (screen != null || seven != null) p.Children.Add(Panel(screen ?? seven));

            // 报告
            var next = Enum.GetValues(typeof(PeriodKind)).Cast<PeriodKind>().Where(set.Plan).Select(k => Period.Of(k, now)).OrderBy(x => x.End).FirstOrDefault(); var last = ReportIndex.Load(store).FirstOrDefault(); UIElement recent = null, soon = null;
            if (last != null) { var b = B(L("打开", "Open"), "Quiet", delegate { ShowReport(last); }); b.SetResourceReference(Control.BackgroundProperty, "Surface"); b.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(b, Dock.Right); var t = Stack(T(L("最新报告", "Latest report"), 13, "Ink2"), At(T(last.KindName + " · " + last.Title, 17, "Ink", true), 0, 2, 12, 2), T(last.Summary, 13, "Ink2")); var g = new DockPanel(); g.Children.Add(b); g.Children.Add(t); recent = g; }
            if (next != null)
            {
                DateTime due = next.End + set.Time; int wait = (int)(due.Date - today).TotalDays; double part = Math.Max(.02, Math.Min(1, (now - next.Start).TotalSeconds / (due - next.Start).TotalSeconds)); var bar = new Grid { Height = 6, Margin = new Thickness(0, 9, 0, 0) }; bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) }); bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - part, GridUnitType.Star) }); var track = new Border { CornerRadius = new CornerRadius(3) }; track.SetResourceReference(Border.BackgroundProperty, "Track"); Grid.SetColumnSpan(track, 2); var on = new Border { CornerRadius = new CornerRadius(3) }; on.SetResourceReference(Border.BackgroundProperty, "Accent"); bar.Children.Add(track); bar.Children.Add(on); if (arriving) Motion.Grow(on, 320);
                soon = Hint(Stack(T(L("下一份", "Next: ") + next.Name, 13, "Ink2"), At(T(wait <= 0 ? L("今天 ", "Today at ") + due.ToString("H:mm") : wait == 1 ? L("明天 ", "Tomorrow at ") + due.ToString("H:mm") : L("还有 " + wait + " 天", "In " + wait + " days"), 17, "Ink", true), 0, 2, 0, 2), bar), When(next.Kind, set.Time));
            }
            if (recent != null && soon != null) { var g = Two(Panel(recent, 0, 5), Panel(soon, 5, 0)); g.ColumnDefinitions[0].Width = new GridLength(1.3, GridUnitType.Star); p.Children.Add(g); } else if (recent != null || soon != null) p.Children.Add(Panel(recent ?? soon)); return p;
        }
    }
}
