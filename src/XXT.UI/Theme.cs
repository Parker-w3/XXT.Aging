using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace XXT.UI
{
    /// <summary>全局配色、字体与绘图基础工具（工业 HMI 风格：钢灰底色、方角面板、等宽数字）。</summary>
    public static class Theme
    {
        // ---- 基础色板：钢灰 + 石墨 + 工控蓝/绿/琥珀/红 ----
        public static readonly Color Bg = Color.FromArgb(228, 232, 236);
        public static readonly Color Card = Color.White;
        public static readonly Color CardAlt = Color.FromArgb(244, 246, 248);
        public static readonly Color Chrome = Color.FromArgb(43, 52, 59);
        public static readonly Color ChromeDark = Color.FromArgb(30, 37, 43);
        public static readonly Color ChromeText = Color.FromArgb(240, 243, 245);
        public static readonly Color ChromeMuted = Color.FromArgb(154, 166, 178);
        public static readonly Color MenuBg = Color.FromArgb(247, 248, 249);
        public static readonly Color HoverBg = Color.FromArgb(232, 237, 241);
        public static readonly Color Primary = Color.FromArgb(30, 90, 134);
        public static readonly Color PrimaryDark = Color.FromArgb(22, 71, 99);
        public static readonly Color Cyan = Color.FromArgb(35, 125, 146);
        public static readonly Color Success = Color.FromArgb(46, 125, 50);
        public static readonly Color Warning = Color.FromArgb(178, 106, 0);
        public static readonly Color Danger = Color.FromArgb(179, 38, 30);
        public static readonly Color Purple = Color.FromArgb(92, 94, 138);
        public static readonly Color Text = Color.FromArgb(31, 41, 51);
        public static readonly Color Muted = Color.FromArgb(90, 102, 114);
        public static readonly Color LightText = Color.FromArgb(133, 147, 160);
        public static readonly Color Border = Color.FromArgb(194, 202, 210);
        public static readonly Color BorderStrong = Color.FromArgb(157, 168, 179);
        public static readonly Color Divider = Color.FromArgb(215, 221, 227);
        public static readonly Color RowAlt = Color.FromArgb(244, 246, 248);
        public static readonly Color SelectedBg = Color.FromArgb(216, 229, 240);
        // 兼容旧命名（侧栏已移除，保留避免外部引用失效）
        public static readonly Color SidebarTop = Chrome;
        public static readonly Color SidebarBottom = ChromeDark;

        public const string FontFamily = "Microsoft YaHei UI";
        public const string MonoFamily = "Consolas";
        public const string IconFont = "Segoe MDL2 Assets";

        public static Font Font(float size, FontStyle style = FontStyle.Regular)
        {
            return new Font(FontFamily, size, style);
        }

        /// <summary>等宽字体（用于温度、时间、条码、计数等数值显示）。</summary>
        public static Font Mono(float size, FontStyle style = FontStyle.Regular)
        {
            return new Font(MonoFamily, size, style);
        }

        public static Font IconFontInstance(float size)
        {
            return new Font(IconFont, size, FontStyle.Regular);
        }

        public static Color Blend(Color from, Color to, double amount)
        {
            amount = Math.Max(0, Math.Min(1, amount));
            return Color.FromArgb(
                (int)(from.A + (to.A - from.A) * amount),
                (int)(from.R + (to.R - from.R) * amount),
                (int)(from.G + (to.G - from.G) * amount),
                (int)(from.B + (to.B - from.B) * amount));
        }

        public static Color Alpha(Color color, int alpha)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), color);
        }

        public static Color Darken(Color color, double amount)
        {
            return Blend(color, Color.Black, amount);
        }

        public static Color Lighten(Color color, double amount)
        {
            return Blend(color, Color.White, amount);
        }

        public static GraphicsPath RoundPath(RectangleF rect, float radius)
        {
            var path = new GraphicsPath();
            var r = Math.Max(0.01f, Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2f));
            if (r <= 0.5f)
            {
                path.AddRectangle(rect);
                return path;
            }
            var d = r * 2;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRound(Graphics g, RectangleF rect, float radius, Color color)
        {
            if (radius <= 0.5f)
            {
                using (var brush = new SolidBrush(color))
                {
                    g.FillRectangle(brush, rect);
                }
                return;
            }
            using (var path = RoundPath(rect, radius))
            using (var brush = new SolidBrush(color))
            {
                g.FillPath(brush, path);
            }
        }

        public static void DrawRound(Graphics g, RectangleF rect, float radius, Color fill, Color border, float borderWidth = 1f)
        {
            if (radius <= 0.5f)
            {
                using (var brush = new SolidBrush(fill))
                {
                    g.FillRectangle(brush, rect);
                }
                if (border.A > 0)
                {
                    using (var pen = new Pen(border, borderWidth))
                    {
                        g.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
                    }
                }
                return;
            }
            using (var path = RoundPath(rect, radius))
            using (var brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
                if (border.A > 0)
                {
                    using (var pen = new Pen(border, borderWidth))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }
        }

        /// <summary>工业面板：白底、1px 实线边框、方角（悬停时边框变为强调色）。</summary>
        public static void DrawCard(Graphics g, Rectangle bounds, Color accent, bool hover = false)
        {
            var rect = new Rectangle(bounds.X, bounds.Y, Math.Max(1, bounds.Width - 1), Math.Max(1, bounds.Height - 1));
            using (var brush = new SolidBrush(hover ? Color.FromArgb(250, 252, 253) : Card))
            {
                g.FillRectangle(brush, rect);
            }
            using (var pen = new Pen(hover ? accent : BorderStrong, hover ? 1.5f : 1f))
            {
                g.DrawRectangle(pen, rect);
            }
        }

        public static void DrawGlyph(Graphics g, string glyph, float size, Color color, RectangleF bounds, StringAlignment h = StringAlignment.Near, StringAlignment v = StringAlignment.Center)
        {
            if (string.IsNullOrEmpty(glyph)) return;
            using (var font = IconFontInstance(size))
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat { Alignment = h, LineAlignment = v, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.DrawString(glyph, font, brush, bounds, format);
            }
        }

        public static string StateColorHex(Domain.ChannelState state)
        {
            switch (state)
            {
                case Domain.ChannelState.Running: return "#1565C0";
                case Domain.ChannelState.Pass: return "#1B7F3B";
                case Domain.ChannelState.Fail: return "#C62828";
                case Domain.ChannelState.Fault: return "#9A3412";
                case Domain.ChannelState.Ready: return "#00798C";
                case Domain.ChannelState.Paused: return "#D97706";
                case Domain.ChannelState.NoProduct: return "#9C6B00";
                case Domain.ChannelState.Disabled: return "#5F7183";
                default: return "#8593A0";
            }
        }

        public static Color StateColor(Domain.ChannelState state)
        {
            switch (state)
            {
                case Domain.ChannelState.Running: return Color.FromArgb(21, 101, 192);
                case Domain.ChannelState.Pass: return Color.FromArgb(27, 127, 59);
                case Domain.ChannelState.Fail: return Color.FromArgb(198, 40, 40);
                case Domain.ChannelState.Fault: return Color.FromArgb(154, 52, 18);
                case Domain.ChannelState.Ready: return Color.FromArgb(0, 121, 140);
                case Domain.ChannelState.Paused: return Color.FromArgb(217, 119, 6);
                case Domain.ChannelState.NoProduct: return Color.FromArgb(156, 107, 0);
                case Domain.ChannelState.Disabled: return Color.FromArgb(95, 113, 131);
                default: return LightText;
            }
        }
    }
}
