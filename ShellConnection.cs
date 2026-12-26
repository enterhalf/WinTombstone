using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace WinTombstone;

// 只使用直接启动的子进程继承的匿名管道。界面无需监听端口或访问真实配置文件。
internal sealed class ShellConnection : IDisposable
{
    private readonly Process _process;
    private readonly Channel<ShellSnapshot> _outbox = Channel.CreateUnbounded<ShellSnapshot>(
        new() { SingleReader = true, SingleWriter = true });
    private readonly Control _ui;
    private volatile bool _disposed;
    private readonly Task _communication;
    public event Action<ShellCommand>? Received;
    public event Action<bool>? Closed;
    public int Pid => _process.Id;
    public nint Window { get { _process.Refresh(); return _process.MainWindowHandle; } }
    public bool Exited => _process.HasExited;

    public ShellConnection(Control ui, string exe, bool hidden = false)
    {
        _ui = ui;
        var start = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = false,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8, CreateNoWindow = true
        };
        if (hidden) start.ArgumentList.Add("--offscreen");
        start.Environment["DOTNET_DISABLE_GUI_ERRORS"] = "1";
        _process = Process.Start(start) ?? throw new InvalidOperationException(Localization.Get("ShellError"));
        _process.ErrorDataReceived += (_, e) => { if (e.Data != null) Trace.TraceError(e.Data); };
        _process.BeginErrorReadLine();
        _communication = Task.WhenAll(Task.Run(ReadAsync), Task.Run(WriteAsync));
    }

    public void Post(ShellSnapshot state) => _outbox.Writer.TryWrite(state);

    private void Dispatch(Action action)
    {
        try { _ui.BeginInvoke(() => { if (!_disposed) action(); }); }
        catch (InvalidOperationException) { /* 常驻窗口已经退出 */ }
    }

    private async Task ReadAsync()
    {
        bool failed = true;
        try
        {
            using var reader = _process.StandardOutput;
            while (await reader.ReadLineAsync() is { } line)
            {
                if (JsonSerializer.Deserialize<ShellCommand>(line) is { } command)
                    Dispatch(() => Received?.Invoke(command));
            }
            await _process.WaitForExitAsync();
            failed = _process.ExitCode != 0;
        }
        catch (Exception e) { if (!_disposed) Trace.TraceError(e.ToString()); }
        finally { Dispatch(() => Closed?.Invoke(failed)); }
    }

    private async Task WriteAsync()
    {
        try
        {
            using var writer = _process.StandardInput;
            await foreach (var state in _outbox.Reader.ReadAllAsync())
            {
                if (_disposed) break;
                await writer.WriteLineAsync(JsonSerializer.Serialize(state));
            }
        }
        catch (Exception e) { if (!_disposed) Trace.TraceWarning(e.Message); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _outbox.Writer.TryComplete();
        // 由写任务关闭 stdin，让 Shell 收到 EOF。不能先释放 Process，也不能在 UI 线程等管道。
        _ = _communication.ContinueWith(_ => _process.Dispose(), TaskScheduler.Default);
    }
}
