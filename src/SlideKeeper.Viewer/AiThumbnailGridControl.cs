// 缩略图选页墙控件：虚拟化 3 列网格自绘、24 张内存位图 LRU 即淘汰即释放、无锁位图读取、50ms 合并局部重绘与短课件底对齐布局
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 缩略图网格布局计算快照（纯几何结构，不依赖 WinForms 句柄，可直接单元测试）。
    /// </summary>
    public struct AiThumbnailGridLayoutMetrics
    {
        public int ColumnCount;
        public int ItemCount;
        public int RowCount;
        public int ViewportWidth;
        public int ViewportHeight;
        public int OuterPadX;
        public int OuterPadY;
        public int ColumnGap;
        public int RowGap;
        public int CellPadding;
        public int CaptionMarginTop;
        public int InfoRowHeight;
        public int ColumnWidth;
        public int ImageWidth;
        public int ImageHeight;
        public int CellHeight;
        public int TotalGridHeight;
        public int BottomAlignOffsetY;
        public int GridOriginX;
        public int GridOriginY;
        public int MaxScrollY;
        public int ClampedScrollY;
        public bool ShowScrollBar;
        public int VisibleStartRow;
        public int VisibleEndRow;
        public int BufferedStartRow;
        public int BufferedEndRow;
    }

    /// <summary>
    /// 缩略图网格布局纯函数计算器：提供列宽、16:9 格高、行数、底部对齐偏移、可视行与缓冲行范围及命中矩形计算。
    /// </summary>
    public static class AiThumbnailGridLayoutHelper
    {
        public const int ColumnCount = 3;
        public const int DefaultBufferRows = 1;
        public const int DefaultBitmapCacheCapacity = 24;
        public const int CoalesceRepaintIntervalMs = 50;
        public const int ScrollSettleIntervalMs = 160;

        public const int OuterPadXLogical = 26;
        public const int OuterPadYLogical = 20;
        public const int ColumnGapLogical = 18;
        public const int RowGapLogical = 18;
        public const int CellPaddingLogical = 10;
        public const int CaptionMarginTopLogical = 9;
        public const int MinInfoRowHeightLogical = 34;

        public const float PageBadgeFontSizePt = 11.5F;
        public const float TitleLineFontSizePt = 12.5F;
        public const float CurrentTagFontSizePt = 10.5F;
        public const float PlaceholderPageFontSizePt = 15F;
        public const float PlaceholderMetaFontSizePt = 11.5F;

        public static int ComputeColumnWidth(
            int viewportWidth,
            int outerPadX,
            int columnGap,
            int columnCount = ColumnCount)
        {
            int safeCols = Math.Max(1, columnCount);
            int safeW = Math.Max(120, viewportWidth);
            int safePadX = Math.Max(0, outerPadX);
            int safeGap = Math.Max(0, columnGap);
            int innerW = Math.Max(60, safeW - safePadX * 2);
            int totalGap = safeGap * (safeCols - 1);
            return Math.Max(48, (innerW - totalGap) / safeCols);
        }

        public static Size ComputeImageSize(int columnWidth, int cellPadding)
        {
            int safeColW = Math.Max(48, columnWidth);
            int safePad = Math.Max(0, cellPadding);
            int imgW = Math.Max(32, safeColW - safePad * 2);
            int imgH = Math.Max(18, (int)Math.Round(imgW * 9.0 / 16.0));
            return new Size(imgW, imgH);
        }

        public static int ComputeCellHeight(
            int imageHeight,
            int cellPadding,
            int captionMarginTop,
            int infoRowHeight)
        {
            int safeImgH = Math.Max(18, imageHeight);
            int safePad = Math.Max(0, cellPadding);
            int safeCapGap = Math.Max(0, captionMarginTop);
            int safeInfoH = Math.Max(20, infoRowHeight);
            return safePad + safeImgH + safeCapGap + safeInfoH + safePad;
        }

        public static int ComputeRowCount(int itemCount, int columnCount = ColumnCount)
        {
            if (itemCount <= 0)
            {
                return 0;
            }

            int safeCols = Math.Max(1, columnCount);
            return (itemCount + safeCols - 1) / safeCols;
        }

        public static int ComputeTotalGridHeight(int rowCount, int cellHeight, int outerPadY, int rowGap)
        {
            if (rowCount <= 0)
            {
                return 0;
            }

            int safeCellH = Math.Max(1, cellHeight);
            int safePadY = Math.Max(0, outerPadY);
            int safeRowGap = Math.Max(0, rowGap);
            long total = (long)safePadY * 2 + (long)rowCount * safeCellH + (long)(rowCount - 1) * safeRowGap;
            return total > int.MaxValue ? int.MaxValue : (int)total;
        }

        public static int ComputeBottomAlignOffsetY(int totalGridHeight, int viewportHeight)
        {
            if (totalGridHeight <= 0 || viewportHeight <= 0 || totalGridHeight >= viewportHeight)
            {
                return 0;
            }

            return viewportHeight - totalGridHeight;
        }

        public static void ComputeVisibleRowRange(
            int rowCount,
            int gridOriginY,
            int cellHeight,
            int rowGap,
            int scrollOffsetY,
            int viewportHeight,
            int bufferRows,
            out int visibleStartRow,
            out int visibleEndRow,
            out int bufferedStartRow,
            out int bufferedEndRow)
        {
            if (rowCount <= 0)
            {
                visibleStartRow = -1;
                visibleEndRow = -1;
                bufferedStartRow = -1;
                bufferedEndRow = -1;
                return;
            }

            int safeCellH = Math.Max(1, cellHeight);
            int safeGap = Math.Max(0, rowGap);
            int pitch = safeCellH + safeGap;
            int safeViewportH = Math.Max(1, viewportHeight);
            int safeBuffer = Math.Max(0, bufferRows);

            int relTop = scrollOffsetY - gridOriginY;
            int relBottom = scrollOffsetY + safeViewportH - gridOriginY;

            if (relBottom <= 0)
            {
                visibleStartRow = 0;
                visibleEndRow = 0;
                bufferedStartRow = 0;
                bufferedEndRow = Math.Min(rowCount - 1, safeBuffer);
                return;
            }

            int firstRaw = relTop <= safeCellH - 1
                ? 0
                : (relTop - safeCellH + pitch) / pitch;
            int lastRaw = (relBottom - 1) / pitch;

            int first = Math.Max(0, Math.Min(rowCount - 1, firstRaw));
            int last = Math.Max(first, Math.Min(rowCount - 1, lastRaw));

            visibleStartRow = first;
            visibleEndRow = last;
            bufferedStartRow = Math.Max(0, first - safeBuffer);
            bufferedEndRow = Math.Min(rowCount - 1, last + safeBuffer);
        }

        public static AiThumbnailGridLayoutMetrics ComputeLayout(
            int itemCount,
            int viewportWidth,
            int viewportHeight,
            int scrollOffsetY,
            float scale,
            float uiScaleFactor,
            int measuredInfoRowHeight,
            int bufferRows = DefaultBufferRows)
        {
            float safeScale = Math.Max(1.0f, scale);
            float safeUiScale = Math.Max(1.0f, uiScaleFactor);
            int safeViewportW = Math.Max(120, viewportWidth);
            int safeViewportH = Math.Max(1, viewportHeight);

            int padX = AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, OuterPadXLogical);
            int padY = AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, OuterPadYLogical);
            int colGap = AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, ColumnGapLogical);
            int rowGap = AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, RowGapLogical);
            int cellPad = AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, CellPaddingLogical);
            int capGap = AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, CaptionMarginTopLogical);
            int minInfoH = AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, MinInfoRowHeightLogical);
            int infoH = Math.Max(minInfoH, measuredInfoRowHeight);

            if (safeViewportW - padX * 2 - colGap * (ColumnCount - 1) < ColumnCount * 60)
            {
                padX = Math.Max(DpiHelper.Scale(safeScale, 10), Math.Min(padX, safeViewportW / 16));
                colGap = Math.Max(DpiHelper.Scale(safeScale, 8), Math.Min(colGap, safeViewportW / 40));
            }

            int colWidth = ComputeColumnWidth(safeViewportW, padX, colGap, ColumnCount);
            Size imgSize = ComputeImageSize(colWidth, cellPad);
            int cellHeight = ComputeCellHeight(imgSize.Height, cellPad, capGap, infoH);
            int rowCount = ComputeRowCount(itemCount, ColumnCount);
            int totalHeight = ComputeTotalGridHeight(rowCount, cellHeight, padY, rowGap);
            int bottomOffset = ComputeBottomAlignOffsetY(totalHeight, safeViewportH);
            int maxScrollY = Math.Max(0, totalHeight - safeViewportH);
            int clampedScrollY = Math.Max(0, Math.Min(maxScrollY, scrollOffsetY));

            int gridContentW = colWidth * ColumnCount + colGap * (ColumnCount - 1);
            int gridOriginX = Math.Max(0, (safeViewportW - gridContentW) / 2);
            int gridOriginY = bottomOffset + padY;

            int visStart;
            int visEnd;
            int bufStart;
            int bufEnd;
            ComputeVisibleRowRange(
                rowCount,
                gridOriginY,
                cellHeight,
                rowGap,
                clampedScrollY,
                safeViewportH,
                bufferRows,
                out visStart,
                out visEnd,
                out bufStart,
                out bufEnd);

            return new AiThumbnailGridLayoutMetrics
            {
                ColumnCount = ColumnCount,
                ItemCount = Math.Max(0, itemCount),
                RowCount = rowCount,
                ViewportWidth = safeViewportW,
                ViewportHeight = safeViewportH,
                OuterPadX = padX,
                OuterPadY = padY,
                ColumnGap = colGap,
                RowGap = rowGap,
                CellPadding = cellPad,
                CaptionMarginTop = capGap,
                InfoRowHeight = infoH,
                ColumnWidth = colWidth,
                ImageWidth = imgSize.Width,
                ImageHeight = imgSize.Height,
                CellHeight = cellHeight,
                TotalGridHeight = totalHeight,
                BottomAlignOffsetY = bottomOffset,
                GridOriginX = gridOriginX,
                GridOriginY = gridOriginY,
                MaxScrollY = maxScrollY,
                ClampedScrollY = clampedScrollY,
                ShowScrollBar = maxScrollY > 0,
                VisibleStartRow = visStart,
                VisibleEndRow = visEnd,
                BufferedStartRow = bufStart,
                BufferedEndRow = bufEnd
            };
        }

        public static AiThumbnailGridLayoutMetrics ComputeLayoutWithScrollBar(
            int itemCount,
            int controlWidth,
            int controlHeight,
            int scrollBarWidth,
            int scrollOffsetY,
            float scale,
            float uiScaleFactor,
            int measuredInfoRowHeight,
            int bufferRows = DefaultBufferRows)
        {
            int safeW = Math.Max(120, controlWidth);
            int safeSbW = Math.Max(0, scrollBarWidth);

            AiThumbnailGridLayoutMetrics firstPass = ComputeLayout(
                itemCount,
                safeW,
                controlHeight,
                scrollOffsetY,
                scale,
                uiScaleFactor,
                measuredInfoRowHeight,
                bufferRows);

            if (!firstPass.ShowScrollBar || safeSbW <= 0)
            {
                return firstPass;
            }

            int adjustedW = Math.Max(120, safeW - safeSbW);
            return ComputeLayout(
                itemCount,
                adjustedW,
                controlHeight,
                scrollOffsetY,
                scale,
                uiScaleFactor,
                measuredInfoRowHeight,
                bufferRows);
        }

        public static Rectangle ComputeCellContentBounds(AiThumbnailGridLayoutMetrics metrics, int index)
        {
            if (index < 0 || index >= metrics.ItemCount || metrics.ColumnCount <= 0)
            {
                return Rectangle.Empty;
            }

            int row = index / metrics.ColumnCount;
            int col = index % metrics.ColumnCount;
            int x = metrics.GridOriginX + col * (metrics.ColumnWidth + metrics.ColumnGap);
            int y = metrics.GridOriginY + row * (metrics.CellHeight + metrics.RowGap);
            return new Rectangle(x, y, metrics.ColumnWidth, metrics.CellHeight);
        }

        public static Rectangle ComputeCellClientBounds(AiThumbnailGridLayoutMetrics metrics, int index)
        {
            Rectangle contentRect = ComputeCellContentBounds(metrics, index);
            if (contentRect.IsEmpty)
            {
                return Rectangle.Empty;
            }

            return new Rectangle(
                contentRect.X,
                contentRect.Y - metrics.ClampedScrollY,
                contentRect.Width,
                contentRect.Height);
        }

        public static int HitTestCellIndex(AiThumbnailGridLayoutMetrics metrics, Point clientPoint)
        {
            if (metrics.ItemCount <= 0 || metrics.RowCount <= 0 || metrics.VisibleStartRow < 0)
            {
                return -1;
            }

            for (int r = metrics.VisibleStartRow; r <= metrics.VisibleEndRow; r++)
            {
                int rowStartIdx = r * metrics.ColumnCount;
                int rowEndIdx = Math.Min(metrics.ItemCount, rowStartIdx + metrics.ColumnCount);
                for (int idx = rowStartIdx; idx < rowEndIdx; idx++)
                {
                    Rectangle rect = ComputeCellClientBounds(metrics, idx);
                    if (rect.Contains(clientPoint))
                    {
                        return idx;
                    }
                }
            }

            return -1;
        }

        public static int ComputeScrollOffsetToEnsureIndexVisible(
            AiThumbnailGridLayoutMetrics metrics,
            int index,
            bool centerInViewport = true)
        {
            if (metrics.MaxScrollY <= 0 || index < 0 || index >= metrics.ItemCount)
            {
                return 0;
            }

            Rectangle cellContent = ComputeCellContentBounds(metrics, index);
            if (cellContent.IsEmpty)
            {
                return 0;
            }

            int targetY;
            if (centerInViewport)
            {
                targetY = cellContent.Top - (metrics.ViewportHeight - cellContent.Height) / 2;
            }
            else if (cellContent.Top < metrics.ClampedScrollY)
            {
                targetY = cellContent.Top - metrics.OuterPadY;
            }
            else if (cellContent.Bottom > metrics.ClampedScrollY + metrics.ViewportHeight)
            {
                targetY = cellContent.Bottom + metrics.OuterPadY - metrics.ViewportHeight;
            }
            else
            {
                targetY = metrics.ClampedScrollY;
            }

            return Math.Max(0, Math.Min(metrics.MaxScrollY, targetY));
        }

        public static int ResolveCenterVisiblePageNumber(
            AiThumbnailGridLayoutMetrics metrics,
            IList<AiThumbnailPageSlot> slots)
        {
            if (slots == null || slots.Count == 0 || metrics.VisibleStartRow < 0)
            {
                return 1;
            }

            int centerRow = (metrics.VisibleStartRow + metrics.VisibleEndRow) / 2;
            int centerIndex = Math.Max(0, Math.Min(slots.Count - 1, centerRow * metrics.ColumnCount + metrics.ColumnCount / 2));
            return slots[centerIndex] != null ? Math.Max(1, slots[centerIndex].PageNumber) : 1;
        }

        public static Rectangle ComputeAspectFitRect(Size sourceSize, Rectangle container)
        {
            if (container.Width <= 0 || container.Height <= 0)
            {
                return Rectangle.Empty;
            }

            if (sourceSize.Width <= 0 || sourceSize.Height <= 0)
            {
                return container;
            }

            double scaleX = (double)container.Width / sourceSize.Width;
            double scaleY = (double)container.Height / sourceSize.Height;
            double scale = Math.Min(scaleX, scaleY);

            int drawW = Math.Max(1, (int)Math.Round(sourceSize.Width * scale));
            int drawH = Math.Max(1, (int)Math.Round(sourceSize.Height * scale));
            int drawX = container.X + (container.Width - drawW) / 2;
            int drawY = container.Y + (container.Height - drawH) / 2;
            return new Rectangle(drawX, drawY, drawW, drawH);
        }
    }

    /// <summary>
    /// 缩略图内存位图 LRU 缓存（默认上限 24 张）：超限淘汰最久未用项时立即 Dispose。
    /// </summary>
    internal sealed class AiThumbnailBitmapLruCache : IDisposable
    {
        private sealed class CacheEntry
        {
            public int PageNumber;
            public Bitmap Bitmap;
        }

        private readonly int _capacity;
        private readonly Dictionary<int, LinkedListNode<CacheEntry>> _lookup;
        private readonly LinkedList<CacheEntry> _mruList;

        public AiThumbnailBitmapLruCache(int capacity = AiThumbnailGridLayoutHelper.DefaultBitmapCacheCapacity)
        {
            _capacity = capacity > 0 ? capacity : AiThumbnailGridLayoutHelper.DefaultBitmapCacheCapacity;
            _lookup = new Dictionary<int, LinkedListNode<CacheEntry>>(_capacity);
            _mruList = new LinkedList<CacheEntry>();
        }

        public int Capacity
        {
            get { return _capacity; }
        }

        public int Count
        {
            get { return _lookup.Count; }
        }

        internal event Action<int> EntryEvictedForTest;

        public bool Contains(int pageNumber)
        {
            return _lookup.ContainsKey(pageNumber);
        }

        public bool TryGet(int pageNumber, out Bitmap bitmap)
        {
            LinkedListNode<CacheEntry> node;
            if (!_lookup.TryGetValue(pageNumber, out node))
            {
                bitmap = null;
                return false;
            }

            if (!ReferenceEquals(_mruList.First, node))
            {
                _mruList.Remove(node);
                _mruList.AddFirst(node);
            }

            bitmap = node.Value.Bitmap;
            return bitmap != null;
        }

        public void Put(int pageNumber, Bitmap bitmap)
        {
            if (pageNumber < 1 || bitmap == null)
            {
                return;
            }

            LinkedListNode<CacheEntry> existing;
            if (_lookup.TryGetValue(pageNumber, out existing))
            {
                if (!ReferenceEquals(existing.Value.Bitmap, bitmap))
                {
                    DisposeBitmapQuietly(existing.Value.Bitmap);
                    existing.Value.Bitmap = bitmap;
                }

                if (!ReferenceEquals(_mruList.First, existing))
                {
                    _mruList.Remove(existing);
                    _mruList.AddFirst(existing);
                }

                return;
            }

            while (_lookup.Count >= _capacity && _mruList.Last != null)
            {
                LinkedListNode<CacheEntry> lru = _mruList.Last;
                _mruList.RemoveLast();
                _lookup.Remove(lru.Value.PageNumber);
                DisposeBitmapQuietly(lru.Value.Bitmap);

                Action<int> evictedHandler = EntryEvictedForTest;
                if (evictedHandler != null)
                {
                    evictedHandler(lru.Value.PageNumber);
                }
            }

            var node = new LinkedListNode<CacheEntry>(new CacheEntry
            {
                PageNumber = pageNumber,
                Bitmap = bitmap
            });
            _mruList.AddFirst(node);
            _lookup[pageNumber] = node;
        }

        public bool Remove(int pageNumber)
        {
            LinkedListNode<CacheEntry> node;
            if (!_lookup.TryGetValue(pageNumber, out node))
            {
                return false;
            }

            _lookup.Remove(pageNumber);
            _mruList.Remove(node);
            DisposeBitmapQuietly(node.Value.Bitmap);
            return true;
        }

        public void Clear()
        {
            LinkedListNode<CacheEntry> cur = _mruList.First;
            while (cur != null)
            {
                DisposeBitmapQuietly(cur.Value.Bitmap);
                cur = cur.Next;
            }

            _mruList.Clear();
            _lookup.Clear();
        }

        public List<int> GetPageOrderMruToLru()
        {
            var result = new List<int>(_mruList.Count);
            LinkedListNode<CacheEntry> cur = _mruList.First;
            while (cur != null)
            {
                result.Add(cur.Value.PageNumber);
                cur = cur.Next;
            }

            return result;
        }

        public void Dispose()
        {
            Clear();
        }

        private static void DisposeBitmapQuietly(Bitmap bitmap)
        {
            if (bitmap != null)
            {
                try
                {
                    bitmap.Dispose();
                }
                catch
                {
                }
            }
        }
    }

    /// <summary>
    /// 虚拟化 3 列缩略图选页墙：自绘 16:9 缩略图与信息行、24 张位图 LRU 缓存、50ms 合并局部重绘与短课件底对齐排布。
    /// </summary>
    public sealed class AiThumbnailGridControl : Panel
    {
        private readonly VScrollBar _scrollBar;
        private readonly Timer _coalesceTimer;
        private readonly Timer _scrollSettleTimer;
        private readonly AiThumbnailBitmapLruCache _bitmapCache;
        private readonly List<AiThumbnailPageSlot> _slots = new List<AiThumbnailPageSlot>();
        private readonly Dictionary<int, int> _pageIndexByNumber = new Dictionary<int, int>();
        private readonly HashSet<int> _pendingInvalidatedPages = new HashSet<int>();
        private readonly HashSet<int> _decodeFailedPages = new HashSet<int>();
        private readonly List<Rectangle> _lastInvalidatedRectsForTest = new List<Rectangle>();

        private AiThumbnailCacheManager _cacheManager;
        private string _fingerprint = string.Empty;
        private int _currentPageNumber;
        private int _scrollOffsetY;
        private int _hoverIndex = -1;
        private int _pressedIndex = -1;
        private bool _mouseDown;
        private bool _isDragging;
        private int _dragStartScreenY;
        private int _lastDragScreenY;
        private bool _syncingScrollBar;
        private int _coalescedFlushCountForTest;

        private Font _badgeFont;
        private Font _titleFont;
        private Font _currentTagFont;
        private Font _placeholderPageFont;
        private Font _placeholderMetaFont;

        public event EventHandler<int> PageClicked;
        public event EventHandler<int> ViewportCenterPageChanged;

        public AiThumbnailGridControl()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);
            SetStyle(ControlStyles.StandardDoubleClick, false);

            ContextMenuStrip = null;
            _bitmapCache = new AiThumbnailBitmapLruCache(AiThumbnailGridLayoutHelper.DefaultBitmapCacheCapacity);

            _badgeFont = FontManager.CreateFont(AiThumbnailGridLayoutHelper.PageBadgeFontSizePt, FontStyle.Bold);
            _titleFont = FontManager.CreateFont(AiThumbnailGridLayoutHelper.TitleLineFontSizePt, UiFontWeight.Medium);
            _currentTagFont = FontManager.CreateFont(AiThumbnailGridLayoutHelper.CurrentTagFontSizePt, FontStyle.Bold);
            _placeholderPageFont = FontManager.CreateFont(AiThumbnailGridLayoutHelper.PlaceholderPageFontSizePt, FontStyle.Bold);
            _placeholderMetaFont = FontManager.CreateFont(AiThumbnailGridLayoutHelper.PlaceholderMetaFontSizePt, FontStyle.Regular);

            _scrollBar = new VScrollBar
            {
                Dock = DockStyle.Right,
                Visible = false,
                TabStop = false
            };
            _scrollBar.ValueChanged += OnScrollBarValueChanged;
            Controls.Add(_scrollBar);

            _coalesceTimer = new Timer
            {
                Interval = AiThumbnailGridLayoutHelper.CoalesceRepaintIntervalMs
            };
            _coalesceTimer.Tick += OnCoalesceTimerTick;

            _scrollSettleTimer = new Timer
            {
                Interval = AiThumbnailGridLayoutHelper.ScrollSettleIntervalMs
            };
            _scrollSettleTimer.Tick += OnScrollSettleTimerTick;

            RefreshTheme();
        }

        public int ScrollOffsetY
        {
            get { return _scrollOffsetY; }
            set
            {
                AiThumbnailGridLayoutMetrics metrics = ComputeCurrentLayout();
                int clamped = Math.Max(0, Math.Min(metrics.MaxScrollY, value));
                if (_scrollOffsetY != clamped)
                {
                    _scrollOffsetY = clamped;
                    SyncScrollBar(metrics);
                    Invalidate();
                    ScheduleScrollSettleNotification();
                }
            }
        }

        public int CurrentPageNumber
        {
            get { return _currentPageNumber; }
        }

        public int PageCount
        {
            get { return _slots.Count; }
        }

        internal AiThumbnailBitmapLruCache BitmapCacheForTest
        {
            get { return _bitmapCache; }
        }

        internal IReadOnlyList<Rectangle> LastInvalidatedRectsForTest
        {
            get { return _lastInvalidatedRectsForTest; }
        }

        internal int CoalescedFlushCountForTest
        {
            get { return _coalescedFlushCountForTest; }
        }

        public void SetPages(
            IList<CoursePage> pages,
            int currentPage,
            string fingerprint,
            AiThumbnailCacheManager cacheManager)
        {
            _coalesceTimer.Stop();
            _scrollSettleTimer.Stop();
            _pendingInvalidatedPages.Clear();
            _decodeFailedPages.Clear();
            _bitmapCache.Clear();
            _slots.Clear();
            _pageIndexByNumber.Clear();

            _cacheManager = cacheManager;
            _fingerprint = string.IsNullOrWhiteSpace(fingerprint) ? string.Empty : fingerprint.Trim();
            _currentPageNumber = Math.Max(0, currentPage);

            HashSet<int> cachedSet = null;
            if (_cacheManager != null && AiThumbnailCacheManager.IsValidFingerprint(_fingerprint))
            {
                cachedSet = new HashSet<int>(_cacheManager.GetCachedPages(_fingerprint, touchDeck: false));
            }

            if (pages != null)
            {
                for (int i = 0; i < pages.Count; i++)
                {
                    CoursePage src = pages[i];
                    if (src == null)
                    {
                        continue;
                    }

                    int pageNo = src.PageNumber > 0 ? src.PageNumber : (i + 1);
                    AiPageRowDisplay display = AiPanelLogic.FormatPageRow(src, _currentPageNumber);
                    string firstLine = display.IsEmptyText ? string.Empty : display.DisplayText;
                    bool isReady = cachedSet != null && cachedSet.Contains(pageNo);
                    string imagePath = isReady && _cacheManager != null
                        ? (_cacheManager.TryGetPageImagePath(_fingerprint, pageNo) ?? string.Empty)
                        : string.Empty;

                    if (isReady && string.IsNullOrEmpty(imagePath))
                    {
                        isReady = false;
                    }

                    var slot = new AiThumbnailPageSlot
                    {
                        PageNumber = pageNo,
                        FirstLine = firstLine,
                        Text = src.Text ?? string.Empty,
                        State = isReady ? AiThumbnailSlotState.Ready : AiThumbnailSlotState.Pending,
                        ImagePath = imagePath
                    };

                    _pageIndexByNumber[pageNo] = _slots.Count;
                    _slots.Add(slot);
                }
            }

            _hoverIndex = -1;
            _pressedIndex = -1;
            _mouseDown = false;
            _isDragging = false;
            _scrollOffsetY = 0;

            AiThumbnailGridLayoutMetrics metrics = ComputeCurrentLayout();
            SyncScrollBar(metrics);
            Invalidate();
        }

        public void SetCurrentPage(int currentPage)
        {
            int next = Math.Max(0, currentPage);
            if (_currentPageNumber == next)
            {
                return;
            }

            int prev = _currentPageNumber;
            _currentPageNumber = next;
            InvalidateCellForPage(prev);
            InvalidateCellForPage(next);
        }

        public void NotifyPageReady(int pageNumber)
        {
            int idx;
            if (!_pageIndexByNumber.TryGetValue(pageNumber, out idx))
            {
                return;
            }

            AiThumbnailPageSlot slot = _slots[idx];
            string imagePath = _cacheManager != null && AiThumbnailCacheManager.IsValidFingerprint(_fingerprint)
                ? (_cacheManager.TryGetPageImagePath(_fingerprint, pageNumber) ?? string.Empty)
                : slot.ImagePath;

            slot.State = AiThumbnailSlotState.Ready;
            slot.ImagePath = imagePath ?? string.Empty;
            slot.ErrorMessage = string.Empty;

            _decodeFailedPages.Remove(pageNumber);
            _bitmapCache.Remove(pageNumber);

            QueueCoalescedCellInvalidation(pageNumber);
        }

        public void NotifyPageFailed(int pageNumber, string errorMessage = null)
        {
            int idx;
            if (!_pageIndexByNumber.TryGetValue(pageNumber, out idx))
            {
                return;
            }

            AiThumbnailPageSlot slot = _slots[idx];
            if (slot.State == AiThumbnailSlotState.Ready)
            {
                return;
            }

            slot.State = AiThumbnailSlotState.Failed;
            slot.ErrorMessage = errorMessage ?? string.Empty;
            QueueCoalescedCellInvalidation(pageNumber);
        }

        public void ScrollToPage(int pageNumber)
        {
            int idx;
            if (!_pageIndexByNumber.TryGetValue(pageNumber, out idx))
            {
                return;
            }

            AiThumbnailGridLayoutMetrics metrics = ComputeCurrentLayout();
            int nextScroll = AiThumbnailGridLayoutHelper.ComputeScrollOffsetToEnsureIndexVisible(metrics, idx, centerInViewport: true);
            if (_scrollOffsetY != nextScroll)
            {
                _scrollOffsetY = nextScroll;
                SyncScrollBar(ComputeCurrentLayout());
                Invalidate();
            }
        }

        public void RefreshTheme()
        {
            BackColor = ThemeManager.Current.AiThumbPickerBackground;
            Invalidate();
        }

        public void RebuildFonts()
        {
            Font oldBadge = _badgeFont;
            Font oldTitle = _titleFont;
            Font oldTag = _currentTagFont;
            Font oldPhPage = _placeholderPageFont;
            Font oldPhMeta = _placeholderMetaFont;

            _badgeFont = FontManager.CreateFont(AiThumbnailGridLayoutHelper.PageBadgeFontSizePt, FontStyle.Bold);
            _titleFont = FontManager.CreateFont(AiThumbnailGridLayoutHelper.TitleLineFontSizePt, UiFontWeight.Medium);
            _currentTagFont = FontManager.CreateFont(AiThumbnailGridLayoutHelper.CurrentTagFontSizePt, FontStyle.Bold);
            _placeholderPageFont = FontManager.CreateFont(AiThumbnailGridLayoutHelper.PlaceholderPageFontSizePt, FontStyle.Bold);
            _placeholderMetaFont = FontManager.CreateFont(AiThumbnailGridLayoutHelper.PlaceholderMetaFontSizePt, FontStyle.Regular);

            DisposeFontIfReplaced(oldBadge, _badgeFont);
            DisposeFontIfReplaced(oldTitle, _titleFont);
            DisposeFontIfReplaced(oldTag, _currentTagFont);
            DisposeFontIfReplaced(oldPhPage, _placeholderPageFont);
            DisposeFontIfReplaced(oldPhMeta, _placeholderMetaFont);

            AiThumbnailGridLayoutMetrics metrics = ComputeCurrentLayout();
            SyncScrollBar(metrics);
            Invalidate();
        }

        internal AiThumbnailGridLayoutMetrics ComputeCurrentLayoutForTest()
        {
            return ComputeCurrentLayout();
        }

        internal void FlushPendingInvalidationsForTest()
        {
            FlushPendingInvalidations();
        }

        internal void DecodeVisibleBufferForTest()
        {
            AiThumbnailGridLayoutMetrics metrics = ComputeCurrentLayout();
            EnsureVisibleBufferDecoded(metrics);
        }

        internal AiThumbnailSlotState GetSlotStateForTest(int pageNumber)
        {
            int idx;
            return _pageIndexByNumber.TryGetValue(pageNumber, out idx)
                ? _slots[idx].State
                : AiThumbnailSlotState.Pending;
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            AiThumbnailGridLayoutMetrics metrics = ComputeCurrentLayout();
            _scrollOffsetY = metrics.ClampedScrollY;
            SyncScrollBar(metrics);
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (e == null || e.Delta == 0)
            {
                return;
            }

            AiThumbnailGridLayoutMetrics metrics = ComputeCurrentLayout();
            if (!metrics.ShowScrollBar)
            {
                return;
            }

            int rowPitch = metrics.CellHeight + metrics.RowGap;
            int step = Math.Max(48, (int)Math.Round(rowPitch * 0.5));
            int delta = (int)Math.Round((-e.Delta / 120.0) * step);
            if (delta == 0)
            {
                delta = e.Delta > 0 ? -step : step;
            }

            ScrollBy(delta);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (e == null)
            {
                return;
            }

            if (_mouseDown)
            {
                int screenY = Control.MousePosition.Y;
                int threshold = DpiHelper.Scale(this, 10);
                if (!_isDragging && Math.Abs(screenY - _dragStartScreenY) > threshold)
                {
                    _isDragging = true;
                    int oldPressed = _pressedIndex;
                    _pressedIndex = -1;
                    InvalidateCellByIndex(oldPressed);
                }

                if (_isDragging)
                {
                    int deltaY = screenY - _lastDragScreenY;
                    _lastDragScreenY = screenY;
                    if (deltaY != 0)
                    {
                        ScrollBy(-deltaY);
                    }
                }

                return;
            }

            int hit = AiThumbnailGridLayoutHelper.HitTestCellIndex(ComputeCurrentLayout(), e.Location);
            Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
            if (_hoverIndex != hit)
            {
                int prevHover = _hoverIndex;
                _hoverIndex = hit;
                InvalidateCellByIndex(prevHover);
                InvalidateCellByIndex(hit);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            int prevHover = _hoverIndex;
            int prevPressed = _pressedIndex;
            _hoverIndex = -1;
            if (!_mouseDown)
            {
                _pressedIndex = -1;
            }

            Cursor = Cursors.Default;
            InvalidateCellByIndex(prevHover);
            InvalidateCellByIndex(prevPressed);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e == null || e.Button != MouseButtons.Left)
            {
                return;
            }

            _mouseDown = true;
            _isDragging = false;
            _dragStartScreenY = Control.MousePosition.Y;
            _lastDragScreenY = _dragStartScreenY;
            _pressedIndex = AiThumbnailGridLayoutHelper.HitTestCellIndex(ComputeCurrentLayout(), e.Location);
            InvalidateCellByIndex(_pressedIndex);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e == null || e.Button != MouseButtons.Left)
            {
                return;
            }

            bool wasDown = _mouseDown;
            bool wasDragging = _isDragging;
            int pressedIdx = _pressedIndex;
            _mouseDown = false;
            _isDragging = false;
            _pressedIndex = -1;
            InvalidateCellByIndex(pressedIdx);

            if (wasDown && !wasDragging && ClientRectangle.Contains(e.Location))
            {
                int releaseIdx = AiThumbnailGridLayoutHelper.HitTestCellIndex(ComputeCurrentLayout(), e.Location);
                if (releaseIdx >= 0 && releaseIdx == pressedIdx && releaseIdx < _slots.Count)
                {
                    EventHandler<int> handler = PageClicked;
                    if (handler != null)
                    {
                        handler(this, _slots[releaseIdx].PageNumber);
                    }
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            AppTheme theme = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(theme.AiThumbPickerBackground);

            if (_slots.Count == 0 || ClientSize.Width <= 0 || ClientSize.Height <= 0)
            {
                return;
            }

            AiThumbnailGridLayoutMetrics metrics = ComputeCurrentLayout();
            if (metrics.VisibleStartRow < 0)
            {
                return;
            }

            // 先解码可视区 ± 缓冲行位图（缓冲区先入，保证当前可视区留在 MRU 前端）
            EnsureVisibleBufferDecoded(metrics);

            float scale = DpiHelper.GetScale(this);
            float uiScale = FontManager.UiScaleFactor;
            Rectangle clip = e.ClipRectangle;

            for (int row = metrics.VisibleStartRow; row <= metrics.VisibleEndRow; row++)
            {
                int startIdx = row * metrics.ColumnCount;
                int endIdx = Math.Min(_slots.Count, startIdx + metrics.ColumnCount);
                for (int idx = startIdx; idx < endIdx; idx++)
                {
                    Rectangle cellRect = AiThumbnailGridLayoutHelper.ComputeCellClientBounds(metrics, idx);
                    if (cellRect.IsEmpty)
                    {
                        continue;
                    }

                    if (!clip.IsEmpty && !cellRect.IntersectsWith(clip))
                    {
                        continue;
                    }

                    DrawCell(g, _slots[idx], idx, cellRect, metrics, theme, scale, uiScale);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _coalesceTimer.Stop();
                _coalesceTimer.Tick -= OnCoalesceTimerTick;
                _coalesceTimer.Dispose();

                _scrollSettleTimer.Stop();
                _scrollSettleTimer.Tick -= OnScrollSettleTimerTick;
                _scrollSettleTimer.Dispose();

                _scrollBar.ValueChanged -= OnScrollBarValueChanged;
                _scrollBar.Dispose();

                _bitmapCache.Dispose();

                DisposeFontQuietly(_badgeFont);
                DisposeFontQuietly(_titleFont);
                DisposeFontQuietly(_currentTagFont);
                DisposeFontQuietly(_placeholderPageFont);
                DisposeFontQuietly(_placeholderMetaFont);
            }

            base.Dispose(disposing);
        }

        private void DrawCell(
            Graphics g,
            AiThumbnailPageSlot slot,
            int index,
            Rectangle cellRect,
            AiThumbnailGridLayoutMetrics metrics,
            AppTheme theme,
            float scale,
            float uiScale)
        {
            bool isCurrent = _currentPageNumber > 0 && slot.PageNumber == _currentPageNumber;
            bool isHovered = index == _hoverIndex;
            bool isPressed = index == _pressedIndex;

            int cardRadius = DpiHelper.Scale(scale, 12);
            var cardRect = new Rectangle(
                cellRect.X + 1,
                cellRect.Y + 1,
                Math.Max(8, cellRect.Width - 2),
                Math.Max(8, cellRect.Height - 2));

            Color cardFill = isCurrent
                ? theme.AiThumbCurrentBackground
                : (isPressed
                    ? theme.AiCardPressedBackground
                    : (isHovered ? theme.AiThumbCellHoverBackground : theme.AiThumbCellBackground));
            Color cardBorder = isCurrent
                ? theme.AiThumbCurrentBorder
                : ((isHovered || isPressed) ? theme.AiThumbCurrentBorder : theme.AiThumbCellBorder);
            float borderW = isCurrent
                ? Math.Max(2.5f, 3.0f * scale)
                : ((isHovered || isPressed) ? Math.Max(1.6f, 1.8f * scale) : Math.Max(1.2f, 1.5f * scale));

            using (GraphicsPath cardPath = ColorHelper.CreateRoundedRectPath(cardRect, cardRadius))
            using (var fillBrush = new SolidBrush(cardFill))
            using (var borderPen = new Pen(cardBorder, borderW))
            {
                g.FillPath(fillBrush, cardPath);
                g.DrawPath(borderPen, cardPath);
            }

            var imgRect = new Rectangle(
                cellRect.X + metrics.CellPadding,
                cellRect.Y + metrics.CellPadding,
                Math.Max(16, cellRect.Width - metrics.CellPadding * 2),
                metrics.ImageHeight);

            Bitmap cellBmp = slot.State == AiThumbnailSlotState.Ready
                ? ResolveOrDecodeBitmapForSlot(slot)
                : null;

            int imgRadius = DpiHelper.Scale(scale, 6);
            if (cellBmp != null)
            {
                DrawThumbnailBitmap(g, cellBmp, imgRect, imgRadius, theme, scale);
            }
            else
            {
                DrawPlaceholderImageArea(g, slot, imgRect, imgRadius, theme, scale);
            }

            int infoY = imgRect.Bottom + metrics.CaptionMarginTop;
            var infoRect = new Rectangle(
                imgRect.X,
                infoY,
                imgRect.Width,
                Math.Max(16, cellRect.Bottom - metrics.CellPadding - infoY));

            DrawCellCaptionRow(g, slot, isCurrent, infoRect, theme, scale, uiScale);
        }

        private void DrawThumbnailBitmap(
            Graphics g,
            Bitmap bitmap,
            Rectangle imgRect,
            int imgRadius,
            AppTheme theme,
            float scale)
        {
            using (GraphicsPath imgPath = ColorHelper.CreateRoundedRectPath(imgRect, imgRadius))
            using (var bgBrush = new SolidBrush(theme.AiThumbImageBackground))
            {
                g.FillPath(bgBrush, imgPath);

                Region prevClip = g.Clip;
                InterpolationMode prevInterp = g.InterpolationMode;
                try
                {
                    g.SetClip(imgPath, CombineMode.Intersect);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    Rectangle drawRect = AiThumbnailGridLayoutHelper.ComputeAspectFitRect(bitmap.Size, imgRect);
                    g.DrawImage(bitmap, drawRect);
                }
                finally
                {
                    g.InterpolationMode = prevInterp;
                    g.Clip = prevClip;
                }

                using (var borderPen = new Pen(theme.AiThumbPreviewBorder, Math.Max(1.0f, scale)))
                {
                    g.DrawPath(borderPen, imgPath);
                }
            }
        }

        private void DrawPlaceholderImageArea(
            Graphics g,
            AiThumbnailPageSlot slot,
            Rectangle imgRect,
            int imgRadius,
            AppTheme theme,
            float scale)
        {
            using (GraphicsPath phPath = ColorHelper.CreateRoundedRectPath(imgRect, imgRadius))
            using (var phBrush = new SolidBrush(theme.AiThumbPlaceholderBackground))
            using (var phPen = new Pen(theme.AiThumbPlaceholderBorder, Math.Max(1.2f, 1.3f * scale)))
            {
                phPen.DashStyle = DashStyle.Dash;
                g.FillPath(phBrush, phPath);
                g.DrawPath(phPen, phPath);
            }

            TextFormatFlags measureFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            string pageText = string.Format(CultureInfo.InvariantCulture, "第 {0} 页", slot.PageNumber);
            string titleText = !string.IsNullOrWhiteSpace(slot.FirstLine) ? slot.FirstLine : "（无文字）";
            string statusText = slot.State == AiThumbnailSlotState.Failed ? "暂无法生成预览" : "预览生成中";

            int innerW = Math.Max(20, imgRect.Width - DpiHelper.Scale(scale, 16));
            int hPage = TextRenderer.MeasureText(g, pageText, _placeholderPageFont, new Size(innerW, imgRect.Height), measureFlags).Height;
            int hTitle = TextRenderer.MeasureText(g, titleText, _placeholderMetaFont, new Size(innerW, imgRect.Height), measureFlags).Height;
            int hStatus = TextRenderer.MeasureText(g, statusText, _placeholderMetaFont, new Size(innerW, imgRect.Height), measureFlags).Height;
            int gap = DpiHelper.Scale(scale, 4);
            int totalH = hPage + gap + hTitle + gap + hStatus;
            int startY = imgRect.Y + Math.Max(4, (imgRect.Height - totalH) / 2);
            int textX = imgRect.X + DpiHelper.Scale(scale, 8);

            var r1 = new Rectangle(textX, startY, innerW, hPage);
            TextRenderer.DrawText(
                g,
                pageText,
                _placeholderPageFont,
                r1,
                theme.AiThumbPlaceholderTitleText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            var r2 = new Rectangle(textX, r1.Bottom + gap, innerW, hTitle);
            TextRenderer.DrawText(
                g,
                titleText,
                _placeholderMetaFont,
                r2,
                theme.AiThumbPlaceholderSubText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            var r3 = new Rectangle(textX, r2.Bottom + gap, innerW, hStatus);
            TextRenderer.DrawText(
                g,
                statusText,
                _placeholderMetaFont,
                r3,
                theme.AiThumbPlaceholderSubText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        private void DrawCellCaptionRow(
            Graphics g,
            AiThumbnailPageSlot slot,
            bool isCurrent,
            Rectangle infoRect,
            AppTheme theme,
            float scale,
            float uiScale)
        {
            TextFormatFlags measureFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            string badgeText = string.Format(CultureInfo.InvariantCulture, "第 {0} 页", slot.PageNumber);
            Size badgeSize = TextRenderer.MeasureText(g, badgeText, _badgeFont, new Size(infoRect.Width, infoRect.Height), measureFlags);
            int badgePadX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 9);
            int badgePadY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 3);
            int badgeW = Math.Min(infoRect.Width, badgeSize.Width + badgePadX * 2);
            int badgeH = Math.Min(infoRect.Height, badgeSize.Height + badgePadY * 2);
            int badgeY = infoRect.Y + Math.Max(0, (infoRect.Height - badgeH) / 2);
            var badgeRect = new Rectangle(infoRect.X, badgeY, badgeW, badgeH);

            Color badgeBg = isCurrent ? theme.AiThumbCurrentBadgeBackground : theme.AiThumbPageBadgeBackground;
            Color badgeFg = isCurrent ? theme.AiThumbCurrentBadgeText : theme.AiThumbPageBadgeText;
            int badgeRadius = DpiHelper.Scale(scale, 6);
            using (GraphicsPath badgePath = ColorHelper.CreateRoundedRectPath(badgeRect, badgeRadius))
            using (var badgeBrush = new SolidBrush(badgeBg))
            {
                g.FillPath(badgeBrush, badgePath);
            }

            TextRenderer.DrawText(
                g,
                badgeText,
                _badgeFont,
                badgeRect,
                badgeFg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            int gap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 8);
            int titleRight = infoRect.Right;

            if (isCurrent)
            {
                const string curText = "当前页";
                Size curSize = TextRenderer.MeasureText(g, curText, _currentTagFont, new Size(infoRect.Width, infoRect.Height), measureFlags);
                int curPadX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 10);
                int curPadY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 3);
                int curW = curSize.Width + curPadX * 2;
                int curH = Math.Min(infoRect.Height, curSize.Height + curPadY * 2);
                if (badgeRect.Right + gap + curW < infoRect.Right)
                {
                    int curX = infoRect.Right - curW;
                    int curY = infoRect.Y + Math.Max(0, (infoRect.Height - curH) / 2);
                    var curRect = new Rectangle(curX, curY, curW, curH);
                    using (GraphicsPath curPath = ColorHelper.CreateRoundedRectPath(curRect, Math.Max(4, curRect.Height / 2)))
                    using (var curBrush = new SolidBrush(theme.AiThumbCurrentTagBackground))
                    {
                        g.FillPath(curBrush, curPath);
                    }

                    TextRenderer.DrawText(
                        g,
                        curText,
                        _currentTagFont,
                        curRect,
                        theme.AiThumbCurrentTagText,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                    titleRight = curRect.Left - gap;
                }
            }

            int titleX = badgeRect.Right + gap;
            int titleW = titleRight - titleX;
            if (titleW > 12)
            {
                string titleText = !string.IsNullOrWhiteSpace(slot.FirstLine) ? slot.FirstLine : "（无文字）";
                Color titleColor = !string.IsNullOrWhiteSpace(slot.FirstLine) ? theme.PrimaryText : theme.MutedText;
                var titleRect = new Rectangle(titleX, infoRect.Y, titleW, infoRect.Height);
                TextRenderer.DrawText(
                    g,
                    titleText,
                    _titleFont,
                    titleRect,
                    titleColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
        }

        private void EnsureVisibleBufferDecoded(AiThumbnailGridLayoutMetrics metrics)
        {
            if (_slots.Count == 0 || metrics.BufferedStartRow < 0 || metrics.VisibleStartRow < 0)
            {
                return;
            }

            // 1. 先解码纯缓冲行（上下各 bufferRows 行），保证随后触摸到的可视行留在 LRU 最前端
            for (int r = metrics.BufferedStartRow; r < metrics.VisibleStartRow; r++)
            {
                DecodeRowBitmaps(r, metrics.ColumnCount);
            }

            for (int r = metrics.VisibleEndRow + 1; r <= metrics.BufferedEndRow; r++)
            {
                DecodeRowBitmaps(r, metrics.ColumnCount);
            }

            // 2. 再解码/刷新可视区行
            for (int r = metrics.VisibleStartRow; r <= metrics.VisibleEndRow; r++)
            {
                DecodeRowBitmaps(r, metrics.ColumnCount);
            }
        }

        private void DecodeRowBitmaps(int row, int columnCount)
        {
            if (row < 0)
            {
                return;
            }

            int startIdx = row * columnCount;
            int endIdx = Math.Min(_slots.Count, startIdx + columnCount);
            for (int idx = startIdx; idx < endIdx; idx++)
            {
                AiThumbnailPageSlot slot = _slots[idx];
                if (slot != null && slot.State == AiThumbnailSlotState.Ready)
                {
                    ResolveOrDecodeBitmapForSlot(slot);
                }
            }
        }

        private Bitmap ResolveOrDecodeBitmapForSlot(AiThumbnailPageSlot slot)
        {
            if (slot == null || slot.State != AiThumbnailSlotState.Ready)
            {
                return null;
            }

            Bitmap cached;
            if (_bitmapCache.TryGet(slot.PageNumber, out cached))
            {
                return cached;
            }

            if (_decodeFailedPages.Contains(slot.PageNumber))
            {
                return null;
            }

            Bitmap decoded = null;
            if (_cacheManager != null && AiThumbnailCacheManager.IsValidFingerprint(_fingerprint))
            {
                decoded = _cacheManager.LoadPageBitmapUnlocked(_fingerprint, slot.PageNumber, touchDeck: false);
            }

            if (decoded == null && !string.IsNullOrEmpty(slot.ImagePath))
            {
                decoded = AiThumbnailCacheManager.LoadBitmapUnlocked(slot.ImagePath);
            }

            if (decoded == null)
            {
                _decodeFailedPages.Add(slot.PageNumber);
                return null;
            }

            _bitmapCache.Put(slot.PageNumber, decoded);
            return decoded;
        }

        private AiThumbnailGridLayoutMetrics ComputeCurrentLayout()
        {
            float scale = DpiHelper.GetScale(this);
            float uiScale = FontManager.UiScaleFactor;
            int measuredInfoH = MeasureInfoRowHeight(scale, uiScale);
            int sbWidth = _scrollBar != null && !_scrollBar.IsDisposed ? _scrollBar.Width : SystemInformation.VerticalScrollBarWidth;
            if (sbWidth <= 0)
            {
                sbWidth = SystemInformation.VerticalScrollBarWidth;
            }

            return AiThumbnailGridLayoutHelper.ComputeLayoutWithScrollBar(
                _slots.Count,
                ClientSize.Width,
                ClientSize.Height,
                sbWidth,
                _scrollOffsetY,
                scale,
                uiScale,
                measuredInfoH,
                AiThumbnailGridLayoutHelper.DefaultBufferRows);
        }

        private int MeasureInfoRowHeight(float scale, float uiScale)
        {
            TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            int textH = TextRenderer.MeasureText("第 88 页", _badgeFont, new Size(int.MaxValue, int.MaxValue), flags).Height;
            int padY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 8);
            int minH = AiPanelLayoutHelper.ScalePx(scale, uiScale, AiThumbnailGridLayoutHelper.MinInfoRowHeightLogical);
            return Math.Max(minH, textH + padY);
        }

        private void QueueCoalescedCellInvalidation(int pageNumber)
        {
            if (IsDisposed)
            {
                return;
            }

            _pendingInvalidatedPages.Add(pageNumber);
            if (!_coalesceTimer.Enabled)
            {
                _coalesceTimer.Start();
            }
        }

        private void OnCoalesceTimerTick(object sender, EventArgs e)
        {
            FlushPendingInvalidations();
        }

        private void FlushPendingInvalidations()
        {
            _coalesceTimer.Stop();
            if (IsDisposed || _pendingInvalidatedPages.Count == 0)
            {
                _pendingInvalidatedPages.Clear();
                return;
            }

            var batch = new List<int>(_pendingInvalidatedPages);
            _pendingInvalidatedPages.Clear();
            _lastInvalidatedRectsForTest.Clear();
            _coalescedFlushCountForTest++;

            AiThumbnailGridLayoutMetrics metrics = ComputeCurrentLayout();
            for (int i = 0; i < batch.Count; i++)
            {
                int idx;
                if (!_pageIndexByNumber.TryGetValue(batch[i], out idx))
                {
                    continue;
                }

                Rectangle cellRect = AiThumbnailGridLayoutHelper.ComputeCellClientBounds(metrics, idx);
                if (cellRect.IsEmpty)
                {
                    continue;
                }

                cellRect.Inflate(2, 2);
                Rectangle clipped = Rectangle.Intersect(cellRect, ClientRectangle);
                if (!clipped.IsEmpty)
                {
                    _lastInvalidatedRectsForTest.Add(clipped);
                    if (IsHandleCreated)
                    {
                        Invalidate(clipped, false);
                    }
                }
            }
        }

        private void InvalidateCellForPage(int pageNumber)
        {
            int idx;
            if (pageNumber > 0 && _pageIndexByNumber.TryGetValue(pageNumber, out idx))
            {
                InvalidateCellByIndex(idx);
            }
        }

        private void InvalidateCellByIndex(int index)
        {
            if (index < 0 || index >= _slots.Count || !IsHandleCreated)
            {
                return;
            }

            Rectangle rect = AiThumbnailGridLayoutHelper.ComputeCellClientBounds(ComputeCurrentLayout(), index);
            if (!rect.IsEmpty)
            {
                rect.Inflate(2, 2);
                Invalidate(rect, false);
            }
        }

        private void ScrollBy(int deltaY)
        {
            if (deltaY == 0)
            {
                return;
            }

            AiThumbnailGridLayoutMetrics metrics = ComputeCurrentLayout();
            if (!metrics.ShowScrollBar)
            {
                return;
            }

            int nextOffset = Math.Max(0, Math.Min(metrics.MaxScrollY, _scrollOffsetY + deltaY));
            if (nextOffset != _scrollOffsetY)
            {
                _scrollOffsetY = nextOffset;
                AiThumbnailGridLayoutMetrics updated = ComputeCurrentLayout();
                SyncScrollBar(updated);
                Invalidate();
                ScheduleScrollSettleNotification();
            }
        }

        private void SyncScrollBar(AiThumbnailGridLayoutMetrics metrics)
        {
            int rowPitch = Math.Max(1, metrics.CellHeight + metrics.RowGap);
            VirtualScrollBarMetrics sb = VirtualListLayoutHelper.ComputeScrollBarMetrics(
                metrics.TotalGridHeight,
                metrics.ViewportHeight,
                metrics.ClampedScrollY,
                rowPitch / 2);

            if (_scrollBar.Visible != sb.ShowScrollBar)
            {
                _scrollBar.Visible = sb.ShowScrollBar;
            }

            _syncingScrollBar = true;
            try
            {
                _scrollBar.Minimum = sb.Minimum;
                _scrollBar.Maximum = sb.Maximum;
                _scrollBar.LargeChange = sb.LargeChange;
                _scrollBar.SmallChange = sb.SmallChange;
                int safeVal = Math.Max(sb.Minimum, Math.Min(sb.Maximum, sb.ClampedOffsetY));
                if (_scrollBar.Value != safeVal)
                {
                    _scrollBar.Value = safeVal;
                }
            }
            finally
            {
                _syncingScrollBar = false;
            }
        }

        private void OnScrollBarValueChanged(object sender, EventArgs e)
        {
            if (_syncingScrollBar)
            {
                return;
            }

            if (_scrollOffsetY != _scrollBar.Value)
            {
                _scrollOffsetY = _scrollBar.Value;
                Invalidate();
                ScheduleScrollSettleNotification();
            }
        }

        private void ScheduleScrollSettleNotification()
        {
            if (IsDisposed)
            {
                return;
            }

            _scrollSettleTimer.Stop();
            _scrollSettleTimer.Start();
        }

        private void OnScrollSettleTimerTick(object sender, EventArgs e)
        {
            _scrollSettleTimer.Stop();
            if (IsDisposed || _slots.Count == 0)
            {
                return;
            }

            AiThumbnailGridLayoutMetrics metrics = ComputeCurrentLayout();
            int centerPage = AiThumbnailGridLayoutHelper.ResolveCenterVisiblePageNumber(metrics, _slots);
            EventHandler<int> handler = ViewportCenterPageChanged;
            if (handler != null)
            {
                handler(this, centerPage);
            }
        }

        private static void DisposeFontIfReplaced(Font oldFont, Font newFont)
        {
            if (oldFont != null && !ReferenceEquals(oldFont, newFont))
            {
                DisposeFontQuietly(oldFont);
            }
        }

        private static void DisposeFontQuietly(Font font)
        {
            if (font != null)
            {
                try
                {
                    font.Dispose();
                }
                catch
                {
                }
            }
        }
    }
}
