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
        internal Size? PreviewSize => _screenshot?.Size;

        private Point _dragStartPoint;
        private bool _isDragging;
        private bool _hasMoved;
        private bool _isSettingClick;

        private Rectangle _settingRect;

        private Icon? _appIcon;
        private readonly Font _statusFont = new("Segoe UI", 10, FontStyle.Regular);

        protected override bool ShowWithoutActivation => true;

        public OverlayForm(TargetApp app, Bitmap? screenshot, Action unfreezeCallback, Action saveSettingsCallback)
        {
            InitializeComponent();
            _targetApp = app;
            _screenshot = screenshot;
            _targetApp.PropertyChanged += TargetChanged;
            _unfreezeCallback = unfreezeCallback;
            _saveSettingsCallback = saveSettingsCallback;

            // 背景由截图完整覆盖，不再另建与屏幕等大的双缓冲区。
            SetStyle(ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint, true);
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

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (_screenshot == null) g.Clear(Color.FromArgb(28, 48, 76));
            else PreviewImage.Draw(g, _screenshot, ClientRectangle);

            // 不再给整张原图蒙色，避免文字对比度下降。仅边框和角标标识冻结状态。
            ControlPaint.DrawBorder(g, ClientRectangle, Color.LightSkyBlue, ButtonBorderStyle.Solid);
            int Px(int value) => LogicalToDeviceUnits(value);
            int margin = Px(12), height = Px(38);
            string text = Localization.Get(_targetApp.AutoFreeze ? "AutoOn" : "AutoOff");
            int width = TextRenderer.MeasureText(g, text, _statusFont).Width + Px(52);
            if (ClientSize.Width < height + 2 * margin || ClientSize.Height < height + 2 * margin)
            {
                _settingRect = Rectangle.Empty;
                return;
            }
            if (ClientSize.Width < width + 2 * margin || ClientSize.Height < 2 * height)
            {
                // 小窗口只保留雪花，不能让设置区占满整个解冻热区。
                width = height;
                text = "";
            }
            _settingRect = new(ClientSize.Width - width - margin, ClientSize.Height - height - margin, width, height);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var background = new SolidBrush(Color.FromArgb(235, 17, 38, 61));
            g.FillRoundedRectangle(background, _settingRect, new Size(height / 2, height / 2));
            if (text.Length != 0)
            {
                var label = Rectangle.Inflate(_settingRect, -margin, 0);
                label.Width -= Px(25);
                TextRenderer.DrawText(g, text, _statusFont, label, Color.White,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine);
            }
            using var pen = new Pen(_targetApp.AutoFreeze ? Color.DeepSkyBlue : Color.LightCyan, 1.4f * DeviceDpi / 96f)
                { StartCap = LineCap.Round, EndCap = LineCap.Round };
            Snowflake.Draw(g, pen, _settingRect.Right - height / 2f, _settingRect.Top + height / 2f, Px(11));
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
