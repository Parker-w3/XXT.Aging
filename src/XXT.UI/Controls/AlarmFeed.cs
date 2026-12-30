using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using XXT.Domain;

namespace XXT.UI
{
    /// <summary>实时报警列表（工业清单风格：左侧级别色条 + 文本 + 等宽时间）。</summary>
    public class AlarmFeed : Control
    {
        private readonly List<AlarmRecord> _items = new List<AlarmRecord>();

        public AlarmFeed()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            MaxItems = 6;
        }

        public int MaxItems { get; set; }

        public void SetItems(IEnumerable<AlarmRecord> items)
        {
            _items.Clear();
            if (items != null) _items.AddRange(items.Where(i => i != null).Take(MaxItems));
            Invalidate();
        }

        public void Prepend(AlarmRecord record)
        {
            if (record == null) return;
            _items.Insert(0, record);
            while (_items.Count > MaxItems) _items.RemoveAt(_items.Count - 1);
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
                using (var font = Theme.Font(9f))
                using (var brush = new SolidBrush(Theme.LightText))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(Localization.T("暂无报警记录", "No alarms"), font, brush, new RectangleF(0, 0, Width, Height), sf);
                }
                return;
            }

            var rowHeight = Math.Min(56, Math.Max(42, Height / Math.Max(1, _items.Count)));
            using (var msgFont = Theme.Font(9f))
            using (var metaFont = Theme.Font(8f))
            using (var timeFont = Theme.Mono(8f))
            using (var msgBrush = new SolidBrush(Theme.Text))
            using (var metaBrush = new SolidBrush(Theme.Muted))
            using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var rightAlign = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            using (var sepPen = new Pen(Theme.Divider, 1f))
            {
                for (var i = 0; i < _items.Count; i++)
                {
                    var item = _items[i];
                    var y = i * rowHeight;
                    if (y + rowHeight > Height + 2 && i > 0) break;

                    Color color;
                    switch (item.Level)
                    {
                        case AlarmLevel.Error: color = Theme.Danger; break;
                        case AlarmLevel.Warning: color = Theme.Warning; break;
                        default: color = Theme.Primary; break;
                    }

                    using (var strip = new SolidBrush(color))
                    {
                        g.FillRectangle(strip, 2, y + 8, 3, rowHeight - 16);
                    }

                    g.DrawString(Localization.Tr(item.Message ?? string.Empty), msgFont, msgBrush, new RectangleF(12, y + 5, Width - 20, 18), trim);
                    var meta = DisplayNames.Of(item.Level) + " · " + item.Source;
                    g.DrawString(meta, metaFont, metaBrush, new RectangleF(12, y + 24, Width - 96, 16), trim);
                    g.DrawString(item.Time.ToString("HH:mm:ss"), timeFont, metaBrush, new RectangleF(Width - 82, y + 24, 72, 16), rightAlign);

                    if (i < _items.Count - 1)
                    {
                        g.DrawLine(sepPen, 2, y + rowHeight - 1, Width - 4, y + rowHeight - 1);
                    }
                }
            }
        }
    }
}
