using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using XXT.Domain;

namespace XXT.Device.Drivers
{
    /// <summary>
    /// 电压/电流采集模块驱动（0.2 级采集模块，1Hz 级轮询；协议未知前先仿真）：
    /// 参数示例（仿真）：{"simVoltage":13.5,"simCurrent":1.2,"simFailChannels":[]}
    /// 参数示例（Modbus TCP）：{"transport":"modbusTcp","unitId":1,"regBase":0,"vRegOffset":0,"iRegOffset":1,"vScale":0.01,"iScale":0.001}
    /// Readback 返回 "V=13.50;I=1.20"。
    /// </summary>
    public class AcqModuleDevice : DeviceBase
    {
        private readonly string _transport;
        private readonly double _simVoltage;
        private readonly double _simCurrent;
        private readonly HashSet<string> _simFailChannels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly string _host;
        private readonly int _port;
        private readonly int _timeoutMs;
        private readonly byte _unitId;
        private readonly int _regBase;
        private readonly int _vRegOffset;
        private readonly int _iRegOffset;
        private readonly double _vScale;
        private readonly double _iScale;
        private readonly Dictionary<string, int> _slotMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private ModbusTcpMaster _master;
        private readonly Dictionary<string, double> _lastV = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, double> _lastI = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        public AcqModuleDevice(DeviceConfig config) : base(config)
        {
            var cfg = ParseObject(config.Parameters);
            _transport = (GetStr(cfg, "transport") ?? (config.DriverType != null && config.DriverType.IndexOf("Sim", StringComparison.OrdinalIgnoreCase) >= 0 ? "sim" : "sim")).ToLowerInvariant();
            _simVoltage = GetDouble(cfg, "simVoltage", 13.5);
            _simCurrent = GetDouble(cfg, "simCurrent", 1.2);
            var fails = cfg["simFailChannels"] as JArray;
            if (fails != null) foreach (var t in fails) _simFailChannels.Add(t.ToString());
            _unitId = (byte)GetInt(cfg, "unitId", 1);
            _regBase = GetInt(cfg, "regBase", 0);
            _vRegOffset = GetInt(cfg, "vRegOffset", 0);
            _iRegOffset = GetInt(cfg, "iRegOffset", 1);
            _vScale = GetDouble(cfg, "vScale", 0.01);
            _iScale = GetDouble(cfg, "iScale", 0.001);
            _timeoutMs = GetInt(cfg, "timeoutMs", 800);
            _host = GetStr(cfg, "host");
            _port = GetInt(cfg, "port", 502);
            var addr = config.Address ?? string.Empty;
            if (string.IsNullOrEmpty(_host) && !string.IsNullOrEmpty(addr))
            {
                var parts = addr.Split(':');
                _host = parts[0];
                int p;
                if (parts.Length > 1 && int.TryParse(parts[1], out p)) _port = p;
            }
            var map = cfg["slotMap"] as JObject;
            if (map != null)
            {
                foreach (var p in map.Properties())
                {
                    int v;
                    if (int.TryParse(p.Value.ToString(), out v)) _slotMap[p.Name] = v;
                }
            }
        }

        protected override void OnOpen()
        {
            SetMetric("采集方式", _transport == "modbustcp" ? "Modbus TCP 轮询" : "仿真采集（1Hz 级）");
            SetMetric("电压", _simVoltage.ToString("0.00", CultureInfo.InvariantCulture), "V");
            SetMetric("电流", _simCurrent.ToString("0.00", CultureInfo.InvariantCulture), "A");
            if (_transport == "modbustcp")
            {
                if (string.IsNullOrEmpty(_host)) throw new InvalidOperationException("AcqModule 缺少地址（IP:端口）");
                _master = new ModbusTcpMaster(_host, _port, _timeoutMs);
            }
        }

        protected override void OnClose()
        {
            try { if (_master != null) _master.Dispose(); } catch { }
            _master = null;
        }

        protected override void OnPoll(DateTime now)
        {
            if (_lastV.Count > 0) SetMetric("电压", _lastV.Values.Average().ToString("0.00", CultureInfo.InvariantCulture), "V");
            if (_lastI.Count > 0) SetMetric("电流", _lastI.Values.Average().ToString("0.00", CultureInfo.InvariantCulture), "A");
            SetMetric("采集通道", (_lastV.Count > _lastI.Count ? _lastV.Count : _lastI.Count).ToString(), "路");
        }

        public override bool Readback(string channelKey, out string payload)
        {
            payload = null;
            var channel = channelKey ?? string.Empty;
            if (_transport != "modbustcp")
            {
                if (_simFailChannels.Contains(channel)) return false;
                _lastV[channel] = _simVoltage;
                _lastI[channel] = _simCurrent;
                payload = "V=" + _simVoltage.ToString("0.00", CultureInfo.InvariantCulture) + ";I=" + _simCurrent.ToString("0.00", CultureInfo.InvariantCulture);
                return true;
            }
            if (_master == null) return false;
            int slot;
            if (!_slotMap.TryGetValue(channel, out slot))
            {
                var digits = new string(channel.Where(char.IsDigit).ToArray());
                if (!int.TryParse(digits, out slot) || slot <= 0) slot = 1;
                slot -= 1;
            }
            var start = (ushort)(_regBase + slot * 2);
            ushort[] vals;
            string err;
            if (!_master.ReadHoldingRegisters(_unitId, start, 2, out vals, out err)) return false;
            var v = (vals[_vRegOffset & 1] * _vScale);
            var i = (vals[_iRegOffset & 1] * _iScale);
            _lastV[channel] = v;
            _lastI[channel] = i;
            payload = "V=" + v.ToString("0.00", CultureInfo.InvariantCulture) + ";I=" + i.ToString("0.000", CultureInfo.InvariantCulture);
            return true;
        }

        private static JObject ParseObject(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return new JObject();
            try { return JObject.Parse(text); } catch { return new JObject(); }
        }

        private static string GetStr(JObject o, string key)
        {
            if (o == null) return null;
            var t = o[key];
            return t == null || t.Type == JTokenType.Null ? null : t.ToString();
        }

        private static int GetInt(JObject o, string key, int def)
        {
            if (o == null) return def;
            var t = o[key];
            if (t == null || t.Type == JTokenType.Null) return def;
            int v;
            return int.TryParse(t.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : def;
        }

        private static double GetDouble(JObject o, string key, double def)
        {
            if (o == null) return def;
            var t = o[key];
            if (t == null || t.Type == JTokenType.Null) return def;
            double v;
            return double.TryParse(t.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def;
        }
    }
}
