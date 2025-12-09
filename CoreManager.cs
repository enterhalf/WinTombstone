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
        private string _jsonPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.json");

        // Key: App.ExePath, Value: List of Overlays (该程序产生的所有遮罩窗口)
        private Dictionary<string, List<OverlayForm>> _activeOverlays = new Dictionary<string, List<OverlayForm>>();

        public event Action<TargetApp> AppStateChanged;

        public CoreManager()
        {
            LoadSettings();
        }

        public void LoadSettings()
        {
            if (File.Exists(_jsonPath))
            {
                try
                {
                    Settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_jsonPath));
                }
                catch
                {
                    Settings = new AppSettings();
                }
            }
            else
            {
                Settings = new AppSettings();
            }
        }

        public void SaveSettings()
        {
            try
            {
                var json = JsonSerializer.Serialize(Settings, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_jsonPath, json);
            }
            catch { }
        }

        // 辅助：根据路径获取所有正在运行的相关进程
        private List<Process> GetProcessesByPath(string exePath)
        {
            string targetName = Path.GetFileNameWithoutExtension(exePath);
            var candidates = Process.GetProcessesByName(targetName);
            var results = new List<Process>();

            foreach (var p in candidates)
            {
                try
                {
                    // 严格比对路径，防止同名不同目录的程序误伤
                    if (p.MainModule != null &&
                        string.Equals(p.MainModule.FileName, exePath, StringComparison.OrdinalIgnoreCase))
                    {
                        results.Add(p);
                    }
                }
                catch
                {
                    // 权限不足或其他原因无法读取路径的，忽略
                }
            }
            return results;
        }

        public void FreezeApp(TargetApp app)
        {
            Console.WriteLine($"[Core] 尝试冻结: {app.AppName}");

            if (_activeOverlays.ContainsKey(app.ExePath))
            {
                Console.WriteLine("[Core] 已经在冻结列表中，跳过。");
                return;
            }

            try
            {
                // 1. 找到该程序对应的所有进程
                var processes = GetProcessesByPath(app.ExePath);
                if (processes.Count == 0)
                {
                    Console.WriteLine("[Core] 未找到运行中的进程。");
                    app.IsFrozen = false;
                    AppStateChanged?.Invoke(app);
                    return;
                }

                var overlays = new List<OverlayForm>();

                // 2. 遍历所有进程，找到所有可见窗口，生成遮罩
                foreach (var p in processes)
                {
                    var windows = NativeHelper.GetVisibleWindowsForProcess(p.Id);
                    foreach (var hWnd in windows)
                    {
                        NativeHelper.GetWindowRect(hWnd, out NativeHelper.RECT rect);
                        if (rect.Width <= 0 || rect.Height <= 0) continue;

                        // 核心修改：在隐藏原窗口前，获取它在Z序上的前一个窗口（Previous Sibling）
                        // 这样我们可以把Overlay插到同样的位置，保证"无感"，不弹窗到最前
                        IntPtr hPrev = NativeHelper.GetWindow(hWnd, NativeHelper.GW_HWNDPREV);

                        // 截图
                        Bitmap bmp = new Bitmap(rect.Width, rect.Height);
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            IntPtr hdc = g.GetHdc();
                            try
                            {
                                bool success = NativeHelper.PrintWindow(hWnd, hdc, NativeHelper.PW_RENDERFULLCONTENT);
                                if (!success) NativeHelper.PrintWindow(hWnd, hdc, 0);
                            }
                            finally
                            {
                                g.ReleaseHdc(hdc);
                            }
                        }

                        // 隐藏原窗口
                        NativeHelper.ShowWindow(hWnd, NativeHelper.SW_HIDE);

                        // 创建遮罩
                        var overlay = new OverlayForm(app, bmp, hWnd, UnfreezeApp);
                        overlay.Location = new Point(rect.Left, rect.Top);
                        overlay.Size = new Size(rect.Width, rect.Height);

                        // 显示窗口（由于重写了ShowWithoutActivation，此处不会抢焦点）
                        overlay.Show();

                        // 核心修改：调整Z序
                        // 如果原窗口上面有其他窗口(hPrev != 0)，我们将Overlay插入到那个窗口后面
                        // 从而实现 Overlay 完美替代原窗口在堆叠中的位置
                        if (hPrev != IntPtr.Zero)
                        {
                            NativeHelper.SetWindowPos(overlay.Handle, hPrev, 0, 0, 0, 0,
                                NativeHelper.SWP_NOMOVE | NativeHelper.SWP_NOSIZE | NativeHelper.SWP_NOACTIVATE);
                        }

                        overlays.Add(overlay);
                    }
                }

                // 3. 记录遮罩列表
                if (overlays.Count > 0)
                {
                    _activeOverlays[app.ExePath] = overlays;
                }

                // 4. 挂起所有进程
                foreach (var p in processes)
                {
                    NativeHelper.NtSuspendProcess(p.Handle);
                }

                app.IsFrozen = true;
                AppStateChanged?.Invoke(app);
                Console.WriteLine($"[Core] {app.AppName} 冻结成功，共 {overlays.Count} 个窗口。");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Core] 冻结失败: {ex.Message}");
                MessageBox.Show($"冻结失败: {ex.Message}");
                UnfreezeApp(app); // 尝试回滚
            }
        }

        public void UnfreezeApp(TargetApp app)
        {
            Console.WriteLine($"[Core] 尝试解冻: {app.AppName}");

            // 1. 恢复进程
            var processes = GetProcessesByPath(app.ExePath);
            foreach (var p in processes)
            {
                try
                {
                    NativeHelper.NtResumeProcess(p.Handle);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Core] 恢复进程 {p.Id} 失败: {ex.Message}");
                }
            }

            // 2. 恢复窗口显示 & 位置
            if (_activeOverlays.ContainsKey(app.ExePath))
            {
                var overlays = _activeOverlays[app.ExePath];
                foreach (var overlay in overlays)
                {
                    try
                    {
                        IntPtr originalHwnd = overlay.OriginalWindowHandle;

                        // 恢复窗口可见
                        NativeHelper.ShowWindow(originalHwnd, NativeHelper.SW_SHOW);

                        // 应用 Overlay 的新位置到原窗口
                        // 注意：这里使用 SWP_NOACTIVATE，防止解冻后台程序时突然弹窗抢焦点
                        NativeHelper.SetWindowPos(originalHwnd, (IntPtr)0,
                            overlay.Location.X, overlay.Location.Y, 0, 0,
                            NativeHelper.SWP_NOSIZE | NativeHelper.SWP_NOZORDER | NativeHelper.SWP_SHOWWINDOW | NativeHelper.SWP_NOACTIVATE);

                        // 关闭遮罩
                        if (!overlay.IsDisposed) overlay.Close();
                    }
                    catch { }
                }
                _activeOverlays.Remove(app.ExePath);
            }

            app.IsFrozen = false;
            app.LastActiveTime = DateTime.Now;
            AppStateChanged?.Invoke(app);
            Console.WriteLine($"[Core] {app.AppName} 解冻完成。");
        }

        public void RestoreAll()
        {
            Console.WriteLine("[Core] 执行 RestoreAll...");
            if (Settings?.Whitelist == null) return;

            // 遍历所有被标记为冻结的 App 进行解冻
            foreach (var app in Settings.Whitelist.Where(a => a.IsFrozen).ToList())
            {
                UnfreezeApp(app);
            }
        }
    }
}