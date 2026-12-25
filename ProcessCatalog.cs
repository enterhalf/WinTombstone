using System.ComponentModel;
using Microsoft.Win32.SafeHandles;

namespace WinTombstone;

internal readonly record struct ProcessKey(int Pid, long Created);
internal sealed record ProcessTarget(ProcessKey Key, string Path);
internal readonly record struct ProcessRow(int Pid, int Parent, string Name);

// 一次快照同时用于查找主程序、子进程和关联程序；不对整机逐个打开句柄。
internal sealed class ProcessCatalog(IReadOnlyList<ProcessRow> rows, Func<int, ProcessTarget?> inspect)
{
    private readonly ILookup<string, ProcessRow> _names = rows.ToLookup(r => r.Name, StringComparer.OrdinalIgnoreCase);
    private ILookup<int, ProcessRow>? _children;
    private readonly Dictionary<int, ProcessTarget?> _cache = [];

    private ProcessTarget? Read(int pid)
    {
        if (!_cache.TryGetValue(pid, out var item)) _cache[pid] = item = inspect(pid);
        return item;
    }

    public IEnumerable<ProcessTarget> Roots(string path) => _names[Path.GetFileName(path)]
        .Select(row => Read(row.Pid)).OfType<ProcessTarget>()
        .Where(p => StringComparer.OrdinalIgnoreCase.Equals(p.Path, path));

    public List<ProcessTarget> Resolve(string path, AppSettings preferences)
    {
        var blocked = new HashSet<string>(CoreManager.SystemBlacklist, StringComparer.OrdinalIgnoreCase);
        blocked.UnionWith(preferences.Blacklist.Select(n => Path.GetFileName(n)));
        var targets = new Dictionary<int, ProcessTarget>();
        bool Add(ProcessTarget p) => p.Key.Pid != Environment.ProcessId &&
            !blocked.Contains(Path.GetFileName(p.Path)) && targets.TryAdd(p.Key.Pid, p);

        foreach (var root in Roots(path)) Add(root);
        if (targets.Count == 0) return [];
        if (preferences.FreezeChildProcesses)
        {
            _children ??= rows.ToLookup(r => r.Parent);
            var queue = new Queue<ProcessTarget>(targets.Values);
            while (queue.TryDequeue(out var parent))
            {
                foreach (var row in _children[parent.Key.Pid])
                {
                    if (blocked.Contains(row.Name) || targets.ContainsKey(row.Pid)) continue;
                    // 父 PID 已复用时，较早创建的进程不是它的子进程。
                    if (Read(row.Pid) is { } child && child.Key.Created >= parent.Key.Created &&
                        StringComparer.OrdinalIgnoreCase.Equals(Path.GetFileName(child.Path), row.Name) && Add(child))
                        queue.Enqueue(child);
                }
            }
        }
        if (preferences.LinkedApps.TryGetValue(Path.GetFileName(path), out var linked))
        {
            foreach (var name in linked)
                foreach (var row in _names[name])
                    if (Read(row.Pid) is { } p && StringComparer.OrdinalIgnoreCase.Equals(Path.GetFileName(p.Path), name)) Add(p);
        }
        return [.. targets.Values];
    }
}

internal sealed class WindowsJob : IProcessJob
{
    private readonly SafeProcessHandle _process;
    private SafeFileHandle? _job;
    public bool Assigned => _job != null;
    public bool Exited => NativeHelper.WaitForSingleObject(_process, 0) == 0;

    public WindowsJob(ProcessTarget target)
    {
        _process = NativeHelper.OpenForJob(target.Key.Pid);
        try
        {
            if (_process.IsInvalid) throw new Win32Exception();
            if (NativeHelper.Inspect(_process, target.Key.Pid) != target || Exited)
                throw new InvalidOperationException(Localization.Get("TargetChanged"));
        }
        catch { _process.Dispose(); throw; }
    }

    public void SetFrozen(bool frozen)
    {
        // 完成截图、窗口隐藏和前台复核后再加入 Job。取消预备操作不改变目标进程所属 Job。
        if (frozen) _job ??= NativeHelper.AssignJob(_process);
        if (_job != null) NativeHelper.SetFrozen(_job, frozen);
    }

    public void Dispose() { _job?.Dispose(); _process.Dispose(); }
}
