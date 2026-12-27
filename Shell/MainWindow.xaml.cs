using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Text.Json;
using Windows.Graphics.Imaging;
using Windows.Storage;
using static WinTombstone.Localization;

namespace WinTombstone;

public sealed partial class MainWindow : Window
{
    private readonly bool _offscreen;
    private readonly nint _handle;
    private ShellSnapshot _state = null!;
    private readonly Preferences _preferences = new();
    private long _preferenceRevision;
    private AppRow[] _rows = [];
    private int _filter;
    private bool _closed, _dialog;
    private readonly ToggleButton[] _filters = new ToggleButton[3];

    internal MainWindow(bool offscreen)
    {
        InitializeComponent();
        _offscreen = offscreen;
        _handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        Title = "WinTombstone";
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "app.ico"));
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(DragRegion);
        Root.ActualThemeChanged += (_, _) => UpdateTitleBar();
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        double scale = NativeHelper.GetDpiForWindow(_handle) / 96.0;
        int w = Math.Min((int)(940 * scale), area.Width), h = Math.Min((int)(686 * scale), area.Height);
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = Math.Min((int)(760 * scale), w);
            presenter.PreferredMinimumHeight = Math.Min((int)(480 * scale), h);
        }
        AppWindow.MoveAndResize(new(offscreen ? -12000 : area.X + (area.Width - w) / 2,
            offscreen ? -12000 : area.Y + (area.Height - h) / 2, w, h));
        AppWindow.Changed += (_, e) =>
        {
            if (e.DidPresenterChange && !_closed && AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized })
                DispatcherQueue.TryEnqueue(Dismiss);
        };
        Closed += (_, _) => _closed = true;
        for (int i = 0; i < _filters.Length; i++)
        {
            int index = i;
            var button = _filters[i] = Tab();
            button.Click += (_, _) => SelectFilter(index);
            Filters.Children.Add(button);
        }
    }

    private static ToggleButton Tab() => new() { CornerRadius = new(7), Padding = new(13, 8, 13, 8) };
    private void UpdateTitleBar()
    {
        if (_closed) return;
        var bar = AppWindow.TitleBar;
        bar.ButtonBackgroundColor = Colors.Transparent;
        bar.ButtonInactiveBackgroundColor = Colors.Transparent;
        bar.ButtonForegroundColor = Root.ActualTheme == ElementTheme.Dark ? Colors.White : Colors.Black;
    }

    internal void Dismiss() { if (!_closed) Close(); }
    internal void Apply(ShellSnapshot state)
    {
        if (_closed) return;
        // 区分宿主已经确认的版本和界面已发送的版本。等待确认期间仍可接收应用行、系统策略等更新。
        if (_state != null && state.PreferenceRevision < _state.PreferenceRevision) return;
        if (state.Page == ShellPage.Saved && state.PreferenceRevision < _preferenceRevision) return;
        bool first = _state == null;
        bool newer = state.PreferenceRevision > _preferenceRevision;
        if (first || newer || state.Page == ShellPage.Saved)
        {
            _preferenceRevision = state.PreferenceRevision;
            // 控件始终引用同一份偏好，返回首页再进设置也不会读到旧值。
            _preferences.ApplyPreferences(state.Options);
        }
        _state = state with { Options = _preferences };
        RefreshView(newer);
        if (state.Page == ShellPage.Settings) ShowSettings();
        if (state.Error != null) Warn(state.Error);
        else if (first && !state.ShortcutReady) Warn("HotkeyError");
        if (first)
        {
            UpdateTitleBar();
            if (_offscreen) { AppWindow.IsShownInSwitchers = false; AppWindow.Show(false); }
            else Activate();
            Animate(_category < 0 ? Home : SettingsPanel);
            DispatcherQueue.TryEnqueue(() => Send(new(ShellAction.Ready)));
        }
        else if (!_offscreen && state.Page is ShellPage.Home or ShellPage.Settings) Activate();
    }

    private void RefreshView(bool reloadSettings = false)
    {
        var state = _state;
        bool languageChanged = CurrentLanguage != state.Options.Language;
        CurrentLanguage = state.Options.Language;
        Root.Language = CurrentLanguage == "EN" ? "en-US" : "zh-CN";
        if (languageChanged && Alert.IsOpen && Alert.Tag is string message) Alert.Message = Get(message);
        SetTheme(state.Options.Theme);
        NativeHelper.SetWindowMotion(_handle, state.Motion);
        if (!state.Motion) { Animate(Home); Animate(SettingsPanel); Animate(OptionBody); Animate(Cards); }
        SettingsCaption.Text = SettingsHeading.Text = Get("Settings");
        Heading.Text = Get("Home");
        ShortcutLabel.Text = Get("Shortcut");
        KeyText.Text = KeyName(state.Options);
        ResumeCaption.Text = Get("UnfreezeAll");
        AddCaption.Text = Get("AddApp");
        TrayHint.Text = Get("MonitorNote");
        ShowAll.Content = Get("AllHint");
        Tip(HelpButton, Get("Guide"));
        Tip(BackButton, Get("Back"));
        AutoSaveHint.Text = Get("AutoSaveHint");
        var frozen = state.Apps.Count(a => a.Frozen);
        Summary.Text = string.Format(Get("Count"), state.Apps.Length, frozen);
        ResumeAll.IsEnabled = frozen != 0 || state.Apps.Any(a => a.State == FreezeState.Preparing);
        _filters[0].Content = $"{Get("All")}  {state.Apps.Length}";
        _filters[1].Content = $"{Get("FreezeState")}  {frozen}";
        _filters[2].Content = $"{Get("Automatic")}  {state.Apps.Count(a => a.Automatic)}";
        RefreshRows();
        // 普通回执只更新快捷键或播放状态，避免清空规则输入框或打断用户操作。
        if ((languageChanged || reloadSettings) && _category >= 0) RenderCategory();
        else _refreshDetails?.Invoke();
    }

    // 设置提示使用资源键以便切换语言；包含系统错误详情的宿主消息由 Get 原样返回。
    private void Warn(string message) { Alert.Tag = message; Alert.Message = Get(message); Alert.IsOpen = true; }
    internal static void Tip(FrameworkElement element, string text)
    {
        ToolTipService.SetToolTip(element, text);
        AutomationProperties.SetName(element, text);
    }

    private void SetTheme(string value) => Root.RequestedTheme = value switch
    {
        "Dark" => ElementTheme.Dark, "Light" => ElementTheme.Light, _ => ElementTheme.Default
    };

    // 仅在切换视图时提交一次合成动画，不在空闲时启动帧循环。
    internal void Animate(UIElement panel)
    {
        var visual = ElementCompositionPreview.GetElementVisual(panel);
        visual.StopAnimation("Opacity");
        visual.Opacity = 1;
        if (!_state.Motion) return;
        using var fade = visual.Compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, .18f);
        fade.InsertKeyFrame(1, 1);
        fade.Duration = TimeSpan.FromMilliseconds(180);
        visual.StartAnimation("Opacity", fade);
    }

    internal void Send(ShellCommand command)
    {
        try { Console.WriteLine(JsonSerializer.Serialize(command)); Console.Out.Flush(); }
        catch (IOException) { Dismiss(); }
    }
    private void AddClick(object sender, RoutedEventArgs e) { SelectFilter(0); Send(new(ShellAction.Add)); }
    private void ResumeAllClick(object sender, RoutedEventArgs e) => Send(new(ShellAction.ResumeAll));
    private void SettingsClick(object sender, RoutedEventArgs e) => ShowSettings();
    private void ClearFilter(object sender, RoutedEventArgs e) => SelectFilter(0);
    private void SelectFilter(int index)
    {
        _filter = index;
        RefreshRows();
        AppScroll.ChangeView(null, 0, null, true);
        Animate(Cards);
    }
    private void RefreshRows()
    {
        for (int i = 0; i < _filters.Length; i++) _filters[i].IsChecked = i == _filter;
        var rows = _filter switch
        {
            1 => _state.Apps.Where(a => a.Frozen).ToArray(),
            2 => _state.Apps.Where(a => a.Automatic).ToArray(),
            _ => _state.Apps
        };
        Empty.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyHeading.Text = Get(_filter == 0 ? "EmptyTitle" : "EmptyFilter");
        EmptyHint.Text = _filter == 0 ? Get("AddHint") : "";
        ShowAll.Visibility = _filter == 0 ? Visibility.Collapsed : Visibility.Visible;
        bool rebuild = !rows.Select(a => a.Path).SequenceEqual(_rows.Select(a => a.Path));
        _rows = rows;
        if (rebuild) Cards.ItemsSource = rows.Select(a => a.Path).ToArray();
        else for (int i = 0; i < rows.Length; i++)
            if (Cards.TryGetElement(i) is AppCard card) card.Update(this, rows[i]);
    }
    private void PrepareCard(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs e) =>
        ((AppCard)e.Element).Update(this, _rows[e.Index]);

    internal AppRow? Neighbor(string path, int offset)
    {
        int index = Array.FindIndex(_rows, a => a.Path == path);
        return index < 0 ? null : _rows.ElementAtOrDefault(index + offset);
    }
    internal async Task<bool> Confirm(string message, string action)
    {
        if (_dialog || _closed) return false;
        _dialog = true;
        try
        {
            var dialog = new ContentDialog { XamlRoot = Root.XamlRoot, RequestedTheme = Root.RequestedTheme,
                Title = message, PrimaryButtonText = action, CloseButtonText = Get("Cancel") };
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }
        finally { _dialog = false; }
    }
    private async void HelpClick(object sender, RoutedEventArgs e)
    {
        if (_dialog) return;
        _dialog = true;
        try
        {
            var dialog = new ContentDialog { XamlRoot = Root.XamlRoot, RequestedTheme = Root.RequestedTheme,
                Title = Get("HelpQuick"), CloseButtonText = Get("GotIt"),
                Content = string.Format(Get("Quick1"), KeyText.Text) + "\n\n" + string.Join("\n\n", Get("Quick2"), Get("Quick3"), Get("Quick4")) };
            await dialog.ShowAsync();
        }
        finally { _dialog = false; }
    }

    internal async void Capture(string[] flags)
    {
        try
        {
            var bitmap = new RenderTargetBitmap();
            await bitmap.RenderAsync(Root);
            var pixels = await bitmap.GetPixelsAsync();
            var path = flags[Array.IndexOf(flags, "--render") + 1];
            var folder = await StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(path)!);
            var file = await folder.CreateFileAsync(Path.GetFileName(path), CreationCollisionOption.ReplaceExisting);
            using var stream = await file.OpenAsync(FileAccessMode.ReadWrite);
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)bitmap.PixelWidth,
                (uint)bitmap.PixelHeight, 96, 96, System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.ToArray(pixels));
            await encoder.FlushAsync();
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; }
        finally { Dismiss(); }
    }
}
