using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace XXT.Domain
{
    public class User
    {
        public long Id { get; set; }
        public string UserName { get; set; }
        public string DisplayName { get; set; }
        public string PasswordHash { get; set; }
        public UserRole Role { get; set; }
        public bool Enabled { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? LastLoginAt { get; set; }
    }

    public class Recipe
    {
        public Recipe()
        {
            Steps = new List<RecipeStep>();
            Version = "V1.0";
            Tolerance = 3;
        }

        public long Id { get; set; }
        public string Name { get; set; }
        public string Model { get; set; }
        public string Version { get; set; }
        public string Description { get; set; }
        /// <summary>条码规则：产品条码包含该字符串时，所在库位自动切换到本配方（空=不参与匹配）。</summary>
        public string BarcodeRule { get; set; }
        /// <summary>条码长度：0=不限制；大于 0 时要求产品条码长度必须一致。</summary>
        public int BarcodeLength { get; set; }
        public double TargetTemp { get; set; }
        public double Tolerance { get; set; }
        /// <summary>判定限值（0 表示不启用该项判定）。任意一项越限即判不良。</summary>
        public double MinVoltage { get; set; }
        public double MaxVoltage { get; set; }
        public double MinCurrent { get; set; }
        public double MaxCurrent { get; set; }
        public double MinTemp { get; set; }
        public double MaxTemp { get; set; }
        public double MinHumidity { get; set; }
        public double MaxHumidity { get; set; }
        /// <summary>是否要求产品必须点亮（CAN 点亮指令成功）。</summary>
        public bool RequireLit { get; set; }
        /// <summary>CAN 指令序列（JSON 数组，元素结构见 RecipeCanAction）。</summary>
        public string CanActionsJson { get; set; }
        public int TotalMinutes { get; set; }
        public bool Enabled { get; set; }
        public DateTime UpdatedAt { get; set; }
        public string UpdatedBy { get; set; }
        public List<RecipeStep> Steps { get; set; }

        public Recipe Clone()
        {
            var copy = (Recipe)MemberwiseClone();
            copy.CanActionsJson = CanActionsJson;
            copy.Steps = new List<RecipeStep>();
            if (Steps != null)
            {
                foreach (var s in Steps)
                {
                    copy.Steps.Add(new RecipeStep
                    {
                        Id = s.Id,
                        RecipeId = s.RecipeId,
                        Seq = s.Seq,
                        Name = s.Name,
                        DurationSeconds = s.DurationSeconds,
                        SetTemperature = s.SetTemperature,
                        SetVoltage = s.SetVoltage,
                        SetCurrent = s.SetCurrent,
                        LoadOn = s.LoadOn,
                        SetHumidity = s.SetHumidity,
                        LoopStartSeq = s.LoopStartSeq,
                        LoopCount = s.LoopCount,
                        ChannelScope = s.ChannelScope,
                        CanEnable = s.CanEnable,
                        Remark = s.Remark,
                        MinVoltage = s.MinVoltage,
                        MaxVoltage = s.MaxVoltage,
                        MinCurrent = s.MinCurrent,
                        MaxCurrent = s.MaxCurrent,
                        MinTemp = s.MinTemp,
                        MaxTemp = s.MaxTemp,
                        MinHumidity = s.MinHumidity,
                        MaxHumidity = s.MaxHumidity,
                        RequireLit = s.RequireLit,
                        CanActionsJson = s.CanActionsJson
                    });
                }
            }
            copy.NormalizeLegacy();
            return copy;
        }

        /// <summary>
        /// 兼容旧版配方（限值/CAN 指令写在配方级）：把配方级限值与 CAN 指令分发到各步骤，然后清空配方级字段。
        /// 幂等：已按步骤配置的配方不会变化；旧数据首次读取/保存/启动时自动完成迁移。
        /// </summary>
        public void NormalizeLegacy()
        {
            if (Steps == null || Steps.Count == 0) return;
            var hasRecipeLimits = MinVoltage > 0 || MaxVoltage > 0 || MinCurrent > 0 || MaxCurrent > 0
                                  || MinTemp > 0 || MaxTemp > 0 || MinHumidity > 0 || MaxHumidity > 0 || RequireLit;
            if (hasRecipeLimits)
            {
                foreach (var st in Steps)
                {
                    if (st == null) continue;
                    var stepHasLimits = st.MinVoltage > 0 || st.MaxVoltage > 0 || st.MinCurrent > 0 || st.MaxCurrent > 0
                                        || st.MinTemp > 0 || st.MaxTemp > 0 || st.MinHumidity > 0 || st.MaxHumidity > 0 || st.RequireLit;
                    if (stepHasLimits) continue;
                    st.MinVoltage = MinVoltage;
                    st.MaxVoltage = MaxVoltage;
                    st.MinCurrent = MinCurrent;
                    st.MaxCurrent = MaxCurrent;
                    st.MinTemp = MinTemp;
                    st.MaxTemp = MaxTemp;
                    st.MinHumidity = MinHumidity;
                    st.MaxHumidity = MaxHumidity;
                    st.RequireLit = RequireLit;
                }
                MinVoltage = 0; MaxVoltage = 0; MinCurrent = 0; MaxCurrent = 0;
                MinTemp = 0; MaxTemp = 0; MinHumidity = 0; MaxHumidity = 0;
                RequireLit = false;
            }
            if (!string.IsNullOrWhiteSpace(CanActionsJson) && CanActionsJson.Trim() != "[]")
            {
                try
                {
                    var actions = JsonConvert.DeserializeObject<List<RecipeCanAction>>(CanActionsJson) ?? new List<RecipeCanAction>();
                    if (actions.Count > 0)
                    {
                        foreach (var st in Steps)
                        {
                            if (st == null) continue;
                            if (!string.IsNullOrWhiteSpace(st.CanActionsJson) && st.CanActionsJson.Trim() != "[]") continue;
                            var mine = actions.Where(a => a != null && (a.StepSeq == 0 || a.StepSeq == st.Seq)).ToList();
                            st.CanActionsJson = mine.Count == 0 ? "[]" : JsonConvert.SerializeObject(mine, Formatting.None);
                        }
                    }
                }
                catch { }
                CanActionsJson = "[]";
            }
        }
    }

    public class RecipeStep
    {
        public RecipeStep()
        {
            CanEnable = true;
        }

        public long Id { get; set; }
        public long RecipeId { get; set; }
        public int Seq { get; set; }
        public string Name { get; set; }
        public int DurationSeconds { get; set; }
        public double SetTemperature { get; set; }
        /// <summary>湿度设定（%RH，0 表示不控制湿度）。</summary>
        public double SetHumidity { get; set; }
        public double SetVoltage { get; set; }
        public double SetCurrent { get; set; }
        public bool LoadOn { get; set; }
        /// <summary>段循环：循环起始步骤序号（1 起，0 表示不循环）。</summary>
        public int LoopStartSeq { get; set; }
        /// <summary>段循环次数（含首次；0/1 表示不循环）。</summary>
        public int LoopCount { get; set; }
        /// <summary>本步骤参与的通道范围（空=全部；示例 A:1-16;B:*）。</summary>
        public string ChannelScope { get; set; }
        /// <summary>本步骤是否启用 CAN 轮询/点亮指令。</summary>
        public bool CanEnable { get; set; }
        /// <summary>本步骤判定限值（0 表示本步不判定该项）；任意一项越限立即判不良。</summary>
        public double MinVoltage { get; set; }
        public double MaxVoltage { get; set; }
        public double MinCurrent { get; set; }
        public double MaxCurrent { get; set; }
        public double MinTemp { get; set; }
        public double MaxTemp { get; set; }
        public double MinHumidity { get; set; }
        public double MaxHumidity { get; set; }
        /// <summary>本步骤是否要求产品必须已点亮（CAN 点亮指令成功）。</summary>
        public bool RequireLit { get; set; }
        /// <summary>本步骤 CAN 指令序列（JSON 数组，元素结构见 RecipeCanAction；进入/周期/离开本步时发送）。</summary>
        public string CanActionsJson { get; set; }
        public string Remark { get; set; }
    }

    /// <summary>配方 CAN 指令：按步骤/时机发送报文并可选等待期望应答。</summary>
    public class RecipeCanAction
    {
        public RecipeCanAction()
        {
            Timing = "Enter";
            TimeoutMs = 200;
            FailOnTimeout = true;
        }

        public int Seq { get; set; }
        public string Name { get; set; }
        /// <summary>适用步骤序号（1 起；0 = 全部步骤）。</summary>
        public int StepSeq { get; set; }
        /// <summary>触发时机：Enter=进入步骤一次；Periodic=每轮询周期；Exit=离开步骤。</summary>
        public string Timing { get; set; }
        public string FrameId { get; set; }
        public bool Extended { get; set; }
        public bool CanFd { get; set; }
        /// <summary>数据区十六进制串（如 0102AABB）。</summary>
        public string DataHex { get; set; }
        /// <summary>期望应答帧 ID（空 = 不等待应答）。</summary>
        public string ExpectRxId { get; set; }
        public string ExpectMask { get; set; }
        public string ExpectValue { get; set; }
        public int TimeoutMs { get; set; }
        /// <summary>成功后标记产品已点亮。</summary>
        public bool MarkLit { get; set; }
        /// <summary>通讯失败（重试后仍无应答）是否判不良。</summary>
        public bool FailOnTimeout { get; set; }
        public string Remark { get; set; }
    }

    public class DeviceConfig
    {
        public DeviceConfig()
        {
            Enabled = true;
            Simulated = true;
            Parameters = "{}";
        }

        public long Id { get; set; }
        public string Name { get; set; }
        public DeviceCategory Category { get; set; }
        public string DriverType { get; set; }
        public string Address { get; set; }
        public bool Enabled { get; set; }
        public bool Simulated { get; set; }
        public string Parameters { get; set; }
        public string Remark { get; set; }
    }

    public class TestRecord
    {
        public long Id { get; set; }
        public string Sn { get; set; }
        public string Model { get; set; }
        public string RecipeName { get; set; }
        public string Channel { get; set; }
        public DateTime StartTime { get; set; }
        public DateTime EndTime { get; set; }
        public TestResult Result { get; set; }
        public double MaxTemp { get; set; }
        public double MinTemp { get; set; }
        public double AvgTemp { get; set; }
        public int DurationMinutes { get; set; }
        public string Operator { get; set; }
        public string Remark { get; set; }
        public double AvgVoltage { get; set; }
        public double AvgCurrent { get; set; }
        /// <summary>不良原因（判定明细，良品为空）。</summary>
        public string FailReason { get; set; }
        /// <summary>扩展数据（JSON：判定明细、点亮状态等）。</summary>
        public string ExtraJson { get; set; }
        /// <summary>本次测试对应的产品数据 CSV 文件路径（双击产能统计记录可直接打开）。</summary>
        public string CsvPath { get; set; }
    }

    /// <summary>CAN 总线从产品回读到的信号（通道详情展示用）。</summary>
    public class CanSignalValue
    {
        public string Name { get; set; }
        public double Value { get; set; }
        public string ValueText { get; set; }
        public string Unit { get; set; }
        public string FrameId { get; set; }
        public string Raw { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    public class AlarmRecord
    {
        public long Id { get; set; }
        public DateTime Time { get; set; }
        public AlarmLevel Level { get; set; }
        public string Source { get; set; }
        public string Message { get; set; }
        public bool Acknowledged { get; set; }
        public DateTime? AckTime { get; set; }
        public string AckUser { get; set; }
    }
}
