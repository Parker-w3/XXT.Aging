using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Application;
using XXT.Domain;
using XXT.Infrastructure;
using XXT.UI.Forms;

namespace XXT.UI.Pages
{
    public partial class SettingsPage : UserControl, IPageActivated
    {
        private readonly AppServices _services;
        private bool _layingOut;
        private bool _built;

        public SettingsPage()
        {
            InitializeComponent();
            WireEvents();
        }

        public SettingsPage(AppServices services) : this()
        {
            _services = services;
            DoubleBuffered = true;
            _built = true;
        }

        private void WireEvents()
        {
            _scroll.Resize += delegate { if (!_layingOut) LayoutCards(); };
            _cmbCabinets.SelectedIndexChanged += delegate { UpdateLayoutPreview(); };
            _cmbRows.SelectedIndexChanged += delegate { UpdateLayoutPreview(); };
            _cmbCols.SelectedIndexChanged += delegate { UpdateLayoutPreview(); };
            _btnSave.Click += delegate { SaveSettings(false); };
            _btnCsvBrowse.Click += delegate { BrowseCsvDir(); };
            uIButton1.Click += delegate { TestMes(); };
            uIButton2.Click += delegate { CleanExpired(); };
        }

        private void UpdateLayoutPreview()
        {
            if (_lblLayoutPreview == null) return;
            var cabinets = _cmbCabinets == null ? 2 : _cmbCabinets.SelectedIndex + 1;
            var rows = _cmbRows == null ? 2 : _cmbRows.SelectedIndex + 1;
            var cols = _cmbCols == null ? 2 : _cmbCols.SelectedIndex + 1;
            var total = cabinets * rows * cols;
            _lblLayoutPreview.Text = "当前布局：" + cabinets + " 库位 × " + rows + " 行 × " + cols + " 列  =  " + total + " 个通道（上限 64）";
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (!_built) return;
            if (_scroll != null) _scroll.SetBounds(0, 0, ClientSize.Width, ClientSize.Height);
            LayoutCards();
        }

        private void LayoutCards()
        {
            if (_cardBasic == null || _layingOut) return;
            _layingOut = true;
            try
            {
                var width = Math.Max(820, _scroll.ClientSize.Width - 24);
                var y = 0;
                var cards = new[] { _cardBasic, _cardLayout, _cardRuntime, _cardMes, _cardData };
                var heights = new[] { 146, 150, 208, 300, 238 };
                for (var i = 0; i < cards.Length; i++)
                {
                    cards[i].SetBounds(0, y, width, heights[i]);
                    y += heights[i] + 14;
                }
                _btnSave.Location = new Point(0, y + 4);
                _scroll.AutoScrollMinSize = new Size(0, y + 60);
            }
            finally
            {
                _layingOut = false;
            }
        }

        public void OnActivated()
        {
            LoadSettings();
        }

