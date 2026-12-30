using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using XXT.Domain;

namespace XXT.UI
{
    /// <summary>CSV 图表 X 轴类型。</summary>
    public enum CsvAxisKind
    {
        Time = 0,
        Numeric = 1,
        Category = 2
    }

    public sealed class CsvSeriesPoint
    {
        public double X;
        public double Y;
        /// <summary>X 轴原始文本（分类轴/时间轴标签显示用）。</summary>
        public string Label = string.Empty;
    }

    public sealed class CsvChartSeries
    {
        public string Name = string.Empty;
        public Color Color;
        public List<CsvSeriesPoint> Points = new List<CsvSeriesPoint>();
    }

    /// <summary>
    /// CSV 多列曲线图（工业记录仪风格：多纵列同轴显示、自动量程、图例含最新值、时间/数值/分类 X 轴）。
    /// 供数据报表页勾选 CSV 列后绘制曲线使用。
    /// </summary>
    public class CsvLineChart : Control
    {
        /// <summary>曲线配色（工业风，高对比且互相区分）。</summary>
        public static readonly Color[] Palette =
        {
            Color.FromArgb(30, 90, 134),
            Color.FromArgb(196, 106, 0),
            Color.FromArgb(27, 138, 143),
            Color.FromArgb(142, 68, 173),
            Color.FromArgb(46, 125, 50),
            Color.FromArgb(192, 57, 43),
            Color.FromArgb(84, 110, 122),
            Color.FromArgb(212, 160, 23),
            Color.FromArgb(0, 121, 107),
            Color.FromArgb(94, 53, 177)
        };

        private IList<CsvChartSeries> _series = new List<CsvChartSeries>();
        private CsvAxisKind _axisKind = CsvAxisKind.Numeric;
        private DateTime _origin = DateTime.MinValue;
        private string _emptyMessage = "选择 CSV 并勾选列";

        public CsvLineChart()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        public void SetSeries(IList<CsvChartSeries> series, CsvAxisKind xKind, DateTime origin, string emptyMessage = null)
        {
            _series = series ?? new List<CsvChartSeries>();
            _axisKind = xKind;
            _origin = origin;
            _emptyMessage = string.IsNullOrEmpty(emptyMessage) ? "选择 CSV 并勾选列" : emptyMessage;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            const float margin = 10f;
            const float left = 58f;
            const float right = 16f;
            const float bottom = 30f;

            var valid = new List<CsvChartSeries>();
            foreach (var s in _series)
            {
                if (s != null && s.Points != null && s.Points.Count > 0) valid.Add(s);
            }

            // 图例布局（先算行数，再确定绘图区顶部）
            var legendItems = new List<LegendEntry>();
            float legendRows = 0f;
            using (var legendFont = Theme.Font(8.2f))
            {
                var areaWidth = Math.Max(80f, Width - margin * 2f);
                float x = margin, y = 8f;
                const int maxRows = 4;
                foreach (var s in valid)
                {
                    var last = s.Points[s.Points.Count - 1];
                    var text = s.Name + "  " + FormatValue(last.Y);
                    var w = 18f + g.MeasureString(text, legendFont).Width + 16f;
                    if (x > margin && x + w > margin + areaWidth)
                    {
                        if (legendRows >= maxRows - 1) break;
                        x = margin;
                        y += 18f;
                        legendRows += 1f;
                    }
                    legendItems.Add(new LegendEntry { Series = s, Text = text, X = x, Y = y });
                    x += w;
                }
                if (valid.Count > 0) legendRows += 1f;
            }

            float top = 12f + legendRows * 18f + (legendRows > 0 ? 6f : 0f);
            var plot = new RectangleF(left, top, Width - left - right, Height - top - bottom);
            if (plot.Width < 60f || plot.Height < 40f) return;

            using (var frame = new Pen(Theme.Border, 1f))
            {
                g.DrawRectangle(frame, plot.X, plot.Y, plot.Width, plot.Height);
            }

            if (valid.Count == 0)
            {
                using (var font = Theme.Font(9f))
                using (var brush = new SolidBrush(Theme.LightText))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(Localization.Tr(_emptyMessage), font, brush, plot, sf);
                }
                return;
            }

            double xMin = double.MaxValue, xMax = double.MinValue;
            double yMin = double.MaxValue, yMax = double.MinValue;
            foreach (var s in valid)
            {
                foreach (var p in s.Points)
                {
                    if (double.IsNaN(p.X) || double.IsNaN(p.Y) || double.IsInfinity(p.X) || double.IsInfinity(p.Y)) continue;
                    if (p.X < xMin) xMin = p.X;
                    if (p.X > xMax) xMax = p.X;
                    if (p.Y < yMin) yMin = p.Y;
                    if (p.Y > yMax) yMax = p.Y;
                }
            }
            if (xMin > xMax || yMin > yMax) { return; }

            if (Math.Abs(yMax - yMin) < 1e-9) { yMin -= 1; yMax += 1; }
            else { var yPad = (yMax - yMin) * 0.08; yMin -= yPad; yMax += yPad; }
            if (Math.Abs(xMax - xMin) < 1e-9) { xMin -= 0.5; xMax += 0.5; }
            var xSpan = xMax - xMin;
            var ySpan = yMax - yMin;

