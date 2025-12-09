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

        // 存储正在显示的覆盖窗口：Key是App的ExePath
        private Dictionary<string, OverlayForm> _activeOverlays = new Dictionary<string, OverlayForm>();

        // 状态变更事件，用于通知UI刷新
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
                    Console.WriteLine("[Settings] 配置已加载。");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Settings] 加载配置失败: {ex.Message}");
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
                Console.WriteLine("[Settings] 配置已保存。");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Settings] 保存配置失败: {ex.Message}");
            }
        }

        // 核心：冻结操作
        public void FreezeApp(TargetApp app)
        {
            Console.WriteLine($"[Core] 尝试冻结: {app.AppName} (PID: {app.ProcessId})");

            if (_activeOverlays.ContainsKey(app.ExePath))
            {
                Console.WriteLine($"[Core] 跳过：{app.AppName} 已经在冻结列表中。");
                return;
            }

            try
            {
                Process p;
                try
                {
                    p = Process.GetProcessById(app.ProcessId);
                }
                catch
                {
                    Console.WriteLine($"[Core] 无法找到进程 PID {app.ProcessId}，尝试通过路径查找...");
                    var candidates = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(app.ExePath));
                    if (candidates.Length > 0)
                    {
                        p = candidates[0];
                        app.ProcessId = p.Id;
                        Console.WriteLine($"[Core] 已更新 PID 为 {p.Id}");
                    }
                    else
                    {
                        Console.WriteLine("[Core] 进程未运行，无法冻结。");
                        app.IsFrozen = false;
                        AppStateChanged?.Invoke(app); // 通知UI更新状态
                        return;
                    }
                }

                IntPtr hWnd = p.MainWindowHandle;
                if (hWnd == IntPtr.Zero)
                {
                    Console.WriteLine("[Core] 该进程没有主窗口句柄，无法截图/冻结。");
                    return;
                }

                // 1. 获取窗口尺寸
                NativeHelper.GetWindowRect(hWnd, out NativeHelper.RECT rect);
                if (rect.Width <= 0 || rect.Height <= 0)
                {
                    Console.WriteLine("[Core] 窗口尺寸无效。");
                    return;
                }

                // 2. 截图 (修改：使用 PrintWindow 实现后台/遮挡截图)
                Bitmap bmp = new Bitmap(rect.Width, rect.Height);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    // 获取 Graphics 的设备上下文 (HDC)
                    IntPtr hdc = g.GetHdc();
                    try
                    {
                        // 优先尝试 PW_RENDERFULLCONTENT (0x02)，支持 Chrome/Electron 等现代应用后台截图
                        bool success = NativeHelper.PrintWindow(hWnd, hdc, NativeHelper.PW_RENDERFULLCONTENT);
                        if (!success)
                        {
                            // 如果失败，尝试标准模式 (0)
                            NativeHelper.PrintWindow(hWnd, hdc, 0);
                        }
                    }
                    finally
                    {
                        // 必须释放 HDC
                        g.ReleaseHdc(hdc);
                    }
                }
                Console.WriteLine("[Core] 截图完成 (后台模式)。");

                // 3. 隐藏原窗口
                NativeHelper.ShowWindow(hWnd, NativeHelper.SW_HIDE);

                // 4. 挂起进程
                NativeHelper.NtSuspendProcess(p.Handle);
                Console.WriteLine("[Core] 进程已挂起 (NtSuspendProcess)。");

                if (Settings.FreezeChildProcesses)
                {
                    SuspendChildProcesses(app.ProcessId);
                }

                // 5. 显示替代窗口
                var overlay = new OverlayForm(app, bmp, UnfreezeApp);
                overlay.Location = new Point(rect.Left, rect.Top);
                overlay.Size = new Size(rect.Width, rect.Height);
                overlay.Show();

                _activeOverlays[app.ExePath] = overlay;

                app.IsFrozen = true;
                app.OriginalWindowHandle = hWnd;

                // 触发事件通知UI
                AppStateChanged?.Invoke(app);

                Console.WriteLine($"[Core] {app.AppName} 冻结成功。");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Core] 冻结异常: {ex.Message}");
                MessageBox.Show($"冻结失败: {ex.Message}");
                app.IsFrozen = false;
                AppStateChanged?.Invoke(app);
            }
        }

        // 核心：解冻操作
        public void UnfreezeApp(TargetApp app)
        {
            Console.WriteLine($"[Core] 尝试解冻: {app.AppName}");

            if (!_activeOverlays.ContainsKey(app.ExePath) && !app.IsFrozen)
            {
                Console.WriteLine("[Core] 未处于冻结状态，跳过解冻。");
                return;
            }

            try
            {
                // 获取覆盖窗口对象以便读取当前位置（在关闭之前）
                OverlayForm overlay = null;
                if (_activeOverlays.ContainsKey(app.ExePath))
                {
                    overlay = _activeOverlays[app.ExePath];
                }

                Process p = Process.GetProcessById(app.ProcessId);

                // 1. 恢复进程
                NativeHelper.NtResumeProcess(p.Handle);
                Console.WriteLine("[Core] 进程已恢复 (NtResumeProcess)。");

                if (Settings.FreezeChildProcesses)
                {
                    ResumeChildProcesses(app.ProcessId);
                }

                // 2. 恢复窗口显示
                NativeHelper.ShowWindow(app.OriginalWindowHandle, NativeHelper.SW_SHOW);

                // 3. 恢复位置 (修改：读取 Overlay 拖动后的位置，并应用到原窗口)
                // 默认使用原窗口位置，如果 overlay 存在则使用 overlay 的位置
                int targetX = 0, targetY = 0;
                uint flags = NativeHelper.SWP_SHOWWINDOW | NativeHelper.SWP_NOSIZE;

                if (overlay != null)
                {
                    targetX = overlay.Location.X;
                    targetY = overlay.Location.Y;
                    // 注意：这里去掉了 SWP_NOMOVE (0x0002)，允许移动窗口
                }
                else
                {
                    // 如果找不到 overlay，则不移动窗口
                    flags |= NativeHelper.SWP_NOMOVE;
                }

                NativeHelper.SetWindowPos(app.OriginalWindowHandle, (IntPtr)0, targetX, targetY, 0, 0, flags);

                // 4. 关闭覆盖层
                if (overlay != null)
                {
                    if (!overlay.IsDisposed) overlay.Close();
                    _activeOverlays.Remove(app.ExePath);
                }

                app.IsFrozen = false;
                app.LastActiveTime = DateTime.Now;

                // 触发事件通知UI
                AppStateChanged?.Invoke(app);

                Console.WriteLine($"[Core] {app.AppName} 解冻成功。");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Core] 解冻异常 (可能是进程已结束): {ex.Message}");
                app.IsFrozen = false;
                if (_activeOverlays.ContainsKey(app.ExePath))
                {
                    _activeOverlays[app.ExePath].Close();
                    _activeOverlays.Remove(app.ExePath);
                }
                AppStateChanged?.Invoke(app);
            }
        }

        public void RestoreAll()
        {
            Console.WriteLine("[Core] 执行 RestoreAll...");
            if (Settings?.Whitelist == null) return;

            foreach (var app in Settings.Whitelist.Where(a => a.IsFrozen))
            {
                UnfreezeApp(app);
            }
        }

        private void SuspendChildProcesses(int pid)
        {
            Console.WriteLine($"[Core] 挂起子进程 (父PID: {pid})...");
            // 此处需要实现递归查找子进程逻辑，通常使用 ManagementObjectSearcher
        }

        private void ResumeChildProcesses(int pid)
        {
            Console.WriteLine($"[Core] 恢复子进程 (父PID: {pid})...");
        }
    }
}