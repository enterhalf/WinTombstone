using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace WinTombstone
{
    public enum FreezeType
    {
        Freeze,
        Throttle
    }

    public class AppSettings
    {
        [JsonIgnore]
        public BindingList<TargetApp> Whitelist { get; set; } = new BindingList<TargetApp>();

        [JsonPropertyName("Whitelist")]
        public List<TargetApp> WhitelistSerialized
        {
            get => Whitelist.ToList();
            set
            {
                Whitelist.Clear();
                if (value != null)
                {
                    foreach (var item in value) Whitelist.Add(item);
                }
            }
        }

        public int HotkeyModifier { get; set; } = 2;
        public int HotkeyKey { get; set; } = 192;

        public bool FreezeChildProcesses { get; set; } = true;

        public string Language { get; set; } = "CN";

        public List<string> Blacklist { get; set; } = new List<string>();

        public Dictionary<string, List<string>> LinkedApps { get; set; } = new Dictionary<string, List<string>>();

        public FreezeType DefaultFreezeType { get; set; } = FreezeType.Freeze;

        public int ThrottleCpuPercent { get; set; } = 1;
    }

    public class TargetApp : INotifyPropertyChanged
    {
        private bool _isFrozen;
        private bool _autoFreeze;
        private int _timeoutSeconds = 30;
        private FreezeType _freezeType = FreezeType.Freeze;

        public string ExePath { get; set; }
        public string AppName { get; set; }

        [JsonIgnore]
        public bool IsFrozen
        {
            get => _isFrozen;
            set => SetField(ref _isFrozen, value);
        }

        [JsonIgnore]
        public bool IsAutoFrozen { get; set; }

        public bool AutoFreeze
        {
            get => _autoFreeze;
            set => SetField(ref _autoFreeze, value);
        }

        public int TimeoutSeconds
        {
            get => _timeoutSeconds;
            set => SetField(ref _timeoutSeconds, value);
        }

        public FreezeType FreezeType
        {
            get => _freezeType;
            set => SetField(ref _freezeType, value);
        }

        [JsonIgnore]
        public DateTime LastActiveTime { get; set; } = DateTime.Now;

        public event PropertyChangedEventHandler PropertyChanged;

        private void SetField<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (!EqualityComparer<T>.Default.Equals(field, value))
            {
                field = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            }
        }
    }
}
