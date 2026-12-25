namespace WinTombstone
{
    public static class Localization
    {
        public static string CurrentLanguage = "CN";

        private static readonly Dictionary<string, Dictionary<string, string>> Resources = new Dictionary<string, Dictionary<string, string>>()
        {
            {
                "CN", new Dictionary<string, string>
                {
                    { "Title", "Win墓碑 WinTombstone" },
                    { "Settings", "设置" },
                    { "Help", "说明" },
                    { "Exit", "退出" },
                    { "UnfreezeAll", "全部解冻" },
                    { "ColName", "程序名称" },
                    { "ColFrozen", "冻结状态" },
                    { "ColAuto", "自动冻结" },
                    { "ColTimeout", "超时 (秒)" },
                    { "ColAction", "操作" },
                    { "ActionDelete", "删除" },
                    { "MsgFrozen", "已冻结" },
                    { "MsgAddSuccess", "添加成功" },
                    { "MsgOpDone", "操作完成" },
                    { "MsgAllRestored", "已执行全部解冻。" },
                    { "HelpContent", "使用说明：\n1. 按下快捷键（默认 Ctrl+~）将前台窗口加入列表并生成冻结窗口。\n2. 单击冻结窗口恢复进程；双击右下角可快捷切换自动冻结开关。\n3. 自动冻结功能可在程序转入后台一段时间后自动冻结。" },
                    { "HelpTitle", "WinTombstone 说明" },
                    { "SetTitle", "设置" },
                    { "TabGeneral", "常规" },
                    { "TabBlacklist", "黑名单" },
                    { "TabLinked", "关联程序" },
                    { "LblLang", "语言 / Language" },
                    { "LblHotkey", "激活快捷键 (点击下方输入框按下按键)" },
                    { "LblBlacklistInput", "输入程序名 (如 notepad.exe)" },
                    { "LblMainAppInput", "主程序名 (如 front.exe)" },
                    { "LblLinkedAppsInput", "关联程序 (如 back1.exe,back2.exe)" },
                    { "BtnAdd", "添加" },
                    { "BtnRemove", "移除" },
                    { "MsgProtected", "该项目为系统保护项，不可删除。" },
                    { "MsgExists", "该项目已存在。" },
                    { "MsgInvalidInput", "输入不能为空。" },
                    { "BtnSave", "保存" },
                    { "Freeze", "冻结" },
                    { "Thaw", "解冻" },
                    { "Retry", "重试解冻" },
                    { "Busy", "正在处理，请稍候…" },
                    { "Protected", "此程序受黑名单保护。" },
                    { "TargetChanged", "目标已退出或发生变化，请重试。" },
                    { "NotRunning", "未找到可用的目标进程。" },
                    { "WindowError", "窗口没有响应，操作已中止。" },
                    { "SaveError", "无法保存设置。" },
                    { "FreezeError", "冻结失败，正在回滚。" },
                    { "RestoreError", "部分程序或窗口未恢复，请重试解冻。" },
                    { "AutoOn", "自动冻结 · 开" },
                    { "AutoOff", "自动冻结 · 关" },
                    { "TimeoutError", "超时必须是 1 到 86400 之间的整数。" },
                    { "HotkeyError", "快捷键注册失败，请在设置中更换组合键。" },
                    { "ChildOption", "同时冻结子进程" },
                    { "Overwrite", "已有该关联，是否替换？" },
                    { "Count", "{0} 个程序   /   {1} 个已冻结" },
                    { "Ready", "前台冻结快捷键" },
                    { "EmptyTitle", "添加第一个程序" },
                    { "EmptyBody", "切到目标程序，按 {0} 即可添加并冻结。" },
                    { "Backup", "原配置无法读取，已备份至：" },
                    { "Cancel", "取消" },
                    { "InUse", "Win墓碑已在运行。" },
                    { "FreezeState", "已冻结" },
                    { "Waiting", "未冻结" },
                    { "ExitSave", "无法保存设置。仍要退出吗？" }
                }
            },
            {
                "EN", new Dictionary<string, string>
                {
                    { "Title", "WinTombstone" },
                    { "Settings", "Settings" },
                    { "Help", "About" },
                    { "Exit", "Exit" },
                    { "UnfreezeAll", "Unfreeze All" },
                    { "ColName", "App Name" },
                    { "ColFrozen", "Frozen" },
                    { "ColAuto", "Auto Freeze" },
                    { "ColTimeout", "Timeout (s)" },
                    { "ColAction", "Action" },
                    { "ActionDelete", "Delete" },
                    { "MsgFrozen", "Frozen" },
                    { "MsgAddSuccess", "Added" },
                    { "MsgOpDone", "Done" },
                    { "MsgAllRestored", "All apps restored." },
                    { "HelpContent", "Instructions:\n1. Press the shortcut (default Ctrl+~) to add the foreground window to the list and generate a frozen window.\n2. Single-click the frozen window to resume the process; double-click the bottom right corner to quickly toggle the auto-freeze switch.\n3. The auto-freeze function can automatically freeze the program after it has been in the background for a period of time." },
                    { "HelpTitle", "About WinTombstone" },
                    { "SetTitle", "Settings" },
                    { "TabGeneral", "General" },
                    { "TabBlacklist", "Blacklist" },
                    { "TabLinked", "Linked Apps" },
                    { "LblLang", "Language / 语言" },
                    { "LblHotkey", "Global Hotkey (Click box & press keys)" },
                    { "LblBlacklistInput", "App Name (e.g. notepad.exe)" },
                    { "LblMainAppInput", "Main App (e.g. front.exe)" },
                    { "LblLinkedAppsInput", "Linked Apps (e.g. back1.exe,back2.exe)" },
                    { "BtnAdd", "Add" },
                    { "BtnRemove", "Remove" },
                    { "MsgProtected", "This item is protected." },
                    { "MsgExists", "Item already exists." },
                    { "MsgInvalidInput", "Input cannot be empty." },
                    { "BtnSave", "Save" },
                    { "Freeze", "Freeze" },
                    { "Thaw", "Resume" },
                    { "Retry", "Retry" },
                    { "Busy", "Working…" },
                    { "Protected", "This application is protected." },
                    { "TargetChanged", "The target changed. Try again." },
                    { "NotRunning", "No matching process is running." },
                    { "WindowError", "The window did not respond." },
                    { "SaveError", "Could not save settings." },
                    { "FreezeError", "Freeze failed. Rolling back." },
                    { "RestoreError", "Some processes or windows could not be restored. Retry before exiting." },
                    { "AutoOn", "Auto · On" },
                    { "AutoOff", "Auto · Off" },
                    { "TimeoutError", "Enter a whole number from 1 to 86400." },
                    { "HotkeyError", "Shortcut unavailable. Choose a different one in Settings." },
                    { "ChildOption", "Include child processes" },
                    { "Overwrite", "Replace the existing link?" },
                    { "Count", "{0} apps   /   {1} frozen" },
                    { "Ready", "Freeze foreground app" },
                    { "EmptyTitle", "Add your first app" },
                    { "EmptyBody", "Switch to an app and press {0} to add and freeze it." },
                    { "Backup", "Could not read settings. Backup saved to:" },
                    { "Cancel", "Cancel" },
                    { "InUse", "WinTombstone is already running." },
                    { "FreezeState", "Frozen" },
                    { "Waiting", "Not frozen" },
                    { "ExitSave", "Could not save settings. Exit anyway?" }
                }
            }
        };

        public static string Get(string key)
        {
            if (Resources.ContainsKey(CurrentLanguage) && Resources[CurrentLanguage].ContainsKey(key))
                return Resources[CurrentLanguage][key];
            return key;
        }
    }
}
