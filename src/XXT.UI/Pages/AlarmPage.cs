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

    public class AlarmPage : UserControl, IPageActivated
    {
        private readonly AppServices _services;
        private readonly User _user;
        private Panel _toolbar;
        private RoundedPanel _gridCard;
        private UIDataGridView _grid;
        private UIComboBox _cmbLevel;
        private UIComboBox _cmbAck;
        private UILabel _lblCount;
        private BindingList<AlarmRow> _rows;

        public AlarmPage(AppServices services, User user)
        {
            _services = services;
            _user = user;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            BuildUi();
        }

        private void BuildUi()
        {
            _toolbar = new Panel { BackColor = Theme.Bg };
            Controls.Add(_toolbar);

            _cmbLevel = Ui.Combo(110, new[] { "全部级别", "错误", "警告", "提示" }, 36);
            _cmbLevel.Location = new Point(0, 2);
            _cmbLevel.SelectedIndexChanged += delegate { Query(); };
            _toolbar.Controls.Add(_cmbLevel);

            _cmbAck = Ui.Combo(116, new[] { "全部状态", "未确认", "已确认" }, 36);
            _cmbAck.Location = new Point(120, 2);
            _cmbAck.SelectedIndexChanged += delegate { Query(); };
            _toolbar.Controls.Add(_cmbAck);

            var btnQuery = Ui.GhostButton("刷新", Theme.Muted, 76, 36, delegate { Query(); });
            btnQuery.Location = new Point(246, 2);
            _toolbar.Controls.Add(btnQuery);

            var btnAck = Ui.Button("确认选中", Theme.Primary, 96, 36, delegate { AcknowledgeSelected(); });
            btnAck.Location = new Point(332, 2);
            _toolbar.Controls.Add(btnAck);

            var btnAckAll = Ui.GhostButton("全部确认", Theme.Primary, 96, 36, delegate { AcknowledgeAll(); });
            btnAckAll.Location = new Point(438, 2);
            _toolbar.Controls.Add(btnAckAll);

            _lblCount = new UILabel { AutoSize = false, Font = Theme.Font(8.8f), ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleRight, StyleCustomMode = true };
            _toolbar.Controls.Add(_lblCount);

            _gridCard = new RoundedPanel { Padding = new Padding(8, 6, 8, 8) };
            Controls.Add(_gridCard);

            _grid = new UIDataGridView { Dock = DockStyle.Fill };
            Ui.StyleGrid(_grid);
            Ui.AddColumns(_grid, new[]
            {
                new ColSpec { Header = "报警时间", Property = "TimeText", Weight = 180 },
                new ColSpec { Header = "级别", Property = "LevelText", Weight = 54 },
                new ColSpec { Header = "来源", Property = "Source", Weight = 100 },
                new ColSpec { Header = "报警内容", Property = "Message", Weight = 240 },
                new ColSpec { Header = "确认状态", Property = "AckText", Weight = 66 },
                new ColSpec { Header = "确认人", Property = "AckUser", Weight = 72 },
                new ColSpec { Header = "确认时间", Property = "AckTimeText", Weight = 180 }
            });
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
            _lblCount.Text = "共 " + rows.Count + " 条，未确认 " + _services.Alarms.UnacknowledgedCount() + " 条";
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
