using System;
using System.Globalization;
using System.Threading;
using XXT.Domain;

namespace XXT.Device
{
    // 以下为仿真驱动：没有真实硬件时用于演示、联调界面与流程。
    // 接入真实设备时，新建驱动类继承 DeviceBase，并用 DeviceDriverRegistry.Register 注册即可。

    public class SimPlc : DeviceBase
    {
        private readonly Random _rnd;
        private int _heartbeat;

        public SimPlc(DeviceConfig config) : base(config)
        {
            _rnd = new Random(config.Id.GetHashCode() ^ Thread.CurrentThread.ManagedThreadId);
        }

        protected override void OnOpen()
        {
            SetMetric("心跳", "0", "次");
            SetMetric("DI 点数", "8", "点");
            SetMetric("通讯延迟", "2", "ms");
        }

        protected override void OnClose() { }

        protected override void OnPoll(DateTime now)
        {
            _heartbeat = (_heartbeat + 1) % 1000;
            SetMetric("心跳", _heartbeat.ToString(), "次");
            SetMetric("通讯延迟", _rnd.Next(1, 8).ToString(CultureInfo.InvariantCulture), "ms");
        }

        protected override bool OnExecute(string command, string args, out string message)
        {
            switch ((command ?? string.Empty).ToUpperInvariant())
            {
                case "RESETALARM":
                    message = "PLC 报警已复位";
                    return true;
                case "READDI":
                    message = "DI 状态: 0x" + _rnd.Next(0, 256).ToString("X2");
                    return true;
                case "READDO":
                    message = "DO 状态: 0x" + _rnd.Next(0, 256).ToString("X2");
                    return true;
                default:
                    return base.OnExecute(command, args, out message);
            }
        }
    }

    public class SimChamber : DeviceBase
    {
        private readonly Random _rnd;
        private double _current = 25.0;
        private double _target = 25.0;

        public SimChamber(DeviceConfig config) : base(config)
        {
            _rnd = new Random(config.Id.GetHashCode() ^ (int)DateTime.Now.Ticks);
            SetMetric("温度", "25.0", "℃");
            SetMetric("设定温度", "25.0", "℃");
        }

        protected override void OnOpen()
        {
            SetMetric("温度", _current.ToString("0.0"), "℃");
            SetMetric("设定温度", _target.ToString("0.0"), "℃");
        }

        protected override void OnClose() { }

        protected override void OnPoll(DateTime now)
        {
            var diff = _target - _current;
            var step = Math.Sign(diff) * Math.Min(Math.Abs(diff), 0.45 + _rnd.NextDouble() * 0.15);
            _current = Math.Round(_current + step + (_rnd.NextDouble() - 0.5) * 0.12, 2);
            SetMetric("温度", _current.ToString("0.0"), "℃");
            SetMetric("设定温度", _target.ToString("0.0"), "℃");
        }

