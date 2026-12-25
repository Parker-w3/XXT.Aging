using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Application;
using XXT.Domain;

namespace XXT.UI.Dialogs
{
    /// <summary>
    /// 扫码上料窗口（非模态，可边看主界面边扫码）：
    ///   按位上料：扫位置码 → 扫产品码，产品落在指定位置；
    ///   连续顺延：扫位置码 → 连续扫产品码，从当前位置起自动向下顺延到当前库位末尾。
    /// USB 扫码枪按键盘输入处理，扫描后回车自动提交。
    /// </summary>
    public class ScanDialog : Form
    {
        private readonly AppServices _services;
        private readonly SlotScanService _scan;
        private readonly string _operatorName;

        private ScanModeTab _tabSingle;
        private ScanModeTab _tabSequential;
        private ScanStatusBar _status;
        private RoundedPanel _scanArea;
        private ScanInput _txtPosition;
        private ScanInput _txtProduct;
        private UILabel _lblPosHint;
        private UILabel _lblProdHint;
        private UILabel _lblTargetHint;
        private UILabel _lblModeHelp;
        private UILabel _lblMapTitle;
        private UILabel _lblMapSummary;
        private UILabel _lblMapSub;
        private UILabel _lblLogCount;
        private SlotMiniMap _slotMap;
        private UIDataGridView _gridLog;
        private EngineSnapshot _snapshot;
        private bool _updating;
        private int _notifiedCabinet = -1;

        /// <summary>扫码确认位置后触发，参数见 ActiveCabinet 属性（用于主界面自动翻到对应库位页）。</summary>
        public event EventHandler ActiveCabinetChanged;

        public ScanDialog(AppServices services, string operatorName = null)
        {
            _services = services;
            _scan = services.Scan;
            _operatorName = string.IsNullOrWhiteSpace(operatorName) ? "操作员" : operatorName;

            BuildUi();
            _scan.Changed += OnScanChanged;
            _services.Engine.SnapshotUpdated += OnEngineSnapshot;
            RefreshFromScan();
        }

        public int ActiveCabinet { get { return _scan.ActiveCabinet; } }

        private void BuildUi()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            Size = new Size(880, 724);
            BackColor = Color.White;
            Font = Theme.Font(9.5f);
            DoubleBuffered = true;
            KeyPreview = true;
            Text = "扫码上料";

            var lblTitle = Ui.Label("扫码上料", 9.8f, Theme.ChromeText, true);
            lblTitle.AutoSize = false;
            lblTitle.BackColor = Theme.Chrome;
            lblTitle.TextAlign = ContentAlignment.MiddleLeft;
            lblTitle.SetBounds(16, 0, 300, 34);
            lblTitle.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(this, this, e); };
            Controls.Add(lblTitle);

            var btnClose = new ChromeButton { Kind = ChromeButtonKind.Close, Location = new Point(880 - 44, 0), Size = new Size(44, 34) };
            btnClose.Click += delegate { Close(); };
            Controls.Add(btnClose);

            var lblMode = Ui.Label("扫码模式", 9f, Theme.Text, true);
            lblMode.Location = new Point(18, 52);
            Controls.Add(lblMode);

            _tabSingle = new ScanModeTab { Title = "按位上料", Active = true, Location = new Point(94, 44), Size = new Size(212, 36) };
            _tabSingle.Click += delegate { SwitchMode(ScanMode.Single); };
            Controls.Add(_tabSingle);

            _tabSequential = new ScanModeTab { Title = "连续顺延", Location = new Point(312, 44), Size = new Size(212, 36) };
            _tabSequential.Click += delegate { SwitchMode(ScanMode.Sequential); };
            Controls.Add(_tabSequential);

            _lblModeHelp = Ui.Label("", 8.4f, Theme.Muted);
            _lblModeHelp.AutoSize = false;
            _lblModeHelp.TextAlign = ContentAlignment.MiddleRight;
            _lblModeHelp.SetBounds(536, 44, 328, 36);
            Controls.Add(_lblModeHelp);

            _status = new ScanStatusBar();
            _status.SetBounds(16, 90, 848, 56);
            Controls.Add(_status);

