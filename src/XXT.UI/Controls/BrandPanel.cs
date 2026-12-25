using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace XXT.UI
{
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
                // 细网格
                using (var gridPen = new Pen(Color.FromArgb(46, 57, 66), 1f))
                {
                    for (var x = 0; x < w; x += 24) g.DrawLine(gridPen, x, 0, x, h);
                    for (var y = 0; y < h; y += 24) g.DrawLine(gridPen, 0, y, w, y);
                }
                // 顶部强调线
                using (var accent = new SolidBrush(Theme.Primary))
                {
                    g.FillRectangle(accent, 0, 0, w, 3);
                }

                // 方形 Logo
                var logo = new Rectangle(38, 46, 42, 42);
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
                using (var font = Theme.Mono(10f, FontStyle.Bold))
                using (var brush = new SolidBrush(Theme.ChromeText))
                {
                    g.DrawString("XXT AGING", font, brush, 94, 52);
                }
                using (var font = Theme.Mono(7.2f))
                using (var brush = new SolidBrush(Theme.ChromeMuted))
                {
                    g.DrawString("INDUSTRIAL TEST SYSTEM", font, brush, 95, 72);
                }

                // 主标题
                using (var font = Theme.Font(19f, FontStyle.Bold))
                using (var brush = new SolidBrush(Color.White))
                {
                    g.DrawString("工业老化测试系统", font, brush, 38, 148);
                }
                using (var font = Theme.Font(9.2f))
                using (var brush = new SolidBrush(Color.FromArgb(170, 182, 192)))
                {
                    g.DrawString("多通道监控 · 配方化流程 · 设备可插拔", font, brush, 40, 190);
                }
                using (var pen = new Pen(Color.FromArgb(74, 88, 98), 1f))
                {
                    g.DrawLine(pen, 38, 226, w - 38, 226);
                }

                // 系统信息（等宽字体，终端风格）
                var rows = new[]
                {
                    new[] { "系统版本", "v1.0.0" },
                    new[] { "通讯模式", "模拟 / 现场设备" },
                    new[] { "数据存储", "SQLite 本地单机" },
                    new[] { "MES 协议", "REST / SOAP / Sajet" }
                };
                using (var keyFont = Theme.Font(8.6f))
                using (var valFont = Theme.Mono(8.6f))
                using (var keyBrush = new SolidBrush(Color.FromArgb(138, 152, 164)))
                using (var valBrush = new SolidBrush(Color.FromArgb(214, 224, 232)))
                {
                    for (var i = 0; i < rows.Length; i++)
                    {
                        var y = 250 + i * 30;
                        g.DrawString(rows[i][0], keyFont, keyBrush, 40, y);
                        g.DrawString(rows[i][1], valFont, valBrush, 118, y + 1);
                        using (var sep = new Pen(Color.FromArgb(52, 64, 74), 1f))
                        {
                            g.DrawLine(sep, 40, y + 22, w - 40, y + 22);
                        }
                    }
                }

                // 底部状态
                using (var led = new SolidBrush(Theme.Success))
                {
                    g.FillRectangle(led, 40, h - 44, 6, 6);
                }
                using (var font = Theme.Font(8f))
                using (var brush = new SolidBrush(Color.FromArgb(150, 164, 176)))
                {
                    g.DrawString("系统就绪 · 等待用户登录", font, brush, 54, h - 48);
                }
                using (var font = Theme.Mono(7.6f))
                using (var brush = new SolidBrush(Color.FromArgb(112, 126, 138)))
                {
                    g.DrawString("XXT AGING TEST SYSTEM  BUILD 1.0.0", font, brush, 40, h - 24);
                }
            }
        }
}
