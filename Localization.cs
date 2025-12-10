using System.Collections.Generic;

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
                    { "UnfreezeAll", "一键全部解冻" },
                    { "ColName", "程序名称" },
                    { "ColFrozen", "冻结状态" },
                    { "ColAuto", "自动冻结" },
                    { "ColTimeout", "超时(秒)" },
                    { "ColAction", "操作" },
                    { "ActionDelete", "删除" },
                    { "MsgFrozen", "已冻结" },
                    { "MsgAddSuccess", "添加成功" },
                    { "MsgOpDone", "操作完成" },
                    { "MsgAllRestored", "已执行全部解冻。" },
                    { "HelpContent", "使用说明：\n1. 按下快捷键（默认 Ctrl+~）将当前前台窗口加入列表并生成冻结窗口。\n2. 冻结窗口双击右下角可快捷切换自动冻结开关。\n3. “自动冻结”可在程序转入后台一段时间后自动冻结。\n4. 右键点击界面或托盘图标可进入设置。" },
                    { "HelpTitle", "WinTombstone 说明" },
                    // Settings Form
                    { "SetTitle", "设置" },
                    { "TabGeneral", "常规" },
                    { "TabBlacklist", "黑名单" },
                    { "LblLang", "语言 / Language" },
                    { "LblHotkey", "激活快捷键 (点击下方输入框按下按键)" },
                    { "LblBlacklistInput", "输入程序名 (如 notepad.exe)" },
                    { "BtnAdd", "添加" },
                    { "BtnRemove", "移除" },
                    { "MsgProtected", "该项目为系统保护项，不可删除。" },
                    { "MsgExists", "该项目已存在。" },
                    { "BtnSave", "保存" }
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
                    { "ColTimeout", "Timeout(s)" },
                    { "ColAction", "Action" },
                    { "ActionDelete", "Delete" },
                    { "MsgFrozen", "Frozen" },
                    { "MsgAddSuccess", "Added" },
                    { "MsgOpDone", "Done" },
                    { "MsgAllRestored", "All apps restored." },
                    { "HelpContent", "Instructions:\n1. Press the shortcut key (default Ctrl+~) to add the current foreground window to the list and generate a frozen window.\n2. Double-click the bottom-right corner of the frozen window to quickly toggle the auto-freeze switch.\n3. \"Auto Freeze\" will automatically freeze the program after it has been in the background for a while.\n4. Right-click the interface or tray icon to enter settings." },
                    { "HelpTitle", "About WinTombstone" },
                    // Settings Form
                    { "SetTitle", "Settings" },
                    { "TabGeneral", "General" },
                    { "TabBlacklist", "Blacklist" },
                    { "LblLang", "Language / 语言" },
                    { "LblHotkey", "Global Hotkey (Click box & press keys)" },
                    { "LblBlacklistInput", "App Name (e.g. notepad.exe)" },
                    { "BtnAdd", "Add" },
                    { "BtnRemove", "Remove" },
                    { "MsgProtected", "This item is protected." },
                    { "MsgExists", "Item already exists." },
                    { "BtnSave", "Save" }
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