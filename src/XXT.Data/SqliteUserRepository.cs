using System.Collections.Generic;
using System.Data.SQLite;
using XXT.Domain;

namespace XXT.Data
{
    public class SqliteUserRepository : IUserRepository
    {
        private readonly Db _db;

        public SqliteUserRepository(Db db)
        {
            _db = db;
        }

        public IList<User> GetAll()
        {
            var list = new List<User>();
            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand("SELECT * FROM Users ORDER BY Id", conn))
            using (var r = cmd.ExecuteReader())
            {
                while (r.Read()) list.Add(Map(r));
            }
            return list;
        }

        public User GetById(long id)
        {
            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand("SELECT * FROM Users WHERE Id=@id", conn))
            {
                cmd.Parameters.AddWithValue("@id", id);
                using (var r = cmd.ExecuteReader())
                {
                    return r.Read() ? Map(r) : null;
                }
            }
        }

        public User GetByName(string userName)
        {
            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand("SELECT * FROM Users WHERE UserName=@u", conn))
            {
                cmd.Parameters.AddWithValue("@u", userName ?? string.Empty);
                using (var r = cmd.ExecuteReader())
                {
                    return r.Read() ? Map(r) : null;
                }
            }
        }

        public long Add(User user)
        {
            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand(@"INSERT INTO Users(UserName,DisplayName,PasswordHash,Role,Enabled,CreatedAt,LastLoginAt)
VALUES(@UserName,@DisplayName,@PasswordHash,@Role,@Enabled,@CreatedAt,@LastLoginAt); SELECT last_insert_rowid();", conn))
            {
                Bind(cmd, user);
                user.Id = (long)cmd.ExecuteScalar();
                return user.Id;
            }
        }

        public void Update(User user)
        {
            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand(@"UPDATE Users SET UserName=@UserName,DisplayName=@DisplayName,PasswordHash=@PasswordHash,
Role=@Role,Enabled=@Enabled,CreatedAt=@CreatedAt,LastLoginAt=@LastLoginAt WHERE Id=@Id", conn))
            {
                Bind(cmd, user);
                cmd.Parameters.AddWithValue("@Id", user.Id);
                cmd.ExecuteNonQuery();
            }
        }

        public void Delete(long id)
        {
            using (var conn = _db.Open())
            using (var cmd = new SQLiteCommand("DELETE FROM Users WHERE Id=@id", conn))
            {
                cmd.Parameters.AddWithValue("@id", id);
                cmd.ExecuteNonQuery();
            }
        }

        private static void Bind(SQLiteCommand cmd, User user)
        {
            cmd.Parameters.AddWithValue("@UserName", user.UserName ?? string.Empty);
            cmd.Parameters.AddWithValue("@DisplayName", user.DisplayName ?? string.Empty);
            cmd.Parameters.AddWithValue("@PasswordHash", user.PasswordHash ?? string.Empty);
            cmd.Parameters.AddWithValue("@Role", (int)user.Role);
            cmd.Parameters.AddWithValue("@Enabled", user.Enabled ? 1 : 0);
            cmd.Parameters.AddWithValue("@CreatedAt", DateUtil.ToDb(user.CreatedAt));
            cmd.Parameters.AddWithValue("@LastLoginAt", DateUtil.ToDb(user.LastLoginAt));
        }

        private static User Map(SQLiteDataReader r)
        {
            return new User
            {
                Id = r.GetInt64(0),
                UserName = r.GetString(1),
                DisplayName = r.IsDBNull(2) ? string.Empty : r.GetString(2),
                PasswordHash = r.IsDBNull(3) ? string.Empty : r.GetString(3),
                Role = (UserRole)r.GetInt64(4),
                Enabled = r.GetInt64(5) != 0,
                CreatedAt = DateUtil.FromDb(r.IsDBNull(6) ? null : r.GetString(6)),
                LastLoginAt = DateUtil.FromDbNullable(r.IsDBNull(7) ? null : r.GetString(7))
            };
        }
    }
}
