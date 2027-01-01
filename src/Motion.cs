using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WinRecap
{
    // 弹簧：冲过头一点再回来。没有参数，因为动画冻结时会按类型重建缓动函数
    class Spring : EasingFunctionBase
    {
        public static double Rest(double t) { double r = 1 - t * t * t * t; return r * r; } // 让余下的摆动在终点前正好归零，否则最后一帧会跳一下
        public static double Curve(double t) { return t <= 0 ? 0 : t >= 1 ? 1 : 1 - Math.Exp(-7 * t) * Math.Cos(9 * t) * Rest(t); }
        public Spring() { EasingMode = EasingMode.EaseIn; }
        protected override double EaseInCore(double t) { return Curve(t); }
        protected override Freezable CreateInstanceCore() { return new Spring(); }
    }
    // 更松和更紧的两种，混着用，动作就不会整齐划一
    class LooseSpring : EasingFunctionBase { public LooseSpring() { EasingMode = EasingMode.EaseIn; } protected override double EaseInCore(double t) { return t >= 1 ? 1 : 1 - Math.Exp(-5.8 * t) * Math.Cos(10.5 * t) * Spring.Rest(t); } protected override Freezable CreateInstanceCore() { return new LooseSpring(); } }
    class TightSpring : EasingFunctionBase { public TightSpring() { EasingMode = EasingMode.EaseIn; } protected override double EaseInCore(double t) { return t >= 1 ? 1 : 1 - Math.Exp(-8.5 * t) * Math.Cos(7 * t) * Spring.Rest(t); } protected override Freezable CreateInstanceCore() { return new TightSpring(); } }
    // 几乎不回弹，用于大块内容
    class Glide : EasingFunctionBase
    {
        public Glide() { EasingMode = EasingMode.EaseIn; }
        protected override double EaseInCore(double t) { return t >= 1 ? 1 : 1 - Math.Exp(-8 * t) * Math.Cos(5 * t) * Spring.Rest(t); }
        protected override Freezable CreateInstanceCore() { return new Glide(); }
    }

    // 全部动画都从这里走。系统关闭了动画效果时直接到位
    static class Motion
    {
        static readonly Random dice = new Random();
        // 在 1 附近随机，spread 是最大偏差
        public static double Vary(double spread) { return 1 + (dice.NextDouble() * 2 - 1) * spread; }
        static IEasingFunction AnySpring() { int n = dice.Next(4); return n == 0 ? (IEasingFunction)new LooseSpring() : n == 1 ? new TightSpring() : (IEasingFunction)new Spring(); }
        public static bool On { get { return SystemParameters.ClientAreaAnimation; } }
        public static DoubleAnimation To(double to, int ms, IEasingFunction ease = null) { return new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease ?? new Spring() }; }
        // 等 delay 毫秒再从 from 出发；等待期间停在起点，不会先闪一下终点
        static DoubleAnimationUsingKeyFrames Late(double from, double to, int delay, int ms, IEasingFunction ease)
        {
            var a = new DoubleAnimationUsingKeyFrames(); a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero))); a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay)))); a.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + ms)), ease)); return a;
        }

        public static void Rise(FrameworkElement e, int delay, double from = 22)
        {
            if (!On) return; var m = new TranslateTransform(); e.RenderTransform = m; int late = (int)(delay * Vary(.35)); m.BeginAnimation(TranslateTransform.YProperty, Late(from * Vary(.4), 0, late, (int)(660 * Vary(.22)), AnySpring())); m.BeginAnimation(TranslateTransform.XProperty, Late(dice.Next(-7, 8), 0, late, (int)(780 * Vary(.2)), new TightSpring())); e.BeginAnimation(UIElement.OpacityProperty, Late(0, 1, late, (int)(220 * Vary(.3)), null));
        }
        // 一页里的内容依次浮上来，屏幕外的不必等
        public static void Stagger(object page)
        {
            var p = page as Panel; if (p == null || !On) return; int i = 0; foreach (UIElement c in p.Children) { var e = c as FrameworkElement; if (e != null && e.Visibility == Visibility.Visible) Rise(e, Math.Min(i++, 12) * 32); }
        }
        public static void Grow(FrameworkElement bar, int delay)
        {
            if (!On) return; var s = new ScaleTransform(); bar.RenderTransformOrigin = new Point(0, .5); bar.RenderTransform = s; s.BeginAnimation(ScaleTransform.ScaleXProperty, Late(0, 1, (int)(delay * Vary(.3)), (int)(820 * Vary(.25)), AnySpring()));
        }
        public static void Pop(FrameworkElement e, double from)
        {
            if (!On) return; var s = new ScaleTransform(); e.RenderTransformOrigin = new Point(.5, .5); e.RenderTransform = s; s.BeginAnimation(ScaleTransform.ScaleXProperty, Late(from, 1, 0, 480, new Spring())); s.BeginAnimation(ScaleTransform.ScaleYProperty, Late(from, 1, 0, 480, new Spring())); e.BeginAnimation(UIElement.OpacityProperty, Late(0, 1, 0, 140, null));
        }
        public static void Turn(FrameworkElement e, double angle, bool animate)
        {
            var r = e.RenderTransform as RotateTransform; if (r == null) { e.RenderTransformOrigin = new Point(.5, .5); e.RenderTransform = r = new RotateTransform(); }
            if (animate && On) r.BeginAnimation(RotateTransform.AngleProperty, To(angle, 460)); else { r.BeginAnimation(RotateTransform.AngleProperty, null); r.Angle = angle; }
        }

        // 展开和收起高度。收起后不占位置
        public static void Unfold(FrameworkElement e, bool open)
        {
            if (!On) { e.Visibility = open ? Visibility.Visible : Visibility.Collapsed; return; }
            double from = e.Visibility == Visibility.Visible ? e.ActualHeight : 0; e.BeginAnimation(FrameworkElement.HeightProperty, null); e.Visibility = Visibility.Visible; e.ClipToBounds = true; e.UpdateLayout(); double to = open ? e.ActualHeight : 0;
            var a = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(open ? 420 : 220)) { EasingFunction = open ? (IEasingFunction)new Glide() : new CubicEase { EasingMode = EasingMode.EaseOut } }; bool done = false; e.Tag = a;
            a.Completed += delegate { if (done || e.Tag != (object)a) return; done = true; e.BeginAnimation(FrameworkElement.HeightProperty, null); e.ClipToBounds = false; if (!open) e.Visibility = Visibility.Collapsed; }; e.BeginAnimation(FrameworkElement.HeightProperty, a); if (open) Stagger(e);
        }

        // 按下时缩小一点，松开弹回来
        public static void Press()
        {
            Action<object, double, int> scale = (o, to, ms) =>
            {
                var b = o as ButtonBase; if (b == null || b is CheckBox || !On) return; var s = b.RenderTransform as ScaleTransform; if (s == null || s.IsFrozen) { b.RenderTransformOrigin = new Point(.5, .5); b.RenderTransform = s = new ScaleTransform(); }
                var a = To(to, ms, to < 1 ? (IEasingFunction)new CubicEase { EasingMode = EasingMode.EaseOut } : new Spring()); s.BeginAnimation(ScaleTransform.ScaleXProperty, a); s.BeginAnimation(ScaleTransform.ScaleYProperty, a);
            };
            EventManager.RegisterClassHandler(typeof(ButtonBase), UIElement.PreviewMouseLeftButtonDownEvent, new System.Windows.Input.MouseButtonEventHandler((o, e) => scale(o, ((FrameworkElement)o).ActualWidth > 90 ? .97 : .92, 90)), true);
            EventManager.RegisterClassHandler(typeof(ButtonBase), UIElement.LostMouseCaptureEvent, new System.Windows.Input.MouseEventHandler((o, e) => scale(o, 1, 480)), true);
        }

        // 选中项背后的底块，切换时滑过去。place(false) 用于窗口大小变化，直接到位
        public static Action<bool> Follow(Border pill, FrameworkElement host, Func<FrameworkElement> current, bool sideways)
        {
            var m = new TranslateTransform(); pill.RenderTransform = m; pill.HorizontalAlignment = sideways ? HorizontalAlignment.Left : HorizontalAlignment.Stretch; pill.VerticalAlignment = VerticalAlignment.Top; pill.IsHitTestVisible = false; Visual seen = null;
            return slide =>
            {
                var c = current(); if (c == null || !c.IsLoaded || c.ActualWidth == 0) return; Point p = c.TranslatePoint(new Point(0, 0), host); var axis = sideways ? TranslateTransform.XProperty : TranslateTransform.YProperty; double at = sideways ? p.X : p.Y, size = sideways ? c.ActualWidth : c.ActualHeight; var length = sideways ? FrameworkElement.WidthProperty : FrameworkElement.HeightProperty;
                if (!sideways) m.X = 0; else { m.Y = p.Y; pill.Height = c.ActualHeight; }
                if (slide && On && seen != null) { m.BeginAnimation(axis, To(at, 520)); pill.BeginAnimation(length, To(size, 420, new Glide())); }
                else { m.BeginAnimation(axis, null); pill.BeginAnimation(length, null); if (sideways) { m.X = at; pill.Width = size; } else { m.Y = at; pill.Height = size; } }
                seen = c;
            };
        }
    }
}
