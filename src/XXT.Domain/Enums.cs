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
                case UserRole.Admin: return Localization.T("管理员", "Administrator");
                case UserRole.Engineer: return Localization.T("工程师", "Engineer");
                default: return Localization.T("操作员", "Operator");
            }
        }

        public static string Of(ChannelState state)
        {
            switch (state)
            {
                case ChannelState.Running: return Localization.T("老化中", "Aging");
                case ChannelState.Pass: return Localization.T("良品", "PASS");
                case ChannelState.Fail: return Localization.T("不良", "FAIL");
                case ChannelState.Fault: return Localization.T("故障", "Fault");
                case ChannelState.Ready: return Localization.T("已上料", "Loaded");
                case ChannelState.NoProduct: return Localization.T("无产品", "No Product");
                case ChannelState.Disabled: return Localization.T("已禁用", "Disabled");
                case ChannelState.Paused: return Localization.T("已暂停", "Paused");
                default: return Localization.T("空闲", "Idle");
            }
        }

        public static string Of(DeviceState state)
        {
            switch (state)
            {
                case DeviceState.Idle: return Localization.T("在线待机", "Online");
                case DeviceState.Running: return Localization.T("运行中", "Running");
                case DeviceState.Fault: return Localization.T("故障", "Fault");
                default: return Localization.T("离线", "Offline");
            }
        }

        public static string Of(AlarmLevel level)
        {
            switch (level)
            {
                case AlarmLevel.Error: return Localization.T("错误", "Error");
                case AlarmLevel.Warning: return Localization.T("警告", "Warning");
                default: return Localization.T("提示", "Info");
            }
        }

        public static string Of(TestResult result)
        {
            switch (result)
            {
                case TestResult.Pass: return Localization.T("良品", "PASS");
                case TestResult.Fail: return Localization.T("不良", "FAIL");
                case TestResult.Aborted: return Localization.T("中止", "Aborted");
                default: return Localization.T("未完成", "Incomplete");
            }
        }

        public static string Of(DeviceCategory category)
        {
            switch (category)
            {
                case DeviceCategory.Plc: return Localization.T("PLC 控制器", "PLC");
                case DeviceCategory.CanBus: return Localization.T("CAN 总线", "CAN Bus");
                case DeviceCategory.ElectronicLoad: return Localization.T("电子负载", "E-Load");
                case DeviceCategory.DcPower: return Localization.T("直流电源", "DC Power");
                case DeviceCategory.TemperatureChamber: return Localization.T("温湿箱", "Chamber");
                case DeviceCategory.IoModule: return Localization.T("IO 模块", "IO Module");
                case DeviceCategory.PowerMeter: return Localization.T("功率计", "Power Meter");
                case DeviceCategory.BarcodeScanner: return Localization.T("条码枪", "Scanner");
                default: return Localization.T("其他", "Other");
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
