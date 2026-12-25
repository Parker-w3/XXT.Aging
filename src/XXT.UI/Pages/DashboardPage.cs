using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Application;
using XXT.Domain;
using XXT.UI.Dialogs;
using XXT.UI.Forms;

namespace XXT.UI.Pages
{
    public class DashboardPage : UserControl, IPageActivated
    {
        private readonly AppServices _services;
        private readonly User _user;
        private readonly List<StatCard> _cards = new List<StatCard>();
        private readonly List<CabinetPanel> _cabinetPanels = new List<CabinetPanel>();
        private readonly List<MenuTab> _pageTabs = new List<MenuTab>();
        private ChannelCard[] _channelCards = new ChannelCard[0];
        private Panel _statsPanel;
        private Panel _mainPanel;
        private Panel _channelsHeader;
        private Panel _channelsPanel;
        private Panel _rightPanel;
        private RoundedPanel _chartCard;
        private RoundedPanel _alarmCard;
        private TrendChart _chart;
        private AlarmFeed _alarmFeed;
        private GlyphButton _btnPrev;
        private GlyphButton _btnNext;
        private UIButton _btnScan;
        private UILabel _lblPageInfo;
        private ScanDialog _scanDialog;
        private EngineSnapshot _lastSnapshot;
        private string _layoutKey = string.Empty;
        private int _pageIndex;
        private int _pageCount;
        private bool _subscribed;
        private bool _built;

        public DashboardPage(AppServices services, User user = null)
        {
            _services = services;
            _user = user;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            BuildUi();
        }

        public int CabinetPageCount { get { return _pageCount; } }
        public int CurrentCabinetPage { get { return _pageIndex; } }

