// 底部操作栏全宽圆角矩形搜索框控件（v1.5.3 暖纸课堂）：76px 高、#FFFDF8 白纸底、2px 墨黑 #1F1E1B 描边（聚焦变陶土橙 #C96442）、无发光、≥18pt 字体、放大镜与一键/Esc清空
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SlideKeeper.Viewer
{
    internal sealed class SearchBoxControl : Control
    {
        public const int MinHeightLogical = 76;
        public const int CornerRadiusLogical = 16;
        public const float BorderWidthLogical = 2.0f;

        private readonly CueTextBox _textBox;
        private Font _inputFont;

        private bool _isInputFocused;
        private bool _isClearHovered;
        private Rectangle _clearHitRect;

        public event EventHandler SearchTextChanged;

        public SearchBoxControl()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            BackColor = ColorHelper.PageBackground;
            Cursor = Cursors.IBeam;

            _inputFont = FontManager.CreateFont(18F, FontStyle.Regular);
            _textBox = new CueTextBox(SlideDisplayHelper.SearchPlaceholderText)
            {
                BorderStyle = BorderStyle.None,
                Multiline = false,
                BackColor = ColorHelper.SearchBoxBackground,
                ForeColor = ColorHelper.InkBlack,
                Font = _inputFont
            };
            _textBox.TextChanged += OnInnerTextChanged;
            _textBox.GotFocus += OnInnerGotFocus;
            _textBox.LostFocus += OnInnerLostFocus;
            _textBox.KeyDown += OnInnerKeyDown;

            Controls.Add(_textBox);
            UpdateMetrics();
        }

        public string SearchText
        {
            get { return _textBox.Text ?? string.Empty; }
            set
            {
                string next = value ?? string.Empty;
                if (!string.Equals(_textBox.Text, next, StringComparison.Ordinal))
                {
                    _textBox.Text = next;
                }
            }
        }

        public void ClearSearch()
        {
            if (_textBox.TextLength > 0)
            {
                _textBox.Clear();
            }
        }

        public void RebuildFonts()
        {
            Font oldFont = _inputFont;
            Font nextFont = FontManager.CreateFont(18F, FontStyle.Regular);
            _inputFont = nextFont;
            _textBox.Font = nextFont;
            if (oldFont != null && !ReferenceEquals(oldFont, nextFont))
            {
                oldFont.Dispose();
            }

            UpdateMetrics();
        }

        public void UpdateMetrics()
        {
            float scale = DpiHelper.GetScale(this);
            int minH = DpiHelper.Scale(scale, FontManager.ScaleLogical(MinHeightLogical));
            int textNeededH = _textBox.PreferredHeight + DpiHelper.Scale(scale, FontManager.ScaleLogical(24));
            int targetH = Math.Max(minH, textNeededH);

            if (Height != targetH)
            {
                Height = targetH;
            }

            LayoutChildren();
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChildren();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hoverClear = e != null && _textBox.TextLength > 0 && _clearHitRect.Contains(e.Location);
            if (hoverClear != _isClearHovered)
            {
                _isClearHovered = hoverClear;
                Cursor = hoverClear ? Cursors.Hand : Cursors.IBeam;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_isClearHovered)
            {
                _isClearHovered = false;
                Cursor = Cursors.IBeam;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e == null || e.Button != MouseButtons.Left)
            {
                return;
            }

            if (_textBox.TextLength > 0 && _clearHitRect.Contains(e.Location))
            {
                ClearSearch();
                _textBox.Focus();
                return;
            }

            _textBox.Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color hostBack = Parent != null ? Parent.BackColor : ColorHelper.PageBackground;
            g.Clear(hostBack);

            float scale = DpiHelper.GetScale(this);
            AppTheme theme = ThemeManager.Current;
            float borderWidth = Math.Max(1.6f, theme.SearchBoxBorderWidthLogical * scale);
            int inset = Math.Max(2, (int)Math.Ceiling(borderWidth * 0.5f));
            var outerRect = new Rectangle(
                inset,
                inset,
                Math.Max(4, Width - inset * 2 - 1),
                Math.Max(4, Height - inset * 2 - 1));
            int radius = theme.UsePillGeometry
                ? Math.Max(4, outerRect.Height / 2)
                : DpiHelper.Scale(scale, theme.SearchCornerRadiusLogical);

            Color borderColor = _isInputFocused ? ColorHelper.SearchBoxFocusBorder : ColorHelper.SearchBoxBorder;

            using (GraphicsPath path = ColorHelper.CreateRoundedRectPath(outerRect, radius))
            using (var fillBrush = new SolidBrush(ColorHelper.SearchBoxBackground))
            using (var borderPen = new Pen(borderColor, borderWidth))
            {
                g.FillPath(fillBrush, path);
                g.DrawPath(borderPen, path);
            }

            DrawSearchIcon(g, outerRect, scale);

            if (_textBox.TextLength > 0)
            {
                DrawClearButton(g, scale);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _textBox.TextChanged -= OnInnerTextChanged;
                _textBox.GotFocus -= OnInnerGotFocus;
                _textBox.LostFocus -= OnInnerLostFocus;
                _textBox.KeyDown -= OnInnerKeyDown;
                _textBox.Dispose();
                _inputFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private void LayoutChildren()
        {
            if (ClientSize.Width <= 0)
            {
                return;
            }

            float scale = DpiHelper.GetScale(this);
            int padLeft = DpiHelper.Scale(scale, FontManager.ScaleLogical(30));
            int iconSize = DpiHelper.Scale(scale, FontManager.ScaleLogical(26));
            int iconGap = DpiHelper.Scale(scale, FontManager.ScaleLogical(14));
            int clearBoxSize = DpiHelper.Scale(scale, FontManager.ScaleLogical(42));
            int clearMarginRight = DpiHelper.Scale(scale, FontManager.ScaleLogical(16));

            int textX = padLeft + iconSize + iconGap;
            int rightLimit = Math.Max(textX + 40, ClientSize.Width - clearMarginRight - clearBoxSize - DpiHelper.Scale(scale, 6));
            int textW = Math.Max(40, rightLimit - textX);
            int textH = _textBox.PreferredHeight;
            int textY = Math.Max(2, (ClientSize.Height - textH) / 2);

            _textBox.SetBounds(textX, textY, textW, textH);

            int clearX = Math.Max(textX, ClientSize.Width - clearMarginRight - clearBoxSize);
            int clearY = Math.Max(2, (ClientSize.Height - clearBoxSize) / 2);
            _clearHitRect = new Rectangle(clearX, clearY, clearBoxSize, clearBoxSize);
        }

        private void DrawSearchIcon(Graphics g, Rectangle outerRect, float scale)
        {
            int padLeft = DpiHelper.Scale(scale, FontManager.ScaleLogical(30));
            int iconSize = DpiHelper.Scale(scale, FontManager.ScaleLogical(26));
            int iconY = outerRect.Y + (outerRect.Height - iconSize) / 2;

            float circleDiameter = iconSize * 0.66f;
            float circleX = padLeft;
            float circleY = iconY + iconSize * 0.08f;
            float strokeW = Math.Max(2.2f, 2.5f * scale);
            Color iconColor = _isInputFocused ? ColorHelper.AccentClay : ColorHelper.SecondaryText;

            using (var pen = new Pen(iconColor, strokeW))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawEllipse(pen, circleX, circleY, circleDiameter, circleDiameter);

                float handleStartX = circleX + circleDiameter * 0.84f;
                float handleStartY = circleY + circleDiameter * 0.84f;
                float handleEndX = padLeft + iconSize * 0.92f;
                float handleEndY = iconY + iconSize * 0.92f;
                g.DrawLine(pen, handleStartX, handleStartY, handleEndX, handleEndY);
            }
        }

        private void DrawClearButton(Graphics g, float scale)
        {
            int btnSize = DpiHelper.Scale(scale, FontManager.ScaleLogical(30));
            int cx = _clearHitRect.X + (_clearHitRect.Width - btnSize) / 2;
            int cy = _clearHitRect.Y + (_clearHitRect.Height - btnSize) / 2;
            var btnRect = new Rectangle(cx, cy, btnSize, btnSize);
            int btnRadius = DpiHelper.Scale(scale, 8);

            Color btnFill = _isClearHovered
                ? ColorHelper.AccentClayLight
                : ColorHelper.SidebarBackground;
            Color xColor = _isClearHovered ? ColorHelper.AccentClay : ColorHelper.InkBlack;

            using (GraphicsPath btnPath = ColorHelper.CreateRoundedRectPath(btnRect, btnRadius))
            using (var bgBrush = new SolidBrush(btnFill))
            {
                g.FillPath(bgBrush, btnPath);
            }

            float inset = btnSize * 0.30f;
            float strokeW = Math.Max(1.8f, 2.0f * scale);
            using (var xPen = new Pen(xColor, strokeW))
            {
                xPen.StartCap = LineCap.Round;
                xPen.EndCap = LineCap.Round;
                g.DrawLine(xPen, btnRect.Left + inset, btnRect.Top + inset, btnRect.Right - inset, btnRect.Bottom - inset);
                g.DrawLine(xPen, btnRect.Right - inset, btnRect.Top + inset, btnRect.Left + inset, btnRect.Bottom - inset);
            }
        }

        private void OnInnerTextChanged(object sender, EventArgs e)
        {
            Invalidate();
            EventHandler handler = SearchTextChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void OnInnerGotFocus(object sender, EventArgs e)
        {
            _isInputFocused = true;
            Invalidate();
        }

        private void OnInnerLostFocus(object sender, EventArgs e)
        {
            _isInputFocused = false;
            Invalidate();
        }

        private void OnInnerKeyDown(object sender, KeyEventArgs e)
        {
            if (e != null && e.KeyCode == Keys.Escape)
            {
                if (_textBox.TextLength > 0)
                {
                    _textBox.Clear();
                }

                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        private sealed class CueTextBox : TextBox
        {
            private const int EmSetCueBanner = 0x1501;
            private readonly string _cueText;

            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

            public CueTextBox(string cueText)
            {
                _cueText = cueText ?? string.Empty;
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                ApplyCueBanner();
            }

            private void ApplyCueBanner()
            {
                if (Environment.OSVersion.Platform != PlatformID.Win32NT || !IsHandleCreated)
                {
                    return;
                }

                try
                {
                    // wParam = 1 使提示文字在获得焦点但未输入字符时仍保持可见
                    SendMessage(Handle, EmSetCueBanner, (IntPtr)1, _cueText);
                }
                catch
                {
                    // 旧系统或非标准控件环境静默忽略
                }
            }
        }
    }
}
