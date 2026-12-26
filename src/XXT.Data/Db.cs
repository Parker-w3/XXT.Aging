using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using XXT.Domain;
using XXT.Infrastructure;

namespace XXT.Data
{
    /// <summary>SQLite 数据库访问入口：建库建表、初始化种子数据。</summary>
    public class Db
    {
        private const string DateFormat = "yyyy-MM-dd HH:mm:ss";
        private readonly string _connectionString;

        public Db(string dbFile)
        {
            if (!string.IsNullOrEmpty(dbFile))
            {
                var dir = Path.GetDirectoryName(dbFile);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            }
            _connectionString = string.Format("Data Source={0};Version=3;Pooling=True;BusyTimeout=3000;", dbFile);
        }

        public SQLiteConnection Open()
        {
            var conn = new SQLiteConnection(_connectionString);
            conn.Open();
            return conn;
        }

        public void Initialize()
        {
            using (var conn = Open())
            {
                var sql = @"
CREATE TABLE IF NOT EXISTS Users (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    UserName TEXT NOT NULL UNIQUE,
    DisplayName TEXT,
    PasswordHash TEXT,
    Role INTEGER NOT NULL DEFAULT 0,
    Enabled INTEGER NOT NULL DEFAULT 1,
    CreatedAt TEXT,
    LastLoginAt TEXT
);
CREATE TABLE IF NOT EXISTS Recipes (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL,
    Model TEXT,
    Version TEXT,
    Description TEXT,
    TargetTemp REAL NOT NULL DEFAULT 0,
    Tolerance REAL NOT NULL DEFAULT 3,
    TotalMinutes INTEGER NOT NULL DEFAULT 0,
    Enabled INTEGER NOT NULL DEFAULT 1,
    UpdatedAt TEXT,
    UpdatedBy TEXT
);
CREATE TABLE IF NOT EXISTS RecipeSteps (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    RecipeId INTEGER NOT NULL,
    Seq INTEGER NOT NULL,
    Name TEXT,
    DurationSeconds INTEGER NOT NULL DEFAULT 0,
    SetTemperature REAL NOT NULL DEFAULT 0,
    SetVoltage REAL NOT NULL DEFAULT 0,
    SetCurrent REAL NOT NULL DEFAULT 0,
    LoadOn INTEGER NOT NULL DEFAULT 0,
    Remark TEXT
);
CREATE TABLE IF NOT EXISTS Devices (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL,
    Category INTEGER NOT NULL DEFAULT 0,
    DriverType TEXT,
    Address TEXT,
    Enabled INTEGER NOT NULL DEFAULT 1,
    Simulated INTEGER NOT NULL DEFAULT 1,
    Parameters TEXT,
    Remark TEXT
);
CREATE TABLE IF NOT EXISTS TestRecords (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Sn TEXT,
    Model TEXT,
    RecipeName TEXT,
    Channel TEXT,
    StartTime TEXT,
    EndTime TEXT,
    Result INTEGER NOT NULL DEFAULT 0,
    MaxTemp REAL,
    MinTemp REAL,
    AvgTemp REAL,
    DurationMinutes INTEGER,
    Operator TEXT,
    Remark TEXT
);
CREATE TABLE IF NOT EXISTS Alarms (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Time TEXT,
    Level INTEGER NOT NULL DEFAULT 0,
    Source TEXT,
    Message TEXT,
    Acknowledged INTEGER NOT NULL DEFAULT 0,
    AckTime TEXT,
    AckUser TEXT
);
CREATE TABLE IF NOT EXISTS Settings (
    Key TEXT PRIMARY KEY,
    Value TEXT
);
CREATE INDEX IF NOT EXISTS IX_TestRecords_Time ON TestRecords(StartTime);
CREATE INDEX IF NOT EXISTS IX_TestRecords_Sn ON TestRecords(Sn);
CREATE INDEX IF NOT EXISTS IX_Alarms_Time ON Alarms(Time);
";
                using (var cmd = new SQLiteCommand(sql, conn)) cmd.ExecuteNonQuery();
            }

            var users = new SqliteUserRepository(this);
            if (users.GetAll().Count == 0) Seed(users);
        }

