// 提供列表虚拟化可见区与缓冲区索引范围计算、滚动条参数计算及搜索防抖常量纯函数（不依赖 WinForms 句柄）
using System;

namespace SlideKeeper.Viewer
{
    internal struct VisibleRowRange
    {
        public int StartIndex;
        public int EndIndex;
        public int VisibleCount;
        public int TotalListHeight;
    }

    internal struct VirtualScrollBarMetrics
    {
        public bool ShowScrollBar;
        public int Minimum;
        public int Maximum;
        public int LargeChange;
        public int SmallChange;
        public int ClampedOffsetY;
        public int MaxScrollY;
    }

    internal static class VirtualListLayoutHelper
    {
        public const int DefaultBufferRows = 4;
        public const int SearchDebounceIntervalMs = 200;

        public static VisibleRowRange ComputeVisibleRange(
            int totalCount,
            int rowHeight,
            int listTopOffsetY,
            int scrollOffsetY,
            int viewportHeight,
            int bufferRows)
        {
            int safeCount = Math.Max(0, totalCount);
            int safeRowH = Math.Max(1, rowHeight);
            int safeBuffer = Math.Max(0, bufferRows);

            if (safeCount == 0)
            {
                return new VisibleRowRange
                {
                    StartIndex = 0,
                    EndIndex = 0,
                    VisibleCount = 0,
                    TotalListHeight = 0
                };
            }

            long totalListHLong = (long)safeCount * safeRowH;
            int totalListH = totalListHLong > int.MaxValue ? int.MaxValue : (int)totalListHLong;

            int safeViewportH = Math.Max(1, viewportHeight);
            int relTop = Math.Max(0, scrollOffsetY - listTopOffsetY);
            int relBottom = Math.Max(1, scrollOffsetY + safeViewportH - listTopOffsetY);

            int firstVisible = Math.Min(safeCount - 1, relTop / safeRowH);
            int lastVisible = Math.Min(safeCount - 1, Math.Max(firstVisible, (relBottom - 1) / safeRowH));

            int startIndex = Math.Max(0, firstVisible - safeBuffer);
            int endIndex = Math.Min(safeCount, lastVisible + 1 + safeBuffer);

            return new VisibleRowRange
            {
                StartIndex = startIndex,
                EndIndex = endIndex,
                VisibleCount = Math.Max(0, endIndex - startIndex),
                TotalListHeight = totalListH
            };
        }

        public static VirtualScrollBarMetrics ComputeScrollBarMetrics(
            int totalContentHeight,
            int viewportHeight,
            int requestedScrollY,
            int smallStep)
        {
            int safeContentH = Math.Max(0, totalContentHeight);
            int safeViewportH = Math.Max(1, viewportHeight);
            int maxScrollY = Math.Max(0, safeContentH - safeViewportH);
            bool show = maxScrollY > 0;
            int clamped = Math.Max(0, Math.Min(maxScrollY, requestedScrollY));
            int largeChange = Math.Max(1, safeViewportH);
            int maximum = show ? Math.Max(0, safeContentH - 1) : 0;
            int smallChange = Math.Max(1, Math.Min(largeChange, Math.Max(16, smallStep)));

            return new VirtualScrollBarMetrics
            {
                ShowScrollBar = show,
                Minimum = 0,
                Maximum = maximum,
                LargeChange = largeChange,
                SmallChange = smallChange,
                ClampedOffsetY = clamped,
                MaxScrollY = maxScrollY
            };
        }
    }
}
