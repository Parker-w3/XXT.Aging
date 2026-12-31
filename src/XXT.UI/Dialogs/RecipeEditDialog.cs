using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Newtonsoft.Json;
using Sunny.UI;
using XXT.Application;
using XXT.Domain;

namespace XXT.UI.Dialogs
{
    /// <summary>配方步骤编辑行：含本步骤判定限值与 CAN 指令（每个步骤可独立设置）。</summary>
    public class RecipeStepRow
    {
        public RecipeStepRow()
        {
            CanEnable = true;
            CanActionsJson = "[]";
        }

        public int Seq { get; set; }
        public string Name { get; set; }
        public int DurationSeconds { get; set; }
        public double SetTemperature { get; set; }
        public double SetHumidity { get; set; }
        public double SetVoltage { get; set; }
        public double SetCurrent { get; set; }
        public bool LoadOn { get; set; }
        public int LoopStartSeq { get; set; }
        public int LoopCount { get; set; }
        public string ChannelScope { get; set; }
        public bool CanEnable { get; set; }
        public string Remark { get; set; }
        public double MinVoltage { get; set; }
        public double MaxVoltage { get; set; }
        public double MinCurrent { get; set; }
        public double MaxCurrent { get; set; }
        public double MinTemp { get; set; }
        public double MaxTemp { get; set; }
        public double MinHumidity { get; set; }
        public double MaxHumidity { get; set; }
        public bool RequireLit { get; set; }
        public string CanActionsJson { get; set; }

        /// <summary>表格显示用：本步限值摘要。</summary>
        public string LimitsText
        {
            get
            {
                var parts = new List<string>();
                if (MinVoltage > 0 || MaxVoltage > 0) parts.Add(Range(MinVoltage, MaxVoltage) + "V");
                if (MinCurrent > 0 || MaxCurrent > 0) parts.Add(Range(MinCurrent, MaxCurrent) + "A");
                if (MinTemp > 0 || MaxTemp > 0) parts.Add(Range(MinTemp, MaxTemp) + "℃");
                if (MinHumidity > 0 || MaxHumidity > 0) parts.Add(Range(MinHumidity, MaxHumidity) + "%RH");
                if (RequireLit) parts.Add("点亮");
                return parts.Count == 0 ? "不判定" : string.Join(" · ", parts.ToArray());
            }
        }

        /// <summary>表格显示用：本步 CAN 指令条数。</summary>
        public string CanText
        {
            get
            {
                if (string.IsNullOrWhiteSpace(CanActionsJson) || CanActionsJson.Trim() == "[]") return "—";
                try
                {
                    var list = JsonConvert.DeserializeObject<List<RecipeCanAction>>(CanActionsJson);
                    return list == null || list.Count == 0 ? "—" : list.Count + " 条";
                }
                catch { return "格式错误"; }
            }
        }

        private static string Range(double min, double max)
        {
            var inv = CultureInfo.InvariantCulture;
            if (min > 0 && max > 0) return min.ToString("0.###", inv) + "~" + max.ToString("0.###", inv);
            if (min > 0) return "≥" + min.ToString("0.###", inv);
            return "≤" + max.ToString("0.###", inv);
        }
    }

    /// <summary>配方新增/编辑对话框：步骤级限值与 CAN 指令。</summary>
    public partial class RecipeEditDialog : Form
    {
        private AppServices _services;
        private Recipe _editing;
        private BindingList<RecipeStepRow> _steps;

        public RecipeEditDialog()
        {
            InitializeComponent();
            Ui.ApplyIcon(this);
            Ui.ApplyLogo(_picIcon);
            LocalizationUi.Apply(this);
            if (Localization.IsEnglish)
            {
                // 英文列头/步骤名较长，重新分配列权重避免步骤名截断
                colName.Tag = 150; colName.FillWeight = 150F;
                colLimits.Tag = 150; colLimits.FillWeight = 150F;
                colCan.Tag = 74; colCan.FillWeight = 74F;
                colRemark.Tag = 80; colRemark.FillWeight = 80F;
            }
            WireEvents();
        }