        private void LoadSettings()
        {
            var settings = _services.Settings;
            _txtSystemName.Text = settings.Get("SystemName", "XXT 老化测试系统");
            _txtStationName.Text = settings.Get("StationName", "A 线老化测试站");
            _cmbCabinets.SelectedIndex = Math.Max(0, Math.Min(7, settings.CabinetCount - 1));
            _cmbRows.SelectedIndex = Math.Max(0, Math.Min(7, settings.SlotRows - 1));
            _cmbCols.SelectedIndex = Math.Max(0, Math.Min(7, settings.SlotCols - 1));
            UpdateLayoutPreview();
            _swSimulation.Active = settings.Simulation;
            _swAutoDemo.Active = settings.AutoDemo;
            _txtRefresh.Text = settings.Get("RefreshIntervalMs", "1000");
            _txtRetention.Text = settings.Get("DataRetentionDays", "180");
            _txtCsvDir.Text = settings.Get("CsvDirectory", string.Empty);
            _txtCsvInterval.Text = settings.Get("CsvSampleIntervalMs", "1000");
            _cmbMesMode.SelectedIndex = Math.Max(0, Math.Min(4, (int)settings.MesMode));
            _txtMesUrl.Text = settings.Get("MesBaseUrl", string.Empty);
            _txtAppId.Text = settings.Get("MesAppId", "xxt-aging");
            _txtSecret.Text = settings.Get("MesAppSecret", string.Empty);
            _txtFactory.Text = settings.Get("MesFactory", "F01");
            _txtMesStation.Text = settings.Get("MesStation", "AGING-01");
            _lblMesResult.Text = "尚未测试";
            _lblMesResult.ForeColor = Theme.Muted;
            _swMesAutoUpload.Active = settings.GetBool("MesAutoUpload", true);
            _swMesCheckPrev.Active = settings.GetBool("MesCheckPrevious", true);
            _swMesCheckUser.Active = settings.GetBool("MesCheckUser", false);
            _swMesLenient.Active = !settings.GetBool("MesBlockOnError", false);
            _lblDbPath.Text = "数据文件：" + AppPaths.DbFile + "　　CSV 目录：" + settings.CsvDirectory;
        }

