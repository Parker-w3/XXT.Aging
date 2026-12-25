using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using XXT.Application;
using XXT.Domain;
using XXT.Infrastructure;
using XXT.UI.Dialogs;
using XXT.UI.Forms;

namespace XXT.UI.Pages
{
    public class RecipeRow
    {
        public long Id { get; set; }
        public string Name { get; set; }
        public string Model { get; set; }
        public string Version { get; set; }
        public string TargetTempText { get; set; }
        public string ToleranceText { get; set; }
        public string TotalMinutesText { get; set; }
        public string StepCountText { get; set; }
        public string EnabledText { get; set; }
        public string UpdatedAtText { get; set; }
        public string UpdatedBy { get; set; }
    }

    public class RecipePage : UserControl, IPageActivated
    {
        private readonly AppServices _services;
        private readonly User _user;
        private Panel _toolbar;
        private RoundedPanel _gridCard;
        private Sunny.UI.UIDataGridView _grid;
        private Sunny.UI.UITextBox _txtSearch;
        private Sunny.UI.UILabel _lblCount;
        private BindingList<RecipeRow> _rows;

        public RecipePage(AppServices services, User user)
        {
            _services = services;
            _user = user;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            BuildUi();
        }

        private void BuildUi()
        {
            _toolbar = new Panel { BackColor = Theme.Bg };
            Controls.Add(_toolbar);

            _txtSearch = Ui.TextBox(230, "搜索配方名称 / 机种", 36);
            _txtSearch.Location = new Point(0, 2);
            _txtSearch.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) LoadData();
            };
            _toolbar.Controls.Add(_txtSearch);

            var btnSearch = Ui.GhostButton("查询", Theme.Primary, 76, 36, delegate { LoadData(); });
            btnSearch.Location = new Point(238, 2);
            _toolbar.Controls.Add(btnSearch);

            var btnAdd = Ui.Button("新增配方", Theme.Primary, 98, 36, delegate { AddRecipe(); });
            btnAdd.Location = new Point(330, 2);
            _toolbar.Controls.Add(btnAdd);

            var btnEdit = Ui.GhostButton("编辑", Theme.Primary, 82, 36, delegate { EditRecipe(); });
            btnEdit.Location = new Point(436, 2);
            _toolbar.Controls.Add(btnEdit);

            var btnDelete = Ui.GhostButton("删除", Theme.Danger, 82, 36, delegate { DeleteRecipe(); });
            btnDelete.Location = new Point(526, 2);
            _toolbar.Controls.Add(btnDelete);

            var btnExport = Ui.GhostButton("导出 CSV", Theme.Muted, 96, 36, delegate { ExportCsv(); });
            btnExport.Location = new Point(616, 2);
            _toolbar.Controls.Add(btnExport);

            _lblCount = new Sunny.UI.UILabel { AutoSize = false, Font = Theme.Font(8.8f), ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleRight, StyleCustomMode = true };
            _toolbar.Controls.Add(_lblCount);

            _gridCard = new RoundedPanel { Padding = new Padding(8, 6, 8, 8) };
            Controls.Add(_gridCard);

