using System.Diagnostics;

namespace WinTombstone;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using var singleInstance = new Mutex(true, @"Local\WinTombstone.Main", out bool first);
        if (!first) { MessageBox.Show(Localization.Get("InUse"), "WinTombstone"); return; }

        EnableDiagnostics();
        AppDomain.CurrentDomain.UnhandledException += (_, e) => FatalError(e.ExceptionObject as Exception);
        Application.ThreadException += (_, e) => FatalError(e.Exception);
        try
        {
            NativeHelper.EnableDebugPrivilege();
            using var core = new CoreManager();
            using var main = new MainForm(core);
            Application.Run(main);
        }
        catch (Exception ex) { FatalError(ex); }
    }

    private static void EnableDiagnostics()
    {
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinTombstone"));
            var file = new FileInfo(Path.Combine(folder.FullName, "errors.log"));
            if (file.Exists && file.Length > 1024 * 1024) File.Move(file.FullName, file.FullName + ".old", overwrite: true);
            Trace.Listeners.Add(new TextWriterTraceListener(file.FullName) { TraceOutputOptions = TraceOptions.DateTime });
            Trace.AutoFlush = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.TraceWarning(ex.Message); }
    }

    private static void FatalError(Exception? ex)
    {
        if (ex == null) return;
        Trace.TraceError(ex.ToString());
        MessageBox.Show(ex.Message, "WinTombstone", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
