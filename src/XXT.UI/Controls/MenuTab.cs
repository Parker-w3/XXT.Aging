using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace XXT.UI
{
    /// <summary>顶部菜单栏页面标签（扁平工业风：选中时底部 2px 高亮条 + 深色加粗文本）。</summary>
    public class MenuTab : Control
    {
        private bool _active;
        private bool _hover;

        public MenuTab()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.MenuBg;
            Font = Theme.Font(9.5f);
            Cursor = Cursors.Hand;
            Size = new Size(104, 36);
        }

        public string Key { get; set; }

        public bool Active
        {
            get { return _active; }
            set
            {
                if (_active == value) return;
                _active = value;
                Invalidate();
            }
        }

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
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            if (_active)
            {
                using (var brush = new SolidBrush(Color.White))
                {
                    g.FillRectangle(brush, 0, 0, Width, Height);
                }
                using (var bar = new SolidBrush(Theme.Primary))
                {
                    g.FillRectangle(bar, 0, Height - 2, Width, 2);
                }
            }
            else if (_hover)
            {
                using (var brush = new SolidBrush(Theme.HoverBg))
                {
                    g.FillRectangle(brush, 0, 0, Width, Height);
                }
            }

            using (var font = Theme.Font(9.5f, _active ? FontStyle.Bold : FontStyle.Regular))
            using (var brush = new SolidBrush(_active ? Theme.Primary : Theme.Text))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.DrawString(Text, font, brush, ClientRectangle, sf);
            }
        }
    }
}