            // 网格
            using (var hGrid = new Pen(Color.FromArgb(228, 233, 238), 1f))
            using (var vGrid = new Pen(Color.FromArgb(238, 242, 245), 1f))
            {
                for (var i = 1; i < 4; i++)
                {
                    var y = plot.Top + plot.Height * i / 4f;
                    g.DrawLine(hGrid, plot.Left, y, plot.Right, y);
                }
                for (var i = 1; i < 4; i++)
                {
                    var x = plot.Left + plot.Width * i / 4f;
                    g.DrawLine(vGrid, x, plot.Top, x, plot.Bottom);
                }
            }

            // Y 轴刻度
            using (var yFont = Theme.Mono(8f))
            using (var yBrush = new SolidBrush(Theme.Muted))
            using (var rightAlign = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
            {
                for (var i = 0; i <= 4; i++)
                {
                    var value = yMax - ySpan * i / 4.0;
                    var y = plot.Top + plot.Height * i / 4f;
                    g.DrawString(FormatValue(value), yFont, yBrush, new RectangleF(0, y - 9, left - 6, 18), rightAlign);
                }
            }

            // X 轴刻度
            using (var xFont = Theme.Mono(8f))
            using (var xBrush = new SolidBrush(Theme.Muted))
            using (var leftAlign = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near })
            using (var centerAlign = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near })
            using (var rightAlign = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Near })
            {
                for (var i = 0; i <= 4; i++)
                {
                    var value = xMin + xSpan * i / 4.0;
                    var text = FormatXLabel(value, valid);
                    var x = plot.Left + plot.Width * i / 4f;
                    var sf = i == 0 ? leftAlign : (i == 4 ? rightAlign : centerAlign);
                    var rect = i == 0
                        ? new RectangleF(plot.Left, plot.Bottom + 5, 110, 18)
                        : (i == 4 ? new RectangleF(plot.Right - 110, plot.Bottom + 5, 110, 18) : new RectangleF(x - 55, plot.Bottom + 5, 110, 18));
                    g.DrawString(text, xFont, xBrush, rect, sf);
                }
            }

            // 曲线
            var oldClip = g.Clip;
            g.SetClip(plot);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var s in valid)
            {
                var pts = new List<PointF>(s.Points.Count);
                foreach (var p in s.Points)
                {
                    if (double.IsNaN(p.X) || double.IsNaN(p.Y) || double.IsInfinity(p.X) || double.IsInfinity(p.Y)) continue;
                    var px = plot.Left + (float)((p.X - xMin) / xSpan) * plot.Width;
                    var py = plot.Bottom - (float)((p.Y - yMin) / ySpan) * plot.Height;
                    pts.Add(new PointF(px, py));
                }
                if (pts.Count == 0) continue;
                using (var pen = new Pen(s.Color, 1.8f) { LineJoin = LineJoin.Round })
                {
                    if (pts.Count >= 2) g.DrawLines(pen, pts.ToArray());
                    else g.DrawLine(pen, pts[0].X, pts[0].Y, pts[0].X + 0.1f, pts[0].Y);
                }
                var last = pts[pts.Count - 1];
                using (var fill = new SolidBrush(s.Color))
                using (var outline = new Pen(Color.White, 1.4f))
                {
                    g.FillRectangle(fill, last.X - 3.5f, last.Y - 3.5f, 7f, 7f);
                    g.DrawRectangle(outline, last.X - 3.5f, last.Y - 3.5f, 7f, 7f);
                }
            }
            g.Clip = oldClip;

            // 图例
            using (var legendFont = Theme.Font(8.2f))
            using (var legendBrush = new SolidBrush(Theme.Text))
            {
                foreach (var item in legendItems)
                {
                    using (var pen = new Pen(item.Series.Color, 2f))
                    {
                        g.DrawLine(pen, item.X, item.Y + 8f, item.X + 14f, item.Y + 8f);
                    }
                    g.DrawString(item.Text, legendFont, legendBrush, item.X + 18f, item.Y);
                }
            }
        }

        private sealed class LegendEntry
        {
            public CsvChartSeries Series;
            public string Text;
            public float X;
            public float Y;
        }

        private string FormatXLabel(double value, IList<CsvChartSeries> series)
        {
            if (_axisKind == CsvAxisKind.Time)
            {
                try
                {
                    var t = _origin.AddSeconds(value);
                    var span = series.Max(s => s.Points[s.Points.Count - 1].X) - series.Min(s => s.Points[0].X);
                    if (span <= 86400) return t.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                    if (span <= 86400 * 3) return t.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
                    return t.ToString("MM-dd", CultureInfo.InvariantCulture);
                }
                catch { return value.ToString("0.#", CultureInfo.InvariantCulture); }
            }
            if (_axisKind == CsvAxisKind.Numeric)
            {
                return FormatValue(value);
            }
            // 分类轴：取最近数据点的 X 文本
            CsvSeriesPoint nearest = null;
            double best = double.MaxValue;
            foreach (var s in series)
            {
                foreach (var p in s.Points)
                {
                    var d = Math.Abs(p.X - value);
                    if (d < best) { best = d; nearest = p; }
                }
            }
            if (nearest == null) return value.ToString("0", CultureInfo.InvariantCulture);
            var label = nearest.Label ?? string.Empty;
            return label.Length > 16 ? label.Substring(0, 15) + "…" : label;
        }

        private static string FormatValue(double value)
        {
            var abs = Math.Abs(value);
            if (abs >= 1000) return value.ToString("0", CultureInfo.InvariantCulture);
            if (abs >= 100) return value.ToString("0.#", CultureInfo.InvariantCulture);
            if (abs >= 10) return value.ToString("0.0", CultureInfo.InvariantCulture);
            if (abs >= 1) return value.ToString("0.00", CultureInfo.InvariantCulture);
            if (abs == 0) return "0";
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}
