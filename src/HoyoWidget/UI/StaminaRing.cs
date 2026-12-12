using System;
using System.Windows;
using System.Windows.Media;

namespace HoyoWidget.UI
{
    /// <summary>A 300° gauge (gap at the bottom), drawn directly for crisp edges at any DPI.</summary>
    public sealed class StaminaRing : FrameworkElement
    {
        private const double StartAngle = 120; // degrees, clockwise from +X (screen coords)
        private const double Sweep = 300;

        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
            nameof(Value), typeof(double), typeof(StaminaRing),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty RingBrushProperty = DependencyProperty.Register(
            nameof(RingBrush), typeof(Brush), typeof(StaminaRing),
            new FrameworkPropertyMetadata(Brushes.Orange, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
            nameof(TrackBrush), typeof(Brush), typeof(StaminaRing),
            new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
                FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
            nameof(Thickness), typeof(double), typeof(StaminaRing),
            new FrameworkPropertyMetadata(9.0, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>0..1</summary>
        public double Value
        {
            get => (double)GetValue(ValueProperty);
            set => SetValue(ValueProperty, value);
        }

        public Brush RingBrush
        {
            get => (Brush)GetValue(RingBrushProperty);
            set => SetValue(RingBrushProperty, value);
        }

        public Brush TrackBrush
        {
            get => (Brush)GetValue(TrackBrushProperty);
            set => SetValue(TrackBrushProperty, value);
        }

        public double Thickness
        {
            get => (double)GetValue(ThicknessProperty);
            set => SetValue(ThicknessProperty, value);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double size = Math.Min(ActualWidth, ActualHeight);
            if (size <= Thickness * 2) return;
            var center = new Point(ActualWidth / 2, ActualHeight / 2);
            double r = (size - Thickness) / 2;

            var trackPen = new Pen(TrackBrush, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawGeometry(null, trackPen, Arc(center, r, StartAngle, Sweep));

            double v = Math.Clamp(Value, 0, 1);
            if (v > 0.001)
            {
                var pen = new Pen(RingBrush, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawGeometry(null, pen, Arc(center, r, StartAngle, Sweep * v));
            }
        }

        private static Geometry Arc(Point c, double r, double startDeg, double sweepDeg)
        {
            sweepDeg = Math.Min(sweepDeg, 359.9);
            Point P(double deg)
            {
                double rad = deg * Math.PI / 180;
                return new Point(c.X + r * Math.Cos(rad), c.Y + r * Math.Sin(rad));
            }

            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(P(startDeg), false, false);
                ctx.ArcTo(P(startDeg + sweepDeg), new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            return g;
        }
    }
}
