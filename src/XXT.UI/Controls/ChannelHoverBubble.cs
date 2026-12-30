using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using XXT.Application;
using XXT.Domain;

namespace XXT.UI
{
    /// <summary>
    /// 通道悬浮气泡：鼠标移到通道卡片上时显示该通道的全部关键数据
    /// （库位/位置码、条码、状态、配方/工步/进度、实测电压电流、全部 CAN 回读信号、全部 CAN 交互留存、MES 上传结果、不良原因）。
    /// 不抢焦点（WS_EX_NOACTIVATE），随鼠标移动定位并自动避开屏幕边缘。
    /// </summary>
    public class ChannelHoverBubble : Form
    {
        private const int BubbleWidth = 640;
        private const int HeaderHeight = 58;
        private const int KeyWidth = 104;
        private const int ContentPad = 14;
        private const int LineHeight = 22;
        private const int SectionHeight = 26;
        private readonly List<Row> _rows = new List<Row>();
        private string _title = string.Empty;
        private string _stateText = string.Empty;
        private Color _accent = Theme.Primary;
        private int _height = 200;

        private sealed class Row
        {
            public bool IsSection;
            public bool IsPair;
            public string Key;
            public string Value;
            public string Key2;
            public string Value2;
            public Color Color;
            public Color Color2;
            public int Height;
        }

