using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Application;
using XXT.Domain;
using XXT.UI.Dialogs;
using XXT.UI.Forms;

namespace XXT.UI.Pages
{
    public partial class DashboardPage : UserControl, IPageActivated
    {
        private readonly AppServices _services;
        private readonly User _user;
        private readonly List<StatCard> _cards = new List<StatCard>();
        private readonly List<CabinetPanel> _cabinetPanels = new List<CabinetPanel>();
        private readonly List<MenuTab> _pageTabs = new List<MenuTab>();
        private ChannelCard[] _channelCards = new ChannelCard[0];
        private ChannelHoverBubble _bubble;
        private int _bubbleIndex = -1;
        private int[] _readyByCabinet = new int[0];
        private int[] _runningByCabinet = new int[0];
        private int[] _pausedByCabinet = new int[0];
        private readonly List<Recipe> _comboRecipes = new List<Recipe>();
        private bool _updatingRecipeCombo;
        private EngineSnapshot _lastSnapshot;
        private string _layoutKey = string.Empty;
        private int _pageIndex;
        private int _pageCount;
        private bool _subscribed;
        private bool _built;

        public DashboardPage()
        {
            InitializeComponent();
            LocalizationUi.Apply(this);
            _cards.AddRange(new[] { statCard1, statCard2, statCard3, statCard4, statCard5 });
            WireEvents();
        }

        public DashboardPage(AppServices services, User user) : this()
        {
            _services = services;
            _user = user;
            DoubleBuffered = true;
            RebuildChannelsLayout();
            _built = true;
        }

