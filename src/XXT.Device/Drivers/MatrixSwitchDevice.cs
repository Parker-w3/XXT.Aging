using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using XXT.Domain;

namespace XXT.Device.Drivers
{
    /// <summary>
    /// 继电器/CAN 选通矩阵驱动（上位机控制，每次只选通一路）：
    /// 命令 SELECT:&lt;通道名&gt; / OPENALL / READBACK；参数示例：
    /// {"transport":"sim","coilBase":0,"settleMs":10,"topology":{"A1":0,"A2":1},"verify":true}
    /// transport=modbusTcp 时地址为 IP:端口（或参数 host/port），通过 FC05 写线圈通断。
    /// </summary>
    public class MatrixSwitchDevice : DeviceBase
    {
        private readonly string _transport;
        private readonly int _coilBase;
        private readonly int _settleMs;
        private readonly byte _unitId;
        private readonly bool _verify;
        private readonly string _host;
        private readonly int _port;
        private readonly int _timeoutMs;
        private readonly Dictionary<string, int> _topology = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private ModbusTcpMaster _master;
        private string _selected = string.Empty;
        private string _lastError = string.Empty;

        public MatrixSwitchDevice(DeviceConfig config) : base(config)
        {
            var cfg = ParseObject(config.Parameters);
            _transport = (GetStr(cfg, "transport") ?? (config.DriverType != null && config.DriverType.IndexOf("Sim", StringComparison.OrdinalIgnoreCase) >= 0 ? "sim" : "sim")).ToLowerInvariant();
            _coilBase = GetInt(cfg, "coilBase", 0);
            _settleMs = Math.Max(0, GetInt(cfg, "settleMs", 10));
            _unitId = (byte)GetInt(cfg, "unitId", 1);
            _verify = GetBool(cfg, "verify", false);
            _timeoutMs = GetInt(cfg, "timeoutMs", 800);
            var addr = config.Address ?? string.Empty;
            _host = GetStr(cfg, "host");
            _port = GetInt(cfg, "port", 502);
            if (string.IsNullOrEmpty(_host) && !string.IsNullOrEmpty(addr))
            {
                var parts = addr.Split(':');
                _host = parts[0];
                int p;
                if (parts.Length > 1 && int.TryParse(parts[1], out p)) _port = p;
            }
            var topo = cfg["topology"] as JObject;
            if (topo != null)
            {
                foreach (var p in topo.Properties())
                {
                    int v;
                    if (int.TryParse(p.Value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) _topology[p.Name] = v;
                }
            }
        }

        protected override void OnOpen()
        {
            SetMetric("控制方式", _transport == "modbustcp" ? "Modbus TCP 线圈" : "仿真");
            SetMetric("选通通道", "无");
            if (_transport == "modbustcp")
            {
                if (string.IsNullOrEmpty(_host)) throw new InvalidOperationException("MatrixSwitch 缺少地址（IP:端口）");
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
            SetMetric("选通通道", string.IsNullOrEmpty(_selected) ? "无" : _selected);
        }

        protected override bool OnExecute(string command, string args, out string message)
        {
            var cmd = (command ?? string.Empty).ToUpperInvariant();
            if (cmd == "SELECT")
            {
                var channel = (args ?? string.Empty).Trim();
                if (channel.Length == 0) { message = "SELECT 需要通道名"; return false; }
                var coil = ResolveCoil(channel);
                if (_transport == "modbustcp")
                {
                    string err;
                    if (!string.IsNullOrEmpty(_selected))
                    {
                        var oldCoil = ResolveCoil(_selected);
                        if (!_master.WriteSingleCoil(_unitId, (ushort)oldCoil, false, out err)) { message = err; _lastError = err; return false; }
                    }
                    if (!_master.WriteSingleCoil(_unitId, (ushort)coil, true, out err)) { message = err; _lastError = err; return false; }
                    // 线圈回读并非所有模块支持，_verify 预留：写命令成功即视为选通
                }
                _selected = channel;
                if (_settleMs > 0 && _transport == "modbustcp") System.Threading.Thread.Sleep(_settleMs);
                message = "已选通 " + channel + "（线圈 " + coil + "）";
                _lastError = string.Empty;
                return true;
            }
            if (cmd == "OPENALL")
            {
                if (_transport == "modbustcp" && !string.IsNullOrEmpty(_selected) && _master != null)
                {
                    string err;
                    var coil = ResolveCoil(_selected);
                    _master.WriteSingleCoil(_unitId, (ushort)coil, false, out err);
                }
                _selected = string.Empty;
                message = "矩阵已全部断开";
                return true;
            }
            if (cmd == "READBACK")
            {
                message = "SELECTED=" + _selected;
                return true;
            }
            return base.OnExecute(command, args, out message);
        }

        private int ResolveCoil(string channel)
        {
            int offset;
            if (_topology.TryGetValue(channel, out offset)) return _coilBase + offset;
            // 未配置拓扑时按通道序号推断：字母库位 + 数字位号
            var digits = new string((channel ?? string.Empty).Where(char.IsDigit).ToArray());
            int idx;
            if (int.TryParse(digits, out idx) && idx > 0) return _coilBase + idx - 1;
            return _coilBase;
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

        private static bool GetBool(JObject o, string key, bool def)
        {
            if (o == null) return def;
            var t = o[key];
            if (t == null || t.Type == JTokenType.Null) return def;
            bool v;
            if (bool.TryParse(t.ToString(), out v)) return v;
            var s = t.ToString().Trim();
            return s == "1" || s.Equals("yes", StringComparison.OrdinalIgnoreCase);
        }
    }
}
