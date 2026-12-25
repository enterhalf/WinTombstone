namespace WinTombstone;

// 超时属于本轮观察到的实例，而非白名单里的路径。使用单调时钟，不受系统校时影响。
internal sealed class BackgroundObservation
{
    private readonly HashSet<ProcessKey> _instances = [];
    public long LastActive { get; private set; }
    public void Reset() => _instances.Clear();

    public bool Observe(ProcessKey[] instances, int foreground, long now, int seconds)
    {
        bool started = instances.Any(key => !_instances.Contains(key));
        _instances.Clear();
        _instances.UnionWith(instances);
        if (instances.Length == 0 || started || foreground == 0 || instances.Any(key => key.Pid == foreground))
        {
            LastActive = now;
            return false;
        }
        return Due(now, seconds);
    }

    public bool Due(long now, int seconds) => _instances.Count != 0 && now - LastActive >= seconds * 1000L;
    public bool Matches(IEnumerable<ProcessKey> roots) => _instances.SetEquals(roots);
}