            _scanArea = new RoundedPanel { Accent = Theme.Primary, FillColor = Theme.Card, BackColor = Theme.Card };
            _scanArea.SetBounds(16, 156, 848, 262);
            Controls.Add(_scanArea);

            var lblPos = Ui.Label("① 位置码", 9f, Theme.Text, true);
            lblPos.Location = new Point(18, 14);
            _scanArea.Controls.Add(lblPos);

            _lblPosHint = Ui.Label("库位字母 + 位号：A-01 / A01，或行+列：A101（第 1 行第 1 列）", 8.1f, Theme.Muted);
            _lblPosHint.Location = new Point(104, 15);
            _scanArea.Controls.Add(_lblPosHint);

            _txtPosition = new ScanInput { Location = new Point(18, 38), Size = new Size(470, 42) };
            _txtPosition.Box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                e.Handled = true;
                SubmitPosition();
            };
            _scanArea.Controls.Add(_txtPosition);

            var lblProd = Ui.Label("② 产品码", 9f, Theme.Text, true);
            lblProd.Location = new Point(18, 92);
            _scanArea.Controls.Add(lblProd);

            _lblProdHint = Ui.Label("先完成位置码确认后自动启用", 8.1f, Theme.Muted);
            _lblProdHint.Location = new Point(104, 93);
            _scanArea.Controls.Add(_lblProdHint);

            _txtProduct = new ScanInput { Location = new Point(18, 116), Size = new Size(470, 42) };
            _txtProduct.Box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                e.Handled = true;
                SubmitProduct();
            };
            _scanArea.Controls.Add(_txtProduct);

            _lblTargetHint = Ui.Label("待上料位置：—", 9f, Theme.Primary, true);
            _lblTargetHint.AutoSize = false;
            _lblTargetHint.SetBounds(18, 168, 470, 20);
            _lblTargetHint.TextAlign = ContentAlignment.MiddleLeft;
            _scanArea.Controls.Add(_lblTargetHint);

            var btnReset = Ui.GhostButton("重扫 / 清除位置", Theme.Muted, 150, 32, delegate { ResetPending(); });
            btnReset.Location = new Point(18, 196);
            _scanArea.Controls.Add(btnReset);

            var lblTip = Ui.Label("提示：扫码枪扫描后自动回车提交；按 F2 可随时重扫位置码。", 8.1f, Theme.LightText);
            lblTip.AutoSize = false;
            lblTip.SetBounds(18, 234, 470, 18);
            _scanArea.Controls.Add(lblTip);

            _lblMapTitle = Ui.Label("库位 A · 槽位状态", 9.4f, Theme.Text, true);
            _lblMapTitle.Location = new Point(506, 14);
            _scanArea.Controls.Add(_lblMapTitle);

            _lblMapSummary = Ui.Label("", 8.1f, Theme.Muted);
            _lblMapSummary.AutoSize = false;
            _lblMapSummary.TextAlign = ContentAlignment.MiddleRight;
            _lblMapSummary.SetBounds(660, 13, 172, 18);
            _scanArea.Controls.Add(_lblMapSummary);

            _slotMap = new SlotMiniMap { Location = new Point(506, 38), Size = new Size(326, 184) };
            _scanArea.Controls.Add(_slotMap);

            _lblMapSub = Ui.Label("", 8.2f, Theme.Muted);
            _lblMapSub.AutoSize = false;
            _lblMapSub.SetBounds(506, 228, 326, 20);
            _lblMapSub.TextAlign = ContentAlignment.MiddleLeft;
            _scanArea.Controls.Add(_lblMapSub);

            var logCard = new RoundedPanel { Accent = Theme.Cyan, FillColor = Theme.Card, BackColor = Theme.Card };
            logCard.SetBounds(16, 428, 848, 228);
            Controls.Add(logCard);

            var lblLog = Ui.Label("扫码记录", 9.4f, Theme.Text, true);
            lblLog.Location = new Point(14, 12);
            logCard.Controls.Add(lblLog);

            _lblLogCount = Ui.Label("暂无记录", 8.1f, Theme.Muted);
            _lblLogCount.Location = new Point(84, 15);
            logCard.Controls.Add(_lblLogCount);

            var btnClearLog = Ui.GhostButton("清空记录", Theme.Muted, 88, 26, delegate { _scan.ClearLog(); });
            btnClearLog.Location = new Point(848 - 14 - 88, 8);
            logCard.Controls.Add(btnClearLog);

            _gridLog = new UIDataGridView { Location = new Point(12, 38), Size = new Size(824, 178) };
            Ui.StyleGrid(_gridLog);
            _gridLog.RowTemplate.Height = 28;
            _gridLog.ColumnHeadersHeight = 28;
            Ui.AddColumns(_gridLog, new[]
            {
                new ColSpec { Header = "时间", Property = "TimeText", Weight = 92, Fill = false },
                new ColSpec { Header = "位置", Property = "Position", Weight = 76, Fill = false },
                new ColSpec { Header = "产品码", Property = "Sn", Weight = 180, Fill = false },
                new ColSpec { Header = "结果", Property = "ResultText", Weight = 56, Fill = false },
                new ColSpec { Header = "说明", Property = "Message", Weight = 100 }
            });
            logCard.Controls.Add(_gridLog);

            var lblBottomHint = Ui.Label("扫码窗口可随时关闭，后台老化测试继续运行；双击产品卡片可查看详细数据。", 8.2f, Theme.Muted);
            lblBottomHint.AutoSize = false;
            lblBottomHint.SetBounds(18, 674, 600, 20);
            Controls.Add(lblBottomHint);

            var btnCloseBottom = Ui.Button("关闭", Theme.Primary, 100, 38, delegate { Close(); });
            btnCloseBottom.Location = new Point(880 - 116, 668);
            Controls.Add(btnCloseBottom);

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); }
                else if (e.KeyCode == Keys.F2) { e.Handled = true; ResetPending(); }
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

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            RefreshFromScan();
            FocusPosition();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _scan.Changed -= OnScanChanged;
            _services.Engine.SnapshotUpdated -= OnEngineSnapshot;
            base.OnFormClosed(e);
        }

        // ---------------- 交互 ----------------

        private void SwitchMode(ScanMode mode)
        {
            _scan.SetMode(mode);
            RefreshFromScan();
            FocusPosition();
        }

        private void ResetPending()
        {
            _scan.ResetPending();
            RefreshFromScan();
            FocusPosition();
        }

        private void SubmitPosition()
        {
            if (_scan.WaitingForProduct) return;
            var code = _txtPosition.Value;
            if (code.Length == 0) { FocusPosition(); return; }
            string message;
            var ok = _scan.ScanPosition(code, _operatorName, out message);
            RefreshFromScan();
            if (ok && _scan.WaitingForProduct) FocusProduct();
            else
            {
                FocusPosition();
                if (!ok) _txtPosition.Box.SelectAll();
            }
        }

        private void SubmitProduct()
        {
            if (!_scan.WaitingForProduct)
            {
                RefreshFromScan();
                FocusPosition();
                return;
            }
            var sn = _txtProduct.Value;
            if (sn.Length == 0) { FocusProduct(); return; }
            string message;
            var ok = _scan.ScanProduct(sn, _operatorName, out message);
            RefreshFromScan();
            if (_scan.WaitingForProduct)
            {
                FocusProduct();
                if (!ok) _txtProduct.Box.SelectAll();
            }
            else
            {
                FocusPosition();
            }
        }

        private void FocusPosition()
        {
            if (IsDisposed || !Visible) return;
            _txtPosition.Box.Focus();
            _txtPosition.Box.SelectAll();
        }

        private void FocusProduct()
        {
            if (IsDisposed || !Visible) return;
            _txtProduct.Box.Focus();
            _txtProduct.Box.SelectAll();
        }

        // ---------------- 刷新 ----------------

        private void OnScanChanged(object sender, EventArgs e)
        {
            RunOnUi(delegate { RefreshFromScan(); });
        }

        private void OnEngineSnapshot(object sender, EngineSnapshot snapshot)
        {
            _snapshot = snapshot;
            RunOnUi(delegate { RefreshMap(); });
        }

        private void RefreshFromScan()
        {
            if (IsDisposed || _updating) return;
            _updating = true;
            try
            {
                var mode = _scan.Mode;
                var waiting = _scan.WaitingForProduct;
                _tabSingle.Active = mode == ScanMode.Single;
                _tabSequential.Active = mode == ScanMode.Sequential;

                _txtPosition.SetInputEnabled(!waiting);
                _txtProduct.SetInputEnabled(waiting);
                if (waiting)
                {
                    if (_txtPosition.Value != _scan.PendingCode) _txtPosition.Text = _scan.PendingCode;
                    _txtProduct.Text = string.Empty;
                }
                else
                {
                    _txtPosition.Text = string.Empty;
                    _txtProduct.Text = string.Empty;
                }

                _lblModeHelp.Text = "USB 扫码枪（键盘口）扫描后回车自动提交 · F2 重扫位置";
                _lblPosHint.Text = "库位字母 + 位号：A-01 / A01，或行+列：A101（第 1 行第 1 列）";
                if (waiting)
                {
                    _lblProdHint.Text = mode == ScanMode.Sequential ? "连续扫描产品码，自动顺延到下一位" : "位置已确认，请扫描产品码";
                    _lblProdHint.ForeColor = Theme.Primary;
                }
                else
                {
                    _lblProdHint.Text = "先完成位置码确认后自动启用";
                    _lblProdHint.ForeColor = Theme.Muted;
                }
                _lblTargetHint.Text = waiting ? "待上料位置：" + _scan.TargetText : "待上料位置：—";

                var tone = !_scan.LastSuccess ? 2 : (waiting ? 1 : 0);
                var title = !_scan.LastSuccess ? "操作未完成" : (waiting ? (mode == ScanMode.Sequential ? "连续顺延上料中 · 等待产品码" : "位置已确认 · 等待产品码") : "等待扫描位置码");
                _status.SetStatus(title, _scan.LastMessage, tone);

                var list = new List<ScanLogEntry>(_scan.Log);
                _gridLog.DataSource = new BindingList<ScanLogEntry>(list);
                _lblLogCount.Text = list.Count == 0 ? "暂无记录" : "最近 " + list.Count + " 条";

                RefreshMap();

                // 位置确认后通知主界面自动翻到对应库位页
                if (_scan.WaitingForProduct && _scan.ActiveCabinet >= 0 && _scan.ActiveCabinet != _notifiedCabinet)
                {
                    _notifiedCabinet = _scan.ActiveCabinet;
                    var handler = ActiveCabinetChanged;
                    if (handler != null) handler(this, EventArgs.Empty);
                }
                else if (!_scan.WaitingForProduct)
                {
                    _notifiedCabinet = -1;
                }
            }
            finally
            {
                _updating = false;
            }
        }

        private void RefreshMap()
        {
            if (IsDisposed || _slotMap == null) return;
            var rows = _scan.SlotRows;
            var cols = _scan.SlotCols;
            var per = rows * cols;
            var snap = _snapshot ?? _services.Engine.CurrentSnapshot();
            if (snap == null) return;
            var cabinetCount = _services.Settings.CabinetCount;
            var cab = _scan.ActiveCabinet;
            if (cab < 0 || cab >= cabinetCount) cab = 0;
            var free = 0;
            var ready = 0;
            var running = 0;
            var other = 0;
            for (var i = cab * per; i < (cab + 1) * per && i < snap.Channels.Count; i++)
            {
                var st = snap.Channels[i].State;
                if (st == ChannelState.Idle) free++;
                else if (st == ChannelState.Ready) ready++;
                else if (st == ChannelState.Running) running++;
                else other++;
            }
            var highlight = _scan.PendingIndex >= 0 && _scan.PendingIndex / per == cab ? _scan.PendingIndex : -1;
            _slotMap.SetData(cab, rows, cols, snap.Channels, highlight);
            _lblMapTitle.Text = "库位 " + SettingsService.CabinetLetter(cab) + " · 槽位状态";
            _lblMapSummary.Text = rows + " 行 × " + cols + " 列 · " + per + " 路";
            _lblMapSub.Text = "空闲 " + free + " · 已上料 " + ready + " · 运行 " + running + (other > 0 ? " · 完成/其他 " + other : string.Empty);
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

        private sealed class ScanInput : Panel
        {
            private bool _focused;

            public ScanInput()
            {
                BackColor = Color.White;
                Padding = new Padding(10, 9, 10, 8);
                Box = new TextBox
                {
                    BorderStyle = BorderStyle.None,
                    Dock = DockStyle.Fill,
                    Font = Theme.Mono(12.5f, FontStyle.Bold),
                    ForeColor = Theme.Text,
                    BackColor = Color.White
                };
                Controls.Add(Box);
                Box.Enter += delegate { _focused = true; Invalidate(); };
                Box.Leave += delegate { _focused = false; Invalidate(); };
            }

            public TextBox Box { get; private set; }

            public string Value { get { return (Box.Text ?? string.Empty).Trim(); } }

            public override string Text
            {
                get { return Box.Text; }
                set { Box.Text = value ?? string.Empty; }
            }

            public void SetInputEnabled(bool enabled)
            {
                Box.Enabled = enabled;
                Box.BackColor = enabled ? Color.White : Theme.CardAlt;
                Box.ForeColor = enabled ? Theme.Text : Theme.LightText;
                BackColor = enabled ? Color.White : Theme.CardAlt;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.None;
                using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);
                using (var pen = new Pen(_focused ? Theme.Primary : Theme.BorderStrong, _focused ? 2f : 1f))
                {
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                }
            }
        }

        private sealed class ScanModeTab : Control
        {
            private bool _active;
            private bool _hover;

            public ScanModeTab()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Color.White;
                Cursor = Cursors.Hand;
                Title = string.Empty;
            }

            public string Title { get; set; }

            public bool Active
            {
                get { return _active; }
                set { if (_active != value) { _active = value; Invalidate(); } }
            }

            protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.None;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                var back = _active ? Theme.SelectedBg : (_hover ? Theme.HoverBg : Color.White);
                using (var b = new SolidBrush(back)) g.FillRectangle(b, ClientRectangle);
                using (var pen = new Pen(_active ? Theme.Primary : Theme.Border, 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                if (_active)
                {
                    using (var bar = new SolidBrush(Theme.Primary)) g.FillRectangle(bar, 0, Height - 3, Width, 3);
                }
                using (var font = Theme.Font(9.6f, _active ? FontStyle.Bold : FontStyle.Regular))
                using (var brush = new SolidBrush(_active ? Theme.Primary : Theme.Text))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.DrawString(Title, font, brush, ClientRectangle, sf);
                }
            }
        }

        private sealed class ScanStatusBar : Control
        {
            private string _title = string.Empty;
            private string _detail = string.Empty;
            private int _tone;

            public ScanStatusBar()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Color.White;
            }

            public void SetStatus(string title, string detail, int tone)
            {
                _title = title ?? string.Empty;
                _detail = detail ?? string.Empty;
                _tone = tone;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.None;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.Clear(Color.White);
                var accent = _tone == 2 ? Theme.Danger : (_tone == 1 ? Theme.Success : Theme.Primary);
                var rect = new Rectangle(0, 0, Width - 1, Height - 1);
                using (var fill = new SolidBrush(Theme.Alpha(accent, 14))) g.FillRectangle(fill, rect);
                using (var bar = new SolidBrush(accent)) g.FillRectangle(bar, 0, 0, 4, Height);
                using (var pen = new Pen(Theme.Alpha(accent, 110), 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                using (var titleFont = Theme.Font(10.2f, FontStyle.Bold))
                using (var titleBrush = new SolidBrush(accent))
                using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.DrawString(_title, titleFont, titleBrush, new RectangleF(16, 7, Width - 28, 20), trim);
                }
                using (var detailFont = Theme.Font(8.7f))
                using (var detailBrush = new SolidBrush(Theme.Text))
                using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.DrawString(_detail, detailFont, detailBrush, new RectangleF(16, 29, Width - 28, 19), trim);
                }
            }
        }
    }
}
