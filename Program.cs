using System;
using System.Windows.Forms;

namespace AppFreezer
{
    static class Program
    {
        private static CoreManager _coreForRecovery;

        [STAThread]
        static void Main()
        {
            // 异常捕获
            AppDomain.CurrentDomain.UnhandledException += (s, e) => FatalError(e.ExceptionObject as Exception);
            Application.ThreadException += (s, e) => FatalError(e.Exception);

            ApplicationConfiguration.Initialize();

            // 可以在这里初始化 CoreManager 单例以便异常时访问，
            // 或者简单点，在 MainForm 里面做，但如果 MainForm 还没创建就挂了不需要恢复。
            // 实际上为了安全，可以在 Main 开始读取一次 json 并遍历恢复所有状态为 Frozen 的。

            var tempCore = new CoreManager();
            tempCore.RestoreAll(); // 启动时先清理上次可能的遗留

            Application.Run(new MainForm());
        }

        static void FatalError(Exception ex)
        {
            // 尝试恢复现场
            try
            {
                new CoreManager().RestoreAll();
            }
            catch { }

            MessageBox.Show("发生严重错误，已尝试恢复所有窗口。\n" + ex?.Message);
        }
    }
}