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
                Migrate(conn);
            }

            var users = new SqliteUserRepository(this);
            if (users.GetAll().Count == 0) Seed(users);
        }

        /// <summary>增量迁移：旧库只加列/不改既有数据，新列带默认值保证旧配方与旧记录行为不变。</summary>
        private static void Migrate(SQLiteConnection conn)
        {
            EnsureColumn(conn, "Recipes", "MinVoltage", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "Recipes", "MaxVoltage", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "Recipes", "MinCurrent", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "Recipes", "MaxCurrent", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "Recipes", "MinTemp", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "Recipes", "MaxTemp", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "Recipes", "MinHumidity", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "Recipes", "MaxHumidity", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "Recipes", "RequireLit", "INTEGER NOT NULL DEFAULT 0");
            EnsureColumn(conn, "Recipes", "CanActionsJson", "TEXT");
            EnsureColumn(conn, "Recipes", "BarcodeRule", "TEXT");
            EnsureColumn(conn, "Recipes", "BarcodeLength", "INTEGER NOT NULL DEFAULT 0");

            EnsureColumn(conn, "RecipeSteps", "SetHumidity", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "RecipeSteps", "LoopStartSeq", "INTEGER NOT NULL DEFAULT 0");
            EnsureColumn(conn, "RecipeSteps", "LoopCount", "INTEGER NOT NULL DEFAULT 0");
            EnsureColumn(conn, "RecipeSteps", "ChannelScope", "TEXT");
            EnsureColumn(conn, "RecipeSteps", "CanEnable", "INTEGER NOT NULL DEFAULT 1");
            EnsureColumn(conn, "RecipeSteps", "MinVoltage", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "RecipeSteps", "MaxVoltage", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "RecipeSteps", "MinCurrent", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "RecipeSteps", "MaxCurrent", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "RecipeSteps", "MinTemp", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "RecipeSteps", "MaxTemp", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "RecipeSteps", "MinHumidity", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "RecipeSteps", "MaxHumidity", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "RecipeSteps", "RequireLit", "INTEGER NOT NULL DEFAULT 0");
            EnsureColumn(conn, "RecipeSteps", "CanActionsJson", "TEXT");

            EnsureColumn(conn, "TestRecords", "AvgVoltage", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "TestRecords", "AvgCurrent", "REAL NOT NULL DEFAULT 0");
            EnsureColumn(conn, "TestRecords", "FailReason", "TEXT");
            EnsureColumn(conn, "TestRecords", "ExtraJson", "TEXT");
            EnsureColumn(conn, "TestRecords", "CsvPath", "TEXT");
        }

        private static void EnsureColumn(SQLiteConnection conn, string table, string column, string definition)
        {
            using (var cmd = new SQLiteCommand("PRAGMA table_info(" + table + ")", conn))
            using (var r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    if (string.Equals(r.GetString(1), column, StringComparison.OrdinalIgnoreCase)) return;
                }
            }
            using (var alter = new SQLiteCommand("ALTER TABLE " + table + " ADD COLUMN " + column + " " + definition, conn))
            {
                alter.ExecuteNonQuery();
            }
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
                BarcodeRule = "ADAPTER",
                BarcodeLength = 0,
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
                BarcodeRule = "PWR",
                BarcodeLength = 0,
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

            recipes.Save(new Recipe
            {
                Name = "HUD 老化循环示例（60℃/13.5V/2h）",
                Model = "Valeo-HUD",
                Version = "V1.0",
                BarcodeRule = "HUD",
                BarcodeLength = 0,
                Description = "HUD 产品 13.5V/3A 供电老化：预热 10 分钟，恒温老化段循环 4 次（共 2 小时），含 CAN 点亮与读状态指令示例。",
                TargetTemp = 60,
                Tolerance = 3,
                TotalMinutes = 131,
                Enabled = true,
                UpdatedBy = "admin",
                Steps = new List<RecipeStep>
                {
                    new RecipeStep
                    {
                        Seq = 1, Name = "预热", DurationSeconds = 600, SetTemperature = 60, SetVoltage = 13.5, SetCurrent = 1.0, LoadOn = false, Remark = "上电预热",
                        MinVoltage = 12.8, MaxVoltage = 14.2, MinCurrent = 0.2, MaxCurrent = 3.2,
                        CanActionsJson = @"[{""Seq"":1,""Name"":""点亮指令"",""Timing"":""Enter"",""FrameId"":""0x101"",""DataHex"":""0100"",""ExpectRxId"":""0x181"",""TimeoutMs"":200,""MarkLit"":true,""FailOnTimeout"":true}]"
                    },
                    new RecipeStep
                    {
                        Seq = 2, Name = "恒温老化", DurationSeconds = 1800, SetTemperature = 60, SetVoltage = 13.5, SetCurrent = 3.0, LoadOn = true, LoopStartSeq = 2, LoopCount = 4, Remark = "循环 4 次，共 2 小时",
                        MinVoltage = 12.8, MaxVoltage = 14.2, MinCurrent = 0.2, MaxCurrent = 3.2, RequireLit = true,
                        CanActionsJson = @"[{""Seq"":1,""Name"":""读状态"",""Timing"":""Periodic"",""FrameId"":""0x102"",""DataHex"":""00"",""ExpectRxId"":""0x182"",""TimeoutMs"":200,""FailOnTimeout"":true}]"
                    },
                    new RecipeStep
                    {
                        Seq = 3, Name = "下电", DurationSeconds = 60, SetTemperature = 60, SetVoltage = 0, SetCurrent = 0, LoadOn = false, Remark = "断电下料",
                        CanActionsJson = @"[{""Seq"":1,""Name"":""下电指令"",""Timing"":""Exit"",""FrameId"":""0x103"",""DataHex"":""00"",""FailOnTimeout"":false}]"
                    }
                }
            });

            var devices = new SqliteDeviceRepository(this);
            devices.Save(new DeviceConfig
            {
                Name = "主控 PLC（S7 仿真）",
                Category = DeviceCategory.Plc,
                DriverType = "SimS7Plc",
                Address = "192.168.1.10",
                Enabled = true,
                Simulated = true,
                Parameters = @"{""db"":1,""rack"":0,""slot"":1,""setpoints"":{""temp"":{""byte"":0,""type"":""Real""},""humidity"":{""byte"":4,""type"":""Real""},""voltage"":{""byte"":8,""type"":""Real""},""current"":{""byte"":12,""type"":""Real""},""step"":{""byte"":16,""type"":""Int""},""remain"":{""byte"":18,""type"":""Int""}},""limits"":{""minVoltage"":{""byte"":20,""type"":""Real""},""maxVoltage"":{""byte"":24,""type"":""Real""},""minCurrent"":{""byte"":28,""type"":""Real""},""maxCurrent"":{""byte"":32,""type"":""Real""},""minTemp"":{""byte"":36,""type"":""Real""},""maxTemp"":{""byte"":40,""type"":""Real""},""minHumidity"":{""byte"":44,""type"":""Real""},""maxHumidity"":{""byte"":48,""type"":""Real""}},""alarms"":{""db"":10,""byte"":0,""bits"":[{""bit"":0,""code"":""E101"",""level"":""Error"",""text"":""超温保护""},{""bit"":1,""code"":""E102"",""level"":""Error"",""text"":""急停按钮动作""},{""bit"":2,""code"":""E103"",""level"":""Warning"",""text"":""门未关好""},{""bit"":3,""code"":""E104"",""level"":""Error"",""text"":""电源缺相/相序异常""},{""bit"":4,""code"":""E105"",""level"":""Warning"",""text"":""湿度超限""}]}}",
                Remark = "老化柜主控 PLC（西门子 S7，仿真先行；寄存器映射在参数中配置）"
            });
            devices.Save(new DeviceConfig { Name = "CAN 选通矩阵（仿真）", Category = DeviceCategory.Other, DriverType = "SimMatrix", Address = "virtual", Enabled = true, Simulated = true, Parameters = "{\"transport\":\"sim\",\"settleMs\":5}", Remark = "每库位 CAN 32 选 1 继电器矩阵（上位机控制）" });
            devices.Save(new DeviceConfig { Name = "采集模块（仿真）", Category = DeviceCategory.PowerMeter, DriverType = "SimAcq", Address = "virtual", Enabled = true, Simulated = true, Parameters = "{\"simVoltage\":13.5,\"simCurrent\":1.2}", Remark = "电压/电流采集模块（1Hz 轮询，仿真）" });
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
            settings.Set("CommRetries", "3");
            settings.Set("ChamberEnabled", "true");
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
