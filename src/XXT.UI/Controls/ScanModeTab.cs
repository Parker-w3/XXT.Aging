using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace XXT.UI
{
        public class ScanModeTab : Control
        {
            private bool _active;
            private bool _hover;

            public ScanModeTab()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Color.White;
                Cursor = Cursors.Hand;
                Title = string.Empty;
            }

            public string Title { get; set; }

            public bool Active
            {
                get { return _active; }
                set { if (_active != value) { _active = value; Invalidate(); } }
            }

            protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.None;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                var back = _active ? Theme.SelectedBg : (_hover ? Theme.HoverBg : Color.White);
                using (var b = new SolidBrush(back)) g.FillRectangle(b, ClientRectangle);
                using (var pen = new Pen(_active ? Theme.Primary : Theme.Border, 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                if (_active)
                {
                    using (var bar = new SolidBrush(Theme.Primary)) g.FillRectangle(bar, 0, Height - 3, Width, 3);
                }
                using (var font = Theme.Font(9.6f, _active ? FontStyle.Bold : FontStyle.Regular))
                using (var brush = new SolidBrush(_active ? Theme.Primary : Theme.Text))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.DrawString(Title, font, brush, ClientRectangle, sf);
                }
            }
        }
}
