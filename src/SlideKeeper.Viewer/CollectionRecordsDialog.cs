using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using SlideKeeper.Core;

namespace SlideKeeper.Viewer
{
    internal sealed class CollectionRecordsDialog : Form
    {
        private readonly Label _titleLabel;
        private readonly Label _descriptionLabel;
        private readonly Label _emptyLabel;
        private readonly ListBox _recordsList;
        private readonly CapsuleButton _closeButton;
        private readonly ToolTip _recordToolTip;
        private readonly Font _titleFont;
        private readonly Font _fileFont;
        private readonly Font _detailsFont;
        private readonly Font _buttonFont;
        private int _hoverIndex = -1;

        public CollectionRecordsDialog()
        {
            CollectionSnapshot snapshot = CollectionStatus.Snapshot();

            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = ColorHelper.SurfaceBackground;
            Text = "收集记录";

            _titleFont = FontManager.CreateHeadingFont(20F, FontStyle.Bold);
            _fileFont = FontManager.CreateFont(14F, FontStyle.Bold);
            _detailsFont = FontManager.CreateFont(12F);
            _buttonFont = FontManager.CreateFont(20F, FontStyle.Bold);

            _titleLabel = new Label
            {
                Text = Text,
                Font = _titleFont,
                ForeColor = ColorHelper.PrimaryText,
                UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _descriptionLabel = new Label
            {
                Text = "本次运行的最近 100 条记录 · 最新在上",
                Font = _detailsFont,
                ForeColor = ColorHelper.SecondaryText,
                UseMnemonic = false,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _recordsList = new ListBox
            {
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = ColorHelper.PageBackground,
                ForeColor = ColorHelper.PrimaryText,
                Font = _fileFont,
                DrawMode = DrawMode.OwnerDrawFixed,
                IntegralHeight = false,
                AccessibleName = "最近收集记录"
            };

            foreach (CollectionRecord record in snapshot.Records)
            {
                string fileName = string.IsNullOrWhiteSpace(record.FileName) ? "（未注明文件名）" : record.FileName;
                string details = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:yyyy-MM-dd HH:mm:ss}  ·  {1}  ·  {2}",
                    record.Time,
                    record.Source,
                    record.Status);
                _recordsList.Items.Add(fileName + "\n" + details);
            }
            _recordsList.DrawItem += OnDrawRecord;
            _recordsList.MouseMove += OnRecordMouseMove;
            _recordsList.MouseLeave += OnRecordMouseLeave;
            _recordToolTip = new ToolTip { AutoPopDelay = 10000 };

            _emptyLabel = new Label
            {
                Text = "本次运行暂无收集记录",
                Font = _detailsFont,
                ForeColor = ColorHelper.SecondaryText,
                BackColor = ColorHelper.PageBackground,
                TextAlign = ContentAlignment.MiddleCenter,
                Visible = _recordsList.Items.Count == 0,
                UseMnemonic = false
            };

            _closeButton = new CapsuleButton
            {
                Text = "完成",
                Font = _buttonFont,
                IsPill = ThemeManager.Current.UsePillGeometry,
                CornerRadiusLogical = ThemeManager.Current.RowButtonCornerRadiusLogical,
                MinHeightLogical = 56,
                BorderThicknessLogical = 0f,
                IsSelected = true,
                SelectedBackColor = ColorHelper.AccentClay,
                SelectedHoverBackColor = ColorHelper.AccentClayDark,
                SelectedForeColor = Color.White,
                DialogResult = DialogResult.OK
            };
            AcceptButton = _closeButton;
            CancelButton = _closeButton;

            Controls.Add(_titleLabel);
            Controls.Add(_descriptionLabel);
            Controls.Add(_recordsList);
            Controls.Add(_emptyLabel);
            Controls.Add(_closeButton);
            _emptyLabel.BringToFront();

            ApplyLayoutMetrics();
        }