        public ChannelHoverBubble()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Color.White;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(BubbleWidth, 200);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
                return cp;
            }
        }

        public void UpdateData(ChannelSnapshot snap, ChannelDetail detail)
        {
            _rows.Clear();
            if (snap == null) return;
            _accent = Theme.StateColor(snap.State);
            _title = Localization.Tr((string.IsNullOrEmpty(snap.Cabinet) ? "库位" : snap.Cabinet) + " · 通道 " + snap.Name
                     + (string.IsNullOrEmpty(snap.PositionCode) ? string.Empty : " · 位置码 " + snap.PositionCode));
            _stateText = snap.StateText ?? string.Empty;

            AddKv("位置", snap.SlotText + (string.IsNullOrEmpty(snap.PositionCode) ? string.Empty : " · " + snap.PositionCode), Theme.Muted);
            var stateLine = _stateText
                            + (string.IsNullOrEmpty(snap.LitText) ? string.Empty : Localization.T(" · 点亮：", " · Lit: ") + Localization.Tr(snap.LitText))
                            + (string.IsNullOrEmpty(snap.Message) ? string.Empty : " · " + Localization.Tr(snap.Message));
            AddKv("当前状态", stateLine, _accent);
            AddKv("产品条码", string.IsNullOrEmpty(snap.Sn) ? "—" : snap.Sn, string.IsNullOrEmpty(snap.Sn) ? Theme.LightText : Theme.Text);
            AddKv("配方 / 机型", (string.IsNullOrEmpty(snap.RecipeName) ? "—" : snap.RecipeName) + " / " + (string.IsNullOrEmpty(snap.Model) ? "—" : snap.Model), Theme.Text);
            AddKv("MES 工单", string.IsNullOrEmpty(snap.WorkOrder) ? "—" : snap.WorkOrder, Theme.Text);
            AddKv("当前工步", string.IsNullOrEmpty(snap.StepText) ? "—" : Localization.Tr(snap.StepText), Theme.Text);
            AddKv("运行进度", snap.DurationSeconds > 0 ? snap.Progress.ToString("0.0") + "% · " + snap.ElapsedText : Localization.T("尚未开始", "Not started"), Theme.Text);
            AddKv("温度", snap.CurrentTemp.ToString("0.0") + "℃" + (snap.TargetTemp > 0 ? Localization.T("（设定 ", "(set ") + snap.TargetTemp.ToString("0.0") + "℃)" : string.Empty), Theme.Text);

            var setV = detail == null ? 0 : detail.SetVoltage;
            var setI = detail == null ? 0 : detail.SetCurrent;
            var measured = Localization.T("实测 ", "Measured ") + (snap.HasMeasuredVoltage ? snap.MeasuredVoltage.ToString("0.00") + "V" : "—")
                           + " / " + (snap.HasMeasuredCurrent ? snap.MeasuredCurrent.ToString("0.000") + "A" : "—");
            AddKv("电源电压电流", measured + Localization.T(" · 设定 ", " · Set ") + setV.ToString("0.0") + "V / " + setI.ToString("0.00") + "A", Theme.Text);

            // CAN 回读：全部信号逐项展示（含帧 ID 与原始数据），超过 8 项时双列排布
            var signals = detail == null || detail.CanSignals == null ? new List<CanSignalValue>() : detail.CanSignals.ToList();
            if (signals.Count == 0) AddKv("CAN 回读", "暂无", Theme.LightText);
            else
            {
                AddSection(Localization.T("CAN 回读（全部 ", "CAN Readback (all ") + signals.Count + Localization.T(" 项）", ")"));
                if (signals.Count <= 8)
                {
                    foreach (var s in signals) AddKv(s.Name ?? "信号", FormatSignal(s), Theme.Text);
                }
                else
                {
                    for (var i = 0; i < signals.Count; i += 2)
                    {
                        var a = signals[i];
                        var b = i + 1 < signals.Count ? signals[i + 1] : null;
                        AddPair(a.Name ?? "信号", FormatSignal(a), b == null ? string.Empty : (b.Name ?? "信号"), b == null ? string.Empty : FormatSignal(b));
                    }
                }
            }

            // CAN 交互留存：展示全部留存记录（本次循环尚未交互时保留上次交互数据）
            var canLog = detail == null || detail.CanLog == null ? new List<string>() : detail.CanLog.ToList();
            if (canLog.Count == 0) AddKv("CAN 最近交互", "暂无交互记录", Theme.LightText);
            else
            {
                AddSection(Localization.T("CAN 交互记录（全部 ", "CAN History (all ") + canLog.Count + Localization.T(" 条）", ")"));
                for (var i = canLog.Count - 1; i >= 0; i--)
                {
                    AddKv(i == canLog.Count - 1 ? "CAN 交互" : string.Empty, Localization.Tr(canLog[i]), i == canLog.Count - 1 ? Theme.Primary : Theme.Text);
                }
            }

            AddKv("MES 上传", string.IsNullOrEmpty(snap.LastMesStatus) ? "—" : Localization.Tr(snap.LastMesStatus), Theme.Text);
            if (!string.IsNullOrEmpty(snap.FailReason)) AddKv("不良原因", Localization.Tr(snap.FailReason), Theme.Danger);

            LayoutRows();
        }

        private static string FormatSignal(CanSignalValue s)
        {
            if (s == null) return "—";
            var value = string.IsNullOrEmpty(s.ValueText) ? s.Value.ToString("0.##") : s.ValueText;
            var text = value + (string.IsNullOrEmpty(s.Unit) ? string.Empty : s.Unit);
            var meta = (s.FrameId ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(s.Raw)) meta = (meta.Length > 0 ? meta + " " : string.Empty) + s.Raw;
            if (meta.Length > 0) text += "  [" + meta + "]";
            return text;
        }

        private void AddKv(string key, string value, Color color)
        {
            _rows.Add(new Row { Key = Localization.T(key ?? string.Empty), Value = value ?? string.Empty, Color = color, Height = LineHeight });
        }

        private void AddPair(string key1, string value1, string key2, string value2)
        {
            _rows.Add(new Row
            {
                IsPair = true,
                Key = Localization.T(key1 ?? string.Empty),
                Value = value1 ?? string.Empty,
                Key2 = Localization.T(key2 ?? string.Empty),
                Value2 = value2 ?? string.Empty,
                Color = Theme.Text,
                Color2 = Theme.Text,
                Height = LineHeight
            });
        }

        private void AddSection(string title)
        {
            _rows.Add(new Row { IsSection = true, Value = Localization.Tr(title ?? string.Empty), Color = _accent, Height = SectionHeight });
        }

        private void LayoutRows()
        {
            var valueLeft = ContentPad + KeyWidth;
            var valueWidth = Math.Max(80, BubbleWidth - valueLeft - ContentPad - 4);
            var half = (BubbleWidth - ContentPad * 2 - 14) / 2;
            var cellValueWidth = half - 66 - 8;
            int total = HeaderHeight + 10;
            using (var g = CreateGraphics())
            using (var valFont = Theme.Font(10f, FontStyle.Bold))
            using (var wrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.LineLimit })
            using (var pairTrim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                foreach (var row in _rows)
                {
                    if (row.IsSection)
                    {
                        row.Height = SectionHeight;
                    }
                    else if (row.IsPair)
                    {
                        row.Height = LineHeight;
                        var h1 = g.MeasureString(row.Value, valFont, new SizeF(cellValueWidth, 1000), pairTrim).Height;
                        var h2 = g.MeasureString(row.Value2, valFont, new SizeF(cellValueWidth, 1000), pairTrim).Height;
                        row.Height = Math.Max(LineHeight, (int)Math.Ceiling(Math.Max(h1, h2)) + 4);
                    }
                    else
                    {
                        var h = g.MeasureString(row.Value, valFont, new SizeF(valueWidth, 1000), wrap).Height;
                        row.Height = Math.Max(LineHeight, (int)Math.Ceiling(h) + 2);
                    }
                    total += row.Height;
                }
            }
            _height = total + 10;
            if (Width != BubbleWidth || Height != _height) Size = new Size(BubbleWidth, _height);
            using (var path = Theme.RoundPath(new RectangleF(0, 0, Width, Height), 8f))
            {
                Region = new Region(path);
            }
            Invalidate();
        }

        public void ShowAt(Point screenPoint)
        {
            Location = ClampPoint(screenPoint);
            if (!Visible) Show();
            else BringToFront();
            Invalidate();
        }

        public void MoveTo(Point screenPoint)
        {
            var p = ClampPoint(screenPoint);
            if (Location != p) Location = p;
        }

        private Point ClampPoint(Point cursor)
        {
            var wa = Screen.FromPoint(cursor).WorkingArea;
            var x = cursor.X + 18;
            var y = cursor.Y + 18;
            if (x + Width > wa.Right) x = cursor.X - Width - 14;
            if (y + Height > wa.Bottom) y = cursor.Y - Height - 14;
            if (x < wa.Left) x = wa.Left;
            if (y < wa.Top) y = wa.Top;
            return new Point(x, y);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.White);

            // 顶部色条、标题与状态徽标
            using (var head = new SolidBrush(Theme.Alpha(_accent, 22)))
            {
                g.FillRectangle(head, 1, 1, Width - 2, HeaderHeight - 1);
            }
            using (var bar = new SolidBrush(_accent))
            {
                g.FillRectangle(bar, 1, 1, 5, HeaderHeight - 1);
            }
            using (var titleFont = Theme.Font(11.2f, FontStyle.Bold))
            using (var titleBrush = new SolidBrush(Theme.Text))
            {
                using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.DrawString(_title, titleFont, titleBrush, new RectangleF(16, 14, Width - 190, 26), trim);
                }
            }
            if (!string.IsNullOrEmpty(_stateText))
            {
                using (var stateFont = Theme.Font(10.6f, FontStyle.Bold))
                {
                    var tw = g.MeasureString(_stateText, stateFont).Width;
                    var bw = tw + 22;
                    var br = new RectangleF(Width - 14 - bw, 12, bw, 30);
                    using (var bg = new SolidBrush(_accent)) g.FillRectangle(bg, br);
                    using (var fg = new SolidBrush(Color.White))
                    using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    {
                        g.DrawString(_stateText, stateFont, fg, br, center);
                    }
                }
            }
            using (var line = new Pen(Theme.Divider, 1f))
            {
                g.DrawLine(line, 1, HeaderHeight, Width - 2, HeaderHeight);
            }

            var y = HeaderHeight + 10;
            var valueLeft = ContentPad + KeyWidth;
            var valueWidth = Math.Max(80, Width - valueLeft - ContentPad - 4);
            var half = (Width - ContentPad * 2 - 14) / 2;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (var keyFont = Theme.Font(9.4f))
            using (var valFont = Theme.Font(10f, FontStyle.Bold))
            using (var sectionFont = Theme.Font(9.8f, FontStyle.Bold))
            using (var keyBrush = new SolidBrush(Color.FromArgb(82, 96, 110)))
            using (var trimKey = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Near })
            using (var trimVal = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Near })
            using (var pairFormat = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Near })
            {
                foreach (var row in _rows)
                {
                    if (row.IsSection)
                    {
                        using (var sectionBg = new SolidBrush(Theme.Alpha(_accent, 20)))
                        {
                            g.FillRectangle(sectionBg, 1, y, Width - 2, row.Height - 2);
                        }
                        using (var sectionBrush = new SolidBrush(_accent))
                        {
                            g.DrawString(row.Value, sectionFont, sectionBrush, new RectangleF(ContentPad, y + 2, Width - ContentPad * 2, row.Height - 4), trimKey);
                        }
                    }
                    else if (row.IsPair)
                    {
                        // 左列
                        DrawCell(g, row.Key, row.Value, row.Color, ContentPad, y, half, row.Height, keyFont, valFont, keyBrush, trimKey, pairFormat);
                        // 右列
                        if (!string.IsNullOrEmpty(row.Key2) || !string.IsNullOrEmpty(row.Value2))
                        {
                            DrawCell(g, row.Key2, row.Value2, row.Color2, ContentPad + half + 14, y, half, row.Height, keyFont, valFont, keyBrush, trimKey, pairFormat);
                        }
                    }
                    else
                    {
                        if (row.Key.Length > 0)
                        {
                            g.DrawString(row.Key, keyFont, keyBrush, new RectangleF(ContentPad, y, KeyWidth, row.Height), trimKey);
                        }
                        using (var vb = new SolidBrush(row.Color))
                        {
                            g.DrawString(row.Value, valFont, vb, new RectangleF(valueLeft, y, valueWidth, row.Height), trimVal);
                        }
                    }
                    y += row.Height;
                }
            }

            // 外边框
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var border = new Pen(Theme.BorderStrong, 1.5f))
            using (var path = Theme.RoundPath(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 8f))
            {
                g.DrawPath(border, path);
            }
        }

        private static void DrawCell(Graphics g, string key, string value, Color color, float x, float y, int cellWidth, int height,
            Font keyFont, Font valFont, Brush keyBrush, StringFormat keyFormat, StringFormat valFormat)
        {
            const int cellKeyWidth = 66;
            if (!string.IsNullOrEmpty(key)) g.DrawString(key, keyFont, keyBrush, new RectangleF(x, y, cellKeyWidth, height), keyFormat);
            using (var vb = new SolidBrush(color))
            {
                g.DrawString(value, valFont, vb, new RectangleF(x + cellKeyWidth, y, cellWidth - cellKeyWidth - 4, height), valFormat);
            }
        }
    }
}
