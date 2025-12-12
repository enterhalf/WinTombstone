using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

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
                    if (!forceImmediate)
                    {
                        await Task.Delay(500, token);
                        if (token.IsCancellationRequested) return;
                    }

                    string json;
                    lock (_settingsLock)
                    {
                        Settings.Language = Localization.CurrentLanguage;
                        json = JsonSerializer.Serialize(Settings, new JsonSerializerOptions { WriteIndented = true });
                    }

                    string tempPath = _jsonPath + ".tmp";
                    await File.WriteAllTextAsync(tempPath, json, CancellationToken.None);

                    if (File.Exists(_jsonPath)) File.Delete(_jsonPath);
                    File.Move(tempPath, _jsonPath);
                }
                catch { }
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

                // 检查是否已经是挂起状态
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

                // 生成截图覆盖层
                var overlays = GenerateOverlaysForProcesses(app, processes);
                if (overlays.Count > 0)
                {
                    _activeOverlays[app.ExePath] = overlays;
                }

                // 执行冻结操作
                foreach (var p in processes)
                {
                    bool suspended = false;
                    try
                    {
                        if (!p.HasExited)
                        {
                            // 1. 尝试标准 NT API
                            // 注意：对于原神等有保护的进程，访问 Handle 属性可能会抛出 Win32Exception (Access Denied)
                            NativeHelper.NtSuspendProcess(p.Handle);
                            suspended = true;
                        }
                    }
                    catch
                    {
                        // 忽略标准方法的错误
                    }

                    if (!suspended)
                    {
                        // 2. 如果标准方法失败（或访问拒绝），尝试 SUS64.dll
                        try
                        {
                            NativeHelper.Sus64Suspend(p.Id);
                            Console.WriteLine($"[Core] 使用 SUS64 冻结 PID: {p.Id}");
                        }
                        catch (DllNotFoundException)
                        {
                            Console.WriteLine("[Core] 冻结失败且未找到 SUS64.dll");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[Core] SUS64 冻结异常: {ex.Message}");
                        }
                    }
                }

                // 处理联动应用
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
                Console.WriteLine($"[Core] 冻结流程失败: {ex.Message}");
                UnfreezeApp(app);
            }
        }

        public void UnfreezeApp(TargetApp app)
        {
            Console.WriteLine($"[Core] 尝试解冻: {app.AppName}");

            var processes = GetProcessesByPath(app.ExePath);
            foreach (var p in processes)
            {
                bool resumed = false;
                try
                {
                    if (!p.HasExited)
                    {
                        // 1. 尝试标准 NT API
                        NativeHelper.NtResumeProcess(p.Handle);
                        resumed = true;
                    }
                }
                catch { }

                if (!resumed)
                {
                    // 2. 如果标准方法失败，尝试 SUS64.dll
                    try
                    {
                        NativeHelper.Sus64Resume(p.Id);
                        Console.WriteLine($"[Core] 使用 SUS64 解冻 PID: {p.Id}");
                    }
                    catch { }
                }
            }

            // 处理联动应用
            string mainExeName = Path.GetFileName(app.ExePath).ToLower();
            if (Settings.LinkedApps != null && Settings.LinkedApps.ContainsKey(mainExeName))
            {
                var linkedList = Settings.LinkedApps[mainExeName];
                foreach (var linkedExe in linkedList)
                {
                    ResumeProcessByName(linkedExe);
                }
            }

            // 移除覆盖层并恢复窗口位置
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
                    bool suspended = false;
                    try
                    {
                        if (!p.HasExited)
                        {
                            NativeHelper.NtSuspendProcess(p.Handle);
                            suspended = true;
                        }
                    }
                    catch { }

                    if (!suspended)
                    {
                        try { NativeHelper.Sus64Suspend(p.Id); } catch { }
                    }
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
                    bool resumed = false;
                    try
                    {
                        if (!p.HasExited)
                        {
                            NativeHelper.NtResumeProcess(p.Handle);
                            resumed = true;
                        }
                    }
                    catch { }

                    if (!resumed)
                    {
                        try { NativeHelper.Sus64Resume(p.Id); } catch { }
                    }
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
                StartPosition = FormStartPosition.Manual
            };

            if (isMinimized)
            {
                overlay.WindowState = FormWindowState.Minimized;
            }

            overlay.Show();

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
                bool isOverlayMinimized = overlay.WindowState == FormWindowState.Minimized;

                NativeHelper.ShowWindow(originalHwnd, NativeHelper.SW_SHOW);

                if (NativeHelper.IsIconic(originalHwnd) || isOverlayMinimized)
                {
                    NativeHelper.ShowWindow(originalHwnd, NativeHelper.SW_RESTORE);
                    NativeHelper.SetForegroundWindow(originalHwnd);
                }
                else
                {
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
            if (string.IsNullOrWhiteSpace(exePath)) return result;

            string targetName = Path.GetFileNameWithoutExtension(exePath);

            // 1. 优先尝试通过名称获取（速度快）
            var candidates = Process.GetProcessesByName(targetName).ToList();

            // 2. 如果通过名称没找到，尝试扫描所有进程（作为兜底，解决进程名与文件名不一致的情况）
            if (candidates.Count == 0)
            {
                try { candidates.AddRange(Process.GetProcesses()); } catch { }
            }

            // 去重，防止重复处理
            var distinctCandidates = candidates.GroupBy(p => p.Id).Select(g => g.First()).ToList();

            foreach (var p in distinctCandidates)
            {
                try
                {
                    // 使用安全方法检查进程状态，避免直接调用 .HasExited 导致原神报错
                    if (!IsProcessAliveSafe(p)) continue;

                    string currentPath = null;

                    // A. 尝试常规 .NET 方法 (MainModule)
                    try
                    {
                        currentPath = p.MainModule?.FileName;
                    }
                    catch { }

                    // B. 如果常规方法失败，使用 Native API 读取
                    if (string.IsNullOrEmpty(currentPath))
                    {
                        currentPath = GetSafeProcessPath(p.Id);
                    }

                    // 路径匹配
                    if (!string.IsNullOrEmpty(currentPath) &&
                        string.Equals(currentPath, exePath, StringComparison.OrdinalIgnoreCase))
                    {
                        result.Add(p);
                    }
                }
                catch
                {
                    // 忽略单个进程的检查错误
                }
            }

            if (result.Count == 0) return result;

            // 获取子进程逻辑
            var parentChildMap = NativeHelper.GetProcessParentChildrenMap();
            var pidsToProcess = new Queue<int>(result.Select(p => p.Id));
            var allPids = new HashSet<int>(result.Select(p => p.Id));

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

            // --- 修复部分 ---
            // 重新构建结果列表，确保只包含存活的进程
            var finalResult = new List<Process>();
            foreach (var pid in allPids)
            {
                try
                {
                    var p = Process.GetProcessById(pid);

                    // 关键修复：这里不能直接用 p.HasExited，否则受保护进程会抛出 Win32Exception
                    if (IsProcessAliveSafe(p))
                    {
                        finalResult.Add(p);
                    }
                }
                catch (ArgumentException)
                {
                    // 进程确实不存在了 (GetProcessById 抛出)
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    // 极端情况：连获取 Process 对象都被拒绝。
                    // 这种情况下我们无法将对象加入 List<Process>，只能跳过。
                    // 但通常 Win32Exception 发生在访问属性时，而不是 GetProcessById 时。
                }
                catch { }
            }
            return finalResult;
        }

        /// <summary>
        /// 安全地检查进程是否存活，兼容受保护的反作弊进程
        /// </summary>
        private bool IsProcessAliveSafe(Process p)
        {
            try
            {
                // 尝试常规方法
                return !p.HasExited;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // 捕获 Access Denied 异常 (通常是 Error Code 5)
                // 这意味着进程存在（否则会是 ArgumentException 或 InvalidOperation），但我们没有权限读取状态。
                // 使用 LIMITED_INFORMATION 权限再次确认它是否真的活着。
                return IsProcessRunningViaNative(p.Id);
            }
            catch (InvalidOperationException)
            {
                // 进程对象已失效
                return false;
            }
            catch
            {
                // 其他未知错误，保守返回 false
                return false;
            }
        }

        private bool IsProcessRunningViaNative(int pid)
        {
            IntPtr hProcess = IntPtr.Zero;
            try
            {
                // 使用 PROCESS_QUERY_LIMITED_INFORMATION (0x1000) 打开句柄
                // 这是绕过 Anti-Cheat 验证进程是否存在的标准方法
                hProcess = NativeHelper.OpenProcess(NativeHelper.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);

                // 如果能拿到句柄，说明进程肯定活着
                if (hProcess != IntPtr.Zero)
                {
                    // 可选：在这里还可以调用 GetExitCodeProcess 进一步确认，
                    // 但通常能 Open 成功且 pid 没被复用，就是活着的。
                    return true;
                }
            }
            catch { }
            finally
            {
                if (hProcess != IntPtr.Zero) NativeHelper.CloseHandle(hProcess);
            }

            // 如果连 Limited 权限都拿不到，但在 HasExited 抛出了 AccessDenied，
            // 99% 的情况是进程活着。为了不漏掉游戏，这里可以返回 true。
            // 但为了严谨，如果你确信 OpenProcess 失败意味着真的无法操作，返回 false 也可以。
            // 针对原神：OpenProcess(LIMITED) 通常是成功的。
            return false;
        }
        // 新增辅助函数：用于绕过权限限制获取进程路径
        private string GetSafeProcessPath(int pid)
        {
            IntPtr hProcess = IntPtr.Zero;
            try
            {
                // 使用 LIMITED_INFORMATION 权限打开进程，这是绕过 Anti-Cheat 读取路径的关键
                hProcess = NativeHelper.OpenProcess(NativeHelper.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (hProcess == IntPtr.Zero) return null;

                StringBuilder buffer = new StringBuilder(1024);
                int size = buffer.Capacity;

                // 使用 QueryFullProcessImageName 获取路径
                if (NativeHelper.QueryFullProcessImageName(hProcess, 0, buffer, ref size))
                {
                    return buffer.ToString();
                }
            }
            catch
            {
                return null;
            }
            finally
            {
                if (hProcess != IntPtr.Zero) NativeHelper.CloseHandle(hProcess);
            }
            return null;
        }
        private bool IsProcessSuspended(Process process)
        {
            try
            {
                // 对于受保护的进程，这里的 Threads 属性访问或 Refresh 操作可能会抛出 Access Denied
                // 如果抛出异常，我们假定它没有被挂起，或者我们无法检测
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
            catch
            {
                // 忽略反作弊保护导致的拒绝访问，返回 false 让程序尝试执行冻结流程
                return false;
            }
            return false;
        }
    }
}