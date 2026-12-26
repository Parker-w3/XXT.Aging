using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Application;
using XXT.Domain;
using XXT.UI.Pages;

namespace XXT.UI.Forms
{
    public interface IPageActivated
    {
        void OnActivated();
    }

    public partial class MainForm : Form
    {
        /// <summary>应用服务与系统设置。</summary>
        private readonly AppServices _services;
        private readonly User _user;
        private Timer _clockTimer;
        private MenuTab _activeTab;
        private readonly Dictionary<string, MenuTab> _tabs = new Dictionary<string, MenuTab>();
        private readonly Dictionary<string, UserControl> _pages = new Dictionary<string, UserControl>();
        private readonly Dictionary<string, PageMeta> _metas = new Dictionary<string, PageMeta>();
        private readonly List<string> _navOrder = new List<string>();
        private string _currentKey;

        /// <summary>离线截图等自动化场景下跳过退出确认框。</summary>
        public bool SuppressCloseConfirm { get; set; }
        /// <summary>离线截图等自动化场景下不自动全屏（保持快照窗口尺寸）。</summary>
        public bool SuppressInitialFullscreen { get; set; }

        private class PageMeta
        {
            public string Key;
            public string Title;
            public string Subtitle;
            public string Glyph;
            public UserRole MinRole;
        }

        public MainForm()
        {
            InitializeComponent();
            WireEvents();
            _clockTimer = new Timer { Interval = 1000 };
            _clockTimer.Tick += delegate { UpdateClock(); };
        }

        public MainForm(AppServices services, User user) : this()
        {
            _services = services;
            _user = user;
            DoubleBuffered = true;
            Text = _services.Settings.SystemName;
            _lblBrand.Text = _services.Settings.SystemName;
            _lblStation.Text = _services.Settings.StationName;
            _lblUser.Text = _user.DisplayName + " · " + _user.UserName + "（" + DisplayNames.Of(_user.Role) + "）";
            _chipStatus.Text = "初始化中";
            _chipStatus.DotColor = Theme.Primary;

            DefinePages();
            BuildMenuTabs();
            _services.Engine.SnapshotUpdated += OnEngineSnapshot;
        }

