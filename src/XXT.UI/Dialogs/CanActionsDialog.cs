using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using Newtonsoft.Json;
using XXT.Domain;

namespace XXT.UI.Dialogs
{
    public class CanActionRow
    {
        public int Seq { get; set; }
        public string Name { get; set; }
        /// <summary>中文发送时机（进入步骤时 / 每个周期 / 离开步骤时），保存时转为 Enter/Periodic/Exit。</summary>
        public string TimingText { get; set; }
        public string FrameId { get; set; }
        public string DataHex { get; set; }
        public string ExpectRxId { get; set; }
        public int TimeoutMs { get; set; }
        public bool MarkLit { get; set; }
        public bool FailOnTimeout { get; set; }
        public string Remark { get; set; }
    }

    /// <summary>单个步骤的 CAN 指令编辑：进入/周期/离开本步时发送的帧与期望应答。</summary>
    public partial class CanActionsDialog : Form
    {
        private readonly BindingList<CanActionRow> _rows = new BindingList<CanActionRow>();

        public CanActionsDialog()
        {
            InitializeComponent();
            Ui.ApplyIcon(this);
            Ui.ApplyLogo(_picIcon);
            LocalizationUi.Apply(this);
            WireEvents();
        }

        public CanActionsDialog(string json, string title = null) : this()
        {
            if (!string.IsNullOrWhiteSpace(title))
            {
                Text = title;
                uILabel1.Text = title;
            }
            LoadRows(json);
            _grid.DataSource = _rows;
            if (Localization.IsEnglish)
            {
                // 英文列头较长：按内容重新分配列宽，避免截断与横向滚动
                colSeq.Width = 44;
                colName.Width = 112;
                colTiming.Width = 126;
                colFrameId.Width = 82;
                colDataHex.Width = 90;
                colExpect.Width = 118;
                colTimeout.Width = 98;
                colMarkLit.Width = 70;
                colFailOnTimeout.Width = 116;
                colRemark.Width = 94;
            }
        }

        public string ResultJson { get; private set; }

        private void WireEvents()
        {
            chromeButton1.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            _btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            _btnOk.Click += delegate { Save(); };
            _btnAdd.Click += delegate
            {
                _grid.EndEdit();
                _rows.Add(new CanActionRow
                {
                    Seq = _rows.Count + 1,
                    Name = Localization.T("指令 ", "Action ") + (_rows.Count + 1),
                    TimingText = Localization.T("进入步骤时", "On Step Enter"),
                    FrameId = "0x101",
                    DataHex = string.Empty,
                    ExpectRxId = string.Empty,
                    TimeoutMs = 200,
                    MarkLit = false,
                    FailOnTimeout = true,
                    Remark = string.Empty
                });
            };
            _btnRemove.Click += delegate
            {
                _grid.EndEdit();
                if (_grid.CurrentRow == null) return;
                var index = _grid.CurrentRow.Index;
                if (index >= 0 && index < _rows.Count) _rows.RemoveAt(index);
            };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            };
            MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && e.Y < 34) Native.DragWindow(this, this, e);
            };
            Paint += delegate(object s, PaintEventArgs e)
            {
                var g = e.Graphics;
                using (var chrome = new SolidBrush(Theme.Chrome)) g.FillRectangle(chrome, 0, 0, Width, 34);
                using (var accent = new Pen(Theme.Primary, 2f)) g.DrawLine(accent, 0, 34, Width, 34);
                using (var pen = new Pen(Theme.BorderStrong, 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            };
        }

        private static string ToChineseTiming(string timing)
        {
            var t = (timing ?? "Enter").Trim();
            if (string.Equals(t, "Periodic", StringComparison.OrdinalIgnoreCase)) return "每个周期";
            if (string.Equals(t, "Exit", StringComparison.OrdinalIgnoreCase)) return "离开步骤时";
            return "进入步骤时";
        }

        private static string ToEnglishTiming(string text)
        {
            var t = (text ?? string.Empty).Trim();
            if (t == "每个周期" || t == "Every Cycle" || string.Equals(t, "Periodic", StringComparison.OrdinalIgnoreCase)) return "Periodic";
            if (t == "离开步骤时" || t == "On Step Exit" || string.Equals(t, "Exit", StringComparison.OrdinalIgnoreCase)) return "Exit";
            return "Enter";
        }

        private void LoadRows(string json)
        {
            _rows.Clear();
            if (string.IsNullOrWhiteSpace(json)) return;
            try
            {
                var list = JsonConvert.DeserializeObject<List<RecipeCanAction>>(json);
                if (list == null) return;
                var seq = 0;
                foreach (var a in list)
                {
                    if (a == null) continue;
                    seq++;
                    _rows.Add(new CanActionRow
                    {
                        Seq = seq,
                        Name = a.Name ?? string.Empty,
                        TimingText = Localization.IsEnglish ? Localization.Tr(ToChineseTiming(a.Timing)) : ToChineseTiming(a.Timing),
                        FrameId = a.FrameId ?? string.Empty,
                        DataHex = a.DataHex ?? string.Empty,
                        ExpectRxId = a.ExpectRxId ?? string.Empty,
                        TimeoutMs = a.TimeoutMs <= 0 ? 200 : a.TimeoutMs,
                        MarkLit = a.MarkLit,
                        FailOnTimeout = a.FailOnTimeout,
                        Remark = a.Remark ?? string.Empty
                    });
                }
            }
            catch (Exception ex)
            {
                Ui.Error(this, "CAN 指令数据解析失败：" + ex.Message);
            }
        }

        private void Save()
        {
            _grid.EndEdit();
            var list = new List<RecipeCanAction>();
            var seq = 0;
            foreach (var row in _rows)
            {
                seq++;
                var timing = ToEnglishTiming(row.TimingText);
                list.Add(new RecipeCanAction
                {
                    Seq = seq,
                    Name = string.IsNullOrWhiteSpace(row.Name) ? Localization.T("指令 ", "Action ") + seq : row.Name.Trim(),
                    StepSeq = 0,
                    Timing = timing,
                    FrameId = (row.FrameId ?? string.Empty).Trim(),
                    DataHex = (row.DataHex ?? string.Empty).Trim().Replace(" ", string.Empty),
                    ExpectRxId = (row.ExpectRxId ?? string.Empty).Trim(),
                    TimeoutMs = row.TimeoutMs <= 0 ? 200 : row.TimeoutMs,
                    MarkLit = row.MarkLit,
                    FailOnTimeout = row.FailOnTimeout,
                    Remark = row.Remark ?? string.Empty
                });
            }
            ResultJson = JsonConvert.SerializeObject(list, Formatting.None);
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
