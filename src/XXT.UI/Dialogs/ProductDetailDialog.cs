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
    public class ProductDetailDialog : Form
    {
        private readonly AppServices _services;
        private readonly int _index;
        private UILabel _lblTitle;
        private UILabel _lblSn;
        private UILabel _lblPosition;
        private UILabel _lblMeta;
        private Panel _stateBadge;
        private UILabel _lblState;
        private readonly List<StatCard> _kpis = new List<StatCard>();
        private ProductTempChart _chart;
        private KeyValueList _info;
        private UILabel _lblStepSummary;
        private UILabel _lblRecordSummary;
        private UIDataGridView _gridSteps;
        private UIDataGridView _gridRecords;
        private UIButton _btnUnload;
        private Timer _timer;
        private ChannelDetail _detail;
        private string _stepSignature = string.Empty;
        private string _recordSignature = string.Empty;

        public ProductDetailDialog(AppServices services, int channelIndex)
        {
            _services = services;
            _index = channelIndex;

            BuildUi();
            _services.Engine.SnapshotUpdated += OnEngineSnapshot;
            _timer = new Timer { Interval = 1000 };
            _timer.Tick += delegate { RefreshData(); };
            _timer.Start();
            RefreshData();
        }

        private void BuildUi()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            Size = new Size(1000, 752);
            BackColor = Theme.Bg;
            Font = Theme.Font(9.5f);
            DoubleBuffered = true;
            KeyPreview = true;
            Text = "产品详细数据";

            var top = new Panel { BackColor = Theme.Bg };
            top.SetBounds(0, 0, 1000, 752);
            Controls.Add(top);

            _lblTitle = Ui.Label("产品详细数据", 9.8f, Theme.ChromeText, true);
            _lblTitle.AutoSize = false;
            _lblTitle.BackColor = Theme.Chrome;
            _lblTitle.TextAlign = ContentAlignment.MiddleLeft;
            _lblTitle.SetBounds(16, 0, 460, 34);
            _lblTitle.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(this, this, e); };
            top.Controls.Add(_lblTitle);

            var btnClose = new ChromeButton { Kind = ChromeButtonKind.Close, Location = new Point(1000 - 44, 0), Size = new Size(44, 34) };
            btnClose.Click += delegate { Close(); };
            top.Controls.Add(btnClose);

            // 头部：条码 / 位置 / 状态
            var header = new RoundedPanel { Accent = Theme.Primary, FillColor = Theme.Card, BackColor = Theme.Card };
            header.SetBounds(16, 44, 968, 62);
            top.Controls.Add(header);

            _lblSn = new UILabel
            {
                AutoSize = false,
                BackColor = Theme.Card,
                Font = Theme.Mono(15f, FontStyle.Bold),
                ForeColor = Theme.Text,
                TextAlign = ContentAlignment.MiddleLeft,
                StyleCustomMode = true,
                Location = new Point(16, 5),
                Size = new Size(460, 28)
            };
            header.Controls.Add(_lblSn);

            _lblPosition = new UILabel
            {
                AutoSize = false,
                BackColor = Theme.Card,
                Font = Theme.Font(8.8f),
                ForeColor = Theme.Muted,
                TextAlign = ContentAlignment.MiddleLeft,
                StyleCustomMode = true,
                Location = new Point(16, 34),
                Size = new Size(392, 20)
            };
            header.Controls.Add(_lblPosition);

            _lblMeta = new UILabel
            {
                AutoSize = false,
                BackColor = Theme.Card,
                Font = Theme.Font(8.3f),
                ForeColor = Theme.Muted,
                TextAlign = ContentAlignment.MiddleRight,
                StyleCustomMode = true,
                Location = new Point(404, 34),
                Size = new Size(430, 20)
            };
            header.Controls.Add(_lblMeta);

            _stateBadge = new Panel { BackColor = Theme.Primary, Location = new Point(940 - 100, 14), Size = new Size(100, 32) };
            _lblState = new UILabel
            {
                AutoSize = false,
                BackColor = Color.Transparent,
                ForeColor = Color.White,
                Font = Theme.Font(9.6f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                StyleCustomMode = true,
                Dock = DockStyle.Fill
            };
            _stateBadge.Controls.Add(_lblState);
            header.Controls.Add(_stateBadge);

            // KPI 卡片
            var kpiTitles = new[] { "当前温度", "最高温度", "最低温度", "平均温度", "已运行时长", "测试进度" };
            var kpiAccents = new[] { Theme.Primary, Theme.Warning, Theme.Cyan, Theme.Primary, Theme.Purple, Theme.Success };
            var kpiGlyphs = new[] { "\uE945", "\uE74A", "\uE74B", "\uE9D9", "\uE916", "\uE9D2" };
            const int kpiGap = 8;
            var kpiW = (968 - kpiGap * 5) / 6;
            for (var i = 0; i < 6; i++)
            {
                var card = new StatCard { Title = kpiTitles[i], Accent = kpiAccents[i], Glyph = kpiGlyphs[i], Value = "--", Subtitle = string.Empty };
                card.SetBounds(16 + i * (kpiW + kpiGap), 114, kpiW, 96);
                top.Controls.Add(card);
                _kpis.Add(card);
            }

            // 温度曲线
            var chartCard = new RoundedPanel { Accent = Theme.Primary, FillColor = Theme.Card, BackColor = Theme.Card };
            chartCard.SetBounds(16, 218, 616, 304);
            top.Controls.Add(chartCard);
            var lblChart = Ui.Label("温度曲线", 10f, Theme.Text, true);
            lblChart.Location = new Point(16, 12);
            chartCard.Controls.Add(lblChart);
            var lblChartSub = Ui.Label("实测温度 · 设定温度 · 允许偏差带 · 硬超温保护线", 8.2f, Theme.Muted);
            lblChartSub.Location = new Point(16, 35);
            chartCard.Controls.Add(lblChartSub);
            _chart = new ProductTempChart { Location = new Point(8, 56), Size = new Size(600, 240) };
            chartCard.Controls.Add(_chart);

            // 基本信息
            var infoCard = new RoundedPanel { Accent = Theme.Cyan, FillColor = Theme.Card, BackColor = Theme.Card };
            infoCard.SetBounds(644, 218, 340, 304);
            top.Controls.Add(infoCard);
            var lblInfo = Ui.Label("基本信息", 10f, Theme.Text, true);
            lblInfo.Location = new Point(16, 12);
            infoCard.Controls.Add(lblInfo);
            var lblInfoSub = Ui.Label("产品 / 工艺 / 运行数据", 8.2f, Theme.Muted);
            lblInfoSub.Location = new Point(16, 35);
            infoCard.Controls.Add(lblInfoSub);
            _info = new KeyValueList { Location = new Point(16, 58), Size = new Size(308, 234) };
            infoCard.Controls.Add(_info);

            // 工艺步骤
            var stepCard = new RoundedPanel { Accent = Theme.Warning, FillColor = Theme.Card, BackColor = Theme.Card };
            stepCard.SetBounds(16, 534, 616, 152);
            top.Controls.Add(stepCard);
            var lblSteps = Ui.Label("工艺步骤", 10f, Theme.Text, true);
            lblSteps.Location = new Point(16, 11);
            stepCard.Controls.Add(lblSteps);
            _lblStepSummary = Ui.Label("", 8.2f, Theme.Muted);
            _lblStepSummary.Location = new Point(84, 14);
            stepCard.Controls.Add(_lblStepSummary);
            _gridSteps = new UIDataGridView { Location = new Point(10, 40), Size = new Size(596, 102) };
            Ui.StyleGrid(_gridSteps);
            _gridSteps.RowTemplate.Height = 24;
            _gridSteps.ColumnHeadersHeight = 26;
            Ui.AddColumns(_gridSteps, new[]
            {
                new ColSpec { Header = "序号", Property = "Index", Weight = 50, Fill = false },
                new ColSpec { Header = "步骤名称", Property = "Name", Weight = 100 },
                new ColSpec { Header = "设定温度(℃)", Property = "SetTemperature", Weight = 100, Fill = false, Format = "0.0" },
                new ColSpec { Header = "电压(V)", Property = "SetVoltage", Weight = 68, Fill = false, Format = "0.0" },
                new ColSpec { Header = "电流(A)", Property = "SetCurrent", Weight = 68, Fill = false, Format = "0.00" },
                new ColSpec { Header = "拉载", Property = "LoadText", Weight = 54, Fill = false },
                new ColSpec { Header = "工艺时长", Property = "DurationText", Weight = 78, Fill = false },
                new ColSpec { Header = "状态", Property = "Status", Weight = 76, Fill = false }
            });
            stepCard.Controls.Add(_gridSteps);

            // 历史测试记录
            var recordCard = new RoundedPanel { Accent = Theme.Success, FillColor = Theme.Card, BackColor = Theme.Card };
            recordCard.SetBounds(644, 534, 340, 152);
            top.Controls.Add(recordCard);
            var lblRecords = Ui.Label("历史测试记录", 10f, Theme.Text, true);
            lblRecords.Location = new Point(16, 11);
            recordCard.Controls.Add(lblRecords);
            _lblRecordSummary = Ui.Label("", 8.2f, Theme.Muted);
            _lblRecordSummary.Location = new Point(108, 14);
            recordCard.Controls.Add(_lblRecordSummary);
            _gridRecords = new UIDataGridView { Location = new Point(10, 40), Size = new Size(320, 102) };
            Ui.StyleGrid(_gridRecords);
            _gridRecords.RowTemplate.Height = 24;
            _gridRecords.ColumnHeadersHeight = 26;
            Ui.AddColumns(_gridRecords, new[]
            {
                new ColSpec { Header = "完成时间", Property = "TimeText", Weight = 128, Fill = false },
                new ColSpec { Header = "结果", Property = "ResultText", Weight = 54, Fill = false },
                new ColSpec { Header = "平均温度(℃)", Property = "AvgText", Weight = 10 }
            });
            recordCard.Controls.Add(_gridRecords);

            // 底部操作
            _btnUnload = Ui.GhostButton("下料", Theme.Warning, 96, 36, delegate { Unload(); });
            _btnUnload.Location = new Point(16, 698);
            _btnUnload.Visible = false;
            top.Controls.Add(_btnUnload);

            var lblHint = Ui.Label("数据每秒自动刷新；测试中双击卡片不会影响运行。", 8.2f, Theme.Muted);
            lblHint.AutoSize = false;
            lblHint.SetBounds(124, 704, 420, 20);
            top.Controls.Add(lblHint);

            var btnCloseBottom = Ui.Button("关闭", Theme.Primary, 104, 38, delegate { Close(); });
            btnCloseBottom.Location = new Point(1000 - 120, 696);
            top.Controls.Add(btnCloseBottom);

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
                if (InvokeRequired) BeginInvoke(new Action(RefreshData));
                else RefreshData();
            }
            catch { }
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

            _lblSn.Text = string.IsNullOrEmpty(ch.Sn) ? "（空位置）" : ch.Sn;
            _lblPosition.Text = "位置 " + ch.Name + " · " + ch.Cabinet + " · " + d.SlotText + " · 位置码 " + d.PositionCode;
            _lblMeta.Text = "配方：" + (string.IsNullOrEmpty(ch.RecipeName) ? "—" : ch.RecipeName)
                            + " · 机型：" + (string.IsNullOrEmpty(ch.Model) ? "—" : ch.Model)
                            + " · 工单：" + (string.IsNullOrEmpty(ch.WorkOrder) ? "—" : ch.WorkOrder);
            _lblState.Text = ch.StateText;
            _stateBadge.BackColor = stateColor;
            _lblTitle.Text = "产品详细数据" + (string.IsNullOrEmpty(ch.Sn) ? string.Empty : " · " + ch.Sn);
            _btnUnload.Visible = ch.State == ChannelState.Ready;

            _kpis[0].Value = ch.CurrentTemp.ToString("0.0");
            _kpis[0].Unit = "℃";
            _kpis[0].Accent = stateColor;
            _kpis[0].Subtitle = ch.TargetTemp > 0 ? "设定 " + ch.TargetTemp.ToString("0.0") + "℃ ±" + d.Tolerance.ToString("0.0") : (ch.State == ChannelState.Ready ? "已上料，等待启动" : "等待启动");

            var hasSample = d.SampleCount > 0;
            _kpis[1].Value = hasSample ? d.MaxTemp.ToString("0.0") : "--";
            _kpis[1].Unit = "℃";
            _kpis[1].Subtitle = "工艺上限 " + d.UpperLimit.ToString("0.0") + "℃";
            _kpis[2].Value = hasSample ? d.MinTemp.ToString("0.0") : "--";
            _kpis[2].Unit = "℃";
            _kpis[2].Subtitle = "硬超温保护 " + d.HardLimit.ToString("0.0") + "℃";
            _kpis[3].Value = hasSample ? d.AvgTemp.ToString("0.0") : "--";
            _kpis[3].Unit = "℃";
            _kpis[3].Subtitle = "采样 " + d.SampleCount + " 点";

            _kpis[4].Value = FormatDuration(ch.ElapsedSeconds);
            _kpis[4].Unit = string.Empty;
            _kpis[4].Subtitle = ch.DurationSeconds > 0 ? "总时长 " + FormatDuration(ch.DurationSeconds) : "尚未开始";
            _kpis[5].Value = ch.Progress.ToString("0.0");
            _kpis[5].Unit = "%";
            _kpis[5].Subtitle = ch.StepCount > 0
                ? "步骤 " + (Math.Min(ch.StepIndex, ch.StepCount - 1) + 1) + "/" + ch.StepCount + " " + ch.StepName
                : (string.IsNullOrEmpty(ch.Message) ? "—" : ch.Message);

            _chart.SetData(d);

            var items = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("产品条码", string.IsNullOrEmpty(ch.Sn) ? "—" : ch.Sn),
                new KeyValuePair<string, string>("位置", ch.Name + " · " + ch.Cabinet + " · " + d.SlotText),
                new KeyValuePair<string, string>("当前状态", ch.StateText + (string.IsNullOrEmpty(ch.Message) ? string.Empty : " · " + ch.Message)),
                new KeyValuePair<string, string>("配方 / 机型", (string.IsNullOrEmpty(ch.RecipeName) ? "—" : ch.RecipeName) + " / " + (string.IsNullOrEmpty(ch.Model) ? "—" : ch.Model)),
                new KeyValuePair<string, string>("MES 工单", string.IsNullOrEmpty(ch.WorkOrder) ? "—" : ch.WorkOrder),
                new KeyValuePair<string, string>("操作员", string.IsNullOrEmpty(d.Operator) ? "—" : d.Operator),
                new KeyValuePair<string, string>("开始时间", d.StartTime.HasValue ? d.StartTime.Value.ToString("yyyy-MM-dd HH:mm:ss") : "—"),
                new KeyValuePair<string, string>("当前步骤", ch.StepCount > 0 ? "(" + (Math.Min(ch.StepIndex, ch.StepCount - 1) + 1) + "/" + ch.StepCount + ") " + ch.StepName : "—"),
                new KeyValuePair<string, string>("温度设定", ch.TargetTemp > 0 ? "SV " + ch.TargetTemp.ToString("0.0") + "℃ · 允许 ±" + d.Tolerance.ToString("0.0") + "℃" : "—"),
                new KeyValuePair<string, string>("工艺上限 / 硬限", d.UpperLimit.ToString("0.0") + "℃ / " + d.HardLimit.ToString("0.0") + "℃"),
                new KeyValuePair<string, string>("电参数", d.SetVoltage.ToString("0.0") + "V / " + d.SetCurrent.ToString("0.00") + "A · 拉载 " + (d.LoadOn ? "开" : "关"))
            };
            _info.SetItems(items);

            // 工艺步骤（内容变化时才重新绑定，避免闪烁）
            var stepSig = string.Join("|", d.Steps.Select(s => s.Index + ":" + s.Name + ":" + s.Status + ":" + s.SetTemperature + ":" + s.SetVoltage + ":" + s.SetCurrent));
            if (stepSig != _stepSignature)
            {
                _stepSignature = stepSig;
                _gridSteps.DataSource = new BindingList<ChannelStepInfo>(new List<ChannelStepInfo>(d.Steps));
            }
            _lblStepSummary.Text = d.Steps.Count == 0 ? "暂无步骤（待启动后加载配方）" : "共 " + d.Steps.Count + " 步";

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
            _lblRecordSummary.Text = rows.Count == 0 ? "暂无历史记录" : "共 " + rows.Count + " 条";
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
                    g.DrawString(_items[i].Key, keyFont, keyBrush, new RectangleF(0, y + 1, 86, rowH - 2), trimKey);
                    g.DrawString(_items[i].Value ?? "—", valFont, valBrush, new RectangleF(88, y + 1, Width - 88, rowH - 2), trimVal);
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
                    g.DrawString("暂无温度采样数据（启动老化后实时绘制）", font, brush, plot, sf);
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
                DrawTag(g, "硬限 " + hardLimit.ToString("0.0") + "℃", Theme.Danger, plot.Right - 96, hardY - 16, plot);
            }

            // 设定温度线
            var targetY = yOf(target);
            using (var pen = new Pen(Theme.Cyan, 1.2f) { DashStyle = DashStyle.Dash })
            {
                g.DrawLine(pen, plot.Left + 1, targetY, plot.Right - 1, targetY);
            }
            DrawTag(g, "设定 " + target.ToString("0.0") + "℃", Theme.Cyan, plot.Left + 6, targetY - 16, plot);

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
