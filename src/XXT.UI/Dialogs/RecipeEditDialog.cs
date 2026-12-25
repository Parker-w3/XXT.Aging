using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Application;
using XXT.Domain;

namespace XXT.UI.Dialogs
{
    public class RecipeStepRow
    {
        public int Seq { get; set; }
        public string Name { get; set; }
        public int DurationSeconds { get; set; }
        public double SetTemperature { get; set; }
        public double SetVoltage { get; set; }
        public double SetCurrent { get; set; }
        public bool LoadOn { get; set; }
        public string Remark { get; set; }
    }

    /// <summary>配方新增/编辑对话框。</summary>
    public class RecipeEditDialog : Form
    {
        private readonly AppServices _services;
        private readonly Recipe _editing;
        private UITextBox _txtName;
        private UITextBox _txtModel;
        private UITextBox _txtVersion;
        private UITextBox _txtTarget;
        private UITextBox _txtTolerance;
        private UITextBox _txtMinutes;
        private UITextBox _txtDescription;
        private UISwitch _swEnabled;
        private UIDataGridView _grid;
        private BindingList<RecipeStepRow> _steps;

        public RecipeEditDialog(AppServices services, Recipe existing)
        {
            _services = services;
            _editing = existing;
            BuildUi();
            LoadData();
        }

        public Recipe Result { get; private set; }

        private void BuildUi()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(760, 648);
            BackColor = Color.White;
            Font = Theme.Font(9.5f);
            DoubleBuffered = true;
            Text = _editing == null ? "新增配方" : "编辑配方";
            KeyPreview = true;

            var lblTitle = Ui.Label(_editing == null ? "新增配方" : "编辑配方", 9.8f, Theme.ChromeText, true);
            lblTitle.AutoSize = false;
            lblTitle.BackColor = Theme.Chrome;
            lblTitle.TextAlign = ContentAlignment.MiddleLeft;
            lblTitle.SetBounds(16, 0, 420, 34);
            Controls.Add(lblTitle);

            var btnClose = new ChromeButton { Kind = ChromeButtonKind.Close, Location = new Point(760 - 44, 0), Size = new Size(44, 34) };
            btnClose.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(btnClose);

            AddLabel("配方名称", 22, 66);
            _txtName = Ui.TextBox(340, "例如：电源适配器高温老化");
            _txtName.Location = new Point(22, 88);
            Controls.Add(_txtName);

            AddLabel("适用机种", 374, 66);
            _txtModel = Ui.TextBox(170, "例如：XXT-65W");
            _txtModel.Location = new Point(374, 88);
            Controls.Add(_txtModel);

            AddLabel("版本", 556, 66);
            _txtVersion = Ui.TextBox(176, "V1.0");
            _txtVersion.Location = new Point(556, 88);
            Controls.Add(_txtVersion);

            AddLabel("目标温度 (℃)", 22, 138);
            _txtTarget = Ui.TextBox(120, "65");
            _txtTarget.Location = new Point(22, 160);
            Controls.Add(_txtTarget);

            AddLabel("温度公差 (±℃)", 154, 138);
            _txtTolerance = Ui.TextBox(120, "3");
            _txtTolerance.Location = new Point(154, 160);
            Controls.Add(_txtTolerance);

            AddLabel("总时长 (分钟)", 286, 138);
            _txtMinutes = Ui.TextBox(130, "480");
            _txtMinutes.Location = new Point(286, 160);
            Controls.Add(_txtMinutes);

            var lblSw = Ui.Label("启用配方", 9f, Theme.Text, true);
            lblSw.Location = new Point(464, 168);
            Controls.Add(lblSw);
            _swEnabled = Ui.Switch(true);
            _swEnabled.Location = new Point(538, 162);
            Controls.Add(_swEnabled);

            AddLabel("配方说明", 22, 212);
            _txtDescription = Ui.TextBox(712, "简要说明该配方的适用场景");
            _txtDescription.Location = new Point(22, 234);
            _txtDescription.Multiline = true;
            _txtDescription.Size = new Size(712, 46);
            Controls.Add(_txtDescription);

            var lblSteps = Ui.Label("老化步骤", 10f, Theme.Text, true);
            lblSteps.Location = new Point(22, 294);
            Controls.Add(lblSteps);

            var btnAddStep = Ui.GhostButton("添加步骤", Theme.Primary, 90, 32, delegate { AddStep(); });
            btnAddStep.Location = new Point(542, 288);
            Controls.Add(btnAddStep);

