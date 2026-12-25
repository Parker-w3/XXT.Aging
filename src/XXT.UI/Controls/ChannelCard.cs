using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using XXT.Application;
using XXT.Domain;

namespace XXT.UI
{
    /// <summary>
    /// 老化通道卡片（工业仪表风格）：顶部状态色条、方角边框、等宽温度、迷你趋势与进度条。
    /// 单击启动/停止（延迟判定以区分双击），双击查看产品详细数据。
    /// </summary>
    public class ChannelCard : Control
    {
        private ChannelSnapshot _data;
        private bool _hover;
        private readonly Timer _clickTimer;
        private bool _clickPending;

        public ChannelCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            Cursor = Cursors.Hand;
            _clickTimer = new Timer { Interval = Math.Max(250, SystemInformation.DoubleClickTime) };
            _clickTimer.Tick += delegate
            {
                _clickTimer.Stop();
                if (!_clickPending) return;
                _clickPending = false;
                var handler = CardClick;
                if (handler != null) handler(this, EventArgs.Empty);
            };
        }

        public ChannelSnapshot Data
        {
            get { return _data; }
            set { _data = value; Invalidate(); }
        }

        /// <summary>单击事件（已与双击区分，双击不会触发）。</summary>
        public event EventHandler CardClick;
        /// <summary>双击事件（查看产品详细数据）。</summary>
        public event EventHandler CardDoubleClick;

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            _clickPending = true;
            _clickTimer.Stop();
            _clickTimer.Start();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            _clickPending = false;
            _clickTimer.Stop();
            var handler = CardDoubleClick;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _clickTimer.Stop();
                _clickTimer.Dispose();
            }
            base.Dispose(disposing);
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
            if (w < 70 || h < 90) return;

            var d = _data;
            var state = d == null ? ChannelState.Idle : d.State;
            var accent = Theme.StateColor(state);
            var active = state != ChannelState.Idle;
            var large = w >= 360 && h >= 240;

            // 卡片外框
            Theme.DrawCard(g, new Rectangle(0, 0, w, h), accent, _hover);
            // 顶部状态色条
            using (var strip = new SolidBrush(active ? accent : Theme.LightText))
            {
                g.FillRectangle(strip, 1, 1, w - 3, 3);
            }

            var pad = 12;

            // 通道名
            var name = d == null ? "--" : d.Name;
            var nameSize = large ? 13f : 11.5f;
            float nameWidth;
            using (var nameFont = Theme.Font(nameSize, FontStyle.Bold))
            using (var nameBrush = new SolidBrush(Theme.Text))
            {
                g.DrawString(name, nameFont, nameBrush, pad - 1, 10);
                nameWidth = g.MeasureString(name, nameFont).Width;
            }
            if (d != null && !string.IsNullOrEmpty(d.Cabinet))
            {
                using (var cabFont = Theme.Font(large ? 8.6f : 8f))
                using (var cabBrush = new SolidBrush(Theme.Muted))
                {
                    g.DrawString(d.Cabinet, cabFont, cabBrush, pad + nameWidth + 4, large ? 18 : 17);
                }
            }

            // 状态指示（方块 LED + 文本，右对齐）
            var stateText = d == null ? "空闲" : d.StateText;
            using (var pillFont = Theme.Font(large ? 8.8f : 8.2f, FontStyle.Bold))
            using (var pillBrush = new SolidBrush(accent))
            using (var right = new StringFormat { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap })
            {
                var textW = g.MeasureString(stateText, pillFont).Width;
                var ledX = w - pad - textW - 11;
                using (var led = new SolidBrush(accent))
                {
                    g.FillRectangle(led, ledX, 17, 7, 7);
                }
                g.DrawString(stateText, pillFont, pillBrush, new RectangleF(pad, 11, w - pad * 2, 18), right);
            }

            // 条码 / 位置提示（空闲未上料时显示位置码，方便扫码核对）
            var snY = large ? 36 : 33;
            using (var snFont = Theme.Mono(large ? 9.2f : 8.3f))
            using (var snBrush = new SolidBrush(state == ChannelState.Idle ? Theme.LightText : Theme.Text))
            using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                var snText = d != null && !string.IsNullOrEmpty(d.Sn)
                    ? "SN " + d.Sn
                    : (d != null && !string.IsNullOrEmpty(d.PositionCode) ? "SN — · " + d.PositionCode : "SN —");
                g.DrawString(snText, snFont, snBrush, new RectangleF(pad, snY, w - pad * 2, 16), trim);
            }

            // 当前温度
            var current = d == null ? 25.0 : d.CurrentTemp;
            var tempY = large ? 54 : 49;
            using (var tempFont = Theme.Mono(large ? 26f : 18.5f, FontStyle.Bold))
            using (var tempBrush = new SolidBrush(active ? Theme.Text : Theme.Muted))
            {
                var tempText = current.ToString("0.0");
                g.DrawString(tempText, tempFont, tempBrush, pad - 2, tempY);
                var tw = g.MeasureString(tempText, tempFont).Width;
                using (var unitFont = Theme.Mono(large ? 9.5f : 8.5f))
                using (var unitBrush = new SolidBrush(Theme.Muted))
                {
                    g.DrawString("℃", unitFont, unitBrush, pad + tw - 2, tempY + (large ? 17 : 13));
                }
            }

            // 目标温度
            using (var targetFont = Theme.Mono(large ? 9f : 8f))
            using (var targetBrush = new SolidBrush(Theme.Muted))
            using (var right = new StringFormat { Alignment = StringAlignment.Far })
            {
                var targetText = d == null || d.TargetTemp <= 0 ? "SV --" : "SV " + d.TargetTemp.ToString("0.0") + "℃";
                g.DrawString(targetText, targetFont, targetBrush, new RectangleF(pad, large ? 76 : 62, w - pad * 2, 16), right);
            }

            // 迷你趋势曲线
            var sparkTop = large ? 100f : 82f;
            var sparkBottom = h - 54f;
            if (d != null && d.History != null && d.History.Count >= 2 && sparkBottom - sparkTop >= 22f)
            {
                var rect = new RectangleF(pad, sparkTop, w - pad * 2, sparkBottom - sparkTop);
                using (var bgPen = new Pen(Color.FromArgb(232, 237, 241), 1f))
                {
                    g.DrawRectangle(bgPen, rect.X, rect.Y, rect.Width, rect.Height);
                }

                var vals = d.History;
                double min = vals.Min(), max = vals.Max();
                if (d.TargetTemp > 0)
                {
                    min = Math.Min(min, d.TargetTemp);
                    max = Math.Max(max, d.TargetTemp);
                }
                var span = max - min;
                if (span < 1.0)
                {
                    var mid = (max + min) / 2.0;
                    min = mid - 0.5;
                    max = mid + 0.5;
                    span = 1.0;
                }
                const float padY = 4f;
                var pts = new PointF[vals.Count];
                for (var i = 0; i < vals.Count; i++)
                {
                    var x = rect.X + 1 + (rect.Width - 2) * i / (vals.Count - 1);
                    var y = rect.Bottom - padY - (float)((vals[i] - min) / span) * (rect.Height - padY * 2);
                    pts[i] = new PointF(x, y);
                }

                if (d.TargetTemp > 0)
                {
                    var ty = rect.Bottom - padY - (float)((d.TargetTemp - min) / span) * (rect.Height - padY * 2);
                    using (var dash = new Pen(Color.FromArgb(150, 166, 178), 1f) { DashStyle = DashStyle.Dash })
                    {
                        g.DrawLine(dash, rect.X + 1, ty, rect.Right - 1, ty);
                    }
                }

                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var fill = new SolidBrush(Theme.Alpha(accent, state == ChannelState.Idle ? 14 : 36)))
                {
                    var poly = new PointF[pts.Length + 2];
                    Array.Copy(pts, poly, pts.Length);
                    poly[pts.Length] = new PointF(pts[pts.Length - 1].X, rect.Bottom - 1);
                    poly[pts.Length + 1] = new PointF(pts[0].X, rect.Bottom - 1);
                    g.FillPolygon(fill, poly);
                }
                using (var pen = new Pen(accent, 1.5f) { LineJoin = LineJoin.Round })
                {
                    g.DrawLines(pen, pts);
                }
                using (var dot = new SolidBrush(accent))
                {
                    var last = pts[pts.Length - 1];
                    g.FillRectangle(dot, last.X - 2.5f, last.Y - 2.5f, 5f, 5f);
                }
                g.SmoothingMode = SmoothingMode.None;
            }
            else if (d != null && state == ChannelState.Ready)
            {
                // 已上料未启动：空白区域居中提示
                using (var hintFont = Theme.Font(large ? 10f : 8.8f))
                using (var hintBrush = new SolidBrush(Theme.LightText))
                using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    var top = sparkTop;
                    var bottom = Math.Max(top + 20, sparkBottom);
                    g.DrawString("已扫码上料 · 点击启动老化 · 双击查看详情", hintFont, hintBrush, new RectangleF(pad, top, w - pad * 2, bottom - top), center);
                }
            }

            // 配方与耗时
            var progress = d == null ? 0 : (float)d.Progress;
            using (var infoFont = Theme.Font(large ? 9f : 8.2f))
            using (var infoBrush = new SolidBrush(Theme.Muted))
            using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var right = new StringFormat { Alignment = StringAlignment.Far, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                var recipe = d == null
                    ? string.Empty
                    : (!string.IsNullOrEmpty(d.StepText) ? d.StepText : (string.IsNullOrEmpty(d.RecipeName) ? d.Message : d.RecipeName));
                g.DrawString(recipe, infoFont, infoBrush, new RectangleF(pad, h - 48, w - pad * 2, 16), trim);
                var elapsed = d == null || d.DurationSeconds <= 0 ? string.Empty : Math.Round(progress) + "% · " + d.ElapsedText;
                using (var mono = Theme.Mono(large ? 8.8f : 8f))
                {
                    g.DrawString(elapsed, mono, infoBrush, new RectangleF(pad, h - 32, w - pad * 2, 16), right);
                }
            }

            // 进度条
            var track = new RectangleF(pad, h - 11, w - pad * 2, 4);
            using (var trackBrush = new SolidBrush(Color.FromArgb(214, 220, 226)))
            {
                g.FillRectangle(trackBrush, track);
            }
            var ratio = progress / 100f;
            if (ratio > 0)
            {
                if (ratio > 1f) ratio = 1f;
                var fillWidth = Math.Max(3f, track.Width * ratio);
                using (var fillBrush = new SolidBrush(accent))
                {
                    g.FillRectangle(fillBrush, track.X, track.Y, fillWidth, track.Height);
                }
            }
        }
    }
}
