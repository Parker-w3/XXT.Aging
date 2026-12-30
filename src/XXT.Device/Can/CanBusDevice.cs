using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using XXT.Domain;
using XXT.Infrastructure;

namespace XXT.Device.Can
{
    /// <summary>
    /// CAN 总线设备驱动：支持 ZLG / PCAN / 串口 SLCAN 等 CAN 卡与仿真模式，
    /// 按参数 JSON 中的节点/信号映射解码产品回读数据并挂到对应通道（如 A1、B2）。
    /// 参数示例：
    /// {
    ///   "adapter":"ZlgUsbCan", "deviceType":4, "deviceIndex":0, "canIndex":0, "baud":500000,
    ///   "nodes":[{"channel":"A1","rxId":"0x181"}],
    ///   "signals":[{"name":"电池电压","id":"0x181","start":0,"length":16,"scale":0.01,"unit":"V"}]
    /// }
    /// </summary>
    public class CanBusDevice : DeviceBase
    {
        private sealed class NodeDef
        {
            public string Channel;
            public uint RxId;
        }

        private sealed class SignalDef
        {
            public string Name;
            public uint FrameId;
            public string Channel;
            public int Start;
            public int Length = 8;
            public bool Signed;
            public double Scale = 1;
            public double Offset;
            public string Unit = string.Empty;
            public string Format = "0.##";
        }

        private readonly bool _simulated;
        private readonly string _adapterType;
        private readonly uint _deviceType;
        private readonly uint _deviceIndex;
        private readonly uint _canIndex;
        private readonly int _baud;
        private readonly int _dataBaud;
        private readonly bool _canFd;
        private readonly ushort _pcanChannel;
        private readonly string _portName;
        private readonly int _serialBaud;
        private readonly List<NodeDef> _nodes = new List<NodeDef>();
        private readonly List<SignalDef> _signals = new List<SignalDef>();
        private readonly HashSet<string> _simFailChannels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _simFailAll;
        private bool _matrixMode;
        private string _activeChannel = string.Empty;
        private readonly Dictionary<string, Dictionary<string, CanSignalValue>> _values =
            new Dictionary<string, Dictionary<string, CanSignalValue>>(StringComparer.OrdinalIgnoreCase);
        private ICanAdapter _adapter;
        private long _rxCount;
        private long _txCount;
        private long _decodeErrors;
        private bool _simulatedDataRequested;

        public CanBusDevice(DeviceConfig config) : base(config)
        {
            var cfg = ParseObject(config.Parameters);
            _adapterType = PickAdapterType(config, cfg);
            _simulated = _adapterType.Equals("Simulated", StringComparison.OrdinalIgnoreCase)
                         || _adapterType.Equals("Sim", StringComparison.OrdinalIgnoreCase)
                         || _adapterType.Equals("None", StringComparison.OrdinalIgnoreCase)
                         || string.IsNullOrEmpty(_adapterType);
            // ZLG-CANFD 未显式配置时默认 USBCANFD-100U(42)；其它按传统 USBCAN-II(4)
            var defaultDevType = _adapterType.IndexOf("Fd", StringComparison.OrdinalIgnoreCase) >= 0 ? 42 : 4;
            _deviceType = (uint)GetInt(cfg, "deviceType", defaultDevType);
            _deviceIndex = (uint)GetInt(cfg, "deviceIndex", 0);
            _canIndex = (uint)GetInt(cfg, "canIndex", 0);
            _baud = GetInt(cfg, "baud", 500000);
            _dataBaud = GetInt(cfg, "dataBaud", 2000000);
            _canFd = GetBool(cfg, "canFd", _adapterType.IndexOf("Fd", StringComparison.OrdinalIgnoreCase) >= 0);
            _pcanChannel = (ushort)GetInt(cfg, "pcanChannel", 0x51);
            _portName = GetStr(cfg, "port");
            _serialBaud = GetInt(cfg, "serialBaud", 115200);
            if (string.IsNullOrEmpty(_portName))
            {
                // 地址形如 COM3 或 COM3:115200 时也可作为串口 SLCAN 配置
                var addr = (config.Address ?? string.Empty).Trim();
                if (addr.StartsWith("COM", StringComparison.OrdinalIgnoreCase))
                {
                    var parts = addr.Split(':');
                    _portName = parts[0];
                    int sb;
                    if (parts.Length > 1 && int.TryParse(parts[1], out sb)) _serialBaud = sb;
                }
            }
            LoadMapping(cfg);
            _matrixMode = GetStr(cfg, "mode") != null && string.Equals(GetStr(cfg, "mode"), "matrix", StringComparison.OrdinalIgnoreCase);
            _simFailAll = GetBool(cfg, "simFailAll", false);
            var failChannels = cfg["simFailChannels"] as JArray;
            if (failChannels != null)
            {
                foreach (var t in failChannels) _simFailChannels.Add(t.ToString());
            }
        }

