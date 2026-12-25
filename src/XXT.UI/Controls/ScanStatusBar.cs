using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace XXT.UI
{
        public class ScanStatusBar : Control
        {
            private string _title = string.Empty;
            private string _detail = string.Empty;
            private int _tone;

            public ScanStatusBar()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Color.White;
            }

            public void SetStatus(string title, string detail, int tone)
            {
                _title = title ?? string.Empty;
                _detail = detail ?? string.Empty;
                _tone = tone;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.None;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.Clear(Color.White);
                var accent = _tone == 2 ? Theme.Danger : (_tone == 1 ? Theme.Success : Theme.Primary);
                var rect = new Rectangle(0, 0, Width - 1, Height - 1);
                using (var fill = new SolidBrush(Theme.Alpha(accent, 14))) g.FillRectangle(fill, rect);
                using (var bar = new SolidBrush(accent)) g.FillRectangle(bar, 0, 0, 4, Height);
                using (var pen = new Pen(Theme.Alpha(accent, 110), 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                using (var titleFont = Theme.Font(10.2f, FontStyle.Bold))
                using (var titleBrush = new SolidBrush(accent))
                using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.DrawString(_title, titleFont, titleBrush, new RectangleF(16, 7, Width - 28, 20), trim);
                }
                using (var detailFont = Theme.Font(8.7f))
                using (var detailBrush = new SolidBrush(Theme.Text))
                using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.DrawString(_detail, detailFont, detailBrush, new RectangleF(16, 29, Width - 28, 19), trim);
                }
            }
        }
}
