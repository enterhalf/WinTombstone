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
                var processes = GetProcessesByPath(app.ExePath);
                if (processes.Count == 0)
                {
                    UpdateAppState(app, false);
                    return;
                }

                var overlays = GenerateOverlaysForProcesses(app, processes);

                if (overlays.Count > 0)
                {
                    _activeOverlays[app.ExePath] = overlays;
                }

                // 挂起进程
                foreach (var p in processes)
                {
                    NativeHelper.NtSuspendProcess(p.Handle);
                }

                UpdateAppState(app, true);
                Console.WriteLine($"[Core] {app.AppName} 冻结成功，共 {overlays.Count} 个窗口。");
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

            // 1. 恢复进程
            var processes = GetProcessesByPath(app.ExePath);
            foreach (var p in processes)
            {
                try { NativeHelper.NtResumeProcess(p.Handle); }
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
                var windows = NativeHelper.GetVisibleWindowsForProcess(p.Id);
                foreach (var hWnd in windows)
                {
                    // === 修改开始：增加过滤，只处理任务栏可见的主窗口 ===
                    if (!NativeHelper.IsTaskbarWindow(hWnd))
                    {
                        continue;
                    }
                    // === 修改结束 ===

                    NativeHelper.GetWindowRect(hWnd, out NativeHelper.RECT rect);
                    if (rect.Width <= 0 || rect.Height <= 0) continue;

                    var overlay = CreateOverlayForWindow(app, hWnd, rect);
                    if (overlay != null)
                    {
                        overlays.Add(overlay);
                    }
                }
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

        private List<Process> GetProcessesByPath(string exePath)
        {
            string targetName = Path.GetFileNameWithoutExtension(exePath);
            return Process.GetProcessesByName(targetName)
                .Where(p =>
                {
                    try { return string.Equals(p.MainModule?.FileName, exePath, StringComparison.OrdinalIgnoreCase); }
                    catch { return false; }
                })
                .ToList();
        }
    }
}