        private void BuildUi()
        {
            _statsPanel = new Panel { BackColor = Theme.Bg };
            Controls.Add(_statsPanel);

            _cards.Add(new StatCard { Title = "运行通道", Value = "0 / " + _services.Settings.ChannelCount, Accent = Theme.Primary, Glyph = "\uE945", Subtitle = "设备在线 0 / 0" });
            _cards.Add(new StatCard { Title = "今日产出", Value = "0", Unit = "只", Accent = Theme.Cyan, Glyph = "\uE8A5", Subtitle = "良品 0 · 不良 0" });
            _cards.Add(new StatCard { Title = "今日良率", Value = "0.0", Unit = "%", Accent = Theme.Success, Glyph = "\uE9D9", Subtitle = "等待首批测试完成" });
            _cards.Add(new StatCard { Title = "平均温度", Value = "25.0", Unit = "℃", Accent = Theme.Warning, Glyph = "\uE945", Subtitle = "运行通道平均温度" });
            _cards.Add(new StatCard { Title = "未确认报警", Value = "0", Unit = "条", Accent = Theme.Danger, Glyph = "\uE7BA", Subtitle = "当前无未确认报警" });
            _statsPanel.Controls.AddRange(_cards.ToArray());

            _mainPanel = new Panel { BackColor = Theme.Bg };
            Controls.Add(_mainPanel);

            // 库位分页条：库位 A / 库位 B ... 上一页 / 下一页 + 扫码上料入口
            _channelsHeader = new Panel { BackColor = Theme.Card };
            _channelsHeader.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Theme.Divider, 1f))
                {
                    e.Graphics.DrawLine(pen, 0, _channelsHeader.Height - 1, _channelsHeader.Width, _channelsHeader.Height - 1);
                }
            };
            _mainPanel.Controls.Add(_channelsHeader);

            _btnPrev = new GlyphButton { Glyph = "\uE76B", Size = new Size(28, 28) };
            _btnPrev.Click += delegate { ShowCabinetPage(_pageIndex - 1); };
            _channelsHeader.Controls.Add(_btnPrev);

            _btnNext = new GlyphButton { Glyph = "\uE76C", Size = new Size(28, 28) };
            _btnNext.Click += delegate { ShowCabinetPage(_pageIndex + 1); };
            _channelsHeader.Controls.Add(_btnNext);

            _lblPageInfo = new UILabel
            {
                AutoSize = false,
                BackColor = Theme.Card,
                Font = Theme.Font(8.4f),
                ForeColor = Theme.Muted,
                TextAlign = ContentAlignment.MiddleLeft,
                StyleCustomMode = true,
                Text = string.Empty
            };
            _channelsHeader.Controls.Add(_lblPageInfo);

            _btnScan = Ui.Button("扫码上料", Theme.Primary, 100, 28, delegate { OpenScanDialog(); });
            _channelsHeader.Controls.Add(_btnScan);

            // 通道区域：每页一个库位（不滚动），通过库位标签/翻页按钮切换
            _channelsPanel = new Panel { BackColor = Theme.Bg, AutoScroll = false };
            _mainPanel.Controls.Add(_channelsPanel);
            RebuildChannelsLayout();

            // 右侧趋势与报警
            _rightPanel = new Panel { BackColor = Theme.Bg };
            _mainPanel.Controls.Add(_rightPanel);

            _chartCard = new RoundedPanel { Accent = Theme.Primary };
            var lblChartTitle = Ui.Label("温度趋势", 10f, Theme.Text, true);
            lblChartTitle.Location = new Point(16, 12);
            var lblChartSub = Ui.Label("运行通道平均温度 (℃)", 8.2f, Theme.Muted);
            lblChartSub.Location = new Point(16, 34);
            _chart = new TrendChart();
            _chartCard.Controls.AddRange(new Control[] { lblChartTitle, lblChartSub, _chart });
            _rightPanel.Controls.Add(_chartCard);

            _alarmCard = new RoundedPanel { Accent = Theme.Warning };
            var lblAlarmTitle = Ui.Label("实时报警", 10f, Theme.Text, true);
            lblAlarmTitle.Location = new Point(16, 12);
            var lblAlarmSub = Ui.Label("按最新时间排序 · 最近 6 条", 8.2f, Theme.Muted);
            lblAlarmSub.Location = new Point(16, 34);
            _alarmFeed = new AlarmFeed();
            _alarmCard.Controls.AddRange(new Control[] { lblAlarmTitle, lblAlarmSub, _alarmFeed });
            _rightPanel.Controls.Add(_alarmCard);
            _built = true;
        }

        /// <summary>按设置重建库位与行列布局（布局未变化时直接返回）。</summary>
        private void RebuildChannelsLayout()
        {
            var settings = _services.Settings;
            var cabinets = settings.CabinetCount;
            var rows = settings.SlotRows;
            var cols = settings.SlotCols;
            var perCabinet = rows * cols;
            var key = cabinets + "x" + rows + "x" + cols;
            if (key == _layoutKey) return;
            _layoutKey = key;

            foreach (var old in _cabinetPanels)
            {
                _channelsPanel.Controls.Remove(old);
                old.Dispose();
            }
            _cabinetPanels.Clear();

            foreach (var tab in _pageTabs)
            {
                _channelsHeader.Controls.Remove(tab);
                tab.Dispose();
            }
            _pageTabs.Clear();

            var cards = new List<ChannelCard>();
            for (var cab = 0; cab < cabinets; cab++)
            {
                var letter = SettingsService.CabinetLetter(cab);
                var panel = new CabinetPanel
                {
                    Title = "库位 " + letter,
                    SlotRows = rows,
                    SlotCols = cols,
                    Summary = rows + " 行 × " + cols + " 列 · " + perCabinet + " 路"
                };
                var slotCards = new ChannelCard[perCabinet];
                for (var slot = 0; slot < perCabinet; slot++)
                {
                    var index = cab * perCabinet + slot;
                    var row = slot / cols;
                    var col = slot % cols;
                    var card = new ChannelCard
                    {
                        Data = new ChannelSnapshot
                        {
                            Index = index,
                            Name = letter + (slot + 1),
                            Cabinet = panel.Title,
                            CabinetIndex = cab,
                            Row = row,
                            Col = col,
                            PositionCode = SlotCodeParser.FormatPosition(index, rows, cols),
                            SlotText = "第 " + (row + 1) + " 行 第 " + (col + 1) + " 列",
                            State = ChannelState.Idle,
                            StateText = DisplayNames.Of(ChannelState.Idle),
                            CurrentTemp = 25.0,
                            TargetTemp = 0,
                            Message = "待机"
                        }
                    };
                    var captured = index;
                    card.CardClick += delegate { OnChannelClick(captured); };
                    card.CardDoubleClick += delegate { OnChannelDoubleClick(captured); };
                    slotCards[slot] = card;
                    panel.Controls.Add(card);
                    cards.Add(card);
                }
                panel.Cards = slotCards;
                _cabinetPanels.Add(panel);
                _channelsPanel.Controls.Add(panel);

                // 库位分页标签
                var page = cab;
                var tab = new MenuTab { Key = "cab" + cab, Text = "库位 " + letter, Height = 34, BackColor = Theme.Card };
                tab.Click += delegate { ShowCabinetPage(page); };
                _pageTabs.Add(tab);
                _channelsHeader.Controls.Add(tab);
            }
            _channelCards = cards.ToArray();
            _pageCount = cabinets;
            if (_pageIndex < 0) _pageIndex = 0;
            if (_pageIndex >= _pageCount) _pageIndex = _pageCount - 1;
            ShowCabinetPage(_pageIndex);
        }

        /// <summary>切换到指定库位页（0 起始，库位 A 为第 0 页）。</summary>
        public void ShowCabinetPage(int page)
        {
            if (_pageCount <= 0) return;
            if (page < 0) page = 0;
            if (page >= _pageCount) page = _pageCount - 1;
            _pageIndex = page;
            for (var i = 0; i < _pageTabs.Count; i++) _pageTabs[i].Active = i == page;
            for (var i = 0; i < _cabinetPanels.Count; i++) _cabinetPanels[i].Visible = i == page;
            _btnPrev.Enabled = page > 0;
            _btnNext.Enabled = page < _pageCount - 1;
            LayoutCabinets();
            UpdatePageInfo(_lastSnapshot);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (!_built) return;
            LayoutPage();
        }

        private void LayoutPage()
        {
            if (_statsPanel == null || ClientSize.Width <= 0) return;
            int w = ClientSize.Width;
            int h = ClientSize.Height;

            _statsPanel.SetBounds(0, 0, w, 100);
            var count = _cards.Count;
            const int gap = 10;
            var cardWidth = Math.Max(60, (w - gap * (count - 1)) / count);
            for (var i = 0; i < count; i++)
            {
                _cards[i].SetBounds(i * (cardWidth + gap), 0, cardWidth, 100);
            }

            _mainPanel.SetBounds(0, 110, w, Math.Max(0, h - 110));
            var rightWidth = 360;
            var leftWidth = Math.Max(120, _mainPanel.Width - rightWidth - gap);
            _channelsHeader.SetBounds(0, 0, leftWidth, 38);
            _channelsPanel.SetBounds(0, 46, leftWidth, Math.Max(120, _mainPanel.Height - 46));
            _rightPanel.SetBounds(leftWidth + gap, 0, rightWidth, _mainPanel.Height);

            LayoutChannelsHeader(leftWidth);
            LayoutCabinets();

            var chartHeight = 260;
            _chartCard.SetBounds(0, 0, rightWidth, chartHeight);
            _chart.SetBounds(8, 54, _chartCard.Width - 16, chartHeight - 64);
            _alarmCard.SetBounds(0, chartHeight + gap, rightWidth, Math.Max(130, _mainPanel.Height - chartHeight - gap));
            _alarmFeed.SetBounds(6, 56, _alarmCard.Width - 12, Math.Max(30, _alarmCard.Height - 68));
        }

        private void LayoutChannelsHeader(int leftWidth)
        {
            var x = 8;
            _btnPrev.SetBounds(x, 5, 28, 28);
            x += 30;
            foreach (var tab in _pageTabs)
            {
                tab.SetBounds(x, 2, 92, 34);
                x += 92;
            }
            _btnNext.SetBounds(x + 2, 5, 28, 28);
            x += 34;
            var scanW = 100;
            _btnScan.SetBounds(Math.Max(x + 8, leftWidth - 10 - scanW), 5, scanW, 28);
            var infoX = x + 8;
            var infoW = Math.Max(0, _btnScan.Left - 10 - infoX);
            _lblPageInfo.SetBounds(infoX, 0, infoW, 38);
        }

        /// <summary>每页只显示一个库位，铺满通道区域（不出现滚动条）。</summary>
        private void LayoutCabinets()
        {
            var w = _channelsPanel.ClientSize.Width;
            var h = _channelsPanel.ClientSize.Height;
            if (w <= 0 || h <= 0) return;
            for (var i = 0; i < _cabinetPanels.Count; i++)
            {
                var panel = _cabinetPanels[i];
                panel.SetBounds(0, 0, w, h);
                panel.Visible = i == _pageIndex;
            }
        }

        private void UpdatePageInfo(EngineSnapshot snapshot)
        {
            if (_lblPageInfo == null) return;
            var settings = _services.Settings;
            var rows = settings.SlotRows;
            var cols = settings.SlotCols;
            var text = "第 " + (_pageIndex + 1) + " / " + Math.Max(1, _pageCount) + " 页 · " + rows + " 行 × " + cols + " 列";
            if (snapshot != null && _pageIndex >= 0 && _pageIndex < _cabinetPanels.Count)
            {
                var per = rows * cols;
                var running = 0;
                var ready = 0;
                for (var i = _pageIndex * per; i < (_pageIndex + 1) * per && i < snapshot.Channels.Count; i++)
                {
                    var st = snapshot.Channels[i].State;
                    if (st == ChannelState.Running) running++;
                    else if (st == ChannelState.Ready) ready++;
                }
                text += " · 运行 " + running + " · 已上料 " + ready;
            }
            _lblPageInfo.Text = text;
        }

        public void OnActivated()
        {
            if (!_subscribed)
            {
                _services.Engine.SnapshotUpdated += OnEngineSnapshot;
                _services.Alarms.AlarmRaised += OnAlarmRaised;
                _subscribed = true;
            }
            RebuildChannelsLayout();
            if (_lastSnapshot != null) ApplySnapshot(_lastSnapshot);
            else
            {
                _cards[0].Value = "0 / " + _services.Settings.ChannelCount;
                UpdatePageInfo(null);
            }
            LayoutPage();
            LoadAlarms();
        }

        private void LoadAlarms()
        {
            try
            {
                _alarmFeed.SetItems(_services.Alarms.Query(null, null, 6));
            }
            catch { }
        }

        private void OnAlarmRaised(AlarmRecord record)
        {
            if (!IsHandleCreated || IsDisposed) return;
            try
            {
                BeginInvoke(new Action(() => { if (!IsDisposed) _alarmFeed.Prepend(record); }));
            }
            catch { }
        }

        private void OnEngineSnapshot(object sender, EngineSnapshot snapshot)
        {
            if (!IsHandleCreated || IsDisposed) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed) return;
                    // 设置页修改布局后引擎会重建通道，这里同步重建卡片
                    if (_layoutKey != _services.Settings.CabinetCount + "x" + _services.Settings.SlotRows + "x" + _services.Settings.SlotCols)
                    {
                        RebuildChannelsLayout();
                        LayoutPage();
                    }
                    ApplySnapshot(snapshot);
                }));
            }
            catch { }
        }

        private void ApplySnapshot(EngineSnapshot snapshot)
        {
            _lastSnapshot = snapshot;

            _cards[0].Value = snapshot.RunningCount + " / " + snapshot.Channels.Count;
            _cards[0].Subtitle = "设备在线 " + snapshot.OnlineDevices + " / " + snapshot.DeviceCount;

            _cards[1].Value = snapshot.TotalToday.ToString();
            _cards[1].Subtitle = "良品 " + snapshot.PassToday + " · 不良 " + snapshot.FailToday;

            _cards[2].Value = snapshot.YieldPercent.ToString("0.0");
            _cards[2].Subtitle = snapshot.TotalToday == 0 ? "等待首批测试完成" : "按判定结果实时统计";

            _cards[3].Value = snapshot.AvgTemp.ToString("0.0");
            _cards[3].Subtitle = "运行通道平均温度";

            _cards[4].Value = snapshot.UnackAlarms.ToString();
            _cards[4].Subtitle = snapshot.UnackAlarms > 0 ? "请及时确认处理" : "当前无未确认报警";

            for (var i = 0; i < _channelCards.Length && i < snapshot.Channels.Count; i++)
            {
                _channelCards[i].Data = snapshot.Channels[i];
            }

            // 更新每个库位的运行统计
            var perCabinet = Math.Max(1, _services.Settings.SlotRows * _services.Settings.SlotCols);
            for (var p = 0; p < _cabinetPanels.Count; p++)
            {
                var running = 0;
                var ready = 0;
                for (var s = 0; s < perCabinet; s++)
                {
                    var index = p * perCabinet + s;
                    if (index >= snapshot.Channels.Count) continue;
                    var st = snapshot.Channels[index].State;
                    if (st == ChannelState.Running) running++;
                    else if (st == ChannelState.Ready) ready++;
                }
                var summary = _services.Settings.SlotRows + " 行 × " + _services.Settings.SlotCols + " 列 · 运行 " + running + " / " + perCabinet;
                if (ready > 0) summary += " · 已上料 " + ready;
                _cabinetPanels[p].Summary = summary;
            }

            UpdatePageInfo(snapshot);
            _chart.SetData(snapshot.Trend);
        }

        private void OnChannelClick(int index)
        {
            var snapshot = _lastSnapshot ?? _services.Engine.CurrentSnapshot();
            if (snapshot == null)
            {
                Ui.Info(this, "尚未获取到通道状态，请稍候。");
                return;
            }
            if (index < 0 || index >= snapshot.Channels.Count) return;
            var channel = snapshot.Channels[index];
            var operatorName = _user != null ? _user.UserName : "操作员";
            switch (channel.State)
            {
                case ChannelState.Idle:
                case ChannelState.Ready:
                {
                    var recipes = _services.Recipes.GetEnabled();
                    if (recipes.Count == 0)
                    {
                        Ui.Info(this, "暂无启用的配方，请先在「配方管理」中启用配方。");
                        return;
                    }
                    var ok = _services.Engine.StartChannel(index, null, recipes[0].Id, operatorName);
                    if (!ok) Ui.Info(this, "通道启动失败：" + (_services.Engine.LastStartError ?? "请稍后重试。"));
                    break;
                }
                case ChannelState.Running:
                {
                    if (Ui.Confirm(this, "确认停止通道 " + channel.Name + "（" + channel.Sn + "）的老化测试？"))
                    {
                        _services.Engine.StopChannel(index);
                    }
                    break;
                }
                default:
                    _services.Engine.ResetChannel(index);
                    break;
            }
        }

        /// <summary>双击产品卡片：弹出该产品的详细数据窗口（基本数据 + 温度曲线 + 步骤 + 历史记录）。</summary>
        private void OnChannelDoubleClick(int index)
        {
            var snapshot = _lastSnapshot ?? _services.Engine.CurrentSnapshot();
            if (snapshot == null || index < 0 || index >= snapshot.Channels.Count) return;
            var channel = snapshot.Channels[index];
            if (channel.State == ChannelState.Idle && string.IsNullOrEmpty(channel.Sn))
            {
                Ui.Info(this, "位置 " + channel.Name + " 暂未上料，请先扫码上料后再查看产品详细数据。");
                return;
            }
            using (var dialog = new ProductDetailDialog(_services, index))
            {
                dialog.ShowDialog(FindForm());
            }
        }

        private void OpenScanDialog()
        {
            if (_scanDialog != null && !_scanDialog.IsDisposed)
            {
                _scanDialog.Activate();
                _scanDialog.BringToFront();
                return;
            }
            var operatorName = _user != null ? _user.UserName : "操作员";
            _scanDialog = new ScanDialog(_services, operatorName);
            _scanDialog.ActiveCabinetChanged += delegate
            {
                if (_scanDialog != null && !_scanDialog.IsDisposed) ShowCabinetPage(_scanDialog.ActiveCabinet);
            };
            _scanDialog.FormClosed += delegate { _scanDialog = null; };
            var owner = FindForm();
            if (owner != null) _scanDialog.Show(owner);
            else _scanDialog.Show();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_subscribed)
                {
                    _services.Engine.SnapshotUpdated -= OnEngineSnapshot;
                    _services.Alarms.AlarmRaised -= OnAlarmRaised;
                    _subscribed = false;
                }
                if (_scanDialog != null && !_scanDialog.IsDisposed)
                {
                    try { _scanDialog.Close(); _scanDialog.Dispose(); } catch { }
                    _scanDialog = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
