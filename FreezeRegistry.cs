using System.Diagnostics;

namespace WinTombstone;

internal interface IProcessJob : IDisposable
{
    bool Exited { get; }
    bool Assigned { get; }
    void SetFrozen(bool frozen);
}

internal interface IWindowCover
{
    bool Hidden { get; }
    void HideOriginal();
    void ChangeOwner(TargetApp owner);
    void Restore(bool activate);
}

// 仅由 UI 线程修改。用户、热键、定时器和退出路径共享同一张所有权表。
internal sealed class FreezeRegistry(Func<ProcessTarget, IProcessJob> open) : IDisposable
{
    private sealed class Entry(ProcessTarget target, IProcessJob job)
    {
        public ProcessTarget Target { get; } = target;
        public IProcessJob Job { get; } = job;
        public HashSet<TargetApp> Owners { get; } = [];
        public List<IWindowCover> Windows { get; } = [];
        public bool Frozen { get; set; }
    }

    // Job 无法直接从活进程分离，解冻后复用同一个 Job，避免每次都新建一层嵌套 Job。
    private readonly Dictionary<ProcessKey, Entry> _entries = [];
    private readonly Dictionary<TargetApp, HashSet<Entry>> _sessions = [];
    public bool HasEntries => _entries.Count != 0;
    public bool HasSessions => _sessions.Count != 0;
    public bool Contains(TargetApp app) => _sessions.ContainsKey(app);
    public bool Held(ProcessKey key) => _entries.TryGetValue(key, out var entry) && entry.Owners.Count > 0;
    public TargetApp? OwnerOf(ProcessKey key) => _entries.GetValueOrDefault(key)?.Owners.FirstOrDefault();

    public TargetApp[] AutomaticOwners(int foregroundPid) => _sessions
        .Where(pair => pair.Key.IsAutoFrozen && pair.Value.Any(e => e.Target.Key.Pid == foregroundPid && !e.Job.Exited))
        .Select(pair => pair.Key).ToArray();

    public List<ProcessTarget> Reserve(TargetApp owner, IEnumerable<ProcessTarget> targets)
    {
        var fresh = new List<ProcessTarget>();
        var session = new HashSet<Entry>();
        _sessions.Add(owner, session);
        try
        {
            foreach (var target in targets)
            {
                if (!_entries.TryGetValue(target.Key, out var entry))
                    _entries.Add(target.Key, entry = new(target, open(target)));
                if (entry.Job.Exited || entry.Target != target || entry.Owners.Any(o => o.NeedsRetry))
                    throw new InvalidOperationException(Localization.Get("TargetChanged"));
                if (entry.Owners.Count == 0) fresh.Add(target);
                entry.Owners.Add(owner);
                session.Add(entry);
            }
            if (session.Count == 0) throw new InvalidOperationException(Localization.Get("NotRunning"));
            return fresh;
        }
        catch { Release(owner); throw; }
    }

    // 预览开始前先登记恢复责任。整批入场完成后才隐藏，任意阶段取消都走同一个 Release。
    public void Attach(ProcessKey key, IWindowCover cover) => _entries[key].Windows.Add(cover);

    public bool AllAlive(TargetApp owner) => _sessions[owner].All(e => !e.Job.Exited);

    public bool AllHidden(TargetApp owner) => _sessions[owner].All(e => e.Windows.All(w => w.Hidden));

    public void Commit(TargetApp owner, bool automatic)
    {
        try
        {
            foreach (var entry in _sessions[owner])
            {
                if (entry.Job.Exited) throw new InvalidOperationException(Localization.Get("TargetChanged"));
                if (entry.Frozen) continue;
                entry.Job.SetFrozen(true);
                entry.Frozen = true;
            }
            owner.State = automatic ? FreezeState.Automatic : FreezeState.Manual;
        }
        catch { Release(owner); throw; }
    }

    public bool Release(TargetApp owner, bool activate = false)
    {
        if (!_sessions.TryGetValue(owner, out var session)) return true;
        foreach (var entry in session.ToArray())
        {
            if (entry.Owners.Count == 1)
            {
                try
                {
                    if (entry.Frozen && !entry.Job.Exited) entry.Job.SetFrozen(false);
                    entry.Frozen = false;
                    foreach (var window in entry.Windows.ToArray())
                    {
                        window.Restore(activate);
                        entry.Windows.Remove(window);
                    }
                }
                catch (Exception ex)
                {
                    // 不丢失最后一个所有者、句柄或窗口；后续单个解冻或全部解冻均可重试。
                    Trace.TraceError(ex.ToString());
                    continue;
                }
            }
            entry.Owners.Remove(owner);
            session.Remove(entry);
            if (entry.Owners.Count != 0)
            {
                foreach (var window in entry.Windows) window.ChangeOwner(entry.Owners.First());
            }
            else if (!entry.Job.Assigned)
            {
                // 未真正提交过的 Job 无需缓存。取消或权限检查失败时立即归还进程句柄。
                _entries.Remove(entry.Target.Key);
                entry.Job.Dispose();
            }
        }
        bool failed = session.Count > 0;
        if (!failed) _sessions.Remove(owner);
        owner.State = failed ? FreezeState.RecoveryRequired : FreezeState.Running;
        owner.Observation.Reset();
        return !failed;
    }

    public bool ReleaseAll()
    {
        foreach (var owner in _sessions.Keys.ToArray()) Release(owner);
        return _sessions.Count == 0;
    }

    public bool Reap()
    {
        bool restored = true;
        // 主进程消失后仍按原会话恢复其存活的子进程、关联程序。
        foreach (var (owner, entries) in _sessions.ToArray())
        {
            if (!owner.Busy && !owner.NeedsRetry && !entries.Any(e =>
                StringComparer.OrdinalIgnoreCase.Equals(e.Target.Path, owner.ExePath) && !e.Job.Exited)) restored &= Release(owner);
        }
        foreach (var (key, entry) in _entries.ToArray())
        {
            if (!entry.Job.Exited) continue;
            foreach (var window in entry.Windows.ToArray())
            {
                try { window.Restore(false); entry.Windows.Remove(window); }
                catch (Exception ex) { Trace.TraceError(ex.ToString()); }
            }
            if (entry.Windows.Count != 0) continue;
            foreach (var owner in entry.Owners)
            {
                if (!_sessions.TryGetValue(owner, out var session)) continue;
                session.Remove(entry);
                if (session.Count == 0) Release(owner);
            }
            _entries.Remove(key);
            entry.Job.Dispose();
        }
        return restored;
    }

    public void Dispose()
    {
        ReleaseAll();
        foreach (var entry in _entries.Values.Where(e => e.Owners.Count == 0)) entry.Job.Dispose();
    }
}
