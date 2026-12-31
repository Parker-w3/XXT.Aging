using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using Newtonsoft.Json.Linq;
using XXT.Domain;

namespace XXT.Device
{
    /// <summary>Modbus TCP 寄存器映射参数（可通过设备配置的 Parameters JSON 覆盖）。</summary>
    public class ModbusOptions
    {
        public string Host = "127.0.0.1";
        public int Port = 502;
        public byte UnitId = 1;
        public int TimeoutMs = 800;
        // 温箱
        public int TempReg = 0;
        public double TempScale = 0.1;
        public double TempOffset = 0;
        public int TargetTempReg = 10;
        public double TargetTempScale = 0.1;
        public double AmbientTemp = 25;
        // 电源 / 负载
        public int VoltageReg = 0;
        public double VoltageScale = 0.01;
        public int CurrentReg = 1;
        public double CurrentScale = 0.01;
        public int SetVoltageReg = 20;
        public double SetVoltageScale = 0.01;
        public int SetCurrentReg = 21;
        public double SetCurrentScale = 0.01;
        // 开关量与状态
        public int LoadCoil = 0;
        public int ResetCoil = -1;
        public int HeartbeatReg = -1;
        public int DiStart = 0;
        public int DiCount = 8;
        public int DoStart = 0;
        public int DoCount = 8;

        public static ModbusOptions Parse(string address, string parameters)
        {
            var opt = new ModbusOptions();
            if (!string.IsNullOrWhiteSpace(address))
            {
                var text = address.Trim();
                var idx = text.LastIndexOf(':');
                if (idx > 0 && idx < text.Length - 1)
                {
                    int port;
                    if (int.TryParse(text.Substring(idx + 1), out port))
                    {
                        opt.Host = text.Substring(0, idx).Trim();
                        opt.Port = port;
                    }
                    else opt.Host = text;
                }
                else opt.Host = text;
            }
            if (!string.IsNullOrWhiteSpace(parameters))
            {
                try
                {
                    var jo = JObject.Parse(parameters);
                    opt.UnitId = (byte)GetInt(jo, "unitId", opt.UnitId);
                    opt.TimeoutMs = GetInt(jo, "timeoutMs", opt.TimeoutMs);
                    opt.TempReg = GetInt(jo, "tempReg", opt.TempReg);
                    opt.TempScale = GetDouble(jo, "tempScale", opt.TempScale);
                    opt.TempOffset = GetDouble(jo, "tempOffset", opt.TempOffset);
                    opt.TargetTempReg = GetInt(jo, "targetTempReg", opt.TargetTempReg);
                    opt.TargetTempScale = GetDouble(jo, "targetTempScale", opt.TargetTempScale);
                    opt.AmbientTemp = GetDouble(jo, "ambientTemp", opt.AmbientTemp);
                    opt.VoltageReg = GetInt(jo, "voltageReg", opt.VoltageReg);
                    opt.VoltageScale = GetDouble(jo, "voltageScale", opt.VoltageScale);
                    opt.CurrentReg = GetInt(jo, "currentReg", opt.CurrentReg);
                    opt.CurrentScale = GetDouble(jo, "currentScale", opt.CurrentScale);
                    opt.SetVoltageReg = GetInt(jo, "setVoltageReg", opt.SetVoltageReg);
                    opt.SetVoltageScale = GetDouble(jo, "setVoltageScale", opt.SetVoltageScale);
                    opt.SetCurrentReg = GetInt(jo, "setCurrentReg", opt.SetCurrentReg);
                    opt.SetCurrentScale = GetDouble(jo, "setCurrentScale", opt.SetCurrentScale);
                    opt.LoadCoil = GetInt(jo, "loadCoil", opt.LoadCoil);
                    opt.ResetCoil = GetInt(jo, "resetCoil", opt.ResetCoil);
                    opt.HeartbeatReg = GetInt(jo, "heartbeatReg", opt.HeartbeatReg);
                    opt.DiStart = GetInt(jo, "diStart", opt.DiStart);
                    opt.DiCount = GetInt(jo, "diCount", opt.DiCount);
                    opt.DoStart = GetInt(jo, "doStart", opt.DoStart);
                    opt.DoCount = GetInt(jo, "doCount", opt.DoCount);
                }
                catch
                {
                    // 参数不是合法 JSON 时使用默认映射，避免设备不可用
                }
            }
            if (opt.TimeoutMs < 100) opt.TimeoutMs = 100;
            if (opt.TempScale <= 0) opt.TempScale = 0.1;
            if (opt.TargetTempScale <= 0) opt.TargetTempScale = 0.1;
            if (opt.VoltageScale <= 0) opt.VoltageScale = 0.01;
            if (opt.CurrentScale <= 0) opt.CurrentScale = 0.01;
            if (opt.SetVoltageScale <= 0) opt.SetVoltageScale = 0.01;
            if (opt.SetCurrentScale <= 0) opt.SetCurrentScale = 0.01;
            return opt;
        }

