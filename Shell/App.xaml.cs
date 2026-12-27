using Microsoft.UI.Xaml;
using System.Text;
using System.Text.Json;

namespace WinTombstone;

public sealed partial class ShellApp : Application
{
    private MainWindow? _window;
    public ShellApp()
    {
        InitializeComponent();
        UnhandledException += (_, e) => Console.Error.WriteLine(e.Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        if (!Console.IsInputRedirected) { Exit(); return; }
        Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
        var flags = Environment.GetCommandLineArgs();
        _window = new MainWindow(flags.Contains("--offscreen"));
        var dispatcher = _window.DispatcherQueue;
        int category = Array.IndexOf(flags, "--category");
        _ = Task.Run(async () =>
        {
            try
            {
                // 标准输入关闭说明宿主已退出，不保留无主界面。
                while (Console.ReadLine() is { } line)
                {
                    var snapshot = JsonSerializer.Deserialize<ShellSnapshot>(line)!;
                    dispatcher.TryEnqueue(() =>
                    {
                        try { _window.Apply(snapshot); }
                        catch (Exception e) { Console.Error.WriteLine(e); Environment.ExitCode = 1; _window.Dismiss(); return; }
                        // 启动参数只定位一次，不能让后续快照把用户带回原分组。
                        if (category >= 0 && category + 1 < flags.Length && int.TryParse(flags[category + 1], out int tab) && tab is >= 0 and < 4)
                        {
                            category = -1;
                            _window.Category(tab);
                        }
                    });
                    if (flags.Contains("--render"))
                    {
                        await Task.Delay(700);
                        dispatcher.TryEnqueue(() => _window.Capture(flags));
                        return;
                    }
                }
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
            dispatcher.TryEnqueue(_window.Dismiss);
        });
    }
}