        protected override void OnOpen()
        {
            if (_simulated)
            {
                SetMetric("适配器", "仿真 CAN（按通道生成回读数据）");
                SetMetric("接收帧", "0", "帧");
                return;
            }
            string error;
            _adapter = BuildAdapter(out error);
            if (_adapter == null)
            {
                throw new InvalidOperationException(error ?? "CAN 适配器配置无效");
            }
            if (!_adapter.Open(out error))
            {
                _adapter = null;
                throw new InvalidOperationException(error ?? "CAN 适配器打开失败");
            }
            Logger.Info("CAN 设备已打开: " + Name + "（" + _adapter.Name + "）");
            SetMetric("适配器", _adapter.Name);
            SetMetric("接收帧", "0", "帧");
            SetMetric("信号定义", _signals.Count.ToString(), "项");
        }

        protected override void OnClose()
        {
            if (_adapter != null)
            {
                try { _adapter.Close(); } catch { }
                _adapter = null;
            }
        }

        protected override void OnPoll(DateTime now)
        {
            if (_adapter != null)
            {
                try
                {
                    var frames = _adapter.Receive(64);
                    for (var i = 0; i < frames.Count; i++) DecodeFrame(frames[i]);
                }
                catch (Exception ex)
                {
                    Logger.Warn("CAN 接收异常: " + Name + " - " + ex.Message);
                }
            }
            SetMetric("接收帧", _rxCount.ToString(), "帧");
            SetMetric("发送帧", _txCount.ToString(), "帧");
            if (_simulated) SetMetric("适配器", "仿真 CAN（按通道生成回读数据）");
            var channels = _values.Count;
            if (channels > 0) SetMetric("回读通道", channels.ToString(), "个");
            if (_decodeErrors > 0) SetMetric("解码异常", _decodeErrors.ToString(), "次");
        }

        /// <summary>获取指定通道（如 A1）的产品 CAN 回读数据；仿真/未配置 CAN 卡时生成仿真数据。</summary>
        public IList<CanSignalValue> GetChannelSignals(string channelName, int channelIndex, double productTemp)
        {
            if (_simulated)
            {
                if (_simFailAll || _simFailChannels.Contains(channelName ?? string.Empty)) return new List<CanSignalValue>();
                if (!_simulatedDataRequested)
                {
                    _simulatedDataRequested = true;
                    Logger.Info("CAN 仿真回读已启用（" + Name + "）：按通道生成产品数据。");
                }
                return CanSimulation.CreateSignals(channelName, channelIndex, productTemp);
            }
            Dictionary<string, CanSignalValue> map;
            if (string.IsNullOrEmpty(channelName) || !_values.TryGetValue(channelName, out map) || map.Count == 0)
            {
                return new List<CanSignalValue>();
            }
            // 按信号定义顺序返回
            var list = new List<CanSignalValue>();
            foreach (var def in _signals)
            {
                CanSignalValue v;
                if (map.TryGetValue(def.Name, out v)) list.Add(Clone(v));
            }
            foreach (var kv in map)
            {
                if (list.All(x => !string.Equals(x.Name, kv.Key, StringComparison.OrdinalIgnoreCase))) list.Add(Clone(kv.Value));
            }
            return list;
        }

