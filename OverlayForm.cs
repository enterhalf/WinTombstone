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

        // 拖动相关的变量
        private Point _dragStartPoint;
        private bool _isDragging = false;
        private bool _hasMoved = false;

        public OverlayForm(TargetApp app, Bitmap screenshot, Action<TargetApp> unfreezeCallback)
        {
            InitializeComponent();
            _targetApp = app;
            _screenshot = screenshot;
            _unfreezeCallback = unfreezeCallback;

            this.DoubleBuffered = true;
            this.Cursor = Cursors.Hand; // 鼠标变成手型提示可点击

            // 任务3：设置窗口名称和图标保持一致
            this.Text = app.AppName;
            try
            {
                // 尝试从exe路径提取图标
                if (File.Exists(app.ExePath))
                {
                    var icon = Icon.ExtractAssociatedIcon(app.ExePath);
                    if (icon != null)
                    {
                        this.Icon = icon;
                    }
                }
            }
            catch { /* 忽略图标提取失败 */ }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;

            // 1. 绘制原程序截图
            if (_screenshot != null)
            {
                g.DrawImage(_screenshot, 0, 0, this.Width, this.Height);
            }

            // 2. 绘制 90% 透明遮罩
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(230, 200, 220, 255)))
            {
                g.FillRectangle(brush, this.ClientRectangle);
            }

            // 3. 绘制右下角冻结标志
            string iconText = "❄";
            Font iconFont = new Font("Segoe UI Emoji", 24, FontStyle.Bold);
            SizeF size = g.MeasureString(iconText, iconFont);
            g.DrawString(iconText, iconFont, Brushes.Blue, this.Width - size.Width - 10, this.Height - size.Height - 10);

            // 4. 画个边框
            ControlPaint.DrawBorder(g, this.ClientRectangle, Color.LightBlue, ButtonBorderStyle.Solid);
        }

        // 任务2：实现拖拽逻辑
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _dragStartPoint = e.Location;
                _isDragging = true;
                _hasMoved = false; // 重置移动标记
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_isDragging && e.Button == MouseButtons.Left)
            {
                // 计算位移
                int dx = e.X - _dragStartPoint.X;
                int dy = e.Y - _dragStartPoint.Y;

                // 防止微小抖动被判定为拖拽
                if (Math.Abs(dx) > 3 || Math.Abs(dy) > 3)
                {
                    // 更新窗口位置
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

        // 任务1 & 2：点击解冻，但如果是拖动则不解冻
        protected override void OnClick(EventArgs e)
        {
            // 如果发生了明显的移动，说明是拖拽操作，不触发解冻
            if (_hasMoved)
            {
                _hasMoved = false;
                return;
            }

            base.OnClick(e);
            _unfreezeCallback?.Invoke(_targetApp);
            this.Close();
        }
    }
}