using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace WinTombstone
{
    public partial class OverlayForm : Form
    {
        private TargetApp _targetApp;
        private readonly Action _unfreezeCallback;
        private readonly Action _saveSettingsCallback;
        private readonly Bitmap? _screenshot;


        private Point _dragStartPoint;
        private bool _isDragging;
        private bool _hasMoved;
        private bool _isSettingClick;

        private Rectangle _settingRect;
        private const int SETTING_WIDTH = 200;
        private const int SETTING_HEIGHT = 50;

        private Icon? _appIcon;
        private readonly Font _statusFont = new Font("Segoe UI", 12, FontStyle.Bold);
        private readonly SolidBrush _overlayBrush = new SolidBrush(Color.FromArgb(128, 200, 220, 255));

        protected override bool ShowWithoutActivation => true;

        public OverlayForm(TargetApp app, Bitmap? screenshot, Action unfreezeCallback, Action saveSettingsCallback)
        {
            InitializeComponent();
            _targetApp = app;
            _screenshot = screenshot;
            _targetApp.PropertyChanged += TargetChanged;
            _unfreezeCallback = unfreezeCallback;
            _saveSettingsCallback = saveSettingsCallback;

            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            Text = app.AppName;

            TryLoadIcon(app.ExePath);
        }

        internal void ChangeOwner(TargetApp owner)
        {
            if (owner == _targetApp) return;
            _targetApp.PropertyChanged -= TargetChanged;
            _targetApp = owner;
            _targetApp.PropertyChanged += TargetChanged;
            Text = owner.AppName;
            Invalidate();
        }

        private void TargetChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(TargetApp.AutoFreeze)) return;
            Invalidate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                BeginInvoke(_unfreezeCallback);
            }
            base.OnFormClosing(e);
        }

        private void TryLoadIcon(string path)
        {
            try
            {
                if (File.Exists(path))
                    Icon = _appIcon = Icon.ExtractAssociatedIcon(path);
            }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning(ex.Message); }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            _settingRect = new Rectangle(Width - SETTING_WIDTH, Height - SETTING_HEIGHT, SETTING_WIDTH, SETTING_HEIGHT);
        }

        // 直接绘制到 WinForms 双缓冲区，不再常驻第二份全尺寸截图。
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

            g.Clear(Color.FromArgb(28, 48, 76));
            if (_screenshot != null)
                g.DrawImage(_screenshot, 0, 0, Width, Height);

            g.FillRectangle(_overlayBrush, 0, 0, Width, Height);

            _settingRect = new Rectangle(Width - SETTING_WIDTH - 10, Height - SETTING_HEIGHT - 10, SETTING_WIDTH, SETTING_HEIGHT);

            string statusText = Localization.Get(_targetApp.AutoFreeze ? "AutoOn" : "AutoOff");
            Color snowColor = _targetApp.AutoFreeze ? Color.Navy : Color.LightBlue;

            Size textSize = TextRenderer.MeasureText(statusText, _statusFont);
            int textX = _settingRect.Right - 50 - textSize.Width;
            int textY = _settingRect.Top + (_settingRect.Height - textSize.Height) / 2;

            g.DrawString(statusText, _statusFont, Brushes.Black, textX + 1, textY + 1);
            g.DrawString(statusText, _statusFont, Brushes.White, textX, textY);

            using (var pen = new Pen(snowColor, 2.5f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float snowSize = 18f;
                float iconX = _settingRect.Right - snowSize * 2;
                float iconY = _settingRect.Top + (_settingRect.Height - snowSize * 2) / 2;
                Snowflake.Draw(g, pen, iconX + snowSize, iconY + snowSize, snowSize);
            }

            ControlPaint.DrawBorder(g, new Rectangle(0, 0, Width, Height), Color.LightBlue, ButtonBorderStyle.Solid);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            _isSettingClick = _settingRect.Contains(e.Location);
            _dragStartPoint = e.Location;
            _hasMoved = false;
            _isDragging = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_isDragging || _isSettingClick || e.Button != MouseButtons.Left) return;
            int dx = e.X - _dragStartPoint.X, dy = e.Y - _dragStartPoint.Y;
            if (Math.Abs(dx) > 3 || Math.Abs(dy) > 3)
            {
                Location = new Point(Left + dx, Top + dy);
                _hasMoved = true;
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left || !_settingRect.Contains(e.Location)) return;
            _targetApp.AutoFreeze = !_targetApp.AutoFreeze;
            _saveSettingsCallback();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || !_isDragging) return;
            _isDragging = false;
            if (!_hasMoved && !_isSettingClick && !_settingRect.Contains(e.Location)) _unfreezeCallback();
        }
    }
}