        private void BrowseCsvDir()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择产品数据 CSV 保存目录";
                dlg.ShowNewFolderButton = true;
                var current = _txtCsvDir == null ? string.Empty : (_txtCsvDir.Text ?? string.Empty).Trim();
                try
                {
                    var resolved = string.IsNullOrEmpty(current)
                        ? _services.Settings.CsvDirectory
                        : (Path.IsPathRooted(current) ? current : Path.Combine(AppPaths.BaseDir, current));
                    if (Directory.Exists(resolved)) dlg.SelectedPath = resolved;
                }
                catch { }
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath))
                {
                    _txtCsvDir.Text = dlg.SelectedPath;
                }
            }
        }

        private bool SaveSettings(bool silent)
        {
            int refresh, retention;
            if (string.IsNullOrWhiteSpace(_txtSystemName.Text)) { if (!silent) Ui.Error(this, "请填写系统名称。"); return false; }
            if (!int.TryParse(_txtRefresh.Text.Trim(), out refresh) || refresh < 200 || refresh > 60000)
            {
                if (!silent) Ui.Error(this, "刷新间隔应为 200 ~ 60000 毫秒之间的整数。");
                return false;
            }
            if (!int.TryParse(_txtRetention.Text.Trim(), out retention) || retention < 1 || retention > 3650)
            {
                if (!silent) Ui.Error(this, "数据保留天数应为 1 ~ 3650 之间的整数。");
                return false;
            }
            int csvInterval;
            if (!int.TryParse((_txtCsvInterval.Text ?? string.Empty).Trim(), out csvInterval) || csvInterval < 100 || csvInterval > 60000)
            {
                if (!silent) Ui.Error(this, "产品数据采样间隔应为 100 ~ 60000 毫秒之间的整数（可设 1000 或更短）。");
                return false;
            }
            var csvDirRaw = (_txtCsvDir.Text ?? string.Empty).Trim();
            if (csvDirRaw.Length > 0)
            {
                try
                {
                    var resolved = Path.IsPathRooted(csvDirRaw) ? csvDirRaw : Path.Combine(AppPaths.BaseDir, csvDirRaw);
                    if (!Directory.Exists(resolved)) Directory.CreateDirectory(resolved);
                }
                catch (Exception ex)
                {
                    if (!silent) Ui.Error(this, "CSV 保存目录无效或无法创建：" + ex.Message);
                    return false;
                }
            }

            var settings = _services.Settings;
            var oldCabinets = settings.CabinetCount;
            var oldRows = settings.SlotRows;
            var oldCols = settings.SlotCols;
            var newCabinets = _cmbCabinets.SelectedIndex + 1;
            var newRows = _cmbRows.SelectedIndex + 1;
            var newCols = _cmbCols.SelectedIndex + 1;
            var layoutChanged = oldCabinets != newCabinets || oldRows != newRows || oldCols != newCols;

            settings.Set("SystemName", _txtSystemName.Text.Trim());
            settings.Set("StationName", _txtStationName.Text.Trim());
            settings.Set("Simulation", _swSimulation.Active ? "true" : "false");
            settings.Set("AutoDemo", _swAutoDemo.Active ? "true" : "false");
            settings.Set("RefreshIntervalMs", refresh.ToString(CultureInfo.InvariantCulture));
            settings.Set("DataRetentionDays", retention.ToString(CultureInfo.InvariantCulture));
            settings.Set("CsvDirectory", csvDirRaw);
            settings.Set("CsvSampleIntervalMs", csvInterval.ToString(CultureInfo.InvariantCulture));
            settings.Set("MesMode", ((MesMode)_cmbMesMode.SelectedIndex).ToString());
            settings.Set("MesBaseUrl", (_txtMesUrl.Text ?? string.Empty).Trim());
            settings.Set("MesAppId", (_txtAppId.Text ?? string.Empty).Trim());
            settings.Set("MesAppSecret", _txtSecret.Text ?? string.Empty);
            settings.Set("MesFactory", (_txtFactory.Text ?? string.Empty).Trim());
            settings.Set("MesStation", (_txtMesStation.Text ?? string.Empty).Trim());
            settings.Set("MesAutoUpload", _swMesAutoUpload.Active ? "true" : "false");
            settings.Set("MesCheckPrevious", _swMesCheckPrev.Active ? "true" : "false");
            settings.Set("MesCheckUser", _swMesCheckUser.Active ? "true" : "false");
            settings.Set("MesBlockOnError", _swMesLenient.Active ? "false" : "true");
            settings.Set("CabinetCount", newCabinets.ToString(CultureInfo.InvariantCulture));
            settings.Set("SlotRows", newRows.ToString(CultureInfo.InvariantCulture));
            settings.Set("SlotCols", newCols.ToString(CultureInfo.InvariantCulture));

            if (layoutChanged)
            {
                _services.Engine.ReloadLayout();
                Logger.Info("通道布局修改为 " + newCabinets + " 库位 × " + newRows + " 行 × " + newCols + " 列。");
            }
            try { _services.Engine.ReloadCsvSampling(); } catch { }
            _lblDbPath.Text = "数据文件：" + AppPaths.DbFile + "　　CSV 目录：" + settings.CsvDirectory;

            if (!silent)
            {
                Logger.Info("系统设置已保存。");
                if (layoutChanged)
                {
                    Ui.Info(this, "设置已保存。通道布局已更新为 " + newCabinets + " 库位 × " + newRows + " 行 × " + newCols + " 列（共 " + (newCabinets * newRows * newCols) + " 个通道），全部通道已重置为空闲。\nCSV 保存目录与采样间隔已立即生效；刷新间隔、系统名称将在重启程序后生效。");
                }
                else
                {
                    Ui.Info(this, "设置已保存。CSV 保存目录与采样间隔已立即生效；刷新间隔、系统名称将在重启程序后生效。");
                }
            }
            return true;
        }

        private void TestMes()
        {
            if (!SaveSettings(true)) return;
            string message;
            var ok = _services.Mes.TestConnection(out message);
            _lblMesResult.Text = message;
            _lblMesResult.ForeColor = ok ? Theme.Success : Theme.Danger;
        }

        private void CleanExpired()
        {
            int retention;
            if (!int.TryParse(_txtRetention.Text.Trim(), out retention) || retention < 1)
            {
                Ui.Error(this, "请先填写正确的数据保留天数。");
                return;
            }
            if (!Ui.Confirm(this, "确认清理 " + retention + " 天之前的测试记录？此操作不可恢复。")) return;
            var removed = _services.Reports.CleanupExpired(retention);
            Ui.Info(this, "已清理 " + removed + " 条过期测试记录。");
        }
    }
}
