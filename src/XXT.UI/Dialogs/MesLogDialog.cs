using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using XXT.Application;
using XXT.Domain;
using XXT.UI.Forms;

namespace XXT.UI.Dialogs
{
    /// <summary>
    /// MES 对接逻辑与交互记录窗口：展示当前 MES 模式下各阶段触发规则，
    /// 并实时列出最近每次 MES 调用的阶段、接口、对象、结果与说明，便于现场确认 MES 在什么逻辑下会被调用。
    /// </summary>
    public partial class MesLogDialog : Form
    {
        private readonly AppServices _services;
        private bool _refreshing;

        public MesLogDialog()
        {
            InitializeComponent();
            Ui.ApplyIcon(this);
            Ui.ApplyLogo(_picIcon);
            LocalizationUi.Apply(this);
            WireEvents();
        }

        public MesLogDialog(AppServices services) : this()
        {
            _services = services;
            RefreshAll();
            if (_services != null) _services.Mes.LogChanged += OnMesLogChanged;
        }

        private void WireEvents()
        {
            Ui.HookFitColumns(_gridLog);
            chromeButton1.Click += delegate { Close(); };
            _btnClose.Click += delegate { Close(); };
            _btnClear.Click += delegate
            {
                if (_services == null) return;
                if (!Ui.Confirm(this, "确认清空当前 MES 交互记录？（不影响运行日志）", "清空确认")) return;
                _services.Mes.ClearLog();
            };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); }
            };
            MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && e.Y < 34) Native.DragWindow(this, this, e);
            };
            Paint += delegate(object s, PaintEventArgs e)
            {
                var g = e.Graphics;
                using (var chrome = new SolidBrush(Theme.Chrome)) g.FillRectangle(chrome, 0, 0, Width, 34);
                using (var accent = new Pen(Theme.Primary, 2f)) g.DrawLine(accent, 0, 34, Width, 34);
                using (var pen = new Pen(Theme.BorderStrong, 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            };
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_services != null) _services.Mes.LogChanged -= OnMesLogChanged;
            base.OnFormClosed(e);
        }

        private void OnMesLogChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) BeginInvoke(new Action(RefreshRecords));
                else RefreshRecords();
            }
            catch { }
        }

        private void RefreshAll()
        {
            if (_services == null) return;
            _lblMode.Text = Localization.T("当前模式：", "Mode: ") + DisplayNames.Of(_services.Settings.MesMode) + Localization.T(" · 站点 ", " · Station ") + _services.Settings.Get("MesStation", "AGING-01");
            _lblFlow.Text = _services.Mes.DescribeFlow();
            RefreshRecords();
        }

        private void RefreshRecords()
        {
            if (IsDisposed || _refreshing || _services == null) return;
            _refreshing = true;
            try
            {
                var rows = new List<MesCallEntry>();
                var src = _services.Mes.CallLog;
                for (var i = 0; i < src.Count; i++) rows.Add(src[i]);
                _gridLog.DataSource = new BindingList<MesCallEntry>(rows);
                _lblCount.Text = rows.Count == 0 ? Localization.T("暂无记录", "No records") : Localization.T("最近 ", "Last ") + rows.Count + Localization.T(" 条（最新在前）", " entries (newest first)");
            }
            finally
            {
                _refreshing = false;
            }
        }
    }
}
