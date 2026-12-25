using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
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
                g.DrawString("设备详情", titleFont, titleBrush, 14, 11);
            }

            if (_config == null)
            {
                using (var font = Theme.Font(9f))
                using (var brush = new SolidBrush(Theme.LightText))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString("请在左侧选择一台设备查看详情", font, brush, new RectangleF(0, 50, w, h - 70), sf);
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
                g.DrawString("类型  " + DisplayNames.Of(_config.Category) + " · " + _config.DriverType, font, muted, 14, 70);
                g.DrawString("地址  " + (string.IsNullOrEmpty(_config.Address) ? "—" : _config.Address), font, muted, 14, 89);
                g.DrawString("说明  " + (string.IsNullOrEmpty(_config.Remark) ? "—" : _config.Remark), font, muted, 14, 108);
            }

            using (var pen = new Pen(Theme.Border))
            {
                g.DrawLine(pen, 14, 131, w - 14, 131);
            }
            using (var titleFont = Theme.Font(9f, FontStyle.Bold))
            using (var titleBrush = new SolidBrush(Theme.Text))
            {
                g.DrawString("实时指标", titleFont, titleBrush, 14, 139);
            }

            if (_metrics.Count == 0)
            {
                using (var font = Theme.Font(8.8f))
                using (var brush = new SolidBrush(Theme.LightText))
                {
                    g.DrawString("暂无指标数据", font, brush, 14, 166);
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
                    g.DrawString(metric.Name, nameFont, nameBrush, 14, y + 2);
                    g.DrawString(metric.Display, valueFont, valueBrush, new RectangleF(14, y, w - 28, 20), right);
                    g.DrawLine(sep, 14, y + 25, w - 14, y + 25);
                    y += 31;
                }
            }
        }
    }

    public class DevicePage : UserControl, IPageActivated
    {
        private readonly AppServices _services;
        private readonly User _user;
        private Panel _toolbar;
        private RoundedPanel _gridCard;
        private DeviceDetailPanel _detail;
        private UIDataGridView _grid;
        private UILabel _lblCount;
        private Timer _refreshTimer;
        private BindingList<DeviceRow> _rows;
        private long _selectedId;

        public DevicePage(AppServices services, User user)
        {
            _services = services;
            _user = user;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            BuildUi();
        }

        private void BuildUi()
        {
            _toolbar = new Panel { BackColor = Theme.Bg };
            Controls.Add(_toolbar);

            var btnReload = Ui.Button("重载驱动", Theme.Primary, 96, 36, delegate
            {
                _services.Devices.Reload();
                LoadData();
                Ui.Info(this, "已重新加载全部设备驱动。");
            });
            btnReload.Location = new Point(0, 2);
            _toolbar.Controls.Add(btnReload);

            var btnToggle = Ui.GhostButton("启用 / 停用", Theme.Primary, 104, 36, delegate { ToggleSelected(); });
            btnToggle.Location = new Point(106, 2);
            _toolbar.Controls.Add(btnToggle);

            var btnTest = Ui.GhostButton("连接测试", Theme.Success, 96, 36, delegate { TestSelected(); });
            btnTest.Location = new Point(220, 2);
            _toolbar.Controls.Add(btnTest);

            var btnRefresh = Ui.GhostButton("刷新列表", Theme.Muted, 96, 36, delegate { LoadData(); });
            btnRefresh.Location = new Point(326, 2);
            _toolbar.Controls.Add(btnRefresh);

            var btnAdd = Ui.Button("新增设备", Theme.Primary, 96, 36, delegate { AddDevice(); });
            btnAdd.Location = new Point(430, 2);
            _toolbar.Controls.Add(btnAdd);

            var btnEdit = Ui.GhostButton("编辑配置", Theme.Primary, 96, 36, delegate { EditDevice(); });
            btnEdit.Location = new Point(532, 2);
            _toolbar.Controls.Add(btnEdit);

            var btnDelete = Ui.GhostButton("删除设备", Theme.Danger, 96, 36, delegate { DeleteDevice(); });
            btnDelete.Location = new Point(634, 2);
            _toolbar.Controls.Add(btnDelete);

            _lblCount = new UILabel { AutoSize = false, Font = Theme.Font(8.8f), ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleRight, StyleCustomMode = true };
            _toolbar.Controls.Add(_lblCount);

            _gridCard = new RoundedPanel { Padding = new Padding(8, 6, 8, 8) };
            Controls.Add(_gridCard);

            _grid = new UIDataGridView { Dock = DockStyle.Fill };
            Ui.StyleGrid(_grid);
            Ui.AddColumns(_grid, new[]
            {
                new ColSpec { Header = "设备名称", Property = "Name", Weight = 160, Bold = true },
                new ColSpec { Header = "类别", Property = "CategoryText", Weight = 96 },
                new ColSpec { Header = "驱动类型", Property = "DriverType", Weight = 128 },
                new ColSpec { Header = "通讯地址", Property = "Address", Weight = 118 },
                new ColSpec { Header = "启用", Property = "EnabledText", Weight = 52 },
                new ColSpec { Header = "状态", Property = "StateText", Weight = 80 },
                new ColSpec { Header = "实时指标", Property = "MetricsText", Weight = 138 }
            });
            _grid.SelectionChanged += delegate { SyncSelection(); };
            _grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) ToggleSelected(); };
            _gridCard.Controls.Add(_grid);

            _detail = new DeviceDetailPanel();
            Controls.Add(_detail);

            _refreshTimer = new Timer { Interval = 1200 };
            _refreshTimer.Tick += delegate { RefreshStates(); };

            _detail.SetData(null, DeviceState.Offline, null);
            _built = true;
        }

        private bool _built;

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (!_built) return;
            if (_toolbar == null) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            _toolbar.SetBounds(0, 0, w, 44);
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
            _lblCount.Text = "共 " + rows.Count + " 台设备，在线 " + _services.DeviceManager.OnlineCount + " 台";
            RestoreSelection();
        }

        private static string ShortState(DeviceState state)
        {
            switch (state)
            {
                case DeviceState.Idle: return "待机";
                case DeviceState.Running: return "运行";
                case DeviceState.Fault: return "故障";
                default: return "离线";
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
            return string.Join(" · ", metrics.Take(3).Select(m => m.Name + " " + m.Display));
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
            _services.Devices.Reload();
            LoadData();
        }

        private void AddDevice()
        {
            using (var dlg = new DeviceEditDialog(null, _services.Devices.DriverTypes))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Result == null) return;
                try
                {
                    _services.Devices.SaveConfig(dlg.Result);
                    _services.Devices.Reload();
                    _selectedId = dlg.Result.Id;
                    LoadData();
                    RestoreSelection();
                    Ui.Info(this, "设备「" + dlg.Result.Name + "」已保存并重新加载驱动（当前状态：" + ShortState(_services.DeviceManager.Get(dlg.Result.Id) == null ? DeviceState.Offline : _services.DeviceManager.Get(dlg.Result.Id).State) + "）。");
                }
                catch (Exception ex)
                {
                    Logger.Error("新增设备失败", ex);
                    Ui.Error(this, "保存设备配置失败：" + ex.Message);
                }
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
                try
                {
                    _services.Devices.SaveConfig(dlg.Result);
                    _services.Devices.Reload();
                    _selectedId = dlg.Result.Id;
                    LoadData();
                    RestoreSelection();
                    Ui.Info(this, "设备「" + dlg.Result.Name + "」配置已更新并重新加载驱动。");
                }
                catch (Exception ex)
                {
                    Logger.Error("编辑设备失败", ex);
                    Ui.Error(this, "保存设备配置失败：" + ex.Message);
                }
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
                _services.Devices.Reload();
                _selectedId = 0;
                LoadData();
            }
            catch (Exception ex)
            {
                Logger.Error("删除设备失败", ex);
                Ui.Error(this, "删除设备失败：" + ex.Message);
            }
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
            device.Open();
            var metrics = device.GetMetrics();
            var detail = metrics.Count == 0 ? "无指标返回" : string.Join("，", metrics.Select(m => m.Name + " " + m.Display));
            Ui.Info(this, "设备「" + device.Name + "」当前状态：" + DisplayNames.Of(device.State) + "\n" + detail);
            LoadData();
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
