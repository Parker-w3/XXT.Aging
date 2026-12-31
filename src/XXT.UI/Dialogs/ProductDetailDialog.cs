using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Application;
using XXT.Domain;

namespace XXT.UI.Dialogs
{
    /// <summary>
    /// 产品详细数据窗口：双击通道卡片弹出，展示产品基本数据、温度趋势图表、工艺步骤与历史测试记录，
    /// 测试过程中每秒自动刷新。
    /// </summary>
    public partial class ProductDetailDialog : Form
    {
        private readonly AppServices _services;
        private readonly int _index;
        private readonly List<StatCard> _kpis = new List<StatCard>();
        private Timer _timer;
        private ChannelDetail _detail;
        private string _stepSignature = string.Empty;
        private string _recordSignature = string.Empty;
        private string _canSignature = string.Empty;
        private int _refreshQueued;

        public ProductDetailDialog()
        {
            InitializeComponent();
            Ui.ApplyIcon(this);
            Ui.ApplyLogo(_picIcon);
            LocalizationUi.Apply(this);
            if (Localization.IsEnglish)
            {
                // 英文列头较长，微调固定列宽避免省略号
                colSetTemperature.Tag = -118; colSetTemperature.Width = 118;
                colSetVoltage.Tag = -78; colSetVoltage.Width = 78;
                colSetCurrent.Tag = -88; colSetCurrent.Width = 88;
                colLoadText.Tag = -58; colLoadText.Width = 58;
                colDurationText.Tag = -82; colDurationText.Width = 82;
                colStatus.Tag = -78; colStatus.Width = 78;
                colResultText.Tag = -66; colResultText.Width = 66;
            }
            _kpis.AddRange(new[] { statCard1, statCard2, statCard3, statCard4, statCard5, statCard6 });
            WireEvents();
        }

        public ProductDetailDialog(AppServices services, int channelIndex) : this()
        {
            _services = services;
            _index = channelIndex;

            _services.Engine.SnapshotUpdated += OnEngineSnapshot;
            _timer = new Timer { Interval = 1000 };
            _timer.Tick += delegate { RefreshData(); };
            _timer.Start();
            RefreshData();
        }

