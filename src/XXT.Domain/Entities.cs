using System;
using System.Collections.Generic;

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
        public double TargetTemp { get; set; }
        public double Tolerance { get; set; }
        public int TotalMinutes { get; set; }
        public bool Enabled { get; set; }
        public DateTime UpdatedAt { get; set; }
        public string UpdatedBy { get; set; }
        public List<RecipeStep> Steps { get; set; }

        public Recipe Clone()
        {
            var copy = (Recipe)MemberwiseClone();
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
                        Remark = s.Remark
                    });
                }
            }
            return copy;
        }
    }

    public class RecipeStep
    {
        public long Id { get; set; }
        public long RecipeId { get; set; }
        public int Seq { get; set; }
        public string Name { get; set; }
        public int DurationSeconds { get; set; }
        public double SetTemperature { get; set; }
        public double SetVoltage { get; set; }
        public double SetCurrent { get; set; }
        public bool LoadOn { get; set; }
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
