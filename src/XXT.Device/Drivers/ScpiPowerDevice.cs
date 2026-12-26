using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Net.Sockets;
using System.Text;
using Newtonsoft.Json.Linq;
using XXT.Domain;
using XXT.Infrastructure;

namespace XXT.Device.Drivers
{
    /// <summary>
    /// 通用程控电源驱动（SCPI over TCP/LAN 或 串口 RS232）：
    /// 市面上主流品牌（Keysight/Agilent、Rigol、Chroma、ITECH、GW Instek、UNI-T 等）多数支持 SCPI；
    /// 命令模板可在 Parameters 中改写以适配具体型号；多路电源可用 channelMap 把库位通道映射到输出路号。
    /// 参数示例：{"transport":"tcp","host":"192.168.1.50","port":5025,"channelMap":{"A1":1,"A2":2},
    ///            "voltageSet":"SOUR{ch}:VOLT {v}","readVoltage":"MEAS{ch}:VOLT?"}
    /// </summary>
    public class ScpiPowerDevice : DeviceBase
    {
        private readonly JObject _cfg;
        private readonly string _transport;
        private readonly string _host;
        private readonly int _port;
        private readonly string _portName;
        private readonly int _serialBaud;
        private readonly int _timeoutMs;
        private readonly string _term;
        private readonly Dictionary<string, int> _channelMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly string _tplVoltageSet, _tplCurrentSet, _tplOutputSet, _tplReadVoltage, _tplReadCurrent, _tplReadOutput;

        private TcpClient _tcp;
        private NetworkStream _stream;
        private SerialPort _serial;
        private readonly object _ioLock = new object();

        public ScpiPowerDevice(DeviceConfig config) : base(config)
        {
            _cfg = Parse(config.Parameters);
            var addr = (config.Address ?? string.Empty).Trim();
            _transport = (GetStr(_cfg, "transport") ?? string.Empty).ToLowerInvariant();
            _host = GetStr(_cfg, "host");
            _port = GetInt(_cfg, "port", 5025);
            _portName = GetStr(_cfg, "portName");
            _serialBaud = GetInt(_cfg, "serialBaud", 9600);
            _timeoutMs = Math.Max(200, GetInt(_cfg, "timeoutMs", 800));
            _term = GetStr(_cfg, "terminator") ?? "\n";
            _tplVoltageSet = GetStr(_cfg, "voltageSet") ?? "VOLT {v}";
            _tplCurrentSet = GetStr(_cfg, "currentSet") ?? "CURR {v}";
            _tplOutputSet = GetStr(_cfg, "outputSet") ?? "OUTP {on}";
            _tplReadVoltage = GetStr(_cfg, "readVoltage") ?? "MEAS:VOLT?";
            _tplReadCurrent = GetStr(_cfg, "readCurrent") ?? "MEAS:CURR?";
            _tplReadOutput = GetStr(_cfg, "readOutput") ?? "OUTP?";

            if (string.IsNullOrEmpty(_host) && !string.IsNullOrEmpty(addr))
            {
                if (addr.StartsWith("COM", StringComparison.OrdinalIgnoreCase))
                {
                    var parts = addr.Split(':');
                    _portName = parts[0];
                    int sb;
                    if (parts.Length > 1 && int.TryParse(parts[1], out sb)) _serialBaud = sb;
                }
                else
                {
                    var parts = addr.Split(':');
                    _host = parts[0];
                    int p;
                    if (parts.Length > 1 && int.TryParse(parts[1], out p)) _port = p;
                }
            }
            if (string.IsNullOrEmpty(_transport))
            {
                _transport = (!string.IsNullOrEmpty(_portName) || addr.StartsWith("COM", StringComparison.OrdinalIgnoreCase)) ? "serial" : "tcp";
            }
            var map = _cfg["channelMap"] as JObject;
            if (map != null)
            {
                foreach (var p in map.Properties())
                {
                    int slot;
                    if (int.TryParse(p.Value == null ? string.Empty : p.Value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out slot))
                        _channelMap[p.Name] = slot;
                }
            }
        }

