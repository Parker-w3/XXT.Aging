using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using XXT.Application;
using XXT.Domain;

namespace XXT.UI
{
    /// <summary>
    /// 运行日志列表（ListBox 风格）：每行「时间 + 日志内容」，自动换行完整显示，可滚动；
    /// 按类别着色：报警/不良/故障=红、警告=橙、成功/完成=绿、一般信息=蓝灰。最新日志在最上方。
    /// 小字号高密度显示，开启双缓冲并屏蔽背景擦除，刷新不闪烁。
    /// </summary>
    public class RunLogFeed : ListBox
    {
        private static readonly Color AlarmColor = Color.FromArgb(190, 32, 32);
        private static readonly Color WarnColor = Color.FromArgb(170, 88, 0);
        private static readonly Color OkColor = Color.FromArgb(22, 108, 48);
        private static readonly Color InfoColor = Color.FromArgb(42, 54, 66);
        private static readonly Color TimeColor = Color.FromArgb(112, 126, 140);
        private const float MsgFontSize = 8.4f;
        private const float TimeFontSize = 7.8f;
        private const int TimeWidth = 54;
        private const int LeftPad = 5;
        private const int MsgLeft = 60;

        private readonly Font _msgFont;
        private readonly Font _msgBoldFont;
        private readonly Font _timeFont;
        private readonly Font _emptyFont;
        private readonly List<RunLogItem> _items = new List<RunLogItem>();
        private bool _rebuilding;
        private int _lastLayoutWidth = -1;

        public RunLogFeed()
        {
            DrawMode = DrawMode.OwnerDrawVariable;
            BorderStyle = BorderStyle.None;
            BackColor = Color.White;
            ForeColor = InfoColor;
            IntegralHeight = false;
            SelectionMode = SelectionMode.None;
            TabStop = false;
            MaxItems = 200;
            ItemHeight = 20;
            _msgFont = Theme.Font(MsgFontSize, FontStyle.Regular);
            _msgBoldFont = Theme.Font(MsgFontSize, FontStyle.Bold);
            _timeFont = Theme.Mono(TimeFontSize, FontStyle.Regular);
            _emptyFont = Theme.Font(9.2f, FontStyle.Regular);
            try
            {
                var prop = typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
                if (prop != null) prop.SetValue(this, true, null);
                SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            }
            catch { }
        }

        public int MaxItems { get; set; }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _msgFont.Dispose();
                _msgBoldFont.Dispose();
                _timeFont.Dispose();
                _emptyFont.Dispose();
            }
            base.Dispose(disposing);
        }

        /// <summary>仅当内容变化时才重建列表，避免每次刷新清空重绘导致闪烁。</summary>
        public void SetItems(IEnumerable<RunLogItem> items)
        {
            var list = new List<RunLogItem>();
            if (items != null)
            {
                foreach (var it in items)
                {
                    if (it == null) continue;
                    list.Add(it);
                    if (list.Count >= MaxItems) break;
                }
            }
            if (SameItems(list)) return;
            _items.Clear();
            _items.AddRange(list);
            RebuildList();
        }

        private bool SameItems(List<RunLogItem> list)
        {
            if (list.Count != _items.Count) return false;
            for (var i = 0; i < list.Count; i++)
            {
                var a = _items[i];
                var b = list[i];
                if (!ReferenceEquals(a, b) &&
                    (a.TimeText != b.TimeText || a.Kind != b.Kind || a.Message != b.Message)) return false;
            }
            return true;
        }

        private void RebuildList()
        {
            if (_rebuilding) return;
            _rebuilding = true;
            try
            {
                BeginUpdate();
                try
                {
                    Items.Clear();
                    if (_items.Count == 0)
                    {
                        Items.Add(new RunLogItem { Kind = "EMPTY", Message = "暂无运行日志" });
                    }
                    else
                    {
                        foreach (var it in _items) Items.Add(it);
                    }
                }
                finally
                {
                    EndUpdate();
                }
                if (IsHandleCreated && TopIndex != 0) TopIndex = 0;
                Invalidate();
            }
            catch { }
            finally { _rebuilding = false; }
        }

        private Font FontFor(RunLogItem item)
        {
            var bold = item != null && (item.Kind == "ALARM" || item.Kind == "WARN");
            return bold ? _msgBoldFont : _msgFont;
        }

        private int MessageWidth
        {
            get { return Math.Max(80, ClientSize.Width - MsgLeft - 8); }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            // 仅宽度变化时重建（换行结果可能变化），避免尺寸事件与列表重建互相触发造成卡顿
            var width = ClientSize.Width;
            if (width == _lastLayoutWidth || _rebuilding || Items.Count == 0) return;
            _lastLayoutWidth = width;
            RebuildList();
        }

        protected override void OnMeasureItem(MeasureItemEventArgs e)
        {
            base.OnMeasureItem(e);
            var item = e.Index >= 0 && e.Index < Items.Count ? Items[e.Index] as RunLogItem : null;
            if (item == null || item.Kind == "EMPTY")
            {
                e.ItemHeight = 26;
                return;
            }
            var text = Localization.Tr(item.Message ?? string.Empty);
            var size = TextRenderer.MeasureText(text, FontFor(item), new Size(MessageWidth, 4000),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
            e.ItemHeight = Math.Max(19, size.Height + 4);
        }

        protected override void WndProc(ref Message m)
        {
            // 屏蔽背景擦除（WM_ERASEBKGND），配合双缓冲消除刷新闪烁
            if (m.Msg == 0x0014)
            {
                m.Result = (IntPtr)1;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            base.OnDrawItem(e);
            if (e.Index < 0 || e.Index >= Items.Count) return;
            var g = e.Graphics;
            var bounds = e.Bounds;
            using (var bg = new SolidBrush(BackColor))
            {
                g.FillRectangle(bg, bounds);
            }
            var item = Items[e.Index] as RunLogItem;
            if (item == null) return;
            if (item.Kind == "EMPTY")
            {
                using (var brush = new SolidBrush(Theme.LightText))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(Localization.T("暂无运行日志", "No logs"), _emptyFont, brush,
                        new RectangleF(bounds.X, bounds.Y, bounds.Width, bounds.Height), sf);
                }
                return;
            }

            Color color;
            switch ((item.Kind ?? "INFO").ToUpperInvariant())
            {
                case "ALARM": color = AlarmColor; break;
                case "WARN": color = WarnColor; break;
                case "OK": color = OkColor; break;
                default: color = InfoColor; break;
            }
            TextRenderer.DrawText(g, item.TimeText ?? string.Empty, _timeFont,
                new Rectangle(bounds.X + LeftPad, bounds.Y + 2, TimeWidth, 16), TimeColor,
                TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            var message = Localization.Tr(item.Message ?? string.Empty);
            TextRenderer.DrawText(g, message, FontFor(item),
                new Rectangle(bounds.X + MsgLeft, bounds.Y + 1, Math.Max(40, bounds.Width - MsgLeft - 6), bounds.Height - 3), color,
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.Left | TextFormatFlags.NoPadding);
            using (var pen = new Pen(Color.FromArgb(236, 239, 242), 1f))
            {
                g.DrawLine(pen, bounds.X + 3, bounds.Bottom - 1, bounds.Right - 3, bounds.Bottom - 1);
            }
        }
    }
}
