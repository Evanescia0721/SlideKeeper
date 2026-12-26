// 虚拟化课件列表容器：仅实例化可视区 ± 缓冲的 SlideRow 控件池并复用绑定，支持上万条课件无上限流畅滚动、触屏拖拽与滚轮定位
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    internal sealed class VirtualSlideListPanel : Panel
    {
        private const int OuterPaddingXLogical = 36;
        private const int EmptyStateHeightLogical = 180;

        private readonly Panel _viewportPanel;
        private readonly VScrollBar _vScrollBar;
        private readonly EmptyStateCardPanel _emptyStateCard;
        private readonly HintBarPanel _hintBar;

        private readonly Dictionary<int, SlideRow> _activeRows = new Dictionary<int, SlideRow>();
        private readonly Stack<SlideRow> _recycledRows = new Stack<SlideRow>();
        private readonly List<int> _keysToRecycleBuffer = new List<int>();

        private Font _emptyFont;
        private List<SlideItem> _items = new List<SlideItem>();
        private readonly HashSet<string> _selectedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private DateTime _renderNow = DateTime.Now;
        private int _scrollOffsetY;
        private int _cachedRowHeight;
        private bool _multiSelectMode;
        private string _activeSinglePath = string.Empty;
        private bool _pendingForceRebind;
        private bool _syncingScrollBar;
        private bool _layoutInProgress;

        public event EventHandler<SlideItem> SlideClicked;
        public event EventHandler<SlideItem> EditClicked;
        public event EventHandler<SlideItem> ReclassifyClicked;
        #if !SLIDEKEEPER_NOAI
        public event EventHandler<SlideItem> AiAnswerClicked;
        #endif
        public event EventHandler<SlideItem> SelectionToggled;

        public VirtualSlideListPanel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            Dock = DockStyle.Fill;
            BackColor = ColorHelper.PageBackground;
            ContextMenuStrip = null;

            _emptyFont = FontManager.CreateFont(22F, FontStyle.Bold);

            _emptyStateCard = new EmptyStateCardPanel(_emptyFont)
            {
                Visible = false
            };
            _emptyStateCard.MouseWheel += OnForwardedMouseWheel;

            _hintBar = new HintBarPanel();
            _hintBar.MouseWheel += OnForwardedMouseWheel;

            _viewportPanel = new DoubleBufferedViewportPanel
            {
                Dock = DockStyle.Fill,
                BackColor = ColorHelper.PageBackground,
                ContextMenuStrip = null
            };
            _viewportPanel.Resize += OnViewportResize;
            _viewportPanel.MouseWheel += OnForwardedMouseWheel;
            _viewportPanel.Controls.Add(_emptyStateCard);
            _viewportPanel.Controls.Add(_hintBar);

            _vScrollBar = new VScrollBar
            {
                Dock = DockStyle.Right,
                Visible = false,
                TabStop = false
            };
            _vScrollBar.ValueChanged += OnScrollBarValueChanged;

            Controls.Add(_viewportPanel);
            Controls.Add(_vScrollBar);
        }

        public int ScrollOffsetY
        {
            get { return _scrollOffsetY; }
            set
            {
                int target = Math.Max(0, value);
                if (_scrollOffsetY != target)
                {
                    _scrollOffsetY = target;
                    RenderViewport(false);
                }
            }
        }

        internal int ActiveRowCount
        {
            get { return _activeRows.Count; }
        }

        internal int PooledRowCount
        {
            get { return _activeRows.Count + _recycledRows.Count; }
        }

        public void SetItems(IList<SlideItem> items, DateTime now, bool preserveScroll, string emptyMessage)
        {
            _items = items != null ? new List<SlideItem>(items) : new List<SlideItem>();
            _renderNow = now;
            _emptyStateCard.Message = emptyMessage ?? string.Empty;

            if (!preserveScroll)
            {
                _scrollOffsetY = 0;
            }

            RenderViewport(true);
        }

        public void SetSelectionState(bool multiSelectMode, ICollection<string> selectedPaths)
        {
            _multiSelectMode = multiSelectMode;
            _selectedPaths.Clear();
            if (multiSelectMode && selectedPaths != null)
            {
                foreach (string path in selectedPaths)
                {
                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        _selectedPaths.Add(path.Trim());
                    }
                }
            }

            foreach (SlideRow row in _activeRows.Values)
            {
                row.SetMultiSelectState(_multiSelectMode, IsItemSelected(row.Item));
                row.SetActiveSingleRow(IsItemActiveSingle(row.Item));
            }
        }

        public void SetActiveSinglePath(string fullPath)
        {
            string normalized = string.IsNullOrWhiteSpace(fullPath) ? string.Empty : fullPath.Trim();
            if (!string.Equals(_activeSinglePath, normalized, StringComparison.OrdinalIgnoreCase))
            {
                _activeSinglePath = normalized;
                foreach (SlideRow row in _activeRows.Values)
                {
                    row.SetActiveSingleRow(IsItemActiveSingle(row.Item));
                }
            }
        }

        public void RefreshTheme()
        {
            BackColor = ColorHelper.PageBackground;
            _viewportPanel.BackColor = ColorHelper.PageBackground;
            _emptyStateCard.BackColor = ColorHelper.PageBackground;
            _hintBar.BackColor = ColorHelper.PageBackground;
            _hintBar.Invalidate();

            foreach (SlideRow row in _activeRows.Values)
            {
                row.RefreshTheme();
            }

            foreach (SlideRow row in _recycledRows)
            {
                row.RefreshTheme();
            }

            _cachedRowHeight = 0;
            RenderViewport(false);
        }

        public void RebuildFonts()
        {
            Font oldEmpty = _emptyFont;
            Font nextEmpty = FontManager.CreateFont(22F, FontStyle.Bold);
            _emptyFont = nextEmpty;
            _emptyStateCard.UpdateFont(nextEmpty);
            if (oldEmpty != null && !ReferenceEquals(oldEmpty, nextEmpty))
            {
                oldEmpty.Dispose();
            }

            _hintBar.RebuildFonts();

            foreach (SlideRow row in _activeRows.Values)
            {
                row.RebuildFonts();
            }

            foreach (SlideRow row in _recycledRows)
            {
                row.RebuildFonts();
            }

            _cachedRowHeight = 0;
            RenderViewport(false);
        }

        public void ApplyLayoutMetrics()
        {
            _cachedRowHeight = 0;
            RenderViewport(false);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _vScrollBar.ValueChanged -= OnScrollBarValueChanged;
                _viewportPanel.Resize -= OnViewportResize;
                _viewportPanel.MouseWheel -= OnForwardedMouseWheel;
                _emptyStateCard.MouseWheel -= OnForwardedMouseWheel;
                _hintBar.MouseWheel -= OnForwardedMouseWheel;

                DisposeAllPooledRows();

                _emptyStateCard.Dispose();
                _hintBar.Dispose();
                _vScrollBar.Dispose();
                _viewportPanel.Dispose();
                _emptyFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private bool _suspended;

        internal void SetRenderingSuspended(bool suspended)
        {
            if (_suspended == suspended || IsDisposed || Disposing) return;
            _suspended = suspended;
            if (suspended)
            {
                DisposeAllPooledRows();
                _pendingForceRebind = true;
            }
            else RenderViewport(true);
        }

        private void RenderViewport(bool forceRebind)
        {
            if (_suspended) return;
            bool effectiveForceRebind = forceRebind || _pendingForceRebind;
            if (_layoutInProgress || IsDisposed || _viewportPanel.IsDisposed)
            {
                if (effectiveForceRebind)
                {
                    _pendingForceRebind = true;
                }

                return;
            }

            if (_viewportPanel.Width <= 0 && Width <= 0)
            {
                if (effectiveForceRebind)
                {
                    _pendingForceRebind = true;
                }

                return;
            }

            _pendingForceRebind = false;
            _layoutInProgress = true;
            _viewportPanel.SuspendLayout();
            try
            {
                float scale = DpiHelper.GetScale(this);
                int padX = DpiHelper.Scale(scale, FontManager.ScaleLogical(OuterPaddingXLogical));
                int topPad = DpiHelper.Scale(scale, 20);
                int bottomPad = DpiHelper.Scale(scale, 28);
                int afterListGap = DpiHelper.Scale(scale, 20);

                _hintBar.UpdateMetrics();
                int hintH = _hintBar.Height;
                int rowHeight = GetOrMeasureRowHeight();

                long listHeightLong = _items.Count == 0
                    ? DpiHelper.Scale(scale, FontManager.ScaleLogical(EmptyStateHeightLogical))
                    : (long)_items.Count * rowHeight;
                long totalContentHLong = (long)topPad + listHeightLong + afterListGap + hintH + bottomPad;
                int totalContentH = totalContentHLong > int.MaxValue ? int.MaxValue : (int)totalContentHLong;

                int viewportH = Math.Max(1, _viewportPanel.ClientSize.Height);
                VirtualScrollBarMetrics sb = VirtualListLayoutHelper.ComputeScrollBarMetrics(
                    totalContentH,
                    viewportH,
                    _scrollOffsetY,
                    rowHeight / 2);

                if (_vScrollBar.Visible != sb.ShowScrollBar)
                {
                    _vScrollBar.Visible = sb.ShowScrollBar;
                }

                viewportH = Math.Max(1, _viewportPanel.ClientSize.Height);
                sb = VirtualListLayoutHelper.ComputeScrollBarMetrics(
                    totalContentH,
                    viewportH,
                    _scrollOffsetY,
                    rowHeight / 2);

                _scrollOffsetY = sb.ClampedOffsetY;
                SyncScrollBar(sb);

                int viewportW = Math.Max(320, _viewportPanel.ClientSize.Width);
                int colW = Math.Max(320, viewportW - padX * 2);

                if (_items.Count == 0)
                {
                    RecycleAllActiveRows();
                    _emptyStateCard.SetBounds(padX, topPad - _scrollOffsetY, colW, (int)listHeightLong);
                    if (!_emptyStateCard.Visible)
                    {
                        _emptyStateCard.Visible = true;
                    }
                }
                else
                {
                    if (_emptyStateCard.Visible)
                    {
                        _emptyStateCard.Visible = false;
                    }

                    VisibleRowRange range = VirtualListLayoutHelper.ComputeVisibleRange(
                        _items.Count,
                        rowHeight,
                        topPad,
                        _scrollOffsetY,
                        viewportH,
                        VirtualListLayoutHelper.DefaultBufferRows);

                    RecycleRowsOutsideRange(range.StartIndex, range.EndIndex);

                    for (int i = range.StartIndex; i < range.EndIndex; i++)
                    {
                        SlideItem item = _items[i];
                        SlideRow row;
                        bool isNewBind = false;
                        if (!_activeRows.TryGetValue(i, out row))
                        {
                            row = AcquireRow(item);
                            _activeRows[i] = row;
                            isNewBind = true;
                        }
                        else if (effectiveForceRebind)
                        {
                            row.BindItem(item, _renderNow, _multiSelectMode, IsItemSelected(item), IsItemActiveSingle(item));
                            isNewBind = true;
                        }
                        else
                        {
                            row.SetMultiSelectState(_multiSelectMode, IsItemSelected(item));
                            row.SetActiveSingleRow(IsItemActiveSingle(item));
                        }

                        if (row.Width != colW)
                        {
                            row.Width = colW;
                        }

                        if (isNewBind || row.Height != rowHeight)
                        {
                            row.ApplyLayoutMetrics();
                        }

                        long rowYLong = (long)topPad + (long)i * rowHeight - _scrollOffsetY;
                        int rowY = (int)Math.Max(int.MinValue / 2, Math.Min(int.MaxValue / 2, rowYLong));
                        if (row.Left != padX || row.Top != rowY)
                        {
                            row.Location = new Point(padX, rowY);
                        }

                        if (!row.Visible)
                        {
                            row.Visible = true;
                        }
                    }
                }

                long hintViewportYLong = (long)topPad + listHeightLong + afterListGap - _scrollOffsetY;
                bool showHint = hintViewportYLong <= viewportH + hintH && hintViewportYLong + hintH >= -hintH;
                if (showHint)
                {
                    if (_hintBar.Width != colW)
                    {
                        _hintBar.Width = colW;
                        _hintBar.UpdateMetrics();
                    }

                    int hintY = (int)hintViewportYLong;
                    if (_hintBar.Left != padX || _hintBar.Top != hintY)
                    {
                        _hintBar.Location = new Point(padX, hintY);
                    }

                    if (!_hintBar.Visible)
                    {
                        _hintBar.Visible = true;
                    }
                }
                else if (_hintBar.Visible)
                {
                    _hintBar.Visible = false;
                }
            }
            finally
            {
                _viewportPanel.ResumeLayout(false);
                _layoutInProgress = false;
            }
        }

        private int GetOrMeasureRowHeight()
        {
            if (_cachedRowHeight > 0)
            {
                return _cachedRowHeight;
            }

            SlideRow sample = null;
            foreach (SlideRow active in _activeRows.Values)
            {
                sample = active;
                break;
            }

            if (sample == null && _recycledRows.Count > 0)
            {
                sample = _recycledRows.Peek();
            }

            if (sample == null)
            {
                sample = CreatePooledRow(new SlideItem { FileName = "sample.pptx", Subject = "数学" });
                sample.Visible = false;
                _recycledRows.Push(sample);
            }

            sample.ApplyLayoutMetrics();
            _cachedRowHeight = Math.Max(1, sample.Height);
            return _cachedRowHeight;
        }

        private SlideRow AcquireRow(SlideItem item)
        {
            if (_recycledRows.Count > 0)
            {
                SlideRow recycled = _recycledRows.Pop();
                recycled.BindItem(item, _renderNow, _multiSelectMode, IsItemSelected(item), IsItemActiveSingle(item));
                return recycled;
            }

            SlideRow created = CreatePooledRow(item);
            created.SetMultiSelectState(_multiSelectMode, IsItemSelected(item));
            created.SetActiveSingleRow(IsItemActiveSingle(item));
            return created;
        }

        private SlideRow CreatePooledRow(SlideItem item)
        {
            var row = new SlideRow(item, _renderNow)
            {
                Visible = false
            };
            row.SlideClicked += OnRowSlideClicked;
            row.EditClicked += OnRowEditClicked;
            row.ReclassifyClicked += OnRowReclassifyClicked;
            #if !SLIDEKEEPER_NOAI
            row.AiAnswerClicked += OnRowAiAnswerClicked;
            #endif
            row.SelectionToggled += OnRowSelectionToggled;
            row.DragScrolled += OnRowDragScrolled;
            row.MouseWheel += OnForwardedMouseWheel;
            _viewportPanel.Controls.Add(row);
            return row;
        }

        private bool IsItemSelected(SlideItem item)
        {
            return _multiSelectMode
                && item != null
                && !string.IsNullOrWhiteSpace(item.FullPath)
                && _selectedPaths.Contains(item.FullPath.Trim());
        }

        private bool IsItemActiveSingle(SlideItem item)
        {
            return !_multiSelectMode
                && !string.IsNullOrEmpty(_activeSinglePath)
                && item != null
                && !string.IsNullOrWhiteSpace(item.FullPath)
                && string.Equals(item.FullPath.Trim(), _activeSinglePath, StringComparison.OrdinalIgnoreCase);
        }

        private void RecycleRowsOutsideRange(int startIndex, int endIndex)
        {
            _keysToRecycleBuffer.Clear();
            foreach (int key in _activeRows.Keys)
            {
                if (key < startIndex || key >= endIndex)
                {
                    _keysToRecycleBuffer.Add(key);
                }
            }

            for (int i = 0; i < _keysToRecycleBuffer.Count; i++)
            {
                int key = _keysToRecycleBuffer[i];
                SlideRow row = _activeRows[key];
                _activeRows.Remove(key);
                if (row.Visible)
                {
                    row.Visible = false;
                }

                _recycledRows.Push(row);
            }
        }

        private void RecycleAllActiveRows()
        {
            if (_activeRows.Count == 0)
            {
                return;
            }

            _keysToRecycleBuffer.Clear();
            foreach (int key in _activeRows.Keys)
            {
                _keysToRecycleBuffer.Add(key);
            }

            for (int i = 0; i < _keysToRecycleBuffer.Count; i++)
            {
                int key = _keysToRecycleBuffer[i];
                SlideRow row = _activeRows[key];
                _activeRows.Remove(key);
                if (row.Visible)
                {
                    row.Visible = false;
                }

                _recycledRows.Push(row);
            }
        }

        private void DisposeAllPooledRows()
        {
            foreach (SlideRow row in _activeRows.Values)
            {
                DetachAndDisposeRow(row);
            }

            _activeRows.Clear();

            while (_recycledRows.Count > 0)
            {
                DetachAndDisposeRow(_recycledRows.Pop());
            }
        }

        private void DetachAndDisposeRow(SlideRow row)
        {
            if (row == null)
            {
                return;
            }

            row.SlideClicked -= OnRowSlideClicked;
            row.EditClicked -= OnRowEditClicked;
            row.ReclassifyClicked -= OnRowReclassifyClicked;
            #if !SLIDEKEEPER_NOAI
            row.AiAnswerClicked -= OnRowAiAnswerClicked;
            #endif
            row.SelectionToggled -= OnRowSelectionToggled;
            row.DragScrolled -= OnRowDragScrolled;
            row.MouseWheel -= OnForwardedMouseWheel;
            _viewportPanel.Controls.Remove(row);
            row.Dispose();
        }

        private void SyncScrollBar(VirtualScrollBarMetrics sb)
        {
            _syncingScrollBar = true;
            try
            {
                _vScrollBar.Minimum = sb.Minimum;
                _vScrollBar.Maximum = sb.Maximum;
                _vScrollBar.LargeChange = sb.LargeChange;
                _vScrollBar.SmallChange = sb.SmallChange;
                int safeValue = Math.Max(sb.Minimum, Math.Min(sb.Maximum, sb.ClampedOffsetY));
                if (_vScrollBar.Value != safeValue)
                {
                    _vScrollBar.Value = safeValue;
                }
            }
            finally
            {
                _syncingScrollBar = false;
            }
        }

        private void ScrollBy(int deltaY)
        {
            if (deltaY == 0 || !_vScrollBar.Visible)
            {
                return;
            }

            int nextOffset = Math.Max(0, _scrollOffsetY + deltaY);
            if (nextOffset != _scrollOffsetY)
            {
                _scrollOffsetY = nextOffset;
                RenderViewport(false);
            }
        }

        private void OnViewportResize(object sender, EventArgs e)
        {
            RenderViewport(false);
        }

        private void OnScrollBarValueChanged(object sender, EventArgs e)
        {
            if (_syncingScrollBar)
            {
                return;
            }

            if (_scrollOffsetY != _vScrollBar.Value)
            {
                _scrollOffsetY = _vScrollBar.Value;
                RenderViewport(false);
            }
        }

        private void OnForwardedMouseWheel(object sender, MouseEventArgs e)
        {
            if (e == null || e.Delta == 0)
            {
                return;
            }

            var handledArgs = e as HandledMouseEventArgs;
            if (handledArgs != null)
            {
                if (handledArgs.Handled)
                {
                    return;
                }

                handledArgs.Handled = true;
            }

            int rowH = GetOrMeasureRowHeight();
            int step = Math.Max(48, (int)Math.Round(rowH * 0.75));
            int deltaY = (int)Math.Round((-e.Delta / 120.0) * step);
            if (deltaY == 0)
            {
                deltaY = e.Delta > 0 ? -step : step;
            }

            ScrollBy(deltaY);
        }

        private void OnRowDragScrolled(int deltaY)
        {
            ScrollBy(deltaY);
        }

        private void OnRowSlideClicked(object sender, SlideItem item)
        {
            EventHandler<SlideItem> handler = SlideClicked;
            if (handler != null)
            {
                handler(this, item);
            }
        }

        private void OnRowEditClicked(object sender, SlideItem item)
        {
            EventHandler<SlideItem> handler = EditClicked;
            if (handler != null)
            {
                handler(this, item);
            }
        }

        private void OnRowReclassifyClicked(object sender, SlideItem item)
        {
            EventHandler<SlideItem> handler = ReclassifyClicked;
            if (handler != null)
            {
                handler(this, item);
            }
        }

        #if !SLIDEKEEPER_NOAI
        private void OnRowAiAnswerClicked(object sender, SlideItem item)
        {
            EventHandler<SlideItem> handler = AiAnswerClicked;
            if (handler != null)
            {
                handler(this, item);
            }
        }
        #endif

        private void OnRowSelectionToggled(object sender, SlideItem item)
        {
            EventHandler<SlideItem> handler = SelectionToggled;
            if (handler != null)
            {
                handler(this, item);
            }
        }

        private sealed class DoubleBufferedViewportPanel : Panel
        {
            public DoubleBufferedViewportPanel()
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                    true);
            }
        }

        private sealed class EmptyStateCardPanel : Panel
        {
            private Font _font;
            private string _message = "这个范围里还没有课件";

            public EmptyStateCardPanel(Font font)
            {
                _font = font;
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                    true);
                BackColor = ColorHelper.PageBackground;
            }

            public void UpdateFont(Font font)
            {
                if (font != null)
                {
                    _font = font;
                    Invalidate();
                }
            }

            public string Message
            {
                get { return _message; }
                set
                {
                    string next = value ?? string.Empty;
                    if (!string.Equals(_message, next, StringComparison.Ordinal))
                    {
                        _message = next;
                        Invalidate();
                    }
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(ColorHelper.PageBackground);

                float scale = DpiHelper.GetScale(this);
                var rect = new Rectangle(1, 1, Math.Max(4, Width - 3), Math.Max(4, Height - 3));
                int radius = DpiHelper.Scale(scale, 16);

                using (GraphicsPath path = ColorHelper.CreateRoundedRectPath(rect, radius))
                using (var fillBrush = new SolidBrush(ColorHelper.SurfaceBackground))
                using (var borderPen = new Pen(ColorHelper.BorderColor, Math.Max(1.2f, 1.5f * scale)))
                {
                    g.FillPath(fillBrush, path);
                    g.DrawPath(borderPen, path);
                }

                TextRenderer.DrawText(
                    g,
                    _message,
                    _font,
                    rect,
                    ColorHelper.SecondaryText,
                    TextFormatFlags.HorizontalCenter
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.EndEllipsis);
            }
        }
    }
}
