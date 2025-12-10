using WinTombstone;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;

namespace WinTombstone
{
    public class CoreManager
    {
        public AppSettings Settings { get; private set; }
        private readonly string _jsonPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.json");
        private readonly object _settingsLock = new object();

        // Key: App.ExePath, Value: List of Overlays
        private readonly Dictionary<string, List<OverlayForm>> _activeOverlays = new Dictionary<string, List<OverlayForm>>();

        // 系统核心进程黑名单（硬编码，不可在UI删除）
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

                // 确保语言设置有效
                if (string.IsNullOrEmpty(Settings.Language)) Settings.Language = "CN";
                Localization.CurrentLanguage = Settings.Language;

                // 初始化默认黑名单到用户配置（如果为空）
                if (Settings.Blacklist == null) Settings.Blacklist = new List<string>();

                // 优化：启动时检测实际进程状态，同步 IsFrozen
                // 因为 IsFrozen 不再保存到 JSON，所以需要根据系统实际情况判断
                if (Settings.Whitelist != null)
                {
                    foreach (var app in Settings.Whitelist)
                    {
                        app.IsFrozen = CheckIfAppIsActuallySuspended(app);
                    }
                }
            }
        }

        public void SaveSettings()
        {
            lock (_settingsLock)
            {
                try
                {
                    Settings.Language = Localization.CurrentLanguage;
                    var json = JsonSerializer.Serialize(Settings, new JsonSerializerOptions { WriteIndented = true });
                    File.WriteAllText(_jsonPath, json);
                }
                catch { }
            }
        }

        /// <summary>
        /// 检查应用下的进程是否处于挂起状态，用于启动时初始化状态
        /// </summary>
        private bool CheckIfAppIsActuallySuspended(TargetApp app)
        {
            try
            {
                var processes = GetProcessesByPath(app.ExePath);
                if (processes.Count == 0) return false;

                // 只要发现有一个相关进程被挂起，就认为该应用处于冻结状态
                foreach (var p in processes)
                {
                    if (IsProcessSuspended(p)) return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// 检查是否在黑名单中（包含系统硬编码和用户自定义）
        /// </summary>
        public bool IsBlacklisted(string exeName)
        {
            string name = Path.GetFileName(exeName).ToLower(); // 确保有扩展名
            if (SystemBlacklist.Contains(name)) return true;
            if (Settings.Blacklist.Any(b => b.Equals(name, StringComparison.OrdinalIgnoreCase))) return true;
            return false;
        }

        public void FreezeApp(TargetApp app)
        {
            Console.WriteLine($"[Core] 尝试冻结: {app.AppName}");

            // 安全检查：如果应用在黑名单中，强制移除并解冻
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

                // 修复：检查是否已经被其他程序冻结
                // 如果已冻结，直接 PrintWindow 会导致本程序卡死（等待目标窗口响应超时）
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
                    // 直接标记为冻结状态，不生成遮罩（无法截图），不再次调用 NtSuspendProcess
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
                        NativeHelper.GetWindowRect(hWnd, out NativeHelper.RECT rect);
                        if (rect.Width <= 0 || rect.Height <= 0) continue;

                        var overlay = CreateOverlayForWindow(app, hWnd, rect);
                        if (overlay != null) overlays.Add(overlay);
                    }
                }
                catch { }
            }
            return overlays;
        }

        private OverlayForm CreateOverlayForWindow(TargetApp app, IntPtr hWnd, NativeHelper.RECT rect)
        {
            IntPtr hPrev = NativeHelper.GetWindow(hWnd, NativeHelper.GW_HWNDPREV);
            Bitmap bmp = new Bitmap(rect.Width, rect.Height);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                IntPtr hdc = g.GetHdc();
                try
                {
                    // 注意：如果窗口已挂起，PrintWindow 会导致卡死。
                    // 必须在上层逻辑（FreezeApp）确保进程未挂起。
                    if (!NativeHelper.PrintWindow(hWnd, hdc, NativeHelper.PW_RENDERFULLCONTENT))
                        NativeHelper.PrintWindow(hWnd, hdc, 0);
                }
                finally { g.ReleaseHdc(hdc); }
            }

            NativeHelper.ShowWindow(hWnd, NativeHelper.SW_HIDE);

            var overlay = new OverlayForm(app, bmp, hWnd, UnfreezeApp, SaveSettings)
            {
                Location = new Point(rect.Left, rect.Top),
                Size = new Size(rect.Width, rect.Height)
            };

            overlay.Show();
            if (hPrev != IntPtr.Zero)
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
                NativeHelper.ShowWindow(originalHwnd, NativeHelper.SW_SHOW);
                NativeHelper.SetWindowPos(originalHwnd, IntPtr.Zero,
                    overlay.Location.X, overlay.Location.Y, 0, 0,
                    NativeHelper.SWP_NOSIZE | NativeHelper.SWP_NOZORDER | NativeHelper.SWP_SHOWWINDOW | NativeHelper.SWP_NOACTIVATE);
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

        /// <summary>
        /// 检查进程是否处于挂起状态 (WaitReason.Suspended)
        /// </summary>
        private bool IsProcessSuspended(Process process)
        {
            try
            {
                process.Refresh();
                // 遍历线程，只要发现有线程是因为 Suspended 而等待，通常意味着进程被挂起了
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
                // 权限不足或进程退出时可能会异常，默认视为未挂起
            }
            return false;
        }
    }
}