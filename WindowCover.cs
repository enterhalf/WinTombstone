using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace WinTombstone;

internal sealed class WindowPreview(ProcessTarget target, nint handle, Rectangle bounds, bool minimized, bool blur) : IDisposable
{
    // PrintWindow 可能一直等待目标程序。限制后台调用数量，超时后使用占位图；
    // HDC、位图始终由执行 PrintWindow 的线程持有到调用真正结束。
    private static readonly SemaphoreSlim CaptureSlots = new(2, 2);
    public ProcessKey Key => target.Key;
    public string ExePath => target.Path;
    public nint Handle { get; } = handle;
    public Rectangle Bounds { get; } = bounds;
    public bool Minimized { get; } = minimized;
    public bool Blurred { get; } = blur;
    private Bitmap? _image;
    public Bitmap? TakeImage() => Interlocked.Exchange(ref _image, null);
    public void Dispose() => TakeImage()?.Dispose();

    public static async Task<List<WindowPreview>> PrepareAsync(IEnumerable<ProcessTarget> processes, bool blur, CancellationToken token)
    {
        // 窗口和冻结发起者可能属于不同程序，沿用同一份进程快照中的标识和路径。
        var targets = processes.ToDictionary(p => p.Key.Pid);
        var result = new List<WindowPreview>();
        if (targets.Count == 0) return result;
        try
        {
            foreach (var (pid, hwnd) in NativeHelper.TaskbarWindows([.. targets.Keys]))
            {
                token.ThrowIfCancellationRequested();
                bool minimized = NativeHelper.IsIconic(hwnd);
                NativeHelper.RECT rect;
                if (minimized)
                {
                    var place = new NativeHelper.WINDOWPLACEMENT { length = Marshal.SizeOf<NativeHelper.WINDOWPLACEMENT>() };
                    if (!NativeHelper.GetWindowPlacement(hwnd, ref place)) continue;
                    rect = place.rcNormalPosition;
                }
                else if (!NativeHelper.GetWindowRect(hwnd, out rect)) continue;
                if (rect.Width <= 0 || rect.Height <= 0) continue;
                result.Add(new(targets[pid], hwnd, new(rect.Left, rect.Top, rect.Width, rect.Height), minimized, blur));
            }
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
            budget.CancelAfter(750);
            long pixelsLeft = 32_000_000; // 按 PrintWindow 原图计费，不能因缩小缓存而放宽采集预算。
            foreach (var item in result.Where(p => !p.Minimized))
            {
                if (budget.IsCancellationRequested) break;
                long pixels = (long)item.Bounds.Width * item.Bounds.Height;
                if (pixels > pixelsLeft) continue;
                await item.CaptureAsync(budget.Token).ConfigureAwait(false);
                if (item._image != null) pixelsLeft -= pixels;
            }
            token.ThrowIfCancellationRequested();
            return result;
        }
        catch { foreach (var item in result) item.Dispose(); throw; }
    }

    private async Task CaptureAsync(CancellationToken token)
    {
        if ((long)Bounds.Width * Bounds.Height > 16_777_216 || !CaptureSlots.Wait(0)) return;
        var capture = Task.Run(() =>
        {
            Bitmap? bmp = null;
            try
            {
                // GDI 截图没有可靠的 alpha 通道，按不透明像素处理，避免缩放时变黑。
                bmp = new Bitmap(Bounds.Width, Bounds.Height, PixelFormat.Format32bppRgb);
                bool ok;
                using (var g = Graphics.FromImage(bmp))
                {
                    var dc = g.GetHdc();
                    try { ok = NativeHelper.PrintWindow(Handle, dc, NativeHelper.PW_RENDERFULLCONTENT) || NativeHelper.PrintWindow(Handle, dc, 0); }
                    finally { g.ReleaseHdc(dc); }
                }
                if (!ok || token.IsCancellationRequested) return null;
                if (Blurred) return PreviewImage.CreateBlurred(bmp);
                var original = bmp;
                bmp = null; // 仅清晰模式将原图所有权交给预览窗口。
                return original;
            }
            catch (Exception ex) { Trace.TraceError(ex.ToString()); return null; }
            finally { bmp?.Dispose(); CaptureSlots.Release(); }
        });
        try { _image = await capture.WaitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            _ = capture.ContinueWith(t => t.Result?.Dispose(), TaskScheduler.Default);
        }
    }
}

