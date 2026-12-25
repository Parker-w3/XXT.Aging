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

    public partial class ReportPage : UserControl, IPageActivated
    {
        private readonly AppServices _services;
        private IList<TestRecord> _records = new List<TestRecord>();
        private bool _built;

        public ReportPage()
        {
            InitializeComponent();
            WireEvents();
        }

        public ReportPage(AppServices services) : this()
        {
            _services = services;
            DoubleBuffered = true;
            _built = true;
        }

        private void WireEvents()
        {
            Ui.HookFitColumns(_grid);
            _dtFrom.Value = DateTime.Today;
            _dtTo.Value = DateTime.Today;
            _txtSn.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) Query(); };
            uIButton1.Click += delegate { Query(); };
            uIButton2.Click += delegate { Export(); };
        }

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