            var btnDelStep = Ui.GhostButton("删除步骤", Theme.Danger, 90, 32, delegate { RemoveStep(); });
            btnDelStep.Location = new Point(644, 288);
            Controls.Add(btnDelStep);

            _grid = new UIDataGridView { Location = new Point(22, 328), Size = new Size(712, 232) };
            Ui.StyleGrid(_grid);
            _grid.ReadOnly = false;
            _grid.AllowUserToAddRows = false;
            _grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            _grid.EditMode = DataGridViewEditMode.EditOnEnter;
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "序号", DataPropertyName = "Seq", FillWeight = 62, ReadOnly = true, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter } });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "步骤名称", DataPropertyName = "Name", FillWeight = 130 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "时长 (秒)", DataPropertyName = "DurationSeconds", FillWeight = 80 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "温度 (℃)", DataPropertyName = "SetTemperature", FillWeight = 78, DefaultCellStyle = new DataGridViewCellStyle { Format = "0.0" } });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "电压 (V)", DataPropertyName = "SetVoltage", FillWeight = 74, DefaultCellStyle = new DataGridViewCellStyle { Format = "0.0" } });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "电流 (A)", DataPropertyName = "SetCurrent", FillWeight = 74, DefaultCellStyle = new DataGridViewCellStyle { Format = "0.0" } });
            _grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "带载", DataPropertyName = "LoadOn", FillWeight = 48 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "备注", DataPropertyName = "Remark", FillWeight = 140 });
            foreach (DataGridViewColumn col in _grid.Columns)
            {
                col.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
                col.Tag = (int)col.FillWeight;
            }
            _grid.DataBindingComplete += delegate { XXT.UI.Ui.FitColumns(_grid); };
            _grid.SizeChanged += delegate { XXT.UI.Ui.FitColumns(_grid); };
            Controls.Add(_grid);

            var btnCancel = Ui.GhostButton("取消", Theme.Muted, 104, 42, delegate { DialogResult = DialogResult.Cancel; Close(); });
            btnCancel.Location = new Point(520, 578);
            Controls.Add(btnCancel);

            var btnSave = Ui.Button("保存配方", Theme.Primary, 114, 42, delegate { Save(); });
            btnSave.Location = new Point(636, 578);
            Controls.Add(btnSave);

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

        private void AddLabel(string text, int x, int y)
        {
            var label = Ui.Label(text, 9f, Theme.Text, true);
            label.Location = new Point(x, y);
            Controls.Add(label);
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
                            SetVoltage = s.SetVoltage,
                            SetCurrent = s.SetCurrent,
                            LoadOn = s.LoadOn,
                            Remark = s.Remark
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
                _swEnabled.Active = true;
                _steps.Add(new RecipeStepRow { Seq = 1, Name = "恒温老化", DurationSeconds = 3600, SetTemperature = 50, SetVoltage = 24, SetCurrent = 2, LoadOn = true, Remark = string.Empty });
            }
            Renumber();
            _grid.DataSource = _steps;
        }

        private void AddStep()
        {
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
            _steps.Add(row);
            Renumber();
        }

        private void RemoveStep()
        {
            if (_grid.CurrentRow == null) return;
            var index = _grid.CurrentRow.Index;
            if (index >= 0 && index < _steps.Count)
            {
                _steps.RemoveAt(index);
                Renumber();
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
            if (_steps.Count == 0) { Ui.Error(this, "请至少添加一个老化步骤。"); return; }

            _grid.EndEdit();
            var recipe = _editing == null ? new Recipe() : _services.Recipes.GetById(_editing.Id) ?? new Recipe();
            recipe.Name = _txtName.Text.Trim();
            recipe.Model = _txtModel.Text.Trim();
            recipe.Version = string.IsNullOrWhiteSpace(_txtVersion.Text) ? "V1.0" : _txtVersion.Text.Trim();
            recipe.Description = _txtDescription.Text.Trim();
            recipe.TargetTemp = target;
            recipe.Tolerance = tolerance;
            recipe.TotalMinutes = minutes;
            recipe.Enabled = _swEnabled.Active;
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
                    SetVoltage = row.SetVoltage,
                    SetCurrent = row.SetCurrent,
                    LoadOn = row.LoadOn,
                    Remark = row.Remark
                });
            }
            Result = recipe;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
