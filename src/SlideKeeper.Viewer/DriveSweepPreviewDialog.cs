using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    internal sealed class DriveSweepPreviewDialog : Form
    {
        private readonly DriveSweepPreviewDocument _previewDoc;
        private readonly List<DriveSweepPreviewEntry> _items;
        private readonly Label _titleLabel;
        private readonly Label _subtitleLabel;
        private readonly Label _summaryLabel;
        private readonly ListBox _listBox;
        private readonly CapsuleButton _laterButton;
        private readonly CapsuleButton _confirmButton;

        private readonly Font _titleFont;
        private readonly Font _subtitleFont;
        private readonly Font _summaryFont;
        private readonly Font _rowTitleFont;
        private readonly Font _rowPathFont;
        private readonly Font _badgeFont;
        private readonly Font _buttonFont;

        public DriveSweepPreviewDialog(DriveSweepPreviewDocument previewDoc)
        {
            _previewDoc = previewDoc;
            _items = previewDoc != null && previewDoc.Items != null
                ? new List<DriveSweepPreviewEntry>(previewDoc.Items)
                : new List<DriveSweepPreviewEntry>();

            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            KeyPreview = true;
            BackColor = ColorHelper.SurfaceBackground;

            _titleFont = FontManager.CreateHeadingFont(15.5f, FontStyle.Bold);
            _subtitleFont = FontManager.CreateFont(10.5f, FontStyle.Regular);
            _summaryFont = FontManager.CreateFont(10.5f, FontStyle.Bold);
            _rowTitleFont = FontManager.CreateFont(10.5f, FontStyle.Bold);
            _rowPathFont = FontManager.CreateFont(9.5f, FontStyle.Regular);
            _badgeFont = FontManager.CreateFont(9.5f, FontStyle.Bold);
            _buttonFont = FontManager.CreateFont(11f, FontStyle.Bold);

            _titleLabel = new Label
            {
                AutoSize = false,
                BackColor = Color.Transparent,
                ForeColor = ColorHelper.InkBlack,
                Font = _titleFont,
                Text = "全盘课件扫描确认",
                TextAlign = ContentAlignment.MiddleLeft
            };

            _subtitleLabel = new Label
            {
                AutoSize = false,
                BackColor = Color.Transparent,
                ForeColor = ColorHelper.SecondaryText,
                Font = _subtitleFont,
                Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "在非系统盘中找到 {0} 份学科明确的课件，确认后将按学科安全移入课件库",
                    _items.Count),
                TextAlign = ContentAlignment.MiddleLeft
            };

            SubjectSummaryText = BuildSubjectSummaryText(previewDoc);
            _summaryLabel = new Label
            {
                AutoSize = false,
                BackColor = Color.Transparent,
                ForeColor = ColorHelper.SubjectBadgeText,
                Font = _summaryFont,
                Text = SubjectSummaryText,
                TextAlign = ContentAlignment.MiddleLeft
            };

            _listBox = new ListBox
            {
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = ColorHelper.SurfaceBackground,
                DrawMode = DrawMode.OwnerDrawFixed,
                IntegralHeight = false,
                HorizontalScrollbar = false
            };
            _listBox.DrawItem += OnDrawPreviewItem;

            for (int i = 0; i < _items.Count; i++)
            {
                _listBox.Items.Add(_items[i]);
            }

            AppTheme theme = ThemeManager.Current;
            _laterButton = new CapsuleButton
            {
                Text = "暂不",
                Font = _buttonFont,
                IsPill = theme.UsePillGeometry,
                CornerRadiusLogical = theme.RowButtonCornerRadiusLogical,
                MinHeightLogical = 42,
                HorizontalPaddingLogical = 22,
                BorderThicknessLogical = 1.5f,
                UnselectedBackColor = ColorHelper.SurfaceBackground,
                UnselectedHoverBackColor = ColorHelper.SidebarBackground,
                UnselectedBorderColor = ColorHelper.BorderColor,
                UnselectedHoverBorderColor = ColorHelper.InkBlack,
                UnselectedForeColor = ColorHelper.InkBlack,
                UnselectedHoverForeColor = ColorHelper.InkBlack
            };
            _laterButton.Click += OnLaterClicked;

            _confirmButton = new CapsuleButton
            {
                Text = "确认搬运",
                Font = _buttonFont,
                IsPill = theme.UsePillGeometry,
                CornerRadiusLogical = theme.RowButtonCornerRadiusLogical,
                MinHeightLogical = 42,
                HorizontalPaddingLogical = 22,
                BorderThicknessLogical = 0f,
                UnselectedBackColor = theme.RowPlayButtonFill,
                UnselectedHoverBackColor = theme.RowPlayButtonHoverFill,
                UnselectedBorderColor = theme.RowPlayButtonFill,
                UnselectedHoverBorderColor = theme.RowPlayButtonHoverFill,
                UnselectedForeColor = theme.RowPlayButtonText,
                UnselectedHoverForeColor = theme.RowPlayButtonText
            };
            _confirmButton.Click += OnConfirmClicked;

            Controls.Add(_titleLabel);
            Controls.Add(_subtitleLabel);
            Controls.Add(_summaryLabel);
            Controls.Add(_listBox);
            Controls.Add(_laterButton);
            Controls.Add(_confirmButton);

            ApplyLayoutMetrics();
        }

        public string SubjectSummaryText { get; }

        public int CandidateCount => _items.Count;

        internal CapsuleButton ConfirmButton => _confirmButton;

        internal CapsuleButton LaterButton => _laterButton;

        public bool IsProcessing { get; private set; }

        public void SetProcessingState(bool processing)
        {
            IsProcessing = processing;
            _laterButton.Enabled = !processing;
            _confirmButton.Enabled = !processing;
            _confirmButton.Text = processing ? "正在整理…" : "确认搬运";
            ApplyLayoutMetrics();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                DialogResult = DialogResult.Cancel;
                Close();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var borderPen = new Pen(ColorHelper.BorderColor, 1.5f))
            {
                e.Graphics.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _listBox.DrawItem -= OnDrawPreviewItem;
                _laterButton.Click -= OnLaterClicked;
                _confirmButton.Click -= OnConfirmClicked;
                _titleFont?.Dispose();
                _subtitleFont?.Dispose();
                _summaryFont?.Dispose();
                _rowTitleFont?.Dispose();
                _rowPathFont?.Dispose();
                _badgeFont?.Dispose();
                _buttonFont?.Dispose();
            }

            base.Dispose(disposing);
        }

        private void ApplyLayoutMetrics()
        {
            float scale = DpiHelper.GetScale(this);
            int pad = DpiHelper.Scale(scale, FontManager.ScaleLogical(26));
            int cardW = DpiHelper.Scale(scale, FontManager.ScaleLogical(640));
            int listH = DpiHelper.Scale(scale, FontManager.ScaleLogical(280));
            int innerW = cardW - pad * 2;

            int y = pad;
            int titleH = TextRenderer.MeasureText("全盘课件扫描确认", _titleFont).Height + 4;
            _titleLabel.SetBounds(pad, y, innerW, titleH);
            y += titleH + DpiHelper.Scale(scale, 6);

            int subH = TextRenderer.MeasureText("在非系统盘中找到", _subtitleFont).Height + 4;
            _subtitleLabel.SetBounds(pad, y, innerW, subH);
            y += subH + DpiHelper.Scale(scale, 10);

            int sumH = TextRenderer.MeasureText("数学", _summaryFont).Height + 8;
            _summaryLabel.SetBounds(pad, y, innerW, sumH);
            y += sumH + DpiHelper.Scale(scale, 10);

            _listBox.ItemHeight = DpiHelper.Scale(scale, FontManager.ScaleLogical(52));
            _listBox.SetBounds(pad, y, innerW, listH);
            y += listH + DpiHelper.Scale(scale, 18);

            _laterButton.UpdateAutoMetrics();
            _confirmButton.UpdateAutoMetrics();

            int btnY = y;
            _confirmButton.Location = new Point(pad + innerW - _confirmButton.Width, btnY);
            _laterButton.Location = new Point(_confirmButton.Left - DpiHelper.Scale(scale, 12) - _laterButton.Width, btnY);

            int cardH = btnY + Math.Max(_confirmButton.Height, _laterButton.Height) + pad;
            ClientSize = new Size(cardW, cardH);
        }

        private void OnDrawPreviewItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _items.Count)
            {
                return;
            }

            DriveSweepPreviewEntry entry = _items[e.Index];
            float scale = DpiHelper.GetScale(this);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color bg = (e.State & DrawItemState.Selected) == DrawItemState.Selected
                ? ColorHelper.PageBackground
                : ColorHelper.SurfaceBackground;
            using (var bgBrush = new SolidBrush(bg))
            {
                g.FillRectangle(bgBrush, e.Bounds);
            }

            using (var divPen = new Pen(ColorHelper.BorderColor, 1f))
            {
                g.DrawLine(divPen, e.Bounds.Left + 8, e.Bounds.Bottom - 1, e.Bounds.Right - 8, e.Bounds.Bottom - 1);
            }

            if (entry == null)
            {
                return;
            }

            string subject = string.IsNullOrWhiteSpace(entry.Subject)
                ? ClassifierEngine.UnclassifiedSubject
                : entry.Subject.Trim();
            string fileName = Path.GetFileName(entry.SourcePath ?? string.Empty);
            string dirAndSize = string.Format(
                CultureInfo.InvariantCulture,
                "{0}  ·  {1}",
                FormatSize(entry.SizeBytes),
                entry.SourcePath ?? string.Empty);

            int padX = DpiHelper.Scale(scale, 12);
            Size badgeTextSize = TextRenderer.MeasureText(subject, _badgeFont, new Size(200, 40), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            int badgeW = badgeTextSize.Width + DpiHelper.Scale(scale, 16);
            int badgeH = Math.Max(22, badgeTextSize.Height + DpiHelper.Scale(scale, 6));
            int badgeY = e.Bounds.Top + DpiHelper.Scale(scale, 8);
            var badgeRect = new Rectangle(e.Bounds.Left + padX, badgeY, badgeW, badgeH);

            int badgeRadius = ThemeManager.Current.UsePillGeometry
                ? Math.Max(4, badgeRect.Height / 2)
                : DpiHelper.Scale(scale, ThemeManager.Current.BadgeCornerRadiusLogical);
            using (GraphicsPath badgePath = ColorHelper.CreateRoundedRectPath(badgeRect, badgeRadius))
            using (var badgeFill = new SolidBrush(ColorHelper.SubjectBadgeBackground))
            using (var badgeBorder = new Pen(ColorHelper.SubjectBadgeBorder, 1f))
            {
                g.FillPath(badgeFill, badgePath);
                if (ColorHelper.SubjectBadgeBorder.A > 0)
                {
                    g.DrawPath(badgeBorder, badgePath);
                }
            }

            TextRenderer.DrawText(
                g,
                subject,
                _badgeFont,
                badgeRect,
                ColorHelper.SubjectBadgeText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            int textX = badgeRect.Right + DpiHelper.Scale(scale, 10);
            int textW = Math.Max(80, e.Bounds.Right - padX - textX);
            var titleRect = new Rectangle(textX, badgeY - 1, textW, badgeH + 2);
            TextRenderer.DrawText(
                g,
                fileName,
                _rowTitleFont,
                titleRect,
                ColorHelper.InkBlack,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            int pathY = badgeRect.Bottom + DpiHelper.Scale(scale, 3);
            int pathH = Math.Max(14, e.Bounds.Bottom - pathY - 3);
            var pathRect = new Rectangle(e.Bounds.Left + padX, pathY, Math.Max(80, e.Bounds.Width - padX * 2), pathH);
            TextRenderer.DrawText(
                g,
                dirAndSize,
                _rowPathFont,
                pathRect,
                ColorHelper.SecondaryText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.PathEllipsis | TextFormatFlags.NoPadding);
        }

        private void OnLaterClicked(object sender, EventArgs e)
        {
            if (IsProcessing)
            {
                return;
            }

            DialogResult = DialogResult.Cancel;
            Close();
        }

        private void OnConfirmClicked(object sender, EventArgs e)
        {
            if (IsProcessing)
            {
                return;
            }

            SetProcessingState(true);
            DialogResult = DialogResult.OK;
            Close();
        }

        internal static string BuildSubjectSummaryText(DriveSweepPreviewDocument doc)
        {
            List<DriveSweepSubjectGroup> groups = DriveSweepPreviewManager.SummarizeBySubject(doc);
            if (groups.Count == 0)
            {
                return "暂无待归档学科统计";
            }

            var sb = new StringBuilder();
            for (int i = 0; i < groups.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append("  ·  ");
                }

                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "{0} × {1} ({2})",
                    groups[i].Subject,
                    groups[i].FileCount,
                    FormatSize(groups[i].TotalBytes));
            }

            return sb.ToString();
        }

        private static string FormatSize(long bytes)
        {
            if (bytes >= 1024L * 1024L)
            {
                return (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
            }

            if (bytes >= 1024L)
            {
                return Math.Max(1L, bytes / 1024L).ToString(CultureInfo.InvariantCulture) + " KB";
            }

            return Math.Max(0L, bytes).ToString(CultureInfo.InvariantCulture) + " B";
        }
    }
}
