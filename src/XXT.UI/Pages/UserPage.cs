using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Application;
using XXT.Domain;
using XXT.UI.Dialogs;
using XXT.UI.Forms;

namespace XXT.UI.Pages
{
    public class UserRow
    {
        public long Id { get; set; }
        public string UserName { get; set; }
        public string DisplayName { get; set; }
        public string RoleText { get; set; }
        public string EnabledText { get; set; }
        public string CreatedAtText { get; set; }
        public string LastLoginText { get; set; }
    }

    public partial class UserPage : UserControl, IPageActivated
    {
        private readonly AppServices _services;
        private readonly User _currentUser;
        private BindingList<UserRow> _rows;
        private bool _built;

        public UserPage()
        {
            InitializeComponent();
            LocalizationUi.Apply(this);
            WireEvents();
        }

        public UserPage(AppServices services, User currentUser) : this()
        {
            _services = services;
            _currentUser = currentUser;
            DoubleBuffered = true;
            _built = true;
        }

        private void WireEvents()
        {
            Ui.HookFitColumns(_grid);
            uIButton1.Click += delegate { AddUser(); };
            uIButton2.Click += delegate { EditUser(); };
            uIButton3.Click += delegate { ResetPassword(); };
            uIButton4.Click += delegate { ToggleEnabled(); };
            _grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) EditUser(); };
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (!_built) return;
            if (_toolbar == null) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            _toolbar.SetBounds(0, 0, w, 44);
            _gridCard.SetBounds(0, 50, w, Math.Max(100, h - 50));
            _lblCount.SetBounds(Math.Max(0, w - 230), 8, 220, 24);
        }

        public void OnActivated()
        {
            LoadData();
        }

        private void LoadData()
        {
            var users = _services.Auth.GetAll();
            _rows = new BindingList<UserRow>(users.Select(u => new UserRow
            {
                Id = u.Id,
                UserName = u.UserName,
                DisplayName = u.DisplayName,
                RoleText = DisplayNames.Of(u.Role),
                EnabledText = u.Enabled ? "启用" : "停用",
                CreatedAtText = u.CreatedAt == DateTime.MinValue ? "—" : u.CreatedAt.ToString("yyyy-MM-dd HH:mm"),
                LastLoginText = u.LastLoginAt.HasValue ? u.LastLoginAt.Value.ToString("yyyy-MM-dd HH:mm") : "从未登录"
            }).ToList());
            _grid.DataSource = _rows;
            _grid.ClearSelection();
            _lblCount.Text = Localization.Tr("共 " + users.Count + " 个账号");
        }

        private UserRow SelectedRow
        {
            get
            {
                if (_grid.CurrentRow == null) return null;
                return _grid.CurrentRow.DataBoundItem as UserRow;
            }
        }

        private void AddUser()
        {
            using (var dialog = new UserEditDialog(null))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string error;
                _services.Auth.CreateUser(dialog.UserName, dialog.DisplayName, dialog.Password, dialog.Role, out error);
                if (!string.IsNullOrEmpty(error))
                {
                    Ui.Error(this, error);
                    return;
                }
                LoadData();
            }
        }

        private void EditUser()
        {
            var row = SelectedRow;
            if (row == null)
            {
                Ui.Info(this, "请先选择要编辑的账号。");
                return;
            }
            var existing = _services.Auth.GetAll().FirstOrDefault(u => u.Id == row.Id);
            if (existing == null) return;
            using (var dialog = new UserEditDialog(existing))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (existing.Id == _currentUser.Id && !dialog.IsEnabled)
                {
                    Ui.Error(this, "不能停用当前登录的账号。");
                    return;
                }
                existing.DisplayName = dialog.DisplayName;
                existing.Role = dialog.Role;
                existing.Enabled = dialog.IsEnabled;
                string error;
                if (!_services.Auth.UpdateUser(existing, out error))
                {
                    Ui.Error(this, error ?? "保存失败");
                    return;
                }
                LoadData();
            }
        }

        private void ResetPassword()
        {
            var row = SelectedRow;
            if (row == null)
            {
                Ui.Info(this, "请先选择要重置密码的账号。");
                return;
            }
            using (var dialog = new PasswordDialog(row.UserName))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string error;
                if (!_services.Auth.ResetPassword(row.Id, dialog.Password, out error))
                {
                    Ui.Error(this, error ?? "重置失败");
                    return;
                }
                Ui.Info(this, "账号「" + row.UserName + "」密码已重置。");
            }
        }

        private void ToggleEnabled()
        {
            var row = SelectedRow;
            if (row == null)
            {
                Ui.Info(this, "请先选择账号。");
                return;
            }
            var existing = _services.Auth.GetAll().FirstOrDefault(u => u.Id == row.Id);
            if (existing == null) return;
            if (existing.Id == _currentUser.Id && existing.Enabled)
            {
                Ui.Error(this, "不能停用当前登录的账号。");
                return;
            }
            existing.Enabled = !existing.Enabled;
            string error;
            if (!_services.Auth.UpdateUser(existing, out error))
            {
                Ui.Error(this, error ?? "操作失败");
                return;
            }
            LoadData();
        }
    }
}
