using System;
using System.Drawing;
using System.Windows.Forms;
using Sunny.UI;

namespace XXT.UI.Dialogs
{
    partial class LimitsDialog
    {
        private UILabel uILabel1;
        private ChromeButton chromeButton1;
        private UILabel lblVMin;
        private UITextBox _txtVMin;
        private UILabel lblVMax;
        private UITextBox _txtVMax;
        private UILabel lblIMin;
        private UITextBox _txtIMin;
        private UILabel lblIMax;
        private UITextBox _txtIMax;
        private UILabel lblTMin;
        private UITextBox _txtTMin;
        private UILabel lblTMax;
        private UITextBox _txtTMax;
        private UILabel lblHMin;
        private UITextBox _txtHMin;
        private UILabel lblHMax;
        private UITextBox _txtHMax;
        private UILabel lblLit;
        private UISwitch _swLit;
        private UILabel lblHint;
        private UIButton _btnCancel;
        private UIButton _btnOk;

        /// <summary>设计器生成的界面初始化代码，请在 Visual Studio 设计器中编辑本界面。</summary>
        private void InitializeComponent()
        {
            this.uILabel1 = new UILabel();
            this.chromeButton1 = new ChromeButton();
            this.lblVMin = new UILabel();
            this._txtVMin = new UITextBox();
            this.lblVMax = new UILabel();
            this._txtVMax = new UITextBox();
            this.lblIMin = new UILabel();
            this._txtIMin = new UITextBox();
            this.lblIMax = new UILabel();
            this._txtIMax = new UITextBox();
            this.lblTMin = new UILabel();
            this._txtTMin = new UITextBox();
            this.lblTMax = new UILabel();
            this._txtTMax = new UITextBox();
            this.lblHMin = new UILabel();
            this._txtHMin = new UITextBox();
            this.lblHMax = new UILabel();
            this._txtHMax = new UITextBox();
            this.lblLit = new UILabel();
            this._swLit = new UISwitch();
            this.lblHint = new UILabel();
            this._btnCancel = new UIButton();
            this._btnOk = new UIButton();
            this.SuspendLayout();
            this.Name = "LimitsDialog";
            this.Text = "判定限值";
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
            this.Size = new System.Drawing.Size(400, 432);
            this.BackColor = System.Drawing.Color.White;
            this.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.5F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this.KeyPreview = true;

            this.uILabel1.Name = "uILabel1";
            this.uILabel1.Text = "判定限值";
            this.uILabel1.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.8F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this.uILabel1.ForeColor = System.Drawing.Color.FromArgb(240, 243, 245);
            this.uILabel1.BackColor = System.Drawing.Color.FromArgb(43, 52, 59);
            this.uILabel1.Location = new System.Drawing.Point(16, 0);
            this.uILabel1.Size = new System.Drawing.Size(320, 34);
            this.uILabel1.StyleCustomMode = true;
            this.chromeButton1.Name = "chromeButton1";
            this.chromeButton1.Kind = XXT.UI.ChromeButtonKind.Close;
            this.chromeButton1.Location = new System.Drawing.Point(356, 0);

            SetLabel(this.lblVMin, "电压下限 (V)", 22, 50);
            SetText(this._txtVMin, 22, 70);
            SetLabel(this.lblVMax, "电压上限 (V)", 206, 50);
            SetText(this._txtVMax, 206, 70);
            SetLabel(this.lblIMin, "电流下限 (A)", 22, 112);
            SetText(this._txtIMin, 22, 132);
            SetLabel(this.lblIMax, "电流上限 (A)", 206, 112);
            SetText(this._txtIMax, 206, 132);
            SetLabel(this.lblTMin, "温度下限 (℃)", 22, 174);
            SetText(this._txtTMin, 22, 194);
            SetLabel(this.lblTMax, "温度上限 (℃)", 206, 174);
            SetText(this._txtTMax, 206, 194);
            SetLabel(this.lblHMin, "湿度下限 (%RH)", 22, 236);
            SetText(this._txtHMin, 22, 256);
            SetLabel(this.lblHMax, "湿度上限 (%RH)", 206, 236);
            SetText(this._txtHMax, 206, 256);

            this.lblLit.Name = "lblLit";
            this.lblLit.Text = "要求点亮";
            this.lblLit.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.0F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this.lblLit.ForeColor = System.Drawing.Color.FromArgb(31, 41, 51);
            this.lblLit.BackColor = System.Drawing.Color.White;
            this.lblLit.AutoSize = true;
            this.lblLit.Location = new System.Drawing.Point(22, 314);
            this.lblLit.Size = new System.Drawing.Size(56, 17);
            this.lblLit.StyleCustomMode = true;
            this._swLit.Name = "_swLit";
            this._swLit.Location = new System.Drawing.Point(120, 308);
            this._swLit.Size = new System.Drawing.Size(56, 24);
            this._swLit.ActiveColor = System.Drawing.Color.FromArgb(30, 90, 134);
            this._swLit.InActiveColor = System.Drawing.Color.FromArgb(176, 186, 196);
            this._swLit.StyleCustomMode = true;

            this.lblHint.Name = "lblHint";
            this.lblHint.Text = "0 或留空 = 本步不判定该项；任意一项越限立即判不良（仅本步生效）。";
            this.lblHint.Font = new System.Drawing.Font("Microsoft YaHei UI", 8.0F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this.lblHint.ForeColor = System.Drawing.Color.FromArgb(90, 102, 114);
            this.lblHint.BackColor = System.Drawing.Color.White;
            this.lblHint.AutoSize = false;
            this.lblHint.Location = new System.Drawing.Point(22, 342);
            this.lblHint.Size = new System.Drawing.Size(356, 18);
            this.lblHint.StyleCustomMode = true;
            this._btnCancel.Name = "_btnCancel";
            this._btnCancel.Text = "取消";
            this._btnCancel.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.2F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this._btnCancel.ForeColor = System.Drawing.Color.FromArgb(90, 102, 114);
            this._btnCancel.BackColor = System.Drawing.Color.White;
            this._btnCancel.Location = new System.Drawing.Point(166, 374);
            this._btnCancel.Size = new System.Drawing.Size(98, 38);
            this._btnCancel.Radius = 2;
            this._btnCancel.FillColor = System.Drawing.Color.White;
            this._btnCancel.FillHoverColor = System.Drawing.Color.FromArgb(236, 241, 245);
            this._btnCancel.FillPressColor = System.Drawing.Color.FromArgb(222, 229, 235);
            this._btnCancel.FillSelectedColor = System.Drawing.Color.White;
            this._btnCancel.RectColor = System.Drawing.Color.FromArgb(157, 168, 179);
            this._btnCancel.StyleCustomMode = true;
            this._btnOk.Name = "_btnOk";
            this._btnOk.Text = "确定";
            this._btnOk.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.2F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this._btnOk.BackColor = System.Drawing.Color.White;
            this._btnOk.Location = new System.Drawing.Point(276, 374);
            this._btnOk.Size = new System.Drawing.Size(104, 38);
            this._btnOk.Radius = 2;
            this._btnOk.FillColor = System.Drawing.Color.FromArgb(30, 90, 134);
            this._btnOk.FillHoverColor = System.Drawing.Color.FromArgb(52, 106, 146);
            this._btnOk.FillPressColor = System.Drawing.Color.FromArgb(26, 79, 117);
            this._btnOk.FillSelectedColor = System.Drawing.Color.FromArgb(30, 90, 134);
            this._btnOk.RectColor = System.Drawing.Color.FromArgb(24, 73, 109);
            this._btnOk.StyleCustomMode = true;

            this.Controls.Add(this.uILabel1);
            this.Controls.Add(this.chromeButton1);
            this.Controls.Add(this.lblVMin); this.Controls.Add(this._txtVMin);
            this.Controls.Add(this.lblVMax); this.Controls.Add(this._txtVMax);
            this.Controls.Add(this.lblIMin); this.Controls.Add(this._txtIMin);
            this.Controls.Add(this.lblIMax); this.Controls.Add(this._txtIMax);
            this.Controls.Add(this.lblTMin); this.Controls.Add(this._txtTMin);
            this.Controls.Add(this.lblTMax); this.Controls.Add(this._txtTMax);
            this.Controls.Add(this.lblHMin); this.Controls.Add(this._txtHMin);
            this.Controls.Add(this.lblHMax); this.Controls.Add(this._txtHMax);
            this.Controls.Add(this.lblLit); this.Controls.Add(this._swLit);
            this.Controls.Add(this.lblHint);
            this.Controls.Add(this._btnCancel); this.Controls.Add(this._btnOk);
            this.ResumeLayout(false);
            this.PerformLayout();
        }

        private void SetLabel(UILabel label, string text, int x, int y)
        {
            label.Name = "lbl_" + text;
            label.Text = text;
            label.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.0F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            label.ForeColor = System.Drawing.Color.FromArgb(31, 41, 51);
            label.BackColor = System.Drawing.Color.White;
            label.AutoSize = true;
            label.Location = new System.Drawing.Point(x, y);
            label.Size = new System.Drawing.Size(110, 17);
            label.StyleCustomMode = true;
        }

        private void SetText(UITextBox box, int x, int y)
        {
            box.Name = "txt_" + x + "_" + y;
            box.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.2F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            box.ForeColor = System.Drawing.Color.FromArgb(31, 41, 51);
            box.BackColor = System.Drawing.Color.White;
            box.Location = new System.Drawing.Point(x, y);
            box.Size = new System.Drawing.Size(168, 32);
            box.Radius = 2;
            box.RectColor = System.Drawing.Color.FromArgb(157, 168, 179);
            box.Watermark = "0 = 不判定";
            box.WatermarkColor = System.Drawing.Color.FromArgb(133, 147, 160);
            box.StyleCustomMode = true;
        }
    }
}
