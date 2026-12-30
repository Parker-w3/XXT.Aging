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

    public partial class RecipePage : UserControl, IPageActivated
    {
        private readonly AppServices _services;
        private readonly User _user;
        private BindingList<RecipeRow> _rows;
        private bool _built;

        public RecipePage()
        {
            InitializeComponent();
            WireEvents();
        }

        public RecipePage(AppServices services, User user) : this()
        {
            _services = services;
            _user = user;
            DoubleBuffered = true;
            _built = true;
        }

        private void WireEvents()
        {
            Ui.HookFitColumns(_grid);
            _txtSearch.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) LoadData();
            };
            uIButton1.Click += delegate { LoadData(); };
            uIButton2.Click += delegate { AddRecipe(); };
            uIButton3.Click += delegate { EditRecipe(); };
            uIButton4.Click += delegate { DeleteRecipe(); };
            uIButton5.Click += delegate { ExportCsv(); };
            uIButton6.Click += delegate { ImportProgram(); };
            uIButton7.Click += delegate { ExportProgram(); };
            _grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e)
            {
                if (e.RowIndex >= 0) EditRecipe();
            };
        }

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

        private void ImportProgram()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Filter = "程序文件 (*.xprog.json;*.json)|*.xprog.json;*.json";
                dialog.InitialDirectory = AppPaths.ExportDir;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string error;
                var recipe = _services.Recipes.ImportProgram(dialog.FileName, out error);
                if (recipe == null)
                {
                    Ui.Error(this, error ?? "导入失败。");
                    return;
                }
                using (var dlg = new RecipeEditDialog(_services, recipe))
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Result == null) return;
                    _services.Recipes.Save(dlg.Result, _user.UserName, out error);
                    if (!string.IsNullOrEmpty(error))
                    {
                        Ui.Error(this, error);
                        return;
                    }
                    LoadData();
                    Ui.Info(this, "程序已导入并保存。");
                }
            }
        }

        private void ExportProgram()
        {
            var row = SelectedRow;
            if (row == null)
            {
                Ui.Info(this, "请先选择要导出的配方。");
                return;
            }
            var recipe = _services.Recipes.GetById(row.Id);
            if (recipe == null) return;
            using (var dialog = new SaveFileDialog())
            {
                dialog.Filter = "程序文件 (*.xprog.json)|*.xprog.json";
                var baseName = row.Name ?? "recipe";
                foreach (var c in Path.GetInvalidFileNameChars()) baseName = baseName.Replace(c, '_');
                dialog.FileName = baseName + ".xprog.json";
                dialog.InitialDirectory = AppPaths.ExportDir;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                _services.Recipes.ExportProgram(recipe, dialog.FileName);
                Ui.Info(this, "已导出到：\n" + dialog.FileName);
            }
        }
    }
}
