using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace XXT.UI
{
    /// <summary>顶部统计卡片（工业仪表风格：左侧色条 + 等宽大数字 + 说明）。</summary>
    public class StatCard : Control
    {
        public StatCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            Title = string.Empty;
            Value = "0";
            Unit = string.Empty;
            Subtitle = string.Empty;
            Accent = Theme.Primary;
            Glyph = "\uE80F";
        }

        public string Title { get; set; }
        public string Value { get; set; }
        public string Unit { get; set; }
        public string Subtitle { get; set; }
        public Color Accent { get; set; }
        public string Glyph { get; set; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int w = Width, h = Height;
            if (w < 20 || h < 20) return;

            Theme.DrawCard(g, new Rectangle(0, 0, w, h), Accent);

            // 左侧色条
            using (var strip = new SolidBrush(Accent))
            {
                g.FillRectangle(strip, 1, 1, 4, h - 3);
            }

            // 标题
            using (var titleFont = Theme.Font(8.8f))
            using (var titleBrush = new SolidBrush(Theme.Muted))
            {
                g.DrawString(Title, titleFont, titleBrush, 16, 10);
            }

            // 右上角图标（方框 + 字形）
            var iconBox = new RectangleF(w - 40, 10, 26, 26);
            using (var pen = new Pen(Theme.Alpha(Accent, 150), 1f))
            {
                g.DrawRectangle(pen, iconBox.X, iconBox.Y, iconBox.Width, iconBox.Height);
            }
            Theme.DrawGlyph(g, Glyph, 10.5f, Accent, iconBox, StringAlignment.Center, StringAlignment.Center);

            // 大数字（等宽）
            float valueWidth;
            using (var valueFont = Theme.Mono(19f, FontStyle.Bold))
            using (var valueBrush = new SolidBrush(Theme.Text))
            {
                g.DrawString(Value, valueFont, valueBrush, 15, 32);
                valueWidth = g.MeasureString(Value, valueFont).Width;
            }
            if (!string.IsNullOrEmpty(Unit))
            {
                using (var unitFont = Theme.Font(9.2f))
                using (var unitBrush = new SolidBrush(Theme.Muted))
                {
                    g.DrawString(Unit, unitFont, unitBrush, 16 + valueWidth, 50);
                }
            }

            if (!string.IsNullOrEmpty(Subtitle))
            {
                using (var subFont = Theme.Font(8f))
                using (var subBrush = new SolidBrush(Theme.Muted))
                using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.DrawString(Subtitle, subFont, subBrush, new RectangleF(16, h - 24, w - 24, 16), trim);
                }
            }
        }
    }
}
