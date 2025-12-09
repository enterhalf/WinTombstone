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

        // 新增：状态变更事件，用于通知UI刷新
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

                // 1. 截图
                NativeHelper.GetWindowRect(hWnd, out NativeHelper.RECT rect);
                if (rect.Width <= 0 || rect.Height <= 0)
                {
                    Console.WriteLine("[Core] 窗口尺寸无效。");
                    return;
                }

                Bitmap bmp = new Bitmap(rect.Width, rect.Height);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(rect.Left, rect.Top, 0, 0, new Size(rect.Width, rect.Height));
                }
                Console.WriteLine("[Core] 截图完成。");

                // 2. 隐藏原窗口
                NativeHelper.ShowWindow(hWnd, NativeHelper.SW_HIDE);

                // 3. 挂起进程
                NativeHelper.NtSuspendProcess(p.Handle);
                Console.WriteLine("[Core] 进程已挂起 (NtSuspendProcess)。");

                if (Settings.FreezeChildProcesses)
                {
                    SuspendChildProcesses(app.ProcessId);
                }

                // 4. 显示替代窗口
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

                // 3. 确保原窗口回到最前
                NativeHelper.SetWindowPos(app.OriginalWindowHandle, (IntPtr)0, 0, 0, 0, 0, NativeHelper.SWP_SHOWWINDOW | 0x0001 | 0x0002);

                // 4. 关闭覆盖层
                if (_activeOverlays.ContainsKey(app.ExePath))
                {
                    var overlay = _activeOverlays[app.ExePath];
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
        }

        private void ResumeChildProcesses(int pid)
        {
            Console.WriteLine($"[Core] 恢复子进程 (父PID: {pid})...");
        }
    }
}