        private static int GetInt(JObject jo, string key, int fallback)
        {
            var token = jo[key];
            if (token == null || token.Type == JTokenType.Null) return fallback;
            int value;
            return int.TryParse(token.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : fallback;
        }

        private static double GetDouble(JObject jo, string key, double fallback)
        {
            var token = jo[key];
            if (token == null || token.Type == JTokenType.Null) return fallback;
            double value;
            return double.TryParse(token.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) ? value : fallback;
        }
    }

    /// <summary>轻量 Modbus TCP 主站：支持 FC01/02/03/04/05/06。</summary>
    internal class ModbusTcpMaster : IDisposable
    {
        private readonly object _sync = new object();
        private TcpClient _client;
        private NetworkStream _stream;
        private ushort _transactionId;

        public string Host { get; private set; }
        public int Port { get; private set; }
        public int TimeoutMs { get; private set; }
        public bool Connected { get { var c = _client; return c != null && c.Connected; } }

        public ModbusTcpMaster(string host, int port, int timeoutMs)
        {
            Host = host;
            Port = port;
            TimeoutMs = timeoutMs;
        }

        public void Connect()
        {
            lock (_sync)
            {
                CloseInternal();
                var client = new TcpClient();
                try
                {
                    var async = client.BeginConnect(Host, Port, null, null);
                    if (!async.AsyncWaitHandle.WaitOne(TimeoutMs))
                    {
                        throw new TimeoutException("连接 " + Host + ":" + Port + " 超时(" + TimeoutMs + "ms)");
                    }
                    client.EndConnect(async);
                    client.NoDelay = true;
                    client.ReceiveTimeout = TimeoutMs;
                    client.SendTimeout = TimeoutMs;
                    _client = client;
                    _stream = client.GetStream();
                }
                catch
                {
                    try { client.Close(); } catch { }
                    throw;
                }
            }
        }

        public void Close()
        {
            lock (_sync) { CloseInternal(); }
        }

        private void CloseInternal()
        {
            try { if (_stream != null) _stream.Dispose(); } catch { }
            try { if (_client != null) _client.Close(); } catch { }
            _stream = null;
            _client = null;
        }

        private byte[] ReadExactly(int count)
        {
            var buffer = new byte[count];
            var offset = 0;
            while (offset < count)
            {
                var read = _stream.Read(buffer, offset, count - offset);
                if (read <= 0) throw new IOException("连接被对端关闭");
                offset += read;
            }
            return buffer;
        }

