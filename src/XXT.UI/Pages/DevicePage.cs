using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Application;
using XXT.Device;
using XXT.Domain;
using XXT.Infrastructure;
using XXT.UI.Dialogs;
using XXT.UI.Forms;

namespace XXT.UI.Pages
{
    public class DeviceRow
    {
        public long Id { get; set; }
        public string Name { get; set; }
        public string CategoryText { get; set; }
        public string DriverType { get; set; }
        public string Address { get; set; }
        public string EnabledText { get; set; }
        public string StateText { get; set; }
        public string MetricsText { get; set; }
        public string Remark { get; set; }
    }

    public class DeviceDetailPanel : Control
    {
        private DeviceConfig _config;
        private DeviceState _state;
        private IList<DeviceMetric> _metrics = new List<DeviceMetric>();

        public DeviceDetailPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
        }

        public void SetData(DeviceConfig config, DeviceState state, IList<DeviceMetric> metrics)
        {
            _config = config;
            _state = state;
            _metrics = metrics ?? new List<DeviceMetric>();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int w = Width, h = Height;
            if (w < 40 || h < 40) return;
            Theme.DrawCard(g, new Rectangle(0, 0, w, h), Theme.Primary);

            // 顶部色条与标题栏
            using (var strip = new SolidBrush(Theme.Primary))
            {
                g.FillRectangle(strip, 1, 1, w - 3, 3);
            }
            using (var head = new SolidBrush(Theme.CardAlt))
            {
                g.FillRectangle(head, 1, 4, w - 3, 29);
            }
            using (var line = new Pen(Theme.Border, 1f))
            {
                g.DrawLine(line, 1, 33, w - 2, 33);
            }
            using (var titleFont = Theme.Font(9.2f, FontStyle.Bold))
            using (var titleBrush = new SolidBrush(Theme.Text))
            {
                g.DrawString(Localization.T("设备详情", "Device Details"), titleFont, titleBrush, 14, 11);
            }

            if (_config == null)
            {
                using (var font = Theme.Font(9f))
                using (var brush = new SolidBrush(Theme.LightText))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(Localization.T("请在左侧选择一台设备查看详情", "Select a device on the left to view details"), font, brush, new RectangleF(0, 50, w, h - 70), sf);
                }
                return;
            }

            Color stateColor;
            switch (_state)
            {
                case DeviceState.Idle: stateColor = Theme.Success; break;
                case DeviceState.Running: stateColor = Theme.Primary; break;
                case DeviceState.Fault: stateColor = Theme.Danger; break;
                default: stateColor = Theme.LightText; break;
            }

            using (var nameFont = Theme.Font(12.5f, FontStyle.Bold))
            using (var nameBrush = new SolidBrush(Theme.Text))
            {
                g.DrawString(_config.Name, nameFont, nameBrush, 14, 44);
            }

            // 状态标签（方角 + LED）
            using (var pillFont = Theme.Font(8.2f, FontStyle.Bold))
            {
                var text = DisplayNames.Of(_state);
                var textW = g.MeasureString(text, pillFont).Width;
                var tag = new RectangleF(w - 14 - textW - 26, 46, textW + 26, 21);
                using (var fill = new SolidBrush(Theme.Alpha(stateColor, 32)))
                {
                    g.FillRectangle(fill, tag);
                }
                using (var pen = new Pen(Theme.Alpha(stateColor, 170), 1f))
                {
                    g.DrawRectangle(pen, tag.X, tag.Y, tag.Width, tag.Height);
                }
                using (var led = new SolidBrush(stateColor))
                {
                    g.FillRectangle(led, tag.X + 7, tag.Y + 7.5f, 6, 6);
                }
                using (var brush = new SolidBrush(Theme.Darken(stateColor, 0.15)))
                {
                    g.DrawString(text, pillFont, brush, tag.X + 18, tag.Y + 2);
                }
            }

            using (var font = Theme.Font(8.6f))
            using (var muted = new SolidBrush(Theme.Muted))
            {
                g.DrawString(Localization.T("类型  ", "Type  ") + DisplayNames.Of(_config.Category) + " · " + _config.DriverType, font, muted, 14, 70);
                g.DrawString(Localization.T("地址  ", "Address  ") + (string.IsNullOrEmpty(_config.Address) ? "—" : _config.Address), font, muted, 14, 89);
                g.DrawString(Localization.T("说明  ", "Note  ") + (string.IsNullOrEmpty(_config.Remark) ? "—" : _config.Remark), font, muted, 14, 108);
            }

