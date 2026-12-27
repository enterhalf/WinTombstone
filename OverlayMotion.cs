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
    private float _rimProgress = 1;
    private float _lastRealmProgress;
    private bool _systemSuppressed;
    private nint _resumedWindow;
    private int _resumedPid;
    private bool _placed;
    internal bool IsAnimating => _motionTimer != null;
    internal bool IsFading => _resumedWindow != 0;

    // 系统禁动时保留静态折射；用户选「关闭」才退回普通蓝边。
    private bool ShowRealm => AnimationStyle == AnimationStyles.LightRealm && (MotionEnabled || _systemSuppressed);

    internal void ApplyMotion(Preferences settings, bool systemMotion)
    {
        bool animate = settings.MotionAllowed(systemMotion);
        if (IsFading)
        {
            if (!animate) Dispose();
            return; // 解冻沿用开始消散时的材质。
        }
        if (IsAnimating && (!animate || settings.AnimationStyle != AnimationStyle)) FinishTransition();
        AnimationStyle = settings.AnimationStyle;
        MotionEnabled = animate;
        _systemSuppressed = settings.EnableAnimations && !animate;
        Invalidate();
    }

    private int RimDepth(Rectangle frame) => AnimationStyle == AnimationStyles.LightRealm
        ? RadiantRim.Depth(frame, DeviceDpi) : FrostRim.Depth(frame, DeviceDpi);

    private bool CanAnimate => MotionEnabled && Visible && WindowState == FormWindowState.Normal &&
        RimDepth(Frame) > FrostRim.Stroke(Frame, DeviceDpi);

    private void DrawRim(Graphics g, Rectangle frame, float progress)
    {
        try
        {
            if (!ShowRealm)
            {
                if (MotionEnabled && progress < 1) FrostRim.Draw(g, frame, DeviceDpi, progress, IsFading);
                else FrostRim.DrawOutline(g, frame, DeviceDpi);
                return;
            }

            int stroke = FrostRim.DrawOutline(g, frame, DeviceDpi, RadiantRim.Outline);
            int depth = RimDepth(frame);
            // 定时器可能已前进但 WM_PAINT 尚未执行，解冻只从最后实际提交的形态收拢。
            float entry = IsFading ? _lastRealmProgress : progress;
            if (entry <= 0 || depth <= stroke) return;
            // 只有播放期间复用纹理和截图采样。静态重绘按同一相位重建，画完即释放。
            using var still = IsAnimating ? null : new RadiantRim();
            var rim = still ?? (_radiance ??= new RadiantRim());
            rim.Draw(g, frame, depth, _screenshot, ClientRectangle, entry, IsFading ? progress : 0);
        }
        catch (Exception ex) when (IsAnimating || ex is OutOfMemoryException or System.Runtime.InteropServices.ExternalException)
        {
            // GDI+ 资源不足时保留轮廓。由下一次 Tick 收尾，不在绘制中销毁窗口。
            Trace.TraceWarning(ex.Message);
            MotionEnabled = false;
        }
    }

    // 不新建提示窗。只在事务提交后启动短时钟，掉帧时按实际经过的时间前进。
    private void StartRim()
    {
        try
        {
            if (IsAnimating) return;
            if (CanAnimate) StartTimer();
            else if (!ShowRealm) return;
            InvalidateRim();
        }
        catch (Exception ex) { Trace.TraceWarning(ex.Message); FinishTransition(); }
    }

    // 调到这里时 Job 已解冻，原窗也已收到显示请求。动画失败只能丢弃旧画面。
    internal void FadeOrDispose(nint original, int pid)
    {
        try
        {
            if (Committed && CanAnimate && NativeHelper.BeginOverlayFade(Handle))
            {
                _targetApp.PropertyChanged -= TargetChanged;
                _gesture = Gesture.None;
                if (Capture) Capture = false;
                _resumedWindow = original;
                _resumedPid = pid;
                StartTimer();
                Invalidate();
                return;
            }
        }
        catch (Exception ex) { Trace.TraceWarning(ex.Message); }
        Dispose();
    }

    private void StartTimer()
    {
        // 解冻可直接打断尚未播完的冻结，复用短时钟。
        _durationMs = AnimationStyle switch
        {
            AnimationStyles.Frost => IsFading ? 220 : 560,
            _ => IsFading ? 320 : 1260
        };
        _rimProgress = 0;
        _started = Environment.TickCount64;
        if (_motionTimer != null) return;
        _motionTimer = new() { Interval = 16 };
        _motionTimer.Tick += Advance;
        _motionTimer.Start();
    }

    private void Advance(object? sender, EventArgs e)
    {
        if (sender != _motionTimer || IsDisposed) return;
        try
        {
            long elapsed = Environment.TickCount64 - _started;
            if (!MotionEnabled || !Visible || WindowState != FormWindowState.Normal || elapsed >= _durationMs)
            {
                FinishTransition();
                return;
            }
            _rimProgress = (float)elapsed / _durationMs;
            if (IsFading)
            {
                if (!_placed)
                {
                    // ShowWindowAsync 未必已完成。只调整墓碑自身的 Z 序，不置顶或激活后台应用。
                    if (NativeHelper.GetWindowThreadProcessId(_resumedWindow, out uint pid) == 0 || pid != _resumedPid)
                    {
                        Dispose();
                        return;
                    }
                    if (!NativeHelper.IsWindowVisible(_resumedWindow)) return;
                    if (!NativeHelper.PlaceAbove(Handle, _resumedWindow)) { Dispose(); return; }
                    _placed = true;
                }
                double remaining = 1 - _rimProgress;
                if (!NativeHelper.SetOverlayAlpha(Handle, (byte)Math.Round(255 * remaining * remaining)))
                {
                    Dispose();
                    return;
                }
                // 经典冰蓝解冻只淡出一次绘制的轮廓，光界力在同一穿透窗口上继续消散。
                if (AnimationStyle == AnimationStyles.Frost) return;
            }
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
        StopTimer();
        _rimProgress = 1;
        InvalidateRim();
    }

    // 禁用动效、退出、同一窗口快速再次冻结时，不能让上一轮画面继续盖在新窗口上。
    internal static void FinishTransitions(nint original = 0)
    {
        foreach (var window in Application.OpenForms.OfType<OverlayForm>().ToArray())
            if (window.IsAnimating && (original == 0 || window._resumedWindow == original))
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
