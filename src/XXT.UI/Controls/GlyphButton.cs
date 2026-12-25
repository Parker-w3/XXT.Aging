using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace XXT.UI
{
    /// <summary>浅色背景上的扁平图标按钮（分页上一页/下一页等）。</summary>
    public class GlyphButton : Control
    {
        private bool _hover;
        private bool _pressed;

        public GlyphButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
            Glyph = "\uE76B";
            GlyphColor = Theme.Muted;
            Cursor = Cursors.Hand;
            Size = new Size(28, 28);
        }

        public string Glyph { get; set; }
        public Color GlyphColor { get; set; }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            g.Clear(BackColor);
            if (Enabled)
            {
                if (_pressed) using (var b = new SolidBrush(Theme.SelectedBg)) g.FillRectangle(b, ClientRectangle);
                else if (_hover) using (var b = new SolidBrush(Theme.HoverBg)) g.FillRectangle(b, ClientRectangle);
            }
            var color = !Enabled ? Color.FromArgb(190, 198, 206) : (_hover ? Theme.Primary : GlyphColor);
            Theme.DrawGlyph(g, Glyph, 9f, color, new RectangleF(0, 0, Width, Height), StringAlignment.Center, StringAlignment.Center);
        }
    }
}
