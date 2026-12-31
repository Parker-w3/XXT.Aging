using System;
using System.Collections.Generic;
using XXT.Domain;

namespace XXT.Application
{
    /// <summary>界面展示用的通道快照（只读副本，避免跨线程访问引擎内部状态）。</summary>
    public class ChannelSnapshot
    {
        public ChannelSnapshot()
        {
            History = new List<double>();
        }

        public int Index { get; set; }
        public string Name { get; set; }
        public string Cabinet { get; set; }
        public int CabinetIndex { get; set; }
        public int Row { get; set; }
        public int Col { get; set; }
        /// <summary>位置码（顺序位号，如 A-01）。</summary>
        public string PositionCode { get; set; }
        /// <summary>位置文字描述，如「第 1 行 第 1 列」。</summary>
        public string SlotText { get; set; }
        public Domain.ChannelState State { get; set; }
        public string StateText { get; set; }
        public string Sn { get; set; }
        public string RecipeName { get; set; }
        public string Model { get; set; }
        public double TargetTemp { get; set; }
        public double CurrentTemp { get; set; }
        public double Progress { get; set; }
        public int ElapsedSeconds { get; set; }
        public int DurationSeconds { get; set; }
        public string ElapsedText { get; set; }
        public string Message { get; set; }
        /// <summary>当前执行步骤（从 0 开始）与总步骤数。</summary>
        public int StepIndex { get; set; }
        public int StepCount { get; set; }
        public string StepName { get; set; }
        /// <summary>界面显示用步骤描述，如「步骤 2/3 高温满载老化」。</summary>
        public string StepText { get; set; }
        /// <summary>MES 工单号（由 SN 校验返回）。</summary>
        public string WorkOrder { get; set; }
        /// <summary>该通道最近一段时间的温度采样（用于卡片迷你趋势图）。</summary>
        public List<double> History { get; set; }
        /// <summary>正在上电启动（尚未到位，工艺计时未开始）。</summary>
        public bool PowerStarting { get; set; }
        /// <summary>实测电压/电流（采集模块或 CAN 回读；0 且 HasMeasured=false 表示暂无数据）。</summary>
        public double MeasuredVoltage { get; set; }
        public double MeasuredCurrent { get; set; }
        public double MeasuredHumidity { get; set; }
        public bool HasMeasuredVoltage { get; set; }
        public bool HasMeasuredCurrent { get; set; }
        public bool HasMeasuredHumidity { get; set; }
        /// <summary>点亮状态（未点亮/已点亮/点亮失败）。</summary>
        public string LitText { get; set; }
        /// <summary>不良原因（判定失败时）。</summary>
        public string FailReason { get; set; }
        /// <summary>最近一次 MES 上传结果（手动/自动上传后更新）。</summary>
        public string LastMesStatus { get; set; }
    }

    public class TrendPoint
    {
        public DateTime Time { get; set; }
        public double Temperature { get; set; }
    }

    /// <summary>产品详情弹窗中的工艺步骤行。</summary>
    public class ChannelStepInfo
    {
        public int Index { get; set; }
        public string Name { get; set; }
        public int DurationSeconds { get; set; }
        public string DurationText { get; set; }
        public double SetTemperature { get; set; }
        public double SetHumidity { get; set; }
        public double SetVoltage { get; set; }
        public double SetCurrent { get; set; }
        public bool LoadOn { get; set; }
        public string LoadText { get; set; }
        public string Status { get; set; }
    }

    /// <summary>单个产品的详细数据（基本数据 + 温度曲线 + 步骤 + 历史测试记录）。</summary>
    public class ChannelDetail
    {
        public ChannelDetail()
        {
            Points = new List<TrendPoint>();
            Steps = new List<ChannelStepInfo>();
            Records = new List<TestRecord>();
            CanSignals = new List<CanSignalValue>();
            CanLog = new List<string>();
        }

        public ChannelSnapshot Channel { get; set; }
        public double MaxTemp { get; set; }
        public double MinTemp { get; set; }
        public double AvgTemp { get; set; }
        public double Tolerance { get; set; }
        /// <summary>工艺允许上限 = 设定温度 + 允许偏差。</summary>
        /// <summary>工艺上限 = 配方所有步骤最高设定温度 + 允许偏差。</summary>
        public double UpperLimit { get; set; }
        /// <summary>硬超温保护上限 = 配方所有步骤最高设定温度 + 允许偏差 + 5℃。</summary>
        public double HardLimit { get; set; }
        public int SampleCount { get; set; }
        public DateTime? StartTime { get; set; }
        public DateTime? EndTime { get; set; }
        public string Operator { get; set; }
        public string CabinetLetter { get; set; }
        public string SlotText { get; set; }
        public string PositionCode { get; set; }
        public double SetVoltage { get; set; }
        public double SetCurrent { get; set; }
        public bool LoadOn { get; set; }
        public IList<TrendPoint> Points { get; set; }
        public IList<ChannelStepInfo> Steps { get; set; }
        public IList<TestRecord> Records { get; set; }
        /// <summary>产品通过 CAN 总线回读的数据（通道双击详情展示）。</summary>
        public IList<CanSignalValue> CanSignals { get; set; }
        /// <summary>CAN 设备/通信状态描述（未配置、仿真、已连接等）。</summary>
        public string CanStatusText { get; set; }
        /// <summary>最近 CAN 指令交互留存（时间 + 指令 + 发送/应答结果；本次尚未交互时保留上次）。</summary>
        public IList<string> CanLog { get; set; }
    }

    /// <summary>运行日志条目（界面运行日志列表用：按级别/内容着色）。</summary>
    public class RunLogItem
    {
        public string TimeText { get; set; }
        /// <summary>日志类别：ALARM=报警/异常（红）、WARN=警告（橙）、OK=成功/完成（绿）、INFO=一般信息（蓝灰）。</summary>
        public string Kind { get; set; }
        /// <summary>类别中文标签（报警/警告/成功/信息）。</summary>
        public string Tag { get; set; }
        public string Message { get; set; }
    }

    public class EngineSnapshot
    {
        public EngineSnapshot()
        {
            Channels = new List<ChannelSnapshot>();
            Trend = new List<TrendPoint>();
            RecentLogs = new List<string>();
            RecentRunLogs = new List<RunLogItem>();
        }

        public DateTime Time { get; set; }
        public IList<ChannelSnapshot> Channels { get; set; }
        public IList<TrendPoint> Trend { get; set; }
        public IList<string> RecentLogs { get; set; }
        /// <summary>最近运行日志（最新在前，带类别，供主界面运行日志着色显示）。</summary>
        public IList<RunLogItem> RecentRunLogs { get; set; }
        public int RunningCount { get; set; }
        public int OnlineDevices { get; set; }
        public int DeviceCount { get; set; }
        public int TotalToday { get; set; }
        public int PassToday { get; set; }
        public int FailToday { get; set; }
        public double YieldPercent { get; set; }
        public double AvgTemp { get; set; }
        public int UnackAlarms { get; set; }
        public bool Simulation { get; set; }
    }
}
