using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace XXT.Infrastructure
{
    /// <summary>CSV 文件内容（首行为表头，其余为数据行）。</summary>
    public class CsvDocument
    {
        public string FilePath { get; set; }
        public List<string> Headers { get; private set; }
        public List<string[]> Rows { get; private set; }

        public CsvDocument()
        {
            Headers = new List<string>();
            Rows = new List<string[]>();
        }
    }

    /// <summary>
    /// CSV 读取器（支持 UTF-8 BOM 与 Excel 转义规则：逗号、引号、字段内换行）。
    /// 供数据报表打开历史产品数据 CSV 查看与绘图使用。
    /// </summary>
    public static class CsvReader
    {
        public static CsvDocument Read(string filePath, int maxRows = 200000)
        {
            var doc = new CsvDocument { FilePath = filePath };
            // 使用 FileShare.ReadWrite 打开：正在采集写入中的 CSV 也能同时打开查看（Excel 打开时同理）
            using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(stream, Encoding.UTF8, true))
            {
                ParseInto(reader, doc, maxRows);
            }
            return doc;
        }

        public static CsvDocument Parse(string text, int maxRows = 200000)
        {
            var doc = new CsvDocument();
            using (var reader = new StringReader(text ?? string.Empty))
            {
                ParseInto(reader, doc, maxRows);
            }
            return doc;
        }

        private static void ParseInto(TextReader reader, CsvDocument doc, int maxRows)
        {
            var fields = new List<string>();
            var sb = new StringBuilder();
            var inQuotes = false;
            var rowHasContent = false;
            int ch;
            while ((ch = reader.Read()) >= 0)
            {
                var c = (char)ch;
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (reader.Peek() == '"') { sb.Append('"'); reader.Read(); }
                        else inQuotes = false;
                    }
                    else
                    {
                        sb.Append(c);
                    }
                    continue;
                }
                if (c == '"')
                {
                    inQuotes = true;
                    rowHasContent = true;
                }
                else if (c == ',')
                {
                    fields.Add(sb.ToString());
                    sb.Length = 0;
                    rowHasContent = true;
                }
                else if (c == '\r' || c == '\n')
                {
                    if (c == '\r' && reader.Peek() == '\n') reader.Read();
                    if (rowHasContent || sb.Length > 0 || fields.Count > 0)
                    {
                        fields.Add(sb.ToString());
                        sb.Length = 0;
                        AddRow(doc, fields);
                        fields.Clear();
                    }
                    rowHasContent = false;
                    if (maxRows > 0 && doc.Rows.Count >= maxRows) return;
                }
                else
                {
                    sb.Append(c);
                }
            }
            if (rowHasContent || sb.Length > 0 || fields.Count > 0)
            {
                fields.Add(sb.ToString());
                AddRow(doc, fields);
            }
        }

        private static void AddRow(CsvDocument doc, List<string> fields)
        {
            if (doc.Headers.Count == 0)
            {
                foreach (var f in fields) doc.Headers.Add((f ?? string.Empty).Trim());
                return;
            }
            // 跳过完全空白的行
            var allBlank = true;
            for (var i = 0; i < fields.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(fields[i])) { allBlank = false; break; }
            }
            if (allBlank) return;
            doc.Rows.Add(fields.ToArray());
        }
    }
}
