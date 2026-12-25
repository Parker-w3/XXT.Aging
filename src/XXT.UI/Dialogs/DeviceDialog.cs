using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Domain;

namespace XXT.UI.Dialogs
{
    /// <summary>设备配置新增/编辑对话框：选择驱动类型、通讯地址与 JSON 驱动参数。</summary>
    public class DeviceEditDialog : Form
    {
        private readonly DeviceConfig _existing;
        private readonly DeviceCategory[] _categories = (DeviceCategory[])Enum.GetValues(typeof(DeviceCategory));
        private UITextBox _txtName;
        private UIComboBox _cmbCategory;
        private UIComboBox _cmbDriver;
        private UITextBox _txtAddress;
        private UITextBox _txtRemark;
        private TextBox _txtParameters;
        private UISwitch _swEnabled;
        private UILabel _lblError;
        private bool _loading;

        public DeviceEditDialog(DeviceConfig existing, IList<string> driverTypes)
        {
            _existing = existing;
            DriverTypes = driverTypes ?? new List<string>();
            BuildUi();
            LoadData();
        }

        public IList<string> DriverTypes { get; private set; }
        public DeviceConfig Result { get; private set; }

        private void BuildUi()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(640, 660);
            BackColor = Color.White;
            Font = Theme.Font(9.5f);
            DoubleBuffered = true;
            KeyPreview = true;
            Text = _existing == null ? "新增设备" : "编辑设备";

            var lblTitle = Ui.Label(_existing == null ? "新增设备" : "编辑设备", 9.8f, Theme.ChromeText, true);
            lblTitle.AutoSize = false;
            lblTitle.BackColor = Theme.Chrome;
            lblTitle.TextAlign = ContentAlignment.MiddleLeft;
            lblTitle.SetBounds(16, 0, 360, 34);
            Controls.Add(lblTitle);

            var btnClose = new ChromeButton { Kind = ChromeButtonKind.Close, Location = new Point(640 - 44, 0), Size = new Size(44, 34) };
            btnClose.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(btnClose);

            AddLabel("设备名称", 22, 50);
            _txtName = Ui.TextBox(270, "例如：温箱 1#", 36);
            _txtName.Location = new Point(22, 72);
            Controls.Add(_txtName);

            AddLabel("设备类别", 308, 50);
            var catItems = new List<string>();
            foreach (var c in _categories) catItems.Add(DisplayNames.Of(c));
            _cmbCategory = Ui.Combo(150, catItems, 36);
            _cmbCategory.Location = new Point(308, 72);
            Controls.Add(_cmbCategory);

            var lblEnabled = Ui.Label("启用设备", 9f, Theme.Text, true);
            lblEnabled.Location = new Point(478, 50);
            Controls.Add(lblEnabled);
            _swEnabled = Ui.Switch(true);
            _swEnabled.Location = new Point(478, 78);
            Controls.Add(_swEnabled);

            AddLabel("驱动类型", 22, 122);
            _cmbDriver = Ui.Combo(260, DriverTypes, 36);
            _cmbDriver.Location = new Point(22, 144);
            _cmbDriver.SelectedIndexChanged += delegate { OnDriverChanged(); };
            Controls.Add(_cmbDriver);

            AddLabel("通讯地址", 300, 122);
            _txtAddress = Ui.TextBox(318, "例如：192.168.1.31:502 或 COM3:9600", 36);
            _txtAddress.Location = new Point(300, 144);
            Controls.Add(_txtAddress);

            var lblAddrHint = Ui.Label("Modbus TCP 填 IP:端口（默认 502）；串口类填 COMx:波特率；仿真驱动可留空", 8.1f, Theme.Muted);
            lblAddrHint.Location = new Point(22, 186);
            Controls.Add(lblAddrHint);

            AddLabel("备注", 22, 214);
            _txtRemark = Ui.TextBox(596, "设备用途或安装位置说明", 36);
            _txtRemark.Location = new Point(22, 236);
            Controls.Add(_txtRemark);

