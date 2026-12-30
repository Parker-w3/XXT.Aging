using System;
using System.Globalization;
using System.IO;
using XXT.Domain;
using XXT.Infrastructure;
using XXT.Mes;

namespace XXT.Application
{
    /// <summary>系统参数读写（键值型存储，默认值集中在此，方便后期扩展）。</summary>
    public class SettingsService
    {
        private readonly ISettingsRepository _repo;

        public SettingsService(ISettingsRepository repo)
        {
            _repo = repo;
        }

        public string Get(string key, string defaultValue = null)
        {
            return _repo.Get(key, defaultValue);
        }

        public void Set(string key, string value)
        {
            _repo.Set(key, value ?? string.Empty);
        }

        public bool GetBool(string key, bool defaultValue)
        {
            var text = _repo.Get(key, null);
            bool value;
            return bool.TryParse(text, out value) ? value : defaultValue;
        }

        public int GetInt(string key, int defaultValue)
        {
            var text = _repo.Get(key, null);
            int value;
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : defaultValue;
        }

        /// <summary>库位数（老化柜/料架数），1 ~ 8。</summary>
        public int CabinetCount { get { return Clamp(GetInt("CabinetCount", 2), 1, 8); } }
        /// <summary>每个库位的产品行数，1 ~ 8。</summary>
        public int SlotRows { get { return Clamp(GetInt("SlotRows", 2), 1, 8); } }
        /// <summary>每个库位的产品列数，1 ~ 8。</summary>
        public int SlotCols { get { return Clamp(GetInt("SlotCols", 2), 1, 8); } }
        /// <summary>总通道数 = 库位数 × 行数 × 列数（上限 64）。</summary>
        public int ChannelCount
        {
            get
            {
                var per = SlotRows * SlotCols;
                var total = CabinetCount * per;
                return total < 1 ? 1 : (total > 64 ? 64 : total);
            }
        }

        private static int Clamp(int value, int min, int max)
        {
            return value < min ? min : (value > max ? max : value);
        }

        public static string CabinetLetter(int cabinetIndex)
        {
            var index = cabinetIndex < 0 ? 0 : (cabinetIndex > 25 ? 25 : cabinetIndex);
            return ((char)('A' + index)).ToString();
        }

        public string SystemName { get { return Get("SystemName", "XXT 老化测试系统"); } }
        public string StationName { get { return Get("StationName", "A 线老化测试站"); } }
        public bool Simulation { get { return GetBool("Simulation", true); } }
        public bool AutoDemo { get { return GetBool("AutoDemo", true); } }
        public int RefreshIntervalMs { get { return Math.Max(200, GetInt("RefreshIntervalMs", 1000)); } }
        /// <summary>通讯失败后的额外重试次数（指令下发/CAN 收发/PLC 读写），默认 3；重试后仍失败判不良。</summary>
        public int CommRetries { get { return Clamp(GetInt("CommRetries", 3), 0, 10); } }
        /// <summary>是否接入温控箱；现场无温箱时关闭（不要求温箱、不判定温度、不下发温箱指令）。</summary>
        public bool ChamberEnabled { get { return GetBool("ChamberEnabled", true); } }
        public int DataRetentionDays { get { return Math.Max(1, GetInt("DataRetentionDays", 180)); } }

        /// <summary>产品数据 CSV 保存目录（可配置）：留空默认 data\csv；相对路径基于程序目录。</summary>
        public string CsvDirectory
        {
            get
            {
                var raw = (Get("CsvDirectory", string.Empty) ?? string.Empty).Trim();
                if (raw.Length == 0) return AppPaths.DefaultCsvDir;
                try
                {
                    return Path.IsPathRooted(raw) ? raw : Path.Combine(AppPaths.BaseDir, raw);
                }
                catch
                {
                    return AppPaths.DefaultCsvDir;
                }
            }
        }

        /// <summary>产品数据 CSV 采集间隔（毫秒）：默认 1000，允许短至 100 ms（100 ~ 60000）。</summary>
        public int CsvSampleIntervalMs { get { return Clamp(GetInt("CsvSampleIntervalMs", 1000), 100, 60000); } }
        public MesMode MesMode
        {
            get
            {
                MesMode mode;
                return MesClientFactory.TryParseMode(Get("MesMode", "Simulated"), out mode) ? mode : MesMode.Disabled;
            }
        }

        /// <summary>构造 MES 调用上下文，供各协议客户端使用；接口路径均可通过系统参数覆盖以适配不同客户 MES。</summary>
        public MesContext BuildMesContext(string userName = null, string stage = null)
        {
            var ctx = new MesContext
            {
                BaseUrl = Get("MesBaseUrl", string.Empty),
                AppId = Get("MesAppId", string.Empty),
                AppSecret = Get("MesAppSecret", string.Empty),
                UserName = userName ?? Get("MesUser", "xxt"),
                Password = Get("MesPassword", string.Empty),
                Factory = Get("MesFactory", "F01"),
                Station = Get("MesStation", "AGING-01"),
                Stage = stage ?? string.Empty
            };
            ApplyMesPath(ctx, "TokenPath", "MesTokenPath", "/api/auth/token");
            ApplyMesPath(ctx, "SnCheckPath", "MesSnCheckPath", "/api/aging/checkSn");
            ApplyMesPath(ctx, "WorkOrderPath", "MesWorkOrderPath", "/api/aging/workOrder");
            ApplyMesPath(ctx, "PreviousProcessPath", "MesPreviousProcessPath", "/api/aging/checkPreviousProcess");
            ApplyMesPath(ctx, "UploadDataPath", "MesUploadDataPath", "/api/aging/testData");
            ApplyMesPath(ctx, "UploadFilePath", "MesUploadFilePath", "/api/aging/testFile");
            ApplyMesPath(ctx, "PassStationPath", "MesPassStationPath", "/api/aging/completePassStation");
            ApplyMesPath(ctx, "UserCertPath", "MesUserCertPath", "/api/aging/userCertification");
            ApplyMesPath(ctx, "MultiPlatePath", "MesMultiPlatePath", "/api/aging/multiPlateSn");
            return ctx;
        }

        private void ApplyMesPath(MesContext ctx, string key, string settingKey, string defaultValue)
        {
            var value = (Get(settingKey, string.Empty) ?? string.Empty).Trim();
            ctx.Parameters[key] = value.Length == 0 ? defaultValue : value;
        }
    }
}
