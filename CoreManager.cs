using System.Diagnostics;
using System.Text.Json;
using System.Runtime.InteropServices;

namespace WinTombstone
{
    public class CoreManager
    {
        public AppSettings Settings { get; private set; }
        private readonly string _jsonPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.json");
        private readonly object _settingsLock = new object();

        private readonly Dictionary<string, List<OverlayForm>> _activeOverlays = new Dictionary<string, List<OverlayForm>>();
        private CancellationTokenSource _saveCts;

        public static readonly List<string> SystemBlacklist = new List<string>
        {
            "explorer.exe",
            "taskmgr.exe",
            "wintombstone.exe",
            "searchui.exe",
            "searchapp.exe",
            "shellexperiencehost.exe",
            "lockapp.exe"
        };

        public event Action<TargetApp> AppStateChanged;

        public CoreManager()
        {
            LoadSettings();
        }

        public void LoadSettings()
        {
            lock (_settingsLock)
            {
                if (File.Exists(_jsonPath))
                {
                    try
                    {
                        string json = File.ReadAllText(_jsonPath);
                        Settings = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
                    }
                    catch { Settings = new AppSettings(); }
                }
                else
                {
                    Settings = new AppSettings();
                }

                if (string.IsNullOrEmpty(Settings.Language)) Settings.Language = "CN";
                Localization.CurrentLanguage = Settings.Language;

                if (Settings.Blacklist == null) Settings.Blacklist = new List<string>();
                if (Settings.LinkedApps == null) Settings.LinkedApps = new Dictionary<string, List<string>>();

                if (Settings.Whitelist != null)
                {
                    foreach (var app in Settings.Whitelist)
                    {
                        app.IsFrozen = CheckIfAppIsActuallySuspended(app);
                    }
                }
            }
        }

        public void SaveSettings(bool forceImmediate = false)
        {
            // 1. 如果不是强制保存，取消之前的挂起任务（防抖）
            if (!forceImmediate)
            {
                _saveCts?.Cancel();
                _saveCts = new CancellationTokenSource();
            }

            var token = _saveCts?.Token ?? CancellationToken.None;

            Task.Run(async () =>
            {
                try
                {
                    // 2. 防抖延迟：如果 500ms 内有新请求，本次保存将被取消
                    if (!forceImmediate)
                    {
                        await Task.Delay(500, token);
                        if (token.IsCancellationRequested) return;
                    }

                    string json;
                    // 3. 序列化过程加锁（内存操作，很快）
                    lock (_settingsLock)
                    {
                        Settings.Language = Localization.CurrentLanguage;
                        json = JsonSerializer.Serialize(Settings, new JsonSerializerOptions { WriteIndented = true });
                    }

                    // 4. 原子写入：先写入临时文件，再移动替换
                    // 这样做可以防止写入中断导致文件损坏
                    string tempPath = _jsonPath + ".tmp";

                    // 异步写入磁盘（IO操作，不阻塞UI）
                    await File.WriteAllTextAsync(tempPath, json, CancellationToken.None);

                    // 文件移动/替换是原子操作
                    if (File.Exists(_jsonPath)) File.Delete(_jsonPath);
                    File.Move(tempPath, _jsonPath);

                    // System.Diagnostics.Debug.WriteLine($"[Core] Settings saved. Immediate: {forceImmediate}");
                }
                catch (OperationCanceledException)
                {
                    // 忽略被取消的任务
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Core] 保存设置失败: {ex.Message}");
                }
            });
        }

        private bool CheckIfAppIsActuallySuspended(TargetApp app)
        {
            try
            {
                var processes = GetProcessesByPath(app.ExePath);
                if (processes.Count == 0) return false;
                foreach (var p in processes)
                {
                    if (IsProcessSuspended(p)) return true;
                }
            }
            catch { }
            return false;
        }

        public bool IsBlacklisted(string exeName)
        {
            string name = Path.GetFileName(exeName).ToLower();
            if (SystemBlacklist.Contains(name)) return true;
            if (Settings.Blacklist.Any(b => b.Equals(name, StringComparison.OrdinalIgnoreCase))) return true;
            return false;
        }