        protected override void OnOpen()
        {
            try
            {
                if (_transport == "serial")
                {
                    if (string.IsNullOrEmpty(_portName)) throw new InvalidOperationException("未配置串口名称（Parameters.portName 或地址 COM7:9600）");
                    _serial = new SerialPort(_portName, _serialBaud, Parity.None, 8, StopBits.One)
                    {
                        ReadTimeout = _timeoutMs,
                        WriteTimeout = _timeoutMs,
                        NewLine = _term.Replace("\\r", "\r").Replace("\\n", "\n")
                    };
                    _serial.Open();
                    _serial.DiscardInBuffer();
                    SetMetric("传输", "串口 " + _portName + " / " + _serialBaud);
                }
                else
                {
                    if (string.IsNullOrEmpty(_host)) throw new InvalidOperationException("未配置电源地址（Address 如 192.168.1.50:5025 或 Parameters.host）");
                    _tcp = new TcpClient();
                    var ar = _tcp.BeginConnect(_host, _port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(Math.Max(300, _timeoutMs)))
                    {
                        try { _tcp.Close(); } catch { }
                        throw new TimeoutException("连接 " + _host + ":" + _port + " 超时");
                    }
                    _tcp.EndConnect(ar);
                    _tcp.NoDelay = true;
                    _stream = _tcp.GetStream();
                    _stream.ReadTimeout = _timeoutMs;
                    _stream.WriteTimeout = _timeoutMs;
                    SetMetric("传输", "SCPI TCP " + _host + ":" + _port);
                }
                string id;
                if (TryQuery("*IDN?", out id) && !string.IsNullOrEmpty(id)) SetMetric("型号", id.Trim());
                Logger.Info("SCPI 电源已连接: " + Name + "（" + GetMetric("传输") + "）");
            }
            catch (Exception ex)
            {
                CloseTransport();
                Logger.Warn("SCPI 电源连接失败: " + Name + " - " + ex.Message);
                throw;
            }
        }

        protected override void OnClose()
        {
            CloseTransport();
        }

        private void CloseTransport()
        {
            try { if (_serial != null) { if (_serial.IsOpen) _serial.Close(); _serial.Dispose(); } } catch { }
            _serial = null;
            try { if (_stream != null) _stream.Dispose(); } catch { }
            _stream = null;
            try { if (_tcp != null) _tcp.Close(); } catch { }
            _tcp = null;
        }

        protected override void OnPoll(DateTime now)
        {
            // SCPI 电源为按需回读，不在轮询中增加总线负担；如需持续监测可在现场扩展。
        }

        protected override bool OnExecute(string command, string args, out string message)
        {
            return ExecuteOn(null, command, args, out message);
        }

        public override bool ExecuteForChannel(string channelKey, string command, string args, out string message)
        {
            return ExecuteOn(channelKey, command, args, out message);
        }

        public override bool Readback(string channelKey, out string payload)
        {
            return ReadbackOn(channelKey, out payload);
        }

        /// <summary>命令模板中使用 {ch}（如 SOUR{ch}:VOLT）时为通道独立作用域，各通道独占一路输出；否则为共享输出。</summary>
        public override string ResolveChannelScope(string channelKey)
        {
            return UsesChannelTemplate() ? (channelKey ?? string.Empty) : string.Empty;
        }

