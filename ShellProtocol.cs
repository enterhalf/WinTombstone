namespace WinTombstone;

public static class AnimationStyles
{
    public const string LightRealm = "LightRealm";
    public const string Frost = "Frost";
}

public class Preferences
{
    public int HotkeyModifier { get; set; } = 2;
    public int HotkeyKey { get; set; } = 0xC0;
    public bool FreezeChildProcesses { get; set; } = true;
    public bool BlurScreenshots { get; set; }
    public bool EnableAnimations { get; set; } = true;
    public bool AlwaysAnimate { get; set; }
    public string AnimationStyle { get; set; } = AnimationStyles.LightRealm;
    public string Theme { get; set; } = "System";
    public string Language { get; set; } = "CN";
    public List<string> Blacklist { get; set; } = [];
    public Dictionary<string, List<string>> LinkedApps { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool MotionAllowed(bool systemMotion) => EnableAnimations && (AlwaysAnimate || systemMotion);

    public void ApplyPreferences(Preferences source)
    {
        Theme = source.Theme is "Dark" or "Light" ? source.Theme : "System";
        Language = source.Language == "EN" ? "EN" : "CN";
        HotkeyModifier = source.HotkeyModifier is > 0 and <= 7 ? source.HotkeyModifier : 2;
        HotkeyKey = source.HotkeyKey is > 0 and < 256 ? source.HotkeyKey : 0xC0;
        FreezeChildProcesses = source.FreezeChildProcesses;
        BlurScreenshots = source.BlurScreenshots;
        EnableAnimations = source.EnableAnimations;
        // 关闭动效只影响播放，不清除用户选过的样式和系统策略。
        AlwaysAnimate = source.AlwaysAnimate;
        // 旧版已移除的样式和未知键均回到默认样式，保留开关和播放策略。
        AnimationStyle = source.AnimationStyle == AnimationStyles.Frost ? AnimationStyles.Frost : AnimationStyles.LightRealm;
        Blacklist = CleanNames(source.Blacklist);
        var linked = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, apps) in source.LinkedApps ?? [])
            if (!string.IsNullOrWhiteSpace(name)) linked[name] = CleanNames(apps);
        LinkedApps = linked;
    }

    private static List<string> CleanNames(List<string>? names) => (names ?? [])
        .Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}

internal enum FreezeState { Running, Preparing, Manual, Automatic, RecoveryRequired }


// 常驻进程独占冻结会话、配置文件和热键。界面只能接收快照和发送明确的操作，
// 不跨进程传递句柄，不用行号标识应用，也不把过期的整张列表写回核心。
internal sealed record AppRow(string Path, string Name, FreezeState State, bool Automatic, int Seconds)
{
    public bool Frozen => State is FreezeState.Manual or FreezeState.Automatic or FreezeState.RecoveryRequired;
}

internal enum ShellAction { Add, Freeze, Resume, ResumeAll, Remove, Automatic, Timeout, Move, Save, Ready }
// 偏好版本只在宿主和界面之间往返，不写入配置。Saved 确认已应用，不代表切换页面或已落盘。
internal sealed record ShellCommand(ShellAction Action, string? Path = null, int Value = 0,
    string? Destination = null, Preferences? Options = null, long PreferenceRevision = 0);
internal enum ShellPage { None, Home, Settings, Saved }
internal sealed record ShellSnapshot(Preferences Options, AppRow[] Apps, string[] Protected, bool SystemMotion,
    bool ShortcutReady, ShellPage Page = ShellPage.None, string? Error = null, long PreferenceRevision = 0)
{
    public bool Motion => Options.MotionAllowed(SystemMotion);
}
