using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using XXT.Domain;
using XXT.Application;

namespace XXT.UI
{
    /// <summary>温度趋势图（工业记录仪风格：方格网、实线曲线、方形游标与数值标牌）。</summary>
    public class TrendChart : Control
    {
        private IList<TrendPoint> _points = new List<TrendPoint>();

        public TrendChart()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Accent = Theme.Primary;
        }

        public Color Accent { get; set; }

        public void SetData(IList<TrendPoint> points)
        {
            _points = points ?? new List<TrendPoint>();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            float left = 42f, right = 12f, top = 22f, bottom = 22f;
            var plot = new RectangleF(left, top, Width - left - right, Height - top - bottom);
            if (plot.Width < 40 || plot.Height < 30) return;

            // 绘图区边框
            using (var frame = new Pen(Theme.Border, 1f))
            {
                g.DrawRectangle(frame, plot.X, plot.Y, plot.Width, plot.Height);
            }

            if (_points == null || _points.Count < 2)
            {
                using (var font = Theme.Font(9f))
                using (var brush = new SolidBrush(Theme.LightText))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(Localization.T("等待温度采集...", "Waiting for temperature..."), font, brush, new RectangleF(0, 0, Width, Height), sf);
                }
                return;
            }

            double min = _points.Min(p => p.Temperature);
            double max = _points.Max(p => p.Temperature);
            if (max - min < 8)
            {
                var mid = (max + min) / 2.0;
                min = mid - 4;
                max = mid + 4;
            }
            else
            {
                var pad = (max - min) * 0.18;
                min -= pad;
                max += pad;
            }

            // 网格（横 3 格、纵 6 格）
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var gridPen = new Pen(Color.FromArgb(226, 232, 237), 1f))
            using (var vGridPen = new Pen(Color.FromArgb(236, 240, 244), 1f))
            {
                for (var i = 1; i < 3; i++)
                {
                    var y = plot.Top + plot.Height * i / 3f;
                    g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
                }
                for (var i = 1; i < 6; i++)
                {
                    var x = plot.Left + plot.Width * i / 6f;
                    g.DrawLine(vGridPen, x, plot.Top, x, plot.Bottom);
                }
            }

            // Y 轴刻度
            using (var labelFont = Theme.Mono(8f))
            using (var labelBrush = new SolidBrush(Theme.Muted))
            using (var rightAlign = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
            {
                for (var i = 0; i <= 3; i++)
                {
                    var y = plot.Top + plot.Height * i / 3f;
                    var value = max - (max - min) * i / 3.0;
                    g.DrawString(value.ToString("0"), labelFont, labelBrush, new RectangleF(0, y - 9, left - 6, 18), rightAlign);
                }
            }

            // X 轴文字
            using (var xFont = Theme.Font(8f))
            using (var xBrush = new SolidBrush(Theme.Muted))
            {
                g.DrawString(Localization.T("60 秒前", "60s ago"), xFont, xBrush, plot.Left, plot.Bottom + 5);
                var midText = Localization.T("30 秒前", "30s ago");
                var midWidth = g.MeasureString(midText, xFont).Width;
                g.DrawString(midText, xFont, xBrush, plot.Left + (plot.Width - midWidth) / 2f, plot.Bottom + 5);
                var nowText = Localization.T("现在", "Now"); var nowWidth = g.MeasureString(nowText, xFont).Width;
                g.DrawString(nowText, xFont, xBrush, plot.Right - nowWidth, plot.Bottom + 5);
            }

            var n = _points.Count;
            var pts = new PointF[n];
            for (var i = 0; i < n; i++)
            {
                var x = plot.Left + plot.Width * i / (n - 1f);
                var ratio = (float)((_points[i].Temperature - min) / (max - min));
                var y = plot.Bottom - plot.Height * ratio;
                pts[i] = new PointF(x, y);
            }

            // 面积填充（淡色）
            var polygon = new PointF[n + 2];
            Array.Copy(pts, polygon, n);
            polygon[n] = new PointF(pts[n - 1].X, plot.Bottom);
            polygon[n + 1] = new PointF(pts[0].X, plot.Bottom);
            using (var areaBrush = new LinearGradientBrush(new PointF(0, plot.Top), new PointF(0, plot.Bottom), Theme.Alpha(Accent, 46), Theme.Alpha(Accent, 4)))
            {
                g.FillPolygon(areaBrush, polygon);
            }

            // 曲线
            using (var linePen = new Pen(Accent, 2f) { LineJoin = LineJoin.Round })
            {
                g.DrawLines(linePen, pts);
            }

            // 游标（方形）与数值标牌
            var last = pts[n - 1];
            using (var cursor = new SolidBrush(Accent))
            using (var outline = new Pen(Color.White, 1.5f))
            {
                g.FillRectangle(cursor, last.X - 4, last.Y - 4, 8, 8);
                g.DrawRectangle(outline, last.X - 4, last.Y - 4, 8, 8);
            }

            var text = _points[n - 1].Temperature.ToString("0.0") + "℃";
            using (var font = Theme.Mono(8.5f, FontStyle.Bold))
            {
                var size = g.MeasureString(text, font);
                var bw = size.Width + 10;
                var bh = size.Height + 4;
                var bx = Math.Min(Math.Max(plot.Left, last.X - bw / 2f), plot.Right - bw);
                var by = Math.Max(plot.Top - bh - 4, last.Y - bh - 8);
                using (var bg = new SolidBrush(Theme.Chrome))
                {
                    g.FillRectangle(bg, bx, by, bw, bh);
                }
                using (var brush = new SolidBrush(Theme.ChromeText))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(text, font, brush, new RectangleF(bx, by, bw, bh), sf);
                }
            }
        }
    }
}
