using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace XXT.UI
{
    public enum ChromeButtonKind
    {
        Minimize,
        Maximize,
        Close
    }

    /// <summary>无边框窗体的最小化/最大化/关闭按钮（深色标题栏）。</summary>
    public class ChromeButton : Control
    {
        private bool _hover;

        public ChromeButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(44, 34);
            BackColor = Theme.Chrome;
            Cursor = Cursors.Hand;
        }

        public ChromeButtonKind Kind { get; set; }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            Color back;
            if (!_hover) back = BackColor;
            else if (Kind == ChromeButtonKind.Close) back = Theme.Danger;
            else back = Color.FromArgb(74, 88, 98);

            using (var brush = new SolidBrush(back))
            {
                g.FillRectangle(brush, ClientRectangle);
            }

            string glyph;
            switch (Kind)
            {
                case ChromeButtonKind.Minimize: glyph = "\uE921"; break;
                case ChromeButtonKind.Maximize: glyph = "\uE922"; break;
                default: glyph = "\uE8BB"; break;
            }
            Theme.DrawGlyph(g, glyph, 8f, Theme.ChromeText, new RectangleF(0, 0, Width, Height), StringAlignment.Center, StringAlignment.Center);
        }
    }
}