            AddLabel("驱动参数（JSON，留空使用默认值）", 22, 286);
            var lblParamHint = Ui.Label("ModbusTcp 可配置寄存器映射、站号、倍率与超时，无需改代码", 8.1f, Theme.Muted);
            lblParamHint.Location = new Point(266, 288);
            Controls.Add(lblParamHint);

            _txtParameters = new TextBox
            {
                Location = new Point(22, 310),
                Size = new Size(596, 198),
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.White,
                ForeColor = Theme.Text,
                Font = Theme.Mono(8.6f)
            };
            Controls.Add(_txtParameters);

            var lblExample = Ui.Label("示例：{\"unitId\":1,\"tempReg\":0,\"tempScale\":0.1,\"targetTempReg\":10,\"targetTempScale\":0.1}", 7.9f, Theme.LightText);
            lblExample.AutoSize = false;
            lblExample.SetBounds(22, 518, 596, 16);
            Controls.Add(lblExample);
            var lblExample2 = Ui.Label("常用键：unitId / timeoutMs，寄存器键见上例；映射按设备手册调整，无需改代码", 7.9f, Theme.LightText);
            lblExample2.AutoSize = false;
            lblExample2.SetBounds(22, 538, 596, 16);
            Controls.Add(lblExample2);

            _lblError = Ui.Label(string.Empty, 8.8f, Theme.Danger);
            _lblError.Location = new Point(22, 568);
            _lblError.Text = " ";
            Controls.Add(_lblError);

            var btnCancel = Ui.GhostButton("取消", Theme.Muted, 104, 40, delegate { DialogResult = DialogResult.Cancel; Close(); });
            btnCancel.Location = new Point(410, 602);
            Controls.Add(btnCancel);

            var btnSave = Ui.Button("保存配置", Theme.Primary, 104, 40, delegate { Save(); });
            btnSave.Location = new Point(522, 602);
            Controls.Add(btnSave);

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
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

        private void AddLabel(string text, int x, int y)
        {
            var label = Ui.Label(text, 9f, Theme.Text, true);
            label.Location = new Point(x, y);
            Controls.Add(label);
        }

        private void LoadData()
        {
            _loading = true;
            if (_existing == null)
            {
                _cmbCategory.SelectedIndex = Array.IndexOf(_categories, DeviceCategory.TemperatureChamber);
                _txtParameters.Text = string.Empty;
                _swEnabled.Active = true;
                if (_cmbDriver.Items.Count > 0) _cmbDriver.SelectedIndex = 0;
            }
            else
            {
                _txtName.Text = _existing.Name;
                _cmbCategory.SelectedIndex = Math.Max(0, Array.IndexOf(_categories, _existing.Category));
                var driverIndex = 0;
                for (var i = 0; i < _cmbDriver.Items.Count; i++)
                {
                    if (string.Equals(_cmbDriver.Items[i].ToString(), _existing.DriverType, StringComparison.OrdinalIgnoreCase)) { driverIndex = i; break; }
                }
                if (_cmbDriver.Items.Count > 0) _cmbDriver.SelectedIndex = driverIndex;
                _txtAddress.Text = _existing.Address ?? string.Empty;
                _txtRemark.Text = _existing.Remark ?? string.Empty;
                _txtParameters.Text = string.IsNullOrEmpty(_existing.Parameters) || _existing.Parameters == "{}" ? string.Empty : _existing.Parameters;
                _swEnabled.Active = _existing.Enabled;
            }
            _loading = false;
        }

