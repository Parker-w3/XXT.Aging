using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Text;
using XXT.Domain;

namespace XXT.Data
{
    public class SqliteRecordRepository : ITestRecordRepository
    {
        private readonly Db _db;

        public SqliteRecordRepository(Db db)
        {
            _db = db;
        }

        public IList<TestRecord> Query(DateTime? from, DateTime? to, string sn, TestResult? result)
        {
            var list = new List<TestRecord>();
            var sql = new StringBuilder("SELECT * FROM TestRecords WHERE 1=1");
            var pars = new List<SQLiteParameter>();
            if (from.HasValue)
            {
                sql.Append(" AND StartTime >= @from");
                pars.Add(new SQLiteParameter("@from", DateUtil.ToDb(from.Value)));
            }
            if (to.HasValue)
            {
                sql.Append(" AND StartTime < @to");
                pars.Add(new SQLiteParameter("@to", DateUtil.ToDb(to.Value.Date.AddDays(1))));
            }
            if (!string.IsNullOrWhiteSpace(sn))
            {
                sql.Append(" AND Sn LIKE @sn");
                pars.Add(new SQLiteParameter("@sn", "%" + sn.Trim() + "%"));
            }
            if (result.HasValue)
            {
                sql.Append(" AND Result = @result");
                pars.Add(new SQLiteParameter("@result", (int)result.Value));
            }
            sql.Append(" ORDER BY StartTime DESC, Id DESC LIMIT 2000");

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

        public long Add(TestRecord record)
        {
            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand(@"INSERT INTO TestRecords(Sn,Model,RecipeName,Channel,StartTime,EndTime,Result,MaxTemp,MinTemp,AvgTemp,DurationMinutes,Operator,Remark,AvgVoltage,AvgCurrent,FailReason,ExtraJson,CsvPath)
VALUES(@Sn,@Model,@RecipeName,@Channel,@StartTime,@EndTime,@Result,@MaxTemp,@MinTemp,@AvgTemp,@DurationMinutes,@Operator,@Remark,@AvgVoltage,@AvgCurrent,@FailReason,@ExtraJson,@CsvPath); SELECT last_insert_rowid();", conn))
            {
                cmd.Parameters.AddWithValue("@Sn", record.Sn ?? string.Empty);
                cmd.Parameters.AddWithValue("@Model", record.Model ?? string.Empty);
                cmd.Parameters.AddWithValue("@RecipeName", record.RecipeName ?? string.Empty);
                cmd.Parameters.AddWithValue("@Channel", record.Channel ?? string.Empty);
                cmd.Parameters.AddWithValue("@StartTime", DateUtil.ToDb(record.StartTime));
                cmd.Parameters.AddWithValue("@EndTime", DateUtil.ToDb(record.EndTime));
                cmd.Parameters.AddWithValue("@Result", (int)record.Result);
                cmd.Parameters.AddWithValue("@MaxTemp", record.MaxTemp);
                cmd.Parameters.AddWithValue("@MinTemp", record.MinTemp);
                cmd.Parameters.AddWithValue("@AvgTemp", record.AvgTemp);
                cmd.Parameters.AddWithValue("@DurationMinutes", record.DurationMinutes);
                cmd.Parameters.AddWithValue("@Operator", record.Operator ?? string.Empty);
                cmd.Parameters.AddWithValue("@Remark", record.Remark ?? string.Empty);
                cmd.Parameters.AddWithValue("@AvgVoltage", record.AvgVoltage);
                cmd.Parameters.AddWithValue("@AvgCurrent", record.AvgCurrent);
                cmd.Parameters.AddWithValue("@FailReason", record.FailReason ?? string.Empty);
                cmd.Parameters.AddWithValue("@ExtraJson", record.ExtraJson ?? string.Empty);
                cmd.Parameters.AddWithValue("@CsvPath", record.CsvPath ?? string.Empty);
                record.Id = (long)cmd.ExecuteScalar();
                return record.Id;
            }
        }

        public int Cleanup(DateTime before)
        {
            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand("DELETE FROM TestRecords WHERE StartTime < @before", conn))
            {
                cmd.Parameters.AddWithValue("@before", DateUtil.ToDb(before));
                return cmd.ExecuteNonQuery();
            }
        }

        private static TestRecord Map(SQLiteDataReader r)
        {
            return new TestRecord
            {
                Id = r.GetInt64(0),
                Sn = r.IsDBNull(1) ? string.Empty : r.GetString(1),
                Model = r.IsDBNull(2) ? string.Empty : r.GetString(2),
                RecipeName = r.IsDBNull(3) ? string.Empty : r.GetString(3),
                Channel = r.IsDBNull(4) ? string.Empty : r.GetString(4),
                StartTime = DateUtil.FromDb(r.IsDBNull(5) ? null : r.GetString(5)),
                EndTime = DateUtil.FromDb(r.IsDBNull(6) ? null : r.GetString(6)),
                Result = (TestResult)r.GetInt64(7),
                MaxTemp = r.GetDouble(8),
                MinTemp = r.GetDouble(9),
                AvgTemp = r.GetDouble(10),
                DurationMinutes = (int)r.GetInt64(11),
                Operator = r.IsDBNull(12) ? string.Empty : r.GetString(12),
                Remark = r.IsDBNull(13) ? string.Empty : r.GetString(13),
                AvgVoltage = r.GetOrdinal("AvgVoltage") >= 0 && !r.IsDBNull(r.GetOrdinal("AvgVoltage")) ? r.GetDouble(r.GetOrdinal("AvgVoltage")) : 0,
                AvgCurrent = r.GetOrdinal("AvgCurrent") >= 0 && !r.IsDBNull(r.GetOrdinal("AvgCurrent")) ? r.GetDouble(r.GetOrdinal("AvgCurrent")) : 0,
                FailReason = r.GetOrdinal("FailReason") >= 0 && !r.IsDBNull(r.GetOrdinal("FailReason")) ? r.GetString(r.GetOrdinal("FailReason")) : string.Empty,
                ExtraJson = r.GetOrdinal("ExtraJson") >= 0 && !r.IsDBNull(r.GetOrdinal("ExtraJson")) ? r.GetString(r.GetOrdinal("ExtraJson")) : string.Empty,
                CsvPath = r.GetOrdinal("CsvPath") >= 0 && !r.IsDBNull(r.GetOrdinal("CsvPath")) ? r.GetString(r.GetOrdinal("CsvPath")) : string.Empty
            };
        }
    }
}
