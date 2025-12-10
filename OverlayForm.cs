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
        private bool _isSettingClick; // 标记是否点击了设置区域

        // 设置区域的矩形范围
        private Rectangle _settingRect;
        private const int SETTING_WIDTH = 200;
        private const int SETTING_HEIGHT = 50;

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
            // 更新设置区域的位置（右下角）
            _settingRect = new Rectangle(Width - SETTING_WIDTH, Height - SETTING_HEIGHT, SETTING_WIDTH, SETTING_HEIGHT);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

            // 1. 绘制截图
            if (_screenshot != null)
                g.DrawImage(_screenshot, 0, 0, Width, Height);

            // 2. 绘制半透明遮罩
            using (var brush = new SolidBrush(Color.FromArgb(128, 200, 220, 255)))
            {
                g.FillRectangle(brush, ClientRectangle);
            }

            // 3. 绘制右下角的自动冻结设置
            // 更新矩形位置以防万一
            _settingRect = new Rectangle(Width - SETTING_WIDTH - 10, Height - SETTING_HEIGHT - 10, SETTING_WIDTH, SETTING_HEIGHT);

            string statusText = _targetApp.AutoFreeze ? "自动冻结 ON" : "自动冻结 OFF";
            Color snowColor = _targetApp.AutoFreeze ? Color.Navy : Color.LightBlue; // 深蓝 vs 浅蓝

            // 绘制文字
            using (var font = new Font("Segoe UI", 12, FontStyle.Bold))
            {
                Size textSize = TextRenderer.MeasureText(statusText, font);
                int textX = _settingRect.Right - 50 - textSize.Width; // 图标左侧
                int textY = _settingRect.Top + (_settingRect.Height - textSize.Height) / 2;

                // 绘制文字阴影以保证清晰度
                g.DrawString(statusText, font, Brushes.Black, textX + 1, textY + 1);
                g.DrawString(statusText, font, Brushes.White, textX, textY);
            }

            // 绘制雪花图标
            using (var iconFont = new Font("Segoe UI Emoji", 24, FontStyle.Regular))
            using (var brush = new SolidBrush(snowColor))
            {
                string icon = "❄";
                var iconSize = g.MeasureString(icon, iconFont);
                float iconX = _settingRect.Right - iconSize.Width;
                float iconY = _settingRect.Top + (_settingRect.Height - iconSize.Height) / 2;
                g.DrawString(icon, iconFont, brush, iconX, iconY);
            }

            // 边框
            ControlPaint.DrawBorder(g, ClientRectangle, Color.LightBlue, ButtonBorderStyle.Solid);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            // 检查是否点击在设置区域
            if (_settingRect.Contains(e.Location))
            {
                _isSettingClick = true;
                return; // 不开始拖拽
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

            // 如果在设置区域移动，不执行拖拽
            if (_settingRect.Contains(e.Location))
            {
                Cursor = Cursors.Hand; // 可以换个图标表示可点击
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

            // 处理设置区域的点击事件（在 MouseUp 触发切换）
            if (_isSettingClick && _settingRect.Contains(e.Location))
            {
                // 切换状态
                _targetApp.AutoFreeze = !_targetApp.AutoFreeze;

                // 保存设置
                _saveSettingsCallback?.Invoke();

                // 重绘界面显示新状态
                Invalidate();

                // 标记事件已处理，防止触发 Unfreeze
                _isSettingClick = true;
            }
        }

        protected override void OnClick(EventArgs e)
        {
            // 如果点击了设置区域，或者发生了窗口拖拽，则不执行解冻
            if (_isSettingClick)
            {
                _isSettingClick = false; // 重置标记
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
    }
}