            using (var pen = new Pen(Theme.Border))
            {
                g.DrawLine(pen, 14, 131, w - 14, 131);
            }
            using (var titleFont = Theme.Font(9f, FontStyle.Bold))
            using (var titleBrush = new SolidBrush(Theme.Text))
            {
                g.DrawString(Localization.T("实时指标", "Live Metrics"), titleFont, titleBrush, 14, 139);
            }

            if (_metrics.Count == 0)
            {
                using (var font = Theme.Font(8.8f))
                using (var brush = new SolidBrush(Theme.LightText))
                {
                    g.DrawString(Localization.T("暂无指标数据", "No metrics"), font, brush, 14, 166);
                }
                return;
            }

            var y = 164;
            using (var nameFont = Theme.Font(8.8f))
            using (var valueFont = Theme.Mono(9.2f, FontStyle.Bold))
            using (var nameBrush = new SolidBrush(Theme.Muted))
            using (var valueBrush = new SolidBrush(Theme.Text))
            using (var right = new StringFormat { Alignment = StringAlignment.Far, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var sep = new Pen(Theme.Divider, 1f))
            {
                foreach (var metric in _metrics)
                {
                    if (y > h - 26) break;
                    g.DrawString(Localization.Tr(metric.Name), nameFont, nameBrush, 14, y + 2);
                    g.DrawString(LocalizationUi.MetricDisplay(metric.Value, metric.Unit), valueFont, valueBrush, new RectangleF(14, y, w - 28, 20), right);
                    g.DrawLine(sep, 14, y + 25, w - 14, y + 25);
                    y += 31;
                }
            }
        }
    }

    public partial class DevicePage : UserControl, IPageActivated
    {
        private readonly AppServices _services;
        private readonly User _user;
        private Timer _refreshTimer;
        private BindingList<DeviceRow> _rows;
        private long _selectedId;
        private bool _built;
        private bool _reloadingDevices;
        private bool _testingDevice;

        public DevicePage()
        {
            InitializeComponent();
            LocalizationUi.Apply(this);
            WireEvents();
        }

        public DevicePage(AppServices services, User user) : this()
        {
            _services = services;
            _user = user;
            DoubleBuffered = true;
            _built = true;
        }

        private void WireEvents()
        {
            Ui.HookFitColumns(_grid);
            uIButton1.Click += delegate
            {
                ReloadDevicesInBackground(delegate
                {
                    LoadData();
                    Ui.Info(this, "已重新加载全部设备驱动。");
                });
            };
            uIButton2.Click += delegate { ToggleSelected(); };
            uIButton3.Click += delegate { TestSelected(); };
            uIButton4.Click += delegate { LoadData(); };
            uIButton5.Click += delegate { AddDevice(); };
            uIButton6.Click += delegate { EditDevice(); };
            uIButton7.Click += delegate { DeleteDevice(); };
            _grid.SelectionChanged += delegate { SyncSelection(); };
            _grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) ToggleSelected(); };
            _refreshTimer = new Timer { Interval = 1200 };
            _refreshTimer.Tick += delegate { RefreshStates(); };
            _detail.SetData(null, DeviceState.Offline, null);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (!_built) return;
            if (_toolbar == null) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            _toolbar.SetBounds(0, 0, w, 44);
            // 工具栏按钮按文字宽度依次排布，英文模式不裁剪不遮挡
            var bx = 0;
            foreach (var btn in new Control[] { uIButton1, uIButton2, uIButton3, uIButton4, uIButton5, uIButton6, uIButton7 })
            {
                var bw = Math.Max(80, TextRenderer.MeasureText(btn.Text, btn.Font).Width + 22);
                btn.SetBounds(bx, 2, bw, 36);
                bx += bw + 10;
            }
            int detailWidth = 330;
            var gridWidth = Math.Max(200, w - detailWidth - 14);
            _gridCard.SetBounds(0, 52, gridWidth, Math.Max(100, h - 52));
            _detail.SetBounds(gridWidth + 14, 52, detailWidth, Math.Max(100, h - 52));
            _lblCount.SetBounds(Math.Max(0, w - 230), 8, 220, 24);
        }

        public void OnActivated()
        {
            LoadData();
            _refreshTimer.Start();
        }

        private void LoadData()
        {
            var configs = _services.Devices.GetConfigs();
            var rows = new List<DeviceRow>();
            foreach (var cfg in configs)
            {
                var device = FindDevice(cfg.Id);
                var state = device == null ? DeviceState.Offline : device.State;
                rows.Add(new DeviceRow
                {
                    Id = cfg.Id,
                    Name = cfg.Name,
                    CategoryText = DisplayNames.Of(cfg.Category),
                    DriverType = cfg.DriverType,
                    Address = cfg.Address,
                    EnabledText = cfg.Enabled ? "是" : "否",
                    StateText = ShortState(state),
                    MetricsText = BuildMetricSummary(device),
                    Remark = cfg.Remark
                });
            }
            _rows = new BindingList<DeviceRow>(rows);
            _grid.DataSource = _rows;
            _lblCount.Text = Localization.Tr("共 " + rows.Count + " 台设备，在线 " + _services.DeviceManager.OnlineCount + " 台");
            RestoreSelection();
        }

        private static string ShortState(DeviceState state)
        {
            switch (state)
            {
                case DeviceState.Idle: return Localization.T("待机", "Standby");
                case DeviceState.Running: return Localization.T("运行", "Run");
                case DeviceState.Fault: return Localization.T("故障", "Fault");
                default: return Localization.T("离线", "Offline");
            }
        }

        private void RestoreSelection()
        {
            if (_rows == null || _rows.Count == 0) return;
            var index = 0;
            for (var i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Id == _selectedId) { index = i; break; }
            }
            if (_grid.Rows.Count > index)
            {
                _grid.ClearSelection();
                _grid.Rows[index].Selected = true;
                _grid.CurrentCell = _grid.Rows[index].Cells[0];
            }
        }

        private static string BuildMetricSummary(IDevice device)
        {
            if (device == null) return "—";
            var metrics = device.GetMetrics();
            if (metrics.Count == 0) return "—";
            return string.Join(" · ", metrics.Take(3).Select(m => Localization.Tr(m.Name) + " " + LocalizationUi.MetricDisplay(m.Value, m.Unit)));
        }

        private IDevice FindDevice(long configId)
        {
            return _services.DeviceManager.Devices.FirstOrDefault(d => d.ConfigId == configId);
        }

        private DeviceRow SelectedRow
        {
            get
            {
                if (_grid.CurrentRow == null) return null;
                return _grid.CurrentRow.DataBoundItem as DeviceRow;
            }
        }

        private void SyncSelection()
        {
            var row = SelectedRow;
            if (row == null)
            {
                _detail.SetData(null, DeviceState.Offline, null);
                return;
            }
            _selectedId = row.Id;
            var config = _services.Devices.GetConfig(row.Id);
            var device = FindDevice(row.Id);
            _detail.SetData(config, device == null ? DeviceState.Offline : device.State, device == null ? null : device.GetMetrics());
        }

        private void RefreshStates()
        {
            if (_rows == null) return;
            for (var i = 0; i < _rows.Count && i < _grid.Rows.Count; i++)
            {
                var row = _rows[i];
                var device = FindDevice(row.Id);
                var state = device == null ? DeviceState.Offline : device.State;
                var text = ShortState(state);
                var metrics = BuildMetricSummary(device);
                if (row.StateText != text) { row.StateText = text; }
                if (row.MetricsText != metrics) { row.MetricsText = metrics; }
            }
            _grid.Invalidate();
            SyncSelection();
        }

        private void ToggleSelected()
        {
            var row = SelectedRow;
            if (row == null)
            {
                Ui.Info(this, "请先选择一台设备。");
                return;
            }
            var config = _services.Devices.GetConfig(row.Id);
            if (config == null) return;
            config.Enabled = !config.Enabled;
            _services.Devices.SaveConfig(config);
            ReloadDevicesInBackground(delegate { LoadData(); });
        }

        /// <summary>在后台线程重新加载/打开设备驱动（网络连接可能超时数秒），完成后回到界面线程刷新，避免界面卡死。</summary>
        private void ReloadDevicesInBackground(Action after)
        {
            if (_reloadingDevices)
            {
                Ui.Info(this, "设备驱动正在重新加载，请稍候…");
                return;
            }
            _reloadingDevices = true;
            var form = FindForm();
            try { if (form != null) form.Cursor = Cursors.WaitCursor; } catch { }
            Task.Factory.StartNew(delegate
            {
                try { _services.Devices.Reload(); }
                catch (Exception ex) { Logger.Warn("重新加载设备驱动异常: " + ex.Message); }
            }).ContinueWith(delegate
            {
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke(new Action(delegate
                    {
                        _reloadingDevices = false;
                        try { if (form != null && !form.IsDisposed) form.Cursor = Cursors.Default; } catch { }
                        if (IsDisposed) return;
                        if (after != null) after();
                    }));
                }
                catch { }
            });
        }

        private void AddDevice()
        {
            using (var dlg = new DeviceEditDialog(null, _services.Devices.DriverTypes))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Result == null) return;
                var saved = dlg.Result;
                try
                {
                    _services.Devices.SaveConfig(saved);
                }
                catch (Exception ex)
                {
                    Logger.Error("新增设备失败", ex);
                    Ui.Error(this, "保存设备配置失败：" + ex.Message);
                    return;
                }
                _selectedId = saved.Id;
                ReloadDevicesInBackground(delegate
                {
                    LoadData();
                    RestoreSelection();
                    var device = _services.DeviceManager.Get(saved.Id);
                    Ui.Info(this, "设备「" + saved.Name + "」已保存并重新加载驱动（当前状态：" + ShortState(device == null ? DeviceState.Offline : device.State) + "）。");
                });
            }
        }

        private void EditDevice()
        {
            var row = SelectedRow;
            if (row == null)
            {
                Ui.Info(this, "请先选择要编辑的设备。");
                return;
            }
            var config = _services.Devices.GetConfig(row.Id);
            if (config == null) return;
            using (var dlg = new DeviceEditDialog(config, _services.Devices.DriverTypes))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Result == null) return;
                var saved = dlg.Result;
                try
                {
                    _services.Devices.SaveConfig(saved);
                }
                catch (Exception ex)
                {
                    Logger.Error("编辑设备失败", ex);
                    Ui.Error(this, "保存设备配置失败：" + ex.Message);
                    return;
                }
                _selectedId = saved.Id;
                ReloadDevicesInBackground(delegate
                {
                    LoadData();
                    RestoreSelection();
                    Ui.Info(this, "设备「" + saved.Name + "」配置已更新并重新加载驱动。");
                });
            }
        }

        private void DeleteDevice()
        {
            var row = SelectedRow;
            if (row == null)
            {
                Ui.Info(this, "请先选择要删除的设备。");
                return;
            }
            if (!Ui.Confirm(this, "确认删除设备「" + row.Name + "」及其配置？删除后对应驱动将不再加载。")) return;
            try
            {
                _services.Devices.DeleteConfig(row.Id);
            }
            catch (Exception ex)
            {
                Logger.Error("删除设备失败", ex);
                Ui.Error(this, "删除设备失败：" + ex.Message);
                return;
            }
            _selectedId = 0;
            ReloadDevicesInBackground(delegate { LoadData(); });
        }

        private void TestSelected()
        {
            var row = SelectedRow;
            if (row == null)
            {
                Ui.Info(this, "请先选择一台设备。");
                return;
            }
            var device = FindDevice(row.Id);
            if (device == null)
            {
                Ui.Error(this, "设备驱动尚未加载。");
                return;
            }
            if (_testingDevice) return;
            _testingDevice = true;
            var form = FindForm();
            try { if (form != null) form.Cursor = Cursors.WaitCursor; } catch { }
            Task.Factory.StartNew(delegate
            {
                string detail;
                string stateText;
                try
                {
                    device.Open();
                    var metrics = device.GetMetrics();
                    detail = metrics.Count == 0 ? Localization.T("无指标返回", "No metrics returned") : string.Join(Localization.IsEnglish ? ", " : "，", metrics.Select(m => Localization.Tr(m.Name) + " " + LocalizationUi.MetricDisplay(m.Value, m.Unit)));
                    stateText = DisplayNames.Of(device.State);
                }
                catch (Exception ex)
                {
                    detail = Localization.Tr(ex.Message);
                    stateText = DisplayNames.Of(DeviceState.Fault);
                }
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke(new Action(delegate
                    {
                        _testingDevice = false;
                        try { if (form != null && !form.IsDisposed) form.Cursor = Cursors.Default; } catch { }
                        if (IsDisposed) return;
                        Ui.Info(this, "设备「" + device.Name + "」当前状态：" + stateText + "\n" + detail);
                        LoadData();
                    }));
                }
                catch { }
            });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _refreshTimer != null)
            {
                _refreshTimer.Stop();
                _refreshTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
