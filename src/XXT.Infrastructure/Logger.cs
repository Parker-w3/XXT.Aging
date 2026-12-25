using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace XXT.Infrastructure
{
    public enum LogLevel
    {
        Debug,
        Info,
        Warn,
        Error
    }

    /// <summary>线程安全的轻量文件日志，同时通过事件供界面实时显示。</summary>
    public static class Logger
    {
        private static readonly object Sync = new object();
        private static bool _initialized;

        /// <summary>任意一条日志写入后触发，参数为格式化后的整行文本。可能在后台线程触发。</summary>
        public static event Action<string> LogWritten;

        public static void Debug(string message) { Write(LogLevel.Debug, message); }
        public static void Info(string message) { Write(LogLevel.Info, message); }
        public static void Warn(string message) { Write(LogLevel.Warn, message); }
        public static void Error(string message) { Write(LogLevel.Error, message); }
        public static void Error(string message, Exception ex) { Write(LogLevel.Error, message + " : " + (ex == null ? string.Empty : ex.Message)); }

        public static void Write(LogLevel level, string message)
        {
            EnsureInit();
            var now = DateTime.Now;
            var line = string.Format("[{0:HH:mm:ss}] [{1}] {2}", now, Tag(level), message);
            lock (Sync)
            {
                try
                {
                    var file = Path.Combine(AppPaths.LogDir, now.ToString("yyyy-MM-dd") + ".log");
                    File.AppendAllText(file, line + Environment.NewLine, Encoding.UTF8);
                }
                catch
                {
                    // 日志本身失败时不抛出，避免影响主业务
                }
            }
            var handler = LogWritten;
            if (handler != null)
            {
                try { handler(line); } catch { }
            }
        }

        /// <summary>读取当日日志最后若干行（用于界面启动时回显历史日志）。</summary>
        public static string[] Tail(int maxLines)
        {
            try
            {
                var file = Path.Combine(AppPaths.LogDir, DateTime.Now.ToString("yyyy-MM-dd") + ".log");
                if (!File.Exists(file)) return new string[0];
                var lines = File.ReadAllLines(file, Encoding.UTF8);
                if (maxLines <= 0 || lines.Length <= maxLines) return lines;
                return lines.Skip(lines.Length - maxLines).ToArray();
            }
            catch
            {
                return new string[0];
            }
        }

        private static void EnsureInit()
        {
            if (_initialized) return;
            lock (Sync)
            {
                if (_initialized) return;
                _initialized = true;
            }
        }

        private static string Tag(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Debug: return "DBG";
                case LogLevel.Warn: return "WRN";
                case LogLevel.Error: return "ERR";
                default: return "INF";
            }
        }
    }
}
