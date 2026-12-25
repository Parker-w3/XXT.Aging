using System;
using System.IO;

namespace XXT.Infrastructure
{
    /// <summary>统一管理程序运行期的目录（数据、日志、报表、预览）。</summary>
    public static class AppPaths
    {
        private static string _baseDir;

        public static string BaseDir
        {
            get
            {
                if (string.IsNullOrEmpty(_baseDir))
                {
                    _baseDir = AppDomain.CurrentDomain.BaseDirectory;
                }
                return _baseDir;
            }
            set { _baseDir = value; }
        }

        public static string DataDir { get { return Ensure("data"); } }
        public static string LogDir { get { return Ensure("logs"); } }
        public static string ExportDir { get { return Ensure("exports"); } }
        public static string PreviewDir { get { return Ensure("preview"); } }

        public static string DbFile { get { return Path.Combine(DataDir, "xxt_aging.db"); } }

        public static string Ensure(string folder)
        {
            var dir = Path.Combine(BaseDir, folder);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return dir;
        }
    }
}