        private byte[] Request(byte unitId, byte[] pdu)
        {
            lock (_sync)
            {
                if (_client == null || _stream == null || !_client.Connected)
                {
                    Connect();
                }
                var tid = unchecked(++_transactionId);
                var frame = new byte[7 + pdu.Length];
                frame[0] = (byte)(tid >> 8);
                frame[1] = (byte)(tid & 0xFF);
                frame[2] = 0;
                frame[3] = 0;
                var length = pdu.Length + 1;
                frame[4] = (byte)(length >> 8);
                frame[5] = (byte)(length & 0xFF);
                frame[6] = unitId;
                Buffer.BlockCopy(pdu, 0, frame, 7, pdu.Length);
                try
                {
                    _stream.Write(frame, 0, frame.Length);
                    var header = ReadExactly(7);
                    var respLength = (header[4] << 8) | header[5];
                    if (respLength < 2) throw new IOException("Modbus 响应长度异常");
                    var body = ReadExactly(respLength - 1);
                    var function = body[0];
                    if ((function & 0x80) != 0)
                    {
                        var code = body.Length > 1 ? body[1] : (byte)0;
                        throw new IOException("Modbus 异常响应 0x" + code.ToString("X2") + "（功能码 " + (function & 0x7F) + "）");
                    }
                    if (function != pdu[0])
                    {
                        throw new IOException("Modbus 功能码不匹配: 期望 " + pdu[0] + " 实际 " + function);
                    }
                    var payload = new byte[body.Length - 1];
                    Array.Copy(body, 1, payload, 0, payload.Length);
                    return payload;
                }
                catch
                {
                    CloseInternal();
                    throw;
                }
            }
        }

        private static byte[] BuildReadRequest(byte function, ushort address, ushort count)
        {
            return new byte[]
            {
                function,
                (byte)(address >> 8), (byte)(address & 0xFF),
                (byte)(count >> 8), (byte)(count & 0xFF)
            };
        }

        public ushort[] ReadRegisters(byte function, ushort address, ushort count)
        {
            if (count < 1 || count > 125) throw new ArgumentOutOfRangeException("count");
            var payload = Request(GetUnitId(), BuildReadRequest(function, address, count));
            if (payload.Length < 1 || payload[0] != count * 2) throw new IOException("Modbus 寄存器响应长度异常");
            var values = new ushort[count];
            for (var i = 0; i < count; i++)
            {
                values[i] = (ushort)((payload[1 + i * 2] << 8) | payload[2 + i * 2]);
            }
            return values;
        }

        private byte _unitId = 1;
        public byte UnitId
        {
            get { return _unitId; }
            set { _unitId = value; }
        }
        private byte GetUnitId() { return _unitId; }

        public bool[] ReadCoils(byte function, ushort address, ushort count)
        {
            if (count < 1 || count > 2000) throw new ArgumentOutOfRangeException("count");
            var payload = Request(GetUnitId(), BuildReadRequest(function, address, count));
            var byteCount = (count + 7) / 8;
            if (payload.Length < 1 + byteCount) throw new IOException("Modbus 线圈响应长度异常");
            var values = new bool[count];
            for (var i = 0; i < count; i++)
            {
                values[i] = (payload[1 + i / 8] & (1 << (i % 8))) != 0;
            }
            return values;
        }

        public void WriteSingleRegister(ushort address, ushort value)
        {
            var pdu = new byte[]
            {
                0x06,
                (byte)(address >> 8), (byte)(address & 0xFF),
                (byte)(value >> 8), (byte)(value & 0xFF)
            };
            Request(GetUnitId(), pdu);
        }

        public void WriteSingleCoil(ushort address, bool value)
        {
            var pdu = new byte[]
            {
                0x05,
                (byte)(address >> 8), (byte)(address & 0xFF),
                (byte)(value ? 0xFF : 0x00), 0x00
            };
            Request(GetUnitId(), pdu);
        }

        public void Dispose()
        {
            Close();
        }
    }

    /// <summary>
    /// 通用 Modbus TCP 设备驱动：按设备类别（温箱/电源/负载/PLC/IO）与 Parameters 中的寄存器映射
    /// 完成采集与指令下发，适配不同厂家设备时只需改配置无需改代码。
    /// </summary>
    public class ModbusTcpDevice : DeviceBase
    {
        private readonly ModbusOptions _opt;
        private readonly ModbusTcpMaster _master;
        private bool _opened;
        private DateTime _retryAfterUtc = DateTime.MinValue;

