using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace StepSignal
{
    public abstract class Display : FrameworkElement
    {
        protected static SolidColorBrush Ink(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        protected static readonly Brush Gold = Ink("#FFB820"), Grey = Ink("#A6B1B5");
        static readonly Typeface Numbers = new Typeface("Consolas");
        protected void Label(DrawingContext dc, string label, double x, double y, bool center = false)
        {
            var text = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Numbers, 12, Grey, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text, new Point(Math.Round(x - (center ? text.Width * .5 : 0)), Math.Round(y - text.Height * .5)));
        }
    }

    public sealed class ResponsePlot : Display
    {
        readonly Filter[] bands = new Filter[5];
        int rate = 48000;
        bool bypass;

        internal void Update(Mix mix, int sampleRate)
        {
            rate = sampleRate;
            bypass = mix.Bypass;
            Filter.Configure(bands, rate, mix.Steps, mix.Wind);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double left = 34, right = ActualWidth - 7, top = 10, bottom = ActualHeight - 23;
            if (right - left < 100 || bottom - top < 25) return;
            double max = Math.Min(20000, rate * .49);
            double X(double hz) => left + Math.Log(hz / 20) / Math.Log(max / 20) * (right - left);
            double Y(double gain) => top + (8 - gain) / 25 * (bottom - top);
            Point Sample(double hz)
            {
                double db = 0;
                if (!bypass) foreach (var band in bands) db += band.GainDb(hz, rate);
                return new Point(X(hz), Y(db));
            }
            var grid = new Pen(Ink("#2C3336"), 1);
            var zero = new Pen(Ink("#576065"), 1) { DashStyle = DashStyles.Dash };
            for (int gain = 8; gain >= -16; gain -= 8)
            {
                double y = Y(gain);
                dc.DrawLine(gain == 0 ? zero : grid, new Point(left, y), new Point(right, y));
                Label(dc, gain == 0 ? "0" : gain.ToString("+0;-0"), gain == 0 ? 14 : gain > 0 || gain == -8 ? 7 : 0, y);
            }
            foreach (int hz in new[] { 30, 100, 300, 1000, 3000, 10000 })
            {
                double x = X(hz);
                dc.DrawLine(grid, new Point(x, top), new Point(x, bottom));
                Label(dc, hz < 1000 ? hz.ToString() : hz / 1000 + "k", x, bottom + 14, true);
            }
            Brush line = bypass ? Grey : Gold;
            var path = new StreamGeometry();
            using (var ctx = path.Open())
            {
                ctx.BeginFigure(new Point(left, bottom), true, false);
                ctx.LineTo(Sample(20), false, false);
                for (int n = 1; n <= 240; n++)
                    ctx.LineTo(Sample(20 * Math.Pow(max / 20, n / 240.0)), true, true);
                ctx.LineTo(new Point(right, bottom), false, false);
            }
            var fill = new LinearGradientBrush(Color.FromArgb(87, 255, 177, 25), Color.FromArgb(4, 255, 184, 32), 90);
            dc.DrawGeometry(bypass ? null : fill, new Pen(line, 2.4), path);
            if (!bypass)
            {
                var edge = new Pen(line, 2);
                foreach (int hz in new[] { 155, 340, 810, 2350, 7900 })
                    dc.DrawEllipse(Ink("#191A17"), edge, Sample(hz), 3.7, 3.7);
            }
        }
    }

    public sealed class LevelMeter : Display
    {
        static readonly Brush Dark = Ink("#383F43"), High = Ink("#FF8466");
        double left, right;
        internal void Update(float l, float r)
        {
            if (left == l && right == r) return;
            left = l; right = r;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            int segments = (int)((ActualWidth - 21) / 7);
            if (segments < 1) return;
            double width = (ActualWidth - 21) / segments;
            for (int j = 0; j < 2; j++)
            {
                double level = j == 0 ? left : right;
                double db = 20 * Math.Log10(Math.Max(.00001, level));
                int count = (int)Math.Round((db + 60) * segments / 60);
                Label(dc, j == 0 ? "L" : "R", 1, j * 20 + 10);
                for (int i = 0; i < segments; i++)
                {
                    var color = i >= count ? Dark : i > .9 * segments ? High : Gold;
                    dc.DrawRectangle(color, null, new Rect(21 + i * width, 5 + j * 20, width - 2, 10));
                }
            }
        }
    }
}
