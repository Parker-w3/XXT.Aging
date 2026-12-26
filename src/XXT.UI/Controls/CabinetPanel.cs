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
        private bool _btnHover;
        private bool _canStart;
        private const int HeaderHeight = 30;
        private const int Pad = 8;
        private const int Gap = 8;
        private const int StartButtonWidth = 88;
        private const int StartButtonHeight = 22;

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

        /// <summary>点击"启动本库位"按钮（启动当前库位所有有条码通道）。</summary>
        public event EventHandler StartClicked;

        private Rectangle StartButtonRect(int width)
        {
            return new Rectangle(width - 12 - StartButtonWidth, 4, StartButtonWidth, StartButtonHeight);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var hit = _canStart && StartButtonRect(Width).Contains(e.Location);
            Cursor = hit ? Cursors.Hand : Cursors.Default;
            if (hit != _btnHover)
            {
                _btnHover = hit;
                Invalidate(StartButtonRect(Width));
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_btnHover)
            {
                _btnHover = false;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && _canStart && StartButtonRect(Width).Contains(e.Location))
            {
                var handler = StartClicked;
                if (handler != null) handler(this, EventArgs.Empty);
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
            using (var titleFont = Theme.Font(9.2f, FontStyle.Bold))
            using (var titleBrush = new SolidBrush(Theme.Text))
            {
                g.DrawString(Title, titleFont, titleBrush, 12, 7);
            }
            if (!string.IsNullOrEmpty(_summary))
            {
                using (var sumFont = Theme.Font(8.2f))
                using (var sumBrush = new SolidBrush(Theme.Muted))
                using (var right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                {
                    g.DrawString(_summary, sumFont, sumBrush, new RectangleF(60, 1, Math.Max(0, w - 72 - StartButtonWidth - 12), HeaderHeight - 1), right);
                }
            }

            // 库位级"启动本库位"按钮：一键启动当前库位所有有条码（已上料）的通道
            var btn = StartButtonRect(w);
            using (var btnFill = new SolidBrush(_canStart ? (_btnHover ? Color.FromArgb(52, 106, 146) : Theme.Primary) : Color.FromArgb(226, 231, 236)))
            using (var btnBorder = new Pen(_canStart ? Theme.Primary : Theme.Border, 1f))
            using (var btnText = new SolidBrush(_canStart ? Color.White : Color.FromArgb(140, 150, 160)))
            using (var btnFont = Theme.Font(8.6f, FontStyle.Bold))
            using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.FillRectangle(btnFill, btn);
                g.DrawRectangle(btnBorder, btn.X, btn.Y, btn.Width - 1, btn.Height - 1);
                g.DrawString("启动本库位", btnFont, btnText, btn, center);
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
            int cardW = areaW / cols;
            int cardH = areaH / rows;
            if (cardW < 40 || cardH < 40) return;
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
