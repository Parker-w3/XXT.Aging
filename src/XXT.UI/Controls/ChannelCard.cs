using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using XXT.Application;
using XXT.Domain;

namespace XXT.UI
{
    /// <summary>
    /// 老化通道卡片：按尺寸四档自适应（大/中/紧凑/micro），充分利用卡片中部空间展示条码、V/I、步骤、配方全名与完整耗时。
    /// 单击左键查看详细数据，单击右键弹出操作菜单；无产品（暖黄虚线）与已禁用（冷灰斜纹）明确区分。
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

        public event EventHandler CardLeftClick;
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

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int w = Width, h = Height;
            if (w < 50 || h < 50) return;

            var d = _data;
            var state = d == null ? ChannelState.Idle : d.State;
            var accent = Theme.StateColor(state);
            var large = w >= 240 && h >= 220;
            var mid = !large && w >= 200 && h >= 130;
            var tiny = !large && !mid;
            var inactive = state == ChannelState.Idle || state == ChannelState.NoProduct || state == ChannelState.Disabled;
            var pad = large ? 14 : (mid ? 9 : 6);

            var isNo = state == ChannelState.NoProduct;
            var isDis = state == ChannelState.Disabled;
            var isPause = state == ChannelState.Paused;
            var isFail = state == ChannelState.Fail;
            var isRun = state == ChannelState.Running;

