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

        private string _title = string.Empty;
        private string _value = "0";
        private string _unit = string.Empty;
        private string _subtitle = string.Empty;
        private Color _accent = Theme.Primary;
        private string _glyph = "\uE80F";

        public string Title
        {
            get { return _title; }
            set { if (_title != (value ?? string.Empty)) { _title = value ?? string.Empty; Invalidate(); } }
        }

        public string Value
        {
            get { return _value; }
            set { if (_value != (value ?? string.Empty)) { _value = value ?? string.Empty; Invalidate(); } }
        }

        public string Unit
        {
            get { return _unit; }
            set { if (_unit != (value ?? string.Empty)) { _unit = value ?? string.Empty; Invalidate(); } }
        }

        public string Subtitle
        {
            get { return _subtitle; }
            set { if (_subtitle != (value ?? string.Empty)) { _subtitle = value ?? string.Empty; Invalidate(); } }
        }

        public Color Accent
        {
            get { return _accent; }
            set { if (_accent != value) { _accent = value; Invalidate(); } }
        }

        public string Glyph
        {
            get { return _glyph; }
            set { if (_glyph != (value ?? string.Empty)) { _glyph = value ?? string.Empty; Invalidate(); } }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int w = Width, h = Height;
            if (w < 20 || h < 20) return;

            Theme.DrawCard(g, new Rectangle(0, 0, w, h), Accent);

            // 左侧色条（加粗，远距离辨识）
            using (var strip = new SolidBrush(Accent))
            {
                g.FillRectangle(strip, 1, 1, 5, h - 3);
            }

            // 标题（加粗）
            using (var titleFont = Theme.Font(9.6f, FontStyle.Bold))
            using (var titleBrush = new SolidBrush(Color.FromArgb(62, 76, 90)))
            {
                g.DrawString(Title, titleFont, titleBrush, 17, 7);
            }

            // 右上角图标（方框 + 字形）
            var iconBox = new RectangleF(w - 42, 8, 28, 28);
            using (var pen = new Pen(Theme.Alpha(Accent, 190), 1.5f))
            {
                g.DrawRectangle(pen, iconBox.X, iconBox.Y, iconBox.Width, iconBox.Height);
            }
            Theme.DrawGlyph(g, Glyph, 11.5f, Accent, iconBox, StringAlignment.Center, StringAlignment.Center);

            // 大数字（等宽加粗 + 强调色，更醒目）；没有副标题时垂直居中，避免卡片下方留空失衡
            var hasSubtitle = !string.IsNullOrEmpty(Subtitle);
            var valueY = hasSubtitle ? 28 : 34;
            float valueWidth;
            using (var valueFont = Theme.Mono(22f, FontStyle.Bold))
            using (var valueBrush = new SolidBrush(Accent))
            {
                g.DrawString(Value, valueFont, valueBrush, 15, valueY);
                valueWidth = g.MeasureString(Value, valueFont).Width;
            }
            if (!string.IsNullOrEmpty(Unit))
            {
                using (var unitFont = Theme.Font(10.2f, FontStyle.Bold))
                using (var unitBrush = new SolidBrush(Color.FromArgb(62, 76, 90)))
                {
                    g.DrawString(Unit, unitFont, unitBrush, 17 + valueWidth, valueY + 20);
                }
            }

            if (!string.IsNullOrEmpty(Subtitle))
            {
                using (var subFont = Theme.Font(9.0f, FontStyle.Bold))
                using (var subBrush = new SolidBrush(Color.FromArgb(70, 84, 98)))
                using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.DrawString(Subtitle, subFont, subBrush, new RectangleF(17, h - 23, w - 26, 18), trim);
                }
            }
        }
    }
}
