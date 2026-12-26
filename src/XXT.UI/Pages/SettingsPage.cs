using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Application;
using XXT.Domain;
using XXT.Infrastructure;
using XXT.UI.Dialogs;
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
            _btnMesLog.Click += delegate { OpenMesLog(); };
            foreach (var sw in new[] { _swMesScan, _swMesStart, _swMesCheckPrev, _swMesCheckUser, _swMesWorkOrder, _swMesAutoUpload, _swMesPass, _swMesFile, _swMesLenient })
            {
                sw.Click += delegate { UpdateMesFlowPreview(); };
                sw.MouseUp += delegate { UpdateMesFlowPreview(); };
            }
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

        private const int SettingsPadX = 18;
        private const int SettingsFieldH = 32;
        private const int SettingsGap = 12;
        private const int BasicCardH = 100;
        private const int LayoutCardH = 124;
        private const int RuntimeCardH = 134;
        private const int MesCardH = 346;
        private const int DataCardH = 200;

        private void LayoutCards()
        {
            if (_cardBasic == null || _layingOut) return;
            _layingOut = true;
            try
            {
                var viewW = Math.Max(0, _scroll.ClientSize.Width);
                var contentW = Math.Max(1060, Math.Min(1520, viewW - 48));
                var left = Math.Max(0, (viewW - contentW) / 2);
                var gap = SettingsGap;
                var colW = (contentW - gap) / 2;
                var rightW = contentW - gap - colW;
                var rightX = left + colW + gap;

                // 左列：基本设置 / 运行参数 / 数据维护
                var top = 12;
                var y = top;
                _cardBasic.SetBounds(left, y, colW, BasicCardH);
                y += BasicCardH + gap;
                _cardRuntime.SetBounds(left, y, colW, RuntimeCardH);
                y += RuntimeCardH + gap;
                _cardData.SetBounds(left, y, colW, DataCardH);
                y += DataCardH;
                var leftBottom = y;

                // 右列：通道布局 / MES 对接
                y = top;
                _cardLayout.SetBounds(rightX, y, rightW, LayoutCardH);
                y += LayoutCardH + gap;
                _cardMes.SetBounds(rightX, y, rightW, MesCardH);
                y += MesCardH;
                var rightBottom = y;

                var bottom = Math.Max(leftBottom, rightBottom);
                _btnSave.SetBounds(left, bottom + 14, 132, 40);
                _scroll.AutoScrollMinSize = new Size(0, bottom + 14 + 40 + 24);

                LayoutCardContents(colW, rightW);
            }
            finally
            {
                _layingOut = false;
            }
        }

        private static void PlaceInline(UILabel label, Control field, int x, int y, int fieldWidth)
        {
            label.Location = new Point(x, y + (SettingsFieldH - label.Height) / 2);
            field.SetBounds(x + label.Width + 8, y, Math.Max(40, fieldWidth), SettingsFieldH);
        }

        /// <summary>按卡片宽度紧凑排布各字段，避免右侧大面积留白并适配 1920×1080 工作区。</summary>
        private void LayoutCardContents(int leftW, int rightW)
        {
            const int pad = SettingsPadX;
            const int fieldH = SettingsFieldH;
            const int swW = 48;
            const int swH = 22;

            // 基本设置：两列“标签 + 输入框”
            {
                var inner = leftW - pad * 2;
                var g = 16;
                var half = (inner - g) / 2;
                var y = 54;
                PlaceInline(uILabel3, _txtSystemName, pad, y, half - uILabel3.Width - 8);
                PlaceInline(uILabel4, _txtStationName, pad + half + g, y, half - uILabel4.Width - 8);
            }

            // 通道布局：库位数 / 每库位行数 / 每库位列数 + 预览
            {
                var inner = rightW - pad * 2;
                var y = 54;
                var comboW = 78;
                var g = 16;
                var x = pad;
                PlaceInline(uILabel7, _cmbCabinets, x, y, comboW);
                x = _cmbCabinets.Right + g;
                PlaceInline(uILabel8, _cmbRows, x, y, comboW);
                x = _cmbRows.Right + g;
                PlaceInline(uILabel9, _cmbCols, x, y, comboW);
                _lblLayoutPreview.SetBounds(pad, y + fieldH + 6, inner, 18);
            }

            // 运行参数：两个开关一行，刷新间隔一行
            {
                var inner = leftW - pad * 2;
                var y = 54;
                var g = 16;
                var half = (inner - g) / 2;
                uILabel12.Location = new Point(pad, y + (26 - uILabel12.Height) / 2);
                _swSimulation.SetBounds(pad + half - swW, y + 2, swW, swH);
                var x2 = pad + half + g;
                uILabel13.Location = new Point(x2, y + (26 - uILabel13.Height) / 2);
                _swAutoDemo.SetBounds(x2 + half - swW, y + 2, swW, swH);
                var y2 = 88;
                uILabel14.Location = new Point(pad, y2 + (fieldH - uILabel14.Height) / 2);
                _txtRefresh.SetBounds(pad + uILabel14.Width + 8, y2, 96, fieldH);
                uILabel15.Location = new Point(_txtRefresh.Right + 10, y2 + (fieldH - uILabel15.Height) / 2);
            }

            // MES 对接：模式/地址、AppId/AppSecret、工厂/工位/测试连接/交互记录、结果、9 个场景开关、触发逻辑摘要
            {
                var inner = rightW - pad * 2;
                var y = 54;
                PlaceInline(uILabel18, _cmbMesMode, pad, y, 132);
                var x = _cmbMesMode.Right + 18;
                PlaceInline(uILabel19, _txtMesUrl, x, y, (rightW - pad) - (x + uILabel19.Width + 8));

                y = 92;
                PlaceInline(uILabel20, _txtAppId, pad, y, 126);
                x = _txtAppId.Right + 18;
                PlaceInline(uILabel21, _txtSecret, x, y, (rightW - pad) - (x + uILabel21.Width + 8));

                y = 130;
                PlaceInline(uILabel22, _txtFactory, pad, y, 88);
                x = _txtFactory.Right + 18;
                PlaceInline(uILabel23, _txtMesStation, x, y, 100);
                uIButton1.SetBounds(_txtMesStation.Right + 16, y, 92, fieldH);
                _btnMesLog.SetBounds(uIButton1.Right + 8, y, 76, fieldH);

                _lblMesResult.SetBounds(pad, 166, inner, 18);

                var labels = new[]
                {
                    uILabelMesScan, uILabelMesStart, uILabel25,
                    uILabel26, uILabelMesWorkOrder, uILabel24,
                    uILabelMesPass, uILabelMesFile, uILabel27
                };
                var switches = new[]
                {
                    _swMesScan, _swMesStart, _swMesCheckPrev,
                    _swMesCheckUser, _swMesWorkOrder, _swMesAutoUpload,
                    _swMesPass, _swMesFile, _swMesLenient
                };
                var g = 10;
                var groupW = (inner - g * 2) / 3;
                for (var i = 0; i < labels.Length; i++)
                {
                    var row = i / 3;
                    var col = i % 3;
                    var gx = pad + col * (groupW + g);
                    var gy = 188 + row * 28;
                    labels[i].Location = new Point(gx, gy + (swH - labels[i].Height) / 2);
                    switches[i].SetBounds(gx + groupW - swW, gy, swW, swH);
                }
                _lblMesFlow.SetBounds(pad, 274, inner, 60);
                UpdateMesFlowPreview();
            }

            // 数据维护：保留天数/清理、采样间隔、CSV 目录/浏览、提示与路径
            {
                var inner = leftW - pad * 2;
                var y = 54;
                PlaceInline(uILabel30, _txtRetention, pad, y, 70);
                uIButton2.SetBounds(_txtRetention.Right + 10, y, 108, fieldH);
                var x2 = uIButton2.Right + 16;
                PlaceInline(uILabelCsvInterval, _txtCsvInterval, x2, y, 58);
                uILabelCsvIntervalHint.Location = new Point(_txtCsvInterval.Right + 8, y + (fieldH - uILabelCsvIntervalHint.Height) / 2);

                var y2 = 92;
                PlaceInline(uILabelCsvDir, _txtCsvDir, pad, y2, (leftW - pad - 8 - 72) - (pad + uILabelCsvDir.Width + 8));
                _btnCsvBrowse.SetBounds(leftW - pad - 72, y2, 72, fieldH);

                uILabelCsvDirHint.SetBounds(pad, 130, inner, 16);
                _lblDbPath.SetBounds(pad, 150, inner, 36);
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
            _swMesScan.Active = settings.GetBool("MesCheckOnScan", true);
            _swMesStart.Active = settings.GetBool("MesCheckOnStart", false);
            _swMesWorkOrder.Active = settings.GetBool("MesFetchWorkOrder", true);
            _swMesAutoUpload.Active = settings.GetBool("MesAutoUpload", true);
            _swMesPass.Active = settings.GetBool("MesPassStation", true);
            _swMesFile.Active = settings.GetBool("MesUploadFile", true);
            _swMesCheckPrev.Active = settings.GetBool("MesCheckPrevious", true);
            _swMesCheckUser.Active = settings.GetBool("MesCheckUser", false);
            _swMesLenient.Active = !settings.GetBool("MesBlockOnError", false);
            UpdateMesFlowPreview();
            _lblDbPath.Text = "数据文件：" + AppPaths.DbFile + "\r\nCSV 目录：" + settings.CsvDirectory;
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
            settings.Set("MesCheckOnScan", _swMesScan.Active ? "true" : "false");
            settings.Set("MesCheckOnStart", _swMesStart.Active ? "true" : "false");
            settings.Set("MesFetchWorkOrder", _swMesWorkOrder.Active ? "true" : "false");
            settings.Set("MesAutoUpload", _swMesAutoUpload.Active ? "true" : "false");
            settings.Set("MesPassStation", _swMesPass.Active ? "true" : "false");
            settings.Set("MesUploadFile", _swMesFile.Active ? "true" : "false");
            settings.Set("MesCheckPrevious", _swMesCheckPrev.Active ? "true" : "false");
            settings.Set("MesCheckUser", _swMesCheckUser.Active ? "true" : "false");
            settings.Set("MesBlockOnError", _swMesLenient.Active ? "false" : "true");
            UpdateMesFlowPreview();
            settings.Set("CabinetCount", newCabinets.ToString(CultureInfo.InvariantCulture));
            settings.Set("SlotRows", newRows.ToString(CultureInfo.InvariantCulture));
            settings.Set("SlotCols", newCols.ToString(CultureInfo.InvariantCulture));

            if (layoutChanged)
            {
                _services.Engine.ReloadLayout();
                Logger.Info("通道布局修改为 " + newCabinets + " 库位 × " + newRows + " 行 × " + newCols + " 列。");
            }
            try { _services.Engine.ReloadCsvSampling(); } catch { }
            _lblDbPath.Text = "数据文件：" + AppPaths.DbFile + "\r\nCSV 目录：" + settings.CsvDirectory;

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

        private void UpdateMesFlowPreview()
        {
            if (_lblMesFlow == null || _swMesScan == null) return;
            _lblMesFlow.Text = MesService.DescribeFlow(
                _cmbMesMode.SelectedIndex > 0,
                _swMesScan.Active,
                _swMesStart.Active,
                _swMesCheckPrev.Active,
                _swMesCheckUser.Active,
                _swMesWorkOrder.Active,
                _swMesAutoUpload.Active,
                _swMesPass.Active,
                _swMesFile.Active,
                !_swMesLenient.Active);
        }

        private void OpenMesLog()
        {
            using (var dlg = new MesLogDialog(_services))
            {
                dlg.ShowDialog(FindForm());
            }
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
