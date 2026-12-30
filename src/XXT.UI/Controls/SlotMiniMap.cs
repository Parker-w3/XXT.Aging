using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using XXT.Application;
using XXT.Domain;

namespace XXT.UI
{
    /// <summary>当前库位的槽位缩略图：按行×列显示每个位置的占用/状态/条码，并高亮扫码待上料位置。</summary>
    public class SlotMiniMap : Control
    {
        private int _cabinetIndex = -1;
        private int _rows = 2;
        private int _cols = 2;
        private int _highlight = -1;
        private IList<ChannelSnapshot> _channels = new List<ChannelSnapshot>();

        public SlotMiniMap()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.CardAlt;
        }

        public void SetData(int cabinetIndex, int rows, int cols, IList<ChannelSnapshot> channels, int highlightIndex)
        {
            _cabinetIndex = cabinetIndex;
            _rows = Math.Max(1, rows);
            _cols = Math.Max(1, cols);
            _channels = channels ?? new List<ChannelSnapshot>();
            _highlight = highlightIndex;
            Invalidate();
        }

        private ChannelSnapshot Find(int index)
        {
            if (_channels == null) return null;
            if (index >= 0 && index < _channels.Count && _channels[index] != null && _channels[index].Index == index) return _channels[index];
            for (var i = 0; i < _channels.Count; i++)
            {
                if (_channels[i] != null && _channels[i].Index == index) return _channels[i];
            }
            return null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);
            if (_cabinetIndex < 0 || Width < 40 || Height < 40) return;

            const int pad = 6;
            const int gap = 6;
            var per = _rows * _cols;
            var areaW = Width - pad * 2 - gap * (_cols - 1);
            var areaH = Height - pad * 2 - gap * (_rows - 1);
            if (areaW <= 0 || areaH <= 0) return;
            var cw = areaW / _cols;
            var ch = areaH / _rows;
            var compact = cw < 96 || ch < 76;

            for (var i = 0; i < per; i++)
            {
                var r = i / _cols;
                var c = i % _cols;
                var rect = new Rectangle(pad + c * (cw + gap), pad + r * (ch + gap), cw, ch);
                var index = _cabinetIndex * per + i;
                var snap = Find(index);
                var state = snap == null ? ChannelState.Idle : snap.State;
                var accent = Theme.StateColor(state);
                var highlighted = index == _highlight;

                Color fill;
                switch (state)
                {
                    case ChannelState.Ready: fill = Theme.Alpha(Theme.Cyan, 26); break;
                    case ChannelState.Running: fill = Theme.Alpha(Theme.Primary, 24); break;
                    case ChannelState.Pass: fill = Theme.Alpha(Theme.Success, 22); break;
                    case ChannelState.Fail: fill = Theme.Alpha(Theme.Danger, 22); break;
                    case ChannelState.Fault: fill = Theme.Alpha(Theme.Warning, 24); break;
                    case ChannelState.Paused: fill = Color.FromArgb(255, 249, 235); break;
                    case ChannelState.NoProduct: fill = Color.FromArgb(255, 244, 214); break;
                    case ChannelState.Disabled: fill = Color.FromArgb(214, 220, 226); break;
                    default: fill = Color.White; break;
                }
                using (var brush = new SolidBrush(fill)) g.FillRectangle(brush, rect);
                if (highlighted)
                {
                    using (var overlay = new SolidBrush(Theme.Alpha(Theme.Primary, 18))) g.FillRectangle(overlay, rect);
                }

                // 边框
                var borderColor = highlighted ? Theme.PrimaryDark : (state == ChannelState.Idle ? Theme.Border : Theme.Alpha(accent, 150));
                using (var pen = new Pen(borderColor, highlighted ? 2f : 1f))
                {
                    if (highlighted)
                    {
                        g.DrawRectangle(pen, rect.X + 1, rect.Y + 1, rect.Width - 3, rect.Height - 2);
                        g.DrawRectangle(pen, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
                    }
                    else
                    {
                        g.DrawRectangle(pen, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
                    }
                }

                // 位置名（如 A1）
                var name = snap == null ? ("?" + (i + 1)) : snap.Name;
                using (var nameFont = Theme.Font(compact ? 8.2f : 9.2f, FontStyle.Bold))
                using (var nameBrush = new SolidBrush(Theme.Text))
                {
                    g.DrawString(name, nameFont, nameBrush, rect.X + 6, rect.Y + 4);
                }
                // 状态文字（非紧凑时右上角显示）
                if (!compact)
                {
                    using (var stFont = Theme.Font(7.6f, FontStyle.Bold))
                    using (var stBrush = new SolidBrush(accent))
                    using (var right = new StringFormat { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap })
                    {
                        g.DrawString(snap == null ? Localization.T("空闲", "Idle") : Localization.Tr(snap.StateText), stFont, stBrush, new RectangleF(rect.Right - 62, rect.Y + 5, 56, 14), right);
                    }
                }

                // 条码
                using (var snFont = Theme.Mono(compact ? 7f : 7.7f))
                using (var snBrush = new SolidBrush(state == ChannelState.Idle ? Theme.LightText : Theme.Text))
                using (var trim = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    var snText = snap == null ? "—" : (string.IsNullOrEmpty(snap.Sn) ? (state == ChannelState.NoProduct ? Localization.T("无产品", "No Product") : (state == ChannelState.Disabled ? Localization.T("已禁用", "Disabled") : (state == ChannelState.Paused ? Localization.T("已暂停", "Paused") : Localization.T("空闲", "Idle")))) : snap.Sn);
                    g.DrawString(snText, snFont, snBrush, new RectangleF(rect.X + 6, rect.Y + (compact ? 21 : 24), rect.Width - 12, 14), trim);
                }

                // 底部：温度或待上料提示
                if (state == ChannelState.Running || state == ChannelState.Pass || state == ChannelState.Fail || state == ChannelState.Fault)
                {
                    using (var tempFont = Theme.Mono(compact ? 8f : 8.8f, FontStyle.Bold))
                    using (var tempBrush = new SolidBrush(state == ChannelState.Running || state == ChannelState.Pass ? Theme.Text : accent))
                    using (var right = new StringFormat { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap })
                    {
                        var temp = snap.CurrentTemp.ToString("0.0") + "℃";
                        g.DrawString(temp, tempFont, tempBrush, new RectangleF(rect.X + 4, rect.Bottom - 20, rect.Width - 10, 15), right);
                    }
                }
                if (highlighted)
                {
                    using (var tagFont = Theme.Font(7.4f, FontStyle.Bold))
                    using (var tagBrush = new SolidBrush(Theme.PrimaryDark))
                    {
                        g.DrawString(compact ? Localization.T("当前", "Current") : Localization.T("当前待上料", "Next Slot"), tagFont, tagBrush, rect.X + 6, rect.Bottom - 18);
                    }
                }
            }
        }
    }
}
