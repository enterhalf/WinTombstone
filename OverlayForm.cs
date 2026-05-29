using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace WinTombstone
{
    public partial class OverlayForm : Form
    {
        private readonly TargetApp _targetApp;
        private readonly Action<TargetApp> _unfreezeCallback;
        private readonly Action _saveSettingsCallback;
        private readonly Bitmap _screenshot;

        public IntPtr OriginalWindowHandle { get; }

        private Point _dragStartPoint;
        private bool _isDragging;
        private bool _hasMoved;
        private bool _isSettingClick;

        private Rectangle _settingRect;
        private const int SETTING_WIDTH = 200;
        private const int SETTING_HEIGHT = 50;

        private Bitmap _cachedOverlay;
        private readonly Font _statusFont = new Font("Segoe UI", 12, FontStyle.Bold);
        private readonly SolidBrush _overlayBrush = new SolidBrush(Color.FromArgb(128, 200, 220, 255));
        private bool _cacheDirty = true;

        protected override bool ShowWithoutActivation => true;

        public OverlayForm(TargetApp app, Bitmap screenshot, IntPtr originalHwnd, Action<TargetApp> unfreezeCallback, Action saveSettingsCallback)
        {
            InitializeComponent();
            _targetApp = app;
            _screenshot = screenshot;
            OriginalWindowHandle = originalHwnd;
            _unfreezeCallback = unfreezeCallback;
            _saveSettingsCallback = saveSettingsCallback;

            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            Text = app.AppName;

            TryLoadIcon(app.ExePath);
        }

        private void TryLoadIcon(string path)
        {
            try
            {
                if (File.Exists(path))
                    Icon = Icon.ExtractAssociatedIcon(path);
            }
            catch { }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            _settingRect = new Rectangle(Width - SETTING_WIDTH, Height - SETTING_HEIGHT, SETTING_WIDTH, SETTING_HEIGHT);
            _cacheDirty = true;
        }

        private void RebuildCache()
        {
            if (Width <= 0 || Height <= 0) return;

            _cachedOverlay?.Dispose();
            _cachedOverlay = new Bitmap(Width, Height);

            using (var g = Graphics.FromImage(_cachedOverlay))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

                if (_screenshot != null)
                    g.DrawImage(_screenshot, 0, 0, Width, Height);

                g.FillRectangle(_overlayBrush, 0, 0, Width, Height);

                _settingRect = new Rectangle(Width - SETTING_WIDTH - 10, Height - SETTING_HEIGHT - 10, SETTING_WIDTH, SETTING_HEIGHT);

                string statusText = _targetApp.AutoFreeze ? "自动冻结 ON" : "自动冻结 OFF";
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
                    DrawSnowflake(g, pen, iconX + snowSize, iconY + snowSize, snowSize);
                }

                ControlPaint.DrawBorder(g, new Rectangle(0, 0, Width, Height), Color.LightBlue, ButtonBorderStyle.Solid);
            }
            _cacheDirty = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_cacheDirty || _cachedOverlay == null)
                RebuildCache();

            if (_cachedOverlay != null)
                e.Graphics.DrawImageUnscaled(_cachedOverlay, 0, 0);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            if (_settingRect.Contains(e.Location))
            {
                _isSettingClick = true;
                return;
            }
            else
            {
                _isSettingClick = false;
            }

            if (e.Button == MouseButtons.Left)
            {
                _dragStartPoint = e.Location;
                _isDragging = true;
                _hasMoved = false;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (_settingRect.Contains(e.Location))
            {
                Cursor = Cursors.Hand;
            }

            if (_isDragging && e.Button == MouseButtons.Left && !_isSettingClick)
            {
                int dx = e.X - _dragStartPoint.X;
                int dy = e.Y - _dragStartPoint.Y;

                if (Math.Abs(dx) > 3 || Math.Abs(dy) > 3)
                {
                    Location = new Point(Left + dx, Top + dy);
                    _hasMoved = true;
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _isDragging = false;

            if (_isSettingClick && _settingRect.Contains(e.Location))
            {
                _targetApp.AutoFreeze = !_targetApp.AutoFreeze;
                _saveSettingsCallback?.Invoke();
                _cacheDirty = true;
                Invalidate();
                _isSettingClick = true;
            }
        }

        protected override void OnClick(EventArgs e)
        {
            if (_isSettingClick)
            {
                _isSettingClick = false;
                return;
            }

            if (_hasMoved)
            {
                _hasMoved = false;
                return;
            }

            base.OnClick(e);
            _unfreezeCallback?.Invoke(_targetApp);
        }

        private static void DrawSnowflake(Graphics g, Pen pen, float cx, float cy, float radius)
        {
            const int arms = 6;
            float branchAngle = (float)(Math.PI / 4);
            float branchStart = 0.45f;
            float branchEnd = 0.75f;
            float branchLen = radius * 0.38f;

            for (int i = 0; i < arms; i++)
            {
                float angle = (float)(i * Math.PI * 2 / arms - Math.PI / 2);
                float dx = (float)Math.Cos(angle);
                float dy = (float)Math.Sin(angle);

                float ex = cx + dx * radius;
                float ey = cy + dy * radius;
                g.DrawLine(pen, cx, cy, ex, ey);

                for (int s = -1; s <= 1; s += 2)
                {
                    float bAngle = angle + branchAngle * s;
                    float bdx = (float)Math.Cos(bAngle);
                    float bdy = (float)Math.Sin(bAngle);

                    float bx1 = cx + dx * radius * branchStart;
                    float by1 = cy + dy * radius * branchStart;
                    g.DrawLine(pen, bx1, by1, bx1 + bdx * branchLen, by1 + bdy * branchLen);

                    float bx2 = cx + dx * radius * branchEnd;
                    float by2 = cy + dy * radius * branchEnd;
                    g.DrawLine(pen, bx2, by2, bx2 + bdx * branchLen * 0.7f, by2 + bdy * branchLen * 0.7f);
                }
            }
        }
    }
}