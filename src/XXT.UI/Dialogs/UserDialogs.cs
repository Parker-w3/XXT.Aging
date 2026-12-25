using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Domain;

namespace XXT.UI.Dialogs
{
    /// <summary>用户新增/编辑对话框。</summary>
    public class UserEditDialog : Form
    {
        private readonly User _existing;
        private UITextBox _txtUserName;
        private UITextBox _txtDisplayName;
        private UIComboBox _cmbRole;
        private UITextBox _txtPassword;
        private UILabel _lblPasswordHint;
        private UISwitch _swEnabled;

        public UserEditDialog(User existing)
        {
            _existing = existing;
            BuildUi();
            LoadData();
        }

        public string UserName { get; private set; }
        public string DisplayName { get; private set; }
        public UserRole Role { get; private set; }
        public bool IsEnabled { get; private set; }
        public string Password { get; private set; }

        private void BuildUi()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(460, 412);
            BackColor = Color.White;
            Font = Theme.Font(9.5f);
            DoubleBuffered = true;
            KeyPreview = true;
            Text = _existing == null ? "新增用户" : "编辑用户";

            var lblTitle = Ui.Label(_existing == null ? "新增用户" : "编辑用户", 9.8f, Theme.ChromeText, true);
            lblTitle.AutoSize = false;
            lblTitle.BackColor = Theme.Chrome;
            lblTitle.TextAlign = ContentAlignment.MiddleLeft;
            lblTitle.SetBounds(16, 0, 320, 34);
            Controls.Add(lblTitle);

            var btnClose = new ChromeButton { Kind = ChromeButtonKind.Close, Location = new Point(460 - 44, 0), Size = new Size(44, 34) };
            btnClose.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(btnClose);

            AddLabel("用户名", 22, 66);
            _txtUserName = Ui.TextBox(198, "登录账号", 36);
            _txtUserName.Location = new Point(22, 88);
            Controls.Add(_txtUserName);

            AddLabel("显示名", 232, 66);
            _txtDisplayName = Ui.TextBox(206, "例如：张工", 36);
            _txtDisplayName.Location = new Point(232, 88);
            Controls.Add(_txtDisplayName);

            AddLabel("角色", 22, 138);
            _cmbRole = Ui.Combo(198, new[] { "操作员", "工程师", "管理员" }, 36);
            _cmbRole.Location = new Point(22, 160);
            Controls.Add(_cmbRole);

            var lblEnabled = Ui.Label("启用账号", 9f, Theme.Text, true);
            lblEnabled.Location = new Point(240, 148);
            Controls.Add(lblEnabled);
            _swEnabled = Ui.Switch(true);
            _swEnabled.Location = new Point(240, 170);
            Controls.Add(_swEnabled);

            AddLabel("初始密码", 22, 212);
            _txtPassword = Ui.TextBox(416, "至少 4 位", 36);
            _txtPassword.Location = new Point(22, 234);
            _txtPassword.PasswordChar = '●';
            Controls.Add(_txtPassword);

            _lblPasswordHint = Ui.Label("编辑账号时密码保持不变；如需修改，请在列表中点击「重置密码」。", 8.2f, Theme.Muted);
            _lblPasswordHint.Location = new Point(24, 244);
            _lblPasswordHint.Visible = false;
            Controls.Add(_lblPasswordHint);

            var btnCancel = Ui.GhostButton("取消", Theme.Muted, 100, 42, delegate { DialogResult = DialogResult.Cancel; Close(); });
            btnCancel.Location = new Point(224, 342);
            Controls.Add(btnCancel);

