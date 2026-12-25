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

    public class UserPage : UserControl, IPageActivated
    {
        private readonly AppServices _services;
        private readonly User _currentUser;
        private Panel _toolbar;
        private RoundedPanel _gridCard;
        private UIDataGridView _grid;
        private UILabel _lblCount;
        private BindingList<UserRow> _rows;

        public UserPage(AppServices services, User currentUser)
        {
            _services = services;
            _currentUser = currentUser;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            BuildUi();
        }

        private void BuildUi()
        {
            _toolbar = new Panel { BackColor = Theme.Bg };
            Controls.Add(_toolbar);

            var btnAdd = Ui.Button("新增用户", Theme.Primary, 98, 36, delegate { AddUser(); });
            btnAdd.Location = new Point(0, 2);
            _toolbar.Controls.Add(btnAdd);

            var btnEdit = Ui.GhostButton("编辑", Theme.Primary, 82, 36, delegate { EditUser(); });
            btnEdit.Location = new Point(108, 2);
            _toolbar.Controls.Add(btnEdit);

            var btnReset = Ui.GhostButton("重置密码", Theme.Warning, 98, 36, delegate { ResetPassword(); });
            btnReset.Location = new Point(200, 2);
            _toolbar.Controls.Add(btnReset);

            var btnToggle = Ui.GhostButton("启用 / 停用", Theme.Muted, 108, 36, delegate { ToggleEnabled(); });
            btnToggle.Location = new Point(308, 2);
            _toolbar.Controls.Add(btnToggle);

            _lblCount = new UILabel { AutoSize = false, Font = Theme.Font(8.8f), ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleRight, StyleCustomMode = true };
            _toolbar.Controls.Add(_lblCount);

            _gridCard = new RoundedPanel { Padding = new Padding(8, 6, 8, 8) };
            Controls.Add(_gridCard);

            _grid = new UIDataGridView { Dock = DockStyle.Fill };
            Ui.StyleGrid(_grid);
            Ui.AddColumns(_grid, new[]
            {
                new ColSpec { Header = "用户名", Property = "UserName", Weight = 120, Bold = true },
                new ColSpec { Header = "显示名", Property = "DisplayName", Weight = 120 },
                new ColSpec { Header = "角色", Property = "RoleText", Weight = 80 },
                new ColSpec { Header = "状态", Property = "EnabledText", Weight = 66 },
                new ColSpec { Header = "创建时间", Property = "CreatedAtText", Weight = 150 },
                new ColSpec { Header = "最近登录", Property = "LastLoginText", Weight = 150 }
            });
            _grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) EditUser(); };
            _gridCard.Controls.Add(_grid);
            _built = true;
        }

        private bool _built;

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
            _lblCount.Text = "共 " + users.Count + " 个账号";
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
