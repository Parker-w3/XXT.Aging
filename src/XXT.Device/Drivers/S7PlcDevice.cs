using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Text;
using XXT.Domain;

namespace XXT.Device.Drivers
{
    /// <summary>
    /// 西门子 S7 PLC 驱动（S7comm over TCP / ISO-on-TCP，端口 102）：
    /// 通用命令 WRITE（db=1;byte=0;type=Real;value=60）与 READ（db=10;byte=0;len=4 → 消息 "HEX:..."）。
    /// 参数：{"rack":0,"slot":1,"timeoutMs":2000}；地址：IP:102。
    /// 注意：S7-1200/1500 需关闭 DB 块的"优化的块访问"；具体 DB 号/字节偏移由 PlcLink 映射 JSON 配置。
    /// 无实机协议时使用 SimS7Plc 仿真（同一套 WRITE/READ/SETBIT 命令）。
    /// </summary>
    public class S7PlcDevice : DeviceBase
    {
        private readonly string _host;
        private readonly int _port;
        private readonly int _rack;
        private readonly int _slot;
        private readonly int _timeoutMs;
        private S7Client _client;
        private long _reads;
        private long _writes;

        public S7PlcDevice(DeviceConfig config) : base(config)
        {
            var cfg = ParseObject(config.Parameters);
            _rack = GetInt(cfg, "rack", 0);
            _slot = GetInt(cfg, "slot", 1);
            _timeoutMs = GetInt(cfg, "timeoutMs", 2000);
            var addr = (config.Address ?? string.Empty).Trim();
            var parts = addr.Split(':');
            _host = parts[0];
            _port = 102;
            int p;
            if (parts.Length > 1 && int.TryParse(parts[1], out p)) _port = p;
        }

        protected override void OnOpen()
        {
            if (string.IsNullOrEmpty(_host)) throw new InvalidOperationException("S7 PLC 缺少地址（IP:102）");
            _client = new S7Client(_host, _port, _rack, _slot, _timeoutMs);
            string error;
            if (!_client.Connect(out error)) throw new InvalidOperationException(error ?? "S7 连接失败");
            SetMetric("连接", "已连接 " + _host + ":" + _port);
            SetMetric("机架/槽位", _rack + "/" + _slot);
        }

        protected override void OnClose()
        {
            if (_client != null)
            {
                try { _client.Close(); } catch { }
                _client = null;
            }
        }

        protected override void OnPoll(DateTime now)
        {
            SetMetric("读取", _reads.ToString(), "次");
            SetMetric("写入", _writes.ToString(), "次");
        }

        protected override bool OnExecute(string command, string args, out string message)
        {
            var cmd = (command ?? string.Empty).ToUpperInvariant();
            if (cmd != "WRITE" && cmd != "READ") return base.OnExecute(command, args, out message);
            if (_client == null) { message = "S7 PLC 未打开"; return false; }
            string error;
            if (!_client.Connected && !_client.Connect(out error)) { message = error ?? "S7 重连失败"; return false; }
            var kv = ParseArgs(args);
            int db, b;
            if (!kv.TryGetValue("db", out db) || !kv.TryGetValue("byte", out b)) { message = "参数需包含 db 与 byte"; return false; }
            if (cmd == "READ")
            {
                int len;
                if (!kv.TryGetValue("len", out len) || len <= 0 || len > 240) { message = "READ 需提供 len(1~240)"; return false; }
                byte[] data;
                if (!_client.ReadDb(db, b, len, out data, out error)) { message = error; return false; }
                _reads++;
                message = "HEX:" + ToHex(data);
                return true;
            }
            double value;
            var valueText = GetArgText(args, "value");
            if (!double.TryParse(valueText, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) { message = "WRITE 需提供 value"; return false; }
            var type = (GetArgText(args, "type") ?? "Real").Trim();
            byte[] bytes = EncodeValue(type, value);
            if (!_client.WriteDb(db, b, bytes, out error)) { message = error; return false; }
            _writes++;
            message = "已写入 DB" + db + "." + b + " = " + value.ToString(CultureInfo.InvariantCulture);
            return true;
        }

        internal static byte[] EncodeValue(string type, double value)
        {
            switch ((type ?? "Real").ToUpperInvariant())
            {
                case "INT":
                {
                    var v = (short)Math.Round(value);
                    return new[] { (byte)(v >> 8), (byte)(v & 0xFF) };
                }
                case "WORD":
                {
                    var v = (ushort)Math.Round(value);
                    return new[] { (byte)(v >> 8), (byte)(v & 0xFF) };
                }
                case "DINT":
                {
                    var v = (int)Math.Round(value);
                    return new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)(v & 0xFF) };
                }
                case "BOOL":
                    return new[] { (byte)(value != 0 ? 1 : 0) };
                default:
                {
                    var bytes = BitConverter.GetBytes((float)value);
                    if (BitConverter.IsLittleEndian) Array.Reverse(bytes);
                    return bytes;
                }
            }
        }

