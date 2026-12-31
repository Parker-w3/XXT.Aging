using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Application;
using XXT.Device;
using XXT.Domain;
using XXT.Infrastructure;
using XXT.UI.Forms;

namespace XXT.UI.Pages
{
    public partial class DebugPage : UserControl, IPageActivated
    {
        private readonly AppServices _services;
        private readonly User _user;
        private Timer _timer;
        private readonly List<long> _deviceIds = new List<long>();
        private readonly List<string> _logLines = new List<string>();
        private bool _deviceBusy;
        private bool _subscribed;
        private bool _built;

        public DebugPage()
        {
            InitializeComponent();
            LocalizationUi.Apply(this);
            WireEvents();
        }

        public DebugPage(AppServices services, User user) : this()
        {
            _services = services;
            _user = user;
            DoubleBuffered = true;
            _built = true;
        }

        private void WireEvents()
        {
            _cmbDevice.SelectedIndexChanged += delegate { RefreshMetrics(); };
            uIButton1.Click += delegate { SendCommand(); };
            uIButton2.Click += delegate { OpenDevice(); };
            _leftCard.Resize += delegate { LayoutLeftCard(); };
            _rightCard.Resize += delegate
            {
                _txtLog.SetBounds(14, 42, Math.Max(50, _rightCard.Width - 28), Math.Max(50, _rightCard.Height - 56));
            };
            _timer = new Timer { Interval = 1200 };
            _timer.Tick += delegate { RefreshMetrics(); };
        }

        private void LoadLogHistory()
        {
            try
            {
                if (_txtLog.TextLength > 0) return;
                var lines = Logger.Tail(200);
                if (lines.Length > 0) _txtLog.Text = string.Join(Environment.NewLine, lines.Select(TranslateLogLine)) + Environment.NewLine;
                _txtLog.SelectionStart = _txtLog.TextLength;
                _txtLog.ScrollToCaret();
            }
            catch { }
        }

        private static string TranslateLogLine(string line)
        {
            return Localization.TrLogLine(line);
        }

        private void LayoutLeftCard()
        {
            _cmbDevice.Width = Math.Max(100, _leftCard.Width - 36);
            _lblResult.Width = Math.Max(100, _leftCard.Width - 36);
            _lblMetrics.SetBounds(18, 284, Math.Max(100, _leftCard.Width - 36), Math.Max(80, _leftCard.Height - 302));
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (!_built) return;
            if (_leftCard == null) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            var leftWidth = 440;
            _leftCard.SetBounds(0, 0, leftWidth, h);
            _rightCard.SetBounds(leftWidth + 14, 0, Math.Max(200, w - leftWidth - 14), h);
            LayoutLeftCard();
            _txtLog.SetBounds(14, 42, Math.Max(50, _rightCard.Width - 28), Math.Max(50, _rightCard.Height - 56));
        }

        public void OnActivated()
        {
            if (!_subscribed)
            {
                Logger.LogWritten += OnLogWritten;
                _subscribed = true;
            }
            ReloadDevices();
            RefreshMetrics();
            LoadLogHistory();
            _timer.Start();
        }

        private void ReloadDevices()
        {
            var currentId = SelectedDeviceId;
            _deviceIds.Clear();
            _cmbDevice.Items.Clear();
            foreach (var device in _services.DeviceManager.Devices)
            {
                _deviceIds.Add(device.ConfigId);
                _cmbDevice.Items.Add(device.Name + " · " + device.DriverType + " · " + DisplayNames.Of(device.Category));
            }
            if (_cmbDevice.Items.Count > 0)
            {
                var index = 0;
                if (currentId.HasValue)
                {
                    var found = _deviceIds.IndexOf(currentId.Value);
                    if (found >= 0) index = found;
                }
                _cmbDevice.SelectedIndex = index;
            }
        }

        private long? SelectedDeviceId
        {
            get
            {
                var index = _cmbDevice.SelectedIndex;
                if (index >= 0 && index < _deviceIds.Count) return _deviceIds[index];
                return null;
            }
        }

        private IDevice SelectedDevice
        {
            get
            {
                var id = SelectedDeviceId;
                if (!id.HasValue) return null;
                return _services.DeviceManager.Devices.FirstOrDefault(d => d.ConfigId == id.Value);
            }
        }

