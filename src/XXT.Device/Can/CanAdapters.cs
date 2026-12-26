using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Runtime.InteropServices;
using System.Text;

namespace XXT.Device.Can
{
    /// <summary>ZLG 传统 DLL：ControlCAN.dll（USBCAN-I / USBCAN-II / USBCAN-II+ / USBCAN-E-U 等）。</summary>
    public sealed class ZlgControlCanAdapter : ICanAdapter
    {
        private const string Dll = "ControlCAN.dll";
        private uint _devType = 4;
        private uint _devIndex;
        private uint _canIndex;
        private int _baud = 500000;
        private bool _opened;

        [StructLayout(LayoutKind.Sequential)]
        private struct VciInitConfig
        {
            public uint AccCode;
            public uint AccMask;
            public uint Reserved;
            public byte Filter;
            public byte Timing0;
            public byte Timing1;
            public byte Mode;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VciCanObj
        {
            public uint ID;
            public uint TimeStamp;
            public byte TimeFlag;
            public byte SendType;
            public byte RemoteFlag;
            public byte ExternFlag;
            public byte DataLen;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
            public byte[] Data;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
            public byte[] Reserved;
        }

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint VCI_OpenDevice(uint devType, uint devIndex, uint reserved);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint VCI_CloseDevice(uint devType, uint devIndex);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint VCI_InitCAN(uint devType, uint devIndex, uint canIndex, ref VciInitConfig config);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint VCI_StartCAN(uint devType, uint devIndex, uint canIndex);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint VCI_Transmit(uint devType, uint devIndex, uint canIndex, VciCanObj[] send, uint length);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint VCI_Receive(uint devType, uint devIndex, uint canIndex, [Out] VciCanObj[] receive, uint length, int waitTime);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint VCI_ClearBuffer(uint devType, uint devIndex, uint canIndex);

        public ZlgControlCanAdapter(uint deviceType, uint deviceIndex, uint canIndex, int baud)
        {
            _devType = deviceType;
            _devIndex = deviceIndex;
            _canIndex = canIndex;
            _baud = baud;
        }

        public string Name { get { return "ZLG ControlCAN.dll（" + _baud + " bps）"; } }

        public bool Open(out string error)
        {
            error = null;
            try
            {
                if (VCI_OpenDevice(_devType, _devIndex, 0) != 1)
                {
                    error = "打开 ZLG USBCAN 失败：请检查设备类型(deviceType)、设备索引、驱动与控制 CAN 卡是否被其它程序占用。";
                    return false;
                }
                byte t0, t1;
                TimingOf(_baud, out t0, out t1);
                var cfg = new VciInitConfig { AccCode = 0, AccMask = 0xFFFFFFFF, Reserved = 0, Filter = 0, Timing0 = t0, Timing1 = t1, Mode = 0 };
                if (VCI_InitCAN(_devType, _devIndex, _canIndex, ref cfg) != 1)
                {
                    error = "初始化 ZLG CAN 通道失败（CANIndex=" + _canIndex + "）";
                    VCI_CloseDevice(_devType, _devIndex);
                    return false;
                }
                if (VCI_StartCAN(_devType, _devIndex, _canIndex) != 1)
                {
                    error = "启动 ZLG CAN 通道失败";
                    VCI_CloseDevice(_devType, _devIndex);
                    return false;
                }
                VCI_ClearBuffer(_devType, _devIndex, _canIndex);
                _opened = true;
                return true;
            }
            catch (DllNotFoundException)
            {
                error = "未找到 ControlCAN.dll：请安装 ZLG USBCAN 驱动（或把对应位数的 ControlCAN.dll 放到程序目录）。";
                return false;
            }
            catch (Exception ex)
            {
                error = "打开 ZLG USBCAN 异常：" + ex.Message;
                return false;
            }
        }

        public void Close()
        {
            if (!_opened) return;
            try { VCI_CloseDevice(_devType, _devIndex); } catch { }
            _opened = false;
        }

