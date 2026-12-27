using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.System;
using Windows.UI.Core;
using static WinTombstone.Localization;

namespace WinTombstone;

public sealed partial class MainWindow
{
    private int _category = -1;
    private Action? _refreshDetails;
    private static readonly string[] Tabs = ["TabGeneral", "TabAppearance", "TabBlacklist", "TabLinked"];

    private void ShowSettings()
    {
        if (_category >= 0) return;
        SettingsButton.IsEnabled = false;
        Home.Visibility = Visibility.Collapsed;
        SettingsPanel.Visibility = Visibility.Visible;
        Categories.Children.Clear();
        for (int i = 0; i < Tabs.Length; i++)
        {
            int index = i;
            var tab = Tab();
            tab.Click += (_, _) => Category(index);
            Categories.Children.Add(tab);
        }
        Category(0);
        Animate(SettingsPanel);
    }

    private void BackClick(object sender, RoutedEventArgs e)
    {
        _category = -1;
        _refreshDetails = null;
        SettingsButton.IsEnabled = true;
        OptionBody.Children.Clear();
        SettingsPanel.Visibility = Visibility.Collapsed;
        Home.Visibility = Visibility.Visible;
        Animate(Home);
    }

    private void SavePreferences()
    {
        if (_closed || _category < 0) return;
        // 每次修改当场写入并刷新管道；只有宿主写磁盘时才去抖，关闭界面无需再提交。
        Send(new(ShellAction.Save, Options: _preferences, PreferenceRevision: ++_preferenceRevision));
        if (!_closed) RefreshView();
    }

    internal void Category(int index)
    {
        if (SettingsPanel.Visibility != Visibility.Visible) return;
        if (_category == index) { ((ToggleButton)Categories.Children[index]).IsChecked = true; return; }
        _category = index;
        OptionsScroll.ChangeView(null, 0, null, true);
        RenderCategory();
        Animate(OptionBody);
    }

    private void RenderCategory()
    {
        for (int i = 0; i < Tabs.Length; i++)
        {
            var tab = (ToggleButton)Categories.Children[i];
            tab.Content = Get(Tabs[i]);
            tab.IsChecked = i == _category;
        }
        _refreshDetails = null;
        OptionBody.Children.Clear();
        switch (_category)
        {
            case 0: General(_preferences); break;
            case 1: Appearance(_preferences); break;
            case 2: Blocked(_preferences); break;
            case 3: Linked(_preferences); break;
        }
        _refreshDetails?.Invoke();
    }

