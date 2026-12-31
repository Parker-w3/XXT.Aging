using System;
using System.Drawing;
using System.Windows.Forms;
using Sunny.UI;

namespace XXT.UI.Dialogs
{
    partial class PasswordDialog
    {
        private UILabel uILabel1;
        private ChromeButton chromeButton1;
        private System.Windows.Forms.PictureBox _picIcon;
        private UILabel uILabel2;
        private UITextBox _txtPassword;
        private UIButton uIButton1;
        private UIButton uIButton2;

        /// <summary>设计器生成的界面初始化代码，请在 Visual Studio 设计器中编辑本界面。</summary>
        private void InitializeComponent()
        {
            this.SuspendLayout();
            this.uILabel1 = new UILabel();
            this.chromeButton1 = new ChromeButton();
            this._picIcon = new System.Windows.Forms.PictureBox();
            this.uILabel2 = new UILabel();
            this._txtPassword = new UITextBox();
            this.uIButton1 = new UIButton();
            this.uIButton2 = new UIButton();
            this.Name = "PasswordDialog";
            this.Text = "重置密码 - operator";
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
            this.Size = new System.Drawing.Size(400, 252);
            this.BackColor = System.Drawing.Color.White;
            this.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.5F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this.KeyPreview = true;
            this._picIcon.Name = "_picIcon";
            this._picIcon.BackColor = System.Drawing.Color.FromArgb(43, 52, 59);
            this._picIcon.SizeMode = System.Windows.Forms.PictureBoxSizeMode.Zoom;
            this._picIcon.Location = new System.Drawing.Point(9, 7);
            this._picIcon.Size = new System.Drawing.Size(20, 20);
            this._picIcon.TabStop = false;
            this.uILabel1.Name = "uILabel1";
            this.uILabel1.Text = "重置密码 - operator";
            this.uILabel1.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.8F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this.uILabel1.ForeColor = System.Drawing.Color.FromArgb(240, 243, 245);
            this.uILabel1.BackColor = System.Drawing.Color.FromArgb(43, 52, 59);
            this.uILabel1.Location = new System.Drawing.Point(36, 0);
            this.uILabel1.Size = new System.Drawing.Size(270, 34);
            this.uILabel1.StyleCustomMode = true;
            this.chromeButton1.Name = "chromeButton1";
            this.chromeButton1.Kind = XXT.UI.ChromeButtonKind.Close;
            this.chromeButton1.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.5F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this.chromeButton1.Location = new System.Drawing.Point(356, 0);
            this.uILabel2.Name = "uILabel2";
            this.uILabel2.Text = "新密码";
            this.uILabel2.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.0F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this.uILabel2.ForeColor = System.Drawing.Color.FromArgb(31, 41, 51);
            this.uILabel2.BackColor = System.Drawing.Color.White;
            this.uILabel2.AutoSize = true;
            this.uILabel2.Location = new System.Drawing.Point(22, 76);
            this.uILabel2.Size = new System.Drawing.Size(44, 17);
            this.uILabel2.StyleCustomMode = true;
            this._txtPassword.Name = "_txtPassword";
            this._txtPassword.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.2F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this._txtPassword.ForeColor = System.Drawing.Color.FromArgb(31, 41, 51);
            this._txtPassword.BackColor = System.Drawing.Color.White;
            this._txtPassword.Location = new System.Drawing.Point(22, 100);
            this._txtPassword.Size = new System.Drawing.Size(356, 36);
            this._txtPassword.Radius = 2;
            this._txtPassword.RectColor = System.Drawing.Color.FromArgb(157, 168, 179);
            this._txtPassword.Watermark = "至少 4 位";
            this._txtPassword.WatermarkColor = System.Drawing.Color.FromArgb(133, 147, 160);
            this._txtPassword.PasswordChar = '●';
            this._txtPassword.StyleCustomMode = true;
            this.uIButton1.Name = "uIButton1";
            this.uIButton1.Text = "取消";
            this.uIButton1.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.2F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this.uIButton1.ForeColor = System.Drawing.Color.FromArgb(90, 102, 114);
            this.uIButton1.BackColor = System.Drawing.Color.White;
            this.uIButton1.Location = new System.Drawing.Point(194, 170);
            this.uIButton1.Size = new System.Drawing.Size(90, 40);
            this.uIButton1.Radius = 2;
            this.uIButton1.FillColor = System.Drawing.Color.White;
            this.uIButton1.FillHoverColor = System.Drawing.Color.FromArgb(236, 241, 245);
            this.uIButton1.FillPressColor = System.Drawing.Color.FromArgb(222, 229, 235);
            this.uIButton1.FillSelectedColor = System.Drawing.Color.White;
            this.uIButton1.RectColor = System.Drawing.Color.FromArgb(157, 168, 179);
            this.uIButton1.RectHoverColor = System.Drawing.Color.FromArgb(90, 102, 114);
            this.uIButton1.StyleCustomMode = true;
            this.uIButton2.Name = "uIButton2";
            this.uIButton2.Text = "确定";
            this.uIButton2.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.2F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this.uIButton2.BackColor = System.Drawing.Color.White;
            this.uIButton2.Location = new System.Drawing.Point(290, 170);
            this.uIButton2.Size = new System.Drawing.Size(94, 40);
            this.uIButton2.Radius = 2;
            this.uIButton2.FillColor = System.Drawing.Color.FromArgb(30, 90, 134);
            this.uIButton2.FillHoverColor = System.Drawing.Color.FromArgb(52, 106, 146);
            this.uIButton2.FillPressColor = System.Drawing.Color.FromArgb(26, 79, 117);
            this.uIButton2.FillSelectedColor = System.Drawing.Color.FromArgb(30, 90, 134);
            this.uIButton2.RectColor = System.Drawing.Color.FromArgb(24, 73, 109);
            this.uIButton2.StyleCustomMode = true;
            this.Controls.Add(this._picIcon);
            this.Controls.Add(this.uILabel1);
            this.Controls.Add(this.chromeButton1);
            this.Controls.Add(this.uILabel2);
            this.Controls.Add(this._txtPassword);
            this.Controls.Add(this.uIButton1);
            this.Controls.Add(this.uIButton2);
            this.ResumeLayout(false);
            this.PerformLayout();
        }
    }
}
