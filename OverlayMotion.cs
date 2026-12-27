using System.Diagnostics;

namespace WinTombstone;

public partial class OverlayForm
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string AnimationStyle { get; set; } = AnimationStyles.LightRealm;

    private System.Windows.Forms.Timer? _motionTimer;
    private RadiantRim? _radiance;
    private long _started;
    private int _durationMs;
    private bool _entryStarted;
    private const int BlurEntryMs = 330;
    private const int ShowTimeoutMs = 600;
    private nint _entryHandle;
    private byte _entryAlpha = 255;
    private long _opaqueAt;
    private float _rimProgress = 1;
    private float _lastRealmProgress;
    private float _lastFrostProgress = 1;
    private bool _motionSuppressed;
    private nint _resumedWindow;
    private int _resumedPid;
    private bool _activateOnFinish;
    internal bool OriginalShown { get; private set; }
    internal bool IsAnimating => _motionTimer != null;
    internal bool IsFading => _resumedWindow != 0;
    internal bool CanFade => Committed && IsHandleCreated && CanAnimate;
    private double ElapsedMs => Stopwatch.GetElapsedTime(_started).TotalMilliseconds;
    private bool SameOriginal => NativeHelper.GetWindowThreadProcessId(_resumedWindow, out uint pid) != 0 && pid == _resumedPid;

    // 系统禁动或动效中止时保留静态折射；用户选「关闭」才退回普通蓝边。
    private bool ShowRealm => AnimationStyle == AnimationStyles.LightRealm && (MotionEnabled || _motionSuppressed);

    internal void ApplyMotion(Preferences settings, bool systemMotion)
    {
        bool animate = settings.MotionAllowed(systemMotion);
        if (IsFading)
        {
            if (!animate) Dispose();
            return; // 解冻沿用开始消散时的材质。
        }
        if (TransitionPending && (!animate || settings.AnimationStyle != AnimationStyle)) FinishTransition();
        AnimationStyle = settings.AnimationStyle;
        MotionEnabled = animate;
        _motionSuppressed = settings.EnableAnimations && !animate;
        Invalidate();
    }

    private int RimDepth(Rectangle frame) => AnimationStyle == AnimationStyles.LightRealm
        ? RadiantRim.Depth(frame, DeviceDpi) : FrostRim.Depth(frame, DeviceDpi);

    private bool CanPlayRim => MotionEnabled && WindowState == FormWindowState.Normal &&
        RimDepth(Frame) > FrostRim.Stroke(Frame, DeviceDpi);
    private bool CanAnimate => Visible && CanPlayRim;

    // 等待换序时已经调低 alpha，但尚未启动入场计时器。
    private bool IsBlending => _entryAlpha < 255;
    private bool TransitionPending => IsAnimating || IsBlending;
    private bool SameSurface => IsHandleCreated && (_entryHandle == 0 || Handle == _entryHandle);
    internal bool IsOpaqueCover => SameSurface && !IsBlending && NativeHelper.HasOverlayAlpha(Handle, 255);

    internal void PrepareBlurEntrance()
    {
        if (!_blurred || _screenshot == null || Visible || _entryStarted) return;
        // 取回 Handle 时 BindMotion 和 WinForms 自身的分层初始化都已完成，窗口尚未显示。
        nint window = Handle;
        if (!CanPlayRim) return;
        // 保留非零 alpha 接收输入。原窗仍在下面，直接用它作清晰底图。
        if (NativeHelper.SetOverlayAlpha(window, 1) && NativeHelper.HasOverlayAlpha(window, 1))
        {
            _entryHandle = window;
            _entryAlpha = 1;
        }
        else if (!NativeHelper.HasOverlayAlpha(window, 255))
            throw new InvalidOperationException(Localization.Get("WindowError"));
    }

    private void AdvanceBlur(byte alpha)
    {
        if (alpha <= _entryAlpha || !SameSurface) return;
        // 重建的句柄不沿用旧进度；若系统已恢复不透明或中间帧失败，直接尝试收尾。
        if (alpha < 255 && NativeHelper.HasOverlayAlpha(Handle, _entryAlpha) && NativeHelper.SetOverlayAlpha(Handle, alpha))
        {
            _entryAlpha = alpha;
            return;
        }
        if (NativeHelper.SetOverlayAlpha(Handle, 255) && NativeHelper.HasOverlayAlpha(Handle, 255))
        {
            _entryAlpha = 255;
            _opaqueAt = Stopwatch.GetTimestamp();
        }
    }

    internal bool CheckEntrance()
    {
        // 复用宿主轮询补偿迟到的 WM_TIMER。余量从实际写入并读回 255 算起，与边光并行。
        if (IsBlending && (!IsAnimating || ElapsedMs >= BlurEntryMs)) AdvanceBlur(255);
        return !TransitionPending && (_opaqueAt == 0 || Stopwatch.GetElapsedTime(_opaqueAt) >= TimeSpan.FromMilliseconds(75));
    }

    private void DrawRim(Graphics g, Rectangle frame, float progress)
    {
        try
        {
            if (!ShowRealm)
            {
                // 冰蓝只淡出最后一次提交的画面，打断入场后的重绘也不换相位。
                if (IsFading) progress = _lastFrostProgress;
                if (MotionEnabled && progress < 1) FrostRim.Draw(g, frame, DeviceDpi, progress);
                else FrostRim.DrawOutline(g, frame, DeviceDpi);
                return;
            }

            // 定时器可能已前进但 WM_PAINT 尚未执行，解冻只从最后实际提交的形态收拢。
            float entry = IsFading ? _lastRealmProgress : progress;
            if (entry <= 0) return; // 光界力不另描边，入场首帧只显示底图和角标。
            int depth = RimDepth(frame);
            if (depth <= 0) return;
            // 只有播放期间复用纹理和截图采样。静态重绘按同一相位重建，画完即释放。
            using var still = IsAnimating ? null : new RadiantRim();
            var rim = still ?? (_radiance ??= new RadiantRim());
            rim.Draw(g, frame, depth, _screenshot, ClientRectangle, entry, IsFading ? progress : 0);
        }
        catch (Exception ex) when (IsAnimating || ex is OutOfMemoryException or System.Runtime.InteropServices.ExternalException)
        {
            // 绘制失败只停动效，不切换为普通蓝边。由下一次 Tick 收尾，不在绘制中销毁窗口。
            Trace.TraceWarning(ex.Message);
            _motionSuppressed |= MotionEnabled;
            MotionEnabled = false;
        }
    }

    // 首帧就位后即开始入场。禁动或途中切换样式也算已入场，提交时不重播。
    internal void StartRim()
    {
        if (_entryStarted) return;
        _entryStarted = true;
        try
        {
            if (!CanAnimate) { AdvanceBlur(255); return; }
            StartTimer();
            InvalidateRim();
        }
        catch (Exception ex) { Trace.TraceWarning(ex.Message); FinishTransition(); }
    }

    internal void FinishEntrance()
    {
        // 正常结束时计时器已释放。若 Tick 丢失，超时后也收至静态末帧。
        if (TransitionPending) FinishTransition();
        Update(); // 同步提交结束或切换设置留下的待绘区域，不强制重画整窗。
    }

    // 调到这里时 Job 已解冻，原窗也已收到显示请求。动画失败只能丢弃旧画面。
    internal void FadeOrDispose(nint original, int pid, bool activate = false)
    {
        try
        {
            if (CanFade && NativeHelper.BeginOverlayFade(Handle))
            {
                _targetApp.PropertyChanged -= TargetChanged;
                _gesture = Gesture.None;
                if (Capture) Capture = false;
                _resumedWindow = original;
                _resumedPid = pid;
                _activateOnFinish = activate;
                StartTimer();
                CheckResumedWindow(); // 原窗可能已经显示，首个 Tick 即可推进淡出。
                return;
            }
        }
        catch (Exception ex) { Trace.TraceWarning(ex.Message); }
        Dispose();
    }

    private void CheckResumedWindow()
    {
        if (!SameOriginal) { Dispose(); return; }
        // 先查可见性再判超时。即使 Tick 迟到，也从确认可见的这一帧才起算淡出。
        if (NativeHelper.IsWindowVisible(_resumedWindow))
        {
            OriginalShown = true;
            _started = Stopwatch.GetTimestamp();
        }
        else if (ElapsedMs >= ShowTimeoutMs)
            Dispose(); // 保持 OriginalShown 为 false，由 WindowCover.EnsureShown 补发显示请求。
    }

    private void StartTimer()
    {
        // 入场和解冻各自按实际经过时间推进，不保留空闲计时器。
        _durationMs = AnimationStyle switch
        {
            AnimationStyles.Frost => IsFading ? 330 : 560,
            _ => IsFading ? 480 : 1260
        };
        _rimProgress = 0;
        _started = Stopwatch.GetTimestamp();
        if (_motionTimer != null) return;
        _motionTimer = new() { Interval = 15 };
        _motionTimer.Tick += Advance;
        _motionTimer.Start();
    }

    private void Advance(object? sender, EventArgs e)
    {
        if (sender != _motionTimer || IsDisposed) return;
        try
        {
            if (!MotionEnabled || !Visible || WindowState != FormWindowState.Normal)
            {
                FinishTransition();
                return;
            }
            if (IsFading && !OriginalShown)
            {
                CheckResumedWindow();
                return;
            }
            double elapsed = ElapsedMs;
            if (elapsed >= _durationMs)
            {
                // 提前激活会让原窗越过墓碑。仅在自然结束且用户没有切到别处时交接前台。
                if (_activateOnFinish && SameOriginal && NativeHelper.IsWindowVisible(_resumedWindow) &&
                    IsHandleCreated && NativeHelper.GetForegroundWindow() == Handle)
                    NativeHelper.SetForegroundWindow(_resumedWindow);
                FinishTransition();
                return;
            }
            _rimProgress = (float)(elapsed / _durationMs);
            if (IsFading)
            {
                byte alpha = (byte)MathF.Round(255 * (1 - FrostRim.Smooth(_rimProgress)));
                if (alpha == 255) return; // 复用计时器时可能立即收到上一阶段的 Tick。
                if (!IsHandleCreated || !NativeHelper.SetOverlayAlpha(Handle, alpha)) { Dispose(); return; }
                // 冰蓝不需要重绘，光界力只更新边缘。
                if (AnimationStyle == AnimationStyles.Frost) return;
            }
            else if (IsBlending) AdvanceBlur((byte)(1 + 254 * FrostRim.Smooth((float)(elapsed / BlurEntryMs))));
            InvalidateRim();
        }
        catch (Exception ex) { Trace.TraceWarning(ex.Message); FinishTransition(); }
    }

    private void StopTimer()
    {
        _motionTimer?.Dispose();
        _motionTimer = null;
        ReleasePaintBuffers();
    }

    private void FinishTransition()
    {
        if (IsFading) { Dispose(); return; }
        AdvanceBlur(255);
        StopTimer();
        _rimProgress = 1;
        InvalidateRim();
    }

    // 禁用动效、退出、同一窗口快速再次冻结时，不能让上一轮画面继续盖在新窗口上。
    internal static void FinishTransitions(nint original = 0)
    {
        foreach (var window in Application.OpenForms.OfType<OverlayForm>().ToArray())
            if (window.TransitionPending && (original == 0 || window._resumedWindow == original))
                window.FinishTransition();
    }

    // 按四条窄边失效，而非使用它们的外接矩形。由系统合并为一次带中空裁剪区的 WM_PAINT。
    private void InvalidateRim()
    {
        var frame = Frame;
        int depth = RimDepth(frame);
        if (depth == 0) return;
        Invalidate(new Rectangle(frame.Left, frame.Top, frame.Width, depth));
        Invalidate(new Rectangle(frame.Left, frame.Bottom - depth, frame.Width, depth));
        Invalidate(new Rectangle(frame.Left, frame.Top, depth, frame.Height));
        Invalidate(new Rectangle(frame.Right - depth, frame.Top, depth, frame.Height));
    }
}
