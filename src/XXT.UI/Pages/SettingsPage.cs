using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Application;
using XXT.Domain;
using XXT.Infrastructure;
using XXT.UI.Forms;

namespace XXT.UI.Pages
{
    public class SettingsPage : UserControl, IPageActivated
    {
        private readonly AppServices _services;
        private Panel _scroll;
        private RoundedPanel _cardBasic;
        private RoundedPanel _cardLayout;
        private RoundedPanel _cardRuntime;
        private RoundedPanel _cardMes;
        private RoundedPanel _cardData;
        private UITextBox _txtSystemName;
        private UITextBox _txtStationName;
        private UISwitch _swSimulation;
        private UISwitch _swAutoDemo;
        private UITextBox _txtRefresh;
        private UITextBox _txtRetention;
        private UIComboBox _cmbCabinets;
        private UIComboBox _cmbRows;
        private UIComboBox _cmbCols;
        private UILabel _lblLayoutPreview;
        private UIComboBox _cmbMesMode;
        private UITextBox _txtMesUrl;
        private UITextBox _txtAppId;
        private UITextBox _txtSecret;
        private UITextBox _txtFactory;
        private UITextBox _txtMesStation;
        private UILabel _lblMesResult;
        private UILabel _lblDbPath;
        private UISwitch _swMesAutoUpload;
        private UISwitch _swMesCheckPrev;
        private UISwitch _swMesCheckUser;
        private UISwitch _swMesLenient;
        private UIButton _btnSave;
        private bool _layingOut;

        public SettingsPage(AppServices services)
        {
            _services = services;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            BuildUi();
        }

        private void BuildUi()
        {
            _scroll = new Panel { AutoScroll = true, BackColor = Theme.Bg };
            Controls.Add(_scroll);
            _scroll.Resize += delegate { if (!_layingOut) LayoutCards(); };

            BuildBasicCard();
            BuildLayoutCard();
            BuildRuntimeCard();
            BuildMesCard();
            BuildDataCard();

            _btnSave = Ui.Button("保存设置", Theme.Primary, 128, 42, delegate { SaveSettings(false); });
            _scroll.Controls.Add(_btnSave);
            _built = true;
        }

        private static UILabel CardTitle(RoundedPanel card, string title, string subtitle)
        {
            var lblTitle = Ui.Label(title, 10.5f, Theme.Text, true);
            lblTitle.Location = new Point(20, 14);
            card.Controls.Add(lblTitle);
            var lblSub = Ui.Label(subtitle, 8.2f, Theme.Muted);
            lblSub.Location = new Point(20, 38);
            card.Controls.Add(lblSub);
            return lblTitle;
        }

        private void BuildBasicCard()
        {
            _cardBasic = new RoundedPanel();
            CardTitle(_cardBasic, "基本设置", "系统显示名称与站点标识，保存后下次启动生效");

            var l1 = Ui.Label("系统名称", 9f, Theme.Text, true);
            l1.Location = new Point(20, 66);
            _cardBasic.Controls.Add(l1);
            _txtSystemName = Ui.TextBox(320, "例如：XXT 老化测试系统", 36);
            _txtSystemName.Location = new Point(20, 88);
            _cardBasic.Controls.Add(_txtSystemName);

            var l2 = Ui.Label("站点名称", 9f, Theme.Text, true);
            l2.Location = new Point(370, 66);
            _cardBasic.Controls.Add(l2);
            _txtStationName = Ui.TextBox(320, "例如：A 线老化测试站", 36);
            _txtStationName.Location = new Point(370, 88);
            _cardBasic.Controls.Add(_txtStationName);

            _scroll.Controls.Add(_cardBasic);
        }

        private UIComboBox CountCombo(int x, int y)
        {
            var items = new string[8];
            for (var i = 0; i < 8; i++) items[i] = (i + 1).ToString();
            var combo = Ui.Combo(92, items, 34);
            combo.Location = new Point(x, y);
            combo.SelectedIndexChanged += delegate { UpdateLayoutPreview(); };
            return combo;
        }