        public bool Send(CanFrame frame, out string error)
        {
            error = null;
            if (!_opened) { error = "CAN 适配器未打开"; return false; }
            var obj = new VciCanObj
            {
                ID = frame.Id,
                TimeStamp = 0,
                TimeFlag = 0,
                SendType = 0,
                RemoteFlag = (byte)(frame.Remote ? 1 : 0),
                ExternFlag = (byte)(frame.Extended ? 1 : 0),
                DataLen = (byte)Math.Max(0, Math.Min(8, frame.Length)),
                Data = new byte[8],
                Reserved = new byte[3]
            };
            if (frame.Data != null) Array.Copy(frame.Data, obj.Data, Math.Min(8, Math.Min(frame.Data.Length, obj.Data.Length)));
            var ret = VCI_Transmit(_devType, _devIndex, _canIndex, new[] { obj }, 1);
            if (ret != 1) { error = "ZLG CAN 发送失败（返回 " + ret + "）"; return false; }
            return true;
        }

        public IList<CanFrame> Receive(int maxFrames)
        {
            var list = new List<CanFrame>();
            if (!_opened) return list;
            var bufs = new VciCanObj[1];
            var limit = Math.Max(1, Math.Min(64, maxFrames));
            for (var i = 0; i < limit; i++)
            {
                var n = VCI_Receive(_devType, _devIndex, _canIndex, bufs, 1, 0);
                if (n == 0 || n == uint.MaxValue) break;
                var o = bufs[0];
                var frame = new CanFrame { Id = o.ID, Extended = o.ExternFlag != 0, Remote = o.RemoteFlag != 0, Length = Math.Min(8, (int)o.DataLen) };
                if (o.Data != null) Array.Copy(o.Data, frame.Data, Math.Min(8, o.Data.Length));
                list.Add(frame);
            }
            return list;
        }

        private static void TimingOf(int baud, out byte t0, out byte t1)
        {
            switch (baud)
            {
                case 1000000: t0 = 0x00; t1 = 0x14; break;
                case 800000: t0 = 0x00; t1 = 0x16; break;
                case 500000: t0 = 0x00; t1 = 0x1C; break;
                case 250000: t0 = 0x01; t1 = 0x1C; break;
                case 125000: t0 = 0x03; t1 = 0x1C; break;
                case 100000: t0 = 0x04; t1 = 0x1C; break;
                case 50000: t0 = 0x09; t1 = 0x1C; break;
                case 20000: t0 = 0x18; t1 = 0x1C; break;
                case 10000: t0 = 0x31; t1 = 0x1C; break;
                default: t0 = 0x00; t1 = 0x1C; break;
            }
        }

        public void Dispose() { Close(); }
    }

    /// <summary>
    /// ZLG 新一代 CAN 卡 DLL：zlgcan.dll（USBCANFD-100U/200U/400U/MINI、PCIECANFD 等，CAN/CANFD）。
    /// 运行库随程序发布：zlgcan.dll 与 kerneldlls 文件夹均位于程序根目录（与 XXT.Aging.exe 同级）。
    /// 初始化流程与 ZLG 官方 C# 示例一致：OpenDevice → SetValue 设波特率(canfd_abit/dbit) → InitCAN → StartCAN。
    /// </summary>
    public sealed class ZlgCanFdAdapter : ICanAdapter
    {
        private const string Dll = "zlgcan.dll";
        private const uint TypeCan = 0;
        private const uint TypeCanFd = 1;
        private const uint CanEffFlag = 0x80000000u;
        private const uint CanRtrFlag = 0x40000000u;
        private const uint CanIdMask = 0x1FFFFFFFu;

        private readonly uint _devType;
        private readonly uint _devIndex;
        private readonly uint _canIndex;
        private readonly int _baud;
        private readonly int _dataBaud;
        private readonly bool _canFd;
        private IntPtr _deviceHandle = IntPtr.Zero;
        private IntPtr _channelHandle = IntPtr.Zero;
        private bool _opened;

        // ---- 与 zlgcan.h 对齐的原生结构 ----

