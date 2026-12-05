// 自定义触控友好圆角矩形按钮（v1.5.3 暖纸课堂风格），支持多种矢量前置图标（放映三角/设置齿轮/色点/对勾）、悬停高亮及高 DPI 自适应
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SlideKeeper.Viewer
{
    internal enum CapsulePrefixIcon
    {
        None = 0,
        ColorDot = 1,
        Checkmark = 2,
        PlayTriangle = 3,
        SettingsGear = 4,
        ManualBook = 5
    }

    internal sealed class CapsuleButton : Button
    {
        public const int DefaultCornerRadiusLogical = 12;

        private bool _isSelected;
        private CapsulePrefixIcon _prefixIcon = CapsulePrefixIcon.None;
        private bool _showCheckmarkWhenSelected;
        private bool _isPill;
        private Color _dotColor = ColorHelper.AccentClay;
        private Color _selectedBackColor = ColorHelper.AccentClay;
        private Color _selectedHoverBackColor = ColorHelper.AccentClayDark;
        private Color _selectedBorderColor = Color.Empty;
        private Color _selectedForeColor = Color.White;
        private Color _unselectedBackColor = ColorHelper.InkBlack;
        private Color _unselectedHoverBackColor = ColorHelper.InkBlackHover;
        private Color _unselectedBorderColor = ColorHelper.InkBlack;
        private Color _unselectedHoverBorderColor = ColorHelper.InkBlackHover;
        private Color _unselectedForeColor = Color.White;
        private Color _unselectedHoverForeColor = Color.White;
        private int _minHeightLogical = 54;
        private int _horizontalPaddingLogical = 22;
        private int _cornerRadiusLogical = DefaultCornerRadiusLogical;
        private int _fixedWidthLogical;
        private float _borderThicknessLogical = 1.5f;
        private bool _isHovered;
        private bool _isPressed;

        public CapsuleButton()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);
            SetStyle(ControlStyles.StandardDoubleClick, false);

            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            base.TextAlign = ContentAlignment.MiddleCenter;
            UseMnemonic = false;
            Cursor = Cursors.Hand;
            TabStop = true;
            Font = FontManager.CreateFont(20F, FontStyle.Regular);
            BackColor = ColorHelper.InkBlack;
            ForeColor = Color.White;
        }

        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    Invalidate();
                }
            }
        }

        public CapsulePrefixIcon PrefixIcon
        {
            get { return _prefixIcon; }
            set
            {
                if (_prefixIcon != value)
                {
                    _prefixIcon = value;
                    UpdateAutoMetrics();
                    Invalidate();
                }
            }
        }

        public bool ShowColorDot
        {
            get { return _prefixIcon == CapsulePrefixIcon.ColorDot; }
            set
            {
                PrefixIcon = value ? CapsulePrefixIcon.ColorDot : CapsulePrefixIcon.None;
            }
        }

        public bool ShowCheckmarkWhenSelected
        {
            get { return _showCheckmarkWhenSelected; }
            set
            {
                if (_showCheckmarkWhenSelected != value)
                {
                    _showCheckmarkWhenSelected = value;
                    UpdateAutoMetrics();
                    Invalidate();
                }
            }
        }

        public bool IsPill
        {
            get { return _isPill; }
            set
            {
                if (_isPill != value)
                {
                    _isPill = value;
                    Invalidate();
                }
            }
        }

        public Color DotColor
        {
            get { return _dotColor; }
            set
            {
                _dotColor = value;
                Invalidate();
            }
        }

        public Color SelectedBackColor
        {
            get { return _selectedBackColor; }
            set
            {
                _selectedBackColor = value;
                Invalidate();
            }
        }

        public Color SelectedHoverBackColor
        {
            get { return _selectedHoverBackColor; }
            set
            {
                _selectedHoverBackColor = value;
                Invalidate();
            }
        }

        public Color SelectedBorderColor
        {
            get { return _selectedBorderColor; }
            set
            {
                _selectedBorderColor = value;
                Invalidate();
            }
        }

        public Color SelectedForeColor
        {
            get { return _selectedForeColor; }
            set
            {
                _selectedForeColor = value;
                Invalidate();
            }
        }

        public Color UnselectedBackColor
        {
            get { return _unselectedBackColor; }
            set
            {
                _unselectedBackColor = value;
                Invalidate();
            }
        }

        public Color UnselectedHoverBackColor
        {
            get { return _unselectedHoverBackColor; }
            set
            {
                _unselectedHoverBackColor = value;
                Invalidate();
            }
        }

        public Color UnselectedBorderColor
        {
            get { return _unselectedBorderColor; }
            set
            {
                _unselectedBorderColor = value;
                Invalidate();
            }
        }

        public Color UnselectedHoverBorderColor
        {
            get { return _unselectedHoverBorderColor; }
            set
            {
                _unselectedHoverBorderColor = value;
                Invalidate();
            }
        }

        public Color UnselectedForeColor
        {
            get { return _unselectedForeColor; }
            set
            {
                _unselectedForeColor = value;
                Invalidate();
            }
        }

        public Color UnselectedHoverForeColor
        {
            get { return _unselectedHoverForeColor; }
            set
            {
                _unselectedHoverForeColor = value;
                Invalidate();
            }
        }

        public int MinHeightLogical
        {
            get { return _minHeightLogical; }
            set
            {
                _minHeightLogical = Math.Max(40, value);
                UpdateAutoMetrics();
            }
        }

        public int HorizontalPaddingLogical
        {
            get { return _horizontalPaddingLogical; }
            set
            {
                _horizontalPaddingLogical = Math.Max(8, value);
                UpdateAutoMetrics();
            }
        }

        public int CornerRadiusLogical
        {
            get { return _cornerRadiusLogical; }
            set
            {
                _cornerRadiusLogical = Math.Max(4, value);
                Invalidate();
            }
        }

        public int FixedWidthLogical
        {
            get { return _fixedWidthLogical; }
            set
            {
                _fixedWidthLogical = Math.Max(0, value);
                UpdateAutoMetrics();
            }
        }

        public float BorderThicknessLogical
        {
            get { return _borderThicknessLogical; }
            set
            {
                _borderThicknessLogical = Math.Max(0f, value);
                Invalidate();
            }
        }

        public void UpdateAutoMetrics()
        {
            Size preferred = ComputePreferredSize();
            MinimumSize = new Size(preferred.Width, preferred.Height);
            Size = preferred;
        }

        public void ApplyUnifiedSize(int width, int height)
        {
            int targetW = Math.Max(MinimumSize.Width, width);
            int targetH = Math.Max(MinimumSize.Height, height);
            MinimumSize = new Size(targetW, targetH);
            Size = new Size(targetW, targetH);
            Invalidate();
        }

        public Size ComputePreferredSize()
        {
            float scale = GetEffectiveScale();
            Size textSize = TextRenderer.MeasureText(
                string.IsNullOrEmpty(Text) ? " " : Text,
                Font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            int padX = DpiHelper.Scale(scale, _horizontalPaddingLogical);
            int prefixWidth = ResolvePrefixSlotWidth(scale);
            int minH = DpiHelper.Scale(scale, _minHeightLogical);
            int minTextH = textSize.Height + DpiHelper.Scale(scale, 18);
            int finalHeight = Math.Max(minH, minTextH);

            int contentWidth = textSize.Width + padX * 2 + prefixWidth + DpiHelper.Scale(scale, 4);
            int minDefaultWidth = DpiHelper.Scale(scale, 82);
            int finalWidth = _fixedWidthLogical > 0
                ? Math.Max(DpiHelper.Scale(scale, _fixedWidthLogical), contentWidth)
                : Math.Max(minDefaultWidth, contentWidth);

            return new Size(finalWidth, finalHeight);
        }

        private float GetEffectiveScale()
        {
            return DpiHelper.GetScale(this) * FontManager.UiScaleFactor;
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            UpdateAutoMetrics();
            Invalidate();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            UpdateAutoMetrics();
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _isHovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _isHovered = false;
            _isPressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            base.OnMouseDown(mevent);
            if (mevent != null && mevent.Button == MouseButtons.Left)
            {
                _isPressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            base.OnMouseUp(mevent);
            _isPressed = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color hostBack = Parent != null ? Parent.BackColor : ColorHelper.PageBackground;
            g.Clear(hostBack);

            float scale = DpiHelper.GetScale(this);
            float uiScale = GetEffectiveScale();
            var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            int radius = _isPill
                ? Math.Max(1, rect.Height / 2)
                : DpiHelper.Scale(scale, _cornerRadiusLogical);

            Color fillColor = ResolveFillColor();
            Color borderColor = ResolveBorderColor();
            Color textColor = ResolveTextColor();
            float borderWidth = Math.Max(0f, _borderThicknessLogical * scale);

            using (GraphicsPath path = ColorHelper.CreateRoundedRectPath(rect, radius))
            using (var fillBrush = new SolidBrush(fillColor))
            {
                g.FillPath(fillBrush, path);
                if (borderWidth > 0.1f && borderColor.A > 0)
                {
                    using (var borderPen = new Pen(borderColor, borderWidth))
                    {
                        g.DrawPath(borderPen, path);
                    }
                }
            }

            CapsulePrefixIcon effectiveIcon = ResolveEffectivePrefixIcon();
            if (effectiveIcon != CapsulePrefixIcon.None)
            {
                DrawCenteredPrefixAndText(g, rect, uiScale, textColor, effectiveIcon);
            }
            else
            {
                TextRenderer.DrawText(
                    g,
                    Text,
                    Font,
                    rect,
                    textColor,
                    TextFormatFlags.HorizontalCenter
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.EndEllipsis
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPadding);
            }
        }

        private CapsulePrefixIcon ResolveEffectivePrefixIcon()
        {
            if (_prefixIcon != CapsulePrefixIcon.None)
            {
                return _prefixIcon;
            }

            if (_showCheckmarkWhenSelected && _isSelected)
            {
                return CapsulePrefixIcon.Checkmark;
            }

            return CapsulePrefixIcon.None;
        }

        private int ResolvePrefixSlotWidth(float scale)
        {
            if (_prefixIcon == CapsulePrefixIcon.PlayTriangle)
            {
                return DpiHelper.Scale(scale, 26);
            }

            if (_prefixIcon == CapsulePrefixIcon.SettingsGear || _prefixIcon == CapsulePrefixIcon.ManualBook)
            {
                return DpiHelper.Scale(scale, 28);
            }

            if (_prefixIcon == CapsulePrefixIcon.ColorDot)
            {
                return DpiHelper.Scale(scale, 21);
            }

            if (_prefixIcon == CapsulePrefixIcon.Checkmark || _showCheckmarkWhenSelected)
            {
                return DpiHelper.Scale(scale, 25);
            }

            return 0;
        }

        private void DrawCenteredPrefixAndText(
            Graphics g,
            Rectangle rect,
            float scale,
            Color textColor,
            CapsulePrefixIcon iconKind)
        {
            int iconSize = (iconKind == CapsulePrefixIcon.SettingsGear || iconKind == CapsulePrefixIcon.ManualBook)
                ? DpiHelper.Scale(scale, 20)
                : (iconKind == CapsulePrefixIcon.PlayTriangle
                    ? DpiHelper.Scale(scale, 16)
                    : (iconKind == CapsulePrefixIcon.Checkmark
                        ? DpiHelper.Scale(scale, 16)
                        : DpiHelper.Scale(scale, 12)));
            int iconGap = DpiHelper.Scale(scale, 9);
            int padX = DpiHelper.Scale(scale, _horizontalPaddingLogical);
            int maxTextAvail = Math.Max(1, rect.Width - padX * 2 - iconSize - iconGap);

            TextFormatFlags measureFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            Size textSize = TextRenderer.MeasureText(
                g,
                string.IsNullOrEmpty(Text) ? " " : Text,
                Font,
                new Size(maxTextAvail, rect.Height),
                measureFlags);

            int textW = Math.Min(maxTextAvail, textSize.Width);
            int groupW = iconSize + iconGap + textW;
            int groupX = rect.X + Math.Max(padX, (rect.Width - groupW) / 2);

            int centerY = rect.Y + rect.Height / 2;
            var iconRect = new Rectangle(groupX, centerY - iconSize / 2, iconSize, iconSize);

            if (iconKind == CapsulePrefixIcon.Checkmark)
            {
                DrawCheckmarkGlyph(g, iconRect, centerY, scale, textColor);
            }
            else if (iconKind == CapsulePrefixIcon.PlayTriangle)
            {
                DrawPlayTriangleGlyph(g, iconRect, textColor);
            }
            else if (iconKind == CapsulePrefixIcon.SettingsGear)
            {
                DrawSettingsGearGlyph(g, iconRect, scale, textColor);
            }
            else if (iconKind == CapsulePrefixIcon.ManualBook)
            {
                DrawManualBookGlyph(g, iconRect, scale, textColor);
            }
            else
            {
                Color dotFill = _isSelected ? Color.White : _dotColor;
                using (var dotBrush = new SolidBrush(dotFill))
                {
                    g.FillEllipse(dotBrush, iconRect);
                }
            }

            int textX = iconRect.Right + iconGap;
            int textBoxW = Math.Max(1, Math.Min(rect.Right - padX - textX + DpiHelper.Scale(scale, 2), textW + DpiHelper.Scale(scale, 2)));
            var textBounds = new Rectangle(textX, rect.Y, textBoxW, rect.Height);

            TextRenderer.DrawText(
                g,
                Text,
                Font,
                textBounds,
                textColor,
                TextFormatFlags.Left
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.EndEllipsis
                | TextFormatFlags.NoPrefix
                | TextFormatFlags.SingleLine
                | TextFormatFlags.NoPadding);
        }

        private static void DrawPlayTriangleGlyph(Graphics g, Rectangle bounds, Color fillColor)
        {
            float left = bounds.X + bounds.Width * 0.16f;
            float right = bounds.X + bounds.Width * 0.90f;
            float top = bounds.Y + bounds.Height * 0.10f;
            float bottom = bounds.Y + bounds.Height * 0.90f;
            float midY = (top + bottom) * 0.5f;

            PointF[] pts = new[]
            {
                new PointF(left, top),
                new PointF(right, midY),
                new PointF(left, bottom)
            };

            using (var brush = new SolidBrush(fillColor))
            {
                g.FillPolygon(brush, pts);
            }
        }

        private static void DrawSettingsGearGlyph(Graphics g, Rectangle bounds, float scale, Color strokeColor)
        {
            float cx = bounds.X + bounds.Width * 0.5f;
            float cy = bounds.Y + bounds.Height * 0.5f;
            float outerR = bounds.Width * 0.44f;
            float innerR = bounds.Width * 0.30f;
            float centerR = bounds.Width * 0.15f;
            float strokeW = Math.Max(1.6f, 1.9f * scale);

            using (var pen = new Pen(strokeColor, strokeW))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;

                g.DrawEllipse(pen, cx - centerR, cy - centerR, centerR * 2f, centerR * 2f);
                g.DrawEllipse(pen, cx - innerR, cy - innerR, innerR * 2f, innerR * 2f);

                for (int i = 0; i < 8; i++)
                {
                    double angle = i * (Math.PI / 4.0);
                    float cos = (float)Math.Cos(angle);
                    float sin = (float)Math.Sin(angle);
                    g.DrawLine(
                        pen,
                        cx + innerR * cos,
                        cy + innerR * sin,
                        cx + outerR * cos,
                        cy + outerR * sin);
                }
            }
        }

        private static void DrawManualBookGlyph(Graphics g, Rectangle bounds, float scale, Color strokeColor)
        {
            float left = bounds.X + bounds.Width * 0.14f;
            float top = bounds.Y + bounds.Height * 0.08f;
            float width = Math.Max(6f, bounds.Width * 0.72f);
            float height = Math.Max(8f, bounds.Height * 0.84f);
            int radius = Math.Max(2, (int)Math.Round(2.5f * scale));
            var pageRect = new Rectangle((int)Math.Round(left), (int)Math.Round(top), (int)Math.Round(width), (int)Math.Round(height));
            float strokeW = Math.Max(1.6f, 1.8f * scale);

            using (GraphicsPath pagePath = ColorHelper.CreateRoundedRectPath(pageRect, radius))
            using (var pen = new Pen(strokeColor, strokeW))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawPath(pen, pagePath);

                float lineLeft = pageRect.X + pageRect.Width * 0.24f;
                float lineRight = pageRect.X + pageRect.Width * 0.76f;
                float shortRight = pageRect.X + pageRect.Width * 0.58f;
                float y1 = pageRect.Y + pageRect.Height * 0.34f;
                float y2 = pageRect.Y + pageRect.Height * 0.53f;
                float y3 = pageRect.Y + pageRect.Height * 0.72f;

                g.DrawLine(pen, lineLeft, y1, lineRight, y1);
                g.DrawLine(pen, lineLeft, y2, lineRight, y2);
                g.DrawLine(pen, lineLeft, y3, shortRight, y3);
            }
        }

        private static void DrawCheckmarkGlyph(Graphics g, Rectangle bounds, int centerY, float scale, Color strokeColor)
        {
            float strokeW = Math.Max(2.2f, 2.5f * scale);
            PointF[] points = new[]
            {
                new PointF(bounds.X + bounds.Width * 0.12f, centerY + bounds.Height * 0.02f),
                new PointF(bounds.X + bounds.Width * 0.40f, centerY + bounds.Height * 0.30f),
                new PointF(bounds.X + bounds.Width * 0.88f, centerY - bounds.Height * 0.28f)
            };

            using (var pen = new Pen(strokeColor, strokeW))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, points);
            }
        }

        private Color ResolveTextColor()
        {
            if (_isSelected)
            {
                return _selectedForeColor.IsEmpty
                    ? ColorHelper.GetContrastTextColor(_selectedBackColor)
                    : _selectedForeColor;
            }

            if ((_isHovered || _isPressed) && !_unselectedHoverForeColor.IsEmpty)
            {
                return _unselectedHoverForeColor;
            }

            return _unselectedForeColor;
        }

        private Color ResolveBorderColor()
        {
            if (_isSelected)
            {
                Color baseSelectedBorder = _selectedBorderColor.IsEmpty ? _selectedBackColor : _selectedBorderColor;
                if (_isHovered || _isPressed)
                {
                    if (!_selectedBorderColor.IsEmpty)
                    {
                        return ColorHelper.AdjustBrightness(baseSelectedBorder, 0.92f);
                    }

                    return !_selectedHoverBackColor.IsEmpty
                        ? _selectedHoverBackColor
                        : ColorHelper.AdjustBrightness(baseSelectedBorder, 0.90f);
                }

                return baseSelectedBorder;
            }

            if (_isHovered || _isPressed)
            {
                return !_unselectedHoverBorderColor.IsEmpty
                    ? _unselectedHoverBorderColor
                    : (_unselectedBorderColor.IsEmpty ? Color.Empty : ColorHelper.AccentClay);
            }

            return _unselectedBorderColor;
        }

        private Color ResolveFillColor()
        {
            if (_isSelected)
            {
                if (_isPressed)
                {
                    Color hoverTarget = _selectedHoverBackColor.IsEmpty
                        ? ColorHelper.AdjustBrightness(_selectedBackColor, 0.86f)
                        : ColorHelper.AdjustBrightness(_selectedHoverBackColor, 0.92f);
                    return hoverTarget;
                }

                if (_isHovered)
                {
                    return _selectedHoverBackColor.IsEmpty
                        ? ColorHelper.AdjustBrightness(_selectedBackColor, 0.92f)
                        : _selectedHoverBackColor;
                }

                return _selectedBackColor;
            }

            if (_isPressed)
            {
                if (!_unselectedHoverBackColor.IsEmpty)
                {
                    return ColorHelper.AdjustBrightness(_unselectedHoverBackColor, 0.88f);
                }

                return ColorHelper.Blend(_unselectedBackColor, ColorHelper.AccentClay, 0.14f);
            }

            if (_isHovered)
            {
                return !_unselectedHoverBackColor.IsEmpty
                    ? _unselectedHoverBackColor
                    : ColorHelper.Blend(_unselectedBackColor, ColorHelper.AccentClay, 0.05f);
            }

            return _unselectedBackColor;
        }
    }
}
