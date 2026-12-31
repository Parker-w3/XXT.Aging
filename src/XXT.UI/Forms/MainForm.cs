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
        private Rectangle _lastNormalBounds = Rectangle.Empty;
        private bool _applyingBounds;
        private const int TitleBarHeight = 34;
        private readonly Dictionary<Control, EdgeHitTestWindow> _resizeWindows = new Dictionary<Control, EdgeHitTestWindow>();
        private readonly HashSet<Control> _resizeHookedControls = new HashSet<Control>();

        /// <summary>离线截图等自动化场景下跳过退出确认框。</summary>
        public bool SuppressCloseConfirm { get; set; }
        /// <summary>离线截图等自动化场景下不自动全屏（保持快照窗口尺寸）。</summary>
        public bool SuppressInitialFullscreen { get; set; }

        private class PageMeta
        {
            public string Key;
            public string Title;
            public string Glyph;
            public UserRole MinRole;
        }

        public MainForm()
        {
            InitializeComponent();
            Ui.ApplyIcon(this);
            Ui.ApplyLogo(_picIcon);
            WireEvents();
            _clockTimer = new Timer { Interval = 1000 };
            _clockTimer.Tick += delegate { UpdateClock(); };
        }

        public MainForm(AppServices services, User user) : this()
        {
            _services = services;
            _user = user;
            DoubleBuffered = true;
            Localization.Language = _services.Settings.Get("Language", "zh");
            _chipStatus.DotColor = Theme.Primary;

            DefinePages();
            BuildMenuTabs();
            ApplyLanguageChrome();
            _chipStatus.Text = Localization.T("初始化中");
            _services.Engine.SnapshotUpdated += OnEngineSnapshot;
        }

        private void WireEvents()
        {
            // 标题栏整行（除窗口按钮/注销按钮外）通过 WM_NCHITTEST 返回 HTCAPTION，交给系统原生拖动与双击
            _btnLogout.Click += OnLogoutClicked;
            _btnLang.Click += delegate { ToggleLanguage(); };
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
            InstallEdgeResizeHooks();
        }

        // ---------------- 窗口边缘缩放（穿透子控件命中测试） ----------------

        /// <summary>
        /// 为窗体及其所有后代子控件挂接命中测试：鼠标落在 7px 边缘缩放区时，
        /// 子控件返回 HTTRANSPARENT，让系统继续询问主窗体，从而在任意控件上方都能拖动窗口边缘缩放。
        /// 页面为动态创建，因此同时监听 ControlAdded / HandleCreated 递归挂接。
        /// </summary>
        private void InstallEdgeResizeHooks()
        {
            HookResizeControlTree(this);
        }

        private void HookResizeControlTree(Control control)
        {
            if (control == null || control.IsDisposed) return;
            if (!_resizeHookedControls.Add(control)) return;
            control.ControlAdded += OnResizeChildControlAdded;
            if (!ReferenceEquals(control, this))
            {
                control.HandleCreated += OnResizeChildHandleCreated;
                control.HandleDestroyed += OnResizeChildHandleDestroyed;
                if (control.IsHandleCreated) AttachResizeWindow(control);
            }
            foreach (Control child in control.Controls) HookResizeControlTree(child);
        }

        private void OnResizeChildControlAdded(object sender, ControlEventArgs e)
        {
            HookResizeControlTree(e.Control);
        }

        private void OnResizeChildHandleCreated(object sender, EventArgs e)
        {
            AttachResizeWindow(sender as Control);
        }

        private void OnResizeChildHandleDestroyed(object sender, EventArgs e)
        {
            var control = sender as Control;
            EdgeHitTestWindow window;
            if (control == null || !_resizeWindows.TryGetValue(control, out window)) return;
            _resizeWindows.Remove(control);
            try { window.ReleaseHandle(); } catch { }
        }

        private void AttachResizeWindow(Control control)
        {
            if (control == null || control.IsDisposed || !control.IsHandleCreated || ReferenceEquals(control, this)) return;
            EdgeHitTestWindow window;
            if (_resizeWindows.TryGetValue(control, out window))
            {
                if (window.Handle == control.Handle) return;
                try { window.ReleaseHandle(); } catch { }
            }
            else
            {
                window = new EdgeHitTestWindow(this);
                _resizeWindows[control] = window;
            }
            try { window.AssignHandle(control.Handle); }
            catch { _resizeWindows.Remove(control); }
        }

        private void UninstallEdgeResizeHooks()
        {
            foreach (var pair in _resizeWindows)
            {
                try { pair.Value.ReleaseHandle(); } catch { }
            }
            _resizeWindows.Clear();
            _resizeHookedControls.Clear();
        }

        /// <summary>子控件窗口过程：仅拦截面内边缘区，命中时返回 HTTRANSPARENT 让主窗体接管缩放命中。</summary>
        private sealed class EdgeHitTestWindow : NativeWindow
        {
            private readonly MainForm _form;

            public EdgeHitTestWindow(MainForm form)
            {
                _form = form;
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == Native.WM_NCHITTEST && _form != null && !_form.IsDisposed)
                {
                    var value = m.LParam.ToInt64();
                    var screenPoint = new Point((short)((int)(value & 0xFFFF)), (short)((int)((value >> 16) & 0xFFFF)));
                    if (_form.IsNonClientHitPoint(screenPoint))
                    {
                        m.Result = (IntPtr)(-1); // HTTRANSPARENT：交给主窗体继续命中测试
                        return;
                    }
                }
                base.WndProc(ref m);
            }
        }

        /// <summary>屏幕坐标是否落在需要主窗体接管的非客户区（缩放边缘或标题栏拖动区）。</summary>
        internal bool IsNonClientHitPoint(Point screenPoint)
        {
            if (IsDisposed || !IsHandleCreated) return false;
            if (WindowState != FormWindowState.Normal && WindowState != FormWindowState.Maximized) return false;
            var p = PointToClient(screenPoint);
            if (p.X < 0 || p.Y < 0 || p.X >= ClientSize.Width || p.Y >= ClientSize.Height) return false;
            return ComputeNonClientHit(p) != 0;
        }

        /// <summary>标题栏上的可点击按钮（最小化/最大化/关闭/注销）保持原有客户区点击，不当作标题栏拖动。</summary>
        private bool IsOverTitleBarButton(Point clientPoint)
        {
            var buttons = new Control[] { _btnMin, _btnMax, _btnClose, _btnLogout, _btnLang };
            for (var i = 0; i < buttons.Length; i++)
            {
                var btn = buttons[i];
                if (btn == null || btn.IsDisposed || !btn.Visible) continue;
                var rect = RectangleToClient(btn.RectangleToScreen(btn.ClientRectangle));
                if (rect.Contains(clientPoint)) return true;
            }
            return false;
        }

        /// <summary>
        /// 计算客户区坐标对应的系统非客户区命中值：
        /// 1) 窗口按钮区返回 0 保留正常点击；
        /// 2) 普通窗口四边/四角返回缩放 HT 值；最大化状态左右/底部边缘返回缩放 HT 值；
        /// 3) 普通窗口顶部标题栏整行（及最大化状态标题栏）返回 HTCAPTION，交给系统原生拖动/双击/Snap。
        /// </summary>
        private int ComputeNonClientHit(Point p)
        {
            if (WindowState != FormWindowState.Normal && WindowState != FormWindowState.Maximized) return 0;
            if (IsOverTitleBarButton(p)) return 0;

            if (WindowState == FormWindowState.Maximized)
            {
                var edgeHit = HitTestMaximizedEdge(p);
                if (edgeHit != 0) return edgeHit;
                // 最大化时顶部标题栏整行可拖动（系统原生拖动会自动还原窗口并跟随鼠标）
                if (p.Y >= 0 && p.Y < TitleBarHeight) return Native.HTCAPTION;
                return 0;
            }

            var hit = WindowResizeHelper.HitTestResizeEdge(p, ClientSize, WindowResizeHelper.ResizeGrip);
            // 顶部右侧窗口按钮区不做上边/右上角缩放，避免遮挡按钮点击
            if (hit != 0 && p.Y <= WindowResizeHelper.ResizeGrip && p.X >= ClientSize.Width - 140 &&
                (hit == Native.HTTOPRIGHT || hit == Native.HTTOP))
                hit = 0;
            if (hit != 0) return hit;
            // 顶部标题栏整行（除按钮外）作为系统标题栏：任意位置可拖动、双击最大化/还原
            if (p.X >= 0 && p.X < ClientSize.Width && p.Y >= 0 && p.Y < TitleBarHeight)
                return Native.HTCAPTION;
            return 0;
        }

        private void DefinePages()
        {
            AddPage("dashboard", "运行监控", "\uE80F", UserRole.Operator);
            AddPage("recipes", "配方管理", "\uE8A5", UserRole.Engineer);
            AddPage("devices", "设备管理", "\uE90F", UserRole.Engineer);
            AddPage("capacity", "产能统计", "\uE9D9", UserRole.Operator);
            AddPage("reports", "数据报表", "\uE7C3", UserRole.Operator);
            AddPage("alarms", "报警记录", "\uE7BA", UserRole.Operator);
            AddPage("debug", "设备调试", "\uE945", UserRole.Operator);
            AddPage("users", "用户权限", "\uE77B", UserRole.Admin);
            AddPage("settings", "系统设置", "\uE713", UserRole.Admin);
        }

        private void AddPage(string key, string title, string glyph, UserRole minRole)
        {
            _metas[key] = new PageMeta { Key = key, Title = title, Glyph = glyph, MinRole = minRole };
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
            _btnLang.SetBounds(_btnLogout.Left - 50, 5, 44, 24);
            const int clockWidth = 150;
            _lblClock.SetBounds(_btnLang.Left - 8 - clockWidth, 0, clockWidth, h);
            _chipStatus.SetBounds(_lblClock.Left - 8 - 112, 6, 112, 22);

            _lblBrand.SetBounds(36, 0, 206, h);
            _lblStation.SetBounds(250, 0, Math.Max(60, _chipStatus.Left - 262), h);
        }

        // ---------------- 中英文切换 ----------------

        /// <summary>供自动化/设置使用：切换到指定语言（"zh"/"en"）。</summary>
        public void SetLanguage(string lang)
        {
            var target = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "zh";
            if ((Localization.Language == "en") == (target == "en")) return;
            ToggleLanguage();
        }

        private void ToggleLanguage()
        {
            var lang = Localization.IsEnglish ? "zh" : "en";
            try { _services.Settings.Set("Language", lang); } catch { }
            Localization.Language = lang;
            ApplyLanguageChrome();
            var current = _currentKey ?? "dashboard";
            var old = new List<UserControl>(_pages.Values);
            _pages.Clear();
            foreach (var p in old)
            {
                try { _pageHost.Controls.Remove(p); p.Dispose(); } catch { }
            }
            SelectPage(current);
        }

        private void ApplyLanguageChrome()
        {
            Text = _services.Settings.SystemName;
            _lblBrand.Text = _services.Settings.SystemName;
            _lblStation.Text = _services.Settings.StationName;
            _lblUser.Text = _user.DisplayName + " · " + _user.UserName + (Localization.IsEnglish ? " (" : "（") + DisplayNames.Of(_user.Role) + (Localization.IsEnglish ? ")" : "）");
            _btnLogout.Text = Localization.T("注销");
            _btnLang.Text = Localization.IsEnglish ? "中文" : "EN";
            try
            {
                var snap = _services == null ? null : _services.Engine.CurrentSnapshot();
                if (snap != null) _chipStatus.Text = snap.Simulation ? Localization.T("模拟运行中") : Localization.T("设备运行中");
            }
            catch { }
            foreach (var key in _navOrder)
            {
                MenuTab tab;
                if (!_tabs.TryGetValue(key, out tab)) continue;
                tab.Text = Localization.T(_metas[key].Title);
            }
            LayoutTitleBar();
            LayoutMenuBar();
        }

        // ---------------- 顶部菜单栏 ----------------

        private void BuildMenuTabs()
        {
            _tabs["dashboard"] = tabDashboard;
            _tabs["recipes"] = tabRecipes;
            _tabs["devices"] = tabDevices;
            _tabs["capacity"] = tabCapacity;
            _tabs["reports"] = tabReports;
            _tabs["alarms"] = tabAlarms;
            _tabs["debug"] = tabDebug;
            _tabs["users"] = tabUsers;
            _tabs["settings"] = tabSettings;
            foreach (var key in _navOrder)
            {
                MenuTab tab;
                if (!_tabs.TryGetValue(key, out tab)) continue;
                tab.Text = Localization.T(_metas[key].Title);
                var allowed = _user.Role >= _metas[key].MinRole;
                tab.Visible = allowed;
                if (!allowed) continue;
                var tabKey = key;
                tab.Click += delegate { SelectPage(tabKey); };
            }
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
        }

        // ---------------- 生命周期与布局 ----------------

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            var work = Screen.FromControl(this).WorkingArea;
            var min = WindowResizeHelper.ComputeMinimumSize(work);
            if (!SuppressInitialFullscreen)
            {
                // 适配当前显示器：最小尺寸不超过工作区（兼容 125%/150% 缩放），还原尺寸约工作区 88% 居中
                MinimumSize = min;
                _lastNormalBounds = WindowResizeHelper.ComputeNormalBounds(work, min);
                StartPosition = FormStartPosition.Manual;
                _applyingBounds = true;
                try { Bounds = _lastNormalBounds; } finally { _applyingBounds = false; }
                // 打开时最大化铺满屏幕工作区（保留底部任务栏），但可拖拽边缘/标题栏或点还原自由调整大小
                MaximizeToWorkArea();
            }
            else
            {
                // 快照模式保持传入尺寸，但最小尺寸适配屏幕，避免窗口被撑大或固定死
                var size = Size;
                MinimumSize = new Size(Math.Min(min.Width, size.Width), Math.Min(min.Height, size.Height));
                MaximizedBounds = Rectangle.Empty;
                _lastNormalBounds = Bounds;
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
                    _chipStatus.Text = snapshot.Simulation ? Localization.T("模拟运行中") : Localization.T("设备运行中");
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
                Ui.Info(this, "当前账号权限不足，无法访问「" + Localization.T(meta.Title) + "」。");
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
                case "capacity":
                    {
                        var capacityPage = new CapacityPage(_services);
                        capacityPage.OpenCsvRequested += delegate(string path, string sn)
                        {
                            SelectPage("reports");
                            var reportPage = GetLoadedPage("reports") as ReportPage;
                            if (reportPage != null) reportPage.LoadCsvFile(path);
                        };
                        return capacityPage;
                    }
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
            UninstallEdgeResizeHooks();
            base.OnFormClosed(e);
        }

        private void ToggleMaximize()
        {
            if (WindowState == FormWindowState.Maximized) RestoreFromMaximized();
            else MaximizeToWorkArea();
        }

        /// <summary>最大化到当前显示器工作区：保留底部任务栏可见；不改变普通窗口的可调整尺寸。</summary>
        private void MaximizeToWorkArea()
        {
            if (WindowState == FormWindowState.Normal && Visible) _lastNormalBounds = Bounds;
            _applyingBounds = true;
            try
            {
                try { MaximizedBounds = Screen.FromControl(this).WorkingArea; }
                catch { MaximizedBounds = Rectangle.Empty; }
                WindowState = FormWindowState.Maximized;
            }
            finally
            {
                _applyingBounds = false;
            }
        }

        /// <summary>从最大化还原为普通窗口，恢复适配当前显示器的可调整尺寸。</summary>
        private void RestoreFromMaximized()
        {
            var work = GetCurrentWorkArea();
            var target = _lastNormalBounds.IsEmpty ? WindowResizeHelper.ComputeNormalBounds(work, MinimumSize) : _lastNormalBounds;
            ApplyNormalBounds(target);
        }

        private Rectangle GetCurrentWorkArea()
        {
            try { return Screen.FromControl(this).WorkingArea; }
            catch { return Screen.PrimaryScreen.WorkingArea; }
        }

        /// <summary>切换到普通窗口并应用可调整的大小与位置；同时解除最大化边界对窗口缩放/跨屏拖动的限制。</summary>
        private void ApplyNormalBounds(Rectangle target)
        {
            var work = GetCurrentWorkArea();
            var bounds = WindowResizeHelper.ClampNormalBounds(target, work, MinimumSize);
            _applyingBounds = true;
            try
            {
                MaximizedBounds = Rectangle.Empty;
                if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
                if (Bounds != bounds) Bounds = bounds;
                _lastNormalBounds = bounds;
            }
            finally
            {
                _applyingBounds = false;
            }
        }

        /// <summary>最大化状态下拖拽左右/底部边缘：先还原为普通窗口并对齐光标所拖的边，再交给系统继续缩放。</summary>
        private void BeginResizeFromMaximized(int hit, IntPtr lParam)
        {
            var value = lParam.ToInt64();
            var screenPt = new Point((short)((int)(value & 0xFFFF)), (short)((int)((value >> 16) & 0xFFFF)));
            var work = Screen.FromPoint(screenPt).WorkingArea;
            var target = _lastNormalBounds.IsEmpty ? WindowResizeHelper.ComputeNormalBounds(work, MinimumSize) : _lastNormalBounds;
            target = WindowResizeHelper.ClampNormalBounds(target, work, MinimumSize);

            if (hit == Native.HTLEFT || hit == Native.HTBOTTOMLEFT) target.X = screenPt.X;
            if (hit == Native.HTRIGHT || hit == Native.HTBOTTOMRIGHT) target.X = screenPt.X - target.Width;
            if (hit == Native.HTBOTTOM || hit == Native.HTBOTTOMLEFT || hit == Native.HTBOTTOMRIGHT)
                target.Y = screenPt.Y - target.Height;
            ApplyNormalBounds(target);

            Native.ReleaseCapture();
            Native.SendMessage(Handle, Native.WM_NCLBUTTONDOWN, (IntPtr)hit, lParam);
        }

        /// <summary>最大化状态下左右/底部边缘缩放热区（顶部 34px 标题栏保留拖动与双击）。</summary>
        private int HitTestMaximizedEdge(Point p)
        {
            var w = ClientSize.Width;
            var h = ClientSize.Height;
            const int grip = WindowResizeHelper.ResizeGrip;
            var left = p.X <= grip && p.Y >= TitleBarHeight;
            var right = p.X >= w - grip && p.Y >= TitleBarHeight;
            var bottom = p.Y >= h - grip;
            if (left && bottom) return Native.HTBOTTOMLEFT;
            if (right && bottom) return Native.HTBOTTOMRIGHT;
            if (left) return Native.HTLEFT;
            if (right) return Native.HTRIGHT;
            if (bottom) return Native.HTBOTTOM;
            return 0;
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
            else if (WindowState == FormWindowState.Normal && !_applyingBounds)
            {
                // 普通窗口不保留最大化边界，确保可以自由拖边缩放、跨屏拖动
                if (!MaximizedBounds.IsEmpty) MaximizedBounds = Rectangle.Empty;
                if (Visible && Bounds.Width >= MinimumSize.Width && Bounds.Height >= MinimumSize.Height)
                    _lastNormalBounds = Bounds;
            }
            Invalidate();
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            if (WindowState == FormWindowState.Normal && Visible && !_applyingBounds)
                _lastNormalBounds = Bounds;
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
            if (m.Msg == Native.WM_NCHITTEST)
            {
                var lparam = m.LParam.ToInt32();
                var screenPoint = new Point((short)(lparam & 0xFFFF), (short)((lparam >> 16) & 0xFFFF));
                var p = PointToClient(screenPoint);
                var hit = ComputeNonClientHit(p);
                if (hit != 0)
                {
                    m.Result = (IntPtr)hit;
                    return;
                }
            }
            else if (m.Msg == Native.WM_NCLBUTTONDBLCLK && m.WParam.ToInt32() == Native.HTCAPTION)
            {
                // 标题栏双击：走自定义最大化/还原（保留工作区边界与适配还原尺寸）
                ToggleMaximize();
                m.Result = IntPtr.Zero;
                return;
            }
            else if (m.Msg == Native.WM_NCLBUTTONDOWN && WindowState == FormWindowState.Maximized)
            {
                var hit = m.WParam.ToInt32();
                if (hit == Native.HTLEFT || hit == Native.HTRIGHT || hit == Native.HTBOTTOM ||
                    hit == Native.HTBOTTOMLEFT || hit == Native.HTBOTTOMRIGHT)
                {
                    BeginResizeFromMaximized(hit, m.LParam);
                    m.Result = IntPtr.Zero;
                    return;
                }
            }
            base.WndProc(ref m);
        }

        /// <summary>标题栏文字按钮（扁平，深色背景）。</summary>

    }
}
