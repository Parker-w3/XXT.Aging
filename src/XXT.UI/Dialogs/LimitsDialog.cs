using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using Sunny.UI;
using XXT.Domain;

namespace XXT.UI.Dialogs
{
    /// <summary>配方判定限值编辑：上下限为 0 表示不启用；任意一项越限即判不良。</summary>
    public partial class LimitsDialog : Form
    {
        private Recipe _recipe;

        public LimitsDialog()
        {
            InitializeComponent();
            Ui.ApplyIcon(this);
            Ui.ApplyLogo(_picIcon);
            LocalizationUi.Apply(this);
            WireEvents();
        }

        public LimitsDialog(Recipe recipe, string title = null) : this()
        {
            _recipe = recipe;
            if (!string.IsNullOrWhiteSpace(title))
            {
                Text = title;
                uILabel1.Text = title;
            }
            if (_recipe != null)
            {
                _txtVMin.Text = Fmt(_recipe.MinVoltage);
                _txtVMax.Text = Fmt(_recipe.MaxVoltage);
                _txtIMin.Text = Fmt(_recipe.MinCurrent);
                _txtIMax.Text = Fmt(_recipe.MaxCurrent);
                _txtTMin.Text = Fmt(_recipe.MinTemp);
                _txtTMax.Text = Fmt(_recipe.MaxTemp);
                _txtHMin.Text = Fmt(_recipe.MinHumidity);
                _txtHMax.Text = Fmt(_recipe.MaxHumidity);
                _swLit.Active = _recipe.RequireLit;
            }
        }

        private static string Fmt(double v)
        {
            return v > 0 ? v.ToString("0.###", CultureInfo.InvariantCulture) : string.Empty;
        }

        private void WireEvents()
        {
            chromeButton1.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            _btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            _btnOk.Click += delegate { Save(); };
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

        private void Save()
        {
            double vMin, vMax, iMin, iMax, tMin, tMax, hMin, hMax;
            if (!TryRead(_txtVMin, out vMin) || !TryRead(_txtVMax, out vMax) ||
                !TryRead(_txtIMin, out iMin) || !TryRead(_txtIMax, out iMax) ||
                !TryRead(_txtTMin, out tMin) || !TryRead(_txtTMax, out tMax) ||
                !TryRead(_txtHMin, out hMin) || !TryRead(_txtHMax, out hMax))
            {
                Ui.Error(this, "限值格式不正确（数字或留空）。");
                return;
            }
            if ((vMin > 0 && vMax > 0 && vMin > vMax) || (iMin > 0 && iMax > 0 && iMin > iMax) ||
                (tMin > 0 && tMax > 0 && tMin > tMax) || (hMin > 0 && hMax > 0 && hMin > hMax))
            {
                Ui.Error(this, "下限不能大于上限。");
                return;
            }
            if (_recipe != null)
            {
                _recipe.MinVoltage = vMin;
                _recipe.MaxVoltage = vMax;
                _recipe.MinCurrent = iMin;
                _recipe.MaxCurrent = iMax;
                _recipe.MinTemp = tMin;
                _recipe.MaxTemp = tMax;
                _recipe.MinHumidity = hMin;
                _recipe.MaxHumidity = hMax;
                _recipe.RequireLit = _swLit.Active;
            }
            DialogResult = DialogResult.OK;
            Close();
        }

        private static bool TryRead(UITextBox box, out double value)
        {
            value = 0;
            var text = (box.Text ?? string.Empty).Trim();
            if (text.Length == 0) return true;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return false;
            if (value < 0) return false;
            return true;
        }
    }
}
