using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace WinTombstone
{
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

        // 快捷键设置
        public int HotkeyModifier { get; set; } = 2; // 2 = Ctrl, 1 = Alt, 4 = Shift
        public int HotkeyKey { get; set; } = 192; // ~ 键 (Oemtilde)

        public bool FreezeChildProcesses { get; set; } = true;

        // 语言设置 (CN 或 EN)
        public string Language { get; set; } = "CN";

        // 黑名单 (只存程序名，不含路径，忽略大小写)
        public List<string> Blacklist { get; set; } = new List<string>();

        // 新增：关联程序设置
        // Key: 主程序名 (如 front.exe), Value: 关联程序列表 (如 back1.exe, back2.exe)
        public Dictionary<string, List<string>> LinkedApps { get; set; } = new Dictionary<string, List<string>>();
    }

    public class TargetApp : INotifyPropertyChanged
    {
        private bool _isFrozen;
        private bool _autoFreeze;
        private int _timeoutSeconds = 30;

        public string ExePath { get; set; }
        public string AppName { get; set; }

        [JsonIgnore]
        public bool IsFrozen
        {
            get => _isFrozen;
            set
            {
                if (_isFrozen != value)
                {
                    _isFrozen = value;
                    // 不触发 PropertyChanged — IsFrozen 可能从后台线程设置（通过 Task.Run），
                    // 而 BindingList 的 ListChanged 事件会直接在该线程触发，
                    // 导致 DataGridView 跨线程访问。改由 AppStateChanged → BeginInvoke(RefreshGrid) 处理。
                }
            }
        }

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