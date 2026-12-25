using System;
using System.Collections.Generic;

namespace XXT.Domain
{
    // 仓储接口放在领域层，数据层负责实现。
    // 后续切换 SQL Server / MySQL 时只需新增实现类并在组合根替换，不改业务代码。

    public interface IUserRepository
    {
        IList<User> GetAll();
        User GetById(long id);
        User GetByName(string userName);
        long Add(User user);
        void Update(User user);
        void Delete(long id);
    }

    public interface IRecipeRepository
    {
        IList<Recipe> GetAll(bool includeSteps = false);
        Recipe GetById(long id);
        long Save(Recipe recipe);
        void Delete(long id);
    }

    public interface IDeviceConfigRepository
    {
        IList<DeviceConfig> GetAll();
        void Save(DeviceConfig config);
        void Delete(long id);
    }

    public interface ITestRecordRepository
    {
        IList<TestRecord> Query(DateTime? from, DateTime? to, string sn, TestResult? result);
        long Add(TestRecord record);
        int Cleanup(DateTime before);
    }

    public interface IAlarmRepository
    {
        IList<AlarmRecord> Query(AlarmLevel? level, bool? acknowledged, int limit = 500);
        long Add(AlarmRecord alarm);
        void Acknowledge(long id, string user);
        int AcknowledgeAll(string user);
        int CountUnacknowledged();
    }

    public interface ISettingsRepository
    {
        Dictionary<string, string> GetAll();
        string Get(string key, string defaultValue = null);
        void Set(string key, string value);
    }
}
