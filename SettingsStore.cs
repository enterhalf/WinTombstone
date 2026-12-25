using System.Text.Json;

namespace WinTombstone;

internal sealed class SettingsStore : IDisposable
{
    private readonly string _path;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 500 };
    private Task _writer = Task.CompletedTask;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    public AppSettings Settings { get; }
    public string? LoadWarning { get; }
    public event Action<Exception>? SaveFailed;

    public SettingsStore(string path)
    {
        _path = path;
        try
        {
            Settings = File.Exists(path)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? throw new JsonException()
                : new();
            Settings.ApplyPreferences(Settings);
        }
        catch (JsonException)
        {
            // 损坏的配置保留在原目录，无法备份时不能覆盖原件。
            LoadWarning = path + $".{DateTime.Now:yyyyMMddHHmmssfff}.bak";
            File.Copy(path, LoadWarning);
            Settings = new();
        }
        _timer.Tick += async (_, _) =>
        {
            _timer.Stop();
            try { await QueueWrite(); }
            catch (Exception ex) { SaveFailed?.Invoke(ex); }
        };
    }

    public void Schedule()
    {
        _timer.Stop();
        _timer.Start();
    }

    // 在 UI 线程获取一致快照，写入链只依赖线程池，退出时可以安全等待。
    internal Task QueueWrite()
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(Settings, Options);
        var previous = _writer;
        return _writer = Task.Run(async () =>
        {
            try { await previous.ConfigureAwait(false); }
            catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.ToString()); }
            var temp = _path + $".{Guid.NewGuid():N}.tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes);
                    stream.Flush(flushToDisk: true);
                }
                File.Move(temp, _path, overwrite: true);
            }
            finally { File.Delete(temp); }
        });
    }

    public void Flush()
    {
        _timer.Stop();
        QueueWrite().GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        try
        {
            if (_timer.Enabled) Flush();
            else if (!_writer.IsCompleted) _writer.GetAwaiter().GetResult();
        }
        catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.ToString()); }
        finally { _timer.Dispose(); }
    }
}
