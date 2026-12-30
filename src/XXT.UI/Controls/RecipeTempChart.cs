using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace XXT.UI
{
    /// <summary>配方步骤温度曲线数据项（已按循环展开；Cycle>0 表示属于第 Cycle 次循环）。</summary>
    public class RecipeChartStep
    {
        public int Seq { get; set; }
        public string Name { get; set; }
        public double Temp { get; set; }
        public int DurationSeconds { get; set; }
        public int Cycle { get; set; }
        public int LoopCount { get; set; }
        public bool InLoop { get { return LoopCount > 1; } }
    }

    /// <summary>配方编辑弹窗的步骤温度曲线：按展开后的步骤绘制阶梯折线，循环块用底色与「循环 n/N」标注，直观看出循环逻辑。</summary>
    public class RecipeTempChart : Control
    {
        private readonly List<RecipeChartStep> _steps = new List<RecipeChartStep>();

        public RecipeTempChart()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        public void SetSteps(IEnumerable<RecipeChartStep> steps)
        {
            _steps.Clear();
            if (steps != null) _steps.AddRange(steps);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.White);
            int w = Width, h = Height;
            if (w < 80 || h < 60) return;
            using (var border = new Pen(Theme.Border, 1f))
            {
                g.DrawRectangle(border, 0, 0, w - 1, h - 1);
            }
            if (_steps.Count == 0)
            {
                using (var font = Theme.Font(9.5f))
                using (var brush = new SolidBrush(Theme.LightText))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString("添加步骤后自动生成温度曲线", font, brush, new RectangleF(0, 0, w, h), sf);
                }
                return;
            }

            const float left = 52f;
            const float right = 16f;
            const float top = 24f;
            const float bottom = 34f;
            var plot = new RectangleF(left, top, Math.Max(20f, w - left - right), Math.Max(20f, h - top - bottom));

            var minTemp = _steps.Min(s => s.Temp);
            var maxTemp = _steps.Max(s => s.Temp);
            if (maxTemp - minTemp < 10) { var mid = (maxTemp + minTemp) / 2.0; minTemp = mid - 5; maxTemp = mid + 5; }
            var pad = Math.Max(2.0, (maxTemp - minTemp) * 0.15);
            minTemp = Math.Floor((minTemp - pad) / 5.0) * 5.0;
            maxTemp = Math.Ceiling((maxTemp + pad) / 5.0) * 5.0;
            if (maxTemp <= minTemp) maxTemp = minTemp + 10;
            Func<double, float> mapY = t => (float)(plot.Bottom - (t - minTemp) / (maxTemp - minTemp) * plot.Height);

            var n = _steps.Count;
            var xStep = plot.Width / n;

            // 循环块底色（每个循环周期一个区间，交替深浅）
            var i0 = 0;
            while (i0 < n)
            {
                if (!_steps[i0].InLoop) { i0++; continue; }
                var cycle = _steps[i0].Cycle;
                var loopCount = _steps[i0].LoopCount;
                var j = i0;
                while (j + 1 < n && _steps[j + 1].InLoop && _steps[j + 1].Cycle == cycle && _steps[j + 1].LoopCount == loopCount) j++;
                var x0 = plot.Left + i0 * xStep;
                var x1 = plot.Left + (j + 1) * xStep;
                using (var band = new SolidBrush(cycle % 2 == 1 ? Color.FromArgb(22, 217, 119, 6) : Color.FromArgb(12, 217, 119, 6)))
                {
                    g.FillRectangle(band, x0, plot.Top, x1 - x0, plot.Height);
                }
                if (x1 - x0 >= 34f)
                {
                    using (var cf = Theme.Font(7.8f, FontStyle.Bold))
                    using (var cb = new SolidBrush(Color.FromArgb(168, 90, 4)))
                    using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    {
                        g.DrawString("循环 " + cycle + "/" + loopCount, cf, cb, new RectangleF(x0, 2, x1 - x0, 16), center);
                    }
                }
                i0 = j + 1;
            }

            // 横向网格与 Y 轴刻度（4~6 条）
            var range = maxTemp - minTemp;
            var tickStep = range <= 20 ? 5.0 : (range <= 50 ? 10.0 : (range <= 100 ? 20.0 : 50.0));
            using (var gridPen = new Pen(Color.FromArgb(224, 229, 234), 1f))
            using (var axisPen = new Pen(Theme.BorderStrong, 1f))
            using (var yFont = Theme.Mono(8.2f))
            using (var yBrush = new SolidBrush(Color.FromArgb(82, 96, 110)))
            using (var rightFmt = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            {
                for (var t = Math.Ceiling(minTemp / tickStep) * tickStep; t <= maxTemp + 0.001; t += tickStep)
                {
                    var y = mapY(t);
                    g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
                    g.DrawString(t.ToString("0", CultureInfo.InvariantCulture) + "℃", yFont, yBrush, new RectangleF(2, y - 9, left - 8, 18), rightFmt);
                }
                g.DrawLine(axisPen, plot.Left, plot.Top, plot.Left, plot.Bottom);
                g.DrawLine(axisPen, plot.Left, plot.Bottom, plot.Right, plot.Bottom);
            }

            // 阶梯折线：每步温度保持一段，步间垂直过渡
            using (var normalPen = new Pen(Color.FromArgb(21, 101, 192), 2.6f))
            using (var loopPen = new Pen(Color.FromArgb(217, 119, 6), 2.6f))
            using (var transPen = new Pen(Color.FromArgb(150, 170, 190), 1.2f) { DashStyle = DashStyle.Dash })
            using (var normalBrush = new SolidBrush(Color.FromArgb(21, 101, 192)))
            using (var loopBrush = new SolidBrush(Color.FromArgb(217, 119, 6)))
            using (var valFont = Theme.Mono(8.4f, FontStyle.Bold))
            using (var xFont = Theme.Font(8.0f))
            using (var xBrush = new SolidBrush(Color.FromArgb(62, 76, 90)))
            using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            using (var ellipsis = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                float prevY = 0;
                for (var i = 0; i < n; i++)
                {
                    var s = _steps[i];
                    var x0 = plot.Left + i * xStep;
                    var x1 = x0 + xStep;
                    var y = mapY(s.Temp);
                    if (i > 0) g.DrawLine(transPen, x0, prevY, x0, y);
                    var pen = s.InLoop ? loopPen : normalPen;
                    g.DrawLine(pen, x0, y, x1, y);
                    var dot = s.InLoop ? loopBrush : normalBrush;
                    g.FillEllipse(dot, x0 + xStep / 2f - 3f, y - 3f, 6f, 6f);
                    if (xStep >= 34f && n <= 24)
                    {
                        var label = s.Temp.ToString("0.#", CultureInfo.InvariantCulture) + "℃";
                        g.DrawString(label, valFont, dot, new RectangleF(x0, y - 17, xStep, 14), center);
                    }
                    prevY = y;
                }
                // X 轴步骤标签（步骤较多时自动跳过，避免重叠）
                if (xStep >= 42f)
                {
                    var labelEvery = xStep >= 78f ? 1 : 2;
                    for (var i = 0; i < n; i++)
                    {
                        if (labelEvery > 1 && i % labelEvery != 0) continue;
                        var s = _steps[i];
                        var text = s.Seq + " " + (s.Name ?? string.Empty);
                        var x0 = plot.Left + i * xStep;
                        g.DrawString(text, xFont, xBrush, new RectangleF(x0, plot.Bottom + 4, xStep, 16), ellipsis);
                        if (s.InLoop && xStep >= 78f && s.Cycle > 0)
                        {
                            using (var subBrush = new SolidBrush(Color.FromArgb(168, 90, 4)))
                            {
                                g.DrawString("第" + s.Cycle + "次", xFont, subBrush, new RectangleF(x0, plot.Bottom + 18, xStep, 14), center);
                            }
                        }
                    }
                }
            }

            // 右上角图例
            using (var lf = Theme.Font(8.0f))
            using (var lb = new SolidBrush(Color.FromArgb(82, 96, 110)))
            using (var legendFmt = new StringFormat { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.DrawString("蓝：普通步骤   橙：循环步骤（展开 " + n + " 步）", lf, lb, new RectangleF(w - 360, 4, 348, 16), legendFmt);
            }
        }
    }
}
