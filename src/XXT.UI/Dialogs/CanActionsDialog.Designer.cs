using System;
using System.Drawing;
using System.Windows.Forms;
using Sunny.UI;

namespace XXT.UI.Dialogs
{
    partial class CanActionsDialog
    {
        private UILabel uILabel1;
        private ChromeButton chromeButton1;
        private UILabel _lblHint;
        private UIDataGridView _grid;
        private UIButton _btnAdd;
        private UIButton _btnRemove;
        private UIButton _btnCancel;
        private UIButton _btnOk;
        private System.Windows.Forms.DataGridViewTextBoxColumn colSeq;
        private System.Windows.Forms.DataGridViewTextBoxColumn colName;
        private System.Windows.Forms.DataGridViewComboBoxColumn colTiming;
        private System.Windows.Forms.DataGridViewTextBoxColumn colFrameId;
        private System.Windows.Forms.DataGridViewTextBoxColumn colDataHex;
        private System.Windows.Forms.DataGridViewTextBoxColumn colExpect;
        private System.Windows.Forms.DataGridViewTextBoxColumn colTimeout;
        private System.Windows.Forms.DataGridViewCheckBoxColumn colMarkLit;
        private System.Windows.Forms.DataGridViewCheckBoxColumn colFailOnTimeout;
        private System.Windows.Forms.DataGridViewTextBoxColumn colRemark;

