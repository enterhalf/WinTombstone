using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace WinTombstone;

public sealed class AppSettings
{
    [JsonIgnore]
    public BindingList<TargetApp> Whitelist { get; } = [];

    [JsonPropertyName("Whitelist")]
    public List<TargetApp> WhitelistSerialized
    {
        get => Whitelist.ToList();
        set
        {
            Whitelist.Clear();
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var app in value ?? [])
            {
                if (app == null || string.IsNullOrWhiteSpace(app.ExePath) || !paths.Add(app.ExePath)) continue;
                app.AppName = Path.GetFileNameWithoutExtension(app.ExePath);
                Whitelist.Add(app);
            }
        }
    }

    public int HotkeyModifier { get; set; } = 2;
    public int HotkeyKey { get; set; } = (int)Keys.Oemtilde;
    public bool FreezeChildProcesses { get; set; } = true;
    public bool BlurScreenshots { get; set; }
    public bool EnableAnimations { get; set; } = true;
    public string Language { get; set; } = "CN";
    public List<string> Blacklist { get; set; } = [];
    public Dictionary<string, List<string>> LinkedApps { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // 设置对话框使用独立副本，不克隆或替换正在绑定的白名单。
    public AppSettings CopyPreferences()
    {
        var copy = new AppSettings();
        copy.ApplyPreferences(this);
        return copy;
    }

    public void ApplyPreferences(AppSettings source)
    {
        Language = source.Language == "EN" ? "EN" : "CN";
        HotkeyModifier = source.HotkeyModifier is > 0 and <= 7 ? source.HotkeyModifier : 2;
        HotkeyKey = source.HotkeyKey is > 0 and < 256 ? source.HotkeyKey : (int)Keys.Oemtilde;
        FreezeChildProcesses = source.FreezeChildProcesses;
        BlurScreenshots = source.BlurScreenshots;
        EnableAnimations = source.EnableAnimations;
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

public sealed class TargetApp : INotifyPropertyChanged
{
    private FreezeState _state;
    private bool _autoFreeze;
    private int _timeoutSeconds = 30;
    public const int MaxTimeout = 86400;
    public string ExePath { get; set; } = "";
    public string AppName { get; set; } = "";
    public bool AutoFreeze
    {
        get => _autoFreeze;
        set
        {
            if (value != _autoFreeze) Observation.Reset();
            SetField(ref _autoFreeze, value);
        }
    }
    public int TimeoutSeconds
    {
        get => _timeoutSeconds;
        set => SetField(ref _timeoutSeconds, value is >= 1 and <= MaxTimeout ? value : 30);
    }

    // 不持久化会话。状态只能整体切换，不能同时“手动冻结”和“等待自动解冻”。
    [JsonIgnore] internal FreezeState State
    {
        get => _state;
        set => SetField(ref _state, value);
    }
    [JsonIgnore] public bool IsFrozen => State is FreezeState.Manual or FreezeState.Automatic or FreezeState.RecoveryRequired;
    [JsonIgnore] public bool Busy => State == FreezeState.Preparing;
    [JsonIgnore] public bool NeedsRetry => State == FreezeState.RecoveryRequired;
    [JsonIgnore] public bool IsAutoFrozen => State == FreezeState.Automatic;
    [JsonIgnore] internal BackgroundObservation Observation { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;
    private void SetField<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new(name));
    }
}
