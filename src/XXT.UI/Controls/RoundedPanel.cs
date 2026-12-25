using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace XXT.UI
{
    /// <summary>工业风方角面板容器（白底 + 1px 实线边框，可选顶部强调条）。</summary>
    public class RoundedPanel : Panel
    {
        public RoundedPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
            Radius = 0;
            FillColor = Theme.Card;
            BorderColor = Theme.BorderStrong;
            Accent = Color.Empty;
            AccentHeight = 3;
        }

        public int Radius { get; set; }
        public Color FillColor { get; set; }
        public Color BorderColor { get; set; }
        /// <summary>顶部强调条颜色（Color.Empty 表示不绘制）。</summary>
        public Color Accent { get; set; }
        public int AccentHeight { get; set; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            if (rect.Width <= 2 || rect.Height <= 2) return;
            Theme.DrawRound(g, rect, Radius, FillColor, BorderColor, 1f);
            if (Accent != Color.Empty && AccentHeight > 0)
            {
                using (var brush = new SolidBrush(Accent))
                {
                    g.FillRectangle(brush, 1, 1, Width - 3, AccentHeight);
                }
            }
        }
    }
}
