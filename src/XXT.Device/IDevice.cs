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
        DeviceState State { get; }

        event EventHandler<DeviceStateChangedEventArgs> StateChanged;

        void Open();
        void Close();
        void Poll(DateTime now);
        IList<DeviceMetric> GetMetrics();
        bool Execute(string command, string args, out string message);
    }
}
