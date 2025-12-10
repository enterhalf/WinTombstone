using WinTombstone;
using System;
using System.Windows.Forms;

namespace WinTombstone
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) => FatalError(e.ExceptionObject as Exception);
            Application.ThreadException += (s, e) => FatalError(e.Exception);

            ApplicationConfiguration.Initialize();

            var tempCore = new CoreManager();
            tempCore.RestoreAll();

            Application.Run(new MainForm());
        }

        static void FatalError(Exception ex)
        {
            try
            {
                new CoreManager().RestoreAll();
            }
            catch { }

            MessageBox.Show("发生严重错误，已尝试恢复所有窗口。\n" + ex?.Message);
        }
    }
}