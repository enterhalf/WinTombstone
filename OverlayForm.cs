using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace WinTombstone
{
    public partial class OverlayForm : Form
    {
        private TargetApp _targetApp;
        private readonly Action _unfreezeCallback;
        private readonly Bitmap? _screenshot;
        private BufferedGraphicsContext? _paintContext;
        private Bitmap? _scaledPreview;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool MotionEnabled { get; set; }
        internal bool Committed { get; private set; }
        internal Size? PreviewSize => _screenshot?.Size;

        private Point _dragStartPoint;
        private enum Gesture { None, Resume, Toggle, Drag }
        private Gesture _gesture;
        private Rectangle? _visibleFrame;
        private Rectangle Frame => _visibleFrame is { } visible ? Rectangle.Intersect(visible, ClientRectangle) : ClientRectangle;

        private readonly bool _blurred;
        private readonly string? _windowExePath;
        private string _appName = "";
        private Icon? _appIcon;
        private readonly Font _statusFont = new("Segoe UI", 10, FontStyle.Regular);

        protected override bool ShowWithoutActivation => true;

        // 淡出中若系统重建句柄，新句柄也必须从一开始就穿透输入。
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                if (IsFading) cp.ExStyle |= NativeHelper.OverlayFadeStyles;
                return cp;
            }
        }

        public OverlayForm(TargetApp app, Bitmap? screenshot, Action unfreezeCallback, bool blurred = false,
            string? windowExePath = null)
        {
            InitializeComponent();
            // 由 WinForms 在每次创建句柄时准备分层表面，默认完全不透明、正常接收输入。
            // 即使冻结时关闭了动效，之后开启也不必在可见窗口上临时切换分层。
            AllowTransparency = true;
            _targetApp = app;
            _windowExePath = string.IsNullOrWhiteSpace(windowExePath) ? null : windowExePath;
            _screenshot = screenshot;
            // 截图超时或最小化时也按本次冻结的预览模式显示角标。
            _blurred = blurred;
            _targetApp.PropertyChanged += TargetChanged;
            _unfreezeCallback = unfreezeCallback;

            // 不单独擦除背景，整帧由 OnPaint 一次提交。
            SetStyle(ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw |
                ControlStyles.StandardDoubleClick, true);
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
            // 共享窗口移交时只切换操作对象。未提供窗口路径的旧调用仍由所有者提供身份。
            if (_windowExePath == null) UpdateIdentity();
            Invalidate();
        }

        private void TargetChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TargetApp.State) && _targetApp.State is FreezeState.Automatic or FreezeState.Manual)
            {
                Committed = true;
                if (!_entryStarted) StartRim();
            }
            if (e.PropertyName == nameof(TargetApp.AutoFreeze) && ToggleBounds is { IsEmpty: false } toggle)
                Invalidate(toggle);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            bool userClosing = e.CloseReason == CloseReason.UserClosing;
            if (userClosing) e.Cancel = true;
            base.OnFormClosing(e);
            if (!userClosing || IsFading || IsDisposed) return;
            // 预备阶段不能把取消排到即将提交的隐藏请求之后。
            if (_targetApp.Busy) _unfreezeCallback();
            else BeginInvoke(_unfreezeCallback);
        }

        private void UpdateIdentity()
        {
            // 主程序保留白名单名称；子进程和关联程序取窗口自身的文件名及图标。
            string path = _windowExePath ?? _targetApp.ExePath;
            string? name = StringComparer.OrdinalIgnoreCase.Equals(path, _targetApp.ExePath) ? _targetApp.AppName?.Trim() : null;
            if (string.IsNullOrEmpty(name)) name = Path.GetFileNameWithoutExtension(path)?.Trim();
            _appName = string.IsNullOrEmpty(name) ? Localization.Get("FreezeState") : name;
            Text = _appName;
            Icon? next = null;
            try
            {
                if (File.Exists(path))
                    next = Icon.ExtractIcon(path, 0, LogicalToDeviceUnits(32)) ?? Icon.ExtractAssociatedIcon(path);
            }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning(ex.Message); }

            // 任务栏和两个角标共用同一个图标，系统后备图标不归我们释放。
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

        protected override void OnPaint(PaintEventArgs e)
        {
            var client = ClientRectangle;
            if (client.Width <= 0 || client.Height <= 0) return;

            // 私有上下文复用整窗 DIB，每次只借出绑定本次 WM_PAINT 的 Graphics。
            // PaintPreview 直接取 HDC，所以始终在原点重画完整底图，只在最后提交时由窗口 DC 裁剪。
            var context = _paintContext ??= new BufferedGraphicsContext { MaximumBuffer = client.Size };
            try
            {
                using var buffer = context.Allocate(e.Graphics, client);
                // 仅可播放的光界力首帧从零展开；系统禁动时首帧就显示完整静态折射。
                float progress = !_entryStarted && ShowRealm && CanAnimate ? 0 : _rimProgress;
                PaintOverlay(buffer.Graphics, progress);
                buffer.Render();
                if (!IsFading)
                {
                    _lastRealmProgress = ShowRealm ? progress : 0;
                    _lastFrostProgress = !ShowRealm && MotionEnabled ? progress : 1;
                }
            }
            finally
            {
                // 首次显示、收尾帧和静止重绘也走双缓冲，但不常驻整窗像素。
                if (!IsAnimating) ReleasePaintBuffers();
            }
        }

        protected override void OnClientSizeChanged(EventArgs e)
        {
            ReleasePaintBuffers();
            base.OnClientSizeChanged(e);
        }

        internal bool HasRenderCache => _paintContext != null || _scaledPreview != null || _radiance != null;

        private void ReleasePaintBuffers()
        {
            _radiance?.Dispose();
            _radiance = null;
            _paintContext?.Dispose();
            _paintContext = null;
            _scaledPreview?.Dispose();
            _scaledPreview = null;
        }

        private Bitmap PreviewForFrame(Bitmap image, Rectangle client)
        {
            if (!IsAnimating || image.Size == client.Size) return image;
            if (_scaledPreview != null) return _scaledPreview;

            // 模糊小图只放大一次。缓存不含边光和角标，每帧从干净的不透明底图开始。
            var scaled = new Bitmap(client.Width, client.Height, PixelFormat.Format32bppRgb);
            try
            {
                using (var g = Graphics.FromImage(scaled)) PreviewImage.Draw(g, image, client);
                return _scaledPreview = scaled;
            }
            catch { scaled.Dispose(); throw; }
        }

        internal void PaintOverlay(Graphics g, float progress)
        {
            var frame = Frame;
            if (frame.Width <= 0 || frame.Height <= 0) { g.Clear(BackColor); return; }
            if (_screenshot == null)
            {
                g.Clear(Color.FromArgb(20, 39, 73));
                if (frame.Height >= LogicalToDeviceUnits(148))
                {
                    TextRenderer.DrawText(g, _appName + "   ·   " + Localization.Get("FrozenBadge"), _statusFont, frame,
                        Color.AliceBlue, LabelFlags | TextFormatFlags.HorizontalCenter);
                }
            }
            else
            {
                var client = ClientRectangle;
                var image = PreviewForFrame(_screenshot, client);
                // 原生复制失败时 GDI+ 会混合透明像素，不能让它们透出旧帧。
                if (image.PixelFormat != PixelFormat.Format32bppRgb) g.Clear(BackColor);
                PreviewImage.Draw(g, image, client);
            }

            DrawRim(g, frame, progress);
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
                // 预备期间原窗仍在下面，拖动既不能露出原窗，也不能误当作单击。
                if (_targetApp.Busy) { _gesture = Gesture.None; return; }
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