// 只跟踪手动冻结时的这一对窗口。提前释放鼠标和异步隐藏期间的交接共用一次前台请求。
internal sealed class FreezeMouse
{
    private readonly nint _original, _overlay;
    private bool _handoffUsed, _stopped;

    private FreezeMouse(nint original, nint overlay) => (_original, _overlay) = (original, overlay);

    internal static FreezeMouse? Begin(bool automatic, nint foreground, nint original, nint overlay) =>
        !automatic && foreground == original && original != 0 && overlay != 0 && overlay != original
            ? new(original, overlay) : null;

    internal (bool Unclip, bool Activate) Check(nint foreground, bool clipped, bool hiddenOrCaptured, bool final = false)
    {
        bool activate = Observe(foreground, !final && (clipped || hiddenOrCaptured));
        if (_stopped) return default;
        _stopped = final;
        return (clipped, activate);
    }

    internal bool AfterHideRequested(nint foreground, nint overlay, bool canHandoff)
    {
        if (overlay != _overlay) _stopped = true;
        bool activate = Observe(foreground, requestHandoff: canHandoff);
        _handoffUsed = true; // 即使原窗已隐藏或遮罩暂不可用，后续轮询也只能解除剪裁。
        return activate;
    }

    private bool Observe(nint foreground, bool requestHandoff)
    {
        if (_stopped || (foreground != _original && foreground != _overlay))
        {
            _stopped = true;
            return false;
        }
        // 调用系统前即用掉资格。即使被拒绝或同步重入，之后也只处理重新锁定的鼠标。
        bool activate = requestHandoff && !_handoffUsed && foreground == _original;
        _handoffUsed |= activate || foreground == _overlay;
        return activate;
    }
}

internal sealed class WindowCover : IWindowCover
{
    private readonly OverlayForm _overlay;
    private readonly WindowPreview _preview;
    private FreezeMouse? _mouse;
    private long _shownAt;
    private bool _hideRequested;
    private nint Original => _preview.Handle;
    private bool SameHandle => NativeHelper.GetWindowThreadProcessId(Original, out uint pid) != 0 && pid == _preview.Key.Pid;
    // 异步隐藏到 Job 提交之间仍可能换句柄。最后复核遮罩，但回滚显示原窗不能依赖遮罩有效。
    internal bool CanCommit => _hideRequested && SameHandle && _overlay.Visible && _overlay.IsOpaqueCover;
    private bool SameWindow
    {
        get
        {
            if (!SameHandle) return false;
            var process = NativeHelper.Inspect(_preview.Key.Pid) ?? throw new InvalidOperationException(Localization.Get("WindowError"));
            return process.Key == _preview.Key;
        }
    }
    public bool Hidden => !NativeHelper.IsWindowVisible(Original);

    // 首帧和层序都确认后才计时。500ms 下限、边光和全不透明余量并行等待。
    internal bool ReadyToHide => _preview.Minimized || (_shownAt != 0 && _overlay.CheckEntrance() &&
        Stopwatch.GetElapsedTime(_shownAt) >= TimeSpan.FromMilliseconds(500));

    private bool MatchesPreview()
    {
        if (Hidden || NativeHelper.IsIconic(Original) != _preview.Minimized) return false;
        return _preview.Minimized || (NativeHelper.GetWindowRect(Original, out var rect) &&
            _preview.Bounds == new Rectangle(rect.Left, rect.Top, rect.Width, rect.Height));
    }

