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
    public partial class RecipeEditDialog : Form
    {
        private AppServices _services;
        private Recipe _editing;
        private BindingList<RecipeStepRow> _steps;

        public RecipeEditDialog()
        {
            InitializeComponent();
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
            Text = _editing == null ? "新增配方" : "编辑配方";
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
