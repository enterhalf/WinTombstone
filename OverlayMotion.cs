using System.Diagnostics;

namespace WinTombstone;

public partial class OverlayForm
{
    private const int RimMs = 560, FadeMs = 220;
    private System.Windows.Forms.Timer? _motionTimer;
    private long _started;
    private float _rimProgress = 1;
    private nint _resumedWindow;
    private int _resumedPid;
    private bool _placed;
    internal bool IsAnimating => _motionTimer != null;
    internal bool IsFading => _resumedWindow != 0;

    // 不新建提示窗。只在事务提交后启动短时钟，掉帧时按实际经过的时间前进。
    private void StartRim()
    {
        try
        {
            if (!MotionEnabled || !Visible || WindowState != FormWindowState.Normal || IsAnimating) return;
            _rimProgress = 0;
            StartTimer();
            InvalidateRim();
        }
        catch (Exception ex) { Trace.TraceWarning(ex.Message); FinishTransition(); }
    }

    // 调到这里时 Job 已解冻，原窗也已收到显示请求。动画失败只能丢弃旧画面。
    internal void FadeOrDispose(nint original, int pid)
    {
        try
        {
            if (Committed && MotionEnabled && Visible && WindowState == FormWindowState.Normal &&
                NativeHelper.BeginOverlayFade(Handle))
            {
                _targetApp.PropertyChanged -= TargetChanged;
                _gesture = Gesture.None;
                if (Capture) Capture = false;
                _resumedWindow = original;
                _resumedPid = pid;
                _rimProgress = 1;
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
            if (!MotionEnabled || !Visible || WindowState != FormWindowState.Normal ||
                elapsed >= (IsFading ? FadeMs : RimMs))
            {
                FinishTransition();
                return;
            }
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
                double remaining = 1 - (double)elapsed / FadeMs;
                if (!NativeHelper.SetOverlayAlpha(Handle, (byte)Math.Round(255 * remaining * remaining))) Dispose();
            }
            else
            {
                _rimProgress = (float)elapsed / RimMs;
                InvalidateRim();
            }
        }
        catch (Exception ex) { Trace.TraceWarning(ex.Message); FinishTransition(); }
    }

    private void StopTimer()
    {
        _motionTimer?.Dispose();
        _motionTimer = null;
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
        int depth = FrostRim.Depth(frame, DeviceDpi);
        if (depth == 0) return;
        Invalidate(new Rectangle(frame.Left, frame.Top, frame.Width, depth));
        Invalidate(new Rectangle(frame.Left, frame.Bottom - depth, frame.Width, depth));
        Invalidate(new Rectangle(frame.Left, frame.Top, depth, frame.Height));
        Invalidate(new Rectangle(frame.Right - depth, frame.Top, depth, frame.Height));
    }
}