        internal static double DecodeValue(string type, byte[] data)
        {
            if (data == null || data.Length == 0) return 0;
            switch ((type ?? "Real").ToUpperInvariant())
            {
                case "INT":
                    return data.Length >= 2 ? (short)((data[0] << 8) | data[1]) : 0;
                case "WORD":
                    return data.Length >= 2 ? (ushort)((data[0] << 8) | data[1]) : 0;
                case "DINT":
                    return data.Length >= 4 ? (int)((data[0] << 24) | (data[1] << 16) | (data[2] << 8) | data[3]) : 0;
                case "BOOL":
                    return data[0] != 0 ? 1 : 0;
                default:
                {
                    if (data.Length < 4) return 0;
                    var b = new byte[] { data[0], data[1], data[2], data[3] };
                    if (BitConverter.IsLittleEndian) Array.Reverse(b);
                    return BitConverter.ToSingle(b, 0);
                }
            }
        }

        internal static string ToHex(byte[] data)
        {
            if (data == null) return string.Empty;
            var sb = new StringBuilder(data.Length * 2);
            foreach (var b in data) sb.Append(b.ToString("X2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        internal static Dictionary<string, int> ParseArgsInts(string args)
        {
            var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in (args ?? string.Empty).Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=');
                if (kv.Length != 2) continue;
                int v;
                if (int.TryParse(kv[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) result[kv[0].Trim()] = v;
            }
            return result;
        }

        internal static string GetArgText(string args, string key)
        {
            foreach (var part in (args ?? string.Empty).Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=');
                if (kv.Length == 2 && string.Equals(kv[0].Trim(), key, StringComparison.OrdinalIgnoreCase)) return kv[1].Trim();
            }
            return null;
        }

        private static Dictionary<string, int> ParseArgs(string args)
        {
            return ParseArgsInts(args);
        }

        private static Newtonsoft.Json.Linq.JObject ParseObject(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return new Newtonsoft.Json.Linq.JObject();
            try { return Newtonsoft.Json.Linq.JObject.Parse(text); } catch { return new Newtonsoft.Json.Linq.JObject(); }
        }

        private static int GetInt(Newtonsoft.Json.Linq.JObject o, string key, int def)
        {
            if (o == null) return def;
            var t = o[key];
            if (t == null || t.Type == Newtonsoft.Json.Linq.JTokenType.Null) return def;
            int v;
            return int.TryParse(t.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : def;
        }
    }

    /// <summary>S7 PLC 仿真：内存 DB 区，支持 WRITE/READ/SETBIT，便于无 PLC 时验证限值下发与报警显示。</summary>
    public class SimS7Plc : DeviceBase
    {
        private readonly Dictionary<int, byte[]> _db = new Dictionary<int, byte[]>();
        private readonly object _sync = new object();
        private long _reads;
        private long _writes;

        public SimS7Plc(DeviceConfig config) : base(config) { }

        protected override void OnOpen()
        {
            SetMetric("连接", "仿真 S7 PLC");
            SetMetric("读取", "0", "次");
            SetMetric("写入", "0", "次");
        }

        protected override void OnClose() { }

        protected override void OnPoll(DateTime now)
        {
            SetMetric("读取", _reads.ToString(), "次");
            SetMetric("写入", _writes.ToString(), "次");
        }

        protected override bool OnExecute(string command, string args, out string message)
        {
            var cmd = (command ?? string.Empty).ToUpperInvariant();
            lock (_sync)
            {
                if (cmd == "WRITE" || cmd == "SETBIT")
                {
                    var kv = ParseKv(args);
                    double dbD, byteD;
                    if (!kv.TryGetValue("db", out dbD) || !kv.TryGetValue("byte", out byteD)) { message = "参数需包含 db 与 byte"; return false; }
                    int db = (int)dbD, offset = (int)byteD;
                    if (cmd == "SETBIT")
                    {
                        double bitD, valD;
                        if (!kv.TryGetValue("bit", out bitD) || !kv.TryGetValue("value", out valD)) { message = "SETBIT 需要 bit 与 value"; return false; }
                        var buf = GetBuf(db, offset + 1);
                        var mask = (byte)(1 << (int)bitD);
                        if (valD != 0) buf[offset] |= mask; else buf[offset] &= (byte)~mask;
                        _writes++;
                        message = "仿真 PLC 报警位已更新 DB" + db + "." + offset + ".bit" + (int)bitD + "=" + (valD != 0 ? "1" : "0");
                        return true;
                    }
                    double value;
                    if (!kv.TryGetValue("value", out value)) { message = "WRITE 需提供 value"; return false; }
                    var type = S7PlcDevice.GetArgText(args, "type") ?? "Real";
                    var bytes = S7PlcDevice.EncodeValue(type, value);
                    var mem = GetBuf(db, offset + bytes.Length);
                    Buffer.BlockCopy(bytes, 0, mem, offset, bytes.Length);
                    _writes++;
                    message = "仿真 PLC 已写入 DB" + db + "." + offset + " = " + value.ToString(CultureInfo.InvariantCulture);
                    return true;
                }
                if (cmd == "READ")
                {
                    var kv = ParseKv(args);
                    double dbD, byteD, lenD;
                    if (!kv.TryGetValue("db", out dbD) || !kv.TryGetValue("byte", out byteD) || !kv.TryGetValue("len", out lenD)) { message = "READ 需要 db/byte/len"; return false; }
                    var db = (int)dbD; var offset = (int)byteD; var len = Math.Max(1, (int)lenD);
                    var mem = GetBuf(db, offset + len);
                    var data = new byte[len];
                    Buffer.BlockCopy(mem, offset, data, 0, len);
                    _reads++;
                    message = "HEX:" + S7PlcDevice.ToHex(data);
                    return true;
                }
                if (cmd == "RESETALARM")
                {
                    _db.Remove(10);
                    message = "仿真 PLC 报警字已清零";
                    return true;
                }
            }
            return base.OnExecute(command, args, out message);
        }

        private byte[] GetBuf(int db, int size)
        {
            byte[] buf;
            if (!_db.TryGetValue(db, out buf)) { buf = new byte[Math.Max(64, size)]; _db[db] = buf; }
            else if (buf.Length < size) { var nb = new byte[size]; Buffer.BlockCopy(buf, 0, nb, 0, buf.Length); _db[db] = nb; buf = nb; }
            return buf;
        }

        private static Dictionary<string, double> ParseKv(string args)
        {
            var d = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in (args ?? string.Empty).Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=');
                if (kv.Length != 2) continue;
                double v;
                if (double.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) d[kv[0].Trim()] = v;
            }
            return d;
        }
    }

    /// <summary>极简西门子 S7comm 客户端（ISO-on-TCP，读/写 DB 连续字节）。</summary>
    internal sealed class S7Client : IDisposable
    {
        private readonly string _host;
        private readonly int _port;
        private readonly int _rack;
        private readonly int _slot;
        private readonly int _timeoutMs;
        private TcpClient _tcp;
        private NetworkStream _stream;
        private ushort _pduRef;
        private readonly object _sync = new object();

        public S7Client(string host, int port, int rack, int slot, int timeoutMs)
        {
            _host = host;
            _port = port <= 0 ? 102 : port;
            _rack = rack;
            _slot = slot;
            _timeoutMs = timeoutMs <= 0 ? 2000 : timeoutMs;
        }

        public bool Connected
        {
            get { return _tcp != null && _tcp.Connected && _stream != null; }
        }

        public bool Connect(out string error)
        {
            error = null;
            lock (_sync)
            {
                Close();
                try
                {
                    _tcp = new TcpClient();
                    var ar = _tcp.BeginConnect(_host, _port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(_timeoutMs, false)) { error = "S7 连接超时 " + _host + ":" + _port; Close(); return false; }
                    _tcp.EndConnect(ar);
                    _tcp.NoDelay = true;
                    _tcp.ReceiveTimeout = _timeoutMs;
                    _tcp.SendTimeout = _timeoutMs;
                    _stream = _tcp.GetStream();
                    _stream.ReadTimeout = _timeoutMs;
                    _stream.WriteTimeout = _timeoutMs;
                    var cr = new byte[]
                    {
                        0x03, 0x00, 0x00, 0x16,
                        0x11, 0xE0, 0x00, 0x00, 0x00, 0x01, 0x00,
                        0xC0, 0x01, 0x0A,
                        0xC1, 0x02, 0x01, 0x00,
                        0xC2, 0x02, 0x01, (byte)((_rack << 5) | (_slot & 0x1F))
                    };
                    SendTpkt(cr);
                    var cc = ReceiveTpkt();
                    if (cc.Length < 2 || cc[1] != 0xD0) { error = "S7 COTP 连接确认无效"; Close(); return false; }
                    var setup = new byte[]
                    {
                        0x03, 0x00, 0x00, 0x19,
                        0x02, 0xF0, 0x80,
                        0x32, 0x01, 0x00, 0x00, 0x00, 0x01, 0x00, 0x08, 0x00, 0x00,
                        0xF0, 0x00, 0x00, 0x01, 0x00, 0x01, 0x01, 0xE0
                    };
                    SendTpkt(setup);
                    var sr = ReceiveTpkt();
                    if (sr.Length < 3 + 10 + 8 || sr[3] != 0x32 || sr[3 + 1] != 0x03) { error = "S7 通信建立失败"; Close(); return false; }
                    return true;
                }
                catch (Exception ex)
                {
                    error = "S7 连接异常: " + ex.Message;
                    Close();
                    return false;
                }
            }
        }

        public void Close()
        {
            try { if (_stream != null) _stream.Dispose(); } catch { }
            try { if (_tcp != null) _tcp.Close(); } catch { }
            _stream = null;
            _tcp = null;
        }

        public bool ReadDb(int db, int startByte, int length, out byte[] data, out string error)
        {
            data = null;
            lock (_sync)
            {
                error = null;
                try
                {
                    var addr = startByte * 8;
                    var param = new byte[]
                    {
                        0x04, 0x01,
                        0x12, 0x0A, 0x10, 0x02,
                        (byte)(length >> 8), (byte)(length & 0xFF),
                        (byte)(db >> 8), (byte)(db & 0xFF),
                        0x84, (byte)((addr >> 16) & 0xFF), (byte)((addr >> 8) & 0xFF), (byte)(addr & 0xFF)
                    };
                    var resp = Job(param, null, out error);
                    if (resp == null) return false;
                    if (resp.Length < 3 + 10 + 2 + 4) { error = "S7 读响应过短"; return false; }
                    var s7 = 3;
                    var paramLen = (resp[s7 + 6] << 8) | resp[s7 + 7];
                    var dataOff = s7 + 10 + paramLen;
                    if (resp.Length < dataOff + 4) { error = "S7 读响应无数据"; return false; }
                    if (resp[dataOff] != 0xFF) { error = "S7 读失败，返回码 0x" + resp[dataOff].ToString("X2"); return false; }
                    var transport = resp[dataOff + 1];
                    var lenField = (resp[dataOff + 2] << 8) | resp[dataOff + 3];
                    var byteCount = (transport == 0x04 || transport == 0x05 || transport == 0x07) ? lenField / 8 : lenField;
                    if (resp.Length < dataOff + 4 + byteCount) { error = "S7 读数据长度不符"; return false; }
                    data = new byte[byteCount];
                    Buffer.BlockCopy(resp, dataOff + 4, data, 0, byteCount);
                    return true;
                }
                catch (Exception ex)
                {
                    error = "S7 读异常: " + ex.Message;
                    Close();
                    return false;
                }
            }
        }

        public bool WriteDb(int db, int startByte, byte[] data, out string error)
        {
            lock (_sync)
            {
                error = null;
                if (data == null || data.Length == 0) { error = "写入数据为空"; return false; }
                try
                {
                    var addr = startByte * 8;
                    var param = new byte[]
                    {
                        0x05, 0x01,
                        0x12, 0x0A, 0x10, 0x02,
                        (byte)(data.Length >> 8), (byte)(data.Length & 0xFF),
                        (byte)(db >> 8), (byte)(db & 0xFF),
                        0x84, (byte)((addr >> 16) & 0xFF), (byte)((addr >> 8) & 0xFF), (byte)(addr & 0xFF)
                    };
                    var bits = data.Length * 8;
                    var pad = data.Length % 2;
                    var dataItem = new byte[4 + data.Length + pad];
                    dataItem[0] = 0x00;
                    dataItem[1] = 0x04;
                    dataItem[2] = (byte)(bits >> 8);
                    dataItem[3] = (byte)(bits & 0xFF);
                    Buffer.BlockCopy(data, 0, dataItem, 4, data.Length);
                    var resp = Job(param, dataItem, out error);
                    if (resp == null) return false;
                    var s7 = 3;
                    var paramLen = (resp[s7 + 6] << 8) | resp[s7 + 7];
                    var dataOff = s7 + 10 + paramLen;
                    if (resp.Length <= dataOff || resp[dataOff] != 0xFF) { error = "S7 写失败，返回码 " + (resp.Length > dataOff ? "0x" + resp[dataOff].ToString("X2") : "空"); return false; }
                    return true;
                }
                catch (Exception ex)
                {
                    error = "S7 写异常: " + ex.Message;
                    Close();
                    return false;
                }
            }
        }

        private byte[] Job(byte[] param, byte[] data, out string error)
        {
            error = null;
            var pdu = ++_pduRef;
            var dataLen = data == null ? 0 : data.Length;
            var payload = new byte[3 + 10 + param.Length + dataLen];
            payload[0] = 0x02; payload[1] = 0xF0; payload[2] = 0x80;
            var s7 = 3;
            payload[s7] = 0x32;
            payload[s7 + 1] = 0x01;
            payload[s7 + 2] = 0x00; payload[s7 + 3] = 0x00;
            payload[s7 + 4] = (byte)(pdu >> 8); payload[s7 + 5] = (byte)(pdu & 0xFF);
            payload[s7 + 6] = (byte)(param.Length >> 8); payload[s7 + 7] = (byte)(param.Length & 0xFF);
            payload[s7 + 8] = (byte)(dataLen >> 8); payload[s7 + 9] = (byte)(dataLen & 0xFF);
            Buffer.BlockCopy(param, 0, payload, s7 + 10, param.Length);
            if (dataLen > 0) Buffer.BlockCopy(data, 0, payload, s7 + 10 + param.Length, dataLen);
            SendTpkt(payload);
            var resp = ReceiveTpkt();
            if (resp.Length < 3 + 10 || resp[3] != 0x32) { error = "S7 响应格式错误"; return null; }
            if (resp[3 + 1] != 0x03) { error = "S7 响应类型错误"; return null; }
            return resp;
        }

        private void SendTpkt(byte[] payload)
        {
            var len = payload.Length;
            var frame = new byte[4 + len];
            frame[0] = 0x03;
            frame[1] = 0x00;
            frame[2] = (byte)(len >> 8);
            frame[3] = (byte)(len & 0xFF);
            Buffer.BlockCopy(payload, 0, frame, 4, len);
            _stream.Write(frame, 0, frame.Length);
        }

        private byte[] ReceiveTpkt()
        {
            var header = ReadExact(4);
            if (header[0] != 0x03) throw new IOException("TPKT 头无效");
            var len = (header[2] << 8) | header[3];
            if (len < 4) throw new IOException("TPKT 长度无效");
            return ReadExact(len - 4);
        }

        private byte[] ReadExact(int count)
        {
            var buf = new byte[count];
            var off = 0;
            while (off < count)
            {
                var n = _stream.Read(buf, off, count - off);
                if (n <= 0) throw new IOException("连接已关闭");
                off += n;
            }
            return buf;
        }

        public void Dispose()
        {
            Close();
        }
    }
}
