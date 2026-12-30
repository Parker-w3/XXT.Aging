using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using XXT.Application;

namespace XXT.UI
{
    /// <summary>运行日志列表：按日志类别着色（报警红 / 警告橙 / 成功绿 / 信息蓝灰），最新日志在最上方。</summary>
    public class RunLogFeed : Control
    {
        private readonly List<RunLogItem> _items = new List<RunLogItem>();

        public RunLogFeed()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            MaxItems = 12;
        }

        public int MaxItems { get; set; }

        public void SetItems(IEnumerable<RunLogItem> items)
        {
            _items.Clear();
            if (items != null) _items.AddRange(items.Where(i => i != null).Take(MaxItems));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            if (_items.Count == 0)
            {
                using (var font = Theme.Font(9.2f))
                using (var brush = new SolidBrush(Theme.LightText))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString("暂无运行日志", font, brush, new RectangleF(0, 0, Width, Height), sf);
                }
                return;
            }

            var rowHeight = Math.Min(46, Math.Max(34, Height / Math.Max(1, _items.Count)));
            using (var msgFont = Theme.Font(9.2f))
            using (var msgBold = Theme.Font(9.2f, FontStyle.Bold))
            using (var metaFont = Theme.Font(8.0f, FontStyle.Bold))
            using (var timeFont = Theme.Mono(8.0f))
            using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var rightAlign = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            using (var sepPen = new Pen(Theme.Divider, 1f))
            {
                for (var i = 0; i < _items.Count; i++)
                {
                    var item = _items[i];
                    var y = i * rowHeight;
                    if (y + rowHeight > Height + 2 && i > 0) break;

                    Color strip;
                    Color msgColor;
                    switch ((item.Kind ?? "INFO").ToUpperInvariant())
                    {
                        case "ALARM": strip = Color.FromArgb(198, 40, 40); msgColor = Color.FromArgb(198, 40, 40); break;
                        case "WARN": strip = Color.FromArgb(217, 119, 6); msgColor = Color.FromArgb(160, 86, 0); break;
                        case "OK": strip = Color.FromArgb(27, 127, 59); msgColor = Color.FromArgb(24, 112, 52); break;
                        default: strip = Color.FromArgb(21, 101, 192); msgColor = Theme.Text; break;
                    }
                    var bold = item.Kind == "ALARM" || item.Kind == "WARN";

                    using (var stripBrush = new SolidBrush(strip))
                    {
                        g.FillRectangle(stripBrush, 2, y + 6, 4, rowHeight - 12);
                    }
                    using (var msgBrush = new SolidBrush(msgColor))
                    {
                        g.DrawString(item.Message ?? string.Empty, bold ? msgBold : msgFont, msgBrush, new RectangleF(14, y + 4, Width - 22, 19), trim);
                    }
                    using (var metaBrush = new SolidBrush(strip))
                    {
                        g.DrawString(item.Tag ?? string.Empty, metaFont, metaBrush, new RectangleF(14, y + 23, 52, 16), trim);
                    }
                    using (var timeBrush = new SolidBrush(Color.FromArgb(104, 118, 132)))
                    {
                        g.DrawString(item.TimeText ?? string.Empty, timeFont, timeBrush, new RectangleF(Width - 82, y + 23, 72, 16), rightAlign);
                    }

                    if (i < _items.Count - 1)
                    {
                        g.DrawLine(sepPen, 2, y + rowHeight - 1, Width - 4, y + rowHeight - 1);
                    }
                }
            }
        }
    }
}