        internal static string FormatStatus(CollectionSnapshot snapshot)
        {
            if (snapshot.Paused) return "自动收集已暂停";
            if (snapshot.Pending > 0 && snapshot.Waiting > 0) return "收集中 · 有待重试";
            if (snapshot.Pending > 0) return "正在自动收集";
            if (snapshot.Waiting > 0) return "自动收集 · 等待重试";
            return "自动收集 · 查看记录";
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyLayoutMetrics();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(ColorHelper.BorderColor, 1.5F))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        private void ApplyLayoutMetrics()
        {
            float scale = DpiHelper.GetScale(this);
            int pad = DpiHelper.Scale(scale, FontManager.ScaleLogical(26));
            int gap = DpiHelper.Scale(scale, FontManager.ScaleLogical(10));
            Rectangle workingArea = Owner != null ? Screen.FromControl(Owner).WorkingArea : Screen.FromPoint(Cursor.Position).WorkingArea;
            int cardWidth = Math.Min(DpiHelper.Scale(scale, FontManager.ScaleLogical(680)), workingArea.Width - gap * 2);
            int innerW = cardWidth - pad * 2;
            int titleH = TextRenderer.MeasureText(_titleLabel.Text, _titleFont).Height + gap / 2;
            int descriptionH = TextRenderer.MeasureText(_descriptionLabel.Text, _detailsFont).Height + gap / 2;
            int fileH = TextRenderer.MeasureText("课件名称", _fileFont).Height;
            int detailsH = TextRenderer.MeasureText("收集记录", _detailsFont).Height;
            int itemHeight = fileH + detailsH + gap * 2;
            _recordsList.ItemHeight = itemHeight;
            _closeButton.UpdateAutoMetrics();

            int y = pad;
            _titleLabel.SetBounds(pad, y, innerW, titleH);
            y += titleH;
            _descriptionLabel.SetBounds(pad, y, innerW, descriptionH);
            y += descriptionH + gap;

            int availableListH = workingArea.Height - gap * 2 - y - gap - _closeButton.Height - pad;
            int listH = Math.Min(DpiHelper.Scale(scale, FontManager.ScaleLogical(340)), Math.Max(itemHeight, availableListH));
            _recordsList.SetBounds(pad, y, innerW, listH);
            _emptyLabel.SetBounds(pad + 2, y + 2, innerW - 4, listH - 4);
            y += listH + gap;
            _closeButton.ApplyUnifiedSize(innerW, _closeButton.Height);
            _closeButton.SetBounds(pad, y, innerW, _closeButton.Height);
            ClientSize = new Size(cardWidth, _closeButton.Bottom + pad);
        }

        private void OnDrawRecord(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _recordsList.Items.Count) return;

            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var brush = new SolidBrush(selected ? ColorHelper.AccentClayLight : ColorHelper.PageBackground))
            using (var pen = new Pen(ColorHelper.BorderColor))
            {
                e.Graphics.FillRectangle(brush, e.Bounds);
                e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            }

            string text = (string)_recordsList.Items[e.Index];
            int separator = text.IndexOf('\n');
            int padX = DpiHelper.Scale(this, 12);
            int halfH = e.Bounds.Height / 2;
            int textW = Math.Max(1, e.Bounds.Width - padX * 2);
            var nameBounds = new Rectangle(e.Bounds.Left + padX, e.Bounds.Top, textW, halfH);
            var detailsBounds = new Rectangle(e.Bounds.Left + padX, e.Bounds.Top + halfH, textW, e.Bounds.Height - halfH);
            const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis
                | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(e.Graphics, text.Substring(0, separator), _fileFont, nameBounds, ColorHelper.PrimaryText, flags);
            TextRenderer.DrawText(e.Graphics, text.Substring(separator + 1), _detailsFont, detailsBounds, ColorHelper.SecondaryText, flags);
            e.DrawFocusRectangle();
        }

        private void OnRecordMouseMove(object sender, MouseEventArgs e)
        {
            int index = _recordsList.IndexFromPoint(e.Location);
            if (index == _hoverIndex) return;
            _hoverIndex = index;
            _recordToolTip.SetToolTip(_recordsList, index >= 0 ? (string)_recordsList.Items[index] : string.Empty);
        }

        private void OnRecordMouseLeave(object sender, EventArgs e)
        {
            _hoverIndex = -1;
            _recordToolTip.SetToolTip(_recordsList, string.Empty);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _recordsList.DrawItem -= OnDrawRecord;
                _recordsList.MouseMove -= OnRecordMouseMove;
                _recordsList.MouseLeave -= OnRecordMouseLeave;
                _recordToolTip.Dispose();
                _titleFont.Dispose();
                _fileFont.Dispose();
                _detailsFont.Dispose();
                _buttonFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
