using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace XXT.UI
{
    /// <summary>扫码输入框：白底描边容器 + 单行文本框（空内容时由文本框自身绘制占位提示）。</summary>
    public class ScanInput : Panel
    {
        private bool _focused;
        private string _placeholder = string.Empty;

        public ScanInput()
        {
            BackColor = Color.White;
            Padding = new Padding(10, 9, 10, 8);
            Box = new PlaceholderTextBox
            {
                BorderStyle = BorderStyle.None,
                Dock = DockStyle.Fill,
                Font = Theme.Mono(12.5f, FontStyle.Bold),
                ForeColor = Theme.Text,
                BackColor = Color.White
            };
            Controls.Add(Box);
            Box.Enter += delegate { _focused = true; Invalidate(); };
            Box.Leave += delegate { _focused = false; Invalidate(); };
            Box.TextChanged += delegate { Box.Invalidate(); };
        }

        public TextBox Box { get; private set; }

        public string Value { get { return (Box.Text ?? string.Empty).Trim(); } }

        /// <summary>输入框占位提示（空内容时显示在输入框内；不占用额外布局）。</summary>
        public string Placeholder
        {
            get { return _placeholder; }
            set
            {
                _placeholder = value ?? string.Empty;
                var box = Box as PlaceholderTextBox;
                if (box != null) box.Placeholder = _placeholder;
                Box.Invalidate();
            }
        }

        public override string Text
        {
            get { return Box.Text; }
            set { Box.Text = value ?? string.Empty; }
        }

        public void SetInputEnabled(bool enabled)
        {
            Box.Enabled = enabled;
            Box.BackColor = enabled ? Color.White : Theme.CardAlt;
            Box.ForeColor = enabled ? Theme.Text : Theme.LightText;
            BackColor = enabled ? Color.White : Theme.CardAlt;
            Box.Invalidate();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);
            using (var pen = new Pen(_focused ? Theme.Primary : Theme.BorderStrong, _focused ? 2f : 1f))
            {
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        /// <summary>支持占位提示的单行文本框：WM_PAINT / WM_PRINT / WM_PRINTCLIENT 后自行绘制提示，兼容截图。</summary>
        private sealed class PlaceholderTextBox : TextBox
        {
            private bool _empty = true;
            private string _placeholder = string.Empty;

            public string Placeholder
            {
                get { return _placeholder; }
                set { _placeholder = value ?? string.Empty; Invalidate(); }
            }

            protected override void OnTextChanged(EventArgs e)
            {
                _empty = string.IsNullOrEmpty(Text);
                base.OnTextChanged(e);
                Invalidate();
            }

            protected override void WndProc(ref Message m)
            {
                var msg = m.Msg;
                base.WndProc(ref m);
                if (!_empty || string.IsNullOrEmpty(_placeholder)) return;
                if (msg == 0x000F) // WM_PAINT
                {
                    using (var g = Graphics.FromHwnd(Handle)) DrawPlaceholder(g);
                }
                else if ((msg == 0x0317 || msg == 0x0318) && m.WParam != IntPtr.Zero) // WM_PRINT / WM_PRINTCLIENT
                {
                    using (var g = Graphics.FromHdc(m.WParam)) DrawPlaceholder(g);
                }
            }

            private void DrawPlaceholder(Graphics g)
            {
                var rect = ClientRectangle;
                rect.Offset(1, 0);
                var font = Theme.Font(11f);
                TextRenderer.DrawText(g, _placeholder, font, rect, Color.FromArgb(133, 147, 160),
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }
}