        protected override bool OnExecute(string command, string args, out string message)
        {
            var cmd = (command ?? string.Empty).ToUpperInvariant();
            if (cmd == "SETTEMP")
            {
                double value;
                if (!double.TryParse(args, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                {
                    message = "温度参数无效: " + args;
                    return false;
                }
                _target = Math.Max(0, Math.Min(150, value));
                message = "设定温度已更新为 " + _target.ToString("0.0") + "℃";
                return true;
            }
            if (cmd == "STOP")
            {
                _target = 25;
                message = "温箱已停止，恢复常温";
                return true;
            }
            return base.OnExecute(command, args, out message);
        }
    }

    public class SimPowerSupply : DeviceBase
    {
        private readonly Random _rnd;
        private double _voltage = 24.0;
        private double _current = 2.0;
        private bool _on = true;

        public SimPowerSupply(DeviceConfig config) : base(config)
        {
            _rnd = new Random(config.Id.GetHashCode() ^ (int)DateTime.Now.Ticks);
        }

        protected override void OnOpen()
        {
            Publish();
        }

        protected override void OnClose() { }

        protected override void OnPoll(DateTime now)
        {
            Publish();
        }

        private void Publish()
        {
            var noise = (_rnd.NextDouble() - 0.5) * 0.05;
            SetMetric("电压", (_voltage + noise).ToString("0.00"), "V");
            SetMetric("电流", (_current + noise).ToString("0.00"), "A");
            SetMetric("功率", (_voltage * _current).ToString("0.0"), "W");
        }

        protected override bool OnExecute(string command, string args, out string message)
        {
            var cmd = (command ?? string.Empty).ToUpperInvariant();
            double value;
            if ((cmd == "SETVOLTAGE" || cmd == "SETCURRENT") &&
                double.TryParse(args, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                if (cmd == "SETVOLTAGE") _voltage = Math.Max(0, Math.Min(60, value));
                else _current = Math.Max(0, Math.Min(10, value));
                Publish();
                message = cmd == "SETVOLTAGE" ? "电压设定为 " + _voltage.ToString("0.0") + "V" : "电流设定为 " + _current.ToString("0.0") + "A";
                return true;
            }
            if (cmd == "ON") { _on = true; message = "电源输出已开启（仿真）"; return true; }
            if (cmd == "OFF") { _on = false; message = "电源输出已关闭（仿真）"; return true; }
            if (cmd == "READBACK")
            {
                string payload;
                if (!Readback(null, out payload)) { message = "回读失败"; return false; }
                message = payload;
                return true;
            }
            return base.OnExecute(command, args, out message);
        }

        public override bool Readback(string channelKey, out string payload)
        {
            payload = "V=" + _voltage.ToString("0.00", CultureInfo.InvariantCulture) + ";I=" + _current.ToString("0.00", CultureInfo.InvariantCulture) + ";OUT=" + (_on ? "1" : "0");
            return true;
        }
    }

    public class SimElectronicLoad : DeviceBase
    {
        private readonly Random _rnd;
        private bool _on = true;

        public SimElectronicLoad(DeviceConfig config) : base(config)
        {
            _rnd = new Random(config.Id.GetHashCode() ^ (int)DateTime.Now.Ticks);
        }

        protected override void OnOpen()
        {
            Publish();
        }

        protected override void OnClose() { }

        protected override void OnPoll(DateTime now)
        {
            Publish();
        }

        private void Publish()
        {
            var voltage = _on ? 24.0 + (_rnd.NextDouble() - 0.5) * 0.08 : 0.0;
            var current = _on ? 3.2 + (_rnd.NextDouble() - 0.5) * 0.05 : 0.0;
            SetMetric("电压", voltage.ToString("0.00"), "V");
            SetMetric("电流", current.ToString("0.00"), "A");
            SetMetric("功率", (voltage * current).ToString("0.0"), "W");
            SetMetric("拉载", _on ? "开启" : "关闭");
        }

        protected override bool OnExecute(string command, string args, out string message)
        {
            var cmd = (command ?? string.Empty).ToUpperInvariant();
            if (cmd == "ON") { _on = true; Publish(); message = "电子负载已开启"; return true; }
            if (cmd == "OFF") { _on = false; Publish(); message = "电子负载已关闭"; return true; }
            return base.OnExecute(command, args, out message);
        }
    }

    public class SimIoModule : DeviceBase
    {
        private readonly Random _rnd;

        public SimIoModule(DeviceConfig config) : base(config)
        {
            _rnd = new Random(config.Id.GetHashCode() ^ (int)DateTime.Now.Ticks);
        }

        protected override void OnOpen()
        {
            Publish();
        }

        protected override void OnClose() { }

        protected override void OnPoll(DateTime now)
        {
            Publish();
        }

        private void Publish()
        {
            SetMetric("DI", "0x" + _rnd.Next(0, 256).ToString("X2"));
            SetMetric("DO", "0x" + _rnd.Next(0, 256).ToString("X2"));
            SetMetric("指示灯", _rnd.Next(0, 2) == 0 ? "绿色" : "黄色");
        }

        protected override bool OnExecute(string command, string args, out string message)
        {
            if (string.Equals(command, "ResetAlarm", StringComparison.OrdinalIgnoreCase))
            {
                message = "IO 模块报警已复位";
                return true;
            }
            return base.OnExecute(command, args, out message);
        }
    }
}
