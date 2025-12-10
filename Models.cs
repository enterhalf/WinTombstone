using System;
using System.Collections.Generic;

namespace WinTombstone
{
    public class AppSettings
    {
        public List<TargetApp> Whitelist { get; set; } = new List<TargetApp>();

        // 快捷键设置
        public int HotkeyModifier { get; set; } = 2; // 2 = Ctrl, 1 = Alt, 4 = Shift
        public int HotkeyKey { get; set; } = 192; // ~ 键 (Oemtilde)

        public bool FreezeChildProcesses { get; set; } = true;

        // 新增：语言设置 (CN 或 EN)
        public string Language { get; set; } = "CN";

        // 新增：黑名单 (只存程序名，不含路径，忽略大小写)
        public List<string> Blacklist { get; set; } = new List<string>();
    }

    public class TargetApp
    {
        public string ExePath { get; set; }
        public string AppName { get; set; }
        public bool IsFrozen { get; set; } = false;
        public bool AutoFreeze { get; set; } = false;
        public int TimeoutSeconds { get; set; } = 30;

        [System.Text.Json.Serialization.JsonIgnore]
        public DateTime LastActiveTime { get; set; } = DateTime.Now;
    }
}