        private void WireEvents()
        {
            Ui.HookFitColumns(_gridSteps);
            Ui.HookFitColumns(_gridRecords);
            Ui.HookFitColumns(_gridCan);
            chromeButton1.Click += delegate { Close(); };
            uIButton1.Click += delegate { Close(); };
            _btnUnload.Click += delegate { Unload(); };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); }
            };
            MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && e.Y < 34) Native.DragWindow(this, this, e);
            };
            Paint += delegate(object s, PaintEventArgs e)
            {
                var g = e.Graphics;
                using (var chrome = new SolidBrush(Theme.Chrome)) g.FillRectangle(chrome, 0, 0, Width, 34);
                using (var accent = new Pen(Theme.Primary, 2f)) g.DrawLine(accent, 0, 34, Width, 34);
                using (var pen = new Pen(Theme.BorderStrong, 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            };
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _services.Engine.SnapshotUpdated -= OnEngineSnapshot;
            if (_timer != null) { _timer.Stop(); _timer.Dispose(); _timer = null; }
            base.OnFormClosed(e);
        }

        private void OnEngineSnapshot(object sender, EngineSnapshot snapshot)
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired)
                {
                    // 合并高频刷新请求，避免界面繁忙时消息队列堆积导致卡顿
                    if (System.Threading.Interlocked.Exchange(ref _refreshQueued, 1) == 1) return;
                    BeginInvoke(new Action(delegate
                    {
                        System.Threading.Interlocked.Exchange(ref _refreshQueued, 0);
                        if (!IsDisposed) RefreshData();
                    }));
                }
                else
                {
                    RefreshData();
                }
            }
            catch { System.Threading.Interlocked.Exchange(ref _refreshQueued, 0); }
        }

        private void Unload()
        {
            if (!Ui.Confirm(this, "确认将当前位置的产品下料？", "下料确认")) return;
            string error;
            if (_services.Engine.UnloadProduct(_index, out error))
            {
                Close();
            }
            else
            {
                Ui.Error(this, error ?? "下料失败。");
            }
        }

        private static string FormatDuration(int seconds)
        {
            if (seconds < 0) seconds = 0;
            var ts = TimeSpan.FromSeconds(seconds);
            return ts.TotalHours >= 1 ? string.Format("{0:00}:{1:00}:{2:00}", (int)ts.TotalHours, ts.Minutes, ts.Seconds) : string.Format("{0:00}:{1:00}", ts.Minutes, ts.Seconds);
        }

        private void RefreshData()
        {
            if (IsDisposed) return;
            var d = _services.Engine.GetChannelDetail(_index);
            if (d == null || d.Channel == null)
            {
                Close();
                return;
            }
            _detail = d;
            var ch = d.Channel;
            var stateColor = Theme.StateColor(ch.State);

            _lblSn.Text = string.IsNullOrEmpty(ch.Sn) ? Localization.T("（空位置）", "(empty slot)") : ch.Sn;
            _lblPosition.Text = Localization.T("位置 ", "Position ") + ch.Name + " · " + Localization.Tr(ch.Cabinet) + " · " + d.SlotText + Localization.T(" · 位置码 ", " · Position Code ") + d.PositionCode;
            _lblMeta.Text = Localization.T("配方：", "Recipe: ") + (string.IsNullOrEmpty(ch.RecipeName) ? "—" : ch.RecipeName)
                            + Localization.T(" · 机型：", " · Model: ") + (string.IsNullOrEmpty(ch.Model) ? "—" : ch.Model)
                            + Localization.T(" · 工单：", " · WO: ") + (string.IsNullOrEmpty(ch.WorkOrder) ? "—" : ch.WorkOrder);
            _lblState.Text = Localization.Tr(ch.StateText);
            _stateBadge.BackColor = stateColor;
            _lblTitle.Text = Localization.T("产品详细数据", "Product Detail") + (string.IsNullOrEmpty(ch.Sn) ? string.Empty : " · " + ch.Sn);
            _btnUnload.Visible = ch.State == ChannelState.Ready;

            _kpis[0].Value = ch.CurrentTemp.ToString("0.0");
            _kpis[0].Unit = "℃";
            _kpis[0].Accent = stateColor;
            _kpis[0].Subtitle = ch.TargetTemp > 0 ? Localization.T("设定 ", "Set ") + ch.TargetTemp.ToString("0.0") + "℃ ±" + d.Tolerance.ToString("0.0") : (ch.State == ChannelState.Ready ? Localization.T("已上料，等待启动", "Loaded, ready to start") : Localization.T("等待启动", "Waiting to start"));

            var hasSample = d.SampleCount > 0;
            _kpis[1].Value = hasSample ? d.MaxTemp.ToString("0.0") : "--";
            _kpis[1].Unit = "℃";
            _kpis[1].Subtitle = Localization.T("工艺上限 ", "Process limit ") + d.UpperLimit.ToString("0.0") + "℃";
            _kpis[2].Value = hasSample ? d.MinTemp.ToString("0.0") : "--";
            _kpis[2].Unit = "℃";
            _kpis[2].Subtitle = Localization.T("硬超温保护 ", "Hard over-temp ") + d.HardLimit.ToString("0.0") + "℃";
            _kpis[3].Value = hasSample ? d.AvgTemp.ToString("0.0") : "--";
            _kpis[3].Unit = "℃";
            _kpis[3].Subtitle = Localization.T("采样 ", "Samples ") + d.SampleCount;

            _kpis[4].Value = FormatDuration(ch.ElapsedSeconds);
            _kpis[4].Unit = string.Empty;
            _kpis[4].Subtitle = ch.DurationSeconds > 0 ? Localization.T("总时长 ", "Total ") + FormatDuration(ch.DurationSeconds) : Localization.T("尚未开始", "Not started");
            _kpis[5].Value = ch.Progress.ToString("0.0");
            _kpis[5].Unit = "%";
            _kpis[5].Subtitle = ch.StepCount > 0
                ? Localization.T("步骤 ", "Step ") + (Math.Min(ch.StepIndex, ch.StepCount - 1) + 1) + "/" + ch.StepCount + " " + ch.StepName
                : (string.IsNullOrEmpty(ch.Message) ? "—" : Localization.Tr(ch.Message));

            _chart.SetData(d);

            var items = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("产品条码", string.IsNullOrEmpty(ch.Sn) ? "—" : ch.Sn),
                new KeyValuePair<string, string>("位置", ch.Name + " · " + Localization.Tr(ch.Cabinet) + " · " + d.SlotText),
                new KeyValuePair<string, string>("当前状态", Localization.Tr(ch.StateText) + (string.IsNullOrEmpty(ch.LitText) ? string.Empty : " · " + Localization.Tr(ch.LitText)) + (string.IsNullOrEmpty(ch.Message) ? string.Empty : " · " + Localization.Tr(ch.Message))),
                new KeyValuePair<string, string>("配方 / 机型", (string.IsNullOrEmpty(ch.RecipeName) ? "—" : ch.RecipeName) + " / " + (string.IsNullOrEmpty(ch.Model) ? "—" : ch.Model)),
                new KeyValuePair<string, string>("MES 工单", string.IsNullOrEmpty(ch.WorkOrder) ? "—" : ch.WorkOrder),
                new KeyValuePair<string, string>("操作员", string.IsNullOrEmpty(d.Operator) ? "—" : d.Operator),
                new KeyValuePair<string, string>("开始时间", d.StartTime.HasValue ? d.StartTime.Value.ToString("yyyy-MM-dd HH:mm:ss") : "—"),
                new KeyValuePair<string, string>("当前步骤", ch.StepCount > 0 ? "(" + (Math.Min(ch.StepIndex, ch.StepCount - 1) + 1) + "/" + ch.StepCount + ") " + ch.StepName : "—"),
                new KeyValuePair<string, string>("温度设定", ch.TargetTemp > 0 ? "SV " + ch.TargetTemp.ToString("0.0") + "℃" + Localization.T(" · 允许 ±", " · Tolerance ±") + d.Tolerance.ToString("0.0") + "℃" : "—"),
                new KeyValuePair<string, string>("工艺上限 / 硬限", d.UpperLimit.ToString("0.0") + "℃ / " + d.HardLimit.ToString("0.0") + "℃"),
                new KeyValuePair<string, string>("电参数", Localization.T("设定 ", "Set ") + d.SetVoltage.ToString("0.0") + "V/" + d.SetCurrent.ToString("0.00") + "A" + Localization.T(" · 实测 ", " · Measured ")
                    + (ch.HasMeasuredVoltage ? ch.MeasuredVoltage.ToString("0.00") + "V" : "—") + "/" + (ch.HasMeasuredCurrent ? ch.MeasuredCurrent.ToString("0.000") + "A" : "—")
                    + Localization.T(" · 拉载 ", " · Load ") + (d.LoadOn ? Localization.T("开", "On") : Localization.T("关", "Off")))
            };
            _info.SetItems(items);

            // 工艺步骤（内容变化时才重新绑定，避免闪烁）
            var stepSig = string.Join("|", d.Steps.Select(s => s.Index + ":" + s.Name + ":" + s.Status + ":" + s.SetTemperature + ":" + s.SetVoltage + ":" + s.SetCurrent));
            if (stepSig != _stepSignature)
            {
                _stepSignature = stepSig;
                _gridSteps.DataSource = new BindingList<ChannelStepInfo>(new List<ChannelStepInfo>(d.Steps));
            }
            uILabel5.Text = d.Steps.Count == 0 ? Localization.T("工艺步骤", "Process Steps") : Localization.T("工艺步骤 · ", "Process Steps · ") + d.Steps.Count;

            // 历史测试记录
            var rows = d.Records.Select(r => new RecordRow
            {
                TimeText = r.EndTime.ToString("MM-dd HH:mm"),
                ResultText = DisplayNames.Of(r.Result),
                AvgText = r.AvgTemp.ToString("0.0")
            }).ToList();
            var recordSig = string.Join("|", rows.Select(r => r.TimeText + ":" + r.ResultText + ":" + r.AvgText));
            if (recordSig != _recordSignature)
            {
                _recordSignature = recordSig;
                _gridRecords.DataSource = new BindingList<RecordRow>(rows);
            }
            uILabel6.Text = rows.Count == 0 ? Localization.T("历史测试记录", "Test Records") : Localization.T("历史测试记录 · ", "Test Records · ") + rows.Count;

            // CAN 产品回读数据
            var canRows = d.CanSignals == null
                ? new List<CanRow>()
                : d.CanSignals.Select(x => new CanRow
                {
                    Name = x.Name,
                    ValueText = string.IsNullOrEmpty(x.ValueText) ? x.Value.ToString("0.##") : x.ValueText,
                    Unit = x.Unit ?? string.Empty,
                    FrameText = string.IsNullOrEmpty(x.Raw) ? (x.FrameId ?? string.Empty) : ((x.FrameId ?? string.Empty) + "  " + x.Raw),
                    TimeText = x.UpdatedAt == default(DateTime) ? "—" : x.UpdatedAt.ToString("HH:mm:ss")
                }).ToList();
            var canSig = string.Join("|", canRows.Select(x => x.Name + ":" + x.ValueText + ":" + x.Unit + ":" + x.FrameText + ":" + x.TimeText));
            if (canSig != _canSignature)
            {
                _canSignature = canSig;
                _gridCan.DataSource = new BindingList<CanRow>(canRows);
            }
            _lblCanSummary.Text = (string.IsNullOrEmpty(d.CanStatusText) ? "CAN" : d.CanStatusText)
                                  + (canRows.Count == 0 ? string.Empty : " · " + canRows.Count + Localization.T(" 个信号", " signals"));
        }

        public sealed class CanRow
        {
            public string Name { get; set; }
            public string ValueText { get; set; }
            public string Unit { get; set; }
            public string FrameText { get; set; }
            public string TimeText { get; set; }
        }

        public sealed class RecordRow
        {
            public string TimeText { get; set; }
            public string ResultText { get; set; }
            public string AvgText { get; set; }
        }
    }

    /// <summary>两列键值信息列表（基本信息卡片）。</summary>
    public class KeyValueList : Control
    {
        private readonly List<KeyValuePair<string, string>> _items = new List<KeyValuePair<string, string>>();

        public KeyValueList()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
        }

        public void SetItems(IEnumerable<KeyValuePair<string, string>> items)
        {
            _items.Clear();
            if (items != null) _items.AddRange(items);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);
            if (_items.Count == 0) return;
            float rowH = Math.Min(23f, (float)Height / _items.Count);
            using (var keyFont = Theme.Font(8.4f))
            using (var valFont = Theme.Font(8.5f, FontStyle.Bold))
            using (var keyBrush = new SolidBrush(Theme.Muted))
            using (var valBrush = new SolidBrush(Theme.Text))
            using (var line = new Pen(Theme.Divider, 1f))
            using (var trimKey = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center })
            using (var trimVal = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Far })
            {
                for (var i = 0; i < _items.Count; i++)
                {
                    var y = i * rowH + 2;
                    if (y + rowH > Height + 1) break;
                    if (i > 0) g.DrawLine(line, 0, y, Width, y);
                    g.DrawString(Localization.T(_items[i].Key), keyFont, keyBrush, new RectangleF(0, y + 1, 104, rowH - 2), trimKey);
                    g.DrawString(Localization.Tr(_items[i].Value ?? "—"), valFont, valBrush, new RectangleF(108, y + 1, Width - 108, rowH - 2), trimVal);
                }
            }
        }
    }

    /// <summary>产品温度曲线图：实测曲线 + 允许偏差带 + 设定温度线 + 硬超温保护线。</summary>
    public class ProductTempChart : Control
    {
        private ChannelDetail _detail;

        public ProductTempChart()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        public void SetData(ChannelDetail detail)
        {
            _detail = detail;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            float left = 48f, right = 14f, top = 22f, bottom = 26f;
            var plot = new RectangleF(left, top, Width - left - right, Height - top - bottom);
            if (plot.Width < 60 || plot.Height < 40) return;

            using (var frame = new Pen(Theme.Border, 1f))
            {
                g.DrawRectangle(frame, plot.X, plot.Y, plot.Width, plot.Height);
            }

            var points = _detail == null ? null : _detail.Points;
            if (points == null || points.Count == 0)
            {
                using (var font = Theme.Font(9f))
                using (var brush = new SolidBrush(Theme.LightText))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(Localization.T("暂无温度采样数据", "No temperature samples"), font, brush, plot, sf);
                }
                return;
            }

            var d = _detail;
            var target = d.Channel.TargetTemp;
            var tolerance = Math.Max(0.5, d.Tolerance);
            if (target <= 0) target = d.AvgTemp > 0 ? d.AvgTemp : 25;
            var hardLimit = d.HardLimit > target ? d.HardLimit : target + tolerance + 5;

            double lo = points.Min(p => p.Temperature);
            double hi = points.Max(p => p.Temperature);
            lo = Math.Min(lo, target - tolerance);
            hi = Math.Max(hi, target + tolerance);
            hi = Math.Max(hi, hardLimit);
            var pad = Math.Max(1.0, (hi - lo) * 0.06);
            lo -= pad;
            hi += pad;
            var span = Math.Max(0.1, hi - lo);

            Func<double, float> yOf = v => plot.Bottom - (float)((v - lo) / span) * plot.Height;

            // 允许偏差带
            var bandTop = yOf(target + tolerance);
            var bandBottom = yOf(target - tolerance);
            using (var band = new SolidBrush(Theme.Alpha(Theme.Success, 18)))
            {
                g.FillRectangle(band, plot.X + 1, bandTop, plot.Width - 1, Math.Max(1f, bandBottom - bandTop));
            }

            // 网格
            using (var grid = new Pen(Color.FromArgb(228, 233, 238), 1f))
            using (var vgrid = new Pen(Color.FromArgb(238, 242, 245), 1f))
            {
                for (var i = 1; i < 5; i++)
                {
                    var y = plot.Top + plot.Height * i / 5f;
                    g.DrawLine(grid, plot.Left, y, plot.Right, y);
                }
                for (var i = 1; i < 6; i++)
                {
                    var x = plot.Left + plot.Width * i / 6f;
                    g.DrawLine(vgrid, x, plot.Top, x, plot.Bottom);
                }
            }

            // Y 轴刻度
            using (var labelFont = Theme.Mono(8f))
            using (var labelBrush = new SolidBrush(Theme.Muted))
            using (var rightAlign = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
            {
                for (var i = 0; i <= 4; i++)
                {
                    var value = hi - span * i / 4.0;
                    var y = plot.Top + plot.Height * i / 4f;
                    g.DrawString(value.ToString("0.0"), labelFont, labelBrush, new RectangleF(0, y - 9, left - 6, 18), rightAlign);
                }
            }

            // X 轴时间
            using (var xFont = Theme.Mono(8f))
            using (var xBrush = new SolidBrush(Theme.Muted))
            {
                var t0 = points[0].Time;
                var t1 = points[points.Count - 1].Time;
                var mid = t0 + TimeSpan.FromTicks((t1 - t0).Ticks / 2);
                g.DrawString(t0.ToString("HH:mm:ss"), xFont, xBrush, plot.Left, plot.Bottom + 4);
                var midText = mid.ToString("HH:mm:ss");
                var midW = g.MeasureString(midText, xFont).Width;
                g.DrawString(midText, xFont, xBrush, plot.Left + (plot.Width - midW) / 2f, plot.Bottom + 4);
                var endText = t1.ToString("HH:mm:ss");
                var endW = g.MeasureString(endText, xFont).Width;
                g.DrawString(endText, xFont, xBrush, plot.Right - endW, plot.Bottom + 4);
            }

            // 硬超温保护线
            var hardY = yOf(hardLimit);
            if (hardY > plot.Top + 2 && hardY < plot.Bottom - 2)
            {
                using (var pen = new Pen(Theme.Danger, 1f) { DashStyle = DashStyle.Dash })
                {
                    g.DrawLine(pen, plot.Left + 1, hardY, plot.Right - 1, hardY);
                }
                DrawTag(g, Localization.T("硬限 ", "Hard limit ") + hardLimit.ToString("0.0") + "℃", Theme.Danger, plot.Right - 96, hardY - 16, plot);
            }

            // 设定温度线
            var targetY = yOf(target);
            using (var pen = new Pen(Theme.Cyan, 1.2f) { DashStyle = DashStyle.Dash })
            {
                g.DrawLine(pen, plot.Left + 1, targetY, plot.Right - 1, targetY);
            }
            DrawTag(g, Localization.T("设定 ", "Set ") + target.ToString("0.0") + "℃", Theme.Cyan, plot.Left + 6, targetY - 16, plot);

            // 实测曲线
            var n = points.Count;
            var pts = new PointF[n];
            for (var i = 0; i < n; i++)
            {
                var x = n == 1 ? plot.Left + plot.Width / 2f : plot.Left + plot.Width * i / (n - 1f);
                pts[i] = new PointF(x, yOf(points[i].Temperature));
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (n >= 2)
            {
                var polygon = new PointF[n + 2];
                Array.Copy(pts, polygon, n);
                polygon[n] = new PointF(pts[n - 1].X, plot.Bottom);
                polygon[n + 1] = new PointF(pts[0].X, plot.Bottom);
                using (var area = new LinearGradientBrush(new PointF(0, plot.Top), new PointF(0, plot.Bottom), Theme.Alpha(Theme.Primary, 46), Theme.Alpha(Theme.Primary, 4)))
                {
                    g.FillPolygon(area, polygon);
                }
                using (var line = new Pen(Theme.Primary, 2f) { LineJoin = LineJoin.Round })
                {
                    g.DrawLines(line, pts);
                }
            }
            var last = pts[n - 1];
            using (var cursor = new SolidBrush(Theme.Primary))
            using (var outline = new Pen(Color.White, 1.5f))
            {
                g.FillRectangle(cursor, last.X - 4, last.Y - 4, 8, 8);
                g.DrawRectangle(outline, last.X - 4, last.Y - 4, 8, 8);
            }
            g.SmoothingMode = SmoothingMode.None;

            // 当前值标牌
            var text = points[n - 1].Temperature.ToString("0.0") + "℃";
            using (var font = Theme.Mono(8.5f, FontStyle.Bold))
            {
                var size = g.MeasureString(text, font);
                var bw = size.Width + 12;
                var bh = size.Height + 4;
                var bx = Math.Min(Math.Max(plot.Left + 2, last.X - bw / 2f), plot.Right - bw - 2);
                var by = Math.Max(plot.Top + 2, last.Y - bh - 8);
                using (var bg = new SolidBrush(Theme.Chrome)) g.FillRectangle(bg, bx, by, bw, bh);
                using (var brush = new SolidBrush(Theme.ChromeText))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(text, font, brush, new RectangleF(bx, by, bw, bh), sf);
                }
            }
        }

        private static void DrawTag(Graphics g, string text, Color color, float x, float y, RectangleF plot)
        {
            using (var font = Theme.Font(7.4f, FontStyle.Bold))
            using (var brush = new SolidBrush(color))
            {
                var size = g.MeasureString(text, font);
                var tx = Math.Max(plot.Left + 2, Math.Min(x, plot.Right - size.Width - 2));
                var ty = Math.Max(plot.Top + 1, Math.Min(y, plot.Bottom - size.Height - 1));
                using (var bg = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
                {
                    g.FillRectangle(bg, tx - 2, ty, size.Width + 4, size.Height);
                }
                g.DrawString(text, font, brush, tx, ty);
            }
        }
    }
}
