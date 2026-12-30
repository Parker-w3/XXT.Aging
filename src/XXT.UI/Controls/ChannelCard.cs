using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using XXT.Application;
using XXT.Domain;

namespace XXT.UI
{
    /// <summary>
    /// 老化通道卡片（工业仪表风格）：大号状态徽标、大号条码、大号实测电压/电流与醒目进度条。
    /// 不显示温度趋势图（同一库位温度基本相同）；单击左键查看详细数据，单击右键弹出操作菜单。
    /// 「无产品」（暖黄底 + 虚线框 + 水印）与「已禁用」（冷灰斜纹底 + 实线框 + 水印）明确区分。
    /// </summary>
    public class ChannelCard : Control
    {
        private ChannelSnapshot _data;
        private bool _hover;

        public ChannelCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            Cursor = Cursors.Hand;
        }

        public ChannelSnapshot Data
        {
            get { return _data; }
            set { _data = value; Invalidate(); }
        }

        /// <summary>单击左键：打开产品详细数据。</summary>
        public event EventHandler CardLeftClick;
        /// <summary>单击右键：弹出操作菜单（事件参数为鼠标位置，用于定位菜单）。</summary>
        public event EventHandler<MouseEventArgs> CardRightClick;

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left)
            {
                var handler = CardLeftClick;
                if (handler != null) handler(this, EventArgs.Empty);
            }
            else if (e.Button == MouseButtons.Right)
            {
                var handler = CardRightClick;
                if (handler != null) handler(this, e);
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
            int w = Width, h = Height;
            if (w < 60 || h < 70) return;

            var d = _data;
            var state = d == null ? ChannelState.Idle : d.State;
            var accent = Theme.StateColor(state);
            var large = w >= 340 && h >= 230;
            var mid = !large && w >= 200 && h >= 160;
            var tiny = !large && !mid;
            var inactive = state == ChannelState.Idle || state == ChannelState.NoProduct || state == ChannelState.Disabled;
            var pad = tiny ? 7 : (large ? 14 : 10);

            var isNo = state == ChannelState.NoProduct;
            var isDis = state == ChannelState.Disabled;
            var isPause = state == ChannelState.Paused;
            var isFail = state == ChannelState.Fail;
            var isRun = state == ChannelState.Running;

            // ---------- 卡片底色 / 边框（各状态高对比，远距离可辨） ----------
            if (isDis || isNo || isPause || isFail)
            {
                Color fillColor;
                if (isDis) fillColor = Color.FromArgb(214, 220, 226);          // 冷灰
                else if (isNo) fillColor = Color.FromArgb(255, 244, 214);      // 暖黄
                else if (isPause) fillColor = Color.FromArgb(255, 249, 235);   // 浅琥珀
                else fillColor = Color.FromArgb(255, 240, 240);                // 浅红
                using (var fill = new SolidBrush(fillColor))
                {
                    g.FillRectangle(fill, 0, 0, w - 1, h - 1);
                }
                if (isDis)
                {
                    // 禁用：明显斜纹底纹
                    using (var hatch = new Pen(Color.FromArgb(168, 180, 192), 1.6f))
                    {
                        g.SetClip(new Rectangle(2, 2, w - 4, h - 4));
                        for (var x = -h; x < w; x += 11) g.DrawLine(hatch, x, h, x + h, 0);
                        g.ResetClip();
                    }
                }
                if (isNo || isDis)
                {
                    DrawWatermark(g, isDis ? "已禁用" : "无产品", accent, w, h, large);
                }
                using (var border = new Pen(_hover ? Theme.Primary : accent, isDis || isNo || isPause ? 2.2f : 2f))
                {
                    if (isNo) border.DashStyle = DashStyle.Dash;
                    g.DrawRectangle(border, 1, 1, w - 3, h - 3);
                }
                using (var strip = new SolidBrush(accent))
                {
                    g.FillRectangle(strip, 2, 2, w - 5, large ? 5 : 4);
                }
            }
            else
            {
                Theme.DrawCard(g, new Rectangle(0, 0, w, h), accent, _hover);
                using (var strip = new SolidBrush(state == ChannelState.Idle ? Color.FromArgb(176, 186, 196) : accent))
                {
                    g.FillRectangle(strip, 1, 1, w - 3, large ? 5 : 4);
                }
                if (_hover)
                {
                    using (var border = new Pen(accent, 2f))
                    {
                        g.DrawRectangle(border, 1, 1, w - 3, h - 3);
                    }
                }
            }

            var stateText = d == null ? "空闲" : d.StateText;

            // ---------- 超小卡片（如 4 行 × 8 列）：位号、状态、条码、实测 V/I 与进度条 ----------
            if (tiny)
            {
                using (var nf = Theme.Font(12f, FontStyle.Bold))
                using (var nb = new SolidBrush(isDis ? Color.FromArgb(62, 74, 86) : Theme.Text))
                {
                    g.DrawString(d == null ? "--" : d.Name, nf, nb, pad - 1, 3);
                }
                using (var sf = Theme.Font(8.6f, FontStyle.Bold))
                {
                    if (!inactive)
                    {
                        var tw = g.MeasureString(stateText, sf).Width;
                        var bw = Math.Min(w - pad * 2, tw + 8);
                        var br = new RectangleF(w - pad - bw, 5, bw, 17);
                        using (var bg = new SolidBrush(accent)) g.FillRectangle(bg, br);
                        using (var fg = new SolidBrush(Color.White))
                        using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                        {
                            g.DrawString(stateText, sf, fg, br, center);
                        }
                    }
                    else
                    {
                        using (var sb = new SolidBrush(accent))
                        using (var right = new StringFormat { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap })
                        {
                            g.DrawString(stateText, sf, sb, new RectangleF(pad, 6, w - pad * 2, 16), right);
                        }
                    }
                }
                var tinySn = d != null && !string.IsNullOrEmpty(d.Sn) ? d.Sn : (d != null && !string.IsNullOrEmpty(d.PositionCode) ? d.PositionCode : "—");
                using (var snf = Theme.Mono(9.6f, FontStyle.Bold))
                using (var snb = new SolidBrush(d != null && !string.IsNullOrEmpty(d.Sn) && !inactive ? Theme.Text : (isNo ? accent : Theme.Muted)))
                using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.DrawString(tinySn, snf, snb, new RectangleF(pad, 25, w - pad * 2, 16), trim);
                }
                using (var vf = Theme.Mono(9.6f, FontStyle.Bold))
                using (var vb = new SolidBrush(d != null && (d.HasMeasuredVoltage || d.HasMeasuredCurrent) && !isDis && !isNo ? Theme.Text : Theme.Muted))
                using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.DrawString((d != null && d.HasMeasuredVoltage ? d.MeasuredVoltage.ToString("0.00") : "--") + "V "
                                 + (d != null && d.HasMeasuredCurrent ? d.MeasuredCurrent.ToString("0.000") : "--") + "A", vf, vb, new RectangleF(pad, 43, w - pad * 2, 16), trim);
                }
                var tinyTrack = new RectangleF(pad, h - 9, w - pad * 2, 5);
                using (var tb = new SolidBrush(Color.FromArgb(190, 199, 208))) g.FillRectangle(tb, tinyTrack);
                var tinyRatio = d == null ? 0f : (float)d.Progress / 100f;
                if (tinyRatio > 0 && !isDis && !isNo)
                {
                    if (tinyRatio > 1f) tinyRatio = 1f;
                    using (var fb = new SolidBrush(accent)) g.FillRectangle(fb, tinyTrack.X, tinyTrack.Y, Math.Max(3f, tinyTrack.Width * tinyRatio), tinyTrack.Height);
                }
                return;
            }

            // ---------- 常规 / 大卡片 ----------
            // 位号
            var name = d == null ? "--" : d.Name;
            using (var nameFont = Theme.Font(large ? 17f : 13f, FontStyle.Bold))
            using (var nameBrush = new SolidBrush(isDis ? Color.FromArgb(62, 74, 86) : Theme.Text))
            {
                g.DrawString(name, nameFont, nameBrush, pad - 1, large ? 11 : 7);
            }

            // 状态徽标（右对齐，大号醒目；运行/暂停/良品/不良/无产品/禁用均用实色底白字）
            var badgeFontSize = large ? 11.8f : 9.4f;
            using (var badgeFont = Theme.Font(badgeFontSize, FontStyle.Bold))
            using (var right = new StringFormat { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap })
            {
                var textW = g.MeasureString(stateText, badgeFont).Width;
                var bw = textW + (large ? 24 : 16);
                var bh = large ? 31 : 23;
                var bx = w - pad - bw;
                var by = large ? 8 : 5;
                var filled = state != ChannelState.Idle;
                var badgeRect = new RectangleF(bx, by, bw, bh);
                using (var bg = new SolidBrush(filled ? accent : Theme.Alpha(accent, 30)))
                {
                    g.FillRectangle(bg, badgeRect);
                }
                using (var fg = new SolidBrush(filled ? Color.White : Theme.Muted))
                {
                    g.DrawString(stateText, badgeFont, fg, badgeRect, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap });
                }
            }

            // 条码（放大显示，工业现场重点信息）
            var snY = large ? 52 : 33;
            var snFontSize = large ? 15.5f : 11.5f;
            using (var labelFont = Theme.Font(large ? 9.2f : 7.8f, FontStyle.Bold))
            using (var labelBrush = new SolidBrush(Color.FromArgb(104, 118, 132)))
            {
                g.DrawString("SN", labelFont, labelBrush, pad, snY + (large ? 8 : 5));
            }
            var snLeft = pad + (large ? 34 : 25);
            using (var snFont = Theme.Mono(snFontSize, FontStyle.Bold))
            using (var snBrush = new SolidBrush(isDis ? Color.FromArgb(62, 74, 86) : (isNo ? accent : (state == ChannelState.Idle || d == null || string.IsNullOrEmpty(d.Sn) ? Theme.Muted : Theme.Text))))
            using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                var snText = d != null && !string.IsNullOrEmpty(d.Sn)
                    ? d.Sn
                    : (d != null && !string.IsNullOrEmpty(d.PositionCode) ? "— · " + d.PositionCode : "—");
                g.DrawString(snText, snFont, snBrush, new RectangleF(snLeft, snY, w - snLeft - pad, large ? 30 : 22), trim);
            }

            // 实测电压 / 电流（大号加粗）
            var vY = large ? 94 : 62;
            var hasV = d != null && d.HasMeasuredVoltage;
            var hasI = d != null && d.HasMeasuredCurrent;
            var vText = hasV && !isDis && !isNo ? d.MeasuredVoltage.ToString("0.00") : "--";
            var iText = hasI && !isDis && !isNo ? d.MeasuredCurrent.ToString("0.000") : "--";
            if (large)
            {
                using (var big = Theme.Mono(23f, FontStyle.Bold))
                using (var unit = Theme.Mono(11f, FontStyle.Bold))
                using (var bigBrush = new SolidBrush(hasV || hasI ? Theme.Text : Color.FromArgb(120, 132, 144)))
                using (var unitBrush = new SolidBrush(Color.FromArgb(78, 92, 106)))
                {
                    g.DrawString(vText, big, bigBrush, pad - 2, vY);
                    var vw = g.MeasureString(vText, big).Width;
                    g.DrawString("V", unit, unitBrush, pad + vw - 3, vY + 23);
                    using (var right = new StringFormat { Alignment = StringAlignment.Far })
                    {
                        g.DrawString(iText, big, bigBrush, new RectangleF(pad, vY, w - pad * 2 - 18, 46), right);
                    }
                    g.DrawString("A", unit, unitBrush, w - pad - 13, vY + 23);
                }
            }
            else if (mid)
            {
                using (var big = Theme.Mono(18f, FontStyle.Bold))
                using (var unit = Theme.Mono(9.2f, FontStyle.Bold))
                using (var bigBrush = new SolidBrush(hasV || hasI ? Theme.Text : Color.FromArgb(120, 132, 144)))
                using (var unitBrush = new SolidBrush(Color.FromArgb(78, 92, 106)))
                {
                    g.DrawString(vText, big, bigBrush, pad - 2, vY);
                    var vw = g.MeasureString(vText, big).Width;
                    g.DrawString("V", unit, unitBrush, pad + vw - 2, vY + 18);
                    using (var right = new StringFormat { Alignment = StringAlignment.Far })
                    {
                        g.DrawString(iText, big, bigBrush, new RectangleF(pad, vY, w - pad * 2 - 14, 36), right);
                    }
                    g.DrawString("A", unit, unitBrush, w - pad - 10, vY + 18);
                }
            }

            // 点亮状态（有要求或已交互时显示）
            var litY = large ? 140 : 104;
            if (d != null && !string.IsNullOrEmpty(d.LitText))
            {
                using (var litFont = Theme.Font(large ? 10.4f : 9.2f, FontStyle.Bold))
                using (var litBrush = new SolidBrush(d.LitText == "已点亮" ? Theme.StateColor(ChannelState.Pass) : (d.LitText == "点亮失败" ? Theme.Danger : Theme.Warning)))
                {
                    g.DrawString("点亮：" + d.LitText, litFont, litBrush, pad, litY);
                }
            }

            // 步骤 / 提示 / 不良原因
            var infoY = h - (large ? 62 : 48);
            using (var infoFont = Theme.Font(large ? 11f : 9.8f, (isFail || isPause || isRun || isNo || isDis) ? FontStyle.Bold : FontStyle.Regular))
            using (var infoBrush = new SolidBrush(isFail ? Theme.Danger : (isPause ? Color.FromArgb(180, 90, 0) : (isNo ? accent : (isDis ? Color.FromArgb(62, 74, 86) : (isRun ? Theme.Text : Theme.Muted))))))
            using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                string line1;
                if (d == null) line1 = string.Empty;
                else if (isFail && !string.IsNullOrEmpty(d.FailReason)) line1 = "不良：" + d.FailReason;
                else if (isDis) line1 = "位置已禁用 · 右键可启用";
                else if (isNo) line1 = "当前位置无产品 · 右键可启用";
                else if (isPause) line1 = string.IsNullOrEmpty(d.StepText) ? "已暂停 · 等待继续" : d.StepText;
                else if (state == ChannelState.Ready) line1 = "已上料，等待启动";
                else if (!string.IsNullOrEmpty(d.StepText)) line1 = d.StepText;
                else if (!string.IsNullOrEmpty(d.Message)) line1 = d.Message;
                else line1 = d.RecipeName ?? string.Empty;
                g.DrawString(line1, infoFont, infoBrush, new RectangleF(pad, infoY, w - pad * 2, 21), trim);
            }

            // 进度百分比与耗时 / 配方名称（左侧配方、右侧耗时，避免窄卡片文字重叠）
            var progress = d == null ? 0 : (float)d.Progress;
            var subY = h - (large ? 38 : 30);
            using (var subFont = Theme.Font(large ? 9.8f : 8.8f))
            using (var mono = Theme.Mono(large ? 10.2f : 9.2f, FontStyle.Bold))
            using (var subBrush = new SolidBrush(Color.FromArgb(78, 92, 106)))
            using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var right = new StringFormat { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap })
            {
                var sub = d == null ? string.Empty : (string.IsNullOrEmpty(d.RecipeName) ? string.Empty : d.RecipeName);
                var elapsed = d == null || d.DurationSeconds <= 0 ? string.Empty : Math.Round(progress) + "% · " + d.ElapsedText;
                var elapsedW = string.IsNullOrEmpty(elapsed) ? 0f : Math.Min(w * 0.55f, Math.Max(64f, g.MeasureString(elapsed, mono).Width + 2f));
                var recipeW = Math.Max(0f, w - pad * 2 - elapsedW - (elapsedW > 0 ? 8f : 0f));
                if (recipeW > 10f) g.DrawString(sub, subFont, subBrush, new RectangleF(pad, subY, recipeW, 17), trim);
                if (elapsedW > 0f) g.DrawString(elapsed, mono, subBrush, new RectangleF(w - pad - elapsedW, subY, elapsedW, 17), right);
            }

            // 进度条（加粗醒目）
            var track = new RectangleF(pad, h - (large ? 15 : 11), w - pad * 2, large ? 7 : 5);
            using (var trackBrush = new SolidBrush(Color.FromArgb(188, 198, 208)))
            {
                g.FillRectangle(trackBrush, track);
            }
            var ratio = progress / 100f;
            if (ratio > 0 && !isDis && !isNo)
            {
                if (ratio > 1f) ratio = 1f;
                var fillWidth = Math.Max(4f, track.Width * ratio);
                using (var fillBrush = new SolidBrush(accent))
                {
                    g.FillRectangle(fillBrush, track.X, track.Y, fillWidth, track.Height);
                }
            }
        }

        /// <summary>无产品/已禁用卡片上的大字水印，便于远距离一眼区分两种位置状态。</summary>
        private static void DrawWatermark(Graphics g, string text, Color color, int w, int h, bool large)
        {
            if (text.Length == 0) return;
            using (var font = Theme.Font(large ? 40f : 22f, FontStyle.Bold))
            using (var brush = new SolidBrush(Color.FromArgb(large ? 46 : 40, color)))
            using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            {
                var rect = new RectangleF(0, h * 0.30f, w, h * 0.42f);
                g.DrawString(text, font, brush, rect, center);
            }
        }
    }
}
