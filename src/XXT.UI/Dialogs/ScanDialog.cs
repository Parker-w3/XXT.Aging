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
    public partial class ScanDialog : Form
    {
        private readonly AppServices _services;
        private readonly SlotScanService _scan;
        private readonly string _operatorName;
        private EngineSnapshot _snapshot;
        private bool _updating;
        private int _notifiedCabinet = -1;

        /// <summary>扫码确认位置后触发，参数见 ActiveCabinet 属性（用于主界面自动翻到对应库位页）。</summary>
        public event EventHandler ActiveCabinetChanged;

        public ScanDialog()
        {
            InitializeComponent();
            WireEvents();
        }

        public ScanDialog(AppServices services, string operatorName = null) : this()
        {
            _services = services;
            _scan = services.Scan;
            _operatorName = string.IsNullOrWhiteSpace(operatorName) ? "操作员" : operatorName;

            _scan.Changed += OnScanChanged;
            _services.Engine.SnapshotUpdated += OnEngineSnapshot;
            RefreshFromScan();
        }

        public int ActiveCabinet { get { return _scan.ActiveCabinet; } }

        private void WireEvents()
        {
            Ui.HookFitColumns(_gridLog);
            chromeButton1.Click += delegate { Close(); };
            uIButton1.Click += delegate { ResetPending(); };
            uIButton2.Click += delegate { if (_scan != null) _scan.ClearLog(); };
            uIButton3.Click += delegate { Close(); };
            _tabSingle.Click += delegate { SwitchMode(ScanMode.Single); };
            _tabSequential.Click += delegate { SwitchMode(ScanMode.Sequential); };
            _txtPosition.Box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                e.Handled = true;
                SubmitPosition();
            };
            _txtProduct.Box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                e.Handled = true;
                SubmitProduct();
            };
            uILabel1.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(this, this, e); };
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






    }
}
