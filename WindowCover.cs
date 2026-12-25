using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WinTombstone;

internal sealed class WindowPreview(ProcessKey key, nint handle, Rectangle bounds, bool minimized) : IDisposable
{
    // PrintWindow 可能一直等待目标程序。限制后台调用数量，超时后使用占位图；
    // HDC、位图始终由执行 PrintWindow 的线程持有到调用真正结束。
    private static readonly SemaphoreSlim CaptureSlots = new(2, 2);
    public ProcessKey Key { get; } = key;
    public nint Handle { get; } = handle;
    public Rectangle Bounds { get; } = bounds;
    public bool Minimized { get; } = minimized;
    private Bitmap? _image;
    public Bitmap? TakeImage() => Interlocked.Exchange(ref _image, null);
    public void Dispose() => TakeImage()?.Dispose();

    public static async Task<List<WindowPreview>> PrepareAsync(IEnumerable<ProcessTarget> processes, CancellationToken token)
    {
        var keys = processes.ToDictionary(p => p.Key.Pid, p => p.Key);
        var result = new List<WindowPreview>();
        if (keys.Count == 0) return result;
        try
        {
            foreach (var (pid, hwnd) in NativeHelper.TaskbarWindows([.. keys.Keys]))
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
                result.Add(new(keys[pid], hwnd, new(rect.Left, rect.Top, rect.Width, rect.Height), minimized));
            }
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
            budget.CancelAfter(750);
            long pixelsLeft = 32_000_000; // 限制一次冻结的截图总量，超出后使用占位背景。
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
                bmp = new Bitmap(Bounds.Width, Bounds.Height);
                bool ok;
                using (var g = Graphics.FromImage(bmp))
                {
                    var dc = g.GetHdc();
                    try { ok = NativeHelper.PrintWindow(Handle, dc, NativeHelper.PW_RENDERFULLCONTENT) || NativeHelper.PrintWindow(Handle, dc, 0); }
                    finally { g.ReleaseHdc(dc); }
                }
                if (ok) return bmp;
                bmp.Dispose();
                return null;
            }
            catch (Exception ex) { bmp?.Dispose(); Trace.TraceError(ex.ToString()); return null; }
            finally { CaptureSlots.Release(); }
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

    public WindowCover(WindowPreview preview, TargetApp owner, Action resume, Action save)
    {
        _preview = preview;
        var image = preview.TakeImage();
        try { _overlay = new OverlayForm(owner, image, resume, save); }
        catch { image?.Dispose(); throw; }
    }

    public void ChangeOwner(TargetApp owner) => _overlay.ChangeOwner(owner);

    public void HideOriginal()
    {
        if (!SameWindow || Hidden) throw new InvalidOperationException(Localization.Get("TargetChanged"));
        var previous = NativeHelper.GetWindow(Original, NativeHelper.GW_HWNDPREV);
        _overlay.StartPosition = FormStartPosition.Manual;
        _overlay.Bounds = _preview.Bounds;
        if (_preview.Minimized) _overlay.WindowState = FormWindowState.Minimized;
        _overlay.Show();
        if (previous != 0 && !_preview.Minimized)
            NativeHelper.SetWindowPos(_overlay.Handle, previous, 0, 0, 0, 0,
                NativeHelper.SWP_NOMOVE | NativeHelper.SWP_NOSIZE | NativeHelper.SWP_NOACTIVATE);
        _hideRequested = true;
        if (!NativeHelper.ShowWindowAsync(Original, NativeHelper.SW_HIDE))
            throw new InvalidOperationException(Localization.Get("WindowError"));
    }

    public void Restore(bool activate)
    {
        if (_hideRequested && SameWindow)
        {
            var show = _preview.Minimized ? (activate ? NativeHelper.SW_RESTORE : 7) : 8; // SW_SHOWMINNOACTIVE / SW_SHOWNA
            if (!NativeHelper.ShowWindowAsync(Original, show) && Hidden)
                throw new InvalidOperationException(Localization.Get("WindowError"));
            if (!_preview.Minimized && _overlay.WindowState == FormWindowState.Normal && _overlay.Location != _preview.Bounds.Location)
                NativeHelper.SetWindowPos(Original, 0, _overlay.Left, _overlay.Top, 0, 0,
                    NativeHelper.SWP_NOSIZE | NativeHelper.SWP_NOZORDER | NativeHelper.SWP_NOACTIVATE | NativeHelper.SWP_ASYNCWINDOWPOS);
            if (activate) NativeHelper.SetForegroundWindow(Original);
        }
        _overlay.Dispose();
    }
}
