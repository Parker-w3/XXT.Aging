using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace XXT.UI
{
        public class ScanInput : Panel
        {
            private bool _focused;

            public ScanInput()
            {
                BackColor = Color.White;
                Padding = new Padding(10, 9, 10, 8);
                Box = new TextBox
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
            }

            public TextBox Box { get; private set; }

            public string Value { get { return (Box.Text ?? string.Empty).Trim(); } }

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
        }
}
