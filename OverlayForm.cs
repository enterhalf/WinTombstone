using System;
using System.Drawing;
using System.Windows.Forms;

namespace AppFreezer
{
    public partial class OverlayForm : Form
    {
        private TargetApp _targetApp;
        private Action<TargetApp> _unfreezeCallback;
        private Bitmap _screenshot;

        public OverlayForm(TargetApp app, Bitmap screenshot, Action<TargetApp> unfreezeCallback)
        {
            InitializeComponent();
            _targetApp = app;
            _screenshot = screenshot;
            _unfreezeCallback = unfreezeCallback;

            this.DoubleBuffered = true;
            this.Cursor = Cursors.Hand; // 鼠标变成手型提示可点击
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

            // 2. 绘制 90% 透明遮罩 (模拟冰冻感，带一点蓝色调)
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(230, 200, 220, 255))) // 230 is approx 90% alpha
            {
                g.FillRectangle(brush, this.ClientRectangle);
            }

            // 3. 绘制右下角冻结标志 (这里简单画个雪花或文字，实际可用图片资源)
            string iconText = "❄";
            Font iconFont = new Font("Segoe UI Emoji", 24, FontStyle.Bold);
            SizeF size = g.MeasureString(iconText, iconFont);
            g.DrawString(iconText, iconFont, Brushes.Blue, this.Width - size.Width - 10, this.Height - size.Height - 10);

            // 4. 画个边框让它看起来像个窗口
            ControlPaint.DrawBorder(g, this.ClientRectangle, Color.LightBlue, ButtonBorderStyle.Solid);
        }

        // 点击解冻
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            _unfreezeCallback?.Invoke(_targetApp);
            this.Close();
        }
    }
}