using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Application;
using XXT.Domain;

namespace XXT.UI.Forms
{
    public partial class LoginForm : Form
    {
        private readonly AuthService _auth;
        private readonly SettingsService _settings;

        public LoginForm()
        {
            InitializeComponent();
            WireEvents();
        }

        public LoginForm(AuthService auth, SettingsService settings) : this()
        {
            _auth = auth;
            _settings = settings;
            DoubleBuffered = true;
        }

        public User AuthenticatedUser { get; private set; }

        private void WireEvents()
        {
            _btnClose.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            uILabel1.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) Native.DragWindow(this, this, e);
            };
            _titleStrip.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) Native.DragWindow(this, this, e);
            };
            _brand.MouseDown += delegate(object s, MouseEventArgs e) { Native.DragWindow(this, _brand, e); };
            _btnLogin.Click += OnLoginClick;
            KeyDown += OnFormKeyDown;
            MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && e.Y < 34) Native.DragWindow(this, this, e);
            };
            Paint += OnFormPaint;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            _txtPassword.SelectAll();
            _txtPassword.Focus();
        }

        private void OnFormPaint(object sender, PaintEventArgs e)
        {
            using (var pen = new Pen(Color.FromArgb(104, 116, 126), 1f))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                DoLogin();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }
        }

        private void OnLoginClick(object sender, EventArgs e)
        {
            DoLogin();
        }

        private void DoLogin()
        {
            var user = _auth.ValidateLogin(_txtUser.Text, _txtPassword.Text, out string error);
            if (user == null)
            {
                _lblError.Text = error ?? "登录失败";
                _txtPassword.Focus();
                _txtPassword.SelectAll();
                return;
            }
            AuthenticatedUser = user;
            DialogResult = DialogResult.OK;
            Close();
        }

        /// <summary>左侧品牌区：石墨底色 + 细网格 + 系统信息（工业面板风格）。</summary>

    }
}
