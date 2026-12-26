using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using XXT.Infrastructure;

namespace XXT.Application
{
    /// <summary>
    /// 产品数据 CSV 记录器：每通道/每个产品一次测试生成一个 CSV 文件（UTF-8 BOM，Excel 直接打开），
    /// 表头固定列 + CAN 回读信号列，逐行追加并立即刷新（AutoFlush），测试结束关闭文件释放句柄。
    /// </summary>
    public sealed class ProductCsvRecorder : IDisposable
    {
        private sealed class WriterState
        {
            public StreamWriter Writer;
            public string FilePath;
        }

        private readonly SettingsService _settings;
        private readonly object _sync = new object();
        private readonly Dictionary<int, WriterState> _writers = new Dictionary<int, WriterState>();

        public ProductCsvRecorder(SettingsService settings)
        {
            _settings = settings;
        }

        /// <summary>解析并确保 CSV 保存目录存在（来自系统设置 CsvDirectory，留空默认 data\csv）。</summary>
        public string ResolveDirectory()
        {
            var dir = _settings.CsvDirectory;
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return dir;
        }

        /// <summary>生成唯一 CSV 文件路径：{条码}_{通道}_{开始时间}.csv（重复自动加序号）。</summary>
        public string BuildFilePath(string channelName, string sn, DateTime startedAt)
        {
            var dir = ResolveDirectory();
            var baseName = Sanitize(string.IsNullOrEmpty(sn) ? "NO_SN" : sn) + "_" + Sanitize(channelName) + "_" + startedAt.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            var path = Path.Combine(dir, baseName + ".csv");
            var seq = 2;
            while (File.Exists(path))
            {
                path = Path.Combine(dir, baseName + "_" + seq.ToString(CultureInfo.InvariantCulture) + ".csv");
                seq++;
            }
            return path;
        }

        public bool Open(int channelIndex, string filePath, IList<string> headers, out string error)
        {
            error = null;
            lock (_sync)
            {
                try
                {
                    CloseNoLock(channelIndex);
                    var dir = Path.GetDirectoryName(filePath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
                    var writer = new StreamWriter(fs, new UTF8Encoding(true)) { AutoFlush = true };
                    writer.WriteLine(CsvWriter.Join(headers ?? new List<string>()));
                    _writers[channelIndex] = new WriterState { Writer = writer, FilePath = filePath };
                    return true;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    Logger.Warn("创建产品数据 CSV 失败: " + filePath + " - " + ex.Message);
                    return false;
                }
            }
        }

        public bool Append(int channelIndex, IList<string> fields, out string error)
        {
            error = null;
            lock (_sync)
            {
                WriterState state;
                if (!_writers.TryGetValue(channelIndex, out state)) { error = "CSV 文件未打开"; return false; }
                try
                {
                    state.Writer.WriteLine(CsvWriter.Join(fields ?? new List<string>()));
                    return true;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    Logger.Warn("写入产品数据 CSV 失败: " + state.FilePath + " - " + ex.Message);
                    return false;
                }
            }
        }

        public bool IsOpen(int channelIndex)
        {
            lock (_sync) return _writers.ContainsKey(channelIndex);
        }

        public void Close(int channelIndex)
        {
            lock (_sync) CloseNoLock(channelIndex);
        }

        public void CloseAll()
        {
            lock (_sync)
            {
                foreach (var key in new List<int>(_writers.Keys)) CloseNoLock(key);
            }
        }

        private void CloseNoLock(int channelIndex)
        {
            WriterState state;
            if (!_writers.TryGetValue(channelIndex, out state)) return;
            _writers.Remove(channelIndex);
            try { state.Writer.Flush(); } catch { }
            try { state.Writer.Dispose(); } catch { }
        }

        private static string Sanitize(string text)
        {
            var t = (text ?? string.Empty).Trim();
            if (t.Length == 0) return "NA";
            var invalid = Path.GetInvalidFileNameChars();
            var chars = t.ToCharArray();
            var sb = new StringBuilder(chars.Length);
            foreach (var c in chars)
            {
                if (c == ' ' || Array.IndexOf(invalid, c) >= 0) sb.Append('_');
                else sb.Append(c);
            }
            var s = sb.ToString();
            return s.Length > 60 ? s.Substring(0, 60) : s;
        }

        public void Dispose()
        {
            CloseAll();
        }
    }
}
