using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Text;
using XXT.Domain;

namespace XXT.Data
{
    public class SqliteAlarmRepository : IAlarmRepository
    {
        private readonly Db _db;

        public SqliteAlarmRepository(Db db)
        {
            _db = db;
        }

        public IList<AlarmRecord> Query(AlarmLevel? level, bool? acknowledged, int limit = 500)
        {
            var list = new List<AlarmRecord>();
            var sql = new StringBuilder("SELECT * FROM Alarms WHERE 1=1");
            var pars = new List<SQLiteParameter>();
            if (level.HasValue)
            {
                sql.Append(" AND Level=@level");
                pars.Add(new SQLiteParameter("@level", (int)level.Value));
            }
            if (acknowledged.HasValue)
            {
                sql.Append(" AND Acknowledged=@ack");
                pars.Add(new SQLiteParameter("@ack", acknowledged.Value ? 1 : 0));
            }
            sql.Append(" ORDER BY Time DESC, Id DESC LIMIT " + Math.Max(1, limit));

            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand(sql.ToString(), conn))
            {
                foreach (var p in pars) cmd.Parameters.Add(p);
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read()) list.Add(Map(r));
                }
            }
            return list;
        }

        public long Add(AlarmRecord alarm)
        {
            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand(@"INSERT INTO Alarms(Time,Level,Source,Message,Acknowledged,AckTime,AckUser)
VALUES(@Time,@Level,@Source,@Message,@Ack,@AckTime,@AckUser); SELECT last_insert_rowid();", conn))
            {
                cmd.Parameters.AddWithValue("@Time", DateUtil.ToDb(alarm.Time));
                cmd.Parameters.AddWithValue("@Level", (int)alarm.Level);
                cmd.Parameters.AddWithValue("@Source", alarm.Source ?? string.Empty);
                cmd.Parameters.AddWithValue("@Message", alarm.Message ?? string.Empty);
                cmd.Parameters.AddWithValue("@Ack", alarm.Acknowledged ? 1 : 0);
                cmd.Parameters.AddWithValue("@AckTime", DateUtil.ToDb(alarm.AckTime));
                cmd.Parameters.AddWithValue("@AckUser", alarm.AckUser ?? string.Empty);
                alarm.Id = (long)cmd.ExecuteScalar();
                return alarm.Id;
            }
        }

        public void Acknowledge(long id, string user)
        {
            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand("UPDATE Alarms SET Acknowledged=1, AckTime=@t, AckUser=@u WHERE Id=@id", conn))
            {
                cmd.Parameters.AddWithValue("@t", DateUtil.ToDb(DateTime.Now));
                cmd.Parameters.AddWithValue("@u", user ?? string.Empty);
                cmd.Parameters.AddWithValue("@id", id);
                cmd.ExecuteNonQuery();
            }
        }

        public int AcknowledgeAll(string user)
        {
            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand("UPDATE Alarms SET Acknowledged=1, AckTime=@t, AckUser=@u WHERE Acknowledged=0", conn))
            {
                cmd.Parameters.AddWithValue("@t", DateUtil.ToDb(DateTime.Now));
                cmd.Parameters.AddWithValue("@u", user ?? string.Empty);
                return cmd.ExecuteNonQuery();
            }
        }

        public int CountUnacknowledged()
        {
            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand("SELECT COUNT(*) FROM Alarms WHERE Acknowledged=0", conn))
            {
                return Convert.ToInt32(cmd.ExecuteScalar());
            }
        }

        private static AlarmRecord Map(SQLiteDataReader r)
        {
            return new AlarmRecord
            {
                Id = r.GetInt64(0),
                Time = DateUtil.FromDb(r.IsDBNull(1) ? null : r.GetString(1)),
                Level = (AlarmLevel)r.GetInt64(2),
                Source = r.IsDBNull(3) ? string.Empty : r.GetString(3),
                Message = r.IsDBNull(4) ? string.Empty : r.GetString(4),
                Acknowledged = r.GetInt64(5) != 0,
                AckTime = DateUtil.FromDbNullable(r.IsDBNull(6) ? null : r.GetString(6)),
                AckUser = r.IsDBNull(7) ? string.Empty : r.GetString(7)
            };
        }
    }
}