        private void OnDriverChanged()
        {
            if (_loading) return;
            var driver = _cmbDriver.SelectedIndex >= 0 && _cmbDriver.SelectedIndex < _cmbDriver.Items.Count
                ? (_cmbDriver.Items[_cmbDriver.SelectedIndex] ?? string.Empty).ToString()
                : string.Empty;
            if (string.Equals(driver, "ModbusTcp", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace((_txtParameters.Text ?? string.Empty).Trim()))
            {
                var cat = _categories[Math.Max(0, Math.Min(_categories.Length - 1, _cmbCategory.SelectedIndex))];
                if (cat == DeviceCategory.TemperatureChamber)
                    _txtParameters.Text = "{\"unitId\":1,\"timeoutMs\":800,\"tempReg\":0,\"tempScale\":0.1,\"targetTempReg\":10,\"targetTempScale\":0.1}";
                else if (cat == DeviceCategory.DcPower)
                    _txtParameters.Text = "{\"unitId\":1,\"timeoutMs\":800,\"voltageReg\":0,\"voltageScale\":0.01,\"currentReg\":1,\"currentScale\":0.01,\"setVoltageReg\":20,\"setVoltageScale\":0.01,\"setCurrentReg\":21,\"setCurrentScale\":0.01}";
                else if (cat == DeviceCategory.ElectronicLoad)
                    _txtParameters.Text = "{\"unitId\":1,\"timeoutMs\":800,\"voltageReg\":0,\"voltageScale\":0.01,\"currentReg\":1,\"currentScale\":0.01,\"loadCoil\":0}";
                else
                    _txtParameters.Text = "{\"unitId\":1,\"timeoutMs\":800,\"heartbeatReg\":0,\"diStart\":0,\"diCount\":8,\"doStart\":0,\"doCount\":8,\"resetCoil\":8}";
                if (string.IsNullOrWhiteSpace(_txtAddress.Text)) _txtAddress.Text = "192.168.1.100:502";
            }
            else if (!string.Equals(driver, "ModbusTcp", StringComparison.OrdinalIgnoreCase) && string.Equals(driver, "SimChamber", StringComparison.OrdinalIgnoreCase))
            {
                _txtParameters.Text = string.Empty;
            }
        }

        private void Save()
        {
            var name = (_txtName.Text ?? string.Empty).Trim();
            if (name.Length == 0) { _lblError.Text = "请填写设备名称。"; _txtName.Focus(); return; }
            if (_cmbDriver.SelectedIndex < 0 || _cmbDriver.SelectedIndex >= _cmbDriver.Items.Count)
            {
                _lblError.Text = "请选择驱动类型。";
                return;
            }
            var driver = (_cmbDriver.Items[_cmbDriver.SelectedIndex] ?? string.Empty).ToString().Trim();
            var address = (_txtAddress.Text ?? string.Empty).Trim();
            if (address.Length == 0 && driver.IndexOf("Sim", StringComparison.OrdinalIgnoreCase) < 0)
            {
                _lblError.Text = "该驱动需要填写通讯地址（例如 192.168.1.31:502）。";
                _txtAddress.Focus();
                return;
            }
            var parameters = (_txtParameters.Text ?? string.Empty).Trim();
            if (parameters.Length > 0)
            {
                if (!(parameters.StartsWith("{") && parameters.EndsWith("}")))
                {
                    _lblError.Text = "驱动参数需为 JSON 对象，例如 {\"unitId\":1}。";
                    _txtParameters.Focus();
                    return;
                }
                try
                {
                    Newtonsoft.Json.Linq.JObject.Parse(parameters);
                }
                catch (Exception ex)
                {
                    _lblError.Text = "驱动参数 JSON 格式错误：" + ex.Message;
                    _txtParameters.Focus();
                    return;
                }
            }
            var category = _categories[Math.Max(0, Math.Min(_categories.Length - 1, _cmbCategory.SelectedIndex))];
            Result = new DeviceConfig
            {
                Id = _existing == null ? 0 : _existing.Id,
                Name = name,
                Category = category,
                DriverType = driver,
                Address = address,
                Enabled = _swEnabled.Active,
                Simulated = driver.IndexOf("Sim", StringComparison.OrdinalIgnoreCase) == 0,
                Parameters = parameters.Length == 0 ? "{}" : parameters,
                Remark = (_txtRemark.Text ?? string.Empty).Trim()
            };
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
