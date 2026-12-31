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
            Ui.ApplyIcon(this);
            Ui.ApplyLogo(_picIcon);
            WireEvents();
            ApplyLanguage();
        }

        public LoginForm(AuthService auth, SettingsService settings) : this()
        {
            _auth = auth;
            _settings = settings;
            Localization.Language = settings.Get("Language", "zh");
            ApplyLanguage();
            DoubleBuffered = true;
        }

        /// <summary>登录界面中英文文本切换（标题、标签、水印、按钮）。</summary>
        private void ApplyLanguage()
        {
            Text = Localization.T("XXT 老化测试系统 - 登录");
            uILabel1.Text = Localization.T("XXT 老化测试系统 · 用户登录");
            uILabel2.Text = Localization.T("用户登录");
            uILabel4.Text = Localization.T("用户名");
            uILabel5.Text = Localization.T("密码");
            _txtUser.Watermark = Localization.T("请输入用户名");
            _txtPassword.Watermark = Localization.T("请输入密码");
            _btnLogin.Text = Localization.T("登  录");
            _lblLang.Text = Localization.IsEnglish ? "中文" : "EN";
            if (_lblError != null) _lblError.Text = " ";
            if (_brand != null) _brand.Invalidate();
        }

        private void ToggleLanguage()
        {
            var lang = Localization.IsEnglish ? "zh" : "en";
            Localization.Language = lang;
            try { if (_settings != null) _settings.Set("Language", lang); } catch { }
            ApplyLanguage();
            _txtPassword.Focus();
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
            _lblLang.Click += delegate { ToggleLanguage(); };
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
                _lblError.Text = Localization.Tr(error ?? "登录失败");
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
