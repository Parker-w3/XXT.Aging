using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Domain;

namespace XXT.UI
{
    public class ColSpec
    {
        public string Header;
        public string Property;
        public int Weight;
        public bool Fill = true;
        public string Format;
        public Color? ForeColor;
        public bool Bold;
    }

    /// <summary>SunnyUI 控件统一外观与常用控件工厂。</summary>
    public static class Ui
    {
        private static Icon _appIcon;
        private static Bitmap _appLogo;
        private static bool _appIconLoaded;
        private static System.IO.MemoryStream _appIconStream;

        /// <summary>应用图标（嵌入资源 ITC.ico）；加载失败返回 null。</summary>
        public static Icon AppIcon
        {
            get
            {
                if (!_appIconLoaded)
                {
                    _appIconLoaded = true;
                    try
                    {
                        var asm = typeof(Ui).Assembly;
                        using (var s = asm.GetManifestResourceStream("XXT.UI.Resources.ITC.ico"))
                        {
                            if (s != null)
                            {
                                _appIconStream = new System.IO.MemoryStream();
                                s.CopyTo(_appIconStream);
                                _appIconStream.Position = 0;
                                _appIcon = new Icon(_appIconStream);
                            }
                        }
                    }
                    catch { _appIcon = null; }
                }
                return _appIcon;
            }
        }

        /// <summary>应用图标的位图版本（供 PictureBox / 自绘品牌区使用），缓存复用。</summary>
        public static Bitmap AppLogo
        {
            get
            {
                if (_appLogo == null)
                {
                    var icon = AppIcon;
                    if (icon != null)
                    {
                        try { _appLogo = icon.ToBitmap(); } catch { _appLogo = null; }
                    }
                }
                return _appLogo;
            }
        }

        /// <summary>为窗体设置应用图标（标题栏 / 任务栏 / Alt-Tab / 窗口菜单）。</summary>
        public static void ApplyIcon(Form form)
        {
            if (form == null) return;
            var icon = AppIcon;
            if (icon == null) return;
            try { form.Icon = icon; } catch { }
        }

        /// <summary>为图片控件设置应用图标位图（设计器中的 _picIcon 等）。</summary>
        public static void ApplyLogo(PictureBox box)
        {
            if (box == null) return;
            try { box.Image = AppLogo; } catch { }
        }

