using System;
using XXT.Data;
using XXT.Device;
using XXT.Infrastructure;

namespace XXT.Application
{
    /// <summary>组合根：集中创建数据库、仓储、服务与引擎，供界面层注入。</summary>
    public class AppServices
    {
        public Db Db { get; private set; }
        public SettingsService Settings { get; private set; }
        public AuthService Auth { get; private set; }
        public RecipeService Recipes { get; private set; }
        public DeviceService Devices { get; private set; }
        public DeviceManager DeviceManager { get; private set; }
        public AlarmService Alarms { get; private set; }
        public ReportService Reports { get; private set; }
        public MesService Mes { get; private set; }
        public AgingEngine Engine { get; private set; }
        /// <summary>扫码上料流程服务（位置码 → 产品码，支持按位上料与连续顺延）。</summary>
        public SlotScanService Scan { get; private set; }

        public static AppServices Create()
        {
            var db = new Db(AppPaths.DbFile);
            db.Initialize();

            var settings = new SettingsService(new SqliteSettingsRepository(db));
            var alarms = new AlarmService(new SqliteAlarmRepository(db));
            var deviceManager = new DeviceManager();
            var deviceService = new DeviceService(new SqliteDeviceRepository(db), deviceManager);
            deviceService.Reload();

            var mes = new MesService(settings);
            var engine = new AgingEngine(
                new SqliteRecordRepository(db),
                new SqliteRecipeRepository(db),
                alarms,
                deviceManager,
                settings,
                mes);

            return new AppServices
            {
                Scan = new SlotScanService(engine, settings),
                Db = db,
                Settings = settings,
                Auth = new AuthService(new SqliteUserRepository(db)),
                Recipes = new RecipeService(new SqliteRecipeRepository(db)),
                Devices = deviceService,
                DeviceManager = deviceManager,
                Alarms = alarms,
                Reports = new ReportService(new SqliteRecordRepository(db)),
                Mes = mes,
                Engine = engine
            };
        }

        public void Shutdown()
        {
            try { Engine.Dispose(); } catch { }
            try { DeviceManager.Dispose(); } catch { }
        }
    }
}