        [StructLayout(LayoutKind.Sequential)]
        private struct CanFrameNative
        {
            public uint can_id;
            public byte can_dlc;
            public byte pad;
            public byte res0;
            public byte res1;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
            public byte[] data;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CanFdFrameNative
        {
            public uint can_id;
            public byte len;
            public byte flags;
            public byte res0;
            public byte res1;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)]
            public byte[] data;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ZcanTransmitData
        {
            public CanFrameNative frame;
            public uint transmit_type;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ZcanReceiveData
        {
            public CanFrameNative frame;
            public ulong timestamp;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ZcanTransmitFdData
        {
            public CanFdFrameNative frame;
            public uint transmit_type;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ZcanReceiveFdData
        {
            public CanFdFrameNative frame;
            public ulong timestamp;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ZcanInitCan
        {
            public uint acc_code;
            public uint acc_mask;
            public uint reserved;
            public byte filter;
            public byte timing0;
            public byte timing1;
            public byte mode;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ZcanInitCanFd
        {
            public uint acc_code;
            public uint acc_mask;
            public uint abit_timing;
            public uint dbit_timing;
            public uint brp;
            public byte filter;
            public byte mode;
            public ushort pad;
            public uint reserved;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct ZcanChannelInitConfig
        {
            [FieldOffset(0)]
            public uint can_type;
            [FieldOffset(4)]
            public ZcanInitCan can;
            [FieldOffset(4)]
            public ZcanInitCanFd canfd;
        }

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern IntPtr ZCAN_OpenDevice(uint deviceType, uint deviceIndex, uint reserved);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint ZCAN_CloseDevice(IntPtr deviceHandle);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        private static extern uint ZCAN_SetValue(IntPtr deviceHandle, [MarshalAs(UnmanagedType.LPStr)] string path, [MarshalAs(UnmanagedType.LPStr)] string value);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern IntPtr ZCAN_InitCAN(IntPtr deviceHandle, uint canIndex, ref ZcanChannelInitConfig config);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint ZCAN_StartCAN(IntPtr channelHandle);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint ZCAN_GetReceiveNum(IntPtr channelHandle, byte type);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint ZCAN_Transmit(IntPtr channelHandle, [In] ZcanTransmitData[] transmit, uint length);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint ZCAN_Receive(IntPtr channelHandle, [Out] ZcanReceiveData[] receive, uint length, int waitTime);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint ZCAN_TransmitFD(IntPtr channelHandle, [In] ZcanTransmitFdData[] transmit, uint length);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint ZCAN_ReceiveFD(IntPtr channelHandle, [Out] ZcanReceiveFdData[] receive, uint length, int waitTime);

        public ZlgCanFdAdapter(uint deviceType, uint deviceIndex, uint canIndex, int baud, int dataBaud, bool canFd)
        {
            _devType = deviceType;
            _devIndex = deviceIndex;
            _canIndex = canIndex;
            _baud = baud;
            _dataBaud = dataBaud;
            _canFd = canFd;
        }

        public string Name
        {
            get
            {
                return "ZLG zlgcan.dll（" + (_canFd ? "CANFD " + _baud + "/" + (_dataBaud > 0 ? _dataBaud : _baud) : "CAN " + _baud) + " bps）";
            }
        }

        public bool Open(out string error)
        {
            error = null;
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var dllPath = Path.Combine(baseDir, "zlgcan.dll");
            var kernelDir = Path.Combine(baseDir, "kerneldlls");
            if (!File.Exists(dllPath))
            {
                error = "未找到 zlgcan.dll：请确认 zlgcan.dll 与 kerneldlls 文件夹位于程序目录（" + baseDir + "）。";
                return false;
            }
            if (!Directory.Exists(kernelDir))
            {
                error = "未找到 kerneldlls 文件夹：请确认 zlgcan.dll 与 kerneldlls 位于同一程序目录（" + baseDir + "）。";
                return false;
            }
            try
            {
                _deviceHandle = ZCAN_OpenDevice(_devType, _devIndex, 0);
                if (_deviceHandle == IntPtr.Zero)
                {
                    error = "打开 ZLG CAN 设备失败：请检查设备类型 deviceType（USBCANFD-100U=42、200U=41、MINI=43、PCIE=38/39/40）、设备索引 deviceIndex 与 USB 连接。";
                    return false;
                }
                var ch = _canIndex.ToString(CultureInfo.InvariantCulture);
                if (_canFd)
                {
                    // CANFD：标准 0=ISO CANFD，仲裁域/数据域波特率；需在 InitCAN 之前设置
                    ZCAN_SetValue(_deviceHandle, ch + "/canfd_standard", "0");
                    ZCAN_SetValue(_deviceHandle, ch + "/canfd_abit_baud_rate", _baud.ToString(CultureInfo.InvariantCulture));
                    ZCAN_SetValue(_deviceHandle, ch + "/canfd_dbit_baud_rate", (_dataBaud > 0 ? _dataBaud : _baud).ToString(CultureInfo.InvariantCulture));
                }
                else
                {
                    ZCAN_SetValue(_deviceHandle, ch + "/baud_rate", _baud.ToString(CultureInfo.InvariantCulture));
                }

                var cfg = new ZcanChannelInitConfig();
                cfg.can_type = _canFd ? TypeCanFd : TypeCan;
                if (_canFd)
                {
                    cfg.canfd.mode = 0;
                }
                else
                {
                    cfg.can.acc_code = 0;
                    cfg.can.acc_mask = 0xFFFFFFFFu;
                    cfg.can.filter = 0;
                    cfg.can.mode = 0;
                }
                _channelHandle = ZCAN_InitCAN(_deviceHandle, _canIndex, ref cfg);
                if (_channelHandle == IntPtr.Zero)
                {
                    error = "初始化 ZLG CAN 通道失败（CANIndex=" + _canIndex + "）：请检查 deviceType 是否与卡型匹配、通道号是否存在。";
                    ReleaseDevice();
                    return false;
                }
                var started = ZCAN_StartCAN(_channelHandle);
                if (started != 1)
                {
                    error = "启动 ZLG CAN 通道失败（返回 " + started + "）：请检查波特率是否被设备支持、总线是否正常。";
                    ReleaseDevice();
                    return false;
                }
                _opened = true;
                return true;
            }
            catch (DllNotFoundException)
            {
                error = "未能加载 zlgcan.dll（或 kerneldlls 内驱动缺失）：请确认程序为 32 位运行、zlgcan.dll 与 kerneldlls 位于程序目录，且已安装 ZLG 驱动。";
                ReleaseDevice();
                return false;
            }
            catch (BadImageFormatException)
            {
                error = "zlgcan.dll 位数与程序不匹配（当前提供的 zlgcan.dll 为 32 位，程序需以 32 位运行）。";
                ReleaseDevice();
                return false;
            }
            catch (Exception ex)
            {
                error = "打开 ZLG CAN 设备异常：" + ex.Message;
                ReleaseDevice();
                return false;
            }
        }

        public void Close()
        {
            ReleaseDevice();
        }

        private void ReleaseDevice()
        {
            _opened = false;
            _channelHandle = IntPtr.Zero;
            if (_deviceHandle != IntPtr.Zero)
            {
                try { ZCAN_CloseDevice(_deviceHandle); } catch { }
                _deviceHandle = IntPtr.Zero;
            }
        }

        public bool Send(CanFrame frame, out string error)
        {
            error = null;
            if (!_opened || _channelHandle == IntPtr.Zero) { error = "CAN 适配器未打开"; return false; }
            var canId = MakeCanId(frame);
            try
            {
                uint ret;
                if (_canFd)
                {
                    var data = new byte[64];
                    var len = Math.Max(0, Math.Min(64, frame.Length));
                    if (frame.Data != null) Array.Copy(frame.Data, data, Math.Min(len, Math.Min(64, frame.Data.Length)));
                    var tx = new ZcanTransmitFdData
                    {
                        frame = new CanFdFrameNative { can_id = canId, len = (byte)len, flags = 0, res0 = 0, res1 = 0, data = data },
                        transmit_type = 0
                    };
                    ret = ZCAN_TransmitFD(_channelHandle, new[] { tx }, 1);
                }
                else
                {
                    var data = new byte[8];
                    var len = Math.Max(0, Math.Min(8, frame.Length));
                    if (frame.Data != null && !frame.Remote) Array.Copy(frame.Data, data, Math.Min(len, Math.Min(8, frame.Data.Length)));
                    var tx = new ZcanTransmitData
                    {
                        frame = new CanFrameNative { can_id = canId, can_dlc = (byte)len, pad = 0, res0 = 0, res1 = 0, data = data },
                        transmit_type = 0
                    };
                    ret = ZCAN_Transmit(_channelHandle, new[] { tx }, 1);
                }
                if (ret != 1)
                {
                    error = "ZLG CAN 发送失败（返回 " + ret + "）：请检查总线连接、终端电阻与是否有其它节点应答。";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "ZLG CAN 发送异常：" + ex.Message;
                return false;
            }
        }

        public IList<CanFrame> Receive(int maxFrames)
        {
            var list = new List<CanFrame>();
            if (!_opened || _channelHandle == IntPtr.Zero) return list;
            var limit = Math.Max(1, Math.Min(64, maxFrames));
            try
            {
                if (_canFd)
                {
                    var num = ZCAN_GetReceiveNum(_channelHandle, (byte)TypeCanFd);
                    if (num == 0 || num == uint.MaxValue) return list;
                    var count = (int)Math.Min(limit, num);
                    var buf = new ZcanReceiveFdData[count];
                    var n = ZCAN_ReceiveFD(_channelHandle, buf, (uint)count, 0);
                    if (n == 0 || n == uint.MaxValue) return list;
                    for (var i = 0; i < buf.Length && i < (int)n; i++)
                    {
                        var f = buf[i].frame;
                        if (f.data == null) continue;
                        var len = Math.Min(64, (int)f.len);
                        var frame = new CanFrame
                        {
                            Id = f.can_id & CanIdMask,
                            Extended = (f.can_id & CanEffFlag) != 0,
                            Remote = (f.can_id & CanRtrFlag) != 0,
                            Length = len
                        };
                        Array.Copy(f.data, frame.Data, Math.Min(len, frame.Data.Length));
                        list.Add(frame);
                    }
                }
                else
                {
                    var num = ZCAN_GetReceiveNum(_channelHandle, (byte)TypeCan);
                    if (num == 0 || num == uint.MaxValue) return list;
                    var count = (int)Math.Min(limit, num);
                    var buf = new ZcanReceiveData[count];
                    var n = ZCAN_Receive(_channelHandle, buf, (uint)count, 0);
                    if (n == 0 || n == uint.MaxValue) return list;
                    for (var i = 0; i < buf.Length && i < (int)n; i++)
                    {
                        var f = buf[i].frame;
                        if (f.data == null) continue;
                        var len = Math.Min(8, (int)f.can_dlc);
                        var frame = new CanFrame
                        {
                            Id = f.can_id & CanIdMask,
                            Extended = (f.can_id & CanEffFlag) != 0,
                            Remote = (f.can_id & CanRtrFlag) != 0,
                            Length = len
                        };
                        Array.Copy(f.data, frame.Data, Math.Min(len, frame.Data.Length));
                        list.Add(frame);
                    }
                }
            }
            catch (Exception)
            {
                // 读空/设备瞬时异常时按无数据返回，下一轮询继续
            }
            return list;
        }

        private static uint MakeCanId(CanFrame frame)
        {
            var id = frame.Id & CanIdMask;
            if (frame.Extended) id |= CanEffFlag;
            if (frame.Remote) id |= CanRtrFlag;
            return id;
        }

        public void Dispose() { Close(); }
    }

    /// <summary>PEAK PCAN-Basic（PCAN-USB / PCAN-USB Pro / PCAN-PCI 等）。</summary>
    public sealed class PcanAdapter : ICanAdapter
    {
        private const string Dll = "PCANBasic.dll";
        private readonly ushort _channel;
        private readonly ushort _btr;
        private bool _opened;

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct TpcanMsg
        {
            public uint Id;
            public byte MsgType;
            public byte Len;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
            public byte[] Data;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct TpcanTimestamp
        {
            public uint Millis;
            public ushort MillisOverflow;
            public ushort Micros;
        }

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint CAN_Initialize(ushort channel, ushort btr0btr1, uint hwType, uint ioPort, ushort interrupt);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint CAN_Uninitialize(ushort channel);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint CAN_Write(ushort channel, ref TpcanMsg msg);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        private static extern uint CAN_Read(ushort channel, out TpcanMsg msg, out TpcanTimestamp timestamp);

        public PcanAdapter(ushort channel, int baud)
        {
            _channel = channel;
            _btr = BaudOf(baud);
        }

        public string Name { get { return "PCAN-Basic（通道 0x" + _channel.ToString("X") + "）"; } }

        public bool Open(out string error)
        {
            error = null;
            try
            {
                var ret = CAN_Initialize(_channel, _btr, 0, 0, 0);
                if (ret != 0)
                {
                    error = "打开 PCAN 失败（错误码 0x" + ret.ToString("X") + "）：请检查 PCAN-Basic 驱动、通道号与波特率。";
                    return false;
                }
                _opened = true;
                return true;
            }
            catch (DllNotFoundException)
            {
                error = "未找到 PCANBasic.dll：请安装 PEAK PCAN-Basic 驱动。";
                return false;
            }
            catch (Exception ex)
            {
                error = "打开 PCAN 异常：" + ex.Message;
                return false;
            }
        }

        public void Close()
        {
            if (!_opened) return;
            try { CAN_Uninitialize(_channel); } catch { }
            _opened = false;
        }

        public bool Send(CanFrame frame, out string error)
        {
            error = null;
            if (!_opened) { error = "CAN 适配器未打开"; return false; }
            var msg = new TpcanMsg
            {
                Id = frame.Id,
                MsgType = (byte)((frame.Extended ? 0x02 : 0x00) | (frame.Remote ? 0x01 : 0x00)),
                Len = (byte)Math.Max(0, Math.Min(8, frame.Length)),
                Data = new byte[8]
            };
            if (frame.Data != null) Array.Copy(frame.Data, msg.Data, Math.Min(8, frame.Data.Length));
            var ret = CAN_Write(_channel, ref msg);
            if (ret != 0) { error = "PCAN 发送失败（错误码 0x" + ret.ToString("X") + "）"; return false; }
            return true;
        }

        public IList<CanFrame> Receive(int maxFrames)
        {
            var list = new List<CanFrame>();
            if (!_opened) return list;
            var limit = Math.Max(1, Math.Min(64, maxFrames));
            for (var i = 0; i < limit; i++)
            {
                TpcanMsg msg;
                TpcanTimestamp ts;
                var ret = CAN_Read(_channel, out msg, out ts);
                if (ret != 0) break;
                var frame = new CanFrame { Id = msg.Id, Extended = (msg.MsgType & 0x02) != 0, Remote = (msg.MsgType & 0x01) != 0, Length = Math.Min(8, (int)msg.Len) };
                if (msg.Data != null) Array.Copy(msg.Data, frame.Data, Math.Min(8, msg.Data.Length));
                list.Add(frame);
            }
            return list;
        }

        private static ushort BaudOf(int baud)
        {
            switch (baud)
            {
                case 1000000: return 0x0014;
                case 800000: return 0x0016;
                case 500000: return 0x001C;
                case 250000: return 0x011C;
                case 125000: return 0x031C;
                case 100000: return 0x432F;
                case 50000: return 0x472F;
                case 20000: return 0x532F;
                case 10000: return 0x672F;
                default: return 0x001C;
            }
        }

        public void Dispose() { Close(); }
    }

    /// <summary>串口 SLCAN 适配器（CANable / candleLight / 各类 USB-CAN 串口适配器，通用 SLCAN 协议）。</summary>
    public sealed class SlcanCanAdapter : ICanAdapter
    {
        private readonly string _portName;
        private readonly int _serialBaud;
        private readonly int _baud;
        private SerialPort _port;
        private readonly StringBuilder _buffer = new StringBuilder();

        public SlcanCanAdapter(string portName, int serialBaud, int baud)
        {
            _portName = portName;
            _serialBaud = serialBaud;
            _baud = baud;
        }

        public string Name { get { return "SLCAN 串口（" + _portName + "，" + _baud + " bps）"; } }

        public bool Open(out string error)
        {
            error = null;
            try
            {
                _port = new SerialPort(_portName, _serialBaud <= 0 ? 115200 : _serialBaud, Parity.None, 8, StopBits.One);
                _port.ReadTimeout = 50;
                _port.WriteTimeout = 300;
                _port.NewLine = "\r";
                _port.Open();
                _port.DiscardInBuffer();
                _port.Write("C\r");
                System.Threading.Thread.Sleep(30);
                _port.Write("S" + SpeedCode(_baud) + "\r");
                System.Threading.Thread.Sleep(30);
                _port.Write("O\r");
                System.Threading.Thread.Sleep(50);
                _port.ReadExisting();
                return true;
            }
            catch (Exception ex)
            {
                error = "打开串口 SLCAN 失败（" + _portName + "）：" + ex.Message;
                TryClosePort();
                return false;
            }
        }

        public void Close()
        {
            try { if (_port != null && _port.IsOpen) _port.Write("C\r"); } catch { }
            TryClosePort();
        }

        private void TryClosePort()
        {
            try { if (_port != null) { if (_port.IsOpen) _port.Close(); _port.Dispose(); } } catch { }
            _port = null;
        }

        public bool Send(CanFrame frame, out string error)
        {
            error = null;
            if (_port == null || !_port.IsOpen) { error = "CAN 适配器未打开"; return false; }
            try
            {
                var len = Math.Max(0, Math.Min(8, frame.Length));
                var sb = new StringBuilder();
                if (frame.Extended)
                {
                    sb.Append(frame.Remote ? 'R' : 'T');
                    sb.Append(frame.Id.ToString("X8"));
                }
                else
                {
                    sb.Append(frame.Remote ? 'r' : 't');
                    sb.Append((frame.Id & 0x7FF).ToString("X3"));
                }
                sb.Append(len.ToString("X1"));
                if (!frame.Remote && frame.Data != null)
                {
                    for (var i = 0; i < len; i++) sb.Append(frame.Data[i].ToString("X2"));
                }
                sb.Append('\r');
                _port.Write(sb.ToString());
                return true;
            }
            catch (Exception ex)
            {
                error = "SLCAN 发送失败：" + ex.Message;
                return false;
            }
        }

        public IList<CanFrame> Receive(int maxFrames)
        {
            var list = new List<CanFrame>();
            if (_port == null || !_port.IsOpen) return list;
            try
            {
                var text = _port.ReadExisting();
                if (string.IsNullOrEmpty(text)) return list;
                _buffer.Append(text);
                var all = _buffer.ToString();
                var parts = all.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                // 保留最后一段（可能是半帧）
                var complete = all.EndsWith("\r") || all.EndsWith("\n");
                var count = complete ? parts.Length : Math.Max(0, parts.Length - 1);
                for (var i = 0; i < count && list.Count < maxFrames; i++)
                {
                    var f = Parse(parts[i]);
                    if (f != null) list.Add(f);
                }
                _buffer.Length = 0;
                if (!complete && parts.Length > 0)
                {
                    _buffer.Append(parts[parts.Length - 1]);
                }
            }
            catch { }
            return list;
        }

        private static CanFrame Parse(string line)
        {
            line = (line ?? string.Empty).Trim();
            if (line.Length < 5) return null;
            var head = line[0];
            if (head != 't' && head != 'T' && head != 'r' && head != 'R') return null;
            try
            {
                var extended = head == 'T' || head == 'R';
                var remote = head == 'r' || head == 'R';
                var idLen = extended ? 8 : 3;
                if (line.Length < 1 + idLen + 1) return null;
                var id = uint.Parse(line.Substring(1, idLen), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                var len = int.Parse(line.Substring(1 + idLen, 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                var frame = new CanFrame { Id = id, Extended = extended, Remote = remote, Length = Math.Min(8, len) };
                if (!remote)
                {
                    for (var i = 0; i < frame.Length; i++)
                    {
                        var pos = 1 + idLen + 1 + i * 2;
                        if (pos + 2 > line.Length) break;
                        frame.Data[i] = byte.Parse(line.Substring(pos, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    }
                }
                return frame;
            }
            catch { return null; }
        }

        private static string SpeedCode(int baud)
        {
            switch (baud)
            {
                case 10000: return "0";
                case 20000: return "1";
                case 50000: return "2";
                case 100000: return "3";
                case 125000: return "4";
                case 250000: return "5";
                case 500000: return "6";
                case 800000: return "7";
                case 1000000: return "8";
                default: return "6";
            }
        }

        public void Dispose() { Close(); }
    }
}
