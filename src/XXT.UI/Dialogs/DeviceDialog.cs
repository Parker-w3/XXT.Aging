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
        private readonly ToolTip _driverTip = new ToolTip();
        private string _paramsHint = string.Empty;
        private bool _loading;

        /// <summary>下拉项：值=驱动名（保存用），显示文本=“驱动名 — 简短备注”，方便现场选择。</summary>
        private sealed class DriverOption
        {
            public string Value;
            public string ShortRemark;
            public override string ToString()
            {
                return string.IsNullOrEmpty(ShortRemark) ? Value : Value + " — " + XXT.Domain.Localization.Tr(ShortRemark);
            }
        }

        private sealed class DriverHelp
        {
            public string Short;
            public string AddressHint;
            public string ParamsHint;
            public string Detail;
        }

        /// <summary>各驱动的配置元数据：列表短备注 + 输入框占位提示 + 悬停说明，界面不再放常驻说明段落。</summary>
        private static readonly Dictionary<string, DriverHelp> DriverHelps = CreateDriverHelps();

        private static Dictionary<string, DriverHelp> CreateDriverHelps()
        {
            var d = new Dictionary<string, DriverHelp>(StringComparer.OrdinalIgnoreCase);
            d["ModbusTcp"] = new DriverHelp
            {
                Short = "Modbus TCP（温箱/电源/负载/IO/PLC）",
                AddressHint = "IP:端口，例 192.168.1.31:502",
                ParamsHint = "{\"unitId\":1,\"timeoutMs\":800,\"tempReg\":0,\"tempScale\":0.1}",
                Detail = "Modbus TCP：地址 IP:端口（默认 502）；参数 unitId、timeoutMs 与寄存器映射（温度/电压/电流/线圈）。"
            };
            d["SimChamber"] = new DriverHelp
            {
                Short = "温箱仿真（无需硬件）",
                AddressHint = "可留空",
                ParamsHint = "可留空",
                Detail = "温湿箱仿真驱动：不连真实硬件，设定温度立即生效，可注入温度尖峰。"
            };
            d["SimElectronicLoad"] = new DriverHelp
            {
                Short = "电子负载仿真",
                AddressHint = "可留空",
                ParamsHint = "可留空",
                Detail = "电子负载仿真驱动：记录拉载状态并可注入过流故障。"
            };
            d["SimIo"] = new DriverHelp
            {
                Short = "IO 模块仿真",
                AddressHint = "可留空",
                ParamsHint = "可留空",
                Detail = "IO 模块仿真驱动（门磁 / 指示灯等开关量）。"
            };
            d["SimPlc"] = new DriverHelp
            {
                Short = "PLC 仿真",
                AddressHint = "可留空",
                ParamsHint = "可留空",
                Detail = "PLC 仿真驱动（安全回路 / 设备联锁状态点）。"
            };
            d["SimPowerSupply"] = new DriverHelp
            {
                Short = "程控电源仿真（支持回读）",
                AddressHint = "可留空",
                ParamsHint = "可留空",
                Detail = "程控电源仿真驱动：支持 ON/OFF 输出与电压/电流回读。"
            };
            d["CanSim"] = new DriverHelp
            {
                Short = "CAN 仿真（产品回读数据）",
                AddressHint = "virtual（可留空）",
                ParamsHint = "可留空",
                Detail = "CAN 总线仿真设备：按通道生成产品回读数据（电压/电流/温度/SOC/状态/故障码）。"
            };
            d["CanZlgUsbCan"] = new DriverHelp
            {
                Short = "ZLG 经典 USBCAN（ControlCAN.dll）",
                AddressHint = "设备索引，例 0",
                ParamsHint = "{\"deviceType\":4,\"canIndex\":0,\"baud\":500000}",
                Detail = "ZLG 传统 USBCAN 卡（ControlCAN.dll，USBCAN-I/II/II+/E-U）；参数 deviceType(默认4)、canIndex、baud、nodes、signals。"
            };
            d["CanZlgCanFd"] = new DriverHelp
            {
                Short = "ZLG USBCANFD（zlgcan.dll）",
                AddressHint = "设备索引，例 0",
                ParamsHint = "{\"deviceType\":42,\"canIndex\":0,\"baud\":500000,\"dataBaud\":2000000,\"canFd\":true}",
                Detail = "ZLG 新一代 USBCANFD 卡（zlgcan.dll + kerneldlls）；参数 deviceType(默认42=100U；41=200U；43=MINI)、canIndex、baud、dataBaud、canFd、nodes、signals。"
            };
            d["CanPcan"] = new DriverHelp
            {
                Short = "PEAK PCAN（PCANBasic.dll）",
                AddressHint = "PCAN 通道号，例 0x51",
                ParamsHint = "{\"baud\":500000}",
                Detail = "PEAK PCAN 卡（PCANBasic.dll，PCAN-USB 等）；参数 baud(默认500000)、nodes、signals，映射格式同 ZLG。"
            };
            d["CanSlcan"] = new DriverHelp
            {
                Short = "串口 SLCAN（CANable 等）",
                AddressHint = "COM3:115200（串口:波特率）",
                ParamsHint = "{\"baud\":500000}",
                Detail = "串口 SLCAN 适配器（CANable / candleLight 等）；参数 baud(CAN 波特率，默认500000)、nodes、signals。"
            };
            d["ScpiPower"] = new DriverHelp
            {
                Short = "SCPI 程控电源（网口/串口）",
                AddressHint = "192.168.1.50:5025 或 COM7:9600",
                ParamsHint = "{\"channelMap\":{\"A1\":1,\"A2\":2}}",
                Detail = "通用 SCPI 程控电源（Keysight / Rigol / Chroma / ITECH / GW / UNI-T 等）；参数 channelMap 与 voltageSet/readVoltage 等命令模板，{ch}=路号、{v}=设定值。"
            };
            d["S7Plc"] = new DriverHelp
            {
                Short = "西门子 S7 PLC（S7comm/TCP 102）",
                AddressHint = "IP:102，例 192.168.1.10:102",
                ParamsHint = "{\"rack\":0,\"slot\":1,\"timeoutMs\":2000,\"db\":1,\"setpoints\":{\"temp\":{\"byte\":0,\"type\":\"Real\"}},\"limits\":{\"maxTemp\":{\"byte\":40,\"type\":\"Real\"}},\"alarms\":{\"db\":10,\"byte\":0,\"bits\":[{\"bit\":0,\"code\":\"E101\",\"level\":\"Error\",\"text\":\"超温保护\"}]}}",
                Detail = "西门子 S7 协议（S7-200SMART/300/400/1200/1500，端口 102）：下发配方设定值与上下限到 DB，读取报警字按位解析。参数 rack/slot 及 setpoints/limits/alarms 寄存器映射；S7-1200/1500 需关闭 DB 的优化块访问。实机需按 PLC 点表填写映射。"
            };
            d["SimS7Plc"] = new DriverHelp
            {
                Short = "西门子 S7 PLC 仿真（限值下发/报警字）",
                AddressHint = "可留空",
                ParamsHint = "{\"db\":1,\"setpoints\":{\"temp\":{\"byte\":0,\"type\":\"Real\"}},\"alarms\":{\"db\":10,\"byte\":0,\"bits\":[{\"bit\":0,\"code\":\"E101\",\"level\":\"Error\",\"text\":\"超温保护\"}]}}",
                Detail = "S7 PLC 仿真：内存 DB 区，支持 WRITE/READ 与 SETBIT 注入报警位；与 S7Plc 使用同一套映射 JSON 与命令，便于无 PLC 时验证限值下发与报警显示。"
            };
            d["MatrixSwitch"] = new DriverHelp
            {
                Short = "继电器/CAN 选通矩阵（Modbus TCP）",
                AddressHint = "IP:端口，例 192.168.1.40:502",
                ParamsHint = "{\"transport\":\"modbusTcp\",\"coilBase\":0,\"settleMs\":10,\"topology\":{\"A1\":0,\"A2\":1}}",
                Detail = "每库位 CAN 选通继电器矩阵（上位机控制，每次只选通一路）：SELECT:<通道> / OPENALL / READBACK；经 Modbus TCP FC05 写线圈，topology 配置通道→线圈偏移，coilBase 为起始线圈。"
            };
            d["SimMatrix"] = new DriverHelp
            {
                Short = "CAN 选通矩阵仿真",
                AddressHint = "可留空",
                ParamsHint = "可留空",
                Detail = "继电器矩阵仿真：记录当前选通通道，SELECT/OPENALL/READBACK 立即返回。"
            };
            d["AcqModule"] = new DriverHelp
            {
                Short = "电压/电流采集模块（Modbus TCP）",
                AddressHint = "IP:端口，例 192.168.1.41:502",
                ParamsHint = "{\"transport\":\"modbusTcp\",\"unitId\":1,\"regBase\":0,\"vRegOffset\":0,\"iRegOffset\":1,\"vScale\":0.01,\"iScale\":0.001}",
                Detail = "电压/电流采集模块（1Hz 级轮询，每模组 32 路）：按通道读取两路保持寄存器（电压/电流）并按倍率换算；寄存器表确定后填 slotMap/regBase/vScale/iScale。"
            };
            d["SimAcq"] = new DriverHelp
            {
                Short = "电压/电流采集模块仿真（1Hz 级）",
                AddressHint = "可留空",
                ParamsHint = "{\"simVoltage\":13.5,\"simCurrent\":1.2,\"simFailChannels\":[]}",
                Detail = "采集模块仿真：按配置返回固定电压/电流（默认 13.5V/1.2A），可用 simFailChannels 模拟某通道采集失败。"
            };
            return d;
        }

        public DeviceEditDialog()
        {
            InitializeComponent();
            Ui.ApplyIcon(this);
            Ui.ApplyLogo(_picIcon);
            LocalizationUi.Apply(this);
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
                    UpdateDriverHints();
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
            _btnExample.Click += delegate { ApplyParameterExample(); };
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
            Text = _existing == null ? Localization.T("新增设备", "Add Device") : Localization.T("编辑设备", "Edit Device");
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
            UpdateDriverHints();
        }

        private string DriverValueAt(int index)
        {
            if (index < 0 || index >= _cmbDriver.Items.Count) return string.Empty;
            var opt = _cmbDriver.Items[index] as DriverOption;
            return opt != null ? (opt.Value ?? string.Empty) : ((_cmbDriver.Items[index] ?? string.Empty).ToString());
        }

        /// <summary>
        /// 刷新驱动相关的输入辅助：通讯地址占位提示随驱动变化，详细说明放进悬停提示；
        /// 参数示例通过“填入示例”按钮写入，不再在页面堆叠说明文字。
        /// </summary>
        private void UpdateDriverHints()
        {
            var driver = DriverValueAt(_cmbDriver.SelectedIndex);
            DriverHelp help = null;
            if (!string.IsNullOrEmpty(driver)) DriverHelps.TryGetValue(driver, out help);
            _txtAddress.Watermark = help != null && !string.IsNullOrEmpty(help.AddressHint) ? Localization.Tr(help.AddressHint) : Localization.T("按设备手册填写", "Fill per device manual");
            _paramsHint = help != null && !string.IsNullOrEmpty(help.ParamsHint) ? help.ParamsHint : "JSON，可留空";
            if (Localization.IsEnglish && !string.IsNullOrEmpty(_paramsHint)) _paramsHint = _paramsHint.Replace("超温保护", Localization.T("超温保护", "Over-temp protection"));
            var hasExample = !string.IsNullOrEmpty(_paramsHint) && _paramsHint != "可留空";
            _btnExample.Visible = hasExample;
            _driverTip.SetToolTip(_cmbDriver, help != null ? Localization.Tr(help.Detail) : Localization.T("选择驱动类型", "Select driver type"));
            _driverTip.SetToolTip(_txtAddress, help != null ? Localization.T("地址：", "Address: ") + Localization.Tr(help.AddressHint) : string.Empty);
            _driverTip.SetToolTip(_txtParameters, hasExample ? Localization.T("示例：", "Example: ") + _paramsHint : Localization.T("可留空", "Optional"));
            _driverTip.SetToolTip(_btnExample, hasExample ? Localization.T("填入参数示例：", "Fill parameter example: ") + _paramsHint : string.Empty);
        }

        private void ApplyParameterExample()
        {
            if (string.IsNullOrEmpty(_paramsHint) || _paramsHint == "可留空") return;
            _txtParameters.Text = _paramsHint;
            _txtParameters.SelectionStart = 0;
            _txtParameters.SelectionLength = 0;
            _txtParameters.Focus();
            _lblError.Text = " ";
        }

        private void OnDriverChanged()
        {
            UpdateDriverHints();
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
            if (name.Length == 0) { _lblError.Text = Localization.Tr("请填写设备名称。"); _txtName.Focus(); return; }
            if (_cmbDriver.SelectedIndex < 0 || _cmbDriver.SelectedIndex >= _cmbDriver.Items.Count)
            {
                _lblError.Text = Localization.Tr("请选择驱动类型。");
                return;
            }
            var driver = DriverValueAt(_cmbDriver.SelectedIndex).Trim();
            var address = (_txtAddress.Text ?? string.Empty).Trim();
            if (address.Length == 0 && driver.IndexOf("Sim", StringComparison.OrdinalIgnoreCase) < 0)
            {
                _lblError.Text = Localization.Tr("请填写通讯地址。");
                _txtAddress.Focus();
                return;
            }
            var parameters = (_txtParameters.Text ?? string.Empty).Trim();
            if (parameters.Length > 0)
            {
                if (!(parameters.StartsWith("{") && parameters.EndsWith("}")))
                {
                    _lblError.Text = Localization.Tr("驱动参数需为 JSON 对象，例如 {\"unitId\":1}。");
                    _txtParameters.Focus();
                    return;
                }
                try
                {
                    Newtonsoft.Json.Linq.JObject.Parse(parameters);
                }
                catch (Exception ex)
                {
                    _lblError.Text = Localization.T("驱动参数 JSON 格式错误：", "Invalid driver JSON: ") + ex.Message;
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
