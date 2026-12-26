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

        /// <summary>下拉项：值=驱动名（保存用），显示文本=“驱动名 — 简短备注”，方便现场选择。</summary>
        private sealed class DriverOption
        {
            public string Value;
            public string ShortRemark;
            public override string ToString()
            {
                return string.IsNullOrEmpty(ShortRemark) ? Value : Value + " — " + ShortRemark;
            }
        }

        private sealed class DriverHelp
        {
            public string Short;
            public string Detail;
        }

        /// <summary>各驱动的现场配置说明：列表短备注 + 选中后在“驱动说明”中展示的地址格式/参数键/示例。</summary>
        private static readonly Dictionary<string, DriverHelp> DriverHelps = CreateDriverHelps();

        private static Dictionary<string, DriverHelp> CreateDriverHelps()
        {
            var d = new Dictionary<string, DriverHelp>(StringComparer.OrdinalIgnoreCase);
            d["ModbusTcp"] = new DriverHelp
            {
                Short = "Modbus TCP（温箱/电源/负载/IO/PLC）",
                Detail = "Modbus TCP 协议设备，适用温箱、直流电源、电子负载、IO 模块、PLC。\n地址：IP:端口（默认 502），例 192.168.1.31:502。\n参数：unitId、timeoutMs 与寄存器映射（温度/电压/电流/线圈），见下方示例。"
            };
            d["SimChamber"] = new DriverHelp
            {
                Short = "温箱仿真（无需硬件）",
                Detail = "温湿箱仿真驱动：不连真实硬件，设定温度立即生效，可注入温度尖峰用于演示。\n地址 / 参数：可留空。"
            };
            d["SimElectronicLoad"] = new DriverHelp
            {
                Short = "电子负载仿真",
                Detail = "电子负载仿真驱动：不连真实硬件，记录拉载状态并可注入过流故障。\n地址 / 参数：可留空。"
            };
            d["SimIo"] = new DriverHelp
            {
                Short = "IO 模块仿真",
                Detail = "IO 模块仿真驱动（门磁 / 指示灯等开关量）。\n地址 / 参数：可留空。"
            };
            d["SimPlc"] = new DriverHelp
            {
                Short = "PLC 仿真",
                Detail = "PLC 仿真驱动（安全回路 / 设备联锁状态点）。\n地址 / 参数：可留空。"
            };
            d["SimPowerSupply"] = new DriverHelp
            {
                Short = "程控电源仿真（支持回读）",
                Detail = "程控电源仿真驱动：不连硬件，支持 ON/OFF 输出与电压/电流回读。\n地址 / 参数：可留空。"
            };
            d["CanSim"] = new DriverHelp
            {
                Short = "CAN 仿真（产品回读数据）",
                Detail = "CAN 总线仿真设备：按通道生成产品回读数据（电压/电流/温度/SOC/状态/故障码）。\n地址：virtual（可留空）；参数：可留空。"
            };
            d["CanZlgUsbCan"] = new DriverHelp
            {
                Short = "ZLG 经典 USBCAN（ControlCAN.dll）",
                Detail = "ZLG 传统 USBCAN 卡（ControlCAN.dll，USBCAN-I/II/II+/E-U）。\n地址：0（设备索引）；参数：deviceType(默认4)、canIndex、baud、nodes、signals。\n信号映射例 [{\"channel\":\"A1\",\"rxId\":\"0x181\"}]、[{\"name\":\"电池电压\",\"id\":\"0x181\",\"start\":0,\"length\":16,\"scale\":0.01,\"unit\":\"V\"}]。"
            };
            d["CanZlgCanFd"] = new DriverHelp
            {
                Short = "ZLG USBCANFD（zlgcan.dll）",
                Detail = "ZLG 新一代 USBCANFD 卡（zlgcan.dll + kerneldlls，随程序发布）。\n地址：0（设备索引）；参数：deviceType(默认42=100U；41=200U；43=MINI)、canIndex、baud、dataBaud、canFd、nodes、signals。\n信号映射同 USBCAN：nodes 的 rxId 与 signals 的 id 对应报文 ID。"
            };
            d["CanPcan"] = new DriverHelp
            {
                Short = "PEAK PCAN（PCANBasic.dll）",
                Detail = "PEAK PCAN 卡（PCANBasic.dll，PCAN-USB 等）。\n地址：0x51（PCAN 通道号）；参数：baud(默认500000)、nodes、signals，映射格式同 ZLG。"
            };
            d["CanSlcan"] = new DriverHelp
            {
                Short = "串口 SLCAN（CANable 等）",
                Detail = "串口 SLCAN 适配器（CANable / candleLight 等 USB-CAN 串口固件）。\n地址：COM3:115200（串口号:串口波特率）；参数：baud(CAN 波特率，默认500000)、nodes、signals。"
            };
            d["ScpiPower"] = new DriverHelp
            {
                Short = "SCPI 程控电源（网口/串口）",
                Detail = "通用 SCPI 程控电源（Keysight / Rigol / Chroma / ITECH / GW / UNI-T 等，网口或串口）。\n地址：192.168.1.50:5025（IP:端口）或 COM7:9600（串口:串口波特率）。\n参数：channelMap 多路映射（如 {\"A1\":1,\"A2\":2}）；voltageSet/readVoltage 等命令模板可改，{ch}=路号、{v}=设定值。"
            };
            return d;
        }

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
            foreach (var d in DriverTypes)
            {
                DriverHelp help;
                DriverHelps.TryGetValue(d, out help);
                _cmbDriver.Items.Add(new DriverOption { Value = d, ShortRemark = help == null ? null : help.Short });
            }
            LoadData();
        }

        public IList<string> DriverTypes { get; private set; }
        public DeviceConfig Result { get; private set; }

        /// <summary>按驱动名选中下拉项（含驱动说明刷新），用于初始化或界面验收。</summary>
        public void SelectDriver(string driverType)
        {
            if (string.IsNullOrEmpty(driverType)) return;
            for (var i = 0; i < _cmbDriver.Items.Count; i++)
            {
                if (string.Equals(DriverValueAt(i), driverType, StringComparison.OrdinalIgnoreCase))
                {
                    _cmbDriver.SelectedIndex = i;
                    UpdateDriverRemark();
                    return;
                }
            }
        }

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
                    if (string.Equals(DriverValueAt(i), _existing.DriverType, StringComparison.OrdinalIgnoreCase)) { driverIndex = i; break; }
                }
                if (_cmbDriver.Items.Count > 0) _cmbDriver.SelectedIndex = driverIndex;
                _txtAddress.Text = _existing.Address ?? string.Empty;
                _txtRemark.Text = _existing.Remark ?? string.Empty;
                _txtParameters.Text = string.IsNullOrEmpty(_existing.Parameters) || _existing.Parameters == "{}" ? string.Empty : _existing.Parameters;
                _swEnabled.Active = _existing.Enabled;
            }
            _loading = false;
            UpdateDriverRemark();
        }

        private string DriverValueAt(int index)
        {
            if (index < 0 || index >= _cmbDriver.Items.Count) return string.Empty;
            var opt = _cmbDriver.Items[index] as DriverOption;
            return opt != null ? (opt.Value ?? string.Empty) : ((_cmbDriver.Items[index] ?? string.Empty).ToString());
        }

        /// <summary>刷新“驱动说明”：按当前选择的驱动展示适用设备、通讯地址格式与参数示例。</summary>
        private void UpdateDriverRemark()
        {
            if (_lblDriverRemark == null) return;
            var driver = DriverValueAt(_cmbDriver.SelectedIndex);
            if (string.IsNullOrEmpty(driver))
            {
                _lblDriverRemark.Text = "请选择驱动类型。";
                return;
            }
            DriverHelp help;
            if (DriverHelps.TryGetValue(driver, out help))
            {
                _lblDriverRemark.Text = help.Detail;
            }
            else
            {
                _lblDriverRemark.Text = "驱动 " + driver + "：暂无详细说明，请按设备手册填写通讯地址与 JSON 参数。";
            }
        }

        private void OnDriverChanged()
        {
            UpdateDriverRemark();
            if (_loading) return;
            var driver = DriverValueAt(_cmbDriver.SelectedIndex);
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
            var driver = DriverValueAt(_cmbDriver.SelectedIndex).Trim();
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
