using System;
using System.Collections.Generic;
using System.Linq;
using XXT.Domain;
using XXT.Infrastructure;

namespace XXT.Device
{
    /// <summary>设备基类：统一状态切换、指标存储和线程安全访问。</summary>
    public abstract class DeviceBase : IDevice
    {
        protected readonly object Sync = new object();
        private readonly List<DeviceMetric> _metrics = new List<DeviceMetric>();
        private DeviceState _state = DeviceState.Offline;
        private bool _enabled = true;

        protected DeviceBase(DeviceConfig config)
        {
            ConfigId = config.Id;
            Name = config.Name;
            Category = config.Category;
            DriverType = config.DriverType;
            Address = config.Address;
            Parameters = config.Parameters ?? string.Empty;
            _enabled = config.Enabled;
        }

        public long ConfigId { get; private set; }
        public string Name { get; private set; }
        public DeviceCategory Category { get; private set; }
        public string DriverType { get; private set; }
        public string Address { get; private set; }
        public string Parameters { get; private set; }

        public DeviceState State
        {
            get { return _state; }
        }

        public bool Enabled
        {
            get { return _enabled; }
            set { _enabled = value; }
        }

        public event EventHandler<DeviceStateChangedEventArgs> StateChanged;

        public void Open()
        {
            if (!_enabled)
            {
                SetState(DeviceState.Offline);
                return;
            }
            try
            {
                OnOpen();
                if (State == DeviceState.Offline) SetState(DeviceState.Idle);
            }
            catch (Exception ex)
            {
                SetState(DeviceState.Fault);
                Logger.Error("设备打开失败: " + Name, ex);
            }
        }

        public void Close()
        {
            try { OnClose(); }
            catch (Exception ex) { Logger.Warn("设备关闭异常: " + Name + " - " + ex.Message); }
            SetState(DeviceState.Offline);
        }

        public void Poll(DateTime now)
        {
            if (!_enabled) return;
            try
            {
                lock (Sync) { OnPoll(now); }
            }
            catch (Exception ex)
            {
                SetState(DeviceState.Fault);
                Logger.Warn("设备轮询异常: " + Name + " - " + ex.Message);
            }
        }

        public IList<DeviceMetric> GetMetrics()
        {
            lock (Sync)
            {
                return _metrics.Select(m => new DeviceMetric { Name = m.Name, Value = m.Value, Unit = m.Unit }).ToList();
            }
        }

        public bool Execute(string command, string args, out string message)
        {
            try
            {
                lock (Sync) { return OnExecute(command, args, out message); }
            }
            catch (Exception ex)
            {
                message = "执行失败: " + ex.Message;
                return false;
            }
        }

        public virtual bool ExecuteForChannel(string channelKey, string command, string args, out string message)
        {
            return Execute(command, args, out message);
        }

        public virtual string ResolveChannelScope(string channelKey)
        {
            return string.Empty;
        }

        /// <summary>默认不支持回读；电源/负载等驱动重写本方法提供设定/输出回读（如 "V=12.00;I=1.50;OUT=1"）。</summary>
        public virtual bool Readback(string channelKey, out string payload)
        {
            payload = null;
            return false;
        }

        protected abstract void OnOpen();
        protected abstract void OnClose();
        protected abstract void OnPoll(DateTime now);

        protected virtual bool OnExecute(string command, string args, out string message)
        {
            message = "该设备不支持命令: " + command;
            return false;
        }

        protected void SetState(DeviceState state)
        {
            if (_state == state) return;
            _state = state;
            var handler = StateChanged;
            if (handler != null)
            {
                try { handler(this, new DeviceStateChangedEventArgs(this, state)); }
                catch (Exception ex) { Logger.Warn("设备状态事件异常: " + ex.Message); }
            }
        }

        protected void SetMetric(string name, string value, string unit = null)
        {
            var metric = _metrics.FirstOrDefault(m => m.Name == name);
            if (metric == null)
            {
                metric = new DeviceMetric { Name = name, Unit = unit ?? string.Empty };
                _metrics.Add(metric);
            }
            metric.Value = value;
            if (unit != null) metric.Unit = unit;
        }

        protected static string Format(double value, string format = "0.0")
        {
            return value.ToString(format);
        }
    }
}
