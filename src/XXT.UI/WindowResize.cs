using System;
using System.Drawing;

namespace XXT.UI
{
    /// <summary>
    /// 主窗体屏幕适配与可调整尺寸辅助：
    /// 依据当前显示器工作区计算适配的最小尺寸与默认普通窗口矩形，并提供四边/四角缩放命中判定。
    /// 设计原则：窗口默认最大化铺满工作区（保留任务栏），但还原/拖动边缘后必须能自由缩放，不能锁死尺寸。
    /// </summary>
    public static class WindowResizeHelper
    {
        /// <summary>默认最小窗口宽度（1920×1080 100% 缩放下）。</summary>
        public const int DefaultMinWidth = 960;
        /// <summary>默认最小窗口高度（1920×1080 100% 缩放下）。</summary>
        public const int DefaultMinHeight = 620;
        /// <summary>四边/四角可拖拽缩放的热区宽度（像素）。</summary>
        public const int ResizeGrip = 7;

        /// <summary>
        /// 按屏幕工作区计算最小可缩放尺寸：不超过工作区（兼容 125% / 150% 系统缩放的小逻辑分辨率），
        /// 确保窗口总能被拖小到屏幕以内，而不是被固定成大尺寸。
        /// </summary>
        public static Size ComputeMinimumSize(Rectangle workArea)
        {
            var w = Math.Min(DefaultMinWidth, Math.Max(480, workArea.Width - 40));
            var h = Math.Min(DefaultMinHeight, Math.Max(360, workArea.Height - 40));
            return new Size(w, h);
        }

        /// <summary>按屏幕工作区计算默认普通窗口（还原）矩形：约为工作区的 88%，居中且不超出工作区。</summary>
        public static Rectangle ComputeNormalBounds(Rectangle workArea, Size minSize)
        {
            if (workArea.Width <= 0 || workArea.Height <= 0)
                return new Rectangle(0, 0, DefaultMinWidth, DefaultMinHeight);
            var minW = Math.Min(minSize.Width, workArea.Width);
            var minH = Math.Min(minSize.Height, workArea.Height);
            var w = Math.Max(minW, Math.Min(workArea.Width, (int)Math.Round(workArea.Width * 0.88)));
            var h = Math.Max(minH, Math.Min(workArea.Height, (int)Math.Round(workArea.Height * 0.88)));
            return new Rectangle(
                workArea.Left + (workArea.Width - w) / 2,
                workArea.Top + (workArea.Height - h) / 2,
                w,
                h);
        }

        /// <summary>把目标普通窗口矩形约束到当前工作区内，并保证不小于最小尺寸、拖动后不会完全跑出屏幕。</summary>
        public static Rectangle ClampNormalBounds(Rectangle target, Rectangle workArea, Size minSize)
        {
            if (workArea.Width <= 0 || workArea.Height <= 0) return target;
            var minW = Math.Min(minSize.Width, workArea.Width);
            var minH = Math.Min(minSize.Height, workArea.Height);
            var w = Math.Max(minW, Math.Min(target.Width, workArea.Width));
            var h = Math.Max(minH, Math.Min(target.Height, workArea.Height));
            var x = target.X;
            var y = target.Y;
            // 窗口完全偏离屏幕时居中还原
            if (x + w < workArea.Left + 80 || x > workArea.Right - 80)
                x = workArea.Left + (workArea.Width - w) / 2;
            if (y + 40 < workArea.Top || y > workArea.Bottom - 40)
                y = workArea.Top + (workArea.Height - h) / 2;
            x = Math.Max(workArea.Left, Math.Min(x, workArea.Right - Math.Min(w, 120)));
            y = Math.Max(workArea.Top, Math.Min(y, workArea.Bottom - 40));
            return new Rectangle(x, y, w, h);
        }

        /// <summary>命中窗体四边/四角缩放热区时返回 Win32 的 HT 值（HTLEFT=10 等），否则返回 0。</summary>
        public static int HitTestResizeEdge(Point clientPoint, Size clientSize, int grip)
        {
            if (clientSize.Width <= 0 || clientSize.Height <= 0) return 0;
            if (grip < 1) grip = 1;
            var left = clientPoint.X <= grip;
            var right = clientPoint.X >= clientSize.Width - grip;
            var top = clientPoint.Y <= grip;
            var bottom = clientPoint.Y >= clientSize.Height - grip;
            if (top && left) return Native.HTTOPLEFT;
            if (top && right) return Native.HTTOPRIGHT;
            if (bottom && left) return Native.HTBOTTOMLEFT;
            if (bottom && right) return Native.HTBOTTOMRIGHT;
            if (left) return Native.HTLEFT;
            if (right) return Native.HTRIGHT;
            if (top) return Native.HTTOP;
            if (bottom) return Native.HTBOTTOM;
            return 0;
        }
    }
}
