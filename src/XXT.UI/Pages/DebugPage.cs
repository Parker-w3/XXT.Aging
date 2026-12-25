using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Application;
using XXT.Device;
using XXT.Domain;
using XXT.Infrastructure;
using XXT.UI.Forms;

namespace XXT.UI.Pages
{
    public class DebugPage : UserControl, IPageActivated
    {
        private readonly AppServices _services;
        private readonly User _user;
        private RoundedPanel _leftCard;
        private RoundedPanel _rightCard;
        private UIComboBox _cmbDevice;
        private UIComboBox _cmbCommand;
        private UILabel _lblResult;
        private UILabel _lblMetrics;
        private TextBox _txtLog;
        private Timer _timer;
        private readonly List<long> _deviceIds = new List<long>();
        private readonly List<string> _logLines = new List<string>();
        private bool _subscribed;

        public DebugPage(AppServices services, User user)
        {
            _services = services;
            _user = user;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            BuildUi();
        }

        private void BuildUi()
        {
            _leftCard = new RoundedPanel();
            Controls.Add(_leftCard);

            var lblTitle = Ui.Label("设备调试", 10.5f, Theme.Text, true);
            lblTitle.Location = new Point(18, 14);
            var lblSub = Ui.Label("选择设备并下发调试指令，验证驱动与通讯", 8.2f, Theme.Muted);
            lblSub.Location = new Point(18, 38);
            _leftCard.Controls.Add(lblTitle);
            _leftCard.Controls.Add(lblSub);

            var lblDevice = Ui.Label("调试设备", 9f, Theme.Text, true);
            lblDevice.Location = new Point(18, 66);
            _leftCard.Controls.Add(lblDevice);
            _cmbDevice = Ui.Combo(390, new string[0], 36);
            _cmbDevice.Location = new Point(18, 88);
            _cmbDevice.SelectedIndexChanged += delegate { RefreshMetrics(); };
            _leftCard.Controls.Add(_cmbDevice);

            var lblCommand = Ui.Label("调试指令", 9f, Theme.Text, true);
            lblCommand.Location = new Point(18, 140);
            _leftCard.Controls.Add(lblCommand);
            _cmbCommand = Ui.Combo(220, new[]
            {
                "SetTemp:65", "SetTemp:45", "Stop", "SetVoltage:24", "SetVoltage:12", "SetCurrent:3", "On", "Off", "ResetAlarm", "ReadDI", "ReadDO"
            }, 36);
            _cmbCommand.DropDownStyle = Sunny.UI.UIDropDownStyle.DropDown;
            _cmbCommand.Location = new Point(18, 162);
            _leftCard.Controls.Add(_cmbCommand);

            var btnSend = Ui.Button("发送", Theme.Primary, 76, 36, delegate { SendCommand(); });
            btnSend.Location = new Point(246, 162);
            _leftCard.Controls.Add(btnSend);

            var btnOpen = Ui.GhostButton("打开设备", Theme.Primary, 76, 36, delegate { OpenDevice(); });
            btnOpen.Location = new Point(330, 162);
            _leftCard.Controls.Add(btnOpen);

            var lblResultTitle = Ui.Label("执行结果", 9f, Theme.Text, true);
            lblResultTitle.Location = new Point(18, 214);
            _leftCard.Controls.Add(lblResultTitle);
            _lblResult = new UILabel
            {
                AutoSize = false,
                Location = new Point(18, 236),
                Size = new Size(390, 42),
                Font = Theme.Font(9f),
                ForeColor = Theme.Muted,
                Text = "等待指令…",
                StyleCustomMode = true
            };
            _leftCard.Controls.Add(_lblResult);

            var lblMetricsTitle = Ui.Label("实时指标", 9f, Theme.Text, true);
            lblMetricsTitle.Location = new Point(18, 292);
            _leftCard.Controls.Add(lblMetricsTitle);
            _lblMetrics = new UILabel
            {
                AutoSize = false,
                Location = new Point(18, 314),
                Size = new Size(390, 150),
                Font = Theme.Font(9f),
                ForeColor = Theme.Muted,
                Text = "—",
                StyleCustomMode = true
            };
            _leftCard.Controls.Add(_lblMetrics);

            var lblTip = Ui.Label("指令格式：命令:参数，例如 SetTemp:65、SetVoltage:24；不带参数的指令直接输入，如 Stop、ResetAlarm。", 8.2f, Theme.LightText);
            lblTip.Location = new Point(18, 474);
            _leftCard.Controls.Add(lblTip);

            _rightCard = new RoundedPanel();
            Controls.Add(_rightCard);
            var lblLogTitle = Ui.Label("运行日志", 10.5f, Theme.Text, true);
            lblLogTitle.Location = new Point(18, 14);
            var lblLogSub = Ui.Label("实时输出系统与调试通讯日志", 8.2f, Theme.Muted);
            lblLogSub.Location = new Point(18, 38);
            _txtLog = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Color.FromArgb(15, 27, 45),
                ForeColor = Color.FromArgb(200, 220, 245),
                Font = new Font("Consolas", 9f),
                ScrollBars = ScrollBars.Vertical,
                WordWrap = false
            };
            _rightCard.Controls.AddRange(new Control[] { lblLogTitle, lblLogSub, _txtLog });

