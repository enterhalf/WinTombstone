using System.ServiceProcess;

namespace WinTombstone
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            // 如果命令行参数包含 --service，则运行服务逻辑
            if (args != null && args.Length > 0 && args.Contains("--service"))
            {
                ServiceBase.Run(new SysService());
                return;
            }

            // 否则运行正常的 GUI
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
            MessageBox.Show($"Error: {ex.Message}\n\n{ex.StackTrace}", "WinTombstone Fatal", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}