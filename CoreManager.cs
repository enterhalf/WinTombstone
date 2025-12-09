using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Management; // 需要 NuGet 安装 System.Management
using System.Text.Json;
using System.Windows.Forms;

namespace AppFreezer
{
    public class CoreManager
    {
        public AppSettings Settings { get; private set; }
        private string _jsonPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.json");

        // 存储正在显示的覆盖窗口：Key是App的ExePath或其他唯一ID
        private Dictionary<string, OverlayForm> _activeOverlays = new Dictionary<string, OverlayForm>();

        public CoreManager()
        {
            LoadSettings();
        }

        public void LoadSettings()
        {
            if (File.Exists(_jsonPath))
            {
                try { Settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_jsonPath)); }
                catch { Settings = new AppSettings(); }
            }
            else
            {
                Settings = new AppSettings();
            }
        }

        public void SaveSettings()
        {
            var json = JsonSerializer.Serialize(Settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_jsonPath, json);
        }

        // 核心：冻结操作
        public void FreezeApp(TargetApp app)
        {
            if (app.IsFrozen) return;

            try
            {
                Process p = Process.GetProcessById(app.ProcessId);
                IntPtr hWnd = p.MainWindowHandle;

                // 1. 截图
                NativeHelper.GetWindowRect(hWnd, out NativeHelper.RECT rect);
                if (rect.Width <= 0 || rect.Height <= 0) return;

                Bitmap bmp = new Bitmap(rect.Width, rect.Height);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(rect.Left, rect.Top, 0, 0, new Size(rect.Width, rect.Height));
                }

                // 2. 隐藏原窗口
                NativeHelper.ShowWindow(hWnd, NativeHelper.SW_HIDE);

                // 3. 挂起进程
                NativeHelper.NtSuspendProcess(p.Handle);

                // 处理子进程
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
            }
            catch (Exception ex)
            {
                MessageBox.Show($"冻结失败: {ex.Message}");
            }
        }

        // 核心：解冻操作
        public void UnfreezeApp(TargetApp app)
        {
            if (!app.IsFrozen) return;

            try
            {
                Process p = Process.GetProcessById(app.ProcessId);

                // 1. 恢复进程
                NativeHelper.NtResumeProcess(p.Handle);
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
                app.LastActiveTime = DateTime.Now; // 重置计时
            }
            catch (Exception ex)
            {
                // 如果进程已死，清理状态
                app.IsFrozen = false;
            }
        }

        // 恢复所有（用于异常退出）
        public void RestoreAll()
        {
            foreach (var app in Settings.Whitelist.Where(a => a.IsFrozen))
            {
                UnfreezeApp(app);
            }
        }

        private void SuspendChildProcesses(int pid)
        {
            // 使用 WMI 查找子进程 (需引用 System.Management)
            // 简单起见，这里只展示逻辑结构。实际需遍历 ManagementObjectSearcher
            // query: "Select * From Win32_Process Where ParentProcessID=" + pid
        }

        private void ResumeChildProcesses(int pid)
        {
            // 同上，反向操作
        }
    }
}