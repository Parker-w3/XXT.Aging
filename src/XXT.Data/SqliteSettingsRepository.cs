using System.Collections.Generic;
using System.Data.SQLite;
using XXT.Domain;

namespace XXT.Data
{
    public class SqliteSettingsRepository : ISettingsRepository
    {
        private readonly Db _db;

        public SqliteSettingsRepository(Db db)
        {
            _db = db;
        }

        public Dictionary<string, string> GetAll()
        {
            var dict = new Dictionary<string, string>();
            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand("SELECT Key, Value FROM Settings", conn))
            using (var r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    dict[r.IsDBNull(0) ? string.Empty : r.GetString(0)] = r.IsDBNull(1) ? string.Empty : r.GetString(1);
                }
            }
            return dict;
        }

        public string Get(string key, string defaultValue = null)
        {
            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand("SELECT Value FROM Settings WHERE Key=@k", conn))
            {
                cmd.Parameters.AddWithValue("@k", key ?? string.Empty);
                var value = cmd.ExecuteScalar();
                return value == null || value == System.DBNull.Value ? defaultValue : value.ToString();
            }
        }

        public void Set(string key, string value)
        {
            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand("INSERT OR REPLACE INTO Settings(Key, Value) VALUES(@k, @v)", conn))
            {
                cmd.Parameters.AddWithValue("@k", key ?? string.Empty);
                cmd.Parameters.AddWithValue("@v", value ?? string.Empty);
                cmd.ExecuteNonQuery();
            }
        }
    }
}
