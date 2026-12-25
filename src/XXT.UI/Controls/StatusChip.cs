using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace XXT.UI
{
    /// <summary>状态标签（方形指示块 + 文本，工业 HMI 风格）。</summary>
    public class StatusChip : Control
    {
        private string _text = string.Empty;
        private Color _dotColor = Theme.Success;

        public StatusChip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Chrome;
            Size = new Size(122, 24);
        }

        public new string Text
        {
            get { return _text; }
            set { _text = value ?? string.Empty; Invalidate(); }
        }

        public Color DotColor
        {
            get { return _dotColor; }
            set { _dotColor = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var fill = new SolidBrush(Theme.Alpha(_dotColor, 46)))
            {
                g.FillRectangle(fill, rect);
            }
            using (var pen = new Pen(Theme.Alpha(_dotColor, 190), 1f))
            {
                g.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
            }
            using (var dot = new SolidBrush(_dotColor))
            {
                g.FillRectangle(dot, 8, Height / 2f - 3, 6, 6);
            }
            using (var font = Theme.Font(8.4f, FontStyle.Bold))
            using (var brush = new SolidBrush(Color.FromArgb(232, 238, 243)))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                g.DrawString(_text, font, brush, new RectangleF(20, 0, Width - 26, Height), sf);
            }
        }
    }
}
