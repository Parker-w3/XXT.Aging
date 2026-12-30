using System;
using System.IO;
using System.Net.Sockets;

namespace XXT.Device.Drivers
{
    /// <summary>
    /// 轻量 Modbus TCP 主站（FC03 读保持寄存器 / FC05 写线圈 / FC06 写单寄存器），
    /// 供采集模块、继电器矩阵等参数化驱动复用；不带业务映射。
    /// </summary>
    internal sealed class ModbusTcpMaster : IDisposable
    {
        private readonly string _host;
        private readonly int _port;
        private readonly int _timeoutMs;
        private TcpClient _client;
        private NetworkStream _stream;
        private ushort _txId;
        private readonly object _sync = new object();

        public ModbusTcpMaster(string host, int port, int timeoutMs)
        {
            _host = host;
            _port = port;
            _timeoutMs = timeoutMs <= 0 ? 1000 : timeoutMs;
        }

        private bool EnsureOpen(out string error)
        {
            error = null;
            if (_client != null && _client.Connected && _stream != null) return true;
            Close();
            try
            {
                _client = new TcpClient();
                var ar = _client.BeginConnect(_host, _port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(_timeoutMs, false))
                {
                    error = "连接超时 " + _host + ":" + _port;
                    Close();
                    return false;
                }
                _client.EndConnect(ar);
                _client.NoDelay = true;
                _client.ReceiveTimeout = _timeoutMs;
                _client.SendTimeout = _timeoutMs;
                _stream = _client.GetStream();
                _stream.ReadTimeout = _timeoutMs;
                _stream.WriteTimeout = _timeoutMs;
                return true;
            }
            catch (Exception ex)
            {
                error = "连接失败 " + _host + ":" + _port + " - " + ex.Message;
                Close();
                return false;
            }
        }

        public void Close()
        {
            try { if (_stream != null) _stream.Dispose(); } catch { }
            try { if (_client != null) _client.Close(); } catch { }
            _stream = null;
            _client = null;
        }

        public bool ReadHoldingRegisters(byte unitId, ushort start, ushort count, out ushort[] values, out string error)
        {
            values = null;
            lock (_sync)
            {
                if (!EnsureOpen(out error)) return false;
                try
                {
                    var req = new byte[12];
                    var id = ++_txId;
                    req[0] = (byte)(id >> 8); req[1] = (byte)(id & 0xFF);
                    req[2] = 0; req[3] = 0;
                    req[4] = 0; req[5] = 6;
                    req[6] = unitId;
                    req[7] = 0x03;
                    req[8] = (byte)(start >> 8); req[9] = (byte)(start & 0xFF);
                    req[10] = (byte)(count >> 8); req[11] = (byte)(count & 0xFF);
                    _stream.Write(req, 0, req.Length);
                    var header = ReadExact(6);
                    var len = (header[4] << 8) | header[5];
                    var body = ReadExact(len);
                    if (body.Length < 3 || body[1] != 0x03)
                    {
                        error = "Modbus 异常响应";
                        return false;
                    }
                    var bc = body[2];
                    if (bc < count * 2) { error = "Modbus 返回长度不足"; return false; }
                    values = new ushort[count];
                    for (var i = 0; i < count; i++) values[i] = (ushort)((body[3 + i * 2] << 8) | body[4 + i * 2]);
                    error = null;
                    return true;
                }
                catch (Exception ex)
                {
                    error = "Modbus 读取失败: " + ex.Message;
                    Close();
                    return false;
                }
            }
        }

        public bool WriteSingleRegister(byte unitId, ushort addr, ushort value, out string error)
        {
            return WritePdu(unitId, new byte[] { 0x06, (byte)(addr >> 8), (byte)(addr & 0xFF), (byte)(value >> 8), (byte)(value & 0xFF) }, out error);
        }

        public bool WriteSingleCoil(byte unitId, ushort addr, bool on, out string error)
        {
            return WritePdu(unitId, new byte[] { 0x05, (byte)(addr >> 8), (byte)(addr & 0xFF), (byte)(on ? 0xFF : 0x00), 0x00 }, out error);
        }

        private bool WritePdu(byte unitId, byte[] pdu, out string error)
        {
            lock (_sync)
            {
                if (!EnsureOpen(out error)) return false;
                try
                {
                    var req = new byte[7 + pdu.Length];
                    var id = ++_txId;
                    req[0] = (byte)(id >> 8); req[1] = (byte)(id & 0xFF);
                    req[2] = 0; req[3] = 0;
                    var len = 1 + pdu.Length;
                    req[4] = (byte)(len >> 8); req[5] = (byte)(len & 0xFF);
                    req[6] = unitId;
                    Buffer.BlockCopy(pdu, 0, req, 7, pdu.Length);
                    _stream.Write(req, 0, req.Length);
                    var header = ReadExact(6);
                    var rlen = (header[4] << 8) | header[5];
                    var body = ReadExact(rlen);
                    if (body.Length < 2 || (body[1] & 0x80) != 0)
                    {
                        error = "Modbus 写响应异常";
                        return false;
                    }
                    error = null;
                    return true;
                }
                catch (Exception ex)
                {
                    error = "Modbus 写入失败: " + ex.Message;
                    Close();
                    return false;
                }
            }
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
