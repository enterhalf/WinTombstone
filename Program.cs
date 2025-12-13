using System.ServiceProcess;

namespace WinTombstone
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            // 1. 服务主进程入口 (由 Windows 服务管理器启动)
            if (args != null && args.Length > 0 && args.Contains("--service"))
            {
                ServiceBase.Run(new SysService());
                return;
            }

            // 2. [关键修改] SYSTEM 权限 Worker 进程入口
            // 这是由服务启动的子进程，它拥有 SYSTEM 权限，负责实际的冻结操作
            if (args != null && args.Length > 0 && args.Contains("--sys-worker"))
            {
                // 直接进入 Worker 逻辑，不加载任何 UI
                SysService.RunWorkerLogic();
                return; // 这里的 return 极其重要，防止继续向下执行
            }

            // 3. 普通用户 UI 模式
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            AppDomain.CurrentDomain.UnhandledException += (s, e) => FatalError(e.ExceptionObject as Exception);
            Application.ThreadException += (s, e) => FatalError(e.Exception);

            Application.Run(new MainForm());
        }

        static void FatalError(Exception ex)
        {
            if (ex == null) return;
            try
            {
                MessageBox.Show($"Error: {ex.Message}\n\n{ex.StackTrace}", "WinTombstone Fatal", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }
    }
}