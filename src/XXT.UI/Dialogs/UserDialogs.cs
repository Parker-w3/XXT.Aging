using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Domain;

namespace XXT.UI.Dialogs
{
    /// <summary>用户新增/编辑对话框（界面布局见 UserEditDialog.Designer.cs，可在设计器中编辑）。</summary>
    public partial class UserEditDialog : Form
    {
        private User _existing;

        public UserEditDialog()
        {
            InitializeComponent();
            Ui.ApplyIcon(this);
            Ui.ApplyLogo(_picIcon);
            LocalizationUi.Apply(this);
            WireEvents();
        }

        public UserEditDialog(User existing) : this()
        {
            _existing = existing;
            LoadData();
        }

        public string UserName { get; private set; }
        public string DisplayName { get; private set; }
        public UserRole Role { get; private set; }
        public bool IsEnabled { get; private set; }
        public string Password { get; private set; }

        private void WireEvents()
        {
            chromeButton1.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            uIButton1.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            uIButton2.Click += delegate { Save(); };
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
                Text = Localization.T("新增用户", "Add User");
                uILabel1.Text = Text;
                _cmbRole.SelectedIndex = 0;
                _swEnabled.Active = true;
                uILabel6.Visible = true;
                _txtPassword.Visible = true;
            }
            else
            {
                Text = Localization.T("编辑用户", "Edit User");
                uILabel1.Text = Text;
                _txtUserName.Text = _existing.UserName;
                _txtUserName.ReadOnly = true;
                _txtDisplayName.Text = _existing.DisplayName;
                _cmbRole.SelectedIndex = Math.Max(0, Math.Min(2, (int)_existing.Role));
                _swEnabled.Active = _existing.Enabled;
                uILabel6.Visible = false;
                _txtPassword.Visible = false;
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

    /// <summary>重置密码对话框（界面布局见 PasswordDialog.Designer.cs，可在设计器中编辑）。</summary>
    public partial class PasswordDialog : Form
    {
        private readonly string _targetName;

        public PasswordDialog()
        {
            InitializeComponent();
            Ui.ApplyIcon(this);
            Ui.ApplyLogo(_picIcon);
            LocalizationUi.Apply(this);
            WireEvents();
        }

        public PasswordDialog(string targetName) : this()
        {
            _targetName = targetName ?? string.Empty;
            Text = Localization.T("重置密码 - ", "Reset Password - ") + _targetName;
            uILabel1.Text = Text;
        }

        public string Password { get; private set; }

        private void WireEvents()
        {
            chromeButton1.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            uIButton1.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            uIButton2.Click += delegate
            {
                if ((_txtPassword.Text ?? string.Empty).Length < 4)
                {
                    Ui.Error(this, "新密码至少 4 位。");
                    return;
                }
                Password = _txtPassword.Text;
                DialogResult = DialogResult.OK;
                Close();
            };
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
            Resize += delegate { Region = null; };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _txtPassword.Focus();
        }
    }
}
