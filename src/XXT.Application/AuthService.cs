using System;
using System.Collections.Generic;
using System.Linq;
using XXT.Domain;
using XXT.Infrastructure;

namespace XXT.Application
{
    /// <summary>用户认证与账号管理。</summary>
    public class AuthService
    {
        private readonly IUserRepository _users;

        public AuthService(IUserRepository users)
        {
            _users = users;
        }

        public IList<User> GetAll()
        {
            return _users.GetAll();
        }

        public User ValidateLogin(string userName, string password, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(userName)) { error = "请输入用户名"; return null; }
            var user = _users.GetByName(userName.Trim());
            if (user == null || !PasswordHasher.Verify(password ?? string.Empty, user.PasswordHash))
            {
                error = "用户名或密码错误";
                Logger.Warn("登录失败: " + userName);
                return null;
            }
            if (!user.Enabled)
            {
                error = "该账号已被停用，请联系管理员";
                return null;
            }
            user.LastLoginAt = DateTime.Now;
            _users.Update(user);
            Logger.Info("用户登录成功: " + user.UserName + " (" + DisplayNames.Of(user.Role) + ")");
            return user;
        }

        public long CreateUser(string userName, string displayName, string password, UserRole role, out string error)
        {
            error = null;
            userName = (userName ?? string.Empty).Trim();
            if (userName.Length < 2) { error = "用户名至少 2 个字符"; return 0; }
            if (string.IsNullOrWhiteSpace(password) || password.Length < 4) { error = "密码至少 4 位"; return 0; }
            if (_users.GetByName(userName) != null) { error = "用户名已存在"; return 0; }

            var user = new User
            {
                UserName = userName,
                DisplayName = string.IsNullOrWhiteSpace(displayName) ? userName : displayName.Trim(),
                PasswordHash = PasswordHasher.Hash(password),
                Role = role,
                Enabled = true,
                CreatedAt = DateTime.Now
            };
            var id = _users.Add(user);
            Logger.Info("新增用户: " + userName + " (" + DisplayNames.Of(role) + ")");
            return id;
        }

        public bool UpdateUser(User user, out string error)
        {
            error = null;
            if (user == null) { error = "用户不存在"; return false; }
            if (string.IsNullOrWhiteSpace(user.DisplayName)) user.DisplayName = user.UserName;
            var existing = _users.GetByName(user.UserName);
            if (existing != null && existing.Id != user.Id) { error = "用户名已存在"; return false; }
            _users.Update(user);
            return true;
        }

        public bool ResetPassword(long userId, string newPassword, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 4) { error = "密码至少 4 位"; return false; }
            var user = _users.GetById(userId);
            if (user == null) { error = "用户不存在"; return false; }
            user.PasswordHash = PasswordHasher.Hash(newPassword);
            _users.Update(user);
            Logger.Info("重置用户密码: " + user.UserName);
            return true;
        }

        public bool ChangePassword(long userId, string oldPassword, string newPassword, out string error)
        {
            error = null;
            var user = _users.GetById(userId);
            if (user == null) { error = "用户不存在"; return false; }
            if (!PasswordHasher.Verify(oldPassword ?? string.Empty, user.PasswordHash)) { error = "原密码不正确"; return false; }
            if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 4) { error = "新密码至少 4 位"; return false; }
            user.PasswordHash = PasswordHasher.Hash(newPassword);
            _users.Update(user);
            return true;
        }

        public static bool HasPermission(User user, UserRole required)
        {
            return user != null && user.Role >= required;
        }
    }
}