        public void FreezeApp(TargetApp app)
        {
            Console.WriteLine($"[Core] 尝试冻结: {app.AppName}");

            if (IsBlacklisted(app.ExePath) || IsBlacklisted(app.AppName + ".exe"))
            {
                UnfreezeApp(app);
                return;
            }

            if (_activeOverlays.ContainsKey(app.ExePath)) return;

            try
            {
                var processes = GetProcessesByPath(app.ExePath);

                if (processes.Count == 0)
                {
                    UpdateAppState(app, false);
                    return;
                }

                bool isExternallySuspended = false;
                foreach (var p in processes)
                {
                    if (IsProcessSuspended(p))
                    {
                        isExternallySuspended = true;
                        break;
                    }
                }

                if (isExternallySuspended)
                {
                    Console.WriteLine($"[Core] 检测到 {app.AppName} 已处于被挂起状态，跳过截图与操作，同步状态。");
                    UpdateAppState(app, true);
                    return;
                }

                var overlays = GenerateOverlaysForProcesses(app, processes);
                if (overlays.Count > 0)
                {
                    _activeOverlays[app.ExePath] = overlays;
                }

                foreach (var p in processes)
                {
                    try
                    {
                        if (!p.HasExited)
                            NativeHelper.NtSuspendProcess(p.Handle);
                    }
                    catch { }
                }

                string mainExeName = Path.GetFileName(app.ExePath).ToLower();
                if (Settings.LinkedApps != null && Settings.LinkedApps.ContainsKey(mainExeName))
                {
                    var linkedList = Settings.LinkedApps[mainExeName];
                    foreach (var linkedExe in linkedList)
                    {
                        SuspendProcessByName(linkedExe);
                    }
                }

                UpdateAppState(app, true);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Core] 冻结失败: {ex.Message}");
                UnfreezeApp(app);
            }
        }

        public void UnfreezeApp(TargetApp app)
        {
            Console.WriteLine($"[Core] 尝试解冻: {app.AppName}");

            var processes = GetProcessesByPath(app.ExePath);
            foreach (var p in processes)
            {
                try
                {
                    if (!p.HasExited)
                        NativeHelper.NtResumeProcess(p.Handle);
                }
                catch { }
            }

            string mainExeName = Path.GetFileName(app.ExePath).ToLower();
            if (Settings.LinkedApps != null && Settings.LinkedApps.ContainsKey(mainExeName))
            {
                var linkedList = Settings.LinkedApps[mainExeName];
                foreach (var linkedExe in linkedList)
                {
                    ResumeProcessByName(linkedExe);
                }
            }

            if (_activeOverlays.TryGetValue(app.ExePath, out var overlays))
            {
                foreach (var overlay in overlays)
                {
                    RestoreOriginalWindow(overlay);
                }
                _activeOverlays.Remove(app.ExePath);
            }

            app.LastActiveTime = DateTime.Now;
            UpdateAppState(app, false);
        }

        private void SuspendProcessByName(string exeName)
        {
            if (string.IsNullOrWhiteSpace(exeName)) return;
            if (IsBlacklisted(exeName)) return;

            string nameNoExt = Path.GetFileNameWithoutExtension(exeName);
            try
            {
                var processes = Process.GetProcessesByName(nameNoExt);
                foreach (var p in processes)
                {
                    try
                    {
                        if (!p.HasExited)
                        {
                            NativeHelper.NtSuspendProcess(p.Handle);
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        private void ResumeProcessByName(string exeName)
        {
            if (string.IsNullOrWhiteSpace(exeName)) return;
            string nameNoExt = Path.GetFileNameWithoutExtension(exeName);
            try
            {
                var processes = Process.GetProcessesByName(nameNoExt);
                foreach (var p in processes)
                {
                    try
                    {
                        if (!p.HasExited)
                        {
                            NativeHelper.NtResumeProcess(p.Handle);
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        public void RestoreAll()
        {
            if (Settings?.Whitelist == null) return;
            foreach (var app in Settings.Whitelist.Where(a => a.IsFrozen).ToList())
            {
                UnfreezeApp(app);
            }
        }

        private List<OverlayForm> GenerateOverlaysForProcesses(TargetApp app, List<Process> processes)
        {
            var overlays = new List<OverlayForm>();

            foreach (var p in processes)
            {
                try
                {
                    if (p.HasExited) continue;
                    var windows = NativeHelper.GetVisibleWindowsForProcess(p.Id);
                    foreach (var hWnd in windows)
                    {
                        if (!NativeHelper.IsTaskbarWindow(hWnd)) continue;

                        NativeHelper.RECT rect;
                        bool isMinimized = NativeHelper.IsIconic(hWnd);

                        if (isMinimized)
                        {
                            // 获取最小化窗口的还原位置
                            NativeHelper.WINDOWPLACEMENT placement = new NativeHelper.WINDOWPLACEMENT();
                            placement.length = Marshal.SizeOf(placement);
                            NativeHelper.GetWindowPlacement(hWnd, ref placement);
                            rect = placement.rcNormalPosition;
                        }
                        else
                        {
                            NativeHelper.GetWindowRect(hWnd, out rect);
                        }

                        if (rect.Width <= 0 || rect.Height <= 0) continue;

                        var overlay = CreateOverlayForWindow(app, hWnd, rect, isMinimized);
                        if (overlay != null) overlays.Add(overlay);
                    }
                }
                catch { }
            }
            return overlays;
        }

        private OverlayForm CreateOverlayForWindow(TargetApp app, IntPtr hWnd, NativeHelper.RECT rect, bool isMinimized)
        {
            IntPtr hPrev = NativeHelper.GetWindow(hWnd, NativeHelper.GW_HWNDPREV);
            Bitmap bmp = new Bitmap(rect.Width, rect.Height);

            // 只有未最小化时才截图，否则保留黑底
            if (!isMinimized)
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    IntPtr hdc = g.GetHdc();
                    try
                    {
                        if (!NativeHelper.PrintWindow(hWnd, hdc, NativeHelper.PW_RENDERFULLCONTENT))
                            NativeHelper.PrintWindow(hWnd, hdc, 0);
                    }
                    finally { g.ReleaseHdc(hdc); }
                }
            }

            NativeHelper.ShowWindow(hWnd, NativeHelper.SW_HIDE);

            var overlay = new OverlayForm(app, bmp, hWnd, UnfreezeApp, () => SaveSettings())
            {
                Location = new Point(rect.Left, rect.Top),
                Size = new Size(rect.Width, rect.Height),
                StartPosition = FormStartPosition.Manual // 确保 Location 生效
            };

            if (isMinimized)
            {
                // 关键修改：如果是最小化的，创建 Overlay 后直接设为最小化
                // 这样它会出现在任务栏，但不会在屏幕中间闪烁
                overlay.WindowState = FormWindowState.Minimized;
            }

            overlay.Show();

            // 只有非最小化窗口才需要调整 Z 序
            // 最小化窗口由操作系统管理任务栏堆叠，不需要手动插队
            if (hPrev != IntPtr.Zero && !isMinimized)
            {
                NativeHelper.SetWindowPos(overlay.Handle, hPrev, 0, 0, 0, 0,
                    NativeHelper.SWP_NOMOVE | NativeHelper.SWP_NOSIZE | NativeHelper.SWP_NOACTIVATE);
            }
            return overlay;
        }

        private void RestoreOriginalWindow(OverlayForm overlay)
        {
            try
            {
                IntPtr originalHwnd = overlay.OriginalWindowHandle;

                // 检查 Overlay 是否被用户最小化了
                // 如果是最小化的，overlay.Location 会是 (-32000, -32000) 这种屏幕外坐标
                bool isOverlayMinimized = overlay.WindowState == FormWindowState.Minimized;

                // 先显示窗口 (如果是最小化的，它现在是 Visible 但 Minimized)
                NativeHelper.ShowWindow(originalHwnd, NativeHelper.SW_SHOW);

                // 如果原窗口是最小化的，或者 Overlay 当前是最小化的
                // 我们都执行还原操作，而不是同步位置
                if (NativeHelper.IsIconic(originalHwnd) || isOverlayMinimized)
                {
                    // 执行还原 + 强制前台
                    NativeHelper.ShowWindow(originalHwnd, NativeHelper.SW_RESTORE);
                    NativeHelper.SetForegroundWindow(originalHwnd);
                }
                else
                {
                    // 对于正常的窗口：同步 Overlay 的位置到原窗口
                    // 仅当 Overlay 在屏幕上正常显示时才同步位置，避免把窗口扔到屏幕外
                    NativeHelper.SetWindowPos(originalHwnd, IntPtr.Zero,
                        overlay.Location.X, overlay.Location.Y, 0, 0,
                        NativeHelper.SWP_NOSIZE | NativeHelper.SWP_NOZORDER | NativeHelper.SWP_SHOWWINDOW | NativeHelper.SWP_NOACTIVATE);
                }

                overlay.Close();
            }
            catch { }
        }

        private void UpdateAppState(TargetApp app, bool isFrozen)
        {
            app.IsFrozen = isFrozen;
            AppStateChanged?.Invoke(app);
        }

        private List<Process> GetProcessesByPath(string exePath)
        {
            var result = new List<Process>();
            string targetName = Path.GetFileNameWithoutExtension(exePath);
            var rootProcesses = Process.GetProcessesByName(targetName)
                .Where(p =>
                {
                    try { return string.Equals(p.MainModule?.FileName, exePath, StringComparison.OrdinalIgnoreCase); }
                    catch { return false; }
                })
                .ToList();

            if (rootProcesses.Count == 0) return result;

            var parentChildMap = NativeHelper.GetProcessParentChildrenMap();
            var pidsToProcess = new Queue<int>(rootProcesses.Select(p => p.Id));
            var allPids = new HashSet<int>(rootProcesses.Select(p => p.Id));

            while (pidsToProcess.Count > 0)
            {
                int currentPid = pidsToProcess.Dequeue();
                if (parentChildMap.TryGetValue(currentPid, out var children))
                {
                    foreach (var childId in children)
                    {
                        if (allPids.Add(childId)) pidsToProcess.Enqueue(childId);
                    }
                }
            }

            foreach (var pid in allPids)
            {
                try
                {
                    var p = Process.GetProcessById(pid);
                    if (!p.HasExited) result.Add(p);
                }
                catch { }
            }
            return result;
        }

        private bool IsProcessSuspended(Process process)
        {
            try
            {
                process.Refresh();
                foreach (ProcessThread thread in process.Threads)
                {
                    if (thread.ThreadState == System.Diagnostics.ThreadState.Wait &&
                        thread.WaitReason == ThreadWaitReason.Suspended)
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }
    }
}