using System;
using System.Collections.Generic;
using XXT.Domain;

namespace XXT.Device
{
    public class DeviceMetric
    {
        public string Name { get; set; }
        public string Value { get; set; }
        public string Unit { get; set; }

        public string Display { get { return string.IsNullOrEmpty(Unit) ? Value : Value + " " + Unit; } }
    }

    public class DeviceStateChangedEventArgs : EventArgs
    {
        public DeviceStateChangedEventArgs(IDevice device, DeviceState state)
        {
            Device = device;
            State = state;
        }

        public IDevice Device { get; private set; }
        public DeviceState State { get; private set; }
    }

    /// <summary>所有设备驱动的统一抽象。新增设备只需实现该接口并在 DeviceDriverRegistry 注册。</summary>
    public interface IDevice
    {
        long ConfigId { get; }
        string Name { get; }
        DeviceCategory Category { get; }
        string DriverType { get; }
        string Address { get; }
        /// <summary>设备参数 JSON（通道绑定 / 寄存器映射 / 命令模板等）。</summary>
        string Parameters { get; }
        DeviceState State { get; }

        event EventHandler<DeviceStateChangedEventArgs> StateChanged;

        void Open();
        void Close();
        void Poll(DateTime now);
        IList<DeviceMetric> GetMetrics();
        bool Execute(string command, string args, out string message);
        /// <summary>按通道/回路执行指令（多路电源等多输出设备用；普通设备忽略 channelKey 等同于 Execute）。</summary>
        bool ExecuteForChannel(string channelKey, string command, string args, out string message);
        /// <summary>回读输出/设定（电源等）：返回 false 表示该设备不支持回读。</summary>
        bool Readback(string channelKey, out string payload);
        /// <summary>多路/每通道独立设备的通道作用域标识：返回空串表示多通道共享同一输出；返回通道名表示该通道独占一路输出。</summary>
        string ResolveChannelScope(string channelKey);
    }
}