            var btnSave = Ui.Button("保存", Theme.Primary, 98, 42, delegate { Save(); });
            btnSave.Location = new Point(334, 342);
            Controls.Add(btnSave);

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            };
            MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && e.Y < 56 && e.X < Width - 60) Native.DragWindow(this, this, e);
            };
            Paint += delegate(object s, PaintEventArgs e)
            {
                var g = e.Graphics;
                using (var chrome = new SolidBrush(Theme.Chrome))
                {
                    g.FillRectangle(chrome, 0, 0, Width, 34);
                }
                using (var accent = new Pen(Theme.Primary, 2f))
                {
                    g.DrawLine(accent, 0, 34, Width, 34);
                }
                using (var pen = new Pen(Theme.BorderStrong, 1f))
                {
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                }
            };
            Resize += delegate { ApplyRegion(); };
        }

        private void AddLabel(string text, int x, int y)
        {
            var label = Ui.Label(text, 9f, Theme.Text, true);
            label.Location = new Point(x, y);
            Controls.Add(label);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyRegion();
        }

        private void ApplyRegion()
        {
            if (Width <= 0 || Height <= 0) return;
            Region = null;
        }

        private void LoadData()
        {
            if (_existing == null)
            {
                _cmbRole.SelectedIndex = 0;
                _swEnabled.Active = true;
                _lblPasswordHint.Visible = false;
                _txtPassword.Visible = true;
            }
            else
            {
                _txtUserName.Text = _existing.UserName;
                _txtUserName.ReadOnly = true;
                _txtDisplayName.Text = _existing.DisplayName;
                _cmbRole.SelectedIndex = Math.Max(0, Math.Min(2, (int)_existing.Role));
                _swEnabled.Active = _existing.Enabled;
                _txtPassword.Visible = false;
                _lblPasswordHint.Visible = true;
            }
        }

        private void Save()
        {
            var userName = (_txtUserName.Text ?? string.Empty).Trim();
            if (userName.Length < 2) { Ui.Error(this, "用户名至少 2 个字符。"); return; }
            if (string.IsNullOrWhiteSpace(_txtDisplayName.Text)) { Ui.Error(this, "请填写显示名。"); return; }
            if (_existing == null && (_txtPassword.Text ?? string.Empty).Length < 4)
            {
                Ui.Error(this, "初始密码至少 4 位。");
                return;
            }
            UserName = userName;
            DisplayName = _txtDisplayName.Text.Trim();
            Role = (UserRole)_cmbRole.SelectedIndex;
            IsEnabled = _swEnabled.Active;
            Password = _txtPassword.Text;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    /// <summary>重置密码对话框。</summary>
    public class PasswordDialog : Form
    {
        private readonly string _targetName;
        private UITextBox _txtPassword;

        public PasswordDialog(string targetName)
        {
            _targetName = targetName;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(400, 252);
            BackColor = Color.White;
            Font = Theme.Font(9.5f);
            DoubleBuffered = true;
            KeyPreview = true;

            var lblTitle = Ui.Label("重置密码 - " + targetName, 9.8f, Theme.ChromeText, true);
            lblTitle.AutoSize = false;
            lblTitle.BackColor = Theme.Chrome;
            lblTitle.TextAlign = ContentAlignment.MiddleLeft;
            lblTitle.SetBounds(16, 0, 290, 34);
            Controls.Add(lblTitle);

            var btnClose = new ChromeButton { Kind = ChromeButtonKind.Close, Location = new Point(400 - 44, 0), Size = new Size(44, 34) };
            btnClose.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(btnClose);

            var lblPwd = Ui.Label("新密码", 9f, Theme.Text, true);
            lblPwd.Location = new Point(22, 76);
            Controls.Add(lblPwd);

            _txtPassword = Ui.TextBox(356, "至少 4 位", 36);
            _txtPassword.Location = new Point(22, 100);
            _txtPassword.PasswordChar = '●';
            Controls.Add(_txtPassword);

            var btnCancel = Ui.GhostButton("取消", Theme.Muted, 90, 40, delegate { DialogResult = DialogResult.Cancel; Close(); });
            btnCancel.Location = new Point(194, 170);
            Controls.Add(btnCancel);

            var btnOk = Ui.Button("确定", Theme.Primary, 94, 40, delegate
            {
                if ((_txtPassword.Text ?? string.Empty).Length < 4)
                {
                    Ui.Error(this, "新密码至少 4 位。");
                    return;
                }
                Password = _txtPassword.Text;
                DialogResult = DialogResult.OK;
                Close();
            });
            btnOk.Location = new Point(290, 170);
            Controls.Add(btnOk);

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            };
            MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && e.Y < 56 && e.X < Width - 60) Native.DragWindow(this, this, e);
            };
            Paint += delegate(object s, PaintEventArgs e)
            {
                var g = e.Graphics;
                using (var chrome = new SolidBrush(Theme.Chrome))
                {
                    g.FillRectangle(chrome, 0, 0, Width, 34);
                }
                using (var accent = new Pen(Theme.Primary, 2f))
                {
                    g.DrawLine(accent, 0, 34, Width, 34);
                }
                using (var pen = new Pen(Theme.BorderStrong, 1f))
                {
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                }
            };
            Resize += delegate
            {
                Region = null;
            };
        }

        public string Password { get; private set; }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _txtPassword.Focus();
        }
    }
}
