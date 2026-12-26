using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.System;
using Windows.UI.Core;
using static WinTombstone.Localization;

namespace WinTombstone;

public sealed partial class MainWindow
{
    private Preferences? _draft;
    private static readonly string[] Tabs = ["TabGeneral", "TabAppearance", "TabBlacklist", "TabLinked"];

    private void BeginEdit()
    {
        if (_draft != null) return;
        _draft = new();
        _draft.ApplyPreferences(_state.Options);
        SettingsButton.IsEnabled = false;
        SaveButton.IsEnabled = CancelButton.IsEnabled = BackButton.IsEnabled = true;
        Home.Visibility = Visibility.Collapsed;
        SettingsPanel.Visibility = Visibility.Visible;
        Categories.Children.Clear();
        for (int i = 0; i < Tabs.Length; i++)
        {
            int index = i;
            var tab = Tab();
            tab.Content = Get(Tabs[i]);
            tab.Click += (_, _) => Category(index);
            Categories.Children.Add(tab);
        }
        Category(0);
        Animate(SettingsPanel);
    }

    private void EndEdit()
    {
        _draft = null;
        SettingsButton.IsEnabled = true;
        OptionBody.Children.Clear();
        SettingsPanel.Visibility = Visibility.Collapsed;
        Home.Visibility = Visibility.Visible;
        SetTheme(_state.Options.Theme);
        Animate(Home);
    }
    private void CancelClick(object sender, RoutedEventArgs e) => EndEdit();
    private void SaveClick(object sender, RoutedEventArgs e)
    {
        if (_draft == null) return;
        SaveButton.IsEnabled = false;
        CancelButton.IsEnabled = BackButton.IsEnabled = false;
        Send(new(ShellAction.Save, Options: _draft));
    }
    internal void Category(int index)
    {
        if (_draft == null) return;
        for (int i = 0; i < Tabs.Length; i++) ((ToggleButton)Categories.Children[i]).IsChecked = i == index;
        OptionBody.Children.Clear();
        OptionsScroll.ChangeView(null, 0, null, true);
        switch (index)
        {
            case 0: General(_draft); break;
            case 1: Appearance(_draft); break;
            case 2: Blocked(_draft); break;
            case 3: Linked(_draft); break;
        }
        Animate(OptionBody);
    }

    private TextBlock Hint(string text) => new() { Text = text, Style = (Style)Root.Resources["Subtext"] };
    private static TextBlock Label(string text) => new() { Text = text, FontSize = 15,
        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private void Tile(UIElement child) => OptionBody.Children.Add(new Border { Style = (Style)Root.Resources["Tile"], Child = child });
    private void Row(string title, string? hint, FrameworkElement control)
    {
        var grid = new Grid { ColumnSpacing = 18 };
        grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var text = new StackPanel { Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Label(title));
        if (hint != null) text.Children.Add(Hint(hint));
        grid.Children.Add(text);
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
    private static ComboBox Choices(string[] names, int current, Action<int> changed)
    {
        var box = new ComboBox { ItemsSource = names, SelectedIndex = current, Width = 186 };
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex != -1) changed(box.SelectedIndex); };
        return box;
    }
    private static ToggleSwitch Switch(bool value, Action<bool> changed)
    {
        var toggle = new ToggleSwitch { OnContent = Get("On"), OffContent = Get("Off"), IsOn = value, MinWidth = 0 };
        toggle.Toggled += (_, _) => changed(toggle.IsOn);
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
        };
        Row(Get("Shortcut"), Get("ShortcutHelp"), hotkey);
        Row(Get("ChildOption"), Get("ChildHelp"), Switch(draft.FreezeChildProcesses, b => draft.FreezeChildProcesses = b));
    }
    private void Appearance(Preferences draft)
    {
        string[] themes = ["System", "Light", "Dark"];
        Row(Get("Look"), null, Choices(themes.Select(Get).ToArray(), Array.IndexOf(themes, draft.Theme), i =>
        {
            draft.Theme = themes[i];
            SetTheme(draft.Theme);
        }));
        var quality = new StackPanel { Spacing = 7 };
        quality.Children.Add(Label(Get("PreviewLabel")));
        foreach (bool blur in new[] { false, true })
        {
            var content = new StackPanel { Spacing = 2 };
            content.Children.Add(new TextBlock { Text = Get(blur ? "BlurredPreview" : "ClearPreview") });
            content.Children.Add(Hint(Get(blur ? "BlurredHint" : "ClearHint")));
            var choice = new RadioButton { Content = content, IsChecked = draft.BlurScreenshots == blur, GroupName = "Quality" };
            choice.Checked += (_, _) => draft.BlurScreenshots = blur;
            quality.Children.Add(choice);
        }
        Tile(quality);
        int mode = !draft.EnableAnimations ? 2 : draft.AlwaysAnimate ? 1 : 0;
        Row(Get("WindowAnimations"), Get(_state.SystemMotion ? "MotionHint" : "MotionSuppressed"),
            Choices([Get("System"), Get("AlwaysAnimate"), Get("MotionOff")], mode, i =>
            {
                draft.EnableAnimations = i != 2;
                draft.AlwaysAnimate = i == 1;
                Animate(OptionBody);
            }));
    }

    private static string? Exe(string input)
    {
        string name = input.Trim();
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name is "." or "..") return null;
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name.Length > 4 ? name : null : name + ".exe";
    }
    private static StackPanel Line() => new() { Orientation = Orientation.Horizontal, Spacing = 8 };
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
            if (Exe(input.Text) is not { } name) { Warn(Get("RequiredExe")); return; }
            if (_state.Protected.Concat(draft.Blacklist).Contains(name, StringComparer.OrdinalIgnoreCase)) { Warn(Get("MsgExists")); return; }
            draft.Blacklist.Add(name);
            Alert.IsOpen = false;
            Category(2);
        }));
        panel.Children.Add(line);
        Tile(panel);
        foreach (var name in draft.Blacklist) Row(name, null, ButtonFor(Get("BtnRemove"), () => { draft.Blacklist.Remove(name); Category(2); }));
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
            { Warn(Get("RequiredExe")); return; }
            if (draft.LinkedApps.ContainsKey(name) && !string.Equals(editing, name, StringComparison.OrdinalIgnoreCase) &&
                !await Confirm(Get("Overwrite"), Get("BtnSave"))) return;
            if (editing != null) draft.LinkedApps.Remove(editing);
            draft.LinkedApps[name] = names.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            Alert.IsOpen = false;
            Category(3);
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
                add.Content = Get("BtnSave");
                OptionsScroll.ChangeView(null, 0, null, true);
                main.Focus(FocusState.Programmatic);
            }));
            line.Children.Add(ButtonFor(Get("BtnRemove"), () => { draft.LinkedApps.Remove(name); Category(3); }));
            Row(name, string.Join(", ", children), line);
        }
    }
}