    public WindowCover(WindowPreview preview, TargetApp owner, AppSettings settings, Action resume)
    {
        _preview = preview;
        var image = preview.TakeImage();
        try
        {
            _overlay = new OverlayForm(owner, image, resume, preview.Blurred, windowExePath: preview.ExePath);
            FormStyle.BindMotion(_overlay, settings);
        }
        catch { image?.Dispose(); throw; }
    }

    public void ChangeOwner(TargetApp owner) => _overlay.ChangeOwner(owner);

    internal void ShowPreview(bool automatic = false, nint foreground = 0, CancellationToken token = default)
    {
        if (!SameWindow || !MatchesPreview()) throw new InvalidOperationException(Localization.Get("TargetChanged"));
        OverlayForm.FinishTransitions(Original);
        _overlay.StartPosition = FormStartPosition.Manual;
        _overlay.Bounds = _preview.Bounds;
        if (_preview.Minimized) _overlay.WindowState = FormWindowState.Minimized;
        else if (NativeHelper.IsZoomed(Original))
        {
            var screen = Screen.FromRectangle(_preview.Bounds);
            _overlay.SetMaximizedFrame(_preview.Bounds.Contains(screen.Bounds) ? screen.Bounds : screen.WorkingArea);
        }
        if (!_preview.Minimized) _overlay.PrepareBlurEntrance();
        _overlay.Show();
        if (_preview.Minimized)
        {
            _overlay.StartRim();
            return;
        }
        // 先提交完整首帧，不能让异步换序把尚未绘制的表面露给用户。
        _overlay.Update();
        if (!SameHandle || !MatchesPreview() || !FrameReady || !NativeHelper.PlaceAbove(_overlay.Handle, Original))
            throw new InvalidOperationException(Localization.Get("WindowError"));
        _mouse = FreezeMouse.Begin(automatic, foreground, Original, _overlay.Handle);
        TryStartPreview(token);
    }

    private bool FrameReady => _overlay.IsHandleCreated && _overlay.Visible &&
        _overlay.WindowState == FormWindowState.Normal && _overlay.Bounds == _preview.Bounds &&
        !NativeHelper.GetUpdateRect(_overlay.Handle, out _, false);

    private bool Covering => FrameReady && NativeHelper.IsDirectlyAbove(_overlay.Handle, Original);

    internal bool TryStartPreview(CancellationToken token = default)
    {
        if (_preview.Minimized || _shownAt != 0) return true;
        // 换序可能稍后才生效。只提交期间新增的待绘区域，不重发请求，也不把等待时间计进入场。
        _overlay.Update();
        // 截图、异步换序期间一旦观察到切走，即使以后切回也不再主动交接。
        if (_mouse != null && NativeHelper.GetForegroundWindow() != Original) _mouse = null;
        if (!SameHandle || !MatchesPreview() || !Covering) return false;
        ReleaseMouse(token);
        _shownAt = Stopwatch.GetTimestamp();
        _overlay.StartRim();
        return true;
    }

    internal void CheckMouse(CancellationToken token = default, bool final = false)
    {
        if (_shownAt != 0) ReleaseMouse(token, final);
    }

    private void ReleaseMouse(CancellationToken token, bool final = false)
    {
        if (_mouse is not { } mouse) return;
        token.ThrowIfCancellationRequested();
        if (!SameHandle || !_overlay.IsHandleCreated || !_overlay.Visible ||
            (!_hideRequested && (!MatchesPreview() || !NativeHelper.IsDirectlyAbove(_overlay.Handle, Original))) ||
            !NativeHelper.ReleaseMouse(mouse, Original, _overlay.Handle, _preview.Bounds, final) || final)
            _mouse = null;
        // SetForegroundWindow 可能同步触发取消和销毁。返回后不能再启动计时器或推进下一扇窗。
        token.ThrowIfCancellationRequested();
    }

    internal void FinishPreview()
    {
        if (!_preview.Minimized) _overlay.FinishEntrance();
    }

    private bool CoverReady => _overlay.IsOpaqueCover &&
        (_preview.Minimized ? _overlay.Visible && _overlay.WindowState == FormWindowState.Minimized : Covering);

