using System;
using System.Collections.Generic;
using XXT.Domain;

namespace XXT.Device.Can
{
    /// <summary>CAN 总线报文帧（统一标准帧/扩展帧/远程帧）。</summary>
    public class CanFrame
    {
        public uint Id { get; set; }
        public bool Extended { get; set; }
        public bool Remote { get; set; }
        /// <summary>数据区（经典 CAN 最多 8 字节，CAN FD 最多 64 字节，有效长度见 Length）。</summary>
        public byte[] Data = new byte[64];
        public int Length { get; set; }
        public DateTime Time = DateTime.Now;
    }

    /// <summary>CAN 卡适配层接口：ZLG / PCAN / 串口 SLCAN 等不同品牌 CAN 卡统一接入。</summary>
    public interface ICanAdapter : IDisposable
    {
        string Name { get; }
        bool Open(out string error);
        void Close();
        bool Send(CanFrame frame, out string error);
        IList<CanFrame> Receive(int maxFrames);
    }

    /// <summary>CAN 报文信号解码（按位域小端 Intel 格式，可配置起始位/长度/有符号/比例/偏移）。</summary>
    public static class CanSignalCodec
    {
        public static ulong Extract(byte[] data, int startBit, int length)
        {
            if (data == null || length <= 0 || length > 64) return 0;
            ulong v = 0;
            for (var i = 0; i < length; i++)
            {
                var bit = startBit + i;
                var byteIndex = bit / 8;
                if (byteIndex >= data.Length) break;
                if ((data[byteIndex] & (1 << (bit % 8))) != 0) v |= 1UL << i;
            }
            return v;
        }

        public static double Decode(byte[] data, int startBit, int length, bool signed, double scale, double offset)
        {
            var raw = Extract(data, startBit, length);
            if (signed && length > 0 && length < 64 && (raw & (1UL << (length - 1))) != 0)
            {
                raw |= ~((1UL << length) - 1);
            }
            var val = signed ? (long)raw : (double)raw;
            return val * scale + offset;
        }

        public static string ToHex(byte[] data, int length)
        {
            if (data == null) return string.Empty;
            var n = Math.Min(length, data.Length);
            var chars = new char[n * 2];
            const string hex = "0123456789ABCDEF";
            for (var i = 0; i < n; i++)
            {
                chars[i * 2] = hex[data[i] >> 4];
                chars[i * 2 + 1] = hex[data[i] & 0x0F];
            }
            return new string(chars);
        }
    }

    /// <summary>CAN 回读信号生成器：无 CAN 设备或仿真模式下生成产品回读数据（电压/电流/温度/SOC/状态/故障码）。</summary>
    public static class CanSimulation
    {
        /// <summary>仿真信号定义（名称与单位，不含数值），用于 CSV 采集列.</summary>
        public static IList<CanSignalValue> CreateSchema()
        {
            return new List<CanSignalValue>
            {
                new CanSignalValue { Name = "电池电压", Unit = "V" },
                new CanSignalValue { Name = "工作电流", Unit = "A" },
                new CanSignalValue { Name = "产品温度", Unit = "℃" },
                new CanSignalValue { Name = "SOC", Unit = "%" },
                new CanSignalValue { Name = "工作状态", Unit = string.Empty },
                new CanSignalValue { Name = "故障码", Unit = string.Empty }
            };
        }

        public static IList<CanSignalValue> CreateSignals(string channelName, int channelIndex, double productTemp)
        {
            var now = DateTime.Now;
            var t = (now - DateTime.Today).TotalSeconds;
            var phase = (t % 60) / 60.0 * Math.PI * 2;
            var v = 51.2 + 0.18 * Math.Sin(phase + channelIndex * 0.7) + channelIndex * 0.02;
            var i = 10.4 + 0.45 * Math.Cos(phase + channelIndex * 0.5);
            var temp = (productTemp > 0 ? productTemp : 25) + 0.6 * Math.Sin(phase * 2 + channelIndex * 0.3);
            var soc = 86 - (channelIndex % 6);
            var frameId = "0x" + (0x180 + channelIndex).ToString("X3");
            return new List<CanSignalValue>
            {
                Make("电池电压", v, "V", "0.00", frameId, now, U16((int)Math.Round(v / 0.01))),
                Make("工作电流", i, "A", "0.00", frameId, now, U16((int)Math.Round(i / 0.01))),
                Make("产品温度", temp, "℃", "0.0", frameId, now, HexByte((int)Math.Round(temp + 40))),
                Make("SOC", soc, "%", "0", frameId, now, HexByte((int)Math.Round(soc / 0.5))),
                new CanSignalValue { Name = "工作状态", Value = 1, ValueText = "放电中", Unit = string.Empty, FrameId = frameId, Raw = "01", UpdatedAt = now },
                new CanSignalValue { Name = "故障码", Value = 0, ValueText = "0x0000", Unit = string.Empty, FrameId = "0x" + (0x190 + channelIndex).ToString("X3"), Raw = "00 00", UpdatedAt = now }
            };
        }

        private static CanSignalValue Make(string name, double value, string unit, string fmt, string frameId, DateTime now, string raw)
        {
            return new CanSignalValue { Name = name, Value = value, ValueText = value.ToString(fmt), Unit = unit, FrameId = frameId, Raw = raw, UpdatedAt = now };
        }

        private static string HexByte(int value)
        {
            return (value & 0xFF).ToString("X2");
        }

        private static string U16(int value)
        {
            value &= 0xFFFF;
            return HexByte(value) + " " + HexByte(value >> 8);
        }
    }
}
