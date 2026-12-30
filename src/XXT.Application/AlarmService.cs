using System;
using System.Collections.Generic;
using XXT.Domain;
using XXT.Infrastructure;

namespace XXT.Application
{
    /// <summary>报警服务：统一落库、日志与事件通知。</summary>
    public class AlarmService
    {
        private readonly IAlarmRepository _repo;

        public AlarmService(IAlarmRepository repo)
        {
            _repo = repo;
        }

        public event Action<AlarmRecord> AlarmRaised;

        public AlarmRecord Raise(AlarmLevel level, string source, string message)
        {
            var record = new AlarmRecord
            {
                Time = DateTime.Now,
                Level = level,
                Source = source ?? string.Empty,
                Message = message ?? string.Empty,
                Acknowledged = false
            };
            try { _repo.Add(record); }
            catch (Exception ex) { Logger.Error("报警写库失败: " + ex.Message); }

            if (level == AlarmLevel.Error) Logger.Error("[报警][" + source + "] " + message);
            else if (level == AlarmLevel.Warning) Logger.Warn("[报警][" + source + "] " + message);
            else Logger.Info("[报警][" + source + "] " + message);

            var handler = AlarmRaised;
            if (handler != null)
            {
                try { handler(record); } catch { }
            }
            return record;
        }

        public IList<AlarmRecord> Query(AlarmLevel? level, bool? acknowledged, int limit = 500)
        {
            return _repo.Query(level, acknowledged, limit);
        }

        public void Acknowledge(long id, string user)
        {
            _repo.Acknowledge(id, user);
            Logger.Info("报警已确认 Id=" + id + "，确认人: " + user);
        }

        public int AcknowledgeAll(string user)
        {
            var count = _repo.AcknowledgeAll(user);
            Logger.Info("已确认全部报警，共 " + count + " 条，确认人: " + user);
            return count;
        }

        public int UnacknowledgedCount()
        {
            return _repo.CountUnacknowledged();
        }
    }
}
