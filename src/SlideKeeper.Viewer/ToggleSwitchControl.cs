// 自定义圆角矩形开关控件（v1.5.3 暖纸课堂）：关闭态暖灰轨 #D8D2C2、开启态陶土橙轨 #C96442，方角带小圆角白色滑块带柔阴影
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SlideKeeper.Viewer
{
    internal sealed class ToggleSwitchControl : Control
    {
        private const int LogicalWidth = 68;
        private const int LogicalHeight = 38;
        public const int TrackCornerRadiusLogical = 10;
        public const int KnobCornerRadiusLogical = 7;

        private bool _checked;
        private bool _isHovered;
        private Color _onColor = ColorHelper.AccentClay;
        private Color _offColor = ColorHelper.SwitchOffTrack;

        public event EventHandler CheckedChanged;

        public ToggleSwitchControl()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);
            SetStyle(ControlStyles.StandardDoubleClick, false);

            Cursor = Cursors.Hand;
            TabStop = true;
            BackColor = ColorHelper.PageBackground;
            UpdateMetrics();
        }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    Invalidate();
                }
            }
        }

        public Color OnColor
        {
            get { return _onColor; }
            set
            {
                _onColor = value;
                Invalidate();
            }
        }

        public Color OffColor
        {
            get { return _offColor; }
            set
            {
                _offColor = value;
                Invalidate();
            }
        }

        public void UpdateMetrics()
        {
            float scale = DpiHelper.GetScale(this);
            int w = DpiHelper.Scale(scale, FontManager.ScaleLogical(LogicalWidth));
            int h = DpiHelper.Scale(scale, FontManager.ScaleLogical(LogicalHeight));
            MinimumSize = new Size(w, h);
            Size = new Size(w, h);
            Invalidate();
        }

        public void Toggle()
        {
            _checked = !_checked;
            Invalidate();
            EventHandler handler = CheckedChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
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
            Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Toggle();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e != null && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                Toggle();
                e.Handled = true;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color hostBack = Parent != null ? Parent.BackColor : ColorHelper.PageBackground;
            g.Clear(hostBack);

            float scale = DpiHelper.GetScale(this);
            AppTheme theme = ThemeManager.Current;
            var trackRect = new Rectangle(1, 1, Math.Max(4, Width - 3), Math.Max(4, Height - 3));
            int trackRadius = theme.UsePillGeometry
                ? Math.Max(4, trackRect.Height / 2)
                : DpiHelper.Scale(scale, theme.SwitchTrackCornerRadiusLogical);

            Color trackColor = _checked ? _onColor : _offColor;
            if (_isHovered)
            {
                trackColor = _checked
                    ? ColorHelper.AdjustBrightness(trackColor, 0.94f)
                    : ColorHelper.Blend(trackColor, ColorHelper.InkBlack, 0.08f);
            }

            using (GraphicsPath trackPath = ColorHelper.CreateRoundedRectPath(trackRect, trackRadius))
            using (var trackBrush = new SolidBrush(trackColor))
            {
                g.FillPath(trackBrush, trackPath);
            }

            int pad = Math.Max(3, DpiHelper.Scale(scale, 4));
            int knobSize = Math.Max(8, trackRect.Height - pad * 2);
            int knobRadius = theme.UsePillGeometry
                ? Math.Max(3, knobSize / 2)
                : DpiHelper.Scale(scale, theme.SwitchKnobCornerRadiusLogical);
            int knobX = _checked
                ? trackRect.Right - pad - knobSize
                : trackRect.X + pad;
            int knobY = trackRect.Y + (trackRect.Height - knobSize) / 2;

            var shadowRect = new Rectangle(knobX, knobY + Math.Max(1, DpiHelper.Scale(scale, 1)), knobSize, knobSize);
            using (GraphicsPath shadowPath = ColorHelper.CreateRoundedRectPath(shadowRect, knobRadius))
            using (var shadowBrush = new SolidBrush(Color.FromArgb(42, 31, 30, 27)))
            {
                g.FillPath(shadowBrush, shadowPath);
            }

            var knobRect = new Rectangle(knobX, knobY, knobSize, knobSize);
            using (GraphicsPath knobPath = ColorHelper.CreateRoundedRectPath(knobRect, knobRadius))
            using (var knobBrush = new SolidBrush(ColorHelper.SurfaceBackground))
            {
                g.FillPath(knobBrush, knobPath);
            }
        }
    }
}