        /// <summary>设计器生成的界面初始化代码，请在 Visual Studio 设计器中编辑本界面。</summary>
        private void InitializeComponent()
        {
            System.Windows.Forms.DataGridViewCellStyle headerStyle = new System.Windows.Forms.DataGridViewCellStyle();
            headerStyle.BackColor = System.Drawing.Color.FromArgb(225, 230, 235);
            headerStyle.ForeColor = System.Drawing.Color.FromArgb(58, 70, 80);
            headerStyle.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.0F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            headerStyle.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleLeft;
            System.Windows.Forms.DataGridViewCellStyle cellStyle = new System.Windows.Forms.DataGridViewCellStyle();
            cellStyle.BackColor = System.Drawing.Color.White;
            cellStyle.ForeColor = System.Drawing.Color.FromArgb(31, 41, 51);
            cellStyle.SelectionBackColor = System.Drawing.Color.FromArgb(216, 229, 240);
            cellStyle.SelectionForeColor = System.Drawing.Color.FromArgb(31, 41, 51);
            this.uILabel1 = new UILabel();
            this.chromeButton1 = new ChromeButton();
            this._lblHint = new UILabel();
            this._grid = new UIDataGridView();
            this._btnAdd = new UIButton();
            this._btnRemove = new UIButton();
            this._btnCancel = new UIButton();
            this._btnOk = new UIButton();
            this.colSeq = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colName = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colTiming = new System.Windows.Forms.DataGridViewComboBoxColumn();
            this.colFrameId = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colDataHex = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colExpect = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colTimeout = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colMarkLit = new System.Windows.Forms.DataGridViewCheckBoxColumn();
            this.colFailOnTimeout = new System.Windows.Forms.DataGridViewCheckBoxColumn();
            this.colRemark = new System.Windows.Forms.DataGridViewTextBoxColumn();
            ((System.ComponentModel.ISupportInitialize)(this._grid)).BeginInit();
            this.SuspendLayout();
            this.Name = "CanActionsDialog";
            this.Text = "CAN 指令";
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
            this.Size = new System.Drawing.Size(1020, 492);
            this.BackColor = System.Drawing.Color.White;
            this.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.5F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this.KeyPreview = true;

            this.uILabel1.Name = "uILabel1";
            this.uILabel1.Text = "CAN 指令";
            this.uILabel1.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.8F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this.uILabel1.ForeColor = System.Drawing.Color.FromArgb(240, 243, 245);
            this.uILabel1.BackColor = System.Drawing.Color.FromArgb(43, 52, 59);
            this.uILabel1.Location = new System.Drawing.Point(16, 0);
            this.uILabel1.Size = new System.Drawing.Size(560, 34);
            this.uILabel1.StyleCustomMode = true;
            this.chromeButton1.Name = "chromeButton1";
            this.chromeButton1.Kind = XXT.UI.ChromeButtonKind.Close;
            this.chromeButton1.Location = new System.Drawing.Point(976, 0);

            this._lblHint.Name = "_lblHint";
            this._lblHint.Text = "发送时机：进入步骤时 = 本步开始前发送一次（点亮/唤醒）；每个周期 = 每次轮询都发（读状态）；离开步骤时 = 本步结束/测试结束时发送（下电）。\r\n期望应答 ID 留空 = 只发不等应答；填写后按超时等待应答，失败自动重试（默认 3 次），仍失败且勾选「失败判不良」则直接判不良。";
            this._lblHint.Font = new System.Drawing.Font("Microsoft YaHei UI", 8.2F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this._lblHint.ForeColor = System.Drawing.Color.FromArgb(90, 102, 114);
            this._lblHint.BackColor = System.Drawing.Color.White;
            this._lblHint.Location = new System.Drawing.Point(22, 42);
            this._lblHint.Size = new System.Drawing.Size(720, 40);
            this._lblHint.StyleCustomMode = true;

            this._btnAdd.Name = "_btnAdd";
            this._btnAdd.Text = "添加指令";
            this._btnAdd.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.2F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this._btnAdd.ForeColor = System.Drawing.Color.FromArgb(30, 90, 134);
            this._btnAdd.BackColor = System.Drawing.Color.White;
            this._btnAdd.Location = new System.Drawing.Point(772, 46);
            this._btnAdd.Size = new System.Drawing.Size(104, 32);
            this._btnAdd.Radius = 2;
            this._btnAdd.FillColor = System.Drawing.Color.White;
            this._btnAdd.FillHoverColor = System.Drawing.Color.FromArgb(236, 241, 245);
            this._btnAdd.FillPressColor = System.Drawing.Color.FromArgb(222, 229, 235);
            this._btnAdd.FillSelectedColor = System.Drawing.Color.White;
            this._btnAdd.RectColor = System.Drawing.Color.FromArgb(157, 168, 179);
            this._btnAdd.StyleCustomMode = true;
            this._btnRemove.Name = "_btnRemove";
            this._btnRemove.Text = "删除指令";
            this._btnRemove.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.2F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this._btnRemove.ForeColor = System.Drawing.Color.FromArgb(179, 38, 30);
            this._btnRemove.BackColor = System.Drawing.Color.White;
            this._btnRemove.Location = new System.Drawing.Point(884, 46);
            this._btnRemove.Size = new System.Drawing.Size(104, 32);
            this._btnRemove.Radius = 2;
            this._btnRemove.FillColor = System.Drawing.Color.White;
            this._btnRemove.FillHoverColor = System.Drawing.Color.FromArgb(236, 241, 245);
            this._btnRemove.FillPressColor = System.Drawing.Color.FromArgb(222, 229, 235);
            this._btnRemove.FillSelectedColor = System.Drawing.Color.White;
            this._btnRemove.RectColor = System.Drawing.Color.FromArgb(157, 168, 179);
            this._btnRemove.StyleCustomMode = true;

            this._grid.Name = "_grid";
            this._grid.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.2F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this._grid.Location = new System.Drawing.Point(22, 94);
            this._grid.Size = new System.Drawing.Size(966, 304);
            this._grid.BackgroundColor = System.Drawing.Color.White;
            this._grid.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            this._grid.CellBorderStyle = System.Windows.Forms.DataGridViewCellBorderStyle.SingleHorizontal;
            this._grid.GridColor = System.Drawing.Color.FromArgb(215, 221, 227);
            this._grid.RowHeadersVisible = false;
            this._grid.AllowUserToAddRows = false;
            this._grid.AllowUserToDeleteRows = false;
            this._grid.AllowUserToResizeRows = false;
            this._grid.MultiSelect = false;
            this._grid.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.CellSelect;
            this._grid.AutoGenerateColumns = false;
            this._grid.ColumnHeadersHeight = 34;
            this._grid.ColumnHeadersDefaultCellStyle = headerStyle;
            this._grid.DefaultCellStyle = cellStyle;
            this._grid.RowsDefaultCellStyle = cellStyle;
            this._grid.RowTemplate.Height = 32;
            this._grid.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] { this.colSeq, this.colName, this.colTiming, this.colFrameId, this.colDataHex, this.colExpect, this.colTimeout, this.colMarkLit, this.colFailOnTimeout, this.colRemark });
            this.colSeq.HeaderText = "序号"; this.colSeq.DataPropertyName = "Seq"; this.colSeq.Tag = 44; this.colSeq.ReadOnly = true; this.colSeq.Width = 48;
            this.colName.HeaderText = "名称"; this.colName.DataPropertyName = "Name"; this.colName.Tag = 120; this.colName.Width = 124;
            this.colTiming.HeaderText = "发送时机"; this.colTiming.DataPropertyName = "TimingText"; this.colTiming.Items.AddRange(new object[] { "进入步骤时", "每个周期", "离开步骤时" }); this.colTiming.Tag = 124; this.colTiming.Width = 126;
            this.colFrameId.HeaderText = "帧 ID"; this.colFrameId.DataPropertyName = "FrameId"; this.colFrameId.Tag = 84; this.colFrameId.Width = 86;
            this.colDataHex.HeaderText = "数据 HEX"; this.colDataHex.DataPropertyName = "DataHex"; this.colDataHex.Tag = 130; this.colDataHex.Width = 132;
            this.colExpect.HeaderText = "期望应答 ID"; this.colExpect.DataPropertyName = "ExpectRxId"; this.colExpect.Tag = 104; this.colExpect.Width = 106;
            this.colTimeout.HeaderText = "超时 ms"; this.colTimeout.DataPropertyName = "TimeoutMs"; this.colTimeout.Tag = 68; this.colTimeout.Width = 72;
            this.colMarkLit.HeaderText = "点亮"; this.colMarkLit.DataPropertyName = "MarkLit"; this.colMarkLit.Tag = 46; this.colMarkLit.Width = 48;
            this.colFailOnTimeout.HeaderText = "失败判不良"; this.colFailOnTimeout.DataPropertyName = "FailOnTimeout"; this.colFailOnTimeout.Tag = 88; this.colFailOnTimeout.Width = 90;
            this.colRemark.HeaderText = "说明"; this.colRemark.DataPropertyName = "Remark"; this.colRemark.Tag = 120; this.colRemark.Width = 122;
            foreach (DataGridViewColumn c in this._grid.Columns)
            {
                c.AutoSizeMode = System.Windows.Forms.DataGridViewAutoSizeColumnMode.None;
            }

