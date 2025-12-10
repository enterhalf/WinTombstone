using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;

namespace AppFreezer
{
    public class CoreManager
    {
        public AppSettings Settings { get; private set; }
        private readonly string _jsonPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.json");
        private readonly object _settingsLock = new object();

        // Key: App.ExePath, Value: List of Overlays
        private readonly Dictionary<string, List<OverlayForm>> _activeOverlays = new Dictionary<string, List<OverlayForm>>();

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
                        return;
                    }
                    catch { /* 忽略损坏的配置 */ }
                }
                Settings = new AppSettings();
            }
        }

        public void SaveSettings()
        {
            lock (_settingsLock)
            {
                try
                {
                    var json = JsonSerializer.Serialize(Settings, new JsonSerializerOptions { WriteIndented = true });
                    File.WriteAllText(_jsonPath, json);
                }
                catch { }
            }
        }

        public void FreezeApp(TargetApp app)
        {
            Console.WriteLine($"[Core] 尝试冻结: {app.AppName}");

            if (_activeOverlays.ContainsKey(app.ExePath)) return;

            try
            {
                // 获取进程树（包含主程序和所有子进程）
                var processes = GetProcessesByPath(app.ExePath);

                if (processes.Count == 0)
                {
                    UpdateAppState(app, false);
                    return;
                }

                // 为所有相关进程生成遮罩
                var overlays = GenerateOverlaysForProcesses(app, processes);

                if (overlays.Count > 0)
                {
                    _activeOverlays[app.ExePath] = overlays;
                }

                // 挂起所有进程（主进程+子进程）
                foreach (var p in processes)
                {
                    try
                    {
                        if (!p.HasExited)
                            NativeHelper.NtSuspendProcess(p.Handle);
                    }
                    catch { /* 进程可能已退出或无权限 */ }
                }

                UpdateAppState(app, true);
                Console.WriteLine($"[Core] {app.AppName} 冻结成功，涉及 {processes.Count} 个进程，{overlays.Count} 个窗口。");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Core] 冻结失败: {ex.Message}");
                MessageBox.Show($"冻结失败: {ex.Message}");
                UnfreezeApp(app); // 回滚
            }
        }

        public void UnfreezeApp(TargetApp app)
        {
            Console.WriteLine($"[Core] 尝试解冻: {app.AppName}");

            // 1. 恢复进程树
            var processes = GetProcessesByPath(app.ExePath);
            foreach (var p in processes)
            {
                try
                {
                    if (!p.HasExited)
                        NativeHelper.NtResumeProcess(p.Handle);
                }
                catch { /* 忽略无效句柄 */ }
            }

            // 2. 恢复窗口并关闭遮罩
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
            // 创建副本列表以避免集合修改异常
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
                        // 只处理任务栏可见的主窗口
                        if (!NativeHelper.IsTaskbarWindow(hWnd))
                        {
                            continue;
                        }

                        NativeHelper.GetWindowRect(hWnd, out NativeHelper.RECT rect);
                        if (rect.Width <= 0 || rect.Height <= 0) continue;

                        var overlay = CreateOverlayForWindow(app, hWnd, rect);
                        if (overlay != null)
                        {
                            overlays.Add(overlay);
                        }
                    }
                }
                catch { /* 进程访问权限或已退出 */ }
            }
            return overlays;
        }

        private OverlayForm CreateOverlayForWindow(TargetApp app, IntPtr hWnd, NativeHelper.RECT rect)
        {
            // 获取 Z序 前一个窗口
            IntPtr hPrev = NativeHelper.GetWindow(hWnd, NativeHelper.GW_HWNDPREV);

            // 截图
            Bitmap bmp = new Bitmap(rect.Width, rect.Height);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                IntPtr hdc = g.GetHdc();
                try
                {
                    if (!NativeHelper.PrintWindow(hWnd, hdc, NativeHelper.PW_RENDERFULLCONTENT))
                    {
                        NativeHelper.PrintWindow(hWnd, hdc, 0);
                    }
                }
                finally { g.ReleaseHdc(hdc); }
            }

            // 隐藏原窗口
            NativeHelper.ShowWindow(hWnd, NativeHelper.SW_HIDE);

            // 创建并显示遮罩
            var overlay = new OverlayForm(app, bmp, hWnd, UnfreezeApp)
            {
                Location = new Point(rect.Left, rect.Top),
                Size = new Size(rect.Width, rect.Height)
            };

            overlay.Show();

            // 恢复 Z序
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

                // 将原窗口移动到遮罩当前的位置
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

        /// <summary>
        /// 获取指定可执行路径的进程及其所有子进程（递归）
        /// </summary>
        private List<Process> GetProcessesByPath(string exePath)
        {
            var result = new List<Process>();

            // 1. 找到所有根进程（名称匹配且路径匹配）
            string targetName = Path.GetFileNameWithoutExtension(exePath);
            var rootProcesses = Process.GetProcessesByName(targetName)
                .Where(p =>
                {
                    try { return string.Equals(p.MainModule?.FileName, exePath, StringComparison.OrdinalIgnoreCase); }
                    catch { return false; }
                })
                .ToList();

            if (rootProcesses.Count == 0) return result;

            // 如果不需要冻结子进程，直接返回根进程 (根据配置可选，这里默认全部获取以满足需求)
            // if (!Settings.FreezeChildProcesses) return rootProcesses;

            // 2. 获取系统所有进程的父子映射表 (ParentID -> [ChildID, ChildID...])
            var parentChildMap = NativeHelper.GetProcessParentChildrenMap();

            // 3. 广度优先搜索 (BFS) 查找所有后代进程
            var pidsToProcess = new Queue<int>(rootProcesses.Select(p => p.Id));
            var allPids = new HashSet<int>(rootProcesses.Select(p => p.Id));

            while (pidsToProcess.Count > 0)
            {
                int currentPid = pidsToProcess.Dequeue();

                // 查找该PID的所有子PID
                if (parentChildMap.TryGetValue(currentPid, out var children))
                {
                    foreach (var childId in children)
                    {
                        if (allPids.Add(childId)) // 如果是新发现的子进程
                        {
                            pidsToProcess.Enqueue(childId);
                        }
                    }
                }
            }

            // 4. 将 PID 列表转换为 Process 对象列表
            foreach (var pid in allPids)
            {
                try
                {
                    var p = Process.GetProcessById(pid);
                    // 再次确认未退出
                    if (!p.HasExited)
                    {
                        result.Add(p);
                    }
                }
                catch
                {
                    // 进程可能在查找过程中结束了，忽略
                }
            }

            return result;
        }
    }
}