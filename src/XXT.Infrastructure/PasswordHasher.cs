using System;
using System.Security.Cryptography;

namespace XXT.Infrastructure
{
    /// <summary>PBKDF2 密码散列，数据库中不保存明文口令。</summary>
    public static class PasswordHasher
    {
        private const int Iterations = 60000;
        private const int SaltSize = 16;
        private const int HashSize = 32;

        public static string Hash(string password)
        {
            if (password == null) password = string.Empty;
            var salt = new byte[SaltSize];
            using (var rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(salt);
            }
            var hash = Derive(password, salt, Iterations, HashSize);
            return string.Format("v1.{0}.{1}.{2}", Iterations, Convert.ToBase64String(salt), Convert.ToBase64String(hash));
        }

        public static bool Verify(string password, string stored)
        {
            if (string.IsNullOrEmpty(stored)) return false;
            try
            {
                var parts = stored.Split('.');
                if (parts.Length != 4 || parts[0] != "v1") return false;
                var iterations = int.Parse(parts[1]);
                var salt = Convert.FromBase64String(parts[2]);
                var expected = Convert.FromBase64String(parts[3]);
                var actual = Derive(password ?? string.Empty, salt, iterations, expected.Length);
                // 定长比较，避免短路泄露时间信息
                var diff = 0;
                for (var i = 0; i < expected.Length; i++) diff |= expected[i] ^ actual[i];
                return diff == 0;
            }
            catch
            {
                return false;
            }
        }

        private static byte[] Derive(string password, byte[] salt, int iterations, int size)
        {
            using (var pbkdf2 = new Rfc2898DeriveBytes(password, salt, iterations))
            {
                return pbkdf2.GetBytes(size);
            }
        }
    }
}
