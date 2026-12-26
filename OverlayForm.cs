using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace WinTombstone
{
    public partial class OverlayForm : Form
    {
        private TargetApp _targetApp;
        private readonly Action _unfreezeCallback;
        private readonly Bitmap? _screenshot;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool MotionEnabled { get; set; }
        internal bool Committed { get; private set; }
        internal Size? PreviewSize => _screenshot?.Size;

        private Point _dragStartPoint;
        private enum Gesture { None, Resume, Toggle, Drag }
        private Gesture _gesture;
        private Rectangle? _visibleFrame;
        private Rectangle Frame => _visibleFrame ?? ClientRectangle;

        private readonly bool _blurred;
        private Icon? _appIcon;
        private readonly Font _statusFont = new("Segoe UI", 10, FontStyle.Regular);

        protected override bool ShowWithoutActivation => true;

        public OverlayForm(TargetApp app, Bitmap? screenshot, Action unfreezeCallback, bool blurred = false)
        {
            InitializeComponent();
            _targetApp = app;
            _screenshot = screenshot;
            _blurred = blurred && screenshot != null;
            _targetApp.PropertyChanged += TargetChanged;
            _unfreezeCallback = unfreezeCallback;

            // 背景由截图完整覆盖，不再另建与屏幕等大的双缓冲区。
            SetStyle(ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint | ControlStyles.StandardDoubleClick, true);
            Cursor = Cursors.Hand;
            UpdateIdentity();
        }

        internal void ChangeOwner(TargetApp owner)
        {
            if (owner == _targetApp) return;
            _targetApp.PropertyChanged -= TargetChanged;
            _targetApp = owner;
            _targetApp.PropertyChanged += TargetChanged;
            _gesture = Gesture.None;
            UpdateIdentity();
            Invalidate();
        }

        private void TargetChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TargetApp.State) && _targetApp.State is FreezeState.Automatic or FreezeState.Manual)
            {
                Committed = true;
                StartRim();
            }
            if (e.PropertyName != nameof(TargetApp.AutoFreeze)) return;
            Invalidate(ToggleBounds);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                if (!IsFading) BeginInvoke(_unfreezeCallback);
            }
            base.OnFormClosing(e);
        }

        private void UpdateIdentity()
        {
            string path = _targetApp.ExePath;
            Text = string.IsNullOrWhiteSpace(_targetApp.AppName) ? Path.GetFileNameWithoutExtension(path) : _targetApp.AppName;
            Icon? next = null;
            try
            {
                if (File.Exists(path)) next = Icon.ExtractAssociatedIcon(path);
            }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning(ex.Message); }

            // 任务栏和两个角标共用同一个图标。仅在更换所有者时提取，系统后备图标不归我们释放。
            Icon = next ?? SystemIcons.Application;
            _appIcon?.Dispose();
            _appIcon = next;
        }

        // 最大化窗口的 GetWindowRect 往往比工作区大一圈。只移动描边和角标，
        // 保留截图与原窗口的像素对应，不改变恢复时的位置和尺寸。
        internal void SetMaximizedFrame(Rectangle workArea)
        {
            var frame = Rectangle.Intersect(Bounds, workArea);
            if (frame.Width <= 0 || frame.Height <= 0) return;
            frame.Offset(-Left, -Top);
            _visibleFrame = frame;
        }

        protected override void OnPaint(PaintEventArgs e) => PaintOverlay(e.Graphics, _rimProgress);

        internal void PaintOverlay(Graphics g, float progress)
        {
            var frame = Frame;
            if (frame.Width <= 0 || frame.Height <= 0) return;
            if (_screenshot == null)
            {
                g.Clear(Color.FromArgb(20, 39, 73));
                if (ClientSize.Height >= LogicalToDeviceUnits(148))
                {
                    var center = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
                    TextRenderer.DrawText(g, Text + "   ·   " + Localization.Get("FrozenBadge"), _statusFont, center,
                        Color.AliceBlue, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }
            else PreviewImage.Draw(g, _screenshot, ClientRectangle);

            FrostRim.Draw(g, frame, DeviceDpi, progress, IsFading);
            PaintBadges(g);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            // 第一次抬起已执行单击，忽略双击的第二次按下以免再次反转。
            if (e.Button != MouseButtons.Left || e.Clicks > 1 || IsFading) return;
            _gesture = ToggleBounds.Contains(e.Location) ? Gesture.Toggle : Gesture.Resume;
            _dragStartPoint = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_gesture == Gesture.None || e.Button != MouseButtons.Left) return;
            if (_gesture == Gesture.Toggle)
            {
                if (!ToggleBounds.Contains(e.Location)) _gesture = Gesture.None;
                return;
            }
            int dx = e.X - _dragStartPoint.X, dy = e.Y - _dragStartPoint.Y;
            int threshold = LogicalToDeviceUnits(3);
            if (_gesture == Gesture.Drag || Math.Abs(dx) > threshold || Math.Abs(dy) > threshold)
            {
                _gesture = Gesture.Drag;
                Location = new Point(Left + dx, Top + dy);
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) _gesture = Gesture.None;
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            var action = _gesture;
            _gesture = Gesture.None;
            if (IsFading || !ClientRectangle.Contains(e.Location)) return;
            // 托盘统一订阅 TargetApp 变更，保存设置并同步主界面。
            if (ToggleBounds.Contains(e.Location))
            {
                if (action == Gesture.Toggle) _targetApp.AutoFreeze = !_targetApp.AutoFreeze;
            }
            else if (action == Gesture.Resume) _unfreezeCallback();
        }
    }
}
