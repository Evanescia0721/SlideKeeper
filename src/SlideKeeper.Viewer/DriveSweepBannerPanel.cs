using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace SlideKeeper.Viewer
{
    internal sealed class DriveSweepBannerPanel : Panel
    {
        private readonly Label _messageLabel;
        private readonly CapsuleButton _reviewButton;
        private Font _messageFont;
        private Font _buttonFont;
        private int _pendingCount;
        private bool _isOrganizing;

        public DriveSweepBannerPanel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            Visible = false;
            Dock = DockStyle.Top;
            BackColor = ColorHelper.PageBackground;

            _messageFont = FontManager.CreateFont(11f, FontStyle.Bold);
            _buttonFont = FontManager.CreateFont(10.5f, FontStyle.Bold);

            _messageLabel = new Label
            {
                AutoSize = false,
                BackColor = Color.Transparent,
                ForeColor = ColorHelper.InkBlack,
                Font = _messageFont,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = string.Empty
            };

            _reviewButton = new CapsuleButton
            {
                Text = "查看并确认",
                Font = _buttonFont,
                IsPill = ThemeManager.Current.UsePillGeometry,
                CornerRadiusLogical = ThemeManager.Current.RowButtonCornerRadiusLogical,
                MinHeightLogical = 34,
                HorizontalPaddingLogical = 14,
                BorderThicknessLogical = 0f,
                UnselectedBackColor = ColorHelper.AccentClay,
                UnselectedHoverBackColor = ColorHelper.AccentClayDark,
                UnselectedBorderColor = ColorHelper.AccentClay,
                UnselectedHoverBorderColor = ColorHelper.AccentClayDark,
                UnselectedForeColor = Color.White,
                UnselectedHoverForeColor = Color.White
            };
            _reviewButton.Click += OnReviewButtonClick;

            Controls.Add(_messageLabel);
            Controls.Add(_reviewButton);

            ApplyLayoutMetrics();
        }

        public event EventHandler ReviewClicked;

        public int PendingCount => _pendingCount;

        public bool IsOrganizing => _isOrganizing;

        public bool IsReviewButtonEnabled => _reviewButton.Enabled;

        public string BannerMessageText => _messageLabel.Text;

        public string ReviewButtonText => _reviewButton.Text;

        internal static bool ShouldShowBanner(SlideKeeper.Core.Models.AppConfig appConfig, SlideKeeper.Core.Models.DriveSweepPreviewDocument doc)
        {
            if (appConfig != null && appConfig.DriveSweepConfirmed)
            {
                return false;
            }

            return doc != null && !doc.Dismissed && doc.Items != null && doc.Items.Count > 0;
        }

        internal static string FormatBannerMessage(int pendingCount)
        {
            int count = Math.Max(0, pendingCount);
            if (count <= 0)
            {
                return string.Empty;
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "全盘扫描找到 {0} 份课件待确认",
                count);
        }

        public void SetPreviewCount(int count)
        {
            _pendingCount = Math.Max(0, count);
            if (_isOrganizing)
            {
                return;
            }

            if (_pendingCount <= 0)
            {
                _messageLabel.Text = string.Empty;
                Visible = false;
                return;
            }

            _messageLabel.Text = FormatBannerMessage(_pendingCount);
            Visible = true;
            ApplyLayoutMetrics();
            Invalidate();
        }

        public void SetOrganizingState(bool organizing)
        {
            _isOrganizing = organizing;
            if (organizing)
            {
                _reviewButton.Enabled = false;
                _reviewButton.Text = "正在整理…";
                _messageLabel.Text = "正在整理全盘课件，请稍候…";
                Visible = true;
            }
            else
            {
                _reviewButton.Enabled = true;
                _reviewButton.Text = "查看并确认";
                if (_pendingCount > 0)
                {
                    _messageLabel.Text = FormatBannerMessage(_pendingCount);
                    Visible = true;
                }
                else
                {
                    _messageLabel.Text = string.Empty;
                    Visible = false;
                }
            }

            ApplyLayoutMetrics();
            Invalidate();
        }

        public void ApplyLayoutMetrics()
        {
            float scale = DpiHelper.GetScale(this);
            Height = DpiHelper.Scale(scale, FontManager.ScaleLogical(56));
            LayoutChildren(scale);
        }

        public void RebuildFonts()
        {
            Font oldMsg = _messageFont;
            Font oldBtn = _buttonFont;
            _messageFont = FontManager.CreateFont(11f, FontStyle.Bold);
            _buttonFont = FontManager.CreateFont(10.5f, FontStyle.Bold);
            _messageLabel.Font = _messageFont;
            _reviewButton.Font = _buttonFont;
            oldMsg?.Dispose();
            oldBtn?.Dispose();
            ApplyLayoutMetrics();
        }

        public void RefreshTheme()
        {
            BackColor = ColorHelper.PageBackground;
            _messageLabel.ForeColor = ColorHelper.InkBlack;
            _reviewButton.UnselectedBackColor = ColorHelper.AccentClay;
            _reviewButton.UnselectedHoverBackColor = ColorHelper.AccentClayDark;
            _reviewButton.UnselectedBorderColor = ColorHelper.AccentClay;
            _reviewButton.UnselectedHoverBorderColor = ColorHelper.AccentClayDark;
            _reviewButton.Invalidate();
            Invalidate();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            LayoutChildren(DpiHelper.GetScale(this));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            float scale = DpiHelper.GetScale(this);
            Rectangle cardRect = GetCardRectangle(scale);
            if (cardRect.Width <= 4 || cardRect.Height <= 4)
            {
                return;
            }

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int radius = DpiHelper.Scale(scale, 12);
            using (GraphicsPath path = ColorHelper.CreateRoundedRectPath(cardRect, radius))
            using (var fillBrush = new SolidBrush(ColorHelper.AccentClayLight))
            using (var borderPen = new Pen(ColorHelper.AccentClay, Math.Max(1f, DpiHelper.Scale(scale, 2))))
            {
                e.Graphics.FillPath(fillBrush, path);
                e.Graphics.DrawPath(borderPen, path);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _reviewButton.Click -= OnReviewButtonClick;
                _messageFont?.Dispose();
                _buttonFont?.Dispose();
            }

            base.Dispose(disposing);
        }

        private Rectangle GetCardRectangle(float scale)
        {
            int outerPadX = DpiHelper.Scale(scale, FontManager.ScaleLogical(MainForm.OuterPaddingXLogical));
            int padV = DpiHelper.Scale(scale, 4);
            return new Rectangle(
                outerPadX,
                padV,
                Math.Max(0, Width - outerPadX * 2),
                Math.Max(0, Height - padV * 2));
        }

        private void LayoutChildren(float scale)
        {
            Rectangle cardRect = GetCardRectangle(scale);
            if (cardRect.Width <= 4 || cardRect.Height <= 4)
            {
                return;
            }

            int innerPadX = DpiHelper.Scale(scale, 16);
            _reviewButton.UpdateAutoMetrics();

            int btnW = _reviewButton.Width;
            int btnH = _reviewButton.Height;
            int btnX = cardRect.Right - innerPadX - btnW;
            int btnY = cardRect.Top + Math.Max(0, (cardRect.Height - btnH) / 2);
            _reviewButton.Location = new Point(Math.Max(cardRect.Left + innerPadX, btnX), btnY);

            int textX = cardRect.Left + innerPadX;
            int textW = Math.Max(60, _reviewButton.Left - DpiHelper.Scale(scale, 12) - textX);
            _messageLabel.SetBounds(textX, cardRect.Top + 2, textW, Math.Max(20, cardRect.Height - 4));
        }

        private void OnReviewButtonClick(object sender, EventArgs e)
        {
            ReviewClicked?.Invoke(this, EventArgs.Empty);
        }
    }
}
