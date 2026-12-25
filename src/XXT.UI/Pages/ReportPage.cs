using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Application;
using XXT.Domain;
using XXT.Infrastructure;
using XXT.UI.Forms;

namespace XXT.UI.Pages
{
    public class RecordRow
    {
        public string EndTimeText { get; set; }
        public string Sn { get; set; }
        public string Model { get; set; }
        public string RecipeName { get; set; }
        public string Channel { get; set; }
        public string ResultText { get; set; }
        public string AvgTempText { get; set; }
        public string MaxTempText { get; set; }
        public string MinTempText { get; set; }
        public string DurationText { get; set; }
        public string Operator { get; set; }
    }

    public class ReportPage : UserControl, IPageActivated
    {
        private readonly AppServices _services;
        private Panel _toolbar;
        private RoundedPanel _gridCard;
        private UIDataGridView _grid;
        private UIDatePicker _dtFrom;
        private UIDatePicker _dtTo;
        private UITextBox _txtSn;
        private UIComboBox _cmbResult;
        private UILabel _lblSummary;
        private IList<TestRecord> _records = new List<TestRecord>();

        public ReportPage(AppServices services)
        {
            _services = services;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            BuildUi();
        }

        private void BuildUi()
        {
            _toolbar = new Panel { BackColor = Theme.Bg };
            Controls.Add(_toolbar);

            var lblFrom = Ui.Label("起始日期", 8.8f, Theme.Muted);
            lblFrom.Location = new Point(0, 12);
            _toolbar.Controls.Add(lblFrom);
            _dtFrom = new UIDatePicker { Location = new Point(58, 2), Size = new Size(132, 36), DateFormat = "yyyy-MM-dd", Value = DateTime.Today, Font = Theme.Font(9.5f), StyleCustomMode = true, Radius = 8, FillColor = Color.White, RectColor = Theme.Border, ForeColor = Theme.Text };
            _toolbar.Controls.Add(_dtFrom);

            var lblTo = Ui.Label("结束日期", 8.8f, Theme.Muted);
            lblTo.Location = new Point(204, 12);
            _toolbar.Controls.Add(lblTo);
            _dtTo = new UIDatePicker { Location = new Point(262, 2), Size = new Size(132, 36), DateFormat = "yyyy-MM-dd", Value = DateTime.Today, Font = Theme.Font(9.5f), StyleCustomMode = true, Radius = 8, FillColor = Color.White, RectColor = Theme.Border, ForeColor = Theme.Text };
            _toolbar.Controls.Add(_dtTo);

            _txtSn = Ui.TextBox(170, "条码 SN", 36);
            _txtSn.Location = new Point(410, 2);
            _txtSn.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) Query(); };
            _toolbar.Controls.Add(_txtSn);

            _cmbResult = Ui.Combo(110, new[] { "全部结果", "良品", "不良", "中止" }, 36);
            _cmbResult.Location = new Point(590, 2);
            _toolbar.Controls.Add(_cmbResult);

            var btnQuery = Ui.Button("查询", Theme.Primary, 80, 36, delegate { Query(); });
            btnQuery.Location = new Point(712, 2);
            _toolbar.Controls.Add(btnQuery);

            var btnExport = Ui.GhostButton("导出 CSV", Theme.Muted, 100, 36, delegate { Export(); });
            btnExport.Location = new Point(802, 2);
            _toolbar.Controls.Add(btnExport);

            _lblSummary = Ui.Label("共 0 条记录", 8.8f, Theme.Muted);
            _lblSummary.Location = new Point(2, 48);
            _toolbar.Controls.Add(_lblSummary);

            _gridCard = new RoundedPanel { Padding = new Padding(8, 6, 8, 8) };
            Controls.Add(_gridCard);

            _grid = new UIDataGridView { Dock = DockStyle.Fill };
            Ui.StyleGrid(_grid);
            Ui.AddColumns(_grid, new[]
            {
                new ColSpec { Header = "完成时间", Property = "EndTimeText", Weight = 150 },
                new ColSpec { Header = "条码", Property = "Sn", Weight = 122, Bold = true },
                new ColSpec { Header = "机种", Property = "Model", Weight = 76 },
                new ColSpec { Header = "配方", Property = "RecipeName", Weight = 124 },
                new ColSpec { Header = "通道", Property = "Channel", Weight = 46 },
                new ColSpec { Header = "结果", Property = "ResultText", Weight = 52 },
                new ColSpec { Header = "均温", Property = "AvgTempText", Weight = 58 },
                new ColSpec { Header = "最高", Property = "MaxTempText", Weight = 58 },
                new ColSpec { Header = "最低", Property = "MinTempText", Weight = 58 },
                new ColSpec { Header = "时长", Property = "DurationText", Weight = 70 },
                new ColSpec { Header = "操作员", Property = "Operator", Weight = 62 }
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
            _toolbar.SetBounds(0, 0, w, 70);
            _gridCard.SetBounds(0, 76, w, Math.Max(100, h - 76));
        }

        public void OnActivated()
        {
            Query();
        }

        private void Query()
        {
            var from = _dtFrom.Value.Date;
            var to = _dtTo.Value.Date;
            if (from > to)
            {
                Ui.Info(this, "起始日期不能晚于结束日期。");
                return;
            }
            TestResult? result = null;
            switch (_cmbResult.SelectedIndex)
            {
                case 1: result = TestResult.Pass; break;
                case 2: result = TestResult.Fail; break;
                case 3: result = TestResult.Aborted; break;
            }
            _records = _services.Reports.Query(from, to, _txtSn.Text, result);
            var rows = _records.Select(r => new RecordRow
            {
                EndTimeText = r.EndTime == DateTime.MinValue ? "—" : r.EndTime.ToString("yyyy-MM-dd HH:mm:ss"),
                Sn = r.Sn,
                Model = r.Model,
                RecipeName = r.RecipeName,
                Channel = r.Channel,
                ResultText = DisplayNames.Of(r.Result),
                AvgTempText = r.AvgTemp.ToString("0.0") + "℃",
                MaxTempText = r.MaxTemp.ToString("0.0") + "℃",
                MinTempText = r.MinTemp.ToString("0.0") + "℃",
                DurationText = r.DurationMinutes + " 分",
                Operator = r.Operator
            }).ToList();
            _grid.DataSource = new BindingList<RecordRow>(rows);
            _grid.ClearSelection();

            var summary = _services.Reports.Summarize(_records);
            _lblSummary.Text = "共 " + summary.Total + " 条记录　·　良品 " + summary.Pass + "　·　不良 " + summary.Fail + "　·　良率 " + summary.YieldPercent.ToString("0.0") + "%　·　平均温度 " + summary.AverageTemp.ToString("0.0") + "℃";
        }

        private void Export()
        {
            if (_records == null || _records.Count == 0)
            {
                Ui.Info(this, "当前查询结果为空，无法导出。");
                return;
            }
            using (var dialog = new SaveFileDialog())
            {
                dialog.Filter = "CSV 文件 (*.csv)|*.csv";
                dialog.FileName = "老化测试报表_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv";
                dialog.InitialDirectory = AppPaths.ExportDir;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                _services.Reports.ExportCsv(_records, dialog.FileName);
                Ui.Info(this, "已导出 " + _records.Count + " 条记录到：\n" + dialog.FileName);
            }
        }
    }
}
