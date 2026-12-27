using System.Collections.Frozen;
using System.Diagnostics;

namespace WinTombstone;

internal sealed class CoreManager : IDisposable
{
    public static readonly FrozenSet<string> SystemBlacklist = new[]
    {
        "explorer.exe", "taskmgr.exe", "wintombstone.exe", "wintombstone.shell.exe", "searchui.exe", "searchapp.exe",
        "shellexperiencehost.exe", "lockapp.exe", "csrss.exe", "winlogon.exe", "wininit.exe",
        "lsass.exe", "services.exe", "smss.exe", "dwm.exe", "svchost.exe", "system", "registry"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private readonly SettingsStore _store;
    private readonly Func<int> _foreground;
    private readonly Func<long> _now;
    private readonly FreezeRegistry _registry = new(target => new WindowsJob(target));
    private CancellationTokenSource? _preparation;
    private AppSettings? _preparingOptions;
    private long _generation;
    private long _nextCheck;
    private bool _checking, _disposed;
    public AppSettings Settings => _store.Settings;
    public string? LoadWarning => _store.LoadWarning;
    public event Action<string>? Error;
    // 只有可复用的空闲 Job 时，无需每秒采样前台窗口或遍历进程。
    public int MonitorInterval => Settings.Whitelist.Any(a => a.IsFrozen || a.AutoFreeze && !IsBlacklisted(a.ExePath))
        ? 1000 : _registry.HasEntries ? 15000 : 0;
    public bool Busy => _preparation != null;

    public CoreManager(string? path = null, Func<int>? foreground = null, Func<long>? clock = null)
    {
        _foreground = foreground ?? NativeHelper.ForegroundPid;
        _now = clock ?? (() => Environment.TickCount64);
        _store = new SettingsStore(path ?? Path.Combine(AppContext.BaseDirectory, "settings.json"));
        _store.SaveFailed += ex => Report("SaveError", ex);
        Localization.CurrentLanguage = Settings.Language;
    }

    public bool IsBlacklisted(string path) => SystemBlacklist.Contains(Path.GetFileName(path)) ||
        Settings.Blacklist.Any(n => StringComparer.OrdinalIgnoreCase.Equals(Path.GetFileName(n), Path.GetFileName(path)));

    public void SaveSettings() => _store.Schedule();
    public void Flush() => _store.Flush();
    public void PreferencesChanged()
    {
        // 动效开关/样式由现有覆盖窗就地收尾；目标选择或截图策略改变时不能提交旧快照。
        if (_preparingOptions is not { } before || before.FreezeChildProcesses != Settings.FreezeChildProcesses ||
            before.BlurScreenshots != Settings.BlurScreenshots || !before.Blacklist.SequenceEqual(Settings.Blacklist) ||
            before.LinkedApps.Count != Settings.LinkedApps.Count || before.LinkedApps.Any(pair =>
                !Settings.LinkedApps.TryGetValue(pair.Key, out var links) || !pair.Value.SequenceEqual(links)))
            CancelPreparation();
        else Cooldown();
        Localization.CurrentLanguage = Settings.Language;
        SaveSettings();
    }

    private void Report(string message, Exception? ex = null)
    {
        if (ex != null) Trace.TraceError(ex.ToString());
        Error?.Invoke(Localization.Get(message) + (ex == null ? "" : $" {ex.Message}"));
    }

    private void Cooldown()
    {
        _generation++;
        _nextCheck = _now() + 2000;
    }

    // 只有只读的枚举、截图在后台执行。所有权变更和 Job 提交在 UI 线程同步完成，
    // 等待期间可取消，退出不等待 UI 回调，也不会让迟到的任务在全部解冻后再次提交。
    private void CancelPreparation()
    {
        Cooldown();
        _preparation?.Cancel();
    }

    public async Task<bool> FreezeAsync(TargetApp app, bool automatic = false, ProcessKey? expected = null)
    {
        if (_disposed || app.IsFrozen || !Settings.Whitelist.Contains(app)) return false;
        if (Busy || IsBlacklisted(app.ExePath))
        {
            if (!automatic) Report(Busy ? "Busy" : "Protected");
            return false;
        }
        if (!automatic) Cooldown();
        // 手动冻结只认发起时的真实前台 HWND，不能用同进程的另一扇窗或随后切入的应用代替。
        nint foreground = automatic ? 0 : NativeHelper.GetForegroundWindow();
        using var operation = new CancellationTokenSource();
        _preparation = operation;
        var token = operation.Token;
        List<WindowPreview> previews = [];
        bool committed = false;
        try
        {
            app.State = FreezeState.Preparing;
            var preferences = Settings.CopyPreferences();
            _preparingOptions = preferences;
            string path = app.ExePath;
            var targets = await Task.Run(() => NativeHelper.Snapshot().Resolve(path, preferences), token);
            token.ThrowIfCancellationRequested();
            if (targets.Count == 0 || (expected.HasValue && !targets.Any(t => t.Key == expected && StringComparer.OrdinalIgnoreCase.Equals(t.Path, path))))
            {
                if (!automatic) Report("NotRunning");
                return false;
            }
            if (automatic && !CanAutoFreeze(app, targets)) return false;
            var fresh = _registry.Reserve(app, targets);
            // 枚举期间已离开原窗，即使截图结束时又切回，也不再主动交接。
            if (foreground != 0 && NativeHelper.GetForegroundWindow() != foreground) foreground = 0;
            previews = await Task.Run(() => WindowPreview.PrepareAsync(fresh, preferences.BlurScreenshots, token), token);
            token.ThrowIfCancellationRequested();
            if (automatic && !CanAutoFreeze(app, targets)) return false;
            var covers = new List<WindowCover>(previews.Count);
            WindowCover? foregroundCover = null;
            foreach (var preview in previews)
            {
                token.ThrowIfCancellationRequested();
                var key = preview.Key;
                var cover = new WindowCover(preview, app, Settings, () => ResumeFromWindow(key));
                _registry.Attach(key, cover);
                covers.Add(cover);
                cover.ShowPreview(automatic, foreground, token);
                if (!preview.Minimized && preview.Handle == foreground) foregroundCover = cover;
            }
            // 所有原窗仍可见、进程仍在运行。只等待这一批最慢的入场，不按窗口串行等待。
            // 换序单独限时；所有窗口就位后再给动画 Tick 留出 2 秒兜底时间。
            long started = Stopwatch.GetTimestamp();
            bool placed = false;
            while (true)
            {
                // 各窗都要检查淡入是否超时，不能因第一扇窗的边光尚未结束就跳过其余窗口。
                bool ready = true;
                foreach (var cover in covers) ready &= cover.ReadyToHide;
                if (ready) break;
                if (!placed)
                {
                    placed = true;
                    // 不能短路：本轮已就位的窗口各自立即开始入场。
                    foreach (var cover in covers) placed &= cover.TryStartPreview(token);
                    if (placed) started = Stopwatch.GetTimestamp();
                    else if (Stopwatch.GetElapsedTime(started) >= TimeSpan.FromMilliseconds(600)) return false;
                }
                else if (Stopwatch.GetElapsedTime(started) >= TimeSpan.FromSeconds(2)) break;
                await Task.Delay(15, token);
                token.ThrowIfCancellationRequested();
                if (automatic && !CanAutoFreeze(app, targets)) return false;
                // 原进程仍在运行，可能再次锁鼠标。复用已有等待，不另设计时器。
                foregroundCover?.CheckMouse(token);
            }
            foreach (var cover in covers) cover.FinishPreview();
            token.ThrowIfCancellationRequested();
            if (!_registry.AllAlive(app) || !covers.TrueForAll(c => c.CanHide)) return false;
            if (automatic && !CanAutoFreeze(app, targets)) return false;
            foreach (var cover in covers)
            {
                cover.HideOriginal();
                token.ThrowIfCancellationRequested();
            }
            // 激活可能触发重绘或改变层序，不能插在整批检查与隐藏之间。只在请求发完后尝试一次。
            foregroundCover?.TryHandoffAfterHideRequest();
            token.ThrowIfCancellationRequested(); // 交接可能同步触发恢复，已释放的会话不能再查 AllHidden。

            // 异步隐藏必须在挂起进程前处理完。无响应则回滚，而不是把 UI 一并卡住。
            long deadline = Environment.TickCount64 + 600;
            while (!_registry.AllHidden(app))
            {
                if (Environment.TickCount64 >= deadline) throw new TimeoutException(Localization.Get("WindowError"));
                await Task.Delay(15, token);
                token.ThrowIfCancellationRequested();
                foregroundCover?.CheckMouse(token);
            }
            token.ThrowIfCancellationRequested();
            if (!covers.TrueForAll(c => c.CanCommit)) return false;
            if (automatic && !CanAutoFreeze(app, targets)) return false;
            _registry.Commit(app, automatic);
            committed = true;
            foregroundCover?.CheckMouse(final: true);
            return true;
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { return false; }
        catch (Exception ex) { Report("FreezeError", ex); return false; }
        finally
        {
            foreach (var preview in previews) preview.Dispose();
            if (!committed && !_disposed)
            {
                if (_registry.Contains(app) && !app.NeedsRetry) _registry.Release(app);
                if (app.NeedsRetry) Report("RestoreError");
                app.Observation.Reset();
            }
            if (app.Busy) app.State = FreezeState.Running;
            _preparingOptions = null;
            _preparation = null;
        }
    }

    private bool CanAutoFreeze(TargetApp app, List<ProcessTarget> targets)
    {
        int foreground = _foreground();
        return app.AutoFreeze && foreground != 0 && targets.All(t => t.Key.Pid != foreground) &&
               app.Observation.Due(_now(), app.TimeoutSeconds) &&
               app.Observation.Matches(targets.Where(t => StringComparer.OrdinalIgnoreCase.Equals(t.Path, app.ExePath)).Select(t => t.Key));
    }

    private void ResumeFromWindow(ProcessKey key)
    {
        if (_registry.OwnerOf(key) is { } owner) Unfreeze(owner, activate: true);
    }

    public bool Unfreeze(TargetApp app, bool activate = false)
    {
        CancelPreparation();
        if (_registry.Release(app, activate)) return true;
        Report("RestoreError");
        return false;
    }

    public bool RestoreAll()
    {
        CancelPreparation();
        bool ok = _registry.ReleaseAll();
        if (!ok) Report("RestoreError");
        return ok;
    }

    // 同一轮只采集一次进程表；未运行的程序不做全局路径扫描。重启重新计时。
    public async Task TickAsync()
    {
        if (_disposed || _checking || Busy || _now() < _nextCheck) return;
        _checking = true;
        var generation = _generation;
        try
        {
            if (!_registry.Reap()) Report("RestoreError");
            if (!_registry.HasSessions && !Settings.Whitelist.Any(a => a.AutoFreeze)) return;
            int activePid = _foreground();
            var automatic = _registry.AutomaticOwners(activePid);
            if (automatic.Length > 0)
            {
                foreach (var owner in automatic) Unfreeze(owner);
                return;
            }
            var watched = Settings.Whitelist.Where(a => a.AutoFreeze && !a.IsFrozen && !IsBlacklisted(a.ExePath)).ToArray();
            if (watched.Length == 0) return;
            var observed = await Task.Run(() =>
            {
                var catalog = NativeHelper.Snapshot();
                return watched.ToDictionary(a => a, a => catalog.Roots(a.ExePath).Select(t => t.Key).ToArray());
            });
            if (_disposed || Busy || generation != _generation) return;
            long now = _now();
            int foreground = _foreground();
            TargetApp? candidate = null;
            var current = Settings.Whitelist.ToHashSet();
            foreach (var (app, keys) in observed)
            {
                if (!current.Contains(app)) continue;
                if (!app.AutoFreeze || app.IsFrozen || !app.Observation.Observe(keys, foreground, now, app.TimeoutSeconds)) continue;
                if (candidate == null || app.Observation.LastActive < candidate.Observation.LastActive) candidate = app;
            }
            if (candidate != null) await FreezeAsync(candidate, automatic: true);
        }
        finally { _checking = false; }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelPreparation();
        _registry.Dispose();
        OverlayForm.FinishTransitions();
        _store.Dispose();
    }
}
