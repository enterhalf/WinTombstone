using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace AppFreezer
{
    public partial class OverlayForm : Form
    {
        private readonly TargetApp _targetApp;
        private readonly Action<TargetApp> _unfreezeCallback;
        private readonly Bitmap _screenshot;

        public IntPtr OriginalWindowHandle { get; }

        private Point _dragStartPoint;
        private bool _isDragging;
        private bool _hasMoved;

        protected override bool ShowWithoutActivation => true;

        public OverlayForm(TargetApp app, Bitmap screenshot, IntPtr originalHwnd, Action<TargetApp> unfreezeCallback)
        {
            InitializeComponent();
            _targetApp = app;
            _screenshot = screenshot;
            OriginalWindowHandle = originalHwnd;
            _unfreezeCallback = unfreezeCallback;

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

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;

            // 绘制截图
            if (_screenshot != null)
                g.DrawImage(_screenshot, 0, 0, Width, Height);

            // 绘制半透明遮罩
            using (var brush = new SolidBrush(Color.FromArgb(230, 200, 220, 255))) // 90% 透明度 (约230 alpha)
            {
                g.FillRectangle(brush, ClientRectangle);
            }

            // 绘制冻结图标
            string iconText = "❄";
            using (var iconFont = new Font("Segoe UI Emoji", 24, FontStyle.Bold))
            {
                var size = g.MeasureString(iconText, iconFont);
                g.DrawString(iconText, iconFont, Brushes.Blue, Width - size.Width - 10, Height - size.Height - 10);
            }

            // 边框
            ControlPaint.DrawBorder(g, ClientRectangle, Color.LightBlue, ButtonBorderStyle.Solid);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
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
            if (_isDragging && e.Button == MouseButtons.Left)
            {
                int dx = e.X - _dragStartPoint.X;
                int dy = e.Y - _dragStartPoint.Y;

                // 设置防抖阈值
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
        }

        protected override void OnClick(EventArgs e)
        {
            // 如果发生了移动，则视为拖拽操作，不触发解冻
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