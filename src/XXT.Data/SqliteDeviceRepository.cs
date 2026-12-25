using System.Collections.Generic;
using System.Data.SQLite;
using XXT.Domain;

namespace XXT.Data
{
    public class SqliteDeviceRepository : IDeviceConfigRepository
    {
        private readonly Db _db;

        public SqliteDeviceRepository(Db db)
        {
            _db = db;
        }

        public IList<DeviceConfig> GetAll()
        {
            var list = new List<DeviceConfig>();
            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand("SELECT * FROM Devices ORDER BY Id", conn))
            using (var r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    list.Add(new DeviceConfig
                    {
                        Id = r.GetInt64(0),
                        Name = r.IsDBNull(1) ? string.Empty : r.GetString(1),
                        Category = (DeviceCategory)r.GetInt64(2),
                        DriverType = r.IsDBNull(3) ? string.Empty : r.GetString(3),
                        Address = r.IsDBNull(4) ? string.Empty : r.GetString(4),
                        Enabled = r.GetInt64(5) != 0,
                        Simulated = r.GetInt64(6) != 0,
                        Parameters = r.IsDBNull(7) ? "{}" : r.GetString(7),
                        Remark = r.IsDBNull(8) ? string.Empty : r.GetString(8)
                    });
                }
            }
            return list;
        }

        public void Save(DeviceConfig config)
        {
            using (var conn = _db.Open())
            {
                if (config.Id <= 0)
                {
                    using (var cmd = new SQLiteCommand(@"INSERT INTO Devices(Name,Category,DriverType,Address,Enabled,Simulated,Parameters,Remark)
VALUES(@Name,@Category,@DriverType,@Address,@Enabled,@Simulated,@Parameters,@Remark); SELECT last_insert_rowid();", conn))
                    {
                        Bind(cmd, config);
                        config.Id = (long)cmd.ExecuteScalar();
                    }
                }
                else
                {
                    using (var cmd = new SQLiteCommand(@"UPDATE Devices SET Name=@Name,Category=@Category,DriverType=@DriverType,Address=@Address,
Enabled=@Enabled,Simulated=@Simulated,Parameters=@Parameters,Remark=@Remark WHERE Id=@Id", conn))
                    {
                        Bind(cmd, config);
                        cmd.Parameters.AddWithValue("@Id", config.Id);
                        cmd.ExecuteNonQuery();
                    }
                }
            }
        }

        public void Delete(long id)
        {
            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand("DELETE FROM Devices WHERE Id=@id", conn))
            {
                cmd.Parameters.AddWithValue("@id", id);
                cmd.ExecuteNonQuery();
            }
        }

        private static void Bind(SQLiteCommand cmd, DeviceConfig config)
        {
            cmd.Parameters.AddWithValue("@Name", config.Name ?? string.Empty);
            cmd.Parameters.AddWithValue("@Category", (int)config.Category);
            cmd.Parameters.AddWithValue("@DriverType", config.DriverType ?? string.Empty);
            cmd.Parameters.AddWithValue("@Address", config.Address ?? string.Empty);
            cmd.Parameters.AddWithValue("@Enabled", config.Enabled ? 1 : 0);
            cmd.Parameters.AddWithValue("@Simulated", config.Simulated ? 1 : 0);
            cmd.Parameters.AddWithValue("@Parameters", config.Parameters ?? "{}");
            cmd.Parameters.AddWithValue("@Remark", config.Remark ?? string.Empty);
        }
    }
}