        private void RefreshMetrics()
        {
            var device = SelectedDevice;
            if (device == null)
            {
                _lblMetrics.Text = Localization.T("请先选择设备", "Select a device first");
                return;
            }
            var metrics = device.GetMetrics();
            var lines = new List<string>();
            lines.Add(Localization.T("当前状态：", "Status: ") + DisplayNames.Of(device.State));
            lines.Add(Localization.T("通讯地址：", "Address: ") + device.Address);
            foreach (var m in metrics.Take(8))
            {
                lines.Add(Localization.Tr(m.Name) + (Localization.IsEnglish ? ": " : "：") + LocalizationUi.MetricDisplay(m.Value, m.Unit));
            }
            if (metrics.Count == 0) lines.Add(Localization.T("暂无指标数据", "No metrics"));
            _lblMetrics.Text = string.Join("\n", lines);
        }

        private void SendCommand()
        {
            var device = SelectedDevice;
            if (device == null)
            {
                Ui.Info(this, "请先选择调试设备。");
                return;
            }
            var text = (_cmbCommand.Text ?? string.Empty).Trim();
            if (text.Length == 0)
            {
                Ui.Info(this, "请输入调试指令。");
                return;
            }
            var command = text;
            var args = string.Empty;
            var idx = text.IndexOfAny(new[] { ':', '：' });
            if (idx > 0)
            {
                command = text.Substring(0, idx).Trim();
                args = text.Substring(idx + 1).Trim();
            }
            // 设备指令多为网络/串口通讯，放在后台线程执行，避免连接超时期间界面假死
            RunDeviceTask(delegate
            {
                string message = string.Empty;
                var ok = false;
                try { ok = device.Execute(command, args, out message); }
                catch (Exception ex) { message = ex.Message; }
                Logger.Info("[设备调试] " + device.Name + " 指令 " + text + " → " + (message ?? string.Empty));
                return new KeyValuePair<bool, string>(ok, message);
            }, delegate(KeyValuePair<bool, string> r)
            {
                _lblResult.ForeColor = r.Key ? Theme.Success : Theme.Danger;
                _lblResult.Text = (r.Key ? Localization.T("执行成功：", "OK: ") : Localization.T("执行失败：", "Failed: ")) + (string.IsNullOrEmpty(r.Value) ? Localization.T("无返回信息", "No response") : Localization.Tr(r.Value));
                RefreshMetrics();
            }, null);
        }

        /// <summary>后台执行设备操作（打开/指令），完成后在界面线程回调，期间显示等待光标。</summary>
        private void RunDeviceTask<T>(Func<T> work, Action<T> onDone, Action onError)
        {
            if (_deviceBusy)
            {
                Ui.Info(this, "设备操作正在执行，请稍候…");
                return;
            }
            _deviceBusy = true;
            var form = FindForm();
            try { if (form != null) form.Cursor = Cursors.WaitCursor; } catch { }
            Task.Factory.StartNew(work).ContinueWith(delegate(Task<T> t)
            {
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke(new Action(delegate
                    {
                        _deviceBusy = false;
                        try { if (form != null && !form.IsDisposed) form.Cursor = Cursors.Default; } catch { }
                        if (IsDisposed) return;
                        if (t.IsFaulted || t.IsCanceled)
                        {
                            if (onError != null) onError();
                            return;
                        }
                        if (onDone != null) onDone(t.Result);
                    }));
                }
                catch { }
            });
        }

        private void OpenDevice()
        {
            var device = SelectedDevice;
            if (device == null)
            {
                Ui.Info(this, "请先选择调试设备。");
                return;
            }
            RunDeviceTask(delegate
            {
                device.Open();
                Logger.Info("[设备调试] 重新打开设备 " + device.Name);
                return DisplayNames.Of(device.State);
            }, delegate(string stateText)
            {
                RefreshMetrics();
                Ui.Info(this, "设备「" + device.Name + "」已执行打开操作，当前状态：" + stateText);
            }, delegate
            {
                RefreshMetrics();
                Ui.Info(this, "设备「" + device.Name + "」打开失败，当前状态：" + DisplayNames.Of(device.State));
            });
        }

        private void OnLogWritten(string line)
        {
            if (!IsHandleCreated || IsDisposed) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed) return;
                    _logLines.Add(TranslateLogLine(line));
                    if (_logLines.Count > 300) _logLines.RemoveRange(0, _logLines.Count - 300);
                    _txtLog.Text = string.Join("\r\n", _logLines);
                    _txtLog.SelectionStart = _txtLog.TextLength;
                    _txtLog.ScrollToCaret();
                }));
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_timer != null) { _timer.Stop(); _timer.Dispose(); }
                if (_subscribed)
                {
                    Logger.LogWritten -= OnLogWritten;
                    _subscribed = false;
                }
            }
            base.Dispose(disposing);
        }
    }
}