        private void WireEvents()
        {
            _channelsHeader.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Theme.Divider, 1f))
                {
                    e.Graphics.DrawLine(pen, 0, _channelsHeader.Height - 1, _channelsHeader.Width, _channelsHeader.Height - 1);
                }
            };
            _btnPrev.Click += delegate { ShowCabinetPage(_pageIndex - 1); };
            _btnNext.Click += delegate { ShowCabinetPage(_pageIndex + 1); };
            _btnStartCabinet.Click += delegate { HideChannelBubble(); StartCabinetAt(_pageIndex); };
            _btnPauseCabinet.Click += delegate { HideChannelBubble(); TogglePauseCabinetAt(_pageIndex); };
            _btnStopCabinet.Click += delegate { HideChannelBubble(); StopCabinetAt(_pageIndex); };
            _cmbCabinetRecipe.SelectedIndexChanged += OnRecipeComboChanged;
            _scanBox.Box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                e.Handled = true;
                SubmitScan();
            };
            _scanBox.Box.MouseDown += delegate { HideChannelBubble(); };
            EventHandler focusScan = delegate { FocusScan(); };
            _scanCard.Click += focusScan;
            uILabel1.Click += focusScan;
            _lblScanHint.Click += focusScan;
            _lblScanStatus.Click += focusScan;
            _lblScanTarget.Click += focusScan;
            _lblScanLast.Click += focusScan;
        }

        public int CabinetPageCount { get { return _pageCount; } }
        public int CurrentCabinetPage { get { return _pageIndex; } }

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
                    Title = Localization.T("库位", "Cabinet") + " " + letter,
                    SlotRows = rows,
                    SlotCols = cols,
                    Summary = Localization.T("运行 ", "Run ") + "0 / " + perCabinet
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
                            SlotText = "第 " + (row + 1) + " 行 " + "第 " + (col + 1) + " 列",
                            State = ChannelState.Idle,
                            StateText = DisplayNames.Of(ChannelState.Idle),
                            CurrentTemp = 25.0,
                            TargetTemp = 0,
                            Message = "待机"
                        }
                    };
                    var captured = index;
                    card.CardLeftClick += delegate { HideChannelBubble(); OpenChannelDetail(captured); };
                    card.CardRightClick += delegate(object s, MouseEventArgs e) { OnChannelRightClick(captured, card, e); };
                    card.MouseEnter += delegate { ShowChannelBubble(captured, Control.MousePosition); };
                    card.MouseMove += delegate { MoveChannelBubble(); };
                    card.MouseLeave += delegate { HideChannelBubble(); };
                    slotCards[slot] = card;
                    panel.Controls.Add(card);
                    cards.Add(card);
                }
                panel.Cards = slotCards;
                _cabinetPanels.Add(panel);
                _channelsPanel.Controls.Add(panel);

                // 库位分页标签
                var page = cab;
                var tab = new MenuTab { Key = "cab" + cab, Text = Localization.T("库位", "Cabinet") + " " + letter, Height = 34, BackColor = Theme.Card };
                tab.Click += delegate { ShowCabinetPage(page); };
                _pageTabs.Add(tab);
                _channelsHeader.Controls.Add(tab);
            }
            _channelCards = cards.ToArray();
            _pageCount = cabinets;
            _readyByCabinet = new int[cabinets];
            _runningByCabinet = new int[cabinets];
            _pausedByCabinet = new int[cabinets];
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
            if (_services != null)
            {
                _services.Scan.SetActiveCabinet(page);
                SyncRecipeComboSelection();
                RefreshScanCard();
            }
            UpdateCabinetButtons();
            LayoutCabinets();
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
            _channelsHeader.SetBounds(0, 0, leftWidth, 46);
            _channelsPanel.SetBounds(0, 54, leftWidth, Math.Max(120, _mainPanel.Height - 54));
            _rightPanel.SetBounds(leftWidth + gap, 0, rightWidth, _mainPanel.Height);

            LayoutChannelsHeader(leftWidth);
            LayoutCabinets();

            var scanHeight = 260;
            _scanCard.SetBounds(0, 0, rightWidth, scanHeight);
            uILabel1.SetBounds(16, 10, 200, 22);
            _lblScanHint.SetBounds(16, 33, rightWidth - 28, 18);
            _scanBox.SetBounds(12, 56, rightWidth - 24, 44);
            _lblScanStatus.SetBounds(14, 106, rightWidth - 28, 62);
            _lblScanTarget.SetBounds(14, 170, rightWidth - 28, 22);
            _lblScanLast.SetBounds(14, 194, rightWidth - 28, 52);
            _alarmCard.SetBounds(0, scanHeight + gap, rightWidth, Math.Max(130, _mainPanel.Height - scanHeight - gap));
            _logFeed.SetBounds(6, 46, _alarmCard.Width - 12, Math.Max(30, _alarmCard.Height - 58));
        }

        private void LayoutChannelsHeader(int leftWidth)
        {
            var x = 8;
            _btnPrev.SetBounds(x, 9, 28, 28);
            x += 30;
            foreach (var tab in _pageTabs)
            {
                tab.SetBounds(x, 6, 92, 34);
                x += 92;
            }
            _btnNext.SetBounds(x + 2, 9, 28, 28);
            x += 34;

            // 右侧：配方选择 + 暂停 / 停止 / 启动（启动在最右边）
            const int gap = 8;
            const int actionH = 36;
            const int actionY = 5;
            var avail = Math.Max(200, leftWidth - 10 - (x + 8));
            const int recipeMin = 190;
            var actionW = Math.Min(132, Math.Max(84, (avail - recipeMin - gap * 2) / 3));
            var startX = leftWidth - 10 - actionW;
            _btnStartCabinet.SetBounds(startX, actionY, actionW, actionH);
            var stopX = startX - gap - actionW;
            _btnStopCabinet.SetBounds(stopX, actionY, actionW, actionH);
            var pauseX = stopX - gap - actionW;
            _btnPauseCabinet.SetBounds(pauseX, actionY, actionW, actionH);

            var recipeLeft = x + 8;
            var recipeRight = pauseX - 12;
            var recipeLabelW = Localization.IsEnglish ? 52 : 38;
            _lblRecipe.SetBounds(recipeLeft, 13, recipeLabelW, 20);
            var comboX = recipeLeft + recipeLabelW + 2;
            var comboW = Math.Max(90, Math.Min(360, recipeRight - comboX));
            _cmbCabinetRecipe.SetBounds(comboX, 7, comboW, 32);
        }

        /// <summary>按当前库位运行状态刷新「启动 / 暂停(继续) / 停止」按钮：启动后启动变灰、暂停与停止变亮。</summary>
        private void UpdateCabinetButtons()
        {
            var p = _pageIndex;
            var ready = p >= 0 && p < _readyByCabinet.Length ? _readyByCabinet[p] : 0;
            var running = p >= 0 && p < _runningByCabinet.Length ? _runningByCabinet[p] : 0;
            var paused = p >= 0 && p < _pausedByCabinet.Length ? _pausedByCabinet[p] : 0;
            var active = running + paused;
            _btnStartCabinet.Enabled = ready > 0 && active == 0;
            _btnPauseCabinet.Enabled = active > 0;
            _btnStopCabinet.Enabled = active > 0;

            var resumeMode = active > 0 && running == 0;
            _btnPauseCabinet.Text = Localization.T(resumeMode ? "继续" : "暂停", resumeMode ? "Resume" : "Pause");
            _btnStartCabinet.Text = Localization.T("启动", "Start");
            _btnStopCabinet.Text = Localization.T("停止", "Stop");
            if (resumeMode)
            {
                _btnPauseCabinet.FillColor = System.Drawing.Color.FromArgb(21, 101, 192);
                _btnPauseCabinet.FillHoverColor = System.Drawing.Color.FromArgb(45, 123, 208);
                _btnPauseCabinet.FillPressColor = System.Drawing.Color.FromArgb(15, 80, 155);
                _btnPauseCabinet.FillSelectedColor = System.Drawing.Color.FromArgb(21, 101, 192);
                _btnPauseCabinet.RectColor = System.Drawing.Color.FromArgb(13, 71, 138);
            }
            else
            {
                _btnPauseCabinet.FillColor = System.Drawing.Color.FromArgb(217, 119, 6);
                _btnPauseCabinet.FillHoverColor = System.Drawing.Color.FromArgb(232, 135, 24);
                _btnPauseCabinet.FillPressColor = System.Drawing.Color.FromArgb(180, 95, 4);
                _btnPauseCabinet.FillSelectedColor = System.Drawing.Color.FromArgb(217, 119, 6);
                _btnPauseCabinet.RectColor = System.Drawing.Color.FromArgb(168, 90, 4);
            }
            _btnPauseCabinet.Invalidate();
        }

        /// <summary>每页只显示一个库位，所有通道在可视区域内均分铺满，任何通道数量都不出现滚动条。</summary>
        private void LayoutCabinets()
        {
            var w = _channelsPanel.ClientSize.Width;
            var h = _channelsPanel.ClientSize.Height;
            if (w <= 0 || h <= 0) return;
            _channelsPanel.AutoScroll = false;
            for (var i = 0; i < _cabinetPanels.Count; i++)
            {
                var panel = _cabinetPanels[i];
                panel.SetBounds(0, 0, w, h);
                panel.Visible = i == _pageIndex;
            }
        }

        public void OnActivated()
        {
            if (!_subscribed)
            {
                _services.Engine.SnapshotUpdated += OnEngineSnapshot;
                _services.Scan.Changed += OnScanChanged;
                _subscribed = true;
            }
            RebuildChannelsLayout();
            RefreshRecipeCombo();
            if (_lastSnapshot != null) ApplySnapshot(_lastSnapshot);
            else
            {
                _cards[0].Value = "0 / " + _services.Settings.ChannelCount;
                UpdateCabinetButtons();
                try { _logFeed.SetItems(_services.Engine.CurrentSnapshot().RecentRunLogs); } catch { }
            }
            LayoutPage();
            RefreshScanCard();
            FocusScan();
        }

        private void OnScanChanged(object sender, EventArgs e)
        {
            RunOnUi(delegate
            {
                if (IsDisposed) return;
                RefreshScanCard();
                var cab = _services.Scan.ActiveCabinet;
                if (cab >= 0 && cab < _pageCount && cab != _pageIndex) ShowCabinetPage(cab);
            });
        }

        private void RunOnUi(Action action)
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch { }
        }

        private void FocusScan()
        {
            if (IsDisposed || !Visible || _scanBox == null) return;
            try
            {
                _scanBox.Box.Focus();
                _scanBox.Box.SelectAll();
            }
            catch { }
        }

        private void SubmitScan()
        {
            var value = _scanBox.Value;
            if (value.Length == 0) { FocusScan(); return; }
            var operatorName = _user != null ? _user.UserName : Localization.T("操作员", "Operator");
            string message;
            _services.Scan.ScanAuto(value, operatorName, _pageIndex, out message);
            _scanBox.Text = string.Empty;
            RefreshScanCard();
            RefreshNow();
            FocusScan();
        }

        private void RefreshScanCard()
        {
            if (_services == null || _lblScanStatus == null || IsDisposed) return;
            var scan = _services.Scan;
            var waiting = scan.WaitingForProduct;
            var ok = scan.LastSuccess;
            _lblScanStatus.Text = string.IsNullOrEmpty(scan.LastMessage) ? Localization.T("等待扫码…", "Waiting for scan...") : Localization.Tr(scan.LastMessage);
            _lblScanStatus.ForeColor = !ok ? Theme.Danger : (waiting ? Theme.Primary : (scan.LastMessage ?? string.Empty).Contains("成功") ? Theme.Success : Theme.Primary);
            var recipeName = _services.Engine.GetCabinetRecipeName(_pageIndex);
            var letter = SettingsService.CabinetLetter(_pageIndex);
            var target = waiting
                ? Localization.T("目标：", "Target: ") + Localization.Tr(scan.DescribeSlot(scan.PendingIndex)) + " (" + (scan.PendingCode ?? string.Empty) + ")"
                : Localization.T("当前配方：", "Current recipe: ") + (string.IsNullOrEmpty(recipeName) ? "—" : recipeName);
            _lblScanTarget.Text = Localization.T("库位 ", "Cabinet ") + letter + " · " + target;
            var logs = scan.Log;
            if (logs == null || logs.Count == 0) _lblScanLast.Text = Localization.T("最近扫码：暂无", "Recent scans: none");
            else
            {
                var lines = new List<string>();
                for (var i = 0; i < logs.Count && i < 2; i++)
                {
                    var l = logs[i];
                    lines.Add(l.TimeText + "  " + Localization.Tr(l.Message));
                }
                _lblScanLast.Text = Localization.T("最近扫码：\n", "Recent scans:\n") + string.Join("\n", lines.ToArray());
            }
        }

        private void RefreshRecipeCombo()
        {
            if (_services == null || _cmbCabinetRecipe == null) return;
            _updatingRecipeCombo = true;
            try
            {
                _comboRecipes.Clear();
                _comboRecipes.AddRange(_services.Recipes.GetEnabled());
                _cmbCabinetRecipe.Items.Clear();
                foreach (var r in _comboRecipes) _cmbCabinetRecipe.Items.Add(r.Name);
                _updatingRecipeCombo = false;
                SyncRecipeComboSelection();
            }
            finally { _updatingRecipeCombo = false; }
        }

        private void SyncRecipeComboSelection()
        {
            if (_services == null || _cmbCabinetRecipe == null || _comboRecipes.Count == 0) return;
            var id = _services.Engine.GetCabinetRecipeId(_pageIndex);
            var idx = _comboRecipes.FindIndex(r => r.Id == id);
            if (idx < 0) idx = 0;
            if (_cmbCabinetRecipe.SelectedIndex == idx) return;
            _updatingRecipeCombo = true;
            try { _cmbCabinetRecipe.SelectedIndex = idx; }
            finally { _updatingRecipeCombo = false; }
        }

        private void OnRecipeComboChanged(object sender, EventArgs e)
        {
            if (_updatingRecipeCombo || _services == null) return;
            var idx = _cmbCabinetRecipe.SelectedIndex;
            if (idx < 0 || idx >= _comboRecipes.Count) return;
            string error;
            if (!_services.Engine.SetCabinetRecipe(_pageIndex, _comboRecipes[idx].Id, out error))
            {
                Ui.Error(this, error ?? "选择配方失败。");
                SyncRecipeComboSelection();
                return;
            }
            RefreshNow();
            RefreshScanCard();
            FocusScan();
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
            _cards[0].Subtitle = Localization.T("设备在线 ", "Online ") + snapshot.OnlineDevices + " / " + snapshot.DeviceCount;

            _cards[1].Value = snapshot.TotalToday.ToString();
            _cards[1].Subtitle = Localization.T("良品 ", "Pass ") + snapshot.PassToday + " · " + Localization.T("不良 ", "Fail ") + snapshot.FailToday;

            _cards[2].Value = snapshot.YieldPercent.ToString("0.0");
            _cards[2].Subtitle = string.Empty;

            _cards[3].Value = snapshot.AvgTemp.ToString("0.0");
            _cards[3].Subtitle = string.Empty;

            _cards[4].Value = snapshot.UnackAlarms.ToString();
            _cards[4].Subtitle = string.Empty;

            for (var i = 0; i < _channelCards.Length && i < snapshot.Channels.Count; i++)
            {
                _channelCards[i].Data = snapshot.Channels[i];
            }

            // 更新每个库位的运行统计（运行 / 暂停 / 待启动）
            var perCabinet = Math.Max(1, _services.Settings.SlotRows * _services.Settings.SlotCols);
            if (_readyByCabinet.Length != _cabinetPanels.Count)
            {
                _readyByCabinet = new int[_cabinetPanels.Count];
                _runningByCabinet = new int[_cabinetPanels.Count];
                _pausedByCabinet = new int[_cabinetPanels.Count];
            }
            for (var p = 0; p < _cabinetPanels.Count; p++)
            {
                var running = 0;
                var paused = 0;
                var ready = 0;
                var starting = 0;
                for (var s = 0; s < perCabinet; s++)
                {
                    var index = p * perCabinet + s;
                    if (index >= snapshot.Channels.Count) continue;
                    var ch = snapshot.Channels[index];
                    if (ch.State == ChannelState.Running)
                    {
                        running++;
                        if (ch.PowerStarting) starting++;
                    }
                    else if (ch.State == ChannelState.Paused) paused++;
                    else if (ch.State == ChannelState.Ready) ready++;
                }
                _readyByCabinet[p] = ready;
                _runningByCabinet[p] = running;
                _pausedByCabinet[p] = paused;
                var summary = Localization.T("运行 ", "Run ") + running + " / " + perCabinet;
                if (paused > 0) summary += " · " + Localization.T("暂停 ", "Paused ") + paused;
                if (starting > 0) summary += " · " + Localization.T("启动中 ", "Starting ") + starting;
                if (ready > 0) summary += " · " + Localization.T("待启动 ", "Ready ") + ready;
                _cabinetPanels[p].Summary = summary;
                _cabinetPanels[p].CanStart = ready > 0 && running + paused == 0;
            }
            UpdateCabinetButtons();
            SyncRecipeComboSelection();
            RefreshChannelBubble();
            _logFeed.SetItems(snapshot.RecentRunLogs);
        }

        /// <summary>启动当前库位所有已扫码上料（有条码）的通道（启动前二次确认，防误触）。</summary>
        private void StartCabinetAt(int cabinetIndex)
        {
            var recipeId = _services.Engine.GetCabinetRecipeId(cabinetIndex);
            if (recipeId <= 0)
            {
                Ui.Info(this, "当前库位未选择配方，请先选择启用配方。");
                return;
            }
            var letter = SettingsService.CabinetLetter(cabinetIndex);
            var readyCount = 0;
            var snapshot = _lastSnapshot;
            if (snapshot != null)
            {
                foreach (var ch in snapshot.Channels)
                {
                    if (ch.CabinetIndex == cabinetIndex && ch.State == ChannelState.Ready) readyCount++;
                }
            }
            if (readyCount == 0)
            {
                Ui.Info(this, "库位 " + letter + " 当前没有已扫码上料、等待启动的通道。");
                return;
            }
            var recipeName = _services.Engine.GetCabinetRecipeName(cabinetIndex);
            var confirmText = "确认启动库位 " + letter + " 的老化测试？\n\n"
                              + "待启动通道：" + readyCount + " 个\n"
                              + "使用配方：" + (string.IsNullOrEmpty(recipeName) ? "—" : recipeName) + "\n\n"
                              + "启动后通道将上电并按配方开始计时，温度/电压/电流越限或通讯失败将判为不良。";
            if (!Ui.Confirm(this, confirmText, "启动确认")) return;
            var operatorName = _user != null ? _user.UserName : Localization.T("操作员", "Operator");
            int started;
            string error;
            var ok = _services.Engine.StartCabinet(cabinetIndex, recipeId, operatorName, out started, out error);
            if (cabinetIndex >= 0 && cabinetIndex < _pageCount) ShowCabinetPage(cabinetIndex);
            if (!ok)
            {
                Ui.Info(this, string.IsNullOrEmpty(error) ? "库位启动失败。" : error);
                return;
            }
            if (!string.IsNullOrEmpty(error)) Ui.Info(this, "库位 " + letter + " 已启动 " + started + " 个通道；" + error);
            RefreshNow();
        }

        /// <summary>暂停 / 继续当前库位：有暂停中的通道时点击 = 继续；否则暂停全部运行中通道。</summary>
        private void TogglePauseCabinetAt(int cabinetIndex)
        {
            var letter = SettingsService.CabinetLetter(cabinetIndex);
            var snapshot = _lastSnapshot;
            var paused = 0;
            var running = 0;
            if (snapshot != null)
            {
                foreach (var ch in snapshot.Channels)
                {
                    if (ch.CabinetIndex != cabinetIndex) continue;
                    if (ch.State == ChannelState.Paused) paused++;
                    else if (ch.State == ChannelState.Running) running++;
                }
            }
            if (paused > 0 && running == 0)
            {
                int resumed;
                _services.Engine.ResumeCabinet(cabinetIndex, out resumed);
                if (resumed > 0) Ui.Info(this, "库位 " + letter + " 已继续运行 " + resumed + " 个通道。");
            }
            else if (running > 0)
            {
                int pausedCount;
                _services.Engine.PauseCabinet(cabinetIndex, out pausedCount);
                if (pausedCount > 0) Ui.Info(this, "库位 " + letter + " 已暂停 " + pausedCount + " 个通道（计时冻结）。");
            }
            else
            {
                Ui.Info(this, "库位 " + letter + " 当前没有运行中的通道。");
            }
            RefreshNow();
        }

        /// <summary>停止当前库位全部运行/暂停/故障通道（需确认）。</summary>
        private void StopCabinetAt(int cabinetIndex)
        {
            var letter = SettingsService.CabinetLetter(cabinetIndex);
            if (!Ui.Confirm(this, "确认停止库位 " + letter + " 的全部运行/暂停通道？未完成的测试将中止，不会生成良品记录。", "停止库位确认")) return;
            string error;
            var stopped = _services.Engine.StopCabinet(cabinetIndex, out error);
            if (stopped > 0) Ui.Info(this, "库位 " + letter + " 已停止 " + stopped + " 个通道。");
            else Ui.Info(this, error ?? "当前没有运行或暂停的通道。");
            RefreshNow();
        }

        private void OpenChannelDetail(int index)
        {
            using (var dialog = new ProductDetailDialog(_services, index))
            {
                dialog.ShowDialog(FindForm());
            }
        }

        /// <summary>单击右键：通道操作菜单（清除不良、无产品/禁用/启用、手动上传 MES 等）。</summary>
        private void OnChannelRightClick(int index, ChannelCard card, MouseEventArgs e)
        {
            HideChannelBubble();
            var snapshot = _lastSnapshot ?? _services.Engine.CurrentSnapshot();
            if (snapshot == null || index < 0 || index >= snapshot.Channels.Count) return;
            var ch = snapshot.Channels[index];
            var menu = new ContextMenuStrip
            {
                Font = Theme.Font(9.2f),
                ShowImageMargin = false,
                RenderMode = ToolStripRenderMode.System
            };
            menu.Items.Add(Localization.T("查看详细数据"), null, delegate { OpenChannelDetail(index); });
            menu.Items.Add(new ToolStripSeparator());
            var startItem = new ToolStripMenuItem(Localization.T("启动测试"), null, delegate { StartSingleChannel(index); });
            startItem.Enabled = ch.State == ChannelState.Idle || ch.State == ChannelState.Ready;
            menu.Items.Add(startItem);
            var pauseItem = new ToolStripMenuItem(Localization.T("暂停测试"), null, delegate { PauseSingleChannel(index); });
            pauseItem.Enabled = ch.State == ChannelState.Running;
            menu.Items.Add(pauseItem);
            var resumeItem = new ToolStripMenuItem(Localization.T("继续测试"), null, delegate { ResumeSingleChannel(index); });
            resumeItem.Enabled = ch.State == ChannelState.Paused;
            menu.Items.Add(resumeItem);
            var stopItem = new ToolStripMenuItem(Localization.T("停止测试"), null, delegate { StopSingleChannel(index, ch); });
            stopItem.Enabled = ch.State == ChannelState.Running || ch.State == ChannelState.Paused;
            menu.Items.Add(stopItem);
            var resetItem = new ToolStripMenuItem(Localization.T("复位通道"), null, delegate { ResetSingleChannel(index); });
            resetItem.Enabled = ch.State == ChannelState.Pass || ch.State == ChannelState.Fault;
            menu.Items.Add(resetItem);
            var unloadItem = new ToolStripMenuItem(Localization.T("下料"), null, delegate { UnloadSingleChannel(index); });
            unloadItem.Enabled = ch.State == ChannelState.Ready;
            menu.Items.Add(unloadItem);
            menu.Items.Add(new ToolStripSeparator());
            var clearOne = new ToolStripMenuItem(Localization.T("清除单个不良"), null, delegate { ClearSingleFail(index); });
            clearOne.Enabled = ch.State == ChannelState.Fail;
            menu.Items.Add(clearOne);
            var anyFail = snapshot.Channels.Any(c => c.State == ChannelState.Fail);
            var clearAll = new ToolStripMenuItem(Localization.T("清除所有不良"), null, delegate { ClearAllFail(); });
            clearAll.Enabled = anyFail;
            menu.Items.Add(clearAll);
            menu.Items.Add(new ToolStripSeparator());
            var noProduct = new ToolStripMenuItem(Localization.T("设置当前位置无产品"), null, delegate { SetNoProduct(index, ch); });
            noProduct.Enabled = ch.State != ChannelState.Running && ch.State != ChannelState.Paused && ch.State != ChannelState.NoProduct;
            menu.Items.Add(noProduct);
            var disable = new ToolStripMenuItem(Localization.T("位置禁用"), null, delegate { SetDisabled(index, ch); });
            disable.Enabled = ch.State != ChannelState.Running && ch.State != ChannelState.Paused && ch.State != ChannelState.Disabled;
            menu.Items.Add(disable);
            var enable = new ToolStripMenuItem(Localization.T("位置启用"), null, delegate { EnableChannel(index); });
            enable.Enabled = ch.State == ChannelState.NoProduct || ch.State == ChannelState.Disabled;
            menu.Items.Add(enable);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Localization.T("手动上传 MES"), null, delegate { ManualUploadMes(index); });
            menu.Show(card, e.Location);
        }

        private void RefreshNow()
        {
            try { ApplySnapshot(_services.Engine.CurrentSnapshot()); } catch { }
        }

        private void StartSingleChannel(int index)
        {
            var snapshot = _lastSnapshot;
            var name = index >= 0 && snapshot != null && index < snapshot.Channels.Count ? snapshot.Channels[index].Name : ("#" + (index + 1));
            if (!Ui.Confirm(this, "确认启动通道 " + name + " 的老化测试？\n\n启动后将上电并按当前库位配方开始计时。", "启动确认")) return;
            var operatorName = _user != null ? _user.UserName : Localization.T("操作员", "Operator");
            if (!_services.Engine.StartChannel(index, null, 0, operatorName))
            {
                Ui.Info(this, "通道启动失败：" + (_services.Engine.LastStartError ?? "请稍后重试。"));
            }
            RefreshNow();
        }

        private void StopSingleChannel(int index, ChannelSnapshot ch)
        {
            if (Ui.Confirm(this, "确认停止通道 " + ch.Name + "（" + ch.Sn + "）的老化测试？"))
            {
                _services.Engine.StopChannel(index);
                RefreshNow();
            }
        }

        private void PauseSingleChannel(int index)
        {
            _services.Engine.PauseChannel(index);
            RefreshNow();
        }

        private void ResumeSingleChannel(int index)
        {
            _services.Engine.ResumeChannel(index);
            RefreshNow();
        }

        private void ResetSingleChannel(int index)
        {
            _services.Engine.ResetChannel(index);
            RefreshNow();
        }

        private void UnloadSingleChannel(int index)
        {
            if (!Ui.Confirm(this, "确认将当前位置的产品下料？", "下料确认")) return;
            string error;
            if (!_services.Engine.UnloadProduct(index, out error)) Ui.Error(this, error ?? "下料失败。");
            RefreshNow();
        }

        private void ClearSingleFail(int index)
        {
            string error;
            if (_services.Engine.ClearFailChannel(index, out error)) Ui.Info(this, "已清除该通道不良状态。");
            else Ui.Info(this, error ?? "清除失败。");
            RefreshNow();
        }

        private void ClearAllFail()
        {
            if (!Ui.Confirm(this, "确认清除所有通道的不良状态？（测试记录不会被删除）")) return;
            string error;
            var count = _services.Engine.ClearAllFail(out error);
            if (count > 0) Ui.Info(this, "已清除 " + count + " 个不良通道。");
            else Ui.Info(this, error ?? "当前没有不良通道。");
            RefreshNow();
        }

        private void SetNoProduct(int index, ChannelSnapshot ch)
        {
            if (ch.State != ChannelState.Idle && !Ui.Confirm(this, "确认把位置 " + ch.Name + " 设置为「无产品」？当前状态与条码将被清除。")) return;
            string error;
            if (!_services.Engine.SetNoProduct(index, out error)) Ui.Error(this, error ?? "设置失败。");
            RefreshNow();
        }

        private void SetDisabled(int index, ChannelSnapshot ch)
        {
            if (ch.State != ChannelState.Idle && !Ui.Confirm(this, "确认禁用位置 " + ch.Name + "？禁用后不能扫码上料与启动，需右键「位置启用」恢复。")) return;
            string error;
            if (!_services.Engine.SetDisabled(index, out error)) Ui.Error(this, error ?? "禁用失败。");
            RefreshNow();
        }

        private void EnableChannel(int index)
        {
            string error;
            if (!_services.Engine.EnableChannel(index, out error)) Ui.Info(this, error ?? "启用失败。");
            RefreshNow();
        }

        private void ManualUploadMes(int index)
        {
            var operatorName = _user != null ? _user.UserName : Localization.T("操作员", "Operator");
            string message;
            var ok = _services.Engine.ManualMesUpload(index, operatorName, out message);
            if (ok) Ui.Info(this, "MES 上传成功：" + (message ?? "MES已上传"));
            else Ui.Error(this, "MES 上传失败：" + (message ?? "未知原因"));
            RefreshNow();
        }

        // ---------------- 通道悬浮气泡 ----------------

        private void ShowChannelBubble(int index, Point screenPoint)
        {
            if (_bubble == null || _bubble.IsDisposed) _bubble = new ChannelHoverBubble();
            var detail = _services.Engine.GetChannelDetail(index);
            if (detail == null || detail.Channel == null) return;
            _bubbleIndex = index;
            _bubble.UpdateData(detail.Channel, detail);
            _bubble.ShowAt(screenPoint);
        }

        private void MoveChannelBubble()
        {
            if (_bubble != null && _bubble.Visible) _bubble.MoveTo(Control.MousePosition);
        }

        private void HideChannelBubble()
        {
            if (_bubble != null && !_bubble.IsDisposed && _bubble.Visible) _bubble.Hide();
            _bubbleIndex = -1;
        }

        private void RefreshChannelBubble()
        {
            if (_bubble == null || _bubble.IsDisposed || !_bubble.Visible || _bubbleIndex < 0) return;
            var detail = _services.Engine.GetChannelDetail(_bubbleIndex);
            if (detail != null && detail.Channel != null) _bubble.UpdateData(detail.Channel, detail);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_subscribed)
                {
                    _services.Engine.SnapshotUpdated -= OnEngineSnapshot;
                    _services.Scan.Changed -= OnScanChanged;
                    _subscribed = false;
                }
                if (_bubble != null && !_bubble.IsDisposed)
                {
                    try { _bubble.Close(); _bubble.Dispose(); } catch { }
                    _bubble = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