        private void WireEvents()
        {
            _titleBar.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) Native.DragWindow(this, this, e);
            };
            _titleBar.DoubleClick += delegate { ToggleMaximize(); };
            _lblBrand.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) Native.DragWindow(this, this, e);
            };
            _lblBrand.DoubleClick += delegate { ToggleMaximize(); };
            _lblClock.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) Native.DragWindow(this, this, e);
            };
            _lblUser.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) Native.DragWindow(this, this, e);
            };
            _btnLogout.Click += OnLogoutClicked;
            _btnMin.Click += delegate { WindowState = FormWindowState.Minimized; };
            _btnMax.Click += delegate { ToggleMaximize(); };
            _btnClose.Click += OnCloseClick;
            _menuBar.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Theme.Border, 1f))
                {
                    e.Graphics.DrawLine(pen, 0, _menuBar.Height - 1, _menuBar.Width, _menuBar.Height - 1);
                }
            };
            _lblClock.Text = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        }

        private void DefinePages()
        {
            AddPage("dashboard", "运行监控", "多通道老化状态与实时温度趋势", "\uE80F", UserRole.Operator);
            AddPage("recipes", "配方管理", "维护老化工艺配方与分步参数", "\uE8A5", UserRole.Engineer);
            AddPage("devices", "设备管理", "设备配置、通讯状态与指标监视", "\uE90F", UserRole.Engineer);
            AddPage("reports", "数据报表", "查询测试记录并导出报表", "\uE7C3", UserRole.Operator);
            AddPage("alarms", "报警记录", "查看与确认设备及工艺报警", "\uE7BA", UserRole.Operator);
            AddPage("debug", "设备调试", "单设备指令下发与通讯日志", "\uE945", UserRole.Operator);
            AddPage("users", "用户权限", "账号、角色与密码管理", "\uE77B", UserRole.Admin);
            AddPage("settings", "系统设置", "运行参数、通道布局、MES 对接与数据维护", "\uE713", UserRole.Admin);
        }

        private void AddPage(string key, string title, string subtitle, string glyph, UserRole minRole)
        {
            _metas[key] = new PageMeta { Key = key, Title = title, Subtitle = subtitle, Glyph = glyph, MinRole = minRole };
            _navOrder.Add(key);
        }

        // ---------------- 顶部标题栏 ----------------

        private void LayoutTitleBar()
        {
            if (_titleBar == null) return;
            int w = _titleBar.Width;
            const int h = 34;
            _btnClose.SetBounds(w - 44, 0, 44, h);
            _btnMax.SetBounds(w - 88, 0, 44, h);
            _btnMin.SetBounds(w - 132, 0, 44, h);

            const int userWidth = 196;
            _lblUser.SetBounds(w - 132 - 8 - userWidth, 0, userWidth, h);
            _btnLogout.SetBounds(_lblUser.Left - 52, 5, 46, 24);
            const int clockWidth = 150;
            _lblClock.SetBounds(_btnLogout.Left - 8 - clockWidth, 0, clockWidth, h);
            _chipStatus.SetBounds(_lblClock.Left - 8 - 112, 6, 112, 22);

            _lblBrand.SetBounds(12, 0, 240, h);
            _lblStation.SetBounds(250, 0, Math.Max(60, _chipStatus.Left - 262), h);
        }

        // ---------------- 顶部菜单栏 ----------------

        private void BuildMenuTabs()
        {
            _tabs["dashboard"] = tabDashboard;
            _tabs["recipes"] = tabRecipes;
            _tabs["devices"] = tabDevices;
            _tabs["reports"] = tabReports;
            _tabs["alarms"] = tabAlarms;
            _tabs["debug"] = tabDebug;
            _tabs["users"] = tabUsers;
            _tabs["settings"] = tabSettings;
            foreach (var key in _navOrder)
            {
                MenuTab tab;
                if (!_tabs.TryGetValue(key, out tab)) continue;
                var allowed = _user.Role >= _metas[key].MinRole;
                tab.Visible = allowed;
                if (!allowed) continue;
                var tabKey = key;
                tab.Click += delegate { SelectPage(tabKey); };
            }
            _lblSubtitle.BringToFront();
        }

        private void LayoutMenuBar()
        {
            if (_menuBar == null) return;
            int x = 10;
            foreach (var key in _navOrder)
            {
                MenuTab tab;
                if (!_tabs.TryGetValue(key, out tab)) continue;
                if (!tab.Visible) continue;
                var width = TextRenderer.MeasureText(tab.Text, Theme.Font(9.5f, FontStyle.Bold)).Width + 26;
                tab.SetBounds(x, 0, width, 36);
                x += width;
            }
            var subX = x + 24;
            _lblSubtitle.SetBounds(subX, 0, Math.Max(0, _menuBar.Width - subX - 14), 36);
        }

        // ---------------- 生命周期与布局 ----------------

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (!SuppressInitialFullscreen)
            {
                // 程序打开即最大化铺满屏幕工作区（保留底部任务栏可见）
                try { MaximizedBounds = Screen.FromControl(this).WorkingArea; } catch { }
                WindowState = FormWindowState.Maximized;
            }
            else
            {
                try { MaximizedBounds = Screen.FromControl(this).WorkingArea; } catch { }
            }
            LayoutChildren();
            UpdateClock();
            _clockTimer.Start();
            _services.Engine.Start();
            SelectPage("dashboard");
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            LayoutChildren();
        }

        private void LayoutChildren()
        {
            if (_titleBar == null || _menuBar == null || _pageHost == null) return;
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            _titleBar.SetBounds(0, 0, w, 34);
            _menuBar.SetBounds(0, 34, w, 38);
            _pageHost.SetBounds(0, 72, w, Math.Max(0, h - 72));
            LayoutTitleBar();
            LayoutMenuBar();
        }

        private void UpdateClock()
        {
            var now = DateTime.Now;
            _lblClock.Text = now.ToString("yyyy-MM-dd HH:mm:ss");
        }

        private void OnEngineSnapshot(object sender, EngineSnapshot snapshot)
        {
            if (!IsHandleCreated || IsDisposed) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed) return;
                    _chipStatus.DotColor = snapshot.Simulation ? Theme.Success : Theme.Primary;
                    _chipStatus.Text = snapshot.Simulation ? "模拟运行中" : "设备运行中";
                }));
            }
            catch { }
        }

        public void SelectPage(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            PageMeta meta;
            if (!_metas.TryGetValue(key, out meta)) return;
            if (_user.Role < meta.MinRole)
            {
                Ui.Info(this, "当前账号权限不足，无法访问「" + meta.Title + "」。");
                return;
            }

            UserControl page;
            if (!_pages.TryGetValue(key, out page))
            {
                page = CreatePage(key);
                if (page == null) return;
                page.Dock = DockStyle.Fill;
                _pageHost.Controls.Add(page);
                _pages[key] = page;
            }

            foreach (var pair in _pages)
            {
                pair.Value.Visible = pair.Key == key;
            }

            _currentKey = key;
            page.Visible = true;
            page.BringToFront();

            MenuTab tab;
            if (_activeTab != null) _activeTab.Active = false;
            if (_tabs.TryGetValue(key, out tab))
            {
                tab.Active = true;
                _activeTab = tab;
            }
            _lblSubtitle.Text = meta.Subtitle;

            var activated = page as IPageActivated;
            if (activated != null) activated.OnActivated();
        }

        private UserControl CreatePage(string key)
        {
            switch (key)
            {
                case "dashboard": return new DashboardPage(_services, _user);
                case "recipes": return new RecipePage(_services, _user);
                case "devices": return new DevicePage(_services, _user);
                case "reports": return new ReportPage(_services);
                case "alarms": return new AlarmPage(_services, _user);
                case "debug": return new DebugPage(_services, _user);
                case "users": return new UserPage(_services, _user);
                case "settings": return new SettingsPage(_services);
                default: return null;
            }
        }

        /// <summary>获取已创建的页面实例（离线快照/自动化验收用）。</summary>
        public UserControl GetLoadedPage(string key)
        {
            UserControl page;
            return _pages.TryGetValue(key, out page) ? page : null;
        }

        private void OnCloseClick(object sender, EventArgs e)
        {
            Close();
        }

        private void OnLogoutClicked(object sender, EventArgs e)
        {
            if (!Ui.Confirm(this, "确认退出当前账号并返回登录界面？", "注销确认")) return;
            DialogResult = DialogResult.Retry;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!SuppressCloseConfirm && DialogResult != DialogResult.Retry && e.CloseReason == CloseReason.UserClosing)
            {
                if (!Ui.Confirm(this, "确认退出 XXT 老化测试系统？", "退出确认"))
                {
                    e.Cancel = true;
                    return;
                }
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _clockTimer.Stop();
            _services.Engine.SnapshotUpdated -= OnEngineSnapshot;
            base.OnFormClosed(e);
        }

        private void ToggleMaximize()
        {
            if (WindowState == FormWindowState.Maximized)
            {
                WindowState = FormWindowState.Normal;
            }
            else
            {
                try
                {
                    // 最大化边界取当前屏幕工作区，避免遮住任务栏
                    MaximizedBounds = Screen.FromControl(this).WorkingArea;
                }
                catch { }
                WindowState = FormWindowState.Maximized;
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Maximized)
            {
                var old = Region;
                Region = null;
                if (old != null) old.Dispose();
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (WindowState == FormWindowState.Normal)
            {
                using (var pen = new Pen(Color.FromArgb(104, 116, 126), 1f))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                }
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_NCHITTEST && WindowState == FormWindowState.Normal)
            {
                var lparam = m.LParam.ToInt32();
                var screenPoint = new Point((short)(lparam & 0xFFFF), (short)((lparam >> 16) & 0xFFFF));
                var p = PointToClient(screenPoint);
                const int grip = 6;
                var left = p.X <= grip;
                var right = p.X >= ClientSize.Width - grip;
                var top = p.Y <= grip;
                var bottom = p.Y >= ClientSize.Height - grip;
                var hit = 0;
                if (top && left) hit = Native.HTTOPLEFT;
                else if (top && right) hit = Native.HTTOPRIGHT;
                else if (bottom && left) hit = Native.HTBOTTOMLEFT;
                else if (bottom && right) hit = Native.HTBOTTOMRIGHT;
                else if (left) hit = Native.HTLEFT;
                else if (right) hit = Native.HTRIGHT;
                else if (top) hit = Native.HTTOP;
                else if (bottom) hit = Native.HTBOTTOM;
                if (hit != 0)
                {
                    m.Result = (IntPtr)hit;
                    return;
                }
            }
            base.WndProc(ref m);
        }

        /// <summary>标题栏文字按钮（扁平，深色背景）。</summary>

    }
}
