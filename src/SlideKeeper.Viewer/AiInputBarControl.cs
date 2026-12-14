using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SlideKeeper.Viewer
{
    internal struct AiInputBarRect
    {
        public int X;
        public int Y;
        public int Width;
        public int Height;

        public AiInputBarRect(int x, int y, int width, int height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public int Left { get { return X; } }
        public int Top { get { return Y; } }
        public int Right { get { return X + Width; } }
        public int Bottom { get { return Y + Height; } }

        public Rectangle ToRectangle()
        {
            return new Rectangle(X, Y, Width, Height);
        }
    }

    internal struct AiInputBarLayoutMetrics
    {
        public int DividerHeight;
        public int ContentHeight;
        public int TotalHeight;
        public AiInputBarRect InputBoxRect;
        public AiInputBarRect TextBoxRect;
        public AiInputBarRect ClearHitRect;
        public AiInputBarRect SubmitButtonRect;
    }

    internal static class AiInputBarLayoutHelper
    {
        public const int InputMinHeightLogical = 60;
        public const int ButtonMinWidthLogical = 124;
        public const int ButtonMinHeightLogical = 56;
        public const int ClearHitSizeLogical = 40;
        public const int MaxInputLength = 300;
        public const int CornerRadiusLogical = 14;
        public const float InputFontSizePt = 20F;
        public const float ButtonFontSizePt = 20F;

        public static int ScalePx(float scale, float uiScaleFactor, int logicalPx)
        {
            return AiPanelLayoutHelper.ScalePx(scale, uiScaleFactor, logicalPx);
        }

        public static AiInputBarLayoutMetrics ComputeLayoutMetrics(
            int clientWidth,
            float scale,
            float uiScaleFactor,
            int buttonWidth,
            int buttonHeight,
            int textBoxPreferredHeight)
        {
            float safeScale = Math.Max(1.0f, scale);
            float safeUiScale = Math.Max(1.0f, uiScaleFactor);

            int dividerH = Math.Max(1, DpiHelper.Scale(safeScale, 1));
            int padX = ScalePx(safeScale, safeUiScale, AiPanelLayoutHelper.PanelPadXLogical);
            int padY = ScalePx(safeScale, safeUiScale, 6);
            int gap = ScalePx(safeScale, safeUiScale, 12);
            int safeW = clientWidth > 0 ? clientWidth : ScalePx(safeScale, safeUiScale, 1200);

            int minInputH = ScalePx(safeScale, safeUiScale, InputMinHeightLogical);
            int safeTextPrefH = Math.Max(16, textBoxPreferredHeight);
            int inputBoxH = Math.Max(minInputH, safeTextPrefH + ScalePx(safeScale, safeUiScale, 18));

            int minBtnW = ScalePx(safeScale, safeUiScale, ButtonMinWidthLogical);
            int minBtnH = ScalePx(safeScale, safeUiScale, ButtonMinHeightLogical);
            int safeBtnW = Math.Max(minBtnW, buttonWidth);
            int safeBtnH = Math.Max(minBtnH, buttonHeight);

            int rowH = Math.Max(inputBoxH, safeBtnH);
            int contentH = rowH + padY * 2;
            int totalH = dividerH + contentH;

            int minInputW = ScalePx(safeScale, safeUiScale, 120);
            if (safeW - padX * 2 < safeBtnW + gap + minInputW)
            {
                padX = Math.Max(DpiHelper.Scale(safeScale, 10), Math.Min(padX, (safeW - safeBtnW - gap - minInputW) / 2));
                if (padX < DpiHelper.Scale(safeScale, 8))
                {
                    padX = DpiHelper.Scale(safeScale, 8);
                }

                if (safeW - padX * 2 < safeBtnW + gap + minInputW)
                {
                    gap = DpiHelper.Scale(safeScale, 8);
                }
            }

            int btnX = Math.Max(padX + minInputW + gap, safeW - padX - safeBtnW);
            int btnY = dividerH + Math.Max(1, (contentH - safeBtnH) / 2);
            var submitRect = new AiInputBarRect(btnX, btnY, safeBtnW, safeBtnH);

            int inputX = padX;
            int inputW = Math.Max(ScalePx(safeScale, safeUiScale, 80), btnX - gap - inputX);
            int inputY = dividerH + Math.Max(1, (contentH - inputBoxH) / 2);
            var inputBoxRect = new AiInputBarRect(inputX, inputY, inputW, inputBoxH);

            int clearSize = Math.Min(
                Math.Max(24, inputBoxH - DpiHelper.Scale(safeScale, 6)),
                ScalePx(safeScale, safeUiScale, ClearHitSizeLogical));
            int clearMarginRight = ScalePx(safeScale, safeUiScale, 10);
            int clearX = Math.Max(inputX + ScalePx(safeScale, safeUiScale, 16), inputBoxRect.Right - clearMarginRight - clearSize);
            int clearY = inputY + Math.Max(0, (inputBoxH - clearSize) / 2);
            var clearRect = new AiInputBarRect(clearX, clearY, clearSize, clearSize);

            int textPadLeft = ScalePx(safeScale, safeUiScale, 18);
            int textX = inputX + textPadLeft;
            int textGap = ScalePx(safeScale, safeUiScale, 6);
            int textRight = Math.Max(textX + 20, clearX - textGap);
            int textW = Math.Max(20, textRight - textX);
            int textY = inputY + Math.Max(2, (inputBoxH - safeTextPrefH) / 2);
            var textBoxRect = new AiInputBarRect(textX, textY, textW, safeTextPrefH);

            return new AiInputBarLayoutMetrics
            {
                DividerHeight = dividerH,
                ContentHeight = contentH,
                TotalHeight = totalH,
                InputBoxRect = inputBoxRect,
                TextBoxRect = textBoxRect,
                ClearHitRect = clearRect,
                SubmitButtonRect = submitRect
            };
        }
    }

    /// <summary>
    /// AI 面板底部自由提问输入条：自绘圆角容器 + 内嵌单行 CueTextBox（40×40 清空热区）+ 右侧主色「提问」大按钮。
    /// </summary>
    internal sealed class AiInputBarControl : Panel
    {
        public const string SubmitButtonText = "提问";

        private readonly CueTextBox _textBox;
        private readonly CapsuleButton _submitButton;

        private Font _inputFont;
        private Font _buttonFont;
        private AiInputBarLayoutMetrics _metrics;
        private Rectangle _inputBoxRect;
        private Rectangle _clearHitRect;
        private string _placeholderText = string.Empty;
        private bool _isEnabled = true;
        private bool _isInputFocused;
        private bool _isClearHovered;

        public event EventHandler<string> SubmitRequested;
        public event EventHandler DraftTextChanged;

        public AiInputBarControl()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            ContextMenuStrip = null;
            _inputFont = FontManager.CreateFont(AiInputBarLayoutHelper.InputFontSizePt, FontStyle.Regular);
            _buttonFont = FontManager.CreateFont(AiInputBarLayoutHelper.ButtonFontSizePt, FontStyle.Bold);

            _textBox = new CueTextBox
            {
                BorderStyle = BorderStyle.None,
                Multiline = false,
                MaxLength = AiInputBarLayoutHelper.MaxInputLength,
                Font = _inputFont
            };
            _textBox.TextChanged += OnInnerTextChanged;
            _textBox.GotFocus += OnInnerGotFocus;
            _textBox.LostFocus += OnInnerLostFocus;
            _textBox.EnterPressed += OnInnerEnterPressed;
            _textBox.EscapePressed += OnInnerEscapePressed;

            _submitButton = new CapsuleButton
            {
                Text = SubmitButtonText,
                IsSelected = true,
                MinHeightLogical = AiInputBarLayoutHelper.ButtonMinHeightLogical,
                FixedWidthLogical = AiInputBarLayoutHelper.ButtonMinWidthLogical,
                HorizontalPaddingLogical = 20,
                BorderThicknessLogical = 0f,
                Font = _buttonFont
            };
            _submitButton.Click += OnSubmitButtonClick;

            Controls.Add(_textBox);
            Controls.Add(_submitButton);

            RefreshTheme();
            UpdateMetrics();
        }

        public string DraftText
        {
            get { return _textBox.Text ?? string.Empty; }
            set
            {
                string next = value ?? string.Empty;
                if (next.Length > AiInputBarLayoutHelper.MaxInputLength)
                {
                    next = next.Substring(0, AiInputBarLayoutHelper.MaxInputLength);
                }

                if (!string.Equals(_textBox.Text, next, StringComparison.Ordinal))
                {
                    _textBox.Text = next;
                    Invalidate();
                }
            }
        }

        public bool InputHasFocus
        {
            get
            {
                return _textBox != null
                    && !_textBox.IsDisposed
                    && _isEnabled
                    && (_textBox.Focused || _isInputFocused);
            }
        }

        public string PlaceholderText
        {
            get { return _placeholderText; }
        }

        public bool IsInputEnabled
        {
            get { return _isEnabled; }
        }

        internal CapsuleButton SubmitButtonForTest
        {
            get { return _submitButton; }
        }

        internal Rectangle InputBoxRectForTest
        {
            get { return _inputBoxRect; }
        }

        internal Rectangle TextBoxBoundsForTest
        {
            get { return _textBox.Bounds; }
        }

        internal Rectangle ClearHitRectForTest
        {
            get { return _clearHitRect; }
        }

        internal int MaxInputLengthForTest
        {
            get { return _textBox.MaxLength; }
        }

        public void SetPlaceholder(string text)
        {
            string next = text ?? string.Empty;
            if (!string.Equals(_placeholderText, next, StringComparison.Ordinal))
            {
                _placeholderText = next;
                _textBox.SetCueText(next);
            }
        }

        public void SetEnabled(bool enabled)
        {
            if (_isEnabled == enabled)
            {
                return;
            }

            _isEnabled = enabled;
            if (!enabled)
            {
                DefocusInput();
                _isClearHovered = false;
                Cursor = Cursors.Default;
            }

            _textBox.Enabled = enabled;
            _submitButton.Enabled = enabled;
            _submitButton.Cursor = enabled ? Cursors.Hand : Cursors.Default;
            ApplyThemeColors();
            Invalidate();
        }

        public void DefocusInput()
        {
            if (_textBox == null || _textBox.IsDisposed)
            {
                _isInputFocused = false;
                return;
            }

            if (_textBox.Focused || _isInputFocused)
            {
                Form ownerForm = FindForm();
                if (ownerForm != null && !ownerForm.IsDisposed)
                {
                    if (ReferenceEquals(ownerForm.ActiveControl, _textBox) || ReferenceEquals(ownerForm.ActiveControl, this))
                    {
                        ownerForm.ActiveControl = null;
                    }
                }

                if (_textBox.Focused && Parent != null && !Parent.IsDisposed)
                {
                    Parent.Focus();
                }
            }

            _isInputFocused = _textBox.Focused;
            Invalidate();
        }

        internal bool FocusInputForTest()
        {
            if (!_isEnabled || _textBox == null || _textBox.IsDisposed)
            {
                return false;
            }

            bool focused = _textBox.Focus();
            _isInputFocused = _textBox.Focused || focused;
            Invalidate();
            return _isInputFocused;
        }

        internal bool HandleInputKeyForTest(Keys keyData)
        {
            Keys keyCode = keyData & Keys.KeyCode;
            Keys modifiers = keyData & Keys.Modifiers;
            if (keyCode == Keys.Enter && (modifiers == Keys.None || modifiers == Keys.Shift))
            {
                HandleEnterAction();
                return true;
            }

            if (keyCode == Keys.Escape && modifiers == Keys.None)
            {
                HandleEscapeAction();
                return true;
            }

            return false;
        }

        public void RefreshTheme()
        {
            ApplyThemeColors();
            Invalidate();
        }

        public void RebuildFonts()
        {
            Font oldInput = _inputFont;
            Font oldBtn = _buttonFont;

            Font nextInput = FontManager.CreateFont(AiInputBarLayoutHelper.InputFontSizePt, FontStyle.Regular);
            Font nextBtn = FontManager.CreateFont(AiInputBarLayoutHelper.ButtonFontSizePt, FontStyle.Bold);

            _inputFont = nextInput;
            _buttonFont = nextBtn;

            _textBox.Font = nextInput;
            _submitButton.Font = nextBtn;

            if (oldInput != null && !ReferenceEquals(oldInput, nextInput)) oldInput.Dispose();
            if (oldBtn != null && !ReferenceEquals(oldBtn, nextBtn)) oldBtn.Dispose();

            UpdateMetrics();
        }

        public void UpdateMetrics()
        {
            _submitButton.UpdateAutoMetrics();
            float scale = DpiHelper.GetScale(this);
            float uiScale = FontManager.UiScaleFactor;

            AiInputBarLayoutMetrics metrics = AiInputBarLayoutHelper.ComputeLayoutMetrics(
                ClientSize.Width,
                scale,
                uiScale,
                _submitButton.Width,
                _submitButton.Height,
                _textBox.PreferredHeight);
            _metrics = metrics;

            if (Height != metrics.TotalHeight)
            {
                Height = metrics.TotalHeight;
            }

            _inputBoxRect = metrics.InputBoxRect.ToRectangle();
            _clearHitRect = metrics.ClearHitRect.ToRectangle();

            if (ClientSize.Width > 0)
            {
                _textBox.SetBounds(
                    metrics.TextBoxRect.X,
                    metrics.TextBoxRect.Y,
                    metrics.TextBoxRect.Width,
                    metrics.TextBoxRect.Height);
                _submitButton.SetBounds(
                    metrics.SubmitButtonRect.X,
                    metrics.SubmitButtonRect.Y,
                    metrics.SubmitButtonRect.Width,
                    metrics.SubmitButtonRect.Height);
            }

            Invalidate();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            UpdateMetrics();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (e == null || !_isEnabled)
            {
                if (_isClearHovered)
                {
                    _isClearHovered = false;
                    Invalidate();
                }

                Cursor = Cursors.Default;
                return;
            }

            bool hoverClear = _textBox.TextLength > 0 && _clearHitRect.Contains(e.Location);
            if (hoverClear != _isClearHovered)
            {
                _isClearHovered = hoverClear;
                Invalidate();
            }

            if (hoverClear)
            {
                Cursor = Cursors.Hand;
            }
            else if (_inputBoxRect.Contains(e.Location))
            {
                Cursor = Cursors.IBeam;
            }
            else
            {
                Cursor = Cursors.Default;
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_isClearHovered)
            {
                _isClearHovered = false;
                Invalidate();
            }

            Cursor = Cursors.Default;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e == null || e.Button != MouseButtons.Left || !_isEnabled)
            {
                return;
            }

            if (_textBox.TextLength > 0 && _clearHitRect.Contains(e.Location))
            {
                _textBox.Clear();
                _textBox.Focus();
                Invalidate();
                return;
            }

            if (_inputBoxRect.Contains(e.Location))
            {
                _textBox.Focus();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            AppTheme theme = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(theme.AiPanelBackground);

            int divH = Math.Max(1, _metrics.DividerHeight);
            using (var divBrush = new SolidBrush(theme.AiDividerColor))
            {
                g.FillRectangle(divBrush, 0, 0, Width, divH);
            }

            if (_inputBoxRect.Width <= 4 || _inputBoxRect.Height <= 4)
            {
                return;
            }

            float scale = DpiHelper.GetScale(this);
            float borderW = Math.Max(1.4f, (_isEnabled && _isInputFocused ? 2.0f : 1.5f) * scale);
            int inset = Math.Max(1, (int)Math.Ceiling(borderW * 0.5f));
            var drawRect = new Rectangle(
                _inputBoxRect.X + inset,
                _inputBoxRect.Y + inset,
                Math.Max(4, _inputBoxRect.Width - inset * 2 - 1),
                Math.Max(4, _inputBoxRect.Height - inset * 2 - 1));
            int radius = theme.UsePillGeometry
                ? Math.Max(4, drawRect.Height / 2)
                : DpiHelper.Scale(scale, AiInputBarLayoutHelper.CornerRadiusLogical);

            Color fillColor = _isEnabled ? theme.AiCardBackground : theme.AiActionDisabledBackground;
            Color borderColor = !_isEnabled
                ? theme.AiActionDisabledBorder
                : (_isInputFocused ? theme.AccentClay : theme.AiCardBorder);

            using (GraphicsPath boxPath = ColorHelper.CreateRoundedRectPath(drawRect, radius))
            using (var fillBrush = new SolidBrush(fillColor))
            using (var borderPen = new Pen(borderColor, borderW))
            {
                g.FillPath(fillBrush, boxPath);
                g.DrawPath(borderPen, boxPath);
            }

            if (_isEnabled && _textBox.TextLength > 0)
            {
                DrawClearButton(g, theme, scale);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _textBox.TextChanged -= OnInnerTextChanged;
                _textBox.GotFocus -= OnInnerGotFocus;
                _textBox.LostFocus -= OnInnerLostFocus;
                _textBox.EnterPressed -= OnInnerEnterPressed;
                _textBox.EscapePressed -= OnInnerEscapePressed;
                _textBox.Dispose();

                _submitButton.Click -= OnSubmitButtonClick;
                _submitButton.Dispose();

                _inputFont.Dispose();
                _buttonFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private void ApplyThemeColors()
        {
            AppTheme theme = ThemeManager.Current;
            BackColor = theme.AiPanelBackground;

            _textBox.BackColor = _isEnabled ? theme.AiCardBackground : theme.AiActionDisabledBackground;
            _textBox.ForeColor = _isEnabled ? theme.PrimaryText : theme.AiActionDisabledText;

            _submitButton.IsPill = theme.UsePillGeometry;
            _submitButton.CornerRadiusLogical = AiSelectionBarLayoutHelper.ButtonCornerRadiusLogical;
            if (_isEnabled)
            {
                _submitButton.SelectedBackColor = theme.AiPrimaryButtonFill;
                _submitButton.SelectedHoverBackColor = theme.AiPrimaryButtonHoverFill;
                _submitButton.SelectedForeColor = theme.AiPrimaryButtonText;
                _submitButton.SelectedBorderColor = Color.Empty;
                _submitButton.BorderThicknessLogical = 0f;
            }
            else
            {
                _submitButton.SelectedBackColor = theme.AiActionDisabledBackground;
                _submitButton.SelectedHoverBackColor = theme.AiActionDisabledBackground;
                _submitButton.SelectedForeColor = theme.AiActionDisabledText;
                _submitButton.SelectedBorderColor = theme.AiActionDisabledBorder;
                _submitButton.BorderThicknessLogical = 1.2f;
            }

            _submitButton.Invalidate();
        }

        private void DrawClearButton(Graphics g, AppTheme theme, float scale)
        {
            float uiScale = FontManager.UiScaleFactor;
            int btnSize = Math.Min(
                Math.Min(_clearHitRect.Width, _clearHitRect.Height),
                AiInputBarLayoutHelper.ScalePx(scale, uiScale, 28));
            int cx = _clearHitRect.X + (_clearHitRect.Width - btnSize) / 2;
            int cy = _clearHitRect.Y + (_clearHitRect.Height - btnSize) / 2;
            var btnRect = new Rectangle(cx, cy, btnSize, btnSize);
            int btnRadius = Math.Max(4, btnSize / 2);

            Color btnFill = _isClearHovered ? theme.AiCollapseButtonHoverFill : theme.AiBadgeBackground;
            Color xColor = _isClearHovered ? theme.AccentClay : theme.AiBodyText;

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

        private void RaiseSubmitRequested()
        {
            if (!_isEnabled)
            {
                return;
            }

            EventHandler<string> handler = SubmitRequested;
            if (handler != null)
            {
                handler(this, DraftText);
            }
        }

        private void HandleEnterAction()
        {
            if (_isEnabled)
            {
                RaiseSubmitRequested();
            }
        }

        private void HandleEscapeAction()
        {
            if (_isEnabled && _textBox.TextLength > 0)
            {
                _textBox.Clear();
                Invalidate();
            }
            else
            {
                DefocusInput();
            }
        }

        private void OnSubmitButtonClick(object sender, EventArgs e)
        {
            RaiseSubmitRequested();
        }

        private void OnInnerTextChanged(object sender, EventArgs e)
        {
            Invalidate();
            EventHandler handler = DraftTextChanged;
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

        private void OnInnerEnterPressed(object sender, EventArgs e)
        {
            HandleEnterAction();
        }

        private void OnInnerEscapePressed(object sender, EventArgs e)
        {
            HandleEscapeAction();
        }

        private sealed class CueTextBox : TextBox
        {
            private const int EmSetCueBanner = 0x1501;
            private string _cueText = string.Empty;

            public event EventHandler EnterPressed;
            public event EventHandler EscapePressed;

            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

            public void SetCueText(string cueText)
            {
                _cueText = cueText ?? string.Empty;
                ApplyCueBanner();
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                ApplyCueBanner();
            }

            protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
            {
                Keys keyCode = keyData & Keys.KeyCode;
                Keys modifiers = keyData & Keys.Modifiers;

                if (keyCode == Keys.Enter && (modifiers == Keys.None || modifiers == Keys.Shift))
                {
                    EventHandler enterHandler = EnterPressed;
                    if (enterHandler != null)
                    {
                        enterHandler(this, EventArgs.Empty);
                    }

                    return true;
                }

                if (keyCode == Keys.Escape && modifiers == Keys.None)
                {
                    EventHandler escHandler = EscapePressed;
                    if (escHandler != null)
                    {
                        escHandler(this, EventArgs.Empty);
                    }

                    return true;
                }

                return base.ProcessCmdKey(ref msg, keyData);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e != null && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Escape))
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    return;
                }

                base.OnKeyDown(e);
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