            // 卡片底色 / 边框
            if (isDis || isNo || isPause || isFail)
            {
                Color fillColor;
                if (isDis) fillColor = Color.FromArgb(214, 220, 226);
                else if (isNo) fillColor = Color.FromArgb(255, 244, 214);
                else if (isPause) fillColor = Color.FromArgb(255, 249, 235);
                else fillColor = Color.FromArgb(255, 240, 240);
                using (var fill = new SolidBrush(fillColor)) g.FillRectangle(fill, 0, 0, w - 1, h - 1);
                if (isDis)
                {
                    using (var hatch = new Pen(Color.FromArgb(168, 180, 192), 1.6f))
                    {
                        g.SetClip(new Rectangle(2, 2, w - 4, h - 4));
                        for (var x = -h; x < w; x += 11) g.DrawLine(hatch, x, h, x + h, 0);
                        g.ResetClip();
                    }
                }
                if (isNo || isDis) DrawWatermark(g, Localization.T(isDis ? "已禁用" : "无产品", isDis ? "Disabled" : "No Product"), accent, w, h, large);
                using (var border = new Pen(_hover ? Theme.Primary : accent, isDis || isNo || isPause ? 2.2f : 2f))
                {
                    if (isNo) border.DashStyle = DashStyle.Dash;
                    g.DrawRectangle(border, 1, 1, w - 3, h - 3);
                }
                using (var strip = new SolidBrush(accent)) g.FillRectangle(strip, 2, 2, w - 5, large ? 5 : 4);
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
                    using (var border = new Pen(accent, 2f)) g.DrawRectangle(border, 1, 1, w - 3, h - 3);
                }
            }

            var stateText = d == null ? DisplayNames.Of(ChannelState.Idle) : d.StateText;

            if (tiny)
            {
                DrawCompact(g, d, state, stateText, accent, w, h, pad, inactive, isNo, isDis, isPause, isFail, isRun);
                return;
            }

            var largeMode = large;
            var nameSize = largeMode ? 18f : 13f;
            using (var nameFont = Theme.Font(nameSize, FontStyle.Bold))
            using (var nameBrush = new SolidBrush(isDis ? Color.FromArgb(62, 74, 86) : Theme.Text))
            {
                g.DrawString(d == null ? "--" : d.Name, nameFont, nameBrush, pad - 1, largeMode ? 10 : 4);
            }

            var badgeFontSize = largeMode ? 12f : 9.2f;
            using (var badgeFont = Theme.Font(badgeFontSize, FontStyle.Bold))
            {
                var textW = g.MeasureString(stateText, badgeFont).Width;
                var bw = textW + (largeMode ? 24 : 14);
                var bh = largeMode ? 32 : 22;
                var bx = w - pad - bw;
                var by = largeMode ? 8 : 3;
                var filled = state != ChannelState.Idle;
                var badgeRect = new RectangleF(bx, by, bw, bh);
                using (var bg = new SolidBrush(filled ? accent : Theme.Alpha(accent, 30))) g.FillRectangle(bg, badgeRect);
                using (var fg = new SolidBrush(filled ? Color.White : Theme.Muted))
                {
                    g.DrawString(stateText, badgeFont, fg, badgeRect, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap });
                }
            }

            // 条码
            var snY = largeMode ? 52 : 28;
            var snSize = largeMode ? 17f : 12f;
            using (var labelFont = Theme.Font(largeMode ? 9.4f : 7.8f, FontStyle.Bold))
            using (var labelBrush = new SolidBrush(Color.FromArgb(104, 118, 132)))
            {
                g.DrawString("SN", labelFont, labelBrush, pad, snY + (largeMode ? 9 : 5));
            }
            var snLeft = pad + (largeMode ? 38 : 26);
            using (var snFont = Theme.Mono(snSize, FontStyle.Bold))
            using (var snBrush = new SolidBrush(isDis ? Color.FromArgb(62, 74, 86) : (isNo ? accent : (state == ChannelState.Idle || d == null || string.IsNullOrEmpty(d.Sn) ? Theme.Muted : Theme.Text))))
            using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                var snText = d != null && !string.IsNullOrEmpty(d.Sn)
                    ? d.Sn
                    : (d != null && !string.IsNullOrEmpty(d.PositionCode) ? "— · " + d.PositionCode : "—");
                g.DrawString(snText, snFont, snBrush, new RectangleF(snLeft, snY, w - snLeft - pad, largeMode ? 34 : 23), trim);
            }

            // 实测电压 / 电流
            var vY = largeMode ? 96 : 52;
            var hasV = d != null && d.HasMeasuredVoltage;
            var hasI = d != null && d.HasMeasuredCurrent;
            var vText = hasV && !isDis && !isNo ? d.MeasuredVoltage.ToString("0.00") : "--";
            var iText = hasI && !isDis && !isNo ? d.MeasuredCurrent.ToString("0.000") : "--";
            if (largeMode)
            {
                using (var big = Theme.Mono(22f, FontStyle.Bold))
                using (var unit = Theme.Mono(11f, FontStyle.Bold))
                using (var bigBrush = new SolidBrush(hasV || hasI ? Theme.Text : Color.FromArgb(120, 132, 144)))
                using (var unitBrush = new SolidBrush(Color.FromArgb(78, 92, 106)))
                {
                    g.DrawString(vText, big, bigBrush, pad - 2, vY);
                    var vw = g.MeasureString(vText, big).Width;
                    g.DrawString("V", unit, unitBrush, pad + vw - 3, vY + 22);
                    using (var right = new StringFormat { Alignment = StringAlignment.Far })
                    {
                        g.DrawString(iText, big, bigBrush, new RectangleF(pad, vY, w - pad * 2 - 18, 46), right);
                    }
                    g.DrawString("A", unit, unitBrush, w - pad - 13, vY + 22);
                }
            }
            else
            {
                using (var big = Theme.Mono(17f, FontStyle.Bold))
                using (var unit = Theme.Mono(9f, FontStyle.Bold))
                using (var bigBrush = new SolidBrush(hasV || hasI ? Theme.Text : Color.FromArgb(120, 132, 144)))
                using (var unitBrush = new SolidBrush(Color.FromArgb(78, 92, 106)))
                {
                    g.DrawString(vText, big, bigBrush, pad - 2, vY);
                    var vw = g.MeasureString(vText, big).Width;
                    g.DrawString("V", unit, unitBrush, pad + vw - 2, vY + 18);
                    using (var right = new StringFormat { Alignment = StringAlignment.Far })
                    {
                        g.DrawString(iText, big, bigBrush, new RectangleF(pad, vY, w - pad * 2 - 13, 36), right);
                    }
                    g.DrawString("A", unit, unitBrush, w - pad - 10, vY + 18);
                }
            }

            // 点亮状态（大卡片/高卡片单独一行，否则并入步骤行）
            var litInline = false;
            if (d != null && !string.IsNullOrEmpty(d.LitText))
            {
                var litText = Localization.T("点亮：", "Lit: ") + LitText(d.LitText);
                if (largeMode && h >= 250)
                {
                    using (var litFont = Theme.Font(11f, FontStyle.Bold))
                    using (var litBrush = new SolidBrush(d.LitText == "已点亮" ? Theme.StateColor(ChannelState.Pass) : (d.LitText == "点亮失败" ? Theme.Danger : Theme.Warning)))
                    {
                        g.DrawString(litText, litFont, litBrush, pad, 144);
                    }
                }
                else if (!largeMode && h >= 172)
                {
                    using (var litFont = Theme.Font(9.4f, FontStyle.Bold))
                    using (var litBrush = new SolidBrush(d.LitText == "已点亮" ? Theme.StateColor(ChannelState.Pass) : (d.LitText == "点亮失败" ? Theme.Danger : Theme.Warning)))
                    {
                        g.DrawString(litText, litFont, litBrush, pad, 82);
                    }
                }
                else litInline = true;
            }

            // 底部信息区：步骤 / 配方全名 / 完整耗时（按高度自适应，尽量给足宽度不截断）
            if (largeMode)
            {
                DrawInfoLine(g, d, state, isFail, isDis, isNo, isPause, 11.5f, new RectangleF(pad, h - 92, w - pad * 2, 20), litInline);
                DrawRecipe(g, d, 10.2f, new RectangleF(pad, h - 68, w - pad * 2, 18), pad);
                DrawElapsed(g, d, 10.5f, new RectangleF(pad, h - 44, w - pad * 2, 18));
                DrawProgress(g, d, accent, new RectangleF(pad, h - 16, w - pad * 2, 7), isDis || isNo);
            }
            else
            {
                if (h >= 160)
                {
                    DrawInfoLine(g, d, state, isFail, isDis, isNo, isPause, 9.8f, new RectangleF(pad, h - 70, w - pad * 2, 18), litInline);
                    DrawRecipe(g, d, 9.0f, new RectangleF(pad, h - 48, w - pad * 2, 16), pad);
                    DrawElapsed(g, d, 9.2f, new RectangleF(pad, h - 26, w - pad * 2, 16));
                    DrawProgress(g, d, accent, new RectangleF(pad, h - 9, w - pad * 2, 5), isDis || isNo);
                }
                else
                {
                    DrawInfoLine(g, d, state, isFail, isDis, isNo, isPause, 9.4f, new RectangleF(pad, h - 48, w - pad * 2, 17), litInline);
                    DrawRecipeElapsedPair(g, d, pad, h - 28, w, 8.6f, 8.6f);
                    DrawProgress(g, d, accent, new RectangleF(pad, h - 9, w - pad * 2, 5), isDis || isNo);
                }
            }
        }

        /// <summary>紧凑/微型卡片：按宽高进一步缩放字号，并在高度足够时完整展示步骤、配方名与耗时。</summary>
        private static void DrawCompact(Graphics g, ChannelSnapshot d, ChannelState state, string stateText, Color accent,
            int w, int h, int pad, bool inactive, bool isNo, bool isDis, bool isPause, bool isFail, bool isRun)
        {
            var micro = w < 150 || h < 105;
            var nameSize = micro ? 10.4f : 11.8f;
            var stateSize = micro ? 7.4f : 8.2f;
            var snSize = micro ? 8.8f : 9.8f;
            var viSize = micro ? 9.4f : 10.6f;
            var infoSize = micro ? 7.4f : 8.0f;

            using (var nf = Theme.Font(nameSize, FontStyle.Bold))
            using (var nb = new SolidBrush(isDis ? Color.FromArgb(62, 74, 86) : Theme.Text))
            {
                g.DrawString(d == null ? "--" : d.Name, nf, nb, pad - 1, 2);
            }
            using (var sf = Theme.Font(stateSize, FontStyle.Bold))
            {
                if (!inactive)
                {
                    var tw = g.MeasureString(stateText, sf).Width;
                    var bh = micro ? 14 : 16;
                    var bw = Math.Min(w - pad * 2, tw + (micro ? 6 : 8));
                    var br = new RectangleF(w - pad - bw, micro ? 3 : 4, bw, bh);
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
                        g.DrawString(stateText, sf, sb, new RectangleF(pad, micro ? 4 : 5, w - pad * 2, 15), right);
                    }
                }
            }
            var tinySn = d != null && !string.IsNullOrEmpty(d.Sn) ? d.Sn : (d != null && !string.IsNullOrEmpty(d.PositionCode) ? d.PositionCode : "—");
            using (var snf = Theme.Mono(snSize, FontStyle.Bold))
            using (var snb = new SolidBrush(d != null && !string.IsNullOrEmpty(d.Sn) && !inactive ? Theme.Text : (isNo ? accent : Theme.Muted)))
            using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.DrawString(tinySn, snf, snb, new RectangleF(pad, micro ? 19 : 21, w - pad * 2, 16), trim);
            }
            using (var vf = Theme.Mono(viSize, FontStyle.Bold))
            using (var vb = new SolidBrush(d != null && (d.HasMeasuredVoltage || d.HasMeasuredCurrent) && !isDis && !isNo ? Theme.Text : Theme.Muted))
            {
                var vTxt = (d != null && d.HasMeasuredVoltage && !isDis && !isNo ? d.MeasuredVoltage.ToString("0.00") : "--") + "V";
                var iTxt = (d != null && d.HasMeasuredCurrent && !isDis && !isNo ? d.MeasuredCurrent.ToString("0.000") : "--") + "A";
                g.DrawString(vTxt, vf, vb, pad, micro ? 35 : 38);
                using (var right = new StringFormat { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.DrawString(iTxt, vf, vb, new RectangleF(pad, micro ? 35 : 38, w - pad * 2, 16), right);
                }
            }

            var litInline = d != null && !string.IsNullOrEmpty(d.LitText);
            if (h >= 140)
            {
                DrawInfoLine(g, d, state, isFail, isDis, isNo, isPause, infoSize, new RectangleF(pad, h - 60, w - pad * 2, 15), litInline);
                DrawRecipe(g, d, micro ? 7.2f : 7.8f, new RectangleF(pad, h - 42, w - pad * 2, 14), pad);
                DrawElapsed(g, d, micro ? 7.2f : 7.8f, new RectangleF(pad, h - 24, w - pad * 2, 14));
            }
            else if (h >= 100)
            {
                DrawInfoLine(g, d, state, isFail, isDis, isNo, isPause, infoSize, new RectangleF(pad, h - 24, w - pad * 2, 15), litInline);
            }
            DrawProgress(g, d, accent, new RectangleF(pad, h - 8, w - pad * 2, h >= 120 ? 5 : 4), isDis || isNo);
        }

        private static string LitText(string lit)
        {
            if (lit == "已点亮") return Localization.T("已点亮", "Lit");
            if (lit == "点亮失败") return Localization.T("点亮失败", "Lit Fail");
            if (lit == "未点亮") return Localization.T("未点亮", "Not Lit");
            return Localization.T(lit);
        }

        private static string InfoLine(ChannelSnapshot d, bool isFail, bool isDis, bool isNo, bool isPause, ChannelState state)
        {
            if (d == null) return string.Empty;
            if (isFail && !string.IsNullOrEmpty(d.FailReason)) return Localization.T("不良：", "Fail: ") + Localization.Tr(d.FailReason);
            if (isDis) return Localization.T("位置已禁用 · 右键可启用", "Disabled · right-click to enable");
            if (isNo) return Localization.T("当前位置无产品 · 右键可启用", "No product · right-click to enable");
            if (isPause) return string.IsNullOrEmpty(d.StepText) ? Localization.T("已暂停 · 等待继续", "Paused · waiting") : Localization.Tr(d.StepText);
            if (state == ChannelState.Ready) return Localization.T("已上料，等待启动", "Loaded, ready to start");
            if (!string.IsNullOrEmpty(d.StepText)) return Localization.Tr(d.StepText);
            if (!string.IsNullOrEmpty(d.Message))
            {
                if (d.Message == "待机") return Localization.T("待机", "Standby");
                if (d.Message == "老化完成，判定良品") return Localization.T("老化完成，判定良品", "Completed - PASS");
                return Localization.Tr(d.Message);
            }
            return d.RecipeName ?? string.Empty;
        }

        private static void DrawInfoLine(Graphics g, ChannelSnapshot d, ChannelState state, bool isFail, bool isDis, bool isNo, bool isPause, float fontSize, RectangleF rect, bool litInline)
        {
            if (d == null) return;
            var line = InfoLine(d, isFail, isDis, isNo, isPause, state);
            if (litInline && !string.IsNullOrEmpty(d.LitText))
            {
                var lit = Localization.T("点亮：", "Lit: ") + LitText(d.LitText);
                line = lit + (string.IsNullOrEmpty(line) ? string.Empty : " · " + line);
            }
            if (string.IsNullOrEmpty(line)) return;
            using (var font = Theme.Font(fontSize, (isFail || isPause || state == ChannelState.Running || isNo || isDis) ? FontStyle.Bold : FontStyle.Regular))
            using (var brush = new SolidBrush(isFail ? Theme.Danger : (isPause ? Color.FromArgb(180, 90, 0) : (isNo ? Theme.StateColor(state) : (isDis ? Color.FromArgb(62, 74, 86) : (state == ChannelState.Running ? Theme.Text : Theme.Muted))))))
            using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.DrawString(line, font, brush, rect, trim);
            }
        }

        private static void DrawRecipe(Graphics g, ChannelSnapshot d, float fontSize, RectangleF rect, int pad)
        {
            if (d == null || string.IsNullOrEmpty(d.RecipeName)) return;
            var size = fontSize;
            while (size > 6.6f)
            {
                using (var f = Theme.Font(size))
                {
                    if (g.MeasureString(d.RecipeName ?? string.Empty, f).Width <= rect.Width) break;
                }
                size -= 0.5f;
            }
            using (var font = Theme.Font(size))
            using (var brush = new SolidBrush(Color.FromArgb(78, 92, 106)))
            using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.DrawString(d.RecipeName ?? string.Empty, font, brush, rect, trim);
            }
        }

        private static void DrawElapsed(Graphics g, ChannelSnapshot d, float fontSize, RectangleF rect)
        {
            if (d == null || d.DurationSeconds <= 0) return;
            var text = Math.Round(d.Progress) + "% · " + d.ElapsedText;
            var size = fontSize;
            while (size > 6.6f)
            {
                using (var f = Theme.Mono(size, FontStyle.Bold))
                {
                    if (g.MeasureString(text, f).Width <= rect.Width) break;
                }
                size -= 0.5f;
            }
            using (var font = Theme.Mono(size, FontStyle.Bold))
            using (var brush = new SolidBrush(Color.FromArgb(78, 92, 106)))
            using (var right = new StringFormat { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.DrawString(text, font, brush, rect, right);
            }
        }

        private static void DrawRecipeElapsedPair(Graphics g, ChannelSnapshot d, int pad, float y, int w, float recipeSize, float elapsedSize)
        {
            if (d == null) return;
            var elapsed = d.DurationSeconds <= 0 ? string.Empty : Math.Round(d.Progress) + "% · " + d.ElapsedText;
            using (var subFont = Theme.Font(recipeSize))
            using (var mono = Theme.Mono(elapsedSize, FontStyle.Bold))
            using (var brush = new SolidBrush(Color.FromArgb(78, 92, 106)))
            using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var right = new StringFormat { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap })
            {
                var elapsedW = string.IsNullOrEmpty(elapsed) ? 0f : Math.Min(w - pad * 2, g.MeasureString(elapsed, mono).Width + 4f);
                var recipeW = Math.Max(0f, w - pad * 2 - elapsedW - (elapsedW > 0 ? 6f : 0f));
                if (recipeW > 10f && !string.IsNullOrEmpty(d.RecipeName)) g.DrawString(d.RecipeName, subFont, brush, new RectangleF(pad, y, recipeW, 15), trim);
                if (elapsedW > 0f) g.DrawString(elapsed, mono, brush, new RectangleF(w - pad - elapsedW, y, elapsedW, 15), right);
            }
        }

        private static void DrawProgress(Graphics g, ChannelSnapshot d, Color accent, RectangleF track, bool hideFill)
        {
            using (var trackBrush = new SolidBrush(Color.FromArgb(188, 198, 208))) g.FillRectangle(trackBrush, track);
            var ratio = d == null ? 0f : (float)d.Progress / 100f;
            if (ratio > 0 && !hideFill)
            {
                if (ratio > 1f) ratio = 1f;
                using (var fillBrush = new SolidBrush(accent)) g.FillRectangle(fillBrush, track.X, track.Y, Math.Max(4f, track.Width * ratio), track.Height);
            }
        }

        private static void DrawWatermark(Graphics g, string text, Color color, int w, int h, bool large)
        {
            if (text.Length == 0) return;
            using (var font = Theme.Font(large ? 40f : 20f, FontStyle.Bold))
            using (var brush = new SolidBrush(Color.FromArgb(large ? 46 : 38, color)))
            using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            {
                var rect = new RectangleF(0, h * 0.30f, w, h * 0.42f);
                g.DrawString(text, font, brush, rect, center);
            }
        }
    }
}