        private void Seed(SqliteUserRepository users)
        {
            var now = DateTime.Now;

            users.Add(new User { UserName = "admin", DisplayName = "系统管理员", PasswordHash = PasswordHasher.Hash("123456"), Role = UserRole.Admin, Enabled = true, CreatedAt = now });
            users.Add(new User { UserName = "engineer", DisplayName = "工艺工程师", PasswordHash = PasswordHasher.Hash("123456"), Role = UserRole.Engineer, Enabled = true, CreatedAt = now });
            users.Add(new User { UserName = "operator", DisplayName = "产线操作员", PasswordHash = PasswordHasher.Hash("123456"), Role = UserRole.Operator, Enabled = true, CreatedAt = now });

            var recipes = new SqliteRecipeRepository(this);
            recipes.Save(new Recipe
            {
                Name = "电源适配器高温老化",
                Model = "XXT-65W",
                Version = "V1.2",
                Description = "65W 适配器高温满载老化，温度 65±3℃，总时长 480 分钟。",
                TargetTemp = 65,
                Tolerance = 3,
                TotalMinutes = 480,
                Enabled = true,
                UpdatedBy = "admin",
                Steps = new List<RecipeStep>
                {
                    new RecipeStep { Seq = 1, Name = "升温", DurationSeconds = 1800, SetTemperature = 60, SetVoltage = 19.5, SetCurrent = 3.3, LoadOn = true, Remark = "缓升避免热冲击" },
                    new RecipeStep { Seq = 2, Name = "高温满载老化", DurationSeconds = 25200, SetTemperature = 65, SetVoltage = 19.5, SetCurrent = 3.3, LoadOn = true, Remark = "核心老化段" },
                    new RecipeStep { Seq = 3, Name = "降温", DurationSeconds = 1800, SetTemperature = 45, SetVoltage = 19.5, SetCurrent = 1.0, LoadOn = false, Remark = "自然冷却" }
                }
            });
            recipes.Save(new Recipe
            {
                Name = "工业电源模块恒温老化",
                Model = "XXT-120W",
                Version = "V1.0",
                Description = "120W 工业电源模块 45℃ 恒温老化，总时长 240 分钟。",
                TargetTemp = 45,
                Tolerance = 3,
                TotalMinutes = 240,
                Enabled = true,
                UpdatedBy = "admin",
                Steps = new List<RecipeStep>
                {
                    new RecipeStep { Seq = 1, Name = "恒温老化", DurationSeconds = 10800, SetTemperature = 45, SetVoltage = 24.0, SetCurrent = 5.0, LoadOn = true, Remark = "满载" },
                    new RecipeStep { Seq = 2, Name = "负载波动", DurationSeconds = 3600, SetTemperature = 45, SetVoltage = 24.0, SetCurrent = 2.5, LoadOn = true, Remark = "半载循环" }
                }
            });

            var devices = new SqliteDeviceRepository(this);
            devices.Save(new DeviceConfig { Name = "主控 PLC", Category = DeviceCategory.Plc, DriverType = "SimPlc", Address = "192.168.1.10", Enabled = true, Simulated = true, Remark = "老化柜主控" });
            devices.Save(new DeviceConfig { Name = "温箱 1#", Category = DeviceCategory.TemperatureChamber, DriverType = "SimChamber", Address = "COM3:9600", Enabled = true, Simulated = true, Remark = "A 柜温区" });
            devices.Save(new DeviceConfig { Name = "温箱 2#", Category = DeviceCategory.TemperatureChamber, DriverType = "SimChamber", Address = "COM4:9600", Enabled = true, Simulated = true, Remark = "B 柜温区" });
            devices.Save(new DeviceConfig { Name = "直流电源 1#", Category = DeviceCategory.DcPower, DriverType = "SimPowerSupply", Address = "COM5:9600", Enabled = true, Simulated = true, Remark = "供电" });
            devices.Save(new DeviceConfig { Name = "电子负载 1#", Category = DeviceCategory.ElectronicLoad, DriverType = "SimElectronicLoad", Address = "COM6:9600", Enabled = true, Simulated = true, Remark = "拉载" });
            devices.Save(new DeviceConfig { Name = "IO 采集模块", Category = DeviceCategory.IoModule, DriverType = "SimIo", Address = "192.168.1.20", Enabled = true, Simulated = true, Remark = "门磁/指示灯" });
            devices.Save(new DeviceConfig { Name = "CAN 总线 1#（仿真）", Category = DeviceCategory.CanBus, DriverType = "CanSim", Address = "virtual", Enabled = true, Simulated = true, Remark = "产品 CAN 回读（仿真）" });
            devices.Save(new DeviceConfig
            {
                Name = "温箱 3#（Modbus TCP 示例）",
                Category = DeviceCategory.TemperatureChamber,
                DriverType = "ModbusTcp",
                Address = "192.168.1.31:502",
                Enabled = false,
                Simulated = false,
                Parameters = "{\"unitId\":1,\"timeoutMs\":800,\"tempReg\":0,\"tempScale\":0.1,\"targetTempReg\":10,\"targetTempScale\":0.1}",
                Remark = "真实设备接入示例：按温箱手册调整寄存器映射后启用"
            });

            var settings = new SqliteSettingsRepository(this);
            settings.Set("SystemName", "XXT 老化测试系统");
            settings.Set("StationName", "A 线老化测试站");
            settings.Set("Simulation", "true");
            settings.Set("AutoDemo", "true");
            settings.Set("RefreshIntervalMs", "1000");
            settings.Set("MesMode", "Simulated");
            settings.Set("MesBaseUrl", "http://127.0.0.1:8080");
            settings.Set("MesAppId", "xxt-aging");
            settings.Set("MesAppSecret", "");
            settings.Set("MesFactory", "F01");
            settings.Set("MesStation", "AGING-01");
            settings.Set("DataRetentionDays", "180");
            settings.Set("CabinetCount", "2");
            settings.Set("SlotRows", "2");
            settings.Set("SlotCols", "2");
            settings.Set("MesAutoUpload", "true");
            settings.Set("MesCheckOnScan", "true");
            settings.Set("MesCheckOnStart", "false");
            settings.Set("MesFetchWorkOrder", "true");
            settings.Set("MesPassStation", "true");
            settings.Set("MesUploadFile", "true");
            settings.Set("MesCheckPrevious", "true");
            settings.Set("MesCheckUser", "false");
            settings.Set("MesBlockOnError", "false");
            Logger.Info("数据库初始化完成，已写入默认账号与示例数据。");
        }
    }

    public static class DateUtil
    {
        public const string Format = "yyyy-MM-dd HH:mm:ss";

        public static object ToDb(DateTime? value)
        {
            if (!value.HasValue) return DBNull.Value;
            return value.Value.ToString(Format, CultureInfo.InvariantCulture);
        }

        public static string ToDb(DateTime value)
        {
            return value.ToString(Format, CultureInfo.InvariantCulture);
        }

        public static DateTime FromDb(string text)
        {
            if (string.IsNullOrEmpty(text)) return DateTime.MinValue;
            DateTime dt;
            if (DateTime.TryParseExact(text, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) return dt;
            if (DateTime.TryParse(text, out dt)) return dt;
            return DateTime.MinValue;
        }

        public static DateTime? FromDbNullable(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var dt = FromDb(text);
            return dt == DateTime.MinValue ? (DateTime?)null : dt;
        }
    }
}
