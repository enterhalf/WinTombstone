using System;
using System.Collections.Generic;

namespace WinTombstone
{
    public class AppSettings
    {
        public List<TargetApp> Whitelist { get; set; } = new List<TargetApp>();
        public int HotkeyModifier { get; set; } = 2; // Ctrl
        public int HotkeyKey { get; set; } = 192; // ~ 键
        public bool FreezeChildProcesses { get; set; } = true;
    }

    public class TargetApp
    {
        public string ExePath { get; set; } // 唯一标识符
        public string AppName { get; set; }
        public bool IsFrozen { get; set; } = false;
        public bool AutoFreeze { get; set; } = false;
        public int TimeoutSeconds { get; set; } = 30;

        // 运行时状态：记录最后活跃时间，用于自动冻结判断
        [System.Text.Json.Serialization.JsonIgnore]
        public DateTime LastActiveTime { get; set; } = DateTime.Now;
    }
}