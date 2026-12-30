using System;
using System.Reflection;
using System.Windows.Forms;
using XXT.Domain;

namespace XXT.UI
{
    /// <summary>界面控件中英文转换：递归处理 Text / 列头 / 下拉项 / 水印。</summary>
    public static class LocalizationUi
    {
        /// <summary>递归把控件上的中文文本（按钮/标签/列头/下拉项/水印）切换为当前语言；仅英文时转换。</summary>
        public static void Apply(Control root)
        {
            if (root == null || !Localization.IsEnglish) return;
            ApplyControl(root);
            foreach (Control c in root.Controls) Apply(c);
        }

        private static void GridCellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (!Localization.IsEnglish || e.Value == null) return;
            var s = e.Value as string;
            if (string.IsNullOrEmpty(s)) return;
            var tr = Localization.Tr(s);
            if (tr != s)
            {
                e.Value = tr;
                e.FormattingApplied = true;
            }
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
                    gv.CellFormatting -= GridCellFormatting;
                    gv.CellFormatting += GridCellFormatting;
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
                var cb = c as ComboBox;
                if (cb != null)
                {
                    for (var i = 0; i < cb.Items.Count; i++)
                    {
                        var s = cb.Items[i] as string;
                        if (s == null) continue;
                        var ts = Localization.T(s);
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
