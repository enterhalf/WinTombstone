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

internal sealed class WindowCover : IWindowCover
{
    private readonly OverlayForm _overlay;
    private readonly WindowPreview _preview;
    private bool _hideRequested;
    private nint Original => _preview.Handle;
    private bool SameWindow
    {
        get
        {
            if (NativeHelper.GetWindowThreadProcessId(Original, out uint pid) == 0 || pid != _preview.Key.Pid) return false;
            var process = NativeHelper.Inspect((int)pid) ?? throw new InvalidOperationException(Localization.Get("WindowError"));
            return process.Key == _preview.Key;
        }
    }
    public bool Hidden => !NativeHelper.IsWindowVisible(Original);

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

    public void HideOriginal()
    {
        if (!SameWindow || Hidden) throw new InvalidOperationException(Localization.Get("TargetChanged"));
        OverlayForm.FinishTransitions(Original);
        _overlay.StartPosition = FormStartPosition.Manual;
        _overlay.Bounds = _preview.Bounds;
        if (_preview.Minimized) _overlay.WindowState = FormWindowState.Minimized;
        else if (NativeHelper.IsZoomed(Original))
        {
            var screen = Screen.FromRectangle(_preview.Bounds);
            _overlay.SetMaximizedFrame(_preview.Bounds.Contains(screen.Bounds) ? screen.Bounds : screen.WorkingArea);
        }
        _overlay.Show();
        if (!_preview.Minimized) NativeHelper.PlaceAbove(_overlay.Handle, Original);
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