            _grid = new Sunny.UI.UIDataGridView { Dock = DockStyle.Fill };
            Ui.StyleGrid(_grid);
            Ui.AddColumns(_grid, new[]
            {
                new ColSpec { Header = "配方名称", Property = "Name", Weight = 170, Bold = true },
                new ColSpec { Header = "适用机种", Property = "Model", Weight = 85 },
                new ColSpec { Header = "版本", Property = "Version", Weight = 55 },
                new ColSpec { Header = "目标温度", Property = "TargetTempText", Weight = 80 },
                new ColSpec { Header = "公差", Property = "ToleranceText", Weight = 55 },
                new ColSpec { Header = "总时长", Property = "TotalMinutesText", Weight = 85 },
                new ColSpec { Header = "步骤", Property = "StepCountText", Weight = 50 },
                new ColSpec { Header = "状态", Property = "EnabledText", Weight = 55 },
                new ColSpec { Header = "更新时间", Property = "UpdatedAtText", Weight = 160 },
                new ColSpec { Header = "更新人", Property = "UpdatedBy", Weight = 70 }
            });
            _grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e)
            {
                if (e.RowIndex >= 0) EditRecipe();
            };
            _gridCard.Controls.Add(_grid);
            _built = true;
        }

        private bool _built;

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (!_built) return;
            if (_toolbar == null) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            _toolbar.SetBounds(0, 0, w, 44);
            _gridCard.SetBounds(0, 52, w, Math.Max(100, h - 52));
            _lblCount.SetBounds(Math.Max(0, w - 230), 8, 220, 24);
        }

        public void OnActivated()
        {
            LoadData();
        }

        private void LoadData()
        {
            var keyword = (_txtSearch.Text ?? string.Empty).Trim();
            var recipes = _services.Recipes.GetAll(true);
            var rows = new List<RecipeRow>();
            foreach (var r in recipes)
            {
                if (keyword.Length > 0 &&
                    (r.Name ?? string.Empty).IndexOf(keyword, StringComparison.OrdinalIgnoreCase) < 0 &&
                    (r.Model ?? string.Empty).IndexOf(keyword, StringComparison.OrdinalIgnoreCase) < 0) continue;

                rows.Add(new RecipeRow
                {
                    Id = r.Id,
                    Name = r.Name,
                    Model = r.Model,
                    Version = r.Version,
                    TargetTempText = r.TargetTemp.ToString("0.#") + " ℃",
                    ToleranceText = "±" + r.Tolerance.ToString("0.#"),
                    TotalMinutesText = r.TotalMinutes + " 分钟",
                    StepCountText = (r.Steps == null ? 0 : r.Steps.Count) + " 步",
                    EnabledText = r.Enabled ? "启用" : "停用",
                    UpdatedAtText = r.UpdatedAt == DateTime.MinValue ? "—" : r.UpdatedAt.ToString("yyyy-MM-dd HH:mm"),
                    UpdatedBy = string.IsNullOrEmpty(r.UpdatedBy) ? "—" : r.UpdatedBy
                });
            }
            _rows = new BindingList<RecipeRow>(rows);
            _grid.DataSource = _rows;
            _lblCount.Text = "共 " + rows.Count + " 条配方";
            _grid.ClearSelection();
        }

        private RecipeRow SelectedRow
        {
            get
            {
                if (_grid.CurrentRow == null) return null;
                return _grid.CurrentRow.DataBoundItem as RecipeRow;
            }
        }

        private void AddRecipe()
        {
            using (var dialog = new RecipeEditDialog(_services, null))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result == null) return;
                string error;
                _services.Recipes.Save(dialog.Result, _user.UserName, out error);
                if (!string.IsNullOrEmpty(error))
                {
                    Ui.Error(this, error);
                    return;
                }
                LoadData();
            }
        }

        private void EditRecipe()
        {
            var row = SelectedRow;
            if (row == null)
            {
                Ui.Info(this, "请先选择要编辑的配方。");
                return;
            }
            var recipe = _services.Recipes.GetById(row.Id);
            if (recipe == null) return;
            using (var dialog = new RecipeEditDialog(_services, recipe))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result == null) return;
                string error;
                _services.Recipes.Save(dialog.Result, _user.UserName, out error);
                if (!string.IsNullOrEmpty(error))
                {
                    Ui.Error(this, error);
                    return;
                }
                LoadData();
            }
        }

        private void DeleteRecipe()
        {
            var row = SelectedRow;
            if (row == null)
            {
                Ui.Info(this, "请先选择要删除的配方。");
                return;
            }
            if (!Ui.Confirm(this, "确认删除配方「" + row.Name + "」？删除后不可恢复。")) return;
            _services.Recipes.Delete(row.Id);
            LoadData();
        }

        private void ExportCsv()
        {
            if (_rows == null || _rows.Count == 0)
            {
                Ui.Info(this, "当前没有可导出的配方。");
                return;
            }
            using (var dialog = new SaveFileDialog())
            {
                dialog.Filter = "CSV 文件 (*.csv)|*.csv";
                dialog.FileName = "配方清单_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv";
                dialog.InitialDirectory = AppPaths.ExportDir;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var headers = new List<string> { "配方名称", "适用机种", "版本", "目标温度", "公差", "总时长", "步骤数", "状态", "更新时间", "更新人" };
                var rows = _rows.Select(r => new[] { r.Name, r.Model, r.Version, r.TargetTempText, r.ToleranceText, r.TotalMinutesText, r.StepCountText, r.EnabledText, r.UpdatedAtText, r.UpdatedBy });
                CsvWriter.Write(dialog.FileName, headers, rows);
                Ui.Info(this, "已导出到：\n" + dialog.FileName);
            }
        }
    }
}
