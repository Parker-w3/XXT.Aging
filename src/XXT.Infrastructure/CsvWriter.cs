using System.Collections.Generic;
using System.IO;
using System.Text;

namespace XXT.Infrastructure
{
    /// <summary>CSV 导出工具（UTF-8 BOM，Excel 直接打开不乱码）。</summary>
    public static class CsvWriter
    {
        public static void Write(string filePath, IList<string> headers, IEnumerable<string[]> rows)
        {
            var dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            var sb = new StringBuilder();
            sb.AppendLine(Join(headers));
            foreach (var row in rows)
            {
                sb.AppendLine(Join(row));
            }
            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(true));
        }

        private static string Join(IList<string> values)
        {
            if (values == null) return string.Empty;
            var parts = new string[values.Count];
            for (var i = 0; i < values.Count; i++)
            {
                var v = values[i] ?? string.Empty;
                if (v.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0)
                {
                    v = "\"" + v.Replace("\"", "\"\"") + "\"";
                }
                parts[i] = v;
            }
            return string.Join(",", parts);
        }
    }
}