            this._btnCancel.Name = "_btnCancel";
            this._btnCancel.Text = "取消";
            this._btnCancel.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.2F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, ((byte)(1)));
            this._btnCancel.ForeColor = System.Drawing.Color.FromArgb(90, 102, 114);
            this._btnCancel.BackColor = System.Drawing.Color.White;
            this._btnCancel.Location = new System.Drawing.Point(776, 428);
            this._btnCancel.Size = new System.Drawing.Size(100, 40);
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
            this._btnOk.Location = new System.Drawing.Point(888, 428);
            this._btnOk.Size = new System.Drawing.Size(100, 40);
            this._btnOk.Radius = 2;
            this._btnOk.FillColor = System.Drawing.Color.FromArgb(30, 90, 134);
            this._btnOk.FillHoverColor = System.Drawing.Color.FromArgb(52, 106, 146);
            this._btnOk.FillPressColor = System.Drawing.Color.FromArgb(26, 79, 117);
            this._btnOk.FillSelectedColor = System.Drawing.Color.FromArgb(30, 90, 134);
            this._btnOk.RectColor = System.Drawing.Color.FromArgb(24, 73, 109);
            this._btnOk.StyleCustomMode = true;

            this.Controls.Add(this.uILabel1);
            this.Controls.Add(this.chromeButton1);
            this.Controls.Add(this._lblHint);
            this.Controls.Add(this._btnAdd);
            this.Controls.Add(this._btnRemove);
            this.Controls.Add(this._grid);
            this.Controls.Add(this._btnCancel);
            this.Controls.Add(this._btnOk);
            ((System.ComponentModel.ISupportInitialize)(this._grid)).EndInit();
            this.ResumeLayout(false);
            this.PerformLayout();
        }
    }
}
