using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Domain;

namespace XXT.UI.Dialogs
{
    /// <summary>设备配置新增/编辑对话框（界面布局见 DeviceEditDialog.Designer.cs，可在设计器中编辑）。</summary>
    public partial class DeviceEditDialog : Form
    {
        private DeviceConfig _existing;
        private readonly DeviceCategory[] _categories = (DeviceCategory[])Enum.GetValues(typeof(DeviceCategory));
        private bool _loading;

        public DeviceEditDialog()
        {
            InitializeComponent();
            WireEvents();
        }

        public DeviceEditDialog(DeviceConfig existing, IList<string> driverTypes) : this()
        {
            _existing = existing;
            DriverTypes = driverTypes ?? new List<string>();
            _cmbDriver.Items.Clear();
            foreach (var d in DriverTypes) _cmbDriver.Items.Add(d);
            LoadData();
        }

        public IList<string> DriverTypes { get; private set; }
        public DeviceConfig Result { get; private set; }

        private void WireEvents()
        {
            chromeButton1.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            uIButton1.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            uIButton2.Click += delegate { Save(); };
            _cmbDriver.SelectedIndexChanged += delegate { OnDriverChanged(); };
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

        private void LoadData()
        {
            _loading = true;
            Text = _existing == null ? "新增设备" : "编辑设备";
            uILabel1.Text = Text;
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
            else if (driver.StartsWith("Can", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace((_txtAddress.Text ?? string.Empty).Trim()))
            {
                // CAN 卡默认地址提示（实际适配器参数在 Parameters JSON 中配置）
                if (string.Equals(driver, "CanSim", StringComparison.OrdinalIgnoreCase)) _txtAddress.Text = "virtual";
                else if (string.Equals(driver, "CanSlcan", StringComparison.OrdinalIgnoreCase)) _txtAddress.Text = "COM3:115200";
                else if (string.Equals(driver, "CanPcan", StringComparison.OrdinalIgnoreCase)) _txtAddress.Text = "0x51";
                else _txtAddress.Text = "0";
            }
            else if (string.Equals(driver, "ScpiPower", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace((_txtAddress.Text ?? string.Empty).Trim()))
            {
                _txtAddress.Text = "192.168.1.50:5025";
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
