namespace XXT.Domain
{
    /// <summary>操作权限级别，数值越大权限越高。</summary>
    public enum UserRole
    {
        Operator = 0,
        Engineer = 1,
        Admin = 2
    }

    public enum DeviceCategory
    {
        Plc,
        CanBus,
        ElectronicLoad,
        DcPower,
        TemperatureChamber,
        IoModule,
        PowerMeter,
        BarcodeScanner,
        Other
    }

    public enum DeviceState
    {
        Offline,
        Idle,
        Running,
        Fault
    }

    public enum ChannelState
    {
        Idle,
        Running,
        Pass,
        Fail,
        Fault,
        /// <summary>已扫码上料，等待启动测试。</summary>
        Ready,
        /// <summary>位置标记为「无产品」：不参与自动启动/库位一键启动，扫码/启动前需先启用位置。</summary>
        NoProduct,
        /// <summary>位置已禁用：不参与启动与扫码上料，需先启用位置。</summary>
        Disabled,
        /// <summary>测试已暂停：工艺计时冻结，可继续或停止。</summary>
        Paused
    }

    public enum AlarmLevel
    {
        Info,
        Warning,
        Error
    }

    public enum TestResult
    {
        None,
        Pass,
        Fail,
        Aborted
    }

    public enum MesMode
    {
        Disabled,
        Simulated,
        Rest,
        Soap,
        Sajet
    }

    public static class DisplayNames
    {
        public static string Of(UserRole role)
        {
            switch (role)
            {
                case UserRole.Admin: return "管理员";
                case UserRole.Engineer: return "工程师";
                default: return "操作员";
            }
        }

        public static string Of(ChannelState state)
        {
            switch (state)
            {
                case ChannelState.Running: return "老化中";
                case ChannelState.Pass: return "良品";
                case ChannelState.Fail: return "不良";
                case ChannelState.Fault: return "故障";
                case ChannelState.Ready: return "已上料";
                case ChannelState.NoProduct: return "无产品";
                case ChannelState.Disabled: return "已禁用";
                case ChannelState.Paused: return "已暂停";
                default: return "空闲";
            }
        }

        public static string Of(DeviceState state)
        {
            switch (state)
            {
                case DeviceState.Idle: return "在线待机";
                case DeviceState.Running: return "运行中";
                case DeviceState.Fault: return "故障";
                default: return "离线";
            }
        }

        public static string Of(AlarmLevel level)
        {
            switch (level)
            {
                case AlarmLevel.Error: return "错误";
                case AlarmLevel.Warning: return "警告";
                default: return "提示";
            }
        }

        public static string Of(TestResult result)
        {
            switch (result)
            {
                case TestResult.Pass: return "良品";
                case TestResult.Fail: return "不良";
                case TestResult.Aborted: return "中止";
                default: return "未完成";
            }
        }

        public static string Of(DeviceCategory category)
        {
            switch (category)
            {
                case DeviceCategory.Plc: return "PLC 控制器";
                case DeviceCategory.CanBus: return "CAN 总线";
                case DeviceCategory.ElectronicLoad: return "电子负载";
                case DeviceCategory.DcPower: return "直流电源";
                case DeviceCategory.TemperatureChamber: return "温湿箱";
                case DeviceCategory.IoModule: return "IO 模块";
                case DeviceCategory.PowerMeter: return "功率计";
                case DeviceCategory.BarcodeScanner: return "条码枪";
                default: return "其他";
            }
        }

        public static string Of(MesMode mode)
        {
            switch (mode)
            {
                case MesMode.Simulated: return "模拟 MES";
                case MesMode.Rest: return "REST 接口";
                case MesMode.Soap: return "WebService";
                case MesMode.Sajet: return "Sajet 接口";
                default: return "未启用";
            }
        }
    }
}
