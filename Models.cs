using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace WinTombstone;

public sealed class AppSettings : Preferences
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

    // 设置对话框使用独立副本，不克隆或替换正在绑定的白名单。
    public AppSettings CopyPreferences()
    {
        var copy = new AppSettings();
        copy.ApplyPreferences(this);
        return copy;
    }

}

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
