using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using XXT.Domain;
using XXT.Infrastructure;

namespace XXT.Application
{
    public class ReportSummary
    {
        public int Total { get; set; }
        public int Pass { get; set; }
        public int Fail { get; set; }
        public int Aborted { get; set; }
        public double YieldPercent { get { return Total == 0 ? 0 : Pass * 100.0 / Total; } }
        public double AverageTemp { get; set; }
    }

    public class ReportService
    {
        private readonly ITestRecordRepository _records;

        public ReportService(ITestRecordRepository records)
        {
            _records = records;
        }

        public IList<TestRecord> Query(DateTime? from, DateTime? to, string sn, TestResult? result)
        {
            return _records.Query(from, to, sn, result);
        }

        public ReportSummary Summarize(IList<TestRecord> records)
        {
            var summary = new ReportSummary();
            if (records == null) return summary;
            summary.Total = records.Count;
            summary.Pass = records.Count(r => r.Result == TestResult.Pass);
            summary.Fail = records.Count(r => r.Result == TestResult.Fail);
            summary.Aborted = records.Count(r => r.Result == TestResult.Aborted);
            summary.AverageTemp = records.Count == 0 ? 0 : records.Average(r => r.AvgTemp);
            return summary;
        }

        public string ExportCsv(IList<TestRecord> records, string filePath)
        {
            var headers = new List<string> { "完成时间", "起始时间", "条码", "机种", "配方", "通道", "结果", "平均温度(℃)", "最高温度(℃)", "最低温度(℃)", "时长(分)", "操作员", "备注" };
            var rows = (records ?? new List<TestRecord>()).Select(r => new[]
            {
                r.EndTime.ToString("yyyy-MM-dd HH:mm:ss"),
                r.StartTime.ToString("yyyy-MM-dd HH:mm:ss"),
                r.Sn,
                r.Model,
                r.RecipeName,
                r.Channel,
                DisplayNames.Of(r.Result),
                r.AvgTemp.ToString("0.0"),
                r.MaxTemp.ToString("0.0"),
                r.MinTemp.ToString("0.0"),
                r.DurationMinutes.ToString(),
                r.Operator,
                r.Remark
            });
            CsvWriter.Write(filePath, headers, rows);
            Logger.Info("测试记录已导出: " + filePath + "，共 " + (records == null ? 0 : records.Count) + " 条");
            return filePath;
        }

        public int CleanupExpired(int retentionDays)
        {
            var removed = _records.Cleanup(DateTime.Now.AddDays(-Math.Max(1, retentionDays)));
            Logger.Info("清理过期测试记录 " + removed + " 条（保留 " + retentionDays + " 天）");
            return removed;
        }
    }
}