        private bool UsesChannelTemplate()
        {
            return _tplVoltageSet.IndexOf("{ch}", StringComparison.OrdinalIgnoreCase) >= 0
                   || _tplCurrentSet.IndexOf("{ch}", StringComparison.OrdinalIgnoreCase) >= 0
                   || _tplOutputSet.IndexOf("{ch}", StringComparison.OrdinalIgnoreCase) >= 0
                   || _tplReadVoltage.IndexOf("{ch}", StringComparison.OrdinalIgnoreCase) >= 0
                   || _tplReadCurrent.IndexOf("{ch}", StringComparison.OrdinalIgnoreCase) >= 0
                   || _tplReadOutput.IndexOf("{ch}", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private bool ExecuteOn(string channelKey, string command, string args, out string message)
        {
            message = null;
            var cmd = (command ?? string.Empty).ToUpperInvariant();
            string ch;
            if (!TryChannel(channelKey, out ch, out message)) return false;
            double value;
            if (cmd == "SETVOLTAGE" || cmd == "SETCURRENT")
            {
                if (!double.TryParse(args, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) { message = "参数无效: " + args; return false; }
                var text = FormatTemplate(cmd == "SETVOLTAGE" ? _tplVoltageSet : _tplCurrentSet, value, null, ch);
                return SendLine(text, out message);
            }
            if (cmd == "SETTEMP" || cmd == "STOP")
            {
                if (cmd == "STOP")
                {
                    var off = FormatTemplate(_tplOutputSet, 0, "OFF", ch);
                    return SendLine(off, out message);
                }
                message = "程控电源不支持温度设置";
                return false;
            }
            if (cmd == "ON" || cmd == "OFF")
            {
                var on = cmd == "ON";
                var text = FormatTemplate(_tplOutputSet, on ? 1 : 0, on ? "ON" : "OFF", ch);
                return SendLine(text, out message);
            }
            if (cmd == "RESETALARM")
            {
                return SendLine("*CLS", out message);
            }
            if (cmd == "READBACK")
            {
                string payload;
                if (!ReadbackOn(channelKey, out payload)) { message = "电源回读失败"; return false; }
                message = payload;
                return true;
            }
            message = "SCPI 电源不支持命令: " + command;
            return false;
        }

        private bool ReadbackOn(string channelKey, out string payload)
        {
            payload = null;
            string ch;
            string err;
            if (!TryChannel(channelKey, out ch, out err)) return false;
            string vs, is_, os;
            var okV = TryQuery(FormatTemplate(_tplReadVoltage, 0, null, ch), out vs);
            var okI = TryQuery(FormatTemplate(_tplReadCurrent, 0, null, ch), out is_);
            var okO = TryQuery(FormatTemplate(_tplReadOutput, 0, null, ch), out os);
            if (!okV && !okI && !okO) return false;
            double v, i;
            TryNum(vs, out v);
            TryNum(is_, out i);
            var on = string.Equals((os ?? string.Empty).Trim(), "1", StringComparison.OrdinalIgnoreCase)
                     || string.Equals((os ?? string.Empty).Trim(), "ON", StringComparison.OrdinalIgnoreCase);
            payload = "V=" + v.ToString("0.00", CultureInfo.InvariantCulture) + ";I=" + i.ToString("0.00", CultureInfo.InvariantCulture) + ";OUT=" + (on ? "1" : "0");
            return true;
        }

        private bool TryChannel(string channelKey, out string ch, out string message)
        {
            message = null;
            ch = string.Empty;
            if (!UsesChannelTemplate()) return true;
            int slot;
            if (!string.IsNullOrEmpty(channelKey) && _channelMap.TryGetValue(channelKey, out slot))
            {
                ch = slot.ToString(CultureInfo.InvariantCulture);
                return true;
            }
            message = "电源多路输出未映射到通道 " + (channelKey ?? "—") + "（请在 Parameters.channelMap 中配置，例如 {\"A1\":1}）";
            return false;
        }

        private string FormatTemplate(string template, double value, string onText, string ch)
        {
            var s = (template ?? string.Empty)
                .Replace("{v}", value.ToString("0.###", CultureInfo.InvariantCulture))
                .Replace("{ch}", ch ?? string.Empty);
            if (onText != null) s = s.Replace("{on}", onText);
            return s;
        }

        private bool SendLine(string command, out string message)
        {
            message = null;
            if (string.IsNullOrWhiteSpace(command)) { message = "SCPI 命令为空"; return false; }
            lock (_ioLock)
            {
                try
                {
                    if (_transport == "serial")
                    {
                        if (_serial == null || !_serial.IsOpen) { message = "电源串口未打开"; return false; }
                        _serial.Write(command + "\n");
                    }
                    else
                    {
                        if (_stream == null) { message = "电源网络未连接"; return false; }
                        var bytes = Encoding.ASCII.GetBytes(command + "\n");
                        _stream.Write(bytes, 0, bytes.Length);
                        _stream.Flush();
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    message = "SCPI 发送失败: " + ex.Message;
                    Logger.Warn("SCPI 发送失败: " + Name + " - " + ex.Message);
                    return false;
                }
            }
        }

        private bool TryQuery(string command, out string response)
        {
            response = null;
            if (!SendLine(command, out _)) return false;
            lock (_ioLock)
            {
                try
                {
                    if (_transport == "serial")
                    {
                        if (_serial == null || !_serial.IsOpen) return false;
                        var sb = new StringBuilder();
                        var deadline = DateTime.Now.AddMilliseconds(_timeoutMs);
                        while (DateTime.Now < deadline)
                        {
                            try
                            {
                                var chunk = _serial.ReadExisting();
                                if (!string.IsNullOrEmpty(chunk))
                                {
                                    sb.Append(chunk);
                                    if (sb.ToString().IndexOf('\n') >= 0 || sb.ToString().IndexOf('\r') >= 0) break;
                                }
                            }
                            catch { }
                            if (sb.Length > 0) break;
                            System.Threading.Thread.Sleep(10);
                        }
                        response = sb.ToString().Trim();
                        return response.Length > 0;
                    }
                    else
                    {
                        if (_stream == null) return false;
                        var buf = new byte[256];
                        var sb = new StringBuilder();
                        var deadline = DateTime.Now.AddMilliseconds(_timeoutMs);
                        while (DateTime.Now < deadline)
                        {
                            try
                            {
                                var n = _stream.Read(buf, 0, buf.Length);
                                if (n <= 0) break;
                                sb.Append(Encoding.ASCII.GetString(buf, 0, n));
                                var t = sb.ToString();
                                if (t.IndexOf('\n') >= 0 || t.IndexOf('\r') >= 0) break;
                            }
                            catch (IOException) { break; }
                        }
                        response = sb.ToString().Trim();
                        return response.Length > 0;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Warn("SCPI 查询失败: " + Name + " " + command + " - " + ex.Message);
                    return false;
                }
            }
        }

        private static void TryNum(string text, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text)) return;
            double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private string GetMetric(string name)
        {
            foreach (var m in GetMetrics())
            {
                if (string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)) return m.Value;
            }
            return string.Empty;
        }

        private static JObject Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return new JObject();
            try { return JObject.Parse(text); } catch { return new JObject(); }
        }

        private static string GetStr(JObject o, string key)
        {
            var t = o == null ? null : o[key];
            return t == null || t.Type == JTokenType.Null ? null : t.ToString();
        }

        private static int GetInt(JObject o, string key, int def)
        {
            var t = o == null ? null : o[key];
            int v;
            return t != null && int.TryParse(t.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : def;
        }
    }
}
