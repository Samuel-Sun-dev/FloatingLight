using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TickerGlass
{
    internal static class Spark
    {
        public static void Draw(Canvas area, Quote q, Trend trend, SolidColorBrush ink)
        {
            area.Children.Clear();
            if (trend == null || trend.Day != q.Stamp.Date || q.Price <= 0) return;
            int last = Trend.Minute(q.Stamp);
            if (last < 0 && Market.Hm(q.Stamp) >= 1500) last = 241;
            if (last < 0 && Market.Hm(q.Stamp) >= 1130) last = 120;
            if (last < 0) return;
            var series = new List<decimal>();
            foreach (var pair in trend.Values)
            {
                if (pair.Key > last) break;
                series.Add(pair.Value);
            }
            if (series.Count == 0) return;
            if (series[series.Count - 1] != q.Price || series.Count == 1) series.Add(q.Price);
            double lo = (double)series.Min();
            double hi = (double)series.Max();
            double range = Math.Max(.01, hi - lo);
            double mid = (lo + hi) / 2;
            double w = area.Width - 8;
            double h = area.Height;
            Func<double, double> y = p => h / 2 - (p - mid) / range * (h - 13);
            Color color = ink.Color;
            double baseline = y((double)q.Previous);
            if (baseline > 1 && baseline < h - 1)
                area.Children.Add(new Line { X1 = 0, X2 = w, Y1 = baseline, Y2 = baseline,
                    Stroke = Brushes.White, Opacity = .28, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 2, 3 } });
            var line = new Polyline { Stroke = ink, StrokeThickness = 1.65, StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            for (int i = 0; i < series.Count; i++)
                line.Points.Add(new Point(1 + (w - 1) * i / (series.Count - 1), y((double)series[i])));
            var under = new Polygon { Points = line.Points.Clone(), Fill = new LinearGradientBrush(
                Color.FromArgb(83, color.R, color.G, color.B), Color.FromArgb(0, color.R, color.G, color.B), 90) };
            under.Points.Add(new Point(w, h));
            under.Points.Add(new Point(1, h));
            area.Children.Add(under);
            area.Children.Add(line);
            foreach (int size in new int[] { 13, 5 })
            {
                var dot = new Ellipse { Width = size, Height = size, Fill = ink, Opacity = size == 5 ? 1 : .22 };
                Canvas.SetLeft(dot, w - size * .5);
                Canvas.SetTop(dot, y((double)q.Price) - size * .5);
                area.Children.Add(dot);
            }
        }
    }
}