        public RecipeEditDialog(AppServices services, Recipe existing) : this()
        {
            _services = services;
            _editing = existing;
            LoadData();
        }

        public Recipe Result { get; private set; }

        private void WireEvents()
        {
            Ui.HookFitColumns(_grid);
            chromeButton1.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            uIButton1.Click += delegate { AddStep(); };
            uIButton2.Click += delegate { RemoveStep(); };
            uIButton3.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            uIButton4.Click += delegate { Save(); };
            _grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e)
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == colLimits.Index) EditStepLimits();
                else if (e.RowIndex >= 0 && e.ColumnIndex == colCan.Index) EditStepCanActions();
            };
            _grid.CellMouseEnter += delegate(object s, DataGridViewCellEventArgs e)
            {
                if (e.RowIndex >= 0 && (e.ColumnIndex == colLimits.Index || e.ColumnIndex == colCan.Index)) _grid.Cursor = Cursors.Hand;
            };
            _grid.CellMouseLeave += delegate { _grid.Cursor = Cursors.Default; };
            _grid.CurrentCellDirtyStateChanged += delegate
            {
                if (_grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _grid.CellValueChanged += delegate { RefreshTempChart(); };
            _txtTarget.TextChanged += delegate { RefreshTempChart(); };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            };
            MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && e.Y < 56 && e.X < Width - 60) Native.DragWindow(this, this, e);
            };
            Paint += delegate(object s, PaintEventArgs e)
            {
                var g = e.Graphics;
                using (var chrome = new SolidBrush(Theme.Chrome))
                {
                    g.FillRectangle(chrome, 0, 0, Width, 34);
                }
                using (var accent = new Pen(Theme.Primary, 2f))
                {
                    g.DrawLine(accent, 0, 34, Width, 34);
                }
                using (var pen = new Pen(Theme.BorderStrong, 1f))
                {
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                }
            };
            Resize += delegate { ApplyRegion(); };
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyRegion();
        }

        private void ApplyRegion()
        {
            if (Width <= 0 || Height <= 0) return;
            Region = null;
        }

        private void LoadData()
        {
            Text = _editing == null ? Localization.T("新增配方", "New Recipe") : Localization.T("编辑配方", "Edit Recipe");
            uILabel1.Text = Text;
            _steps = new BindingList<RecipeStepRow>();
            if (_editing != null)
            {
                _txtName.Text = _editing.Name;
                _txtModel.Text = _editing.Model;
                _txtVersion.Text = _editing.Version;
                _txtTarget.Text = _editing.TargetTemp.ToString("0.#", CultureInfo.InvariantCulture);
                _txtTolerance.Text = _editing.Tolerance.ToString("0.#", CultureInfo.InvariantCulture);
                _txtMinutes.Text = _editing.TotalMinutes.ToString();
                _txtDescription.Text = _editing.Description;
                _txtBarcodeRule.Text = _editing.BarcodeRule ?? string.Empty;
                _txtBarcodeLength.Text = _editing.BarcodeLength > 0 ? _editing.BarcodeLength.ToString() : "0";
                _swEnabled.Active = _editing.Enabled;
                if (_editing.Steps != null)
                {
                    foreach (var s in _editing.Steps)
                    {
                        _steps.Add(new RecipeStepRow
                        {
                            Seq = s.Seq,
                            Name = s.Name,
                            DurationSeconds = s.DurationSeconds,
                            SetTemperature = s.SetTemperature,
                            SetHumidity = s.SetHumidity,
                            SetVoltage = s.SetVoltage,
                            SetCurrent = s.SetCurrent,
                            LoadOn = s.LoadOn,
                            LoopStartSeq = s.LoopStartSeq,
                            LoopCount = s.LoopCount,
                            ChannelScope = s.ChannelScope,
                            CanEnable = s.CanEnable,
                            Remark = s.Remark,
                            MinVoltage = s.MinVoltage,
                            MaxVoltage = s.MaxVoltage,
                            MinCurrent = s.MinCurrent,
                            MaxCurrent = s.MaxCurrent,
                            MinTemp = s.MinTemp,
                            MaxTemp = s.MaxTemp,
                            MinHumidity = s.MinHumidity,
                            MaxHumidity = s.MaxHumidity,
                            RequireLit = s.RequireLit,
                            CanActionsJson = string.IsNullOrWhiteSpace(s.CanActionsJson) ? "[]" : s.CanActionsJson
                        });
                    }
                }
            }
            else
            {
                _txtVersion.Text = "V1.0";
                _txtTolerance.Text = "3";
                _txtMinutes.Text = "240";
                _txtDescription.Text = string.Empty;
                _txtBarcodeRule.Text = string.Empty;
                _txtBarcodeLength.Text = "0";
                _swEnabled.Active = true;
                _steps.Add(new RecipeStepRow { Seq = 1, Name = Localization.T("恒温老化", "Constant Temp Aging"), DurationSeconds = 3600, SetTemperature = 50, SetVoltage = 24, SetCurrent = 2, LoadOn = true, Remark = string.Empty });
            }
            Renumber();
            _grid.DataSource = _steps;
            RefreshTempChart();
        }

        private RecipeStepRow CurrentRow()
        {
            if (_grid.CurrentRow == null) return null;
            var row = _grid.CurrentRow.DataBoundItem as RecipeStepRow;
            if (row != null) return row;
            var index = _grid.CurrentRow.Index;
            return index >= 0 && index < _steps.Count ? _steps[index] : null;
        }

        private void EditStepLimits()
        {
            _grid.EndEdit();
            var row = CurrentRow();
            if (row == null) { Ui.Info(this, "请先在表格中选中要设置的步骤。"); return; }
            var scratch = new Recipe();
            CopyRowToRecipe(row, scratch);
            using (var dlg = new LimitsDialog(scratch, Localization.Tr("第 " + row.Seq + " 步 · 判定限值")))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    CopyRecipeToRow(scratch, row);
                    _steps.ResetBindings();
                }
            }
        }

        private void EditStepCanActions()
        {
            _grid.EndEdit();
            var row = CurrentRow();
            if (row == null) { Ui.Info(this, "请先在表格中选中要设置的步骤。"); return; }
            using (var dlg = new CanActionsDialog(row.CanActionsJson, Localization.Tr("第 " + row.Seq + " 步 · CAN 指令")))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    row.CanActionsJson = string.IsNullOrWhiteSpace(dlg.ResultJson) ? "[]" : dlg.ResultJson;
                    _steps.ResetBindings();
                }
            }
        }

        private void AddStep()
        {
            _grid.EndEdit();
            var row = new RecipeStepRow
            {
                Seq = _steps.Count + 1,
                Name = "步骤 " + (_steps.Count + 1),
                DurationSeconds = 1800,
                SetTemperature = 50,
                SetVoltage = 24,
                SetCurrent = 2,
                LoadOn = true,
                Remark = string.Empty
            };
            // 新步骤默认沿用上一步的限值（通常各步限值相近，只需改差异项）
            if (_steps.Count > 0) CopyLimits(_steps[_steps.Count - 1], row);
            _steps.Add(row);
            Renumber();
            RefreshTempChart();
        }

        private void RemoveStep()
        {
            _grid.EndEdit();
            if (_grid.CurrentRow == null) return;
            var index = _grid.CurrentRow.Index;
            if (index >= 0 && index < _steps.Count)
            {
                _steps.RemoveAt(index);
                Renumber();
                RefreshTempChart();
            }
        }

        private void Renumber()
        {
            for (var i = 0; i < _steps.Count; i++) _steps[i].Seq = i + 1;
            _grid.Refresh();
        }

        private void Save()
        {
            double target, tolerance;
            int minutes;
            if (string.IsNullOrWhiteSpace(_txtName.Text)) { Ui.Error(this, "请填写配方名称。"); return; }
            if (string.IsNullOrWhiteSpace(_txtModel.Text)) { Ui.Error(this, "请填写适用机种。"); return; }
            if (!double.TryParse(_txtTarget.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out target)) { Ui.Error(this, "目标温度格式不正确。"); return; }
            if (!double.TryParse(_txtTolerance.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tolerance)) { Ui.Error(this, "温度公差格式不正确。"); return; }
            if (!int.TryParse(_txtMinutes.Text.Trim(), out minutes)) { Ui.Error(this, "总时长格式不正确。"); return; }
            int barcodeLength;
            var lengthText = (_txtBarcodeLength.Text ?? string.Empty).Trim();
            if (lengthText.Length == 0) lengthText = "0";
            if (!int.TryParse(lengthText, out barcodeLength) || barcodeLength < 0 || barcodeLength > 128) { Ui.Error(this, "条码长度格式不正确（0~128，0 表示不限制）。"); return; }
            if (_steps.Count == 0) { Ui.Error(this, "请至少添加一个老化步骤。"); return; }

            _grid.EndEdit();
            var recipe = _editing == null ? new Recipe() : _services.Recipes.GetById(_editing.Id) ?? new Recipe();
            recipe.Name = _txtName.Text.Trim();
            recipe.Model = _txtModel.Text.Trim();
            recipe.Version = string.IsNullOrWhiteSpace(_txtVersion.Text) ? "V1.0" : _txtVersion.Text.Trim();
            recipe.Description = _txtDescription.Text.Trim();
            recipe.BarcodeRule = (_txtBarcodeRule.Text ?? string.Empty).Trim();
            recipe.BarcodeLength = barcodeLength;
            recipe.TargetTemp = target;
            recipe.Tolerance = tolerance;
            recipe.TotalMinutes = minutes;
            recipe.Enabled = _swEnabled.Active;
            // 限值与 CAN 指令按步骤保存（配方级字段清空，仅保留步骤级）
            recipe.MinVoltage = recipe.MaxVoltage = recipe.MinCurrent = recipe.MaxCurrent = 0;
            recipe.MinTemp = recipe.MaxTemp = recipe.MinHumidity = recipe.MaxHumidity = 0;
            recipe.RequireLit = false;
            recipe.CanActionsJson = "[]";
            recipe.Steps = new List<RecipeStep>();
            for (var i = 0; i < _steps.Count; i++)
            {
                var row = _steps[i];
                recipe.Steps.Add(new RecipeStep
                {
                    Seq = i + 1,
                    Name = string.IsNullOrWhiteSpace(row.Name) ? "步骤 " + (i + 1) : row.Name,
                    DurationSeconds = row.DurationSeconds,
                    SetTemperature = row.SetTemperature,
                    SetHumidity = row.SetHumidity,
                    SetVoltage = row.SetVoltage,
                    SetCurrent = row.SetCurrent,
                    LoadOn = row.LoadOn,
                    LoopStartSeq = row.LoopStartSeq,
                    LoopCount = row.LoopCount,
                    ChannelScope = row.ChannelScope ?? string.Empty,
                    CanEnable = row.CanEnable,
                    Remark = row.Remark,
                    MinVoltage = row.MinVoltage,
                    MaxVoltage = row.MaxVoltage,
                    MinCurrent = row.MinCurrent,
                    MaxCurrent = row.MaxCurrent,
                    MinTemp = row.MinTemp,
                    MaxTemp = row.MaxTemp,
                    MinHumidity = row.MinHumidity,
                    MaxHumidity = row.MaxHumidity,
                    RequireLit = row.RequireLit,
                    CanActionsJson = string.IsNullOrWhiteSpace(row.CanActionsJson) ? "[]" : row.CanActionsJson
                });
            }
            Result = recipe;
            DialogResult = DialogResult.OK;
            Close();
        }

        /// <summary>按当前步骤表（含循环展开）刷新步骤温度曲线。</summary>
        private void RefreshTempChart()
        {
            if (_tempChart == null || _steps == null) return;
            double target;
            if (!double.TryParse((_txtTarget.Text ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out target) || target <= 0) target = 25;
            _tempChart.SetSteps(BuildChartSteps(_steps, target));
        }

        /// <summary>与引擎相同的循环展开规则生成曲线数据：循环块内步骤标记 Cycle/LoopCount，便于曲线着色与标注。</summary>
        private static List<RecipeChartStep> BuildChartSteps(IList<RecipeStepRow> rows, double defaultTemp)
        {
            var result = new List<RecipeChartStep>();
            if (rows == null) return result;
            var sourceStart = new int[rows.Count];
            for (var i = 0; i < rows.Count; i++)
            {
                if (result.Count >= 2000) break;
                var s = rows[i];
                sourceStart[i] = result.Count;
                result.Add(new RecipeChartStep
                {
                    Seq = s.Seq,
                    Name = s.Name ?? string.Empty,
                    Temp = s.SetTemperature > 0 ? s.SetTemperature : defaultTemp,
                    DurationSeconds = s.DurationSeconds
                });
                var loops = s.LoopCount;
                if (loops > 1 && s.LoopStartSeq >= 1 && s.LoopStartSeq <= s.Seq)
                {
                    var startRow = -1;
                    for (var k = 0; k < rows.Count; k++)
                    {
                        if (rows[k].Seq == s.LoopStartSeq) { startRow = k; break; }
                    }
                    var blockStart = startRow >= 0 ? sourceStart[startRow] : sourceStart[i];
                    if (blockStart < 0 || blockStart > result.Count - 1) blockStart = result.Count - 1;
                    var block = new List<RecipeChartStep>();
                    for (var k = blockStart; k < result.Count; k++)
                    {
                        result[k].Cycle = 1;
                        result[k].LoopCount = loops;
                        block.Add(CloneChartStep(result[k]));
                    }
                    for (var rep = 2; rep <= loops && result.Count < 2000; rep++)
                    {
                        foreach (var b in block)
                        {
                            if (result.Count >= 2000) break;
                            var c = CloneChartStep(b);
                            c.Cycle = rep;
                            c.LoopCount = loops;
                            result.Add(c);
                        }
                    }
                }
            }
            return result;
        }

        private static RecipeChartStep CloneChartStep(RecipeChartStep s)
        {
            return new RecipeChartStep { Seq = s.Seq, Name = s.Name, Temp = s.Temp, DurationSeconds = s.DurationSeconds, Cycle = s.Cycle, LoopCount = s.LoopCount };
        }

        private static void CopyLimits(RecipeStepRow from, RecipeStepRow to)
        {
            if (from == null || to == null) return;
            to.MinVoltage = from.MinVoltage;
            to.MaxVoltage = from.MaxVoltage;
            to.MinCurrent = from.MinCurrent;
            to.MaxCurrent = from.MaxCurrent;
            to.MinTemp = from.MinTemp;
            to.MaxTemp = from.MaxTemp;
            to.MinHumidity = from.MinHumidity;
            to.MaxHumidity = from.MaxHumidity;
            to.RequireLit = from.RequireLit;
        }

        private static void CopyRowToRecipe(RecipeStepRow row, Recipe recipe)
        {
            recipe.MinVoltage = row.MinVoltage;
            recipe.MaxVoltage = row.MaxVoltage;
            recipe.MinCurrent = row.MinCurrent;
            recipe.MaxCurrent = row.MaxCurrent;
            recipe.MinTemp = row.MinTemp;
            recipe.MaxTemp = row.MaxTemp;
            recipe.MinHumidity = row.MinHumidity;
            recipe.MaxHumidity = row.MaxHumidity;
            recipe.RequireLit = row.RequireLit;
        }

        private static void CopyRecipeToRow(Recipe recipe, RecipeStepRow row)
        {
            row.MinVoltage = recipe.MinVoltage;
            row.MaxVoltage = recipe.MaxVoltage;
            row.MinCurrent = recipe.MinCurrent;
            row.MaxCurrent = recipe.MaxCurrent;
            row.MinTemp = recipe.MinTemp;
            row.MaxTemp = recipe.MaxTemp;
            row.MinHumidity = recipe.MinHumidity;
            row.MaxHumidity = recipe.MaxHumidity;
            row.RequireLit = recipe.RequireLit;
        }
    }
}
