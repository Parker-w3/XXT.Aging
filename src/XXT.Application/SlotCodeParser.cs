using System;
using System.Text.RegularExpressions;

using XXT.Domain;

namespace XXT.Application
{
    /// <summary>位置码解析结果（库位、行、列均为 0 起始索引）。</summary>
    public class SlotPosition
    {
        public int CabinetIndex { get; set; }
        public int Row { get; set; }
        public int Col { get; set; }
        public int SlotIndex { get; set; }
        public int ChannelIndex { get; set; }
    }

    /// <summary>
    /// 位置码解析与格式化（忽略大小写、空格及全角连接符）。支持以下写法：
    ///   A-01 / A01 / A1   → 库位 A 的第 1 个位置（顺序位号，从 1 开始）
    ///   A101              → 库位 A 第 1 行第 1 列（首位行号 + 两位列号，如 A102=第 1 行第 2 列）
    ///   A1-2 / A1_2       → 库位 A 第 1 行第 2 列（显式行列写法）
    /// </summary>
    public static class SlotCodeParser
    {
        private static readonly Regex TwoPart = new Regex(@"^([A-Z])(\d+)[\-_,](\d+)$", RegexOptions.Compiled);
        private static readonly Regex Simple = new Regex(@"^([A-Z])[\-_]?(\d+)$", RegexOptions.Compiled);

        public static bool TryParse(string code, int cabinetCount, int slotRows, int slotCols, out SlotPosition position, out string error)
        {
            position = null;
            error = null;
            if (string.IsNullOrWhiteSpace(code)) { error = "位置码为空，请扫描位置码。"; return false; }
            var text = Normalize(code);
            if (text.Length == 0) { error = "位置码为空，请扫描位置码。"; return false; }

            cabinetCount = Math.Max(1, cabinetCount);
            slotRows = Math.Max(1, slotRows);
            slotCols = Math.Max(1, slotCols);
            var per = slotRows * slotCols;

            var cab = -1;
            var row = -1;
            var col = -1;
            var slot = -1;

            var m = TwoPart.Match(text);
            if (m.Success)
            {
                cab = m.Groups[1].Value[0] - 'A';
                int r, c;
                if (!int.TryParse(m.Groups[2].Value, out r) || !int.TryParse(m.Groups[3].Value, out c))
                {
                    error = "位置码格式无效：" + code.Trim();
                    return false;
                }
                row = r - 1;
                col = c - 1;
            }
            else
            {
                m = Simple.Match(text);
                if (!m.Success)
                {
                    error = "位置码格式无效：" + code.Trim() + "（示例：A-01、A01 或 A101）";
                    return false;
                }
                cab = m.Groups[1].Value[0] - 'A';
                var digits = m.Groups[2].Value;
                int value;
                if (!int.TryParse(digits, out value) || value <= 0)
                {
                    error = "位置码位号无效：" + code.Trim();
                    return false;
                }
                // 三位且首位非 0（如 A101）优先按「行 + 两位列」解释；不满足行列范围时退回顺序位号
                if (digits.Length == 3 && digits[0] != '0')
                {
                    var r = digits[0] - '0';
                    var c = value % 100;
                    if (r >= 1 && r <= slotRows && c >= 1 && c <= slotCols)
                    {
                        row = r - 1;
                        col = c - 1;
                    }
                }
                if (row < 0 && value >= 1 && value <= per)
                {
                    slot = value - 1;
                    row = slot / slotCols;
                    col = slot % slotCols;
                }
            }

            if (cab < 0 || cab >= cabinetCount)
            {
                error = "位置码对应的库位不存在：" + code.Trim() + "（当前共 " + cabinetCount + " 个库位）";
                return false;
            }
            if (row < 0 || row >= slotRows || col < 0 || col >= slotCols)
            {
                error = "位置码超出当前布局范围：" + code.Trim() + "（库位内为 " + slotRows + " 行 × " + slotCols + " 列）";
                return false;
            }

            slot = row * slotCols + col;
            position = new SlotPosition
            {
                CabinetIndex = cab,
                Row = row,
                Col = col,
                SlotIndex = slot,
                ChannelIndex = cab * per + slot
            };
            return true;
        }

        public static string Normalize(string code)
        {
            if (code == null) return string.Empty;
            var chars = new char[code.Length];
            var n = 0;
            foreach (var ch in code.Trim().ToUpperInvariant())
            {
                if (char.IsWhiteSpace(ch)) continue;
                var c = ch;
                if (c == '\uFF0D' || c == '\u2014' || c == '\u2013' || c == '\u2010' || c == '\u2212') c = '-';
                chars[n++] = c;
            }
            return new string(chars, 0, n);
        }

        /// <summary>格式化为顺序位号（如 A-01），用于界面显示与日志。</summary>
        public static string FormatPosition(int channelIndex, int slotRows, int slotCols)
        {
            var per = Math.Max(1, slotRows * slotCols);
            var cab = channelIndex / per;
            var slot = channelIndex % per;
            return SettingsService.CabinetLetter(cab) + "-" + (slot + 1).ToString("00");
        }

        /// <summary>人类可读的位置描述，例如「库位 A 第 1 行第 1 列（A1）」。</summary>
        public static string Describe(int channelIndex, int slotRows, int slotCols)
        {
            var per = Math.Max(1, slotRows * slotCols);
            var cols = Math.Max(1, slotCols);
            var cab = channelIndex / per;
            var slot = channelIndex % per;
            var letter = SettingsService.CabinetLetter(cab);
            var row = slot / cols;
            var col = slot % cols;
            if (Localization.IsEnglish) return "Cabinet " + letter + " Row " + (row + 1) + " Col " + (col + 1) + " (" + letter + (slot + 1) + ")";
            return "库位 " + letter + " 第 " + (row + 1) + " 行第 " + (col + 1) + " 列（" + letter + (slot + 1) + "）";
        }
    }
}
