using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using XXT.Domain;

namespace XXT.UI
{
    /// <summary>登录页左侧品牌区：石墨底色 + 细网格，只保留品牌标识、系统名称与版本号。</summary>
    public class BrandPanel : Panel
    {
        public BrandPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Chrome;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int w = Width, h = Height;

            using (var bg = new SolidBrush(Color.FromArgb(36, 45, 52)))
            {
                g.FillRectangle(bg, ClientRectangle);
            }
            using (var gridPen = new Pen(Color.FromArgb(46, 57, 66), 1f))
            {
                for (var x = 0; x < w; x += 24) g.DrawLine(gridPen, x, 0, x, h);
                for (var y = 0; y < h; y += 24) g.DrawLine(gridPen, 0, y, w, y);
            }
            using (var accent = new SolidBrush(Theme.Primary))
            {
                g.FillRectangle(accent, 0, 0, w, 3);
            }

            // 品牌标识：优先显示应用图标（ITC.ico），无图标资源时退回占位字母
            var logo = new Rectangle(38, 48, 42, 42);
            var appLogo = Ui.AppLogo;
            if (appLogo != null)
            {
                var oldMode = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(appLogo, logo);
                g.InterpolationMode = oldMode;
            }
            else
            {
                using (var fill = new SolidBrush(Theme.Primary))
                {
                    g.FillRectangle(fill, logo);
                }
                using (var frame = new Pen(Color.FromArgb(120, 170, 200), 1f))
                {
                    g.DrawRectangle(frame, logo.X + 4, logo.Y + 4, logo.Width - 8, logo.Height - 8);
                }
                using (var font = Theme.Mono(17f, FontStyle.Bold))
                using (var brush = new SolidBrush(Color.White))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString("X", font, brush, logo, sf);
                }
            }
            using (var font = Theme.Mono(10.5f, FontStyle.Bold))
            using (var brush = new SolidBrush(Theme.ChromeText))
            {
                g.DrawString("XXT AGING", font, brush, 94, 59);
            }

            // 系统名称
            var titleY = Math.Max(140, h / 2 - 64);
            var brandTitle = Localization.T("工业老化测试系统", "Industrial Aging Test System");
            var titleSize = 20f;
            using (var measureFont = Theme.Font(titleSize, FontStyle.Bold))
            {
                while (titleSize > 11f && g.MeasureString(brandTitle, measureFont).Width > w - 72) titleSize -= 0.5f;
            }
            using (var font = Theme.Font(titleSize, FontStyle.Bold))
            using (var brush = new SolidBrush(Color.White))
            {
                g.DrawString(brandTitle, font, brush, 38, titleY);
            }
            using (var mark = new SolidBrush(Theme.Primary))
            {
                g.FillRectangle(mark, 40, titleY + 58, 64, 3);
            }

            // 版本号
            using (var font = Theme.Mono(8f))
            using (var brush = new SolidBrush(Theme.ChromeMuted))
            {
                g.DrawString("v1.0.0", font, brush, 38, h - 42);
            }
        }
    }
}
