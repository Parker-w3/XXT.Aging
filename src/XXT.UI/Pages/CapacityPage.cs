using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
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
        /// <summary>对应的原始测试记录（双击行时用于定位 CSV 文件）。</summary>
        public TestRecord Record { get; set; }
    }

    /// <summary>产能统计页：按日期/条码/结果查询测试记录，统计良品、不良、良率与平均温度，并导出 CSV。</summary>
    public partial class CapacityPage : UserControl, IPageActivated
    {
        private readonly AppServices _services;
        private IList<TestRecord> _records = new List<TestRecord>();
        private bool _built;

        /// <summary>双击记录行请求打开对应 CSV：参数为 CSV 文件路径与条码。</summary>
        public event Action<string, string> OpenCsvRequested;

        public CapacityPage()
        {
            InitializeComponent();
            LocalizationUi.Apply(this);
            WireEvents();
        }

        public CapacityPage(AppServices services) : this()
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
            _grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e)
            {
                if (e.RowIndex < 0) return;
                var row = _grid.Rows[e.RowIndex].DataBoundItem as RecordRow;
                if (row == null || row.Record == null) return;
                OpenRecordCsv(row.Record);
            };
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (!_built) return;
            if (_toolbar == null || _gridCard == null) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            _toolbar.SetBounds(0, 0, w, 70);
            _gridCard.SetBounds(0, 76, w, Math.Max(150, h - 80));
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
                Operator = r.Operator,
                Record = r
            }).ToList();
            _grid.DataSource = new BindingList<RecordRow>(rows);
            _grid.ClearSelection();

            var summary = _services.Reports.Summarize(_records);
            _lblSummary.Text = Localization.Tr("共 " + summary.Total + " 条记录　·　良品 " + summary.Pass + "　·　不良 " + summary.Fail + "　·　良率 " + summary.YieldPercent.ToString("0.0") + "%　·　平均温度 " + summary.AverageTemp.ToString("0.0") + "℃　·　双击记录查看 CSV 报表");
        }

        /// <summary>双击记录：定位该记录对应的产品 CSV 并通知主窗体在「数据报表」页打开。</summary>
        private void OpenRecordCsv(TestRecord record)
        {
            var path = ResolveCsvPath(record);
            if (string.IsNullOrEmpty(path))
            {
                Ui.Info(this, "未找到条码 " + (record.Sn ?? string.Empty) + " 对应的 CSV 文件（可能已被清理或不在 CSV 保存目录中）。");
                return;
            }
            var handler = OpenCsvRequested;
            if (handler != null) handler(path, record.Sn ?? string.Empty);
        }

        /// <summary>解析记录对应的 CSV 文件：优先使用记录中保存的路径，其次按「条码_通道_开始时间」在 CSV 目录中查找。</summary>
        private string ResolveCsvPath(TestRecord record)
        {
            if (record == null) return null;
            var saved = (record.CsvPath ?? string.Empty).Trim();
            if (saved.Length > 0 && File.Exists(saved)) return saved;
            try
            {
                var dir = _services.Settings.CsvDirectory;
                if (!Directory.Exists(dir)) return null;
                var files = Directory.GetFiles(dir, "*.csv");
                if (files.Length == 0) return null;
                var sn = record.Sn ?? string.Empty;
                var ch = record.Channel ?? string.Empty;
                var stamp = record.StartTime == DateTime.MinValue ? string.Empty : record.StartTime.ToString("yyyyMMdd_HHmmss");
                if (sn.Length > 0 && ch.Length > 0 && stamp.Length > 0)
                {
                    foreach (var f in files)
                    {
                        var name = Path.GetFileName(f);
                        if (name.StartsWith(sn + "_" + ch + "_" + stamp, StringComparison.OrdinalIgnoreCase)) return f;
                    }
                }
                // 兜底：按条码 + 通道匹配最近修改的文件
                if (sn.Length > 0)
                {
                    var cand = files.Where(f => Path.GetFileName(f).IndexOf(sn, StringComparison.OrdinalIgnoreCase) >= 0
                                                && (ch.Length == 0 || Path.GetFileName(f).IndexOf("_" + ch + "_", StringComparison.OrdinalIgnoreCase) >= 0))
                        .OrderByDescending(f => File.GetLastWriteTime(f)).FirstOrDefault();
                    if (!string.IsNullOrEmpty(cand)) return cand;
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("查找记录对应 CSV 失败: " + ex.Message);
            }
            return null;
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
                dialog.Filter = Localization.T("CSV 文件 (*.csv)|*.csv", "CSV files (*.csv)|*.csv");
                dialog.FileName = Localization.T("老化测试报表_", "AgingReport_") + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv";
                dialog.InitialDirectory = AppPaths.ExportDir;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                _services.Reports.ExportCsv(_records, dialog.FileName);
                Ui.Info(this, "已导出 " + _records.Count + " 条记录到：\n" + dialog.FileName);
            }
        }
    }
}
