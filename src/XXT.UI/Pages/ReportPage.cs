using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Globalization;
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
    }

    public partial class ReportPage : UserControl, IPageActivated
    {
        private const int MaxGridRows = 3000;
        private const int MaxChartPoints = 2000;

        private sealed class CsvColumnItem
        {
            public int Index;
            public string Header;
            public override string ToString() { return Header ?? string.Empty; }
        }

        private readonly AppServices _services;
        private IList<TestRecord> _records = new List<TestRecord>();
        private bool _built;

        private CsvDocument _csvDoc;
        private string _csvLoadedPath = string.Empty;
        private readonly List<string> _csvFilePaths = new List<string>();
        private bool _csvComboLoading;
        private bool _csvColumnLoading;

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

            // 历史 CSV 查看与勾选列绘图
            _cmbCsvFile.SelectedIndexChanged += delegate
            {
                if (_csvComboLoading || _csvFilePaths.Count == 0) return;
                var idx = _cmbCsvFile.SelectedIndex;
                if (idx >= 0 && idx < _csvFilePaths.Count) LoadCsvFile(_csvFilePaths[idx]);
            };
            _btnCsvReload.Click += delegate { RefreshCsvFileList(); };
            _btnCsvOpen.Click += delegate { OpenCsvWithDialog(); };
            _btnCsvClear.Click += delegate { ClearCsvChecked(); };
            _cmbCsvX.SelectedIndexChanged += delegate
            {
                if (_csvColumnLoading) return;
                RebuildCsvColumnList(false);
                UpdateCsvChart();
            };
            _clCsvColumns.ItemCheck += delegate
            {
                if (_clCsvColumns.IsHandleCreated)
                {
                    try { BeginInvoke(new Action(UpdateCsvChart)); } catch { }
                }
            };
            _csvChartCard.Resize += delegate { if (_built) LayoutCsvChartCard(); };
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (!_built) return;
            if (_toolbar == null || _gridCard == null || _csvBar == null) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            _toolbar.SetBounds(0, 0, w, 70);
            const int top = 76;
            int recordsH = Math.Max(150, Math.Min(240, (int)Math.Round((h - top) * 0.30)));
            _gridCard.SetBounds(0, top, w, recordsH);
            int barY = top + recordsH + 6;
            _csvBar.SetBounds(0, barY, w, 42);
            _lblCsvInfo.SetBounds(648, 10, Math.Max(80, w - 656), 22);
            int contentY = barY + 46;
            int contentH = Math.Max(120, h - contentY - 4);
            int dataW = Math.Max(420, (int)Math.Round(w * 0.60));
            _csvDataCard.SetBounds(0, contentY, dataW, contentH);
            _csvChartCard.SetBounds(dataW + 6, contentY, Math.Max(300, w - dataW - 6), contentH);
            LayoutCsvChartCard();
        }

        private void LayoutCsvChartCard()
        {
            if (!_built || _csvChartCard == null) return;
            int cw = _csvChartCard.ClientSize.Width;
            int ch = _csvChartCard.ClientSize.Height;
            if (cw <= 0 || ch <= 0) return;
            _btnCsvClear.SetBounds(Math.Max(300, cw - 90), 4, 80, 30);
            _clCsvColumns.SetBounds(10, 40, Math.Max(120, cw - 20), 100);
            _csvChart.SetBounds(10, 146, Math.Max(120, cw - 20), Math.Max(80, ch - 156));
        }

        public void OnActivated()
        {
            Query();
            RefreshCsvFileList();
        }

        // ---------------- 测试记录查询 / 导出（原有功能） ----------------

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

        // ---------------- 历史产品数据 CSV 查看与绘图 ----------------

        /// <summary>刷新 CSV 文件下拉列表（来自系统设置中的 CSV 保存目录）；已有查看内容时保持当前文件。</summary>
        private void RefreshCsvFileList()
        {
            if (_services == null) return;
            _csvFilePaths.Clear();
            var dir = _services.Settings.CsvDirectory;
            try
            {
                if (Directory.Exists(dir))
                {
                    var files = new DirectoryInfo(dir).GetFiles("*.csv")
                        .OrderByDescending(f => f.LastWriteTime)
                        .ThenByDescending(f => f.Name)
                        .Select(f => f.FullName)
                        .ToList();
                    _csvFilePaths.AddRange(files);
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("读取 CSV 目录失败: " + ex.Message);
            }

            _csvComboLoading = true;
            _cmbCsvFile.Items.Clear();
            foreach (var f in _csvFilePaths) _cmbCsvFile.Items.Add(Path.GetFileName(f));
            var idx = _csvFilePaths.FindIndex(p => string.Equals(p, _csvLoadedPath, StringComparison.OrdinalIgnoreCase));
            if (idx < 0 && _csvFilePaths.Count > 0) idx = 0;
            if (idx >= 0) _cmbCsvFile.SelectedIndex = idx;
            _csvComboLoading = false;

            if (idx >= 0)
            {
                if (!string.Equals(_csvFilePaths[idx], _csvLoadedPath, StringComparison.OrdinalIgnoreCase))
                {
                    if (!LoadCsvFile(_csvFilePaths[idx], false) && _lblCsvInfo != null)
                    {
                        _lblCsvInfo.Text = "无法读取 " + Path.GetFileName(_csvFilePaths[idx]) + "（可能被其它程序占用或文件为空）";
                    }
                }
                else
                {
                    UpdateCsvInfo();
                }
            }
            else if (string.IsNullOrEmpty(_csvLoadedPath) || !File.Exists(_csvLoadedPath))
            {
                ClearCsvView(dir);
            }
            else
            {
                UpdateCsvInfo();
            }
        }

        private void ClearCsvView(string dir)
        {
            _csvDoc = null;
            _csvLoadedPath = string.Empty;
            _csvColumnLoading = true;
            _gridCsv.DataSource = null;
            _cmbCsvX.Items.Clear();
            _clCsvColumns.Items.Clear();
            _csvColumnLoading = false;
            _csvChart.SetSeries(null, CsvAxisKind.Numeric, DateTime.MinValue, "暂无历史 CSV 数据（运行测试后自动生成，或点击「打开 CSV…」）");
            if (_lblCsvInfo != null) _lblCsvInfo.Text = "CSV 目录：" + (dir ?? string.Empty) + "（暂无 CSV 文件）";
        }

        private void OpenCsvWithDialog()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "打开历史产品数据 CSV";
                dlg.Filter = "CSV 文件 (*.csv)|*.csv|所有文件 (*.*)|*.*";
                try { dlg.InitialDirectory = _services.Settings.CsvDirectory; } catch { }
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                LoadCsvFile(dlg.FileName);
            }
        }

        /// <summary>打开并显示指定 CSV 文件（数据报表页与离线验收用）。</summary>
        public bool LoadCsvFile(string filePath, bool showError = true)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                {
                    if (showError) Ui.Error(this, "CSV 文件不存在：" + filePath);
                    return false;
                }
                var doc = CsvReader.Read(filePath);
                if (doc.Headers.Count == 0)
                {
                    if (showError) Ui.Error(this, "CSV 文件为空或缺少表头：" + filePath);
                    return false;
                }
                _csvDoc = doc;
                _csvLoadedPath = filePath;
                // 若该文件在 CSV 目录列表中，同步下拉选中项（打开 CSV… 选择目录外文件时保持原下拉）
                var listed = _csvFilePaths.FindIndex(p => string.Equals(p, filePath, StringComparison.OrdinalIgnoreCase));
                if (listed >= 0 && _cmbCsvFile.SelectedIndex != listed)
                {
                    _csvComboLoading = true;
                    _cmbCsvFile.SelectedIndex = listed;
                    _csvComboLoading = false;
                }
                PopulateCsvGrid();
                PopulateCsvColumns();
                UpdateCsvInfo();
                return true;
            }
            catch (Exception ex)
            {
                Logger.Warn("打开 CSV 文件失败: " + filePath + " - " + ex.Message);
                if (showError) Ui.Error(this, "打开 CSV 文件失败：" + ex.Message);
                return false;
            }
        }

        private void UpdateCsvInfo()
        {
            if (_lblCsvInfo == null) return;
            if (_csvDoc == null)
            {
                _lblCsvInfo.Text = "CSV 目录：" + (_services == null ? string.Empty : _services.Settings.CsvDirectory);
                return;
            }
            var rowsNote = _csvDoc.Rows.Count > MaxGridRows ? "（表格显示前 " + MaxGridRows + " 行）" : string.Empty;
            var dir = string.Empty;
            try { dir = Path.GetDirectoryName(_csvLoadedPath) ?? string.Empty; } catch { }
            _lblCsvInfo.Text = Path.GetFileName(_csvLoadedPath) + " · " + _csvDoc.Rows.Count + " 行 × " + _csvDoc.Headers.Count + " 列" + rowsNote + " · " + dir;
        }

        private void PopulateCsvGrid()
        {
            if (_csvDoc == null) { _gridCsv.DataSource = null; return; }
            var table = new DataTable();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var names = new List<string>();
            for (var i = 0; i < _csvDoc.Headers.Count; i++)
            {
                var header = (_csvDoc.Headers[i] ?? string.Empty).Trim();
                if (header.Length == 0) header = "列" + (i + 1);
                var name = header;
                var seq = 2;
                while (!used.Add(name)) { name = header + "_" + seq; seq++; }
                table.Columns.Add(name, typeof(string));
                names.Add(name);
            }
            var max = Math.Min(_csvDoc.Rows.Count, MaxGridRows);
            for (var r = 0; r < max; r++)
            {
                var src = _csvDoc.Rows[r];
                var row = table.NewRow();
                for (var c = 0; c < names.Count; c++)
                {
                    row[c] = c < src.Length ? (src[c] ?? string.Empty) : string.Empty;
                }
                table.Rows.Add(row);
            }
            _gridCsv.DataSource = null;
            _gridCsv.DataSource = table;
            _gridCsv.ClearSelection();
        }

        private void PopulateCsvColumns()
        {
            if (_csvDoc == null) return;
            _csvColumnLoading = true;
            _cmbCsvX.Items.Clear();
            foreach (var h in _csvDoc.Headers) _cmbCsvX.Items.Add(h ?? string.Empty);
            var xIdx = FindDefaultXColumn();
            if (_cmbCsvX.Items.Count > 0)
            {
                if (xIdx < 0) xIdx = 0;
                _cmbCsvX.SelectedIndex = Math.Max(0, Math.Min(_cmbCsvX.Items.Count - 1, xIdx));
            }
            _csvColumnLoading = false;
            RebuildCsvColumnList(true);
            UpdateCsvChart();
        }

        private int FindDefaultXColumn()
        {
            if (_csvDoc == null) return -1;
            for (var i = 0; i < _csvDoc.Headers.Count; i++)
            {
                var h = _csvDoc.Headers[i] ?? string.Empty;
                if (h.IndexOf("采集时间", StringComparison.OrdinalIgnoreCase) >= 0
                    || h.IndexOf("时间", StringComparison.OrdinalIgnoreCase) >= 0
                    || h.IndexOf("time", StringComparison.OrdinalIgnoreCase) >= 0
                    || h.IndexOf("日期", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return i;
                }
            }
            return -1;
        }

        private bool IsNumericCsvColumn(int colIndex)
        {
            if (_csvDoc == null || colIndex < 0 || colIndex >= _csvDoc.Headers.Count) return false;
            var check = Math.Min(_csvDoc.Rows.Count, 200);
            var valid = 0;
            for (var r = 0; r < check; r++)
            {
                var row = _csvDoc.Rows[r];
                if (colIndex >= row.Length) continue;
                var text = row[colIndex];
                if (string.IsNullOrWhiteSpace(text)) continue;
                double value;
                if (double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)) valid++;
            }
            return valid > 0;
        }

        /// <summary>按当前 X 轴列与数值列生成 Y 轴可选列清单（保留原勾选项；首次加载默认勾选第一列数值列）。</summary>
        private void RebuildCsvColumnList(bool firstLoad)
        {
            if (_csvDoc == null) return;
            var checkedHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var obj in _clCsvColumns.CheckedItems)
            {
                var it = obj as CsvColumnItem;
                if (it != null) checkedHeaders.Add(it.Header);
            }
            var xIdx = _cmbCsvX.SelectedIndex;
            // 首次加载默认勾选一列有代表性的测量值：优先“实测温度”，否则第一个数值列（非“运行秒”）
            var defaultCheckHeader = string.Empty;
            if (firstLoad && checkedHeaders.Count == 0)
            {
                string fallback = string.Empty;
                for (var i = 0; i < _csvDoc.Headers.Count; i++)
                {
                    if (i == xIdx || !IsNumericCsvColumn(i)) continue;
                    var h = _csvDoc.Headers[i] ?? string.Empty;
                    if (h.IndexOf("实测温度", StringComparison.OrdinalIgnoreCase) >= 0
                        || h.IndexOf("产品温度", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        defaultCheckHeader = h;
                        break;
                    }
                    if (fallback.Length == 0 && h.IndexOf("运行秒", StringComparison.OrdinalIgnoreCase) < 0) fallback = h;
                }
                if (defaultCheckHeader.Length == 0) defaultCheckHeader = fallback;
            }
            _clCsvColumns.BeginUpdate();
            try
            {
                _clCsvColumns.Items.Clear();
                var autoChecked = false;
                for (var i = 0; i < _csvDoc.Headers.Count; i++)
                {
                    if (i == xIdx) continue;
                    if (!IsNumericCsvColumn(i)) continue;
                    var header = _csvDoc.Headers[i] ?? ("列" + (i + 1));
                    var check = checkedHeaders.Contains(header);
                    if (!check && firstLoad && !autoChecked && checkedHeaders.Count == 0
                        && string.Equals(header, defaultCheckHeader, StringComparison.OrdinalIgnoreCase))
                    {
                        check = true;
                    }
                    var item = new CsvColumnItem { Index = i, Header = header };
                    var idx = _clCsvColumns.Items.Add(item);
                    if (check)
                    {
                        _clCsvColumns.SetItemChecked(idx, true);
                        if (!checkedHeaders.Contains(header)) autoChecked = true;
                    }
                }
            }
            finally
            {
                _clCsvColumns.EndUpdate();
            }
        }

        /// <summary>设置需要勾选绘图的列（用于离线验收/自动化展示），按列名精确匹配其余取消。</summary>
        public void SelectCsvColumns(params string[] headers)
        {
            if (_clCsvColumns == null) return;
            var set = new HashSet<string>(headers ?? new string[0], StringComparer.OrdinalIgnoreCase);
            _clCsvColumns.BeginUpdate();
            try
            {
                for (var i = 0; i < _clCsvColumns.Items.Count; i++)
                {
                    var it = _clCsvColumns.Items[i] as CsvColumnItem;
                    if (it == null) continue;
                    _clCsvColumns.SetItemChecked(i, set.Contains(it.Header));
                }
            }
            finally
            {
                _clCsvColumns.EndUpdate();
            }
            UpdateCsvChart();
        }

        private void ClearCsvChecked()
        {
            if (_clCsvColumns == null) return;
            _clCsvColumns.BeginUpdate();
            try
            {
                for (var i = 0; i < _clCsvColumns.Items.Count; i++) _clCsvColumns.SetItemChecked(i, false);
            }
            finally
            {
                _clCsvColumns.EndUpdate();
            }
            UpdateCsvChart();
        }

        private static bool TryParseCsvTime(string text, out DateTime value)
        {
            value = DateTime.MinValue;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var t = text.Trim();
            var formats = new[]
            {
                "yyyy-MM-dd HH:mm:ss.fff", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm",
                "yyyy/M/d HH:mm:ss.fff", "yyyy/M/d HH:mm:ss", "yyyy/MM/dd HH:mm:ss",
                "yyyy-MM-ddTHH:mm:ss.fff", "yyyy-MM-ddTHH:mm:ss"
            };
            if (DateTime.TryParseExact(t, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out value)) return true;
            return DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private CsvAxisKind AnalyzeXColumn(int xIndex, out DateTime origin)
        {
            origin = DateTime.MinValue;
            if (_csvDoc == null || xIndex < 0 || xIndex >= _csvDoc.Headers.Count) return CsvAxisKind.Category;
            var any = false;
            var allNum = true;
            var allTime = true;
            var minTime = DateTime.MaxValue;
            var check = Math.Min(_csvDoc.Rows.Count, 5000);
            for (var r = 0; r < check; r++)
            {
                var row = _csvDoc.Rows[r];
                if (xIndex >= row.Length) continue;
                var text = (row[xIndex] ?? string.Empty).Trim();
                if (text.Length == 0) continue;
                any = true;
                double dv;
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out dv))
                {
                    allTime = false;
                }
                else
                {
                    allNum = false;
                    DateTime dt;
                    if (TryParseCsvTime(text, out dt))
                    {
                        if (dt < minTime) minTime = dt;
                    }
                    else
                    {
                        allTime = false;
                    }
                }
                if (!allNum && !allTime) break;
            }
            if (!any) return CsvAxisKind.Category;
            if (allNum) return CsvAxisKind.Numeric;
            if (allTime)
            {
                origin = minTime == DateTime.MaxValue ? DateTime.Now : minTime;
                return CsvAxisKind.Time;
            }
            return CsvAxisKind.Category;
        }

        private static List<CsvSeriesPoint> DownsampleCsvPoints(List<CsvSeriesPoint> points, int maxPoints)
        {
            if (points.Count <= maxPoints) return points;
            var result = new List<CsvSeriesPoint>(maxPoints);
            var step = (points.Count - 1) / (double)(maxPoints - 1);
            for (var i = 0; i < maxPoints; i++)
            {
                var idx = (int)Math.Round(i * step);
                if (idx < 0) idx = 0;
                if (idx >= points.Count) idx = points.Count - 1;
                result.Add(points[idx]);
            }
            return result;
        }

        /// <summary>按勾选列生成曲线并刷新图表：X 轴可为时间列（采集时间）、数值列或分类列，Y 轴可多列同时绘制。</summary>
        private void UpdateCsvChart()
        {
            if (IsDisposed || _csvChart == null) return;
            if (_csvDoc == null || _csvDoc.Rows.Count == 0)
            {
                _csvChart.SetSeries(null, CsvAxisKind.Category, DateTime.MinValue, "请选择 CSV 文件查看数据");
                return;
            }
            var items = new List<CsvColumnItem>();
            foreach (var obj in _clCsvColumns.CheckedItems)
            {
                var it = obj as CsvColumnItem;
                if (it != null) items.Add(it);
            }
            if (items.Count == 0)
            {
                _csvChart.SetSeries(null, CsvAxisKind.Numeric, DateTime.MinValue, "请在右侧勾选需要绘图的列（Y 轴）");
                return;
            }
            var xIdx = _cmbCsvX.SelectedIndex;
            DateTime origin;
            var xKind = AnalyzeXColumn(xIdx, out origin);

            var seriesList = new List<CsvChartSeries>();
            for (var si = 0; si < items.Count; si++)
            {
                var col = items[si];
                var series = new CsvChartSeries
                {
                    Name = col.Header,
                    Color = CsvLineChart.Palette[si % CsvLineChart.Palette.Length]
                };
                for (var r = 0; r < _csvDoc.Rows.Count; r++)
                {
                    var row = _csvDoc.Rows[r];
                    if (col.Index < 0 || col.Index >= row.Length) continue;
                    var yText = (row[col.Index] ?? string.Empty).Trim();
                    if (yText.Length == 0) continue;
                    double y;
                    if (!double.TryParse(yText, NumberStyles.Float, CultureInfo.InvariantCulture, out y) || !IsFinite(y)) continue;
                    var xText = xIdx >= 0 && xIdx < row.Length ? (row[xIdx] ?? string.Empty).Trim() : string.Empty;
                    double x;
                    string label;
                    if (xKind == CsvAxisKind.Time)
                    {
                        DateTime dt;
                        if (!TryParseCsvTime(xText, out dt)) continue;
                        x = (dt - origin).TotalSeconds;
                        label = dt.ToString("HH:mm:ss");
                    }
                    else if (xKind == CsvAxisKind.Numeric)
                    {
                        if (!double.TryParse(xText, NumberStyles.Float, CultureInfo.InvariantCulture, out x) || !IsFinite(x)) continue;
                        label = xText;
                    }
                    else
                    {
                        x = r;
                        label = xText;
                    }
                    series.Points.Add(new CsvSeriesPoint { X = x, Y = y, Label = label });
                }
                if (series.Points.Count > MaxChartPoints) series.Points = DownsampleCsvPoints(series.Points, MaxChartPoints);
                if (series.Points.Count > 0) seriesList.Add(series);
            }
            if (seriesList.Count == 0)
            {
                _csvChart.SetSeries(null, xKind, origin, "所勾选的列没有可绘制的数值数据");
                return;
            }
            _csvChart.SetSeries(seriesList, xKind, origin, null);
        }
    }
}
