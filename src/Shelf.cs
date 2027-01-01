using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace WinRecap
{
    // 报告页：一年一张图。年、季、月、周各占一行，按时间对齐；再多的报告也还是这么大
    static partial class Ui
    {
        static string shelfKey; // 记住上次选中的，刷新和切换页面后还在原处
        static UIElement Reports(Window w)
        {
            var page = new StackPanel(); var hero = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(26, 22, 26, 22), MinHeight = 204 }; hero.SetResourceReference(Border.BackgroundProperty, "Sunk"); var map = new StackPanel(); DateTime now = DateTime.Now; bool busy = false, stale = true, picked = false;
            Dictionary<string, ReportEntry> made = null; HashSet<string> days = null; int year = 0, turn = 0; Action<string> pick = null; Action draw = null; Func<List<int>> years = () => made.Values.Select(e => YearOf(Period.FromKey(e.Key))).Concat(days.Select(d => int.Parse(d.Substring(0, 4)))).Concat(new[] { now.Year }).Distinct().OrderBy(y => y).ToList();
            Action load = delegate { made = ReportIndex.Load(store).Where(e => Period.FromKey(e.Key) != null).GroupBy(e => e.Key).ToDictionary(g => g.Key, g => g.First()); days = Recorded(); stale = true; }; load();

            var head = new Grid(); head.Children.Add(Title(L("报告", "Reports"))); var quick = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
            foreach (PeriodKind k in Enum.GetValues(typeof(PeriodKind))) { PeriodKind x = k; var b = B(NowName(k), "Quiet", delegate { pick(Period.Of(x, DateTime.Now).Key); }); b.Margin = new Thickness(8, 0, 0, 0); b.Padding = new Thickness(13, 0, 13, 0); b.FontSize = 13; quick.Children.Add(b); } head.Children.Add(quick);

            Action<Period> show = p =>
            {
                ReportEntry e; made.TryGetValue(p.Key, out e); bool current = now < p.End; int mine = ++turn; var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; var title = T(p.Title, 26, "Ink", true); var say = At(T(e != null ? e.Summary : current ? L("还没结束，可以先看看到今天为止的", "Still in progress. See how it looks so far") : L("这份报告还没有生成", "This report has not been created"), 14, "Ink2"), 0, 4, 0, 0) as TextBlock; var more = At(T(" ", 14, "Ink2"), 0, 2, 0, 0) as TextBlock;
                string when = e != null && e.Partial ? L("，截至 ", ", up to ") + e.Created.Substring(5, 5) : ""; left.Children.Add(T(p.Name + when, 13, "Ink2")); left.Children.Add(title); left.Children.Add(say); left.Children.Add(more); var acts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 18, 0, 0) }; left.Children.Add(acts); Button make = null;
                Action create = async delegate
                {
                    if (busy) return; busy = true; make.IsEnabled = false; say.Text = L("正在整理数据…", "Putting it together…"); string err = null; ReportEntry got = null; await Task.Run(delegate { try { string info; got = Program.Generate(store, p, DateTime.Now, null, out info); } catch (Exception x) { err = x.Message; } });
                    busy = false; make.IsEnabled = true; if (got == null) { say.Text = err != null ? L("没有生成：", "Could not create it: ") + err : L("这段时间还没有数据", "No data for this period yet"); return; } load(); if (shelfKey == p.Key) pick(p.Key); else { stale = false; draw(); } ShowReport(got);
                };
                if (e != null) acts.Children.Add(B(L("查看", "View"), "Primary", delegate { ShowReport(e); })); if (e != null && p.Kind == PeriodKind.year) acts.Children.Add(At(B(L("播放回顾", "Play recap"), "Quiet", delegate { ShowReport(e, true); }), 8, 0, 0, 0));
                make = B(e == null ? L("生成", "Create") : current || e.Partial ? L("更新", "Refresh") : L("重新生成", "Create again"), e == null ? "Primary" : "Quiet", create); if (e != null) make.Margin = new Thickness(8, 0, 0, 0); acts.Children.Add(make); foreach (Button b in acts.Children) if (b.ReadLocalValue(FrameworkElement.StyleProperty) != DependencyProperty.UnsetValue && b.Style == App.Resources["Quiet"]) b.SetResourceReference(Control.BackgroundProperty, "Surface");
                if (e != null) { var bin = B("\uE74D", "Chrome", delegate { Ask(w, L("删除“" + p.Name + " · " + p.Title + "”？", "Delete " + p.Name + " · " + p.Title + "?"), L("会移到回收站。", "It goes to the Recycle Bin."), L("删除", "Delete"), delegate { ReportIndex.Remove(store, e); load(); pick(p.Key); }); }); bin.FontSize = 14; bin.Width = 36; bin.Margin = new Thickness(8, 0, 0, 0); bin.ToolTip = L("删除", "Delete"); AutomationProperties.SetName(bin, L("删除", "Delete")); acts.Children.Add(bin); }
                var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.Children.Add(left); hero.Child = g; var hidden = store.Hidden(); var custom = store.Categories(); var task = Task.Run(delegate { var l = store.LoadRange(p.Start, p.End); foreach (var d in l) { d.Hide(hidden); d.Tidy(custom); } return l; });
                // 那段时间的作息和主角，读完再补上，不挡住点选
                task.ContinueWith(t => { if (t.IsFaulted || turn != mine || t.Result.Count == 0) return; var hours = Enumerable.Range(0, 24).Select(h => t.Result.Sum(d => d.Hours[h][Day.Active])).ToArray(); if (hours.Sum() <= 0) return; var dial = new Dial { Width = 158, Height = 158, Values = hours, Margin = new Thickness(20, 0, 0, 0) }; Grid.SetColumn(dial, 1); g.Children.Add(dial); dial.Animate();
                    var top = t.Result.SelectMany(d => d.Apps).Where(a => a.Key != Day.HiddenKey && a.Key != Day.SystemKey).GroupBy(a => a.Key).Select(a => new { a.Last().Value.Name, S = a.Sum(x => x.Value.Hours.Sum()) }).OrderByDescending(a => a.S).FirstOrDefault(); if (top != null) more.Text = L("主角是 ", "Mostly ") + Lang.Term(top.Name) + L("，", ", ") + Report.Hours(top.S / 60); }, TaskScheduler.FromCurrentSynchronizationContext());
            };

            draw = delegate
            {
                map.Children.Clear(); var all = years(); var bar = new Grid { Margin = new Thickness(0, 26, 0, 14) }; bar.Children.Add(T(year.ToString(), 20, "Ink", true)); var nav = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                foreach (int step in new[] { -1, 1 }) { int to = step < 0 ? all.Where(y => y < year).DefaultIfEmpty(0).Max() : all.Where(y => y > year).DefaultIfEmpty(0).Min(); var b = B(step < 0 ? "\uE76B" : "\uE76C", "Chrome", delegate { year = to; draw(); Motion.Stagger(map); }); b.Width = 34; b.FontSize = 12; b.IsEnabled = to != 0; b.Opacity = to != 0 ? 1 : .3; b.IsTabStop = true; AutomationProperties.SetName(b, to == 0 ? L(step < 0 ? "没有更早的" : "没有更晚的", step < 0 ? "Nothing earlier" : "Nothing later") : to.ToString()); nav.Children.Add(b); } if (all.Count > 1) bar.Children.Add(nav); map.Children.Add(bar);
                map.Children.Add(Lane(PeriodKind.year, year, made, days, now, 46, pick, picked)); map.Children.Add(Lane(PeriodKind.quarter, year, made, days, now, 46, pick, picked)); map.Children.Add(Lane(PeriodKind.month, year, made, days, now, 46, pick, picked)); map.Children.Add(Lane(PeriodKind.week, year, made, days, now, 34, pick, picked));
            };
            pick = key => { var p = Period.FromKey(key); if (p == null) return; shelfKey = key; now = DateTime.Now; picked |= map.Children.Count > 0; /* 刚打开时不标出选中的格子 */ if (stale || YearOf(p) != year) { year = YearOf(p); stale = false; draw(); } else foreach (var c in map.Children.OfType<Grid>().SelectMany(g => g.Children.OfType<RadioButton>())) if ((string)c.Tag == key) c.IsChecked = true; show(p); };
            var first = ReportIndex.Load(store).FirstOrDefault(e => Period.FromKey(e.Key) != null); page.Children.Add(head); page.Children.Add(hero); page.Children.Add(map); pick(shelfKey ?? (first != null ? first.Key : Period.Of(PeriodKind.week, now).Key)); return page;
        }

        static string NowName(PeriodKind k) { return new[] { L("本周", "This week"), L("本月", "This month"), L("本季度", "This quarter"), L("今年", "This year") }[(int)k]; }
        public static int YearOf(Period p) { return p.Kind == PeriodKind.week ? p.Start.AddDays(3).Year : p.Start.Year; } // 周按周四所在的年份算
        // 有记录的日子，包括从系统日志抄下来的
        static HashSet<string> Recorded()
        {
            DateTime t; var r = new HashSet<string>(SysLog.Load(store).Days.Keys); if (Directory.Exists(store.DataDir)) foreach (string f in Directory.GetFiles(store.DataDir, "*.tsv")) { string n = Path.GetFileNameWithoutExtension(f); if (DateTime.TryParseExact(n, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) r.Add(n); } return r;
        }
        public static List<Period> Periods(PeriodKind k, int year)
        {
            var l = new List<Period>(); for (var p = k == PeriodKind.week ? Period.Of(k, new DateTime(year, 1, 4)) : Period.Of(k, new DateTime(year, 1, 1)); YearOf(p) == year; p = Period.Of(k, p.End)) l.Add(p); return l;
        }

        // 一行格子。颜色越深，那段时间平均每天用得越多；没有报告但有记录的只描边，点开可以生成
        static UIElement Lane(PeriodKind kind, int year, Dictionary<string, ReportEntry> made, HashSet<string> days, DateTime now, double height, Action<string> pick, bool mark)
        {
            var g = new Grid { Margin = new Thickness(-3, 0, -3, 8) }; var all = Periods(kind, year); Func<ReportEntry, Period, double> use = (e, p) => { double v; string[] f = e.Headline.Split('|'); return f.Length > 1 && double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v / Math.Max(1, ((now < p.End ? now.Date.AddDays(1) : p.End) - p.Start).TotalDays) : 0; }; double max = Math.Max(1, all.Where(p => made.ContainsKey(p.Key)).Select(p => use(made[p.Key], p)).DefaultIfEmpty(1).Max()); bool tiny = kind == PeriodKind.week;
            Color page = ((SolidColorBrush)App.Resources["Surface"]).Color, acc = ((SolidColorBrush)App.Resources["Accent"]).Color;
            for (int i = 0; i < all.Count; i++)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition()); var p = all[i]; ReportEntry e; bool has = made.TryGetValue(p.Key, out e), open = now >= p.Start && now < p.End, any = has || open || Enumerable.Range(0, (int)(p.End - p.Start).TotalDays).Any(d => days.Contains(p.Start.AddDays(d).ToString("yyyy-MM-dd")));
                var c = new RadioButton { GroupName = "shelf", Height = height, Margin = new Thickness(tiny ? 1 : 3, 0, tiny ? 1 : 3, 0), IsEnabled = any, IsChecked = mark && p.Key == shelfKey, Tag = p.Key }; c.SetResourceReference(FrameworkElement.StyleProperty, "Cell"); double k = has ? .38 + .62 * Math.Min(1, use(e, p) / max) : 0;
                if (has) { var b = new SolidColorBrush(Color.FromRgb((byte)(page.R + (acc.R - page.R) * k), (byte)(page.G + (acc.G - page.G) * k), (byte)(page.B + (acc.B - page.B) * k))); b.Freeze(); c.Background = b; c.BorderThickness = new Thickness(0); } else if (any) c.SetResourceReference(Control.BorderBrushProperty, open ? "Accent" : "Line"); else { c.SetResourceReference(Control.BackgroundProperty, "Track"); c.BorderThickness = new Thickness(0); }
                string name = kind == PeriodKind.year ? L("全年", "Full year") : kind == PeriodKind.quarter ? L("第" + "一二三四"[i] + "季度", "Q" + (i + 1)) : kind == PeriodKind.month ? L(p.Start.Month + " 月", p.Start.ToString("MMM", CultureInfo.InvariantCulture)) : "";
                if (!tiny) { var t = T(name, 13, has || open ? "Ink" : any ? "Ink2" : "Off", has); t.TextWrapping = TextWrapping.NoWrap; if (has && (k > .62 || dark)) t.Foreground = Brushes.White; c.Content = t; }
                string range = tiny ? "\n" + L(p.Start.Month + " 月 " + p.Start.Day + " 日 – " + p.End.AddDays(-1).Month + " 月 " + p.End.AddDays(-1).Day + " 日", p.Start.ToString("MMM d", CultureInfo.InvariantCulture) + " – " + p.End.AddDays(-1).ToString("MMM d", CultureInfo.InvariantCulture)) : "", tip = p.Title + range + "\n" + (has ? e.Summary : open ? L("进行中", "In progress") : any ? L("未生成", "Not created") : L("没有记录", "No records")); c.ToolTip = tip; ToolTipService.SetInitialShowDelay(c, 150); ToolTipService.SetShowOnDisabled(c, true); AutomationProperties.SetName(c, tip.Replace("\n", L("，", ", ")));
                string key = p.Key; c.Checked += delegate { if (c.IsLoaded && shelfKey != key) pick(key); }; c.MouseDoubleClick += delegate { if (has) ShowReport(e); }; Grid.SetColumn(c, i); g.Children.Add(c);
            }
            return g;
        }
    }
}