    // 等待时应用仍在运行，可能关闭、最小化或挪动。整批复核通过之前不能隐藏任何原窗。
    internal bool CanHide => ReadyToHide && SameWindow && MatchesPreview() && CoverReady;

    // 仅利用 SW_HIDE 尚未生效的空隙；已经隐藏、切走或交接被拒绝都不补抢前台。
    internal void TryHandoffAfterHideRequest()
    {
        if (!_hideRequested || _mouse is not { } mouse) return;
        nint overlay = _overlay.IsHandleCreated ? _overlay.Handle : 0;
        bool canHandoff = SameHandle && CoverReady && !Hidden;
        if (mouse.AfterHideRequested(NativeHelper.GetForegroundWindow(), overlay, canHandoff))
            NativeHelper.SetForegroundWindow(overlay);
    }

    public void HideOriginal()
    {
        if (!ReadyToHide || !SameHandle || !MatchesPreview() || !CoverReady)
            throw new InvalidOperationException(Localization.Get("TargetChanged"));
        _hideRequested = true;
        if (!NativeHelper.ShowWindowAsync(Original, NativeHelper.SW_HIDE))
            throw new InvalidOperationException(Localization.Get("WindowError"));
    }

    private bool RequestShow(bool activate, nint below = 0)
    {
        if (_preview.Minimized)
            return NativeHelper.ShowWindowAsync(Original, activate ? NativeHelper.SW_RESTORE : NativeHelper.SW_SHOWMINNOACTIVE);

        var location = _overlay.Location;
        bool move = _overlay.WindowState == FormWindowState.Normal && location != _preview.Bounds.Location;
        if (!move && below == 0) return NativeHelper.ShowWindowAsync(Original, NativeHelper.SW_SHOWNA);

        // 同一次异步请求提交显示、拖动后的坐标和层序。原窗第一帧就在原地不动的墓碑下面。
        return NativeHelper.SetWindowPos(Original, below, location.X, location.Y, 0, 0,
            NativeHelper.SWP_SHOWWINDOW | NativeHelper.SWP_ASYNCWINDOWPOS | NativeHelper.SWP_NOSIZE |
            NativeHelper.SWP_NOACTIVATE | (move ? 0 : NativeHelper.SWP_NOMOVE) |
            (below == 0 ? NativeHelper.SWP_NOZORDER : NativeHelper.SWP_NOOWNERZORDER));
    }

    private void EnsureShown(object? sender, EventArgs e)
    {
        // 退出、禁动或目标线程迟迟未处理请求时，插入参照 HWND 可能先销毁。只对仍未显示的
        // 原窗补一次不依赖墓碑的请求，保留拖动位置，不重新拉起已经显示过又自行隐藏的窗口。
        _overlay.HandleDestroyed -= EnsureShown;
        if (!_overlay.OriginalShown && Hidden && NativeHelper.GetWindowThreadProcessId(Original, out uint pid) != 0 &&
            pid == _preview.Key.Pid) RequestShow(false);
    }

    public void Restore(bool activate)
    {
        if (_hideRequested && SameWindow)
        {
            // 同一应用可能有多个窗口，只把当前墓碑的前台资格交给它对应的原窗。
            activate = activate && _overlay.IsHandleCreated && NativeHelper.GetForegroundWindow() == _overlay.Handle;
            if (!_preview.Minimized && _overlay.CanFade && !NativeHelper.IsTopmost(Original) &&
                !NativeHelper.IsTopmost(_overlay.Handle) && RequestShow(false, _overlay.Handle))
            {
                _overlay.HandleDestroyed += EnsureShown;
                _overlay.FadeOrDispose(Original, _preview.Key.Pid, activate);
                return;
            }
            // 最小化、无动效、置顶窗口或带层序的请求失败，均走原有恢复路径。失败时保留可操作的墓碑。
            if (!RequestShow(activate) && Hidden)
                throw new InvalidOperationException(Localization.Get("WindowError"));
            if (activate) NativeHelper.SetForegroundWindow(Original);
        }
        _overlay.Dispose();
    }
}