        public ModbusTcpDevice(DeviceConfig config) : base(config)
        {
            _opt = ModbusOptions.Parse(config.Address, config.Parameters);
            _master = new ModbusTcpMaster(_opt.Host, _opt.Port, _opt.TimeoutMs) { UnitId = _opt.UnitId };
            SetMetric("通讯端点", _opt.Host + ":" + _opt.Port + " / 站号 " + _opt.UnitId);
        }

        protected override void OnOpen()
        {
            try
            {
                _master.Connect();
            }
            catch
            {
                _retryAfterUtc = DateTime.UtcNow.AddSeconds(3);
                throw;
            }
            _opened = true;
            _retryAfterUtc = DateTime.MinValue;
            PublishStaticMetrics();
        }

        protected override void OnClose()
        {
            _opened = false;
            _master.Close();
        }

        private void PublishStaticMetrics()
        {
            SetMetric("通讯端点", _opt.Host + ":" + _opt.Port + " / 站号 " + _opt.UnitId);
        }

        protected override void OnPoll(DateTime now)
        {
            if (!_opened)
            {
                // 设备通讯失败后短时间内跳过重连，避免每次轮询都阻塞等待连接超时（拖慢整个刷新周期与界面）
                if (DateTime.UtcNow < _retryAfterUtc) return;
                try
                {
                    _master.Connect();
                    _opened = true;
                    _retryAfterUtc = DateTime.MinValue;
                }
                catch
                {
                    _retryAfterUtc = DateTime.UtcNow.AddSeconds(3);
                    throw;
                }
            }
            try
            {
                PublishStaticMetrics();
                switch (Category)
                {
                    case DeviceCategory.TemperatureChamber:
                        PollChamber();
                        break;
                    case DeviceCategory.DcPower:
                        PollPower();
                        break;
                    case DeviceCategory.ElectronicLoad:
                        PollLoad();
                        break;
                    default:
                        PollDiscrete();
                        break;
                }
                if (State == DeviceState.Fault) SetState(DeviceState.Idle);
            }
            catch
            {
                _opened = false;
                _retryAfterUtc = DateTime.UtcNow.AddSeconds(3);
                _master.Close();
                throw;
            }
        }

        private void PollChamber()
        {
            var raw = _master.ReadRegisters(0x04, (ushort)_opt.TempReg, 1)[0];
            var temp = raw * _opt.TempScale + _opt.TempOffset;
            SetMetric("温度", temp.ToString("0.0", CultureInfo.InvariantCulture), "℃");
            var targetRaw = _master.ReadRegisters(0x03, (ushort)_opt.TargetTempReg, 1)[0];
            var target = targetRaw * _opt.TargetTempScale;
            SetMetric("设定温度", target.ToString("0.0", CultureInfo.InvariantCulture), "℃");
        }

        private void PollPower()
        {
            var rawV = _master.ReadRegisters(0x03, (ushort)_opt.VoltageReg, 1)[0];
            var rawI = _master.ReadRegisters(0x03, (ushort)_opt.CurrentReg, 1)[0];
            var voltage = rawV * _opt.VoltageScale;
            var current = rawI * _opt.CurrentScale;
            SetMetric("电压", voltage.ToString("0.00", CultureInfo.InvariantCulture), "V");
            SetMetric("电流", current.ToString("0.00", CultureInfo.InvariantCulture), "A");
            SetMetric("功率", (voltage * current).ToString("0.0", CultureInfo.InvariantCulture), "W");
        }

        private void PollLoad()
        {
            PollPower();
            var on = _master.ReadCoils(0x01, (ushort)_opt.LoadCoil, 1)[0];
            SetMetric("拉载", on ? "开启" : "关闭");
        }