    private TextBlock Hint(string text) => new() { Text = text, Style = (Style)Root.Resources["Subtext"] };
    private static TextBlock Label(string text) => new() { Text = text, FontSize = 15,
        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private void Tile(UIElement child) => OptionBody.Children.Add(new Border { Style = (Style)Root.Resources["Tile"], Child = child });
    private void Row(string title, TextBlock? hint, FrameworkElement control)
    {
        var grid = new Grid { ColumnSpacing = 18 };
        grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var text = new StackPanel { Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Label(title));
        if (hint != null) text.Children.Add(hint);
        grid.Children.Add(text);
        if (control is ComboBox or ToggleSwitch) AutomationProperties.SetName(control, title);
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        Tile(grid);
    }
    private static Button ButtonFor(string title, Action clicked)
    {
        var button = new Button { Content = title, CornerRadius = new(7), MinWidth = 82 };
        button.Click += (_, _) => clicked();
        return button;
    }
    private ComboBox Choices(string[] names, int current, Action<int> changed)
    {
        var box = new ComboBox { ItemsSource = names, SelectedIndex = current, Width = 186 };
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex < 0 || box.SelectedIndex == current) return;
            current = box.SelectedIndex;
            changed(current);
            SavePreferences();
        };
        return box;
    }
    private ToggleSwitch Switch(bool value, Action<bool> changed)
    {
        var toggle = new ToggleSwitch { OnContent = Get("On"), OffContent = Get("Off"), IsOn = value, MinWidth = 0 };
        toggle.Toggled += (_, _) =>
        {
            if (toggle.IsOn == value) return;
            value = toggle.IsOn;
            changed(value);
            SavePreferences();
        };
        return toggle;
    }
    private static string KeyName(Preferences prefs)
    {
        int m = prefs.HotkeyModifier, key = prefs.HotkeyKey;
        return ((m & 2) != 0 ? "Ctrl + " : "") + ((m & 1) != 0 ? "Alt + " : "") + ((m & 4) != 0 ? "Shift + " : "") +
            (key switch { 0xc0 => "~", >= 48 and <= 57 => ((char)key).ToString(), 0xbb => "+", 0xbd => "-",
                0xbc => ",", 0xbe => ".", 0xbf => "/", 0xdb => "[", 0xdd => "]", 0xdc => "\\", _ => ((VirtualKey)key).ToString() });
    }
    private void General(Preferences draft)
    {
        Row(Get("LblLang"), null, Choices(["简体中文", "English"], draft.Language == "EN" ? 1 : 0, i => draft.Language = i == 0 ? "CN" : "EN"));
        var hotkey = new Button { Content = KeyName(draft), MinWidth = 186, CornerRadius = new(7) };
        Tip(hotkey, Get("EditKey"));
        bool editing = false;
        void Reset() { editing = false; hotkey.Content = KeyName(draft); }
        // 注册失败后用宿主保留的组合键更新按钮，但不能打断下一次录入。
        _refreshDetails = () => { if (!editing) hotkey.Content = KeyName(draft); };
        hotkey.Click += (_, _) => { hotkey.Focus(FocusState.Programmatic); editing = true; hotkey.Content = Get("Capture"); };
        hotkey.LostFocus += (_, _) => Reset();
        hotkey.PreviewKeyDown += (_, e) =>
        {
            if (!editing || e.Key == VirtualKey.Tab) return;
            e.Handled = true;
            if (e.Key == VirtualKey.Escape) { Reset(); return; }
            int key = (int)e.Key;
            if (key is <= 0 or 16 or 17 or 18 or 91 or 92 or (>= 160 and <= 165) or > 255) return;
            static bool Down(VirtualKey k) => (InputKeyboardSource.GetKeyStateForCurrentThread(k) & CoreVirtualKeyStates.Down) != 0;
            int modifier = (Down(VirtualKey.Menu) ? 1 : 0) | (Down(VirtualKey.Control) ? 2 : 0) | (Down(VirtualKey.Shift) ? 4 : 0);
            if (modifier == 0) return;
            draft.HotkeyKey = key;
            draft.HotkeyModifier = modifier;
            Reset();
            Alert.IsOpen = false;
            SavePreferences();
        };
        Row(Get("Shortcut"), Hint(Get("ShortcutHelp")), hotkey);
        Row(Get("ChildOption"), Hint(Get("ChildHelp")), Switch(draft.FreezeChildProcesses, b => draft.FreezeChildProcesses = b));
    }
    private void Appearance(Preferences draft)
    {
        string[] themes = ["System", "Light", "Dark"];
        Row(Get("Look"), null, Choices(themes.Select(Get).ToArray(), Array.IndexOf(themes, draft.Theme), i => draft.Theme = themes[i]));

        string[] effects = [AnimationStyles.LightRealm, AnimationStyles.Frost, "MotionOff"];
        int selected = draft.EnableAnimations ? Array.IndexOf(effects, draft.AnimationStyle) : effects.Length - 1;
        var status = Hint("");
        Row(Get("WindowAnimations"), status, Choices(effects.Select(Get).ToArray(), selected, i =>
        {
            draft.EnableAnimations = effects[i] != "MotionOff";
            if (draft.EnableAnimations) draft.AnimationStyle = effects[i];
        }));
        var policy = Choices([Get("FollowSystem"), Get("AlwaysAnimate")], draft.AlwaysAnimate ? 1 : 0, i => draft.AlwaysAnimate = i == 1);
        Row(Get("MotionPolicy"), Hint(Get("MotionPolicyHint")), policy);
        _refreshDetails = () =>
        {
            policy.IsEnabled = draft.EnableAnimations;
            status.Text = Get(!draft.EnableAnimations ? "MotionOffHint" :
                _state.Motion ? $"{draft.AnimationStyle}Hint" :
                draft.AnimationStyle == AnimationStyles.LightRealm ? "LightRealmStatic" : "MotionSuppressed");
        };

        var quality = new StackPanel { Spacing = 7 };
        quality.Children.Add(Label(Get("PreviewLabel")));
        foreach (bool blur in new[] { false, true })
        {
            var content = new StackPanel { Spacing = 2 };
            content.Children.Add(new TextBlock { Text = Get(blur ? "BlurredPreview" : "ClearPreview") });
            content.Children.Add(Hint(Get(blur ? "BlurredHint" : "ClearHint")));
            var choice = new RadioButton { Content = content, IsChecked = draft.BlurScreenshots == blur, GroupName = "Quality" };
            choice.Checked += (_, _) =>
            {
                if (draft.BlurScreenshots == blur) return;
                draft.BlurScreenshots = blur;
                SavePreferences();
            };
            quality.Children.Add(choice);
        }
        Tile(quality);
    }

    private static string? Exe(string input)
    {
        string name = input.Trim();
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name is "." or "..") return null;
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name.Length > 4 ? name : null : name + ".exe";
    }
    private static StackPanel Line() => new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private void RulesChanged()
    {
        Alert.IsOpen = false;
        SavePreferences();
        if (!_closed) RenderCategory();
    }

    private void Blocked(Preferences draft)
    {
        var input = new TextBox { PlaceholderText = Get("ChooseApp"), Width = 280 };
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(Label(Get("BlockList")));
        panel.Children.Add(Hint(Get("BlockHint")));
        var line = Line();
        line.Children.Add(input);
        line.Children.Add(ButtonFor(Get("BtnAdd"), () =>
        {
            if (Exe(input.Text) is not { } name) { Warn("RequiredExe"); return; }
            if (_state.Protected.Concat(draft.Blacklist).Contains(name, StringComparer.OrdinalIgnoreCase)) { Warn("MsgExists"); return; }
            draft.Blacklist.Add(name);
            RulesChanged();
        }));
        panel.Children.Add(line);
        Tile(panel);
        foreach (var name in draft.Blacklist) Row(name, null, ButtonFor(Get("BtnRemove"), () => { draft.Blacklist.Remove(name); RulesChanged(); }));
        var system = new StackPanel { Spacing = 8 };
        system.Children.Add(Label(Get("ProtectedList")));
        system.Children.Add(Hint(string.Join("   ·   ", _state.Protected)));
        Tile(system);
    }
    private void Linked(Preferences draft)
    {
        var panel = new StackPanel { Spacing = 10 };
        var main = new TextBox { PlaceholderText = Get("LblMainAppInput") };
        var links = new TextBox { PlaceholderText = Get("LblLinkedAppsInput") };
        panel.Children.Add(Hint(Get("LinksHint")));
        panel.Children.Add(main);
        panel.Children.Add(links);
        string? editing = null;
        var add = ButtonFor(Get("BtnAdd"), async () =>
        {
            var names = links.Text.Split([',', '，', ';', '；'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Exe).ToArray();
            if (Exe(main.Text) is not { } name || names.Length == 0 || names.Any(n => n == null || string.Equals(name, n, StringComparison.OrdinalIgnoreCase)))
            { Warn("RequiredExe"); return; }
            if (draft.LinkedApps.ContainsKey(name) && !string.Equals(editing, name, StringComparison.OrdinalIgnoreCase) &&
                !await Confirm(Get("Overwrite"), Get("LinkReplace"))) return;
            if (editing != null) draft.LinkedApps.Remove(editing);
            draft.LinkedApps[name] = names.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            RulesChanged();
        });
        panel.Children.Add(add);
        Tile(panel);
        if (draft.LinkedApps.Count == 0) OptionBody.Children.Add(Hint(Get("LinkEmpty")));
        foreach (var (name, children) in draft.LinkedApps)
        {
            var line = Line();
            line.Children.Add(ButtonFor(Get("LinkEdit"), () =>
            {
                main.Text = editing = name;
                links.Text = string.Join(", ", children);
                add.Content = Get("LinkUpdate");
                OptionsScroll.ChangeView(null, 0, null, true);
                main.Focus(FocusState.Programmatic);
            }));
            line.Children.Add(ButtonFor(Get("BtnRemove"), () => { draft.LinkedApps.Remove(name); RulesChanged(); }));
            Row(name, Hint(string.Join(", ", children)), line);
        }
    }
}
