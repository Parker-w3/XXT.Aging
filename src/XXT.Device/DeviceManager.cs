using System;
using System.Collections.Generic;
using System.Linq;
using XXT.Device.Can;
using XXT.Device.Drivers;
using XXT.Domain;
using XXT.Infrastructure;

namespace XXT.Device
{
    /// <summary>驱动注册表：设备类型 → 驱动工厂。真实设备驱动接入时在此登记。</summary>
    public static class DeviceDriverRegistry
    {
        private static readonly Dictionary<string, Func<DeviceConfig, DeviceBase>> Factories =
            new Dictionary<string, Func<DeviceConfig, DeviceBase>>(StringComparer.OrdinalIgnoreCase);

        static DeviceDriverRegistry()
        {
            Register("SimPlc", cfg => new SimPlc(cfg));
            Register("SimChamber", cfg => new SimChamber(cfg));
            Register("SimPowerSupply", cfg => new SimPowerSupply(cfg));
            Register("SimElectronicLoad", cfg => new SimElectronicLoad(cfg));
            Register("SimIo", cfg => new SimIoModule(cfg));
            Register("ModbusTcp", cfg => new ModbusTcpDevice(cfg));
            // CAN 总线卡（ZLG / PCAN / 串口 SLCAN）与仿真 CAN
            Register("CanSim", cfg => new CanBusDevice(cfg));
            Register("CanZlgUsbCan", cfg => new CanBusDevice(cfg));
            Register("CanZlgCanFd", cfg => new CanBusDevice(cfg));
            Register("CanPcan", cfg => new CanBusDevice(cfg));
            Register("CanSlcan", cfg => new CanBusDevice(cfg));
            // 通用 SCPI 程控电源（TCP/LAN 或 串口）
            Register("ScpiPower", cfg => new ScpiPowerDevice(cfg));
            // 西门子 S7 PLC（S7comm over TCP）与仿真
            Register("S7Plc", cfg => new S7PlcDevice(cfg));
            Register("SimS7Plc", cfg => new SimS7Plc(cfg));
            // CAN/继电器选通矩阵（上位机控制，每次选通一路）
            Register("MatrixSwitch", cfg => new MatrixSwitchDevice(cfg));
            Register("SimMatrix", cfg => new MatrixSwitchDevice(cfg));
            // 电压/电流采集模块（1Hz 级轮询）与仿真
            Register("AcqModule", cfg => new AcqModuleDevice(cfg));
            Register("SimAcq", cfg => new AcqModuleDevice(cfg));
        }

        public static void Register(string driverType, Func<DeviceConfig, DeviceBase> factory)
        {
            if (string.IsNullOrEmpty(driverType) || factory == null) return;
            Factories[driverType] = factory;
        }

        public static IEnumerable<string> DriverTypes
        {
            get { return Factories.Keys.OrderBy(k => k); }
        }

        public static DeviceBase Create(DeviceConfig config)
        {
            Func<DeviceConfig, DeviceBase> factory;
            if (config != null && !string.IsNullOrEmpty(config.DriverType) && Factories.TryGetValue(config.DriverType, out factory))
            {
                return factory(config);
            }
            Logger.Warn("未注册的设备驱动: " + (config == null ? "(空配置)" : config.DriverType + "，设备: " + config.Name));
            return new UnsupportedDevice(config);
        }
    }

    /// <summary>未知驱动的占位实现，保持离线状态，避免单个设备配置错误拖垮整个系统。</summary>
    public class UnsupportedDevice : DeviceBase
    {
        public UnsupportedDevice(DeviceConfig config) : base(config) { }
        protected override void OnOpen() { SetState(DeviceState.Fault); }
        protected override void OnClose() { }
        protected override void OnPoll(DateTime now) { }
    }

    /// <summary>设备管理器：负责设备生命周期与周期轮询。</summary>
    public class DeviceManager : IDisposable
    {
        private readonly List<IDevice> _devices = new List<IDevice>();
        private readonly object _sync = new object();

        public IList<IDevice> Devices
        {
            get { lock (_sync) return _devices.ToList(); }
        }

        public void Load(IEnumerable<DeviceConfig> configs)
        {
            lock (_sync)
            {
                foreach (var d in _devices)
                {
                    try { d.Close(); } catch { }
                }
                _devices.Clear();
                if (configs == null) return;
                foreach (var cfg in configs)
                {
                    var device = DeviceDriverRegistry.Create(cfg);
                    device.StateChanged += OnDeviceStateChanged;
                    _devices.Add(device);
                }
            }
        }

        public void OpenAll()
        {
            foreach (var d in Devices)
            {
                try { d.Open(); } catch (Exception ex) { Logger.Error("打开设备异常: " + d.Name, ex); }
            }
            Logger.Info("设备已全部打开，共 " + Devices.Count + " 台。");
        }

        public void CloseAll()
        {
            foreach (var d in Devices)
            {
                try { d.Close(); } catch { }
            }
        }

        public void PollAll()
        {
            var now = DateTime.Now;
            foreach (var d in Devices)
            {
                d.Poll(now);
            }
        }

        /// <summary>只轮询指定类别的设备（产品数据 CSV 采集可单独刷新 CAN 回读，不打扰其它设备）。</summary>
        public void PollCategory(DeviceCategory category)
        {
            var now = DateTime.Now;
            foreach (var d in Devices)
            {
                if (d.Category != category) continue;
                try { d.Poll(now); } catch (Exception ex) { Logger.Warn("设备轮询异常: " + d.Name + " - " + ex.Message); }
            }
        }

        public IDevice Get(long configId)
        {
            return Devices.FirstOrDefault(d => d.ConfigId == configId);
        }

        public IList<IDevice> DevicesOf(DeviceCategory category)
        {
            return Devices.Where(d => d.Category == category).ToList();
        }

        public int OnlineCount
        {
            get { return Devices.Count(d => d.State != DeviceState.Offline); }
        }

        public int FaultCount
        {
            get { return Devices.Count(d => d.State == DeviceState.Fault); }
        }

        private static void OnDeviceStateChanged(object sender, DeviceStateChangedEventArgs e)
        {
            Logger.Write(e.State == DeviceState.Fault ? LogLevel.Warn : LogLevel.Info,
                "设备状态变化: " + e.Device.Name + " → " + DisplayNames.Of(e.State));
        }

        public void Dispose()
        {
            CloseAll();
        }
    }
}