        public static void StyleGrid(UIDataGridView grid)
        {
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.None;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.GridColor = Theme.Divider;
            grid.EnableHeadersVisualStyles = false;
            grid.RowHeadersVisible = false;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.AllowUserToOrderColumns = false;
            grid.MultiSelect = false;
            grid.ReadOnly = true;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.AutoGenerateColumns = false;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            grid.SizeChanged += delegate { FitColumns(grid); };
            grid.DataBindingComplete += delegate { FitColumns(grid); };
            LocalizationUi.HookGrid(grid);
            grid.Font = Theme.Font(9.2f);
            grid.RowTemplate.Height = 36;
            grid.ColumnHeadersHeight = 36;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(225, 230, 235),
                ForeColor = Color.FromArgb(58, 70, 80),
                Font = Theme.Font(9f, FontStyle.Bold),
                SelectionBackColor = Color.FromArgb(225, 230, 235),
                SelectionForeColor = Color.FromArgb(58, 70, 80),
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 4, 0)
            };
            grid.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.White,
                ForeColor = Theme.Text,
                SelectionBackColor = Theme.SelectedBg,
                SelectionForeColor = Theme.Text,
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 4, 0)
            };
            grid.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(246, 248, 250),
                ForeColor = Theme.Text,
                SelectionBackColor = Theme.SelectedBg,
                SelectionForeColor = Theme.Text,
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 4, 0)
            };
        }

        public static void AddColumns(UIDataGridView grid, IEnumerable<ColSpec> specs)
        {
            grid.Columns.Clear();
            foreach (var spec in specs)
            {
                var col = new DataGridViewTextBoxColumn
                {
                    HeaderText = spec.Header,
                    DataPropertyName = spec.Property,
                    Name = "col_" + spec.Property,
                    FillWeight = spec.Weight,
                    AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                    SortMode = DataGridViewColumnSortMode.NotSortable,
                    // Tag 约定：正数=弹性权重，负数=固定像素宽度
                    Tag = spec.Fill ? spec.Weight : -spec.Weight
                };
                if (!spec.Fill) col.Width = spec.Weight;
                if (!string.IsNullOrEmpty(spec.Format)) col.DefaultCellStyle.Format = spec.Format;
                if (spec.ForeColor.HasValue) col.DefaultCellStyle.ForeColor = spec.ForeColor.Value;
                if (spec.Bold) col.DefaultCellStyle.Font = Theme.Font(9.2f, FontStyle.Bold);
                grid.Columns.Add(col);
            }
        }

        /// <summary>为使用设计器布局的表格挂接列宽自适应事件（取代原 StyleGrid 中的事件挂接）。</summary>
        public static void HookFitColumns(DataGridView grid)
        {
            if (grid == null) return;
            grid.SizeChanged += delegate { FitColumns(grid); };
            grid.DataBindingComplete += delegate { FitColumns(grid); };
            LocalizationUi.HookGrid(grid);
        }

        [ThreadStatic]
        private static bool _fittingColumns;

        /// <summary>按列权重自适应分配列宽（避免系统 Fill 模式在绑定数据源后列宽异常）。</summary>
        public static void FitColumns(DataGridView grid)
        {
            if (grid == null || grid.Columns.Count == 0) return;
            // 防止设置列宽触发滚动条/尺寸变化再次进入，造成界面线程反复重排卡死
            if (_fittingColumns) return;
            _fittingColumns = true;
            try
            {
                FitColumnsCore(grid);
            }
            finally
            {
                _fittingColumns = false;
            }
        }

        private static void FitColumnsCore(DataGridView grid)
        {
            var avail = grid.ClientSize.Width;
            if (avail <= 8) return;
            // 行数超出可显示高度时预留竖向滚动条宽度，避免出现横向滚动条
            var rowH = grid.RowTemplate.Height > 0 ? grid.RowTemplate.Height : 30;
            var headerH = grid.ColumnHeadersVisible ? grid.ColumnHeadersHeight : 0;
            if (headerH + grid.Rows.Count * rowH + 2 > grid.ClientSize.Height)
            {
                avail -= SystemInformation.VerticalScrollBarWidth;
            }
            var totalWeight = 0;
            var fixedWidth = 0;
            foreach (DataGridViewColumn c in grid.Columns)
            {
                var tag = c.Tag is int ? (int)c.Tag : 0;
                if (tag < 0) fixedWidth += -tag;
                else if (tag > 0) totalWeight += tag;
            }
            var remaining = Math.Max(0, avail - fixedWidth);
            // 计算每列表头文本所需最小宽度，英文模式下避免列头被截断或遮挡
            var headerFont = grid.ColumnHeadersDefaultCellStyle != null && grid.ColumnHeadersDefaultCellStyle.Font != null
                ? grid.ColumnHeadersDefaultCellStyle.Font : grid.Font;
            var minWidths = new int[grid.Columns.Count];
            var widthTmp = new int[grid.Columns.Count];
            for (var i = 0; i < grid.Columns.Count; i++)
            {
                var c = grid.Columns[i];
                var tag = c.Tag is int ? (int)c.Tag : 0;
                if (tag < 0) { c.Width = -tag; minWidths[i] = c.Width; continue; }
                var hw = string.IsNullOrEmpty(c.HeaderText) ? 0 : TextRenderer.MeasureText(c.HeaderText, headerFont).Width + 24;
                minWidths[i] = Math.Max(28, hw);
            }
            var widths = new int[grid.Columns.Count];
            var sum = 0;
            for (var i = 0; i < grid.Columns.Count; i++)
            {
                var tag = grid.Columns[i].Tag is int ? (int)grid.Columns[i].Tag : 0;
                if (tag <= 0) { widths[i] = minWidths[i]; continue; }
                widthTmp[i] = totalWeight > 0 ? (int)Math.Round((double)remaining * tag / totalWeight) : minWidths[i];
                widths[i] = Math.Max(widthTmp[i], minWidths[i]);
                sum += widths[i];
            }
            if (sum > remaining)
            {
                var excess = sum - remaining;
                var shrinkable = 0;
                for (var i = 0; i < grid.Columns.Count; i++) shrinkable += Math.Max(0, widths[i] - minWidths[i]);
                if (shrinkable > 0)
                {
                    var factor = Math.Min(1.0, (double)excess / shrinkable);
                    for (var i = 0; i < grid.Columns.Count; i++)
                    {
                        var canShrink = Math.Max(0, widths[i] - minWidths[i]);
                        widths[i] -= (int)Math.Round(canShrink * factor);
                    }
                }
            }
            var sumAfter = 0;
            for (var i = 0; i < grid.Columns.Count; i++)
            {
                var tag = grid.Columns[i].Tag is int ? (int)grid.Columns[i].Tag : 0;
                if (tag > 0) sumAfter += widths[i];
            }
            if (sumAfter > remaining)
            {
                var extra = sumAfter - remaining;
                for (var i = grid.Columns.Count - 1; i >= 0 && extra > 0; i--)
                {
                    var tag = grid.Columns[i].Tag is int ? (int)grid.Columns[i].Tag : 0;
                    if (tag <= 0) continue;
                    var slack = widths[i] - minWidths[i];
                    if (slack <= 0) continue;
                    var cut = Math.Min(slack, extra);
                    widths[i] -= cut;
                    extra -= cut;
                }
            }
            var usedFlex = 0;
            var lastFlexible = -1;
            for (var i = 0; i < grid.Columns.Count; i++)
            {
                var tag = grid.Columns[i].Tag is int ? (int)grid.Columns[i].Tag : 0;
                if (tag > 0) lastFlexible = i;
            }
            for (var i = 0; i < grid.Columns.Count; i++)
            {
                var c = grid.Columns[i];
                var tag = c.Tag is int ? (int)c.Tag : 0;
                if (tag < 0) continue;
                if (totalWeight <= 0 || tag <= 0) continue;
                var w = widths[i];
                if (i == lastFlexible && sum <= remaining) w = Math.Max(minWidths[i], remaining - usedFlex);
                c.Width = Math.Max(24, w);
                usedFlex += c.Width;
            }
        }

        public static UIButton Button(string text, Color fill, int width = 96, int height = 36, EventHandler onClick = null)
        {
            var button = new UIButton
            {
                Text = text,
                Size = new Size(width, height),
                Radius = 2,
                Font = Theme.Font(9.2f, FontStyle.Bold),
                FillColor = fill,
                FillHoverColor = Theme.Lighten(fill, 0.10),
                FillPressColor = Theme.Darken(fill, 0.12),
                FillSelectedColor = fill,
                RectColor = Theme.Darken(fill, 0.18),
                ForeColor = Color.White,
                Cursor = Cursors.Hand,
                StyleCustomMode = true
            };
            if (onClick != null) button.Click += onClick;
            return button;
        }

        public static UIButton GhostButton(string text, Color accent, int width = 96, int height = 36, EventHandler onClick = null)
        {
            var button = new UIButton
            {
                Text = text,
                Size = new Size(width, height),
                Radius = 2,
                Font = Theme.Font(9.2f, FontStyle.Bold),
                FillColor = Color.White,
                FillHoverColor = Color.FromArgb(236, 241, 245),
                FillPressColor = Color.FromArgb(222, 229, 235),
                FillSelectedColor = Color.White,
                RectColor = Theme.BorderStrong,
                RectHoverColor = accent,
                ForeColor = accent,
                Cursor = Cursors.Hand,
                StyleCustomMode = true
            };
            if (onClick != null) button.Click += onClick;
            return button;
        }

        public static UITextBox TextBox(int width, string watermark = null, int height = 36)
        {
            var box = new UITextBox
            {
                Size = new Size(width, height),
                Radius = 2,
                Font = Theme.Font(9.2f),
                FillColor = Color.White,
                RectColor = Theme.BorderStrong,
                ForeColor = Theme.Text,
                Watermark = watermark ?? string.Empty,
                WatermarkColor = Theme.LightText,
                StyleCustomMode = true
            };
            return box;
        }

        public static UIComboBox Combo(int width, IEnumerable<string> items, int height = 36)
        {
            var combo = new UIComboBox
            {
                Size = new Size(width, height),
                Radius = 2,
                Font = Theme.Font(9.2f),
                FillColor = Color.White,
                RectColor = Theme.BorderStrong,
                ForeColor = Theme.Text,
                StyleCustomMode = true
            };
            if (items != null)
            {
                foreach (var item in items) combo.Items.Add(item);
            }
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
            return combo;
        }

        public static UILabel Label(string text, float size = 9.5f, Color? color = null, bool bold = false)
        {
            return new UILabel
            {
                Text = text,
                Font = Theme.Font(size, bold ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = color ?? Theme.Text,
                AutoSize = true,
                StyleCustomMode = true
            };
        }

        public static UISwitch Switch(bool active)
        {
            return new UISwitch
            {
                Active = active,
                Size = new Size(56, 24),
                Radius = 3,
                ActiveColor = Theme.Primary,
                InActiveColor = Color.FromArgb(176, 186, 196),
                ButtonColor = Color.White,
                StyleCustomMode = true
            };
        }

        public static void Info(Control owner, string text, string title = "提示")
        {
            MessageBox.Show(owner == null ? null : owner.FindForm(), Localization.Tr(text), Localization.Tr(title), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        public static bool Confirm(Control owner, string text, string title = "请确认")
        {
            return MessageBox.Show(owner == null ? null : owner.FindForm(), Localization.Tr(text), Localization.Tr(title), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
        }

        public static void Error(Control owner, string text, string title = "操作失败")
        {
            MessageBox.Show(owner == null ? null : owner.FindForm(), Localization.Tr(text), Localization.Tr(title), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        public static void SetDoubleBuffered(Control control)
        {
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(control, true, null);
        }
    }
}
