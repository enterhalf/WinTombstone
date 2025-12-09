using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace AppFreezer
{
    public partial class OverlayForm : Form
    {
        private TargetApp _targetApp;
        private Action<TargetApp> _unfreezeCallback;
        private Bitmap _screenshot;

        // 每个 Overlay 对应一个具体的原始窗口句柄
        public IntPtr OriginalWindowHandle { get; private set; }

        private Point _dragStartPoint;
        private bool _isDragging = false;
        private bool _hasMoved = false;

        // --- 核心修改：确保窗口显示时不抢夺焦点 ---
        protected override bool ShowWithoutActivation => true;

        public OverlayForm(TargetApp app, Bitmap screenshot, IntPtr originalHwnd, Action<TargetApp> unfreezeCallback)
        {
            InitializeComponent();
            _targetApp = app;
            _screenshot = screenshot;
            OriginalWindowHandle = originalHwnd;
            _unfreezeCallback = unfreezeCallback;

            this.DoubleBuffered = true;
            this.Cursor = Cursors.Hand;
            this.Text = app.AppName; // 保持任务栏名称一致

            try
            {
                if (File.Exists(app.ExePath))
                {
                    var icon = Icon.ExtractAssociatedIcon(app.ExePath);
                    if (icon != null) this.Icon = icon;
                }
            }
            catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;

            if (_screenshot != null)
            {
                g.DrawImage(_screenshot, 0, 0, this.Width, this.Height);
            }

            using (SolidBrush brush = new SolidBrush(Color.FromArgb(128, 200, 220, 255)))
            {
                g.FillRectangle(brush, this.ClientRectangle);
            }

            string iconText = "❄";
            Font iconFont = new Font("Segoe UI Emoji", 24, FontStyle.Bold);
            SizeF size = g.MeasureString(iconText, iconFont);
            g.DrawString(iconText, iconFont, Brushes.Blue, this.Width - size.Width - 10, this.Height - size.Height - 10);

            ControlPaint.DrawBorder(g, this.ClientRectangle, Color.LightBlue, ButtonBorderStyle.Solid);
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

                if (Math.Abs(dx) > 3 || Math.Abs(dy) > 3)
                {
                    this.Location = new Point(this.Left + dx, this.Top + dy);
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
            if (_hasMoved)
            {
                _hasMoved = false;
                return;
            }

            base.OnClick(e);
            // 点击任何一个遮罩，触发整个App的解冻
            _unfreezeCallback?.Invoke(_targetApp);
        }
    }
}