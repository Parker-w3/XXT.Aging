using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Application;
using XXT.Domain;

namespace XXT.UI.Forms
{
    public class LoginForm : Form
    {
        private readonly AuthService _auth;
        private readonly SettingsService _settings;
        private UITextBox _txtUser;
        private UITextBox _txtPassword;
        private UIButton _btnLogin;
        private UILabel _lblError;
        private Panel _brand;
        private Panel _titleStrip;
        private ChromeButton _btnClose;

        public LoginForm(AuthService auth, SettingsService settings)
        {
            _auth = auth;
            _settings = settings;
            BuildUi();
        }

        public User AuthenticatedUser { get; private set; }

        private void BuildUi()
        {
            Text = "XXT 老化测试系统 - 登录";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(900, 544);
            BackColor = Theme.Bg;
            KeyPreview = true;
            DoubleBuffered = true;
            Font = Theme.Font(9.5f);

            // 顶部深色标题条
            _titleStrip = new Panel { BackColor = Theme.Chrome, Location = new Point(0, 0), Size = new Size(900, 34) };
            var lblStrip = new UILabel
            {
                AutoSize = false,
                BackColor = Theme.Chrome,
                Font = Theme.Font(8.8f, FontStyle.Bold),
                ForeColor = Theme.ChromeText,
                Text = "XXT 老化测试系统 · 用户登录",
                TextAlign = ContentAlignment.MiddleLeft,
                StyleCustomMode = true
            };
            lblStrip.SetBounds(12, 0, 360, 34);
            lblStrip.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) Native.DragWindow(this, this, e);
            };
            _titleStrip.Controls.Add(lblStrip);
            _titleStrip.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) Native.DragWindow(this, this, e);
            };
            Controls.Add(_titleStrip);

            _btnClose = new ChromeButton { Kind = ChromeButtonKind.Close, Location = new Point(856, 0), Size = new Size(44, 34) };
            _btnClose.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_btnClose);
            _btnClose.BringToFront();

            // 左侧品牌区（石墨底 + 细网格）
            _brand = new BrandPanel { Location = new Point(0, 34), Size = new Size(360, 510) };
            _brand.MouseDown += delegate(object s, MouseEventArgs e) { Native.DragWindow(this, _brand, e); };
            Controls.Add(_brand);

            // 右侧登录卡片
            var card = new RoundedPanel
            {
                Location = new Point(400, 74),
                Size = new Size(460, 404),
                Radius = 2,
                FillColor = Color.White,
                BorderColor = Theme.BorderStrong,
                Accent = Theme.Primary
            };
            Controls.Add(card);

            var lblWelcome = Ui.Label("用户登录", 15f, Theme.Text, true);
            lblWelcome.Location = new Point(32, 26);
            card.Controls.Add(lblWelcome);

            var lblSub = Ui.Label("请输入账号与密码进入系统", 8.6f, Theme.Muted);
            lblSub.Location = new Point(32, 56);
            card.Controls.Add(lblSub);

            var divider = new Panel { BackColor = Theme.Border, Location = new Point(32, 84), Size = new Size(396, 1) };
            card.Controls.Add(divider);

            var lblUser = Ui.Label("用户名", 9f, Theme.Text, true);
            lblUser.Location = new Point(32, 100);
            card.Controls.Add(lblUser);

            _txtUser = Ui.TextBox(396, "请输入用户名", 38);
            _txtUser.Location = new Point(32, 122);
            _txtUser.Font = Theme.Font(10f);
            _txtUser.Text = "admin";
            card.Controls.Add(_txtUser);

            var lblPwd = Ui.Label("密码", 9f, Theme.Text, true);
            lblPwd.Location = new Point(32, 176);
            card.Controls.Add(lblPwd);

            _txtPassword = Ui.TextBox(396, "请输入密码", 38);
            _txtPassword.Location = new Point(32, 198);
            _txtPassword.Font = Theme.Font(10f);
            _txtPassword.PasswordChar = '●';
            _txtPassword.Text = "123456";
            card.Controls.Add(_txtPassword);

            _lblError = Ui.Label(string.Empty, 8.8f, Theme.Danger);
            _lblError.Location = new Point(32, 244);
            _lblError.Text = " ";
            card.Controls.Add(_lblError);

            _btnLogin = Ui.Button("登  录", Theme.Primary, 396, 42, OnLoginClick);
            _btnLogin.Location = new Point(32, 270);
            _btnLogin.Font = Theme.Font(10.5f, FontStyle.Bold);
            card.Controls.Add(_btnLogin);

            var lblHint = Ui.Label("演示账号：admin / engineer / operator（初始密码 123456）", 8.2f, Theme.Muted);
            lblHint.Location = new Point(32, 328);
            card.Controls.Add(lblHint);

            var lblHint2 = Ui.Label("不同角色可见菜单不同：管理员可进入用户权限与系统设置。", 8.2f, Theme.LightText);
            lblHint2.Location = new Point(32, 350);
            card.Controls.Add(lblHint2);

            var lblFooter = Ui.Label("© 2026 XXT · 工业老化测试系统 v1.0.0", 8f, Theme.LightText);
            lblFooter.Location = new Point(400, 492);
            Controls.Add(lblFooter);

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
        private class BrandPanel : Panel
        {
            public BrandPanel()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Theme.Chrome;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                int w = Width, h = Height;

                using (var bg = new SolidBrush(Color.FromArgb(36, 45, 52)))
                {
                    g.FillRectangle(bg, ClientRectangle);
                }
                // 细网格
                using (var gridPen = new Pen(Color.FromArgb(46, 57, 66), 1f))
                {
                    for (var x = 0; x < w; x += 24) g.DrawLine(gridPen, x, 0, x, h);
                    for (var y = 0; y < h; y += 24) g.DrawLine(gridPen, 0, y, w, y);
                }
                // 顶部强调线
                using (var accent = new SolidBrush(Theme.Primary))
                {
                    g.FillRectangle(accent, 0, 0, w, 3);
                }

                // 方形 Logo
                var logo = new Rectangle(38, 46, 42, 42);
                using (var fill = new SolidBrush(Theme.Primary))
                {
                    g.FillRectangle(fill, logo);
                }
                using (var frame = new Pen(Color.FromArgb(120, 170, 200), 1f))
                {
                    g.DrawRectangle(frame, logo.X + 4, logo.Y + 4, logo.Width - 8, logo.Height - 8);
                }
                using (var font = Theme.Mono(17f, FontStyle.Bold))
                using (var brush = new SolidBrush(Color.White))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString("X", font, brush, logo, sf);
                }
                using (var font = Theme.Mono(10f, FontStyle.Bold))
                using (var brush = new SolidBrush(Theme.ChromeText))
                {
                    g.DrawString("XXT AGING", font, brush, 94, 52);
                }
                using (var font = Theme.Mono(7.2f))
                using (var brush = new SolidBrush(Theme.ChromeMuted))
                {
                    g.DrawString("INDUSTRIAL TEST SYSTEM", font, brush, 95, 72);
                }

                // 主标题
                using (var font = Theme.Font(19f, FontStyle.Bold))
                using (var brush = new SolidBrush(Color.White))
                {
                    g.DrawString("工业老化测试系统", font, brush, 38, 148);
                }
                using (var font = Theme.Font(9.2f))
                using (var brush = new SolidBrush(Color.FromArgb(170, 182, 192)))
                {
                    g.DrawString("多通道监控 · 配方化流程 · 设备可插拔", font, brush, 40, 190);
                }
                using (var pen = new Pen(Color.FromArgb(74, 88, 98), 1f))
                {
                    g.DrawLine(pen, 38, 226, w - 38, 226);
                }

                // 系统信息（等宽字体，终端风格）
                var rows = new[]
                {
                    new[] { "系统版本", "v1.0.0" },
                    new[] { "通讯模式", "模拟 / 现场设备" },
                    new[] { "数据存储", "SQLite 本地单机" },
                    new[] { "MES 协议", "REST / SOAP / Sajet" }
                };
                using (var keyFont = Theme.Font(8.6f))
                using (var valFont = Theme.Mono(8.6f))
                using (var keyBrush = new SolidBrush(Color.FromArgb(138, 152, 164)))
                using (var valBrush = new SolidBrush(Color.FromArgb(214, 224, 232)))
                {
                    for (var i = 0; i < rows.Length; i++)
                    {
                        var y = 250 + i * 30;
                        g.DrawString(rows[i][0], keyFont, keyBrush, 40, y);
                        g.DrawString(rows[i][1], valFont, valBrush, 118, y + 1);
                        using (var sep = new Pen(Color.FromArgb(52, 64, 74), 1f))
                        {
                            g.DrawLine(sep, 40, y + 22, w - 40, y + 22);
                        }
                    }
                }

                // 底部状态
                using (var led = new SolidBrush(Theme.Success))
                {
                    g.FillRectangle(led, 40, h - 44, 6, 6);
                }
                using (var font = Theme.Font(8f))
                using (var brush = new SolidBrush(Color.FromArgb(150, 164, 176)))
                {
                    g.DrawString("系统就绪 · 等待用户登录", font, brush, 54, h - 48);
                }
                using (var font = Theme.Mono(7.6f))
                using (var brush = new SolidBrush(Color.FromArgb(112, 126, 138)))
                {
                    g.DrawString("XXT AGING TEST SYSTEM  BUILD 1.0.0", font, brush, 40, h - 24);
                }
            }
        }
    }
}