        private void PollDiscrete()
        {
            if (_opt.HeartbeatReg >= 0)
            {
                var hb = _master.ReadRegisters(0x03, (ushort)_opt.HeartbeatReg, 1)[0];
                SetMetric("心跳", hb.ToString(), "次");
            }
            if (_opt.DiCount > 0)
            {
                var di = _master.ReadCoils(0x02, (ushort)_opt.DiStart, (ushort)Math.Min(16, _opt.DiCount));
                SetMetric("DI", "0x" + BitsToHex(di), "点");
            }
            if (_opt.DoCount > 0)
            {
                var dout = _master.ReadCoils(0x01, (ushort)_opt.DoStart, (ushort)Math.Min(16, _opt.DoCount));
                SetMetric("DO", "0x" + BitsToHex(dout), "点");
            }
        }

        private static string BitsToHex(bool[] bits)
        {
            var value = 0;
            for (var i = 0; i < bits.Length && i < 16; i++)
            {
                if (bits[i]) value |= 1 << i;
            }
            return value.ToString("X2");
        }

        protected override bool OnExecute(string command, string args, out string message)
        {
            var cmd = (command ?? string.Empty).ToUpperInvariant();
            if (cmd == "READDI")
            {
                var di = _master.ReadCoils(0x02, (ushort)_opt.DiStart, (ushort)Math.Max(1, Math.Min(16, _opt.DiCount)));
                message = "DI 状态: 0x" + BitsToHex(di);
                return true;
            }
            if (cmd == "READDO")
            {
                var dout = _master.ReadCoils(0x01, (ushort)_opt.DoStart, (ushort)Math.Max(1, Math.Min(16, _opt.DoCount)));
                message = "DO 状态: 0x" + BitsToHex(dout);
                return true;
            }
            if (cmd == "ON" || cmd == "OFF")
            {
                _master.WriteSingleCoil((ushort)_opt.LoadCoil, cmd == "ON");
                message = cmd == "ON" ? "输出/拉载已开启（线圈 " + _opt.LoadCoil + "）" : "输出/拉载已关闭（线圈 " + _opt.LoadCoil + "）";
                return true;
            }
            if (cmd == "RESETALARM")
            {
                if (_opt.ResetCoil < 0)
                {
                    message = "未配置复位线圈（Parameters.resetCoil）";
                    return false;
                }
                _master.WriteSingleCoil((ushort)_opt.ResetCoil, true);
                message = "复位线圈 " + _opt.ResetCoil + " 已置位";
                return true;
            }
            double value;
            if (cmd == "SETTEMP" || cmd == "STOP" || cmd == "SETVOLTAGE" || cmd == "SETCURRENT")
            {
                double target;
                if (cmd == "STOP")
                {
                    target = _opt.AmbientTemp;
                }
                else if (!double.TryParse(args, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                {
                    message = "参数无效: " + args;
                    return false;
                }
                else target = value;

                switch (cmd)
                {
                    case "SETTEMP":
                        WriteScaled((ushort)_opt.TargetTempReg, target, _opt.TargetTempScale);
                        message = "目标温度写入寄存器 " + _opt.TargetTempReg + " → " + target.ToString("0.0") + "℃";
                        return true;
                    case "STOP":
                        WriteScaled((ushort)_opt.TargetTempReg, target, _opt.TargetTempScale);
                        message = "温控停止，设定寄存器恢复 " + target.ToString("0.0") + "℃";
                        return true;
                    case "SETVOLTAGE":
                        WriteScaled((ushort)_opt.SetVoltageReg, target, _opt.SetVoltageScale);
                        message = "电压写入寄存器 " + _opt.SetVoltageReg + " → " + target.ToString("0.00") + "V";
                        return true;
                    case "SETCURRENT":
                        WriteScaled((ushort)_opt.SetCurrentReg, target, _opt.SetCurrentScale);
                        message = "电流写入寄存器 " + _opt.SetCurrentReg + " → " + target.ToString("0.00") + "A";
                        return true;
                }
            }
            return base.OnExecute(command, args, out message);
        }

        private void WriteScaled(ushort register, double value, double scale)
        {
            var raw = (int)Math.Round(value / scale);
            if (raw < short.MinValue) raw = short.MinValue;
            if (raw > ushort.MaxValue) raw = ushort.MaxValue;
            _master.WriteSingleRegister(register, (ushort)raw);
        }
    }
}