            _leftCard.Resize += delegate { LayoutLeftCard(); };
            _rightCard.Resize += delegate
            {
                _txtLog.SetBounds(14, 62, Math.Max(50, _rightCard.Width - 28), Math.Max(50, _rightCard.Height - 76));
            };
            _leftCard.Paint += delegate { };

            _timer = new Timer { Interval = 1200 };
            _timer.Tick += delegate { RefreshMetrics(); };
            _built = true;
        }

        private void LoadLogHistory()
        {
            try
            {
                if (_txtLog.TextLength > 0) return;
                var lines = Logger.Tail(200);
                if (lines.Length > 0) _txtLog.Text = string.Join(Environment.NewLine, lines) + Environment.NewLine;
                _txtLog.SelectionStart = _txtLog.TextLength;
                _txtLog.ScrollToCaret();
            }
            catch { }
        }

        private void LayoutLeftCard()
        {
            _cmbDevice.Width = Math.Max(100, _leftCard.Width - 36);
            _lblResult.Width = Math.Max(100, _leftCard.Width - 36);
            _lblMetrics.Width = Math.Max(100, _leftCard.Width - 36);
        }

        private bool _built;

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
            _txtLog.SetBounds(14, 62, Math.Max(50, _rightCard.Width - 28), Math.Max(50, _rightCard.Height - 76));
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
                _lblMetrics.Text = "请先选择设备";
                return;
            }
            var metrics = device.GetMetrics();
            var lines = new List<string>();
            lines.Add("当前状态：" + DisplayNames.Of(device.State));
            lines.Add("通讯地址：" + device.Address);
            foreach (var m in metrics.Take(8))
            {
                lines.Add(m.Name + "：" + m.Display);
            }
            if (metrics.Count == 0) lines.Add("暂无指标数据");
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
            string message;
            var ok = device.Execute(command, args, out message);
            _lblResult.ForeColor = ok ? Theme.Success : Theme.Danger;
            _lblResult.Text = (ok ? "执行成功：" : "执行失败：") + (string.IsNullOrEmpty(message) ? "无返回信息" : message);
            Logger.Info("[设备调试] " + device.Name + " 指令 " + text + " → " + (message ?? string.Empty));
            RefreshMetrics();
        }

        private void OpenDevice()
        {
            var device = SelectedDevice;
            if (device == null)
            {
                Ui.Info(this, "请先选择调试设备。");
                return;
            }
            device.Open();
            Logger.Info("[设备调试] 重新打开设备 " + device.Name);
            RefreshMetrics();
            Ui.Info(this, "设备「" + device.Name + "」已执行打开操作，当前状态：" + DisplayNames.Of(device.State));
        }

        private void OnLogWritten(string line)
        {
            if (!IsHandleCreated || IsDisposed) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed) return;
                    _logLines.Add(line);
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
