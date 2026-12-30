using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Application;
using XXT.Domain;
using XXT.UI.Forms;

namespace XXT.UI.Pages
{
    public class AlarmRow
    {
        public long Id { get; set; }
        public string TimeText { get; set; }
        public string LevelText { get; set; }
        public string Source { get; set; }
        public string Message { get; set; }
        public string AckText { get; set; }
        public string AckUser { get; set; }
        public string AckTimeText { get; set; }
    }

    public partial class AlarmPage : UserControl, IPageActivated
    {
        private readonly AppServices _services;
        private readonly User _user;
        private BindingList<AlarmRow> _rows;
        private bool _built;

        public AlarmPage()
        {
            InitializeComponent();
            LocalizationUi.Apply(this);
            WireEvents();
        }

        public AlarmPage(AppServices services, User user) : this()
        {
            _services = services;
            _user = user;
            DoubleBuffered = true;
            _built = true;
        }

        private void WireEvents()
        {
            Ui.HookFitColumns(_grid);
            _cmbLevel.SelectedIndexChanged += delegate { Query(); };
            _cmbAck.SelectedIndexChanged += delegate { Query(); };
            uIButton1.Click += delegate { Query(); };
            uIButton2.Click += delegate { AcknowledgeSelected(); };
            uIButton3.Click += delegate { AcknowledgeAll(); };
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (!_built) return;
            if (_toolbar == null) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            _toolbar.SetBounds(0, 0, w, 44);
            _gridCard.SetBounds(0, 50, w, Math.Max(100, h - 50));
            _lblCount.SetBounds(Math.Max(0, w - 250), 8, 240, 24);
        }

        public void OnActivated()
        {
            Query();
        }

        private void Query()
        {
            AlarmLevel? level = null;
            switch (_cmbLevel.SelectedIndex)
            {
                case 1: level = AlarmLevel.Error; break;
                case 2: level = AlarmLevel.Warning; break;
                case 3: level = AlarmLevel.Info; break;
            }
            bool? ack = null;
            if (_cmbAck.SelectedIndex == 1) ack = false;
            else if (_cmbAck.SelectedIndex == 2) ack = true;

            var records = _services.Alarms.Query(level, ack, 500);
            var rows = records.Select(r => new AlarmRow
            {
                Id = r.Id,
                TimeText = r.Time.ToString("yyyy-MM-dd HH:mm:ss"),
                LevelText = DisplayNames.Of(r.Level),
                Source = r.Source,
                Message = r.Message,
                AckText = r.Acknowledged ? "已确认" : "未确认",
                AckUser = r.Acknowledged ? r.AckUser : "—",
                AckTimeText = r.Acknowledged && r.AckTime.HasValue ? r.AckTime.Value.ToString("yyyy-MM-dd HH:mm:ss") : "—"
            }).ToList();
            _rows = new BindingList<AlarmRow>(rows);
            _grid.DataSource = _rows;
            _grid.ClearSelection();
            _lblCount.Text = Localization.Tr("共 " + rows.Count + " 条，未确认 " + _services.Alarms.UnacknowledgedCount() + " 条");
        }

        private void AcknowledgeSelected()
        {
            var row = _grid.CurrentRow == null ? null : _grid.CurrentRow.DataBoundItem as AlarmRow;
            if (row == null)
            {
                Ui.Info(this, "请先选择一条报警记录。");
                return;
            }
            if (row.AckText == "已确认")
            {
                Ui.Info(this, "该报警已确认，无需重复操作。");
                return;
            }
            _services.Alarms.Acknowledge(row.Id, _user.UserName);
            Query();
        }

        private void AcknowledgeAll()
        {
            if (_services.Alarms.UnacknowledgedCount() == 0)
            {
                Ui.Info(this, "当前没有未确认的报警。");
                return;
            }
            if (!Ui.Confirm(this, "确认将全部未确认报警标记为已确认？")) return;
            var count = _services.Alarms.AcknowledgeAll(_user.UserName);
            Ui.Info(this, "已确认 " + count + " 条报警。");
            Query();
        }
    }
}
