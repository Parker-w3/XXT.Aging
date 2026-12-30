using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace XXT.UI
{
    /// <summary>库位面板：标题栏 + 可配置的行×列产品位矩阵（内部承载通道卡片）。</summary>
    public class CabinetPanel : Control
    {
        private string _summary = string.Empty;
        private bool _canStart;
        private const int HeaderHeight = 38;
        private const int Pad = 6;
        private const int Gap = 6;


        public CabinetPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            SlotRows = 2;
            SlotCols = 2;
            Title = string.Empty;
        }

        public string Title { get; set; }
        public int SlotRows { get; set; }
        public int SlotCols { get; set; }
        public ChannelCard[] Cards { get; set; }

        public string Summary
        {
            get { return _summary; }
            set
            {
                var text = value ?? string.Empty;
                if (_summary == text) return;
                _summary = text;
                Invalidate();
            }
        }

        /// <summary>本库位是否有可启动的通道（已扫码上料、有条码）；决定"启动本库位"按钮是否可用。</summary>
        public bool CanStart
        {
            get { return _canStart; }
            set
            {
                if (_canStart == value) return;
                _canStart = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int w = Width, h = Height;
            if (w < 20 || h < 20) return;

            // 外框与底色
            using (var fill = new SolidBrush(Theme.Card))
            {
                g.FillRectangle(fill, 0, 0, w - 1, h - 1);
            }
            using (var border = new Pen(Theme.BorderStrong, 1f))
            {
                g.DrawRectangle(border, 0, 0, w - 1, h - 1);
            }

            // 标题栏
            using (var head = new SolidBrush(Theme.CardAlt))
            {
                g.FillRectangle(head, 1, 1, w - 3, HeaderHeight - 1);
            }
            using (var line = new Pen(Theme.Border, 1f))
            {
                g.DrawLine(line, 1, HeaderHeight, w - 2, HeaderHeight);
            }
            using (var accent = new SolidBrush(Theme.Primary))
            {
                g.FillRectangle(accent, 1, 1, 4, HeaderHeight - 1);
            }

            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (var titleFont = Theme.Font(10.8f, FontStyle.Bold))
            using (var titleBrush = new SolidBrush(Theme.Text))
            {
                g.DrawString(Title, titleFont, titleBrush, 12, 6);
            }
            if (!string.IsNullOrEmpty(_summary))
            {
                using (var sumFont = Theme.Font(10f, FontStyle.Bold))
                using (var sumBrush = new SolidBrush(Color.FromArgb(52, 66, 80)))
                using (var right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                {
                    g.DrawString(_summary, sumFont, sumBrush, new RectangleF(80, 1, Math.Max(0, w - 92), HeaderHeight - 1), right);
                }
            }
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            LayoutCards();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutCards();
        }

        private void LayoutCards()
        {
            if (Cards == null || Cards.Length == 0) return;
            int rows = Math.Max(1, SlotRows);
            int cols = Math.Max(1, SlotCols);
            int areaW = Width - Pad * 2 - (cols - 1) * Gap;
            int areaH = Height - HeaderHeight - Pad * 2 - (rows - 1) * Gap;
            if (areaW <= 0 || areaH <= 0) return;
            // 始终在可视区域内均分铺满，绝不出现滚动条；卡片内部按尺寸自适应字号与排版
            int cardW = areaW / cols;
            int cardH = areaH / rows;
            if (cardW < 30 || cardH < 30) return;
            for (var i = 0; i < Cards.Length && i < rows * cols; i++)
            {
                var card = Cards[i];
                if (card == null) continue;
                var r = i / cols;
                var c = i % cols;
                card.SetBounds(Pad + c * (cardW + Gap), HeaderHeight + Pad + r * (cardH + Gap), cardW, cardH);
            }
        }

        protected override void OnControlRemoved(ControlEventArgs e)
        {
            base.OnControlRemoved(e);
        }
    }
}
