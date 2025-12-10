using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace WinTombstone
{
    public class AppSettings
    {
        public List<TargetApp> Whitelist { get; set; } = new List<TargetApp>();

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

    public class TargetApp
    {
        public string ExePath { get; set; }
        public string AppName { get; set; }

        [JsonIgnore]
        public bool IsFrozen { get; set; } = false;

        public bool AutoFreeze { get; set; } = false;
        public int TimeoutSeconds { get; set; } = 30;

        [JsonIgnore]
        public DateTime LastActiveTime { get; set; } = DateTime.Now;
    }
}