        private void BuildLayoutCard()
        {
            _cardLayout = new RoundedPanel();
            CardTitle(_cardLayout, "通道布局", "配置库位数与每个库位的产品行列，通道卡片按此矩阵排布；保存后立即生效并重置全部通道");

            var l1 = Ui.Label("库位数", 9f, Theme.Text, true);
            l1.Location = new Point(20, 64);
            _cardLayout.Controls.Add(l1);
            _cmbCabinets = CountCombo(130, 56);
            _cardLayout.Controls.Add(_cmbCabinets);

            var l2 = Ui.Label("每库位行数", 9f, Theme.Text, true);
            l2.Location = new Point(246, 64);
            _cardLayout.Controls.Add(l2);
            _cmbRows = CountCombo(346, 56);
            _cardLayout.Controls.Add(_cmbRows);

            var l3 = Ui.Label("每库位列数", 9f, Theme.Text, true);
            l3.Location = new Point(462, 64);
            _cardLayout.Controls.Add(l3);
            _cmbCols = CountCombo(562, 56);
            _cardLayout.Controls.Add(_cmbCols);

            _lblLayoutPreview = new UILabel
            {
                AutoSize = false,
                Location = new Point(20, 104),
                Size = new Size(820, 24),
                Font = Theme.Mono(9f, FontStyle.Bold),
                ForeColor = Theme.Primary,
                Text = string.Empty,
                StyleCustomMode = true
            };
            _cardLayout.Controls.Add(_lblLayoutPreview);

            _scroll.Controls.Add(_cardLayout);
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

        private void BuildRuntimeCard()
        {
            _cardRuntime = new RoundedPanel();
            CardTitle(_cardRuntime, "运行参数", "流程引擎与界面刷新相关参数");

            var l1 = Ui.Label("模拟模式（不连接真实硬件，使用仿真设备运行）", 9f, Theme.Text, true);
            l1.Location = new Point(20, 62);
            _cardRuntime.Controls.Add(l1);
            _swSimulation = Ui.Switch(true);
            _swSimulation.Location = new Point(340, 56);
            _cardRuntime.Controls.Add(_swSimulation);

            var l2 = Ui.Label("自动演示（空闲通道自动开始老化，用于展示流程）", 9f, Theme.Text, true);
            l2.Location = new Point(20, 108);
            _cardRuntime.Controls.Add(l2);
            _swAutoDemo = Ui.Switch(true);
            _swAutoDemo.Location = new Point(340, 102);
            _cardRuntime.Controls.Add(_swAutoDemo);

            var l3 = Ui.Label("刷新间隔 (ms)", 9f, Theme.Text, true);
            l3.Location = new Point(20, 158);
            _cardRuntime.Controls.Add(l3);
            _txtRefresh = Ui.TextBox(120, "1000", 36);
            _txtRefresh.Location = new Point(340, 150);
            _cardRuntime.Controls.Add(_txtRefresh);
            var lHint = Ui.Label("建议 500 ~ 5000，修改后重启程序生效", 8.2f, Theme.Muted);
            lHint.Location = new Point(474, 160);
            _cardRuntime.Controls.Add(lHint);

            _scroll.Controls.Add(_cardRuntime);
        }

        private void BuildMesCard()
        {
            _cardMes = new RoundedPanel();
            CardTitle(_cardMes, "MES 对接", "保留 REST（Token）/ WebService / Sajet 三种协议模板，可按客户要求扩展");

            var l1 = Ui.Label("MES 模式", 9f, Theme.Text, true);
            l1.Location = new Point(20, 66);
            _cardMes.Controls.Add(l1);
            _cmbMesMode = Ui.Combo(180, new[] { "未启用", "模拟 MES", "REST 接口", "WebService", "Sajet 接口" }, 36);
            _cmbMesMode.Location = new Point(130, 60);
            _cardMes.Controls.Add(_cmbMesMode);

            var l2 = Ui.Label("MES 地址", 9f, Theme.Text, true);
            l2.Location = new Point(20, 112);
            _cardMes.Controls.Add(l2);
            _txtMesUrl = Ui.TextBox(460, "例如：http://127.0.0.1:8080", 36);
            _txtMesUrl.Location = new Point(130, 106);
            _cardMes.Controls.Add(_txtMesUrl);

            var l3 = Ui.Label("AppId", 9f, Theme.Text, true);
            l3.Location = new Point(20, 158);
            _cardMes.Controls.Add(l3);
            _txtAppId = Ui.TextBox(180, "应用标识", 36);
            _txtAppId.Location = new Point(130, 152);
            _cardMes.Controls.Add(_txtAppId);

            var l4 = Ui.Label("AppSecret", 9f, Theme.Text, true);
            l4.Location = new Point(370, 158);
            _cardMes.Controls.Add(l4);
            _txtSecret = Ui.TextBox(220, "应用密钥", 36);
            _txtSecret.Location = new Point(470, 152);
            _txtSecret.PasswordChar = '●';
            _cardMes.Controls.Add(_txtSecret);

            var l5 = Ui.Label("工厂代码", 9f, Theme.Text, true);
            l5.Location = new Point(20, 204);
            _cardMes.Controls.Add(l5);
            _txtFactory = Ui.TextBox(120, "F01", 36);
            _txtFactory.Location = new Point(130, 198);
            _cardMes.Controls.Add(_txtFactory);

            var l6 = Ui.Label("工位代码", 9f, Theme.Text, true);
            l6.Location = new Point(290, 204);
            _cardMes.Controls.Add(l6);
            _txtMesStation = Ui.TextBox(160, "AGING-01", 36);
            _txtMesStation.Location = new Point(370, 198);
            _cardMes.Controls.Add(_txtMesStation);

            var btnTest = Ui.GhostButton("测试连接", Theme.Primary, 104, 36, delegate { TestMes(); });
            btnTest.Location = new Point(556, 198);
            _cardMes.Controls.Add(btnTest);

            _lblMesResult = new UILabel
            {
                AutoSize = false,
                Location = new Point(672, 202),
                Size = new Size(300, 28),
                Font = Theme.Font(8.8f, FontStyle.Bold),
                ForeColor = Theme.Muted,
                Text = "尚未测试",
                StyleCustomMode = true
            };
            _cardMes.Controls.Add(_lblMesResult);

            var lAuto = Ui.Label("自动上传结果", 9f, Theme.Text, true);
            lAuto.Location = new Point(20, 246);
            _cardMes.Controls.Add(lAuto);
            _swMesAutoUpload = Ui.Switch(true);
            _swMesAutoUpload.Location = new Point(122, 242);
            _cardMes.Controls.Add(_swMesAutoUpload);

            var lPrev = Ui.Label("校验前工序", 9f, Theme.Text, true);
            lPrev.Location = new Point(230, 246);
            _cardMes.Controls.Add(lPrev);
            _swMesCheckPrev = Ui.Switch(true);
            _swMesCheckPrev.Location = new Point(320, 242);
            _cardMes.Controls.Add(_swMesCheckPrev);

            var lCert = Ui.Label("校验人员资质", 9f, Theme.Text, true);
            lCert.Location = new Point(428, 246);
            _cardMes.Controls.Add(lCert);
            _swMesCheckUser = Ui.Switch(false);
            _swMesCheckUser.Location = new Point(530, 242);
            _cardMes.Controls.Add(_swMesCheckUser);

            var lLenient = Ui.Label("MES 异常放行", 9f, Theme.Text, true);
            lLenient.Location = new Point(638, 246);
            _cardMes.Controls.Add(lLenient);
            _swMesLenient = Ui.Switch(true);
            _swMesLenient.Location = new Point(738, 242);
            _cardMes.Controls.Add(_swMesLenient);

            _scroll.Controls.Add(_cardMes);
        }

        private void BuildDataCard()
        {
            _cardData = new RoundedPanel();
            CardTitle(_cardData, "数据维护", "SQLite 单机存储，预留数据访问接口，可平滑切换数据库");

            var l1 = Ui.Label("数据保留天数", 9f, Theme.Text, true);
            l1.Location = new Point(20, 66);
            _cardData.Controls.Add(l1);
            _txtRetention = Ui.TextBox(110, "180", 36);
            _txtRetention.Location = new Point(130, 58);
            _cardData.Controls.Add(_txtRetention);

            var btnClean = Ui.GhostButton("清理过期数据", Theme.Warning, 130, 36, delegate { CleanExpired(); });
            btnClean.Location = new Point(260, 58);
            _cardData.Controls.Add(btnClean);

            _lblDbPath = new UILabel
            {
                AutoSize = false,
                Location = new Point(20, 108),
                Size = new Size(820, 22),
                Font = Theme.Font(8.4f),
                ForeColor = Theme.Muted,
                Text = "数据文件：" + AppPaths.DbFile,
                StyleCustomMode = true
            };
            _cardData.Controls.Add(_lblDbPath);

            _scroll.Controls.Add(_cardData);
        }

        private bool _built;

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
                var heights = new[] { 146, 150, 208, 300, 146 };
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
            _lblDbPath.Text = "数据文件：" + AppPaths.DbFile;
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

            if (!silent)
            {
                Logger.Info("系统设置已保存。");
                if (layoutChanged)
                {
                    Ui.Info(this, "设置已保存。通道布局已更新为 " + newCabinets + " 库位 × " + newRows + " 行 × " + newCols + " 列（共 " + (newCabinets * newRows * newCols) + " 个通道），全部通道已重置为空闲。\n刷新间隔、系统名称将在重启程序后生效。");
                }
                else
                {
                    Ui.Info(this, "设置已保存。部分参数（刷新间隔、系统名称）将在重启程序后生效。");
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
