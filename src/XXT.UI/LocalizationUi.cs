using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;
using XXT.Domain;

namespace XXT.UI
{
    /// <summary>界面控件中英文转换：递归处理 Text / 列头 / 下拉项 / 水印。</summary>
    public static class LocalizationUi
    {
        /// <summary>递归把控件上的中文文本（按钮/标签/列头/下拉项/水印）切换为当前语言；仅英文时转换。</summary>
        /// <summary>设备指标取值显示：英文模式下翻译常见取值与单位（开启/关闭/无 等）。</summary>
        public static string MetricDisplay(string value, string unit)
        {
            var v = value ?? string.Empty;
            if (Localization.IsEnglish)
            {
                if (v == "开启") v = "On";
                else if (v == "关闭") v = "Off";
                else if (v == "无") v = "None";
                else v = Localization.Tr(v);
            }
            var u = string.IsNullOrEmpty(unit) ? string.Empty : Localization.Tr(unit);
            return string.IsNullOrEmpty(u) ? v : v + " " + u;
        }

        public static void Apply(Control root)
        {
            if (root == null) return;
            // 无论当前语言如何，先为所有表格挂接数据错误抑制/格式化保护，避免下拉值不匹配等触发模态报错循环
            HookGrids(root);
            if (!Localization.IsEnglish) return;
            ApplyEnglish(root);
        }

        private static void ApplyEnglish(Control c)
        {
            ApplyControl(c);
            foreach (Control child in c.Controls) ApplyEnglish(child);
        }

        /// <summary>为表格挂接单元格格式化翻译与数据错误抑制（幂等，可重复调用）。</summary>
        public static void HookGrid(DataGridView gv)
        {
            if (gv == null) return;
            try
            {
                gv.CellFormatting -= GridCellFormatting;
                gv.CellFormatting += GridCellFormatting;
                gv.DataError -= GridDataError;
                gv.DataError += GridDataError;
            }
            catch { }
        }

        private static void HookGrids(Control root)
        {
            var gv = root as DataGridView;
            if (gv != null) HookGrid(gv);
            foreach (Control c in root.Controls) HookGrids(c);
        }

        private static readonly HashSet<string> RawUserProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Name", "Model", "Version", "RecipeName", "Sn", "Channel", "Operator", "UpdatedBy",
            "DisplayName", "UserName", "Remark", "Address", "DriverType", "BarcodeRuleText"
        };

        private static void GridCellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            try
            {
                if (!Localization.IsEnglish || e.Value == null) return;
                var grid = sender as DataGridView;
                if (grid == null || e.ColumnIndex < 0 || e.ColumnIndex >= grid.Columns.Count) return;
                if (grid.Name == "_gridCsv") return;
                var col = grid.Columns[e.ColumnIndex];
                if (col is DataGridViewComboBoxColumn) return;
                // 用户可自定义的名称/备注等保持原样，不随界面语言翻译（避免列表与编辑弹窗名称不一致）
                if (col.Name != "col_CanName" && RawUserProperties.Contains(col.DataPropertyName ?? string.Empty)) return;
                var s = e.Value as string;
                if (string.IsNullOrEmpty(s)) return;
                var tr = Localization.Tr(s);
                if (tr != s)
                {
                    e.Value = tr;
                    e.FormattingApplied = true;
                }
            }
            catch { }
        }

        private static void GridDataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            // 抑制 DataGridView 默认模态错误弹窗（下拉值/格式转换等局部异常不影响界面使用）
            try { e.ThrowException = false; } catch { }
        }

        private static void ApplyControl(Control c)
        {
            try
            {
                var text = c.Text;
                if (!string.IsNullOrEmpty(text))
                {
                    var tr = Localization.T(text);
                    if (!ReferenceEquals(tr, text) && tr != text) c.Text = tr;
                }
                var gv = c as DataGridView;
                if (gv != null)
                {
                    foreach (DataGridViewColumn col in gv.Columns)
                    {
                        var h = col.HeaderText;
                        if (!string.IsNullOrEmpty(h))
                        {
                            var th = Localization.T(h);
                            if (th != h) col.HeaderText = th;
                        }
                        var comboCol = col as DataGridViewComboBoxColumn;
                        if (comboCol != null)
                        {
                            for (var ci = 0; ci < comboCol.Items.Count; ci++)
                            {
                                var item = comboCol.Items[ci] as string;
                                if (item == null) continue;
                                var ti = Localization.T(item);
                                if (ti != item) comboCol.Items[ci] = ti;
                            }
                        }
                    }
                }
                var sw = c as Sunny.UI.UISwitch;
                if (sw != null)
                {
                    sw.ActiveText = Localization.T("开", "ON");
                    sw.InActiveText = Localization.T("关", "OFF");
                }
                var ucb = c as Sunny.UI.UIComboBox;
                if (ucb != null)
                {
                    var sel = ucb.SelectedIndex;
                    var changed = false;
                    for (var i = 0; i < ucb.Items.Count; i++)
                    {
                        var s = ucb.Items[i] as string;
                        if (s == null) continue;
                        var ts = Localization.Tr(s);
                        if (ts != s) { ucb.Items[i] = ts; changed = true; }
                    }
                    if (changed && sel >= 0) { try { ucb.SelectedIndex = sel; } catch { } }
                }
                var cb = c as ComboBox;
                if (cb != null)
                {
                    for (var i = 0; i < cb.Items.Count; i++)
                    {
                        var s = cb.Items[i] as string;
                        if (s == null) continue;
                        var ts = Localization.Tr(s);
                        if (ts != s) cb.Items[i] = ts;
                    }
                }
                var clb = c as CheckedListBox;
                if (clb != null)
                {
                    for (var i = 0; i < clb.Items.Count; i++)
                    {
                        var s = clb.Items[i] as string;
                        if (s == null) continue;
                        var ts = Localization.T(s);
                        if (ts != s) clb.Items[i] = ts;
                    }
                }
                foreach (var propName in new[] { "Watermark", "Placeholder", "Title", "Subtitle", "Unit" })
                {
                    var prop = c.GetType().GetProperty(propName, BindingFlags.Instance | BindingFlags.Public);
                    if (prop == null || prop.PropertyType != typeof(string) || !prop.CanWrite) continue;
                    var w = prop.GetValue(c, null) as string;
                    if (!string.IsNullOrEmpty(w))
                    {
                        var tw = Localization.T(w);
                        if (tw != w) prop.SetValue(c, tw, null);
                    }
                }
            }
            catch { }
        }
    }
}
