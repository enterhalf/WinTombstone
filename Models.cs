using System.Collections.Generic;

namespace AppFreezer
{
    public class AppSettings
    {
        public List<TargetApp> Whitelist { get; set; } = new List<TargetApp>();
        public int HotkeyModifier { get; set; } = 2; // Ctrl
        public int HotkeyKey { get; set; } = 192; // ~ 键 (OemTilde)
        public bool FreezeChildProcesses { get; set; } = true;
    }

    public class TargetApp
    {
        public string ExePath { get; set; }
        public string AppName { get; set; } // 也就是窗口标题或进程名
        public bool IsFrozen { get; set; } = false;
        public bool AutoFreeze { get; set; } = false;
        public int TimeoutSeconds { get; set; } = 30;

        // 运行时数据，不保存到JSON
        [System.Text.Json.Serialization.JsonIgnore]
        public DateTime LastActiveTime { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public IntPtr OriginalWindowHandle { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int ProcessId { get; set; }
    }
}