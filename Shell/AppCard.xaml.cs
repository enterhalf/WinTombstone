using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;
using static WinTombstone.Localization;

namespace WinTombstone;

public sealed partial class AppCard : UserControl
{
    private MainWindow _window = null!;
    private AppRow? _row;
    private string? _language;
    private bool _binding;
    private double? _origin;
    private int _offset;
    public AppCard() => InitializeComponent();

    internal void Update(MainWindow window, AppRow row)
    {
        if (_row == row && _language == CurrentLanguage) return;
        _language = CurrentLanguage;
        _window = window;
        var previous = _row;
        _row = row;
        _binding = true;
        try
        {
            if (previous?.Path != row.Path)
            {
                MainWindow.Tip(Identity, row.Path);
                _ = LoadIcon(row.Path);
            }
            if (previous?.Path == row.Path && previous.Frozen != row.Frozen) window.Animate(this);
            FrozenOutline.Visibility = row.Frozen ? Visibility.Visible : Visibility.Collapsed;
            AppTitle.Text = row.Name;
            Status.Text = Get(row.State switch
            {
                FreezeState.Manual => "ManualState", FreezeState.Automatic => "AutoState",
                FreezeState.Preparing => "Busy", FreezeState.RecoveryRequired => "Retry", _ => "ReadyState"
            });
            Dot.Fill = new SolidColorBrush(row.State switch
            {
                FreezeState.RecoveryRequired => Colors.OrangeRed, FreezeState.Preparing => Colors.Goldenrod,
                FreezeState.Automatic or FreezeState.Manual => ColorHelper.FromArgb(255, 23, 158, 228),
                _ => ColorHelper.FromArgb(255, 141, 151, 170)
            });
            AutoLabel.Text = Get("Automatic");
            MainWindow.Tip(AutoToggle, Get("Automatic"));
            MainWindow.Tip(Seconds, Get("Countdown"));
            MainWindow.Tip(MoreButton, Get("More"));
            AutoToggle.IsOn = row.Automatic;
            if (previous?.Path != row.Path || previous.Seconds != row.Seconds) Seconds.Value = row.Seconds;
            Seconds.IsEnabled = row.Automatic;
            Unit.Text = Get("SecondsUnit");
            ActionButton.IsEnabled = row.State != FreezeState.Preparing;
            ActionButton.Style = (Style)Application.Current.Resources[row.Frozen ? "AccentButtonStyle" : "DefaultButtonStyle"];
            ActionIcon.Glyph = row.Frozen ? "\uE768" : "\uE769";
            ActionLabel.Text = Get(row.State == FreezeState.RecoveryRequired ? "Retry" : row.Frozen ? "Thaw" : "Freeze");
        }
        finally { _binding = false; }
    }

    private async Task LoadIcon(string path)
    {
        Logo.Source = null;
        Fallback.Visibility = Visibility.Visible;
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            using var thumb = await file.GetThumbnailAsync(ThumbnailMode.SingleItem, 48, ThumbnailOptions.UseCurrentScale);
            if (thumb == null || _row?.Path != path) return;
            var image = new BitmapImage();
            await image.SetSourceAsync(thumb);
            if (_row?.Path != path) return;
            Logo.Source = image;
            Fallback.Visibility = Visibility.Collapsed;
        }
        catch (Exception) { /* 程序被移动或图标不可用时保留通用图标。 */ }
    }

    private void ToggleFromLabel(object sender, TappedRoutedEventArgs e) => AutoToggle.IsOn = !AutoToggle.IsOn;

    private void AutomaticChanged(object sender, RoutedEventArgs e)
    {
        if (!_binding && _row != null) _window.Send(new(ShellAction.Automatic, _row.Path, AutoToggle.IsOn ? 1 : 0));
    }
    private void TimeoutChanged(NumberBox sender, NumberBoxValueChangedEventArgs e)
    {
        if (_binding || _row == null) return;
        if (!double.IsFinite(e.NewValue) || e.NewValue != Math.Truncate(e.NewValue)) { sender.Value = _row.Seconds; return; }
        if (e.NewValue != _row.Seconds) _window.Send(new(ShellAction.Timeout, _row.Path, (int)e.NewValue));
    }
    private void PerformAction(object sender, RoutedEventArgs e)
    {
        if (_row != null) _window.Send(new(_row.Frozen ? ShellAction.Resume : ShellAction.Freeze, _row.Path));
    }
    private void ShowMenu(object sender, RoutedEventArgs e)
    {
        if (_row is not { } row) return;
        var flyout = new MenuFlyout();
        void Item(string key, string glyph, bool enabled, Action click)
        {
            var item = new MenuFlyoutItem { Text = Get(key), Icon = new FontIcon { Glyph = glyph }, IsEnabled = enabled };
            item.Click += (_, _) => click();
            flyout.Items.Add(item);
        }
        Item("Up", "\uE74A", _window.Neighbor(row.Path, -1) != null, () => Move(row.Path, -1));
        Item("Down", "\uE74B", _window.Neighbor(row.Path, 1) != null, () => Move(row.Path, 1));
        flyout.Items.Add(new MenuFlyoutSeparator());
        Item("BtnRemove", "\uE74D", row.State != FreezeState.Preparing, async () =>
        {
            if (await _window.Confirm(Get("RemoveHint") + "\n" + row.Name, Get("BtnRemove")))
                _window.Send(new(ShellAction.Remove, row.Path));
        });
        flyout.ShowAt(MoreButton);
    }
    private void Move(string path, int offset)
    {
        if (offset != 0 && _window.Neighbor(path, offset) is { } target)
            _window.Send(new(ShellAction.Move, path, Destination: target.Path));
    }
    private void Grab(object sender, PointerRoutedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || !Grip.CapturePointer(e.Pointer)) return;
        _origin = e.GetCurrentPoint(null).Position.Y;
        _offset = 0;
        Opacity = .75;
    }
    private void Drag(object sender, PointerRoutedEventArgs e)
    {
        if (_origin == null || _row == null) return;
        double y = e.GetCurrentPoint(null).Position.Y - _origin.Value;
        int offset = (int)Math.Round(y / (ActualHeight + 8));
        if (_window.Neighbor(_row.Path, offset) == null) return;
        _offset = offset;
        RenderTransform = new TranslateTransform { Y = y };
    }
    private void FinishMove(object sender, PointerRoutedEventArgs e)
    {
        if (_origin != null && _row != null) Move(_row.Path, _offset);
        Grip.ReleasePointerCapture(e.Pointer);
    }
    private void Release(object sender, PointerRoutedEventArgs e)
    {
        Opacity = 1;
        _origin = null;
        RenderTransform = null;
    }
}