        /// <summary>该 CAN 设备定义的信号名称/单位（CSV 采集表头用）；仿真模式返回仿真信号定义。</summary>
        public IList<CanSignalValue> GetSignalSchema()
        {
            if (_simulated) return CanSimulation.CreateSchema();
            var list = new List<CanSignalValue>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in _signals)
            {
                if (string.IsNullOrEmpty(s.Name) || !seen.Add(s.Name)) continue;
                list.Add(new CanSignalValue { Name = s.Name, Unit = s.Unit ?? string.Empty });
            }
            return list;
        }

        /// <summary>矩阵模式（一个 CAN 口接一个库位所有产品，经继电器逐台选通）。</summary>
        public bool MatrixMode { get { return _matrixMode; } }

        /// <summary>
        /// 选通通道上下文下发送一帧并可选等待期望应答（继电器矩阵轮询用）：
        /// 发送期间收到的帧归属到 channelName，避免多台产品同 ID 冲突；仿真模式按 simFailChannels 模拟无应答。
        /// </summary>
        public bool SendAndWait(string channelName, string args, string expectRxId, string expectMask, string expectValue, int timeoutMs, out string raw, out string message)
        {
            raw = string.Empty;
            message = null;
            var old = _activeChannel;
            _activeChannel = channelName ?? string.Empty;
            try
            {
                CanFrame frame;
                string error;
                if (!TryParseSendArgs(args, out frame, out error)) { message = error; return false; }
                var expect = !string.IsNullOrWhiteSpace(expectRxId);
                uint expectId = 0;
                if (expect && !TryParseId(expectRxId, out expectId)) { message = "期望应答 ID 无效: " + expectRxId; return false; }
                if (_simulated)
                {
                    if (_simFailAll || _simFailChannels.Contains(_activeChannel))
                    {
                        message = "仿真 CAN：通道 " + _activeChannel + " 无应答";
                        return false;
                    }
                    _txCount++;
                    message = "CAN 仿真发送 0x" + frame.Id.ToString("X") + "（" + CanSignalCodec.ToHex(frame.Data, frame.Length) + "）" + (expect ? "，仿真应答成功" : string.Empty);
                    return true;
                }
                if (_adapter == null) { message = "CAN 适配器未打开"; return false; }
                if (!_adapter.Send(frame, out error)) { message = error ?? "CAN 发送失败"; return false; }
                _txCount++;
                if (!expect) { message = "已发送 CAN 帧 0x" + frame.Id.ToString("X"); return true; }
                var mask = ParseHexBytes(expectMask);
                var value = ParseHexBytes(expectValue);
                var deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(20, timeoutMs));
                while (DateTime.UtcNow <= deadline)
                {
                    var frames = _adapter.Receive(32);
                    for (var i = 0; i < frames.Count; i++)
                    {
                        var f = frames[i];
                        DecodeFrame(f);
                        if (f.Id != expectId) continue;
                        if (MatchesMask(f, mask, value))
                        {
                            raw = CanSignalCodec.ToHex(f.Data, f.Length);
                            message = "收到应答 0x" + f.Id.ToString("X") + "（" + raw + "）";
                            return true;
                        }
                    }
                    if (frames.Count == 0) System.Threading.Thread.Sleep(5);
                }
                message = "CAN 应答超时（期望 0x" + expectId.ToString("X") + "）";
                return false;
            }
            finally
            {
                _activeChannel = old;
            }
        }

        private static byte[] ParseHexBytes(string text)
        {
            var t = (text ?? string.Empty).Trim();
            if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) t = t.Substring(2);
            t = t.Replace(" ", string.Empty).Replace("-", string.Empty);
            if (t.Length == 0 || t.Length % 2 != 0) return new byte[0];
            var result = new byte[t.Length / 2];
            for (var i = 0; i < result.Length; i++)
            {
                byte b;
                if (!byte.TryParse(t.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b)) return new byte[0];
                result[i] = b;
            }
            return result;
        }

        private static bool MatchesMask(CanFrame frame, byte[] mask, byte[] value)
        {
            if (mask == null || mask.Length == 0) return true;
            for (var i = 0; i < mask.Length; i++)
            {
                var data = i < frame.Length ? frame.Data[i] : (byte)0;
                var v = i < value.Length ? value[i] : (byte)0;
                if ((data & mask[i]) != (v & mask[i])) return false;
            }
            return true;
        }

        /// <summary>是否芯片级仿真模式（界面提示用）。</summary>
        public bool Simulated { get { return _simulated; } }
        public string AdapterName { get { return _simulated ? "仿真 CAN" : (_adapter == null ? _adapterType : _adapter.Name); } }

        protected override bool OnExecute(string command, string args, out string message)
        {
            var cmd = (command ?? string.Empty).ToUpperInvariant();
            if (cmd == "READBACK")
            {
                message = "CAN 接收帧=" + _rxCount + "，发送帧=" + _txCount + "，" + (_simulated ? "仿真模式" : (AdapterName ?? _adapterType));
                return true;
            }
            if (cmd == "SEND")
            {
                CanFrame frame;
                string error;
                if (!TryParseSendArgs(args, out frame, out error)) { message = error; return false; }
                if (_simulated)
                {
                    _txCount++;
                    message = "CAN 仿真发送 0x" + frame.Id.ToString("X") + "（" + CanSignalCodec.ToHex(frame.Data, frame.Length) + "）";
                    return true;
                }
                if (_adapter == null) { message = "CAN 适配器未打开"; return false; }
                if (!_adapter.Send(frame, out error)) { message = error ?? "CAN 发送失败"; return false; }
                _txCount++;
                message = "已发送 CAN 帧 0x" + frame.Id.ToString("X") + "（" + CanSignalCodec.ToHex(frame.Data, frame.Length) + "）";
                return true;
            }
            if (cmd == "RESETALARM")
            {
                message = "CAN 设备无需报警复位";
                return true;
            }
            if (cmd == "SETTEMP" || cmd == "SETVOLTAGE" || cmd == "SETCURRENT" || cmd == "STOP" || cmd == "ON" || cmd == "OFF")
            {
                message = "CAN 总线设备不支持电源/温箱指令: " + cmd;
                return false;
            }
            return base.OnExecute(command, args, out message);
        }

        // ---------------- 内部实现 ----------------

        private ICanAdapter BuildAdapter(out string error)
        {
            error = null;
            var type = _adapterType;
            if (type.Equals("ZlgUsbCan", StringComparison.OrdinalIgnoreCase) || type.Equals("ZLG-USBCAN", StringComparison.OrdinalIgnoreCase))
                return new ZlgControlCanAdapter(_deviceType, _deviceIndex, _canIndex, _baud);
            if (type.Equals("ZlgCanFd", StringComparison.OrdinalIgnoreCase) || type.Equals("ZLG-CANFD", StringComparison.OrdinalIgnoreCase))
                return new ZlgCanFdAdapter(_deviceType, _deviceIndex, _canIndex, _baud, _dataBaud, _canFd);
            if (type.Equals("Pcan", StringComparison.OrdinalIgnoreCase) || type.Equals("PCAN", StringComparison.OrdinalIgnoreCase))
                return new PcanAdapter(_pcanChannel, _baud);
            if (type.Equals("Slcan", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(_portName))
                {
                    error = "SLCAN 适配器需要在 Parameters 中配置 port（如 COM3）或在地址中填写 COM3:115200。";
                    return null;
                }
                return new SlcanCanAdapter(_portName, _serialBaud, _baud);
            }
            error = "未知的 CAN 适配器类型: " + type + "（支持 ZlgUsbCan / ZlgCanFd / Pcan / Slcan / Simulated）";
            return null;
        }

        private void DecodeFrame(CanFrame frame)
        {
            if (frame == null) return;
            _rxCount++;
            try
            {
                var channels = new List<string>();
                if (!string.IsNullOrEmpty(_activeChannel))
                {
                    channels.Add(_activeChannel);
                }
                else
                {
                    foreach (var n in _nodes)
                    {
                        if (n.RxId == frame.Id && !string.IsNullOrEmpty(n.Channel)) channels.Add(n.Channel);
                    }
                }
                var matched = _signals.Where(s => s.FrameId == frame.Id).ToList();
                if (matched.Count == 0) return;
                if (channels.Count == 0)
                {
                    foreach (var s in matched)
                    {
                        if (!string.IsNullOrEmpty(s.Channel)) channels.Add(s.Channel);
                    }
                }
                if (channels.Count == 0) return;
                foreach (var ch in channels.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    Dictionary<string, CanSignalValue> map;
                    if (!_values.TryGetValue(ch, out map))
                    {
                        map = new Dictionary<string, CanSignalValue>(StringComparer.OrdinalIgnoreCase);
                        _values[ch] = map;
                    }
                    foreach (var s in matched)
                    {
                        if (string.IsNullOrEmpty(_activeChannel) && !string.IsNullOrEmpty(s.Channel) && !string.Equals(s.Channel, ch, StringComparison.OrdinalIgnoreCase)) continue;
                        var value = CanSignalCodec.Decode(frame.Data, s.Start, s.Length, s.Signed, s.Scale, s.Offset);
                        map[s.Name] = new CanSignalValue
                        {
                            Name = s.Name,
                            Value = value,
                            ValueText = value.ToString(s.Format, CultureInfo.InvariantCulture),
                            Unit = s.Unit ?? string.Empty,
                            FrameId = "0x" + frame.Id.ToString(frame.Extended ? "X8" : "X3"),
                            Raw = CanSignalCodec.ToHex(frame.Data, frame.Length),
                            UpdatedAt = frame.Time == default(DateTime) ? DateTime.Now : frame.Time
                        };
                    }
                }
            }
            catch (Exception ex)
            {
                _decodeErrors++;
                Logger.Warn("CAN 信号解码失败: " + Name + " - " + ex.Message);
            }
        }

        private void LoadMapping(JObject cfg)
        {
            var nodes = cfg == null ? null : cfg["nodes"] as JArray;
            if (nodes != null)
            {
                foreach (var n in nodes.OfType<JObject>())
                {
                    uint id;
                    if (!TryParseId(GetStr(n, "rxId"), out id)) continue;
                    _nodes.Add(new NodeDef { Channel = GetStr(n, "channel"), RxId = id });
                }
            }
            var signals = cfg == null ? null : cfg["signals"] as JArray;
            if (signals != null)
            {
                foreach (var s in signals.OfType<JObject>())
                {
                    uint id;
                    if (!TryParseId(GetStr(s, "id"), out id)) continue;
                    _signals.Add(new SignalDef
                    {
                        Name = GetStr(s, "name") ?? ("信号 0x" + id.ToString("X")),
                        FrameId = id,
                        Channel = GetStr(s, "channel"),
                        Start = GetInt(s, "start", 0),
                        Length = Math.Max(1, Math.Min(64, GetInt(s, "length", 8))),
                        Signed = GetBool(s, "signed", false),
                        Scale = GetDouble(s, "scale", 1),
                        Offset = GetDouble(s, "offset", 0),
                        Unit = GetStr(s, "unit") ?? string.Empty,
                        Format = GetStr(s, "format") ?? "0.##"
                    });
                }
            }
        }

        private static string PickAdapterType(DeviceConfig config, JObject cfg)
        {
            var adapter = cfg == null ? null : GetStr(cfg, "adapter");
            if (!string.IsNullOrEmpty(adapter)) return adapter;
            var driver = config == null ? string.Empty : (config.DriverType ?? string.Empty);
            if (driver.Equals("CanSim", StringComparison.OrdinalIgnoreCase)) return "Simulated";
            if (driver.Equals("CanZlgUsbCan", StringComparison.OrdinalIgnoreCase) || driver.Equals("CanZlgControlCan", StringComparison.OrdinalIgnoreCase)) return "ZlgUsbCan";
            if (driver.Equals("CanZlgCanFd", StringComparison.OrdinalIgnoreCase) || driver.Equals("CanZlgFd", StringComparison.OrdinalIgnoreCase)) return "ZlgCanFd";
            if (driver.Equals("CanPcan", StringComparison.OrdinalIgnoreCase)) return "Pcan";
            if (driver.Equals("CanSlcan", StringComparison.OrdinalIgnoreCase)) return "Slcan";
            if (config != null && config.Simulated) return "Simulated";
            return "Simulated";
        }

        private static bool TryParseId(string text, out uint id)
        {
            id = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var t = text.Trim();
            if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return uint.TryParse(t.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out id);
            return uint.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out id)
                   || uint.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out id);
        }

        private bool TryParseSendArgs(string args, out CanFrame frame, out string error)
        {
            frame = null;
            error = null;
            if (string.IsNullOrWhiteSpace(args)) { error = "SEND 参数格式：CANID:数据，例如 0x101:0102AABB 或 0x181:R（远程帧）"; return false; }
            var parts = args.Trim().Split(new[] { ':', '#' }, 2);
            if (parts.Length == 0) { error = "SEND 参数无效"; return false; }
            var idText = parts[0].Trim();
            if (idText.StartsWith("S", StringComparison.OrdinalIgnoreCase) || idText.StartsWith("X", StringComparison.OrdinalIgnoreCase))
            {
                // 支持 ZLG 风格的 标准帧/扩展帧 前缀
                var extendedHint = idText.StartsWith("X", StringComparison.OrdinalIgnoreCase);
                idText = idText.Substring(1);
                uint hid;
                if (!uint.TryParse(idText, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hid)) { error = "CAN ID 无效: " + parts[0]; return false; }
                frame = new CanFrame { Id = hid, Extended = extendedHint };
            }
            else
            {
                uint id;
                if (!TryParseId(idText, out id)) { error = "CAN ID 无效: " + idText; return false; }
                frame = new CanFrame { Id = id, Extended = id > 0x7FF };
            }
            var dataText = parts.Length > 1 ? parts[1].Trim() : string.Empty;
            if (dataText.Equals("R", StringComparison.OrdinalIgnoreCase))
            {
                frame.Remote = true;
                frame.Length = 0;
                return true;
            }
            dataText = dataText.Replace(" ", string.Empty).Replace("-", string.Empty);
            var maxChars = _canFd ? 128 : 16;
            if (dataText.Length % 2 != 0 || dataText.Length > maxChars) { error = _canFd ? "CANFD 数据长度需为 0~64 字节的十六进制串" : "CAN 数据长度需为 0~8 字节的十六进制串"; return false; }
            frame.Length = dataText.Length / 2;
            for (var i = 0; i < frame.Length; i++)
            {
                byte b;
                if (!byte.TryParse(dataText.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b)) { error = "CAN 数据不是有效十六进制"; return false; }
                frame.Data[i] = b;
            }
            return true;
        }

        private static CanSignalValue Clone(CanSignalValue v)
        {
            return new CanSignalValue { Name = v.Name, Value = v.Value, ValueText = v.ValueText, Unit = v.Unit, FrameId = v.FrameId, Raw = v.Raw, UpdatedAt = v.UpdatedAt };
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
            if (t == null || t.Type == JTokenType.Null) return null;
            return t.ToString();
        }

        private static int GetInt(JObject o, string key, int def)
        {
            if (o == null) return def;
            var t = o[key];
            if (t == null || t.Type == JTokenType.Null) return def;
            int v;
            if (int.TryParse(t.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return v;
            if (t.Type == JTokenType.String)
            {
                var s = t.ToString().Trim();
                if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && int.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return v;
            }
            return def;
        }

        private static double GetDouble(JObject o, string key, double def)
        {
            if (o == null) return def;
            var t = o[key];
            if (t == null || t.Type == JTokenType.Null) return def;
            double v;
            return double.TryParse(t.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def;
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
