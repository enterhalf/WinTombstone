using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using Microsoft.Win32;
using static WinTombstone.Localization;

namespace WinTombstone;

// 生命周期只由托盘宿主管理，关闭、重启或崩溃的 WinUI 界面不持有任何冻结责任。
internal sealed class TrayHost : Form
{
    private readonly CoreManager _core;
    private readonly NotifyIcon _tray = new();
    private readonly ContextMenuStrip _menu = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private ShellConnection? _shell;
    private Icon? _icon;
    private int _hotkey;
    private long _preferenceRevision;
    private bool _released, _pending, _exiting;
    internal bool Monitoring => _timer.Enabled;
    internal int? ShellPid => _shell?.Pid;
    internal bool ShellReady { get; private set; }
    internal static string ShellPath => Path.Combine(AppContext.BaseDirectory, "Shell", "WinTombstone.Shell.exe");

    public TrayHost(CoreManager core, bool open = true)
    {
        _core = core;
        ShowInTaskbar = false;
        _ = Handle;
        _tray.ContextMenuStrip = _menu;
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Open(); };
        _timer.Tick += async (_, _) =>
        {
            try { await core.TickAsync(); }
            catch (Exception e) { Trace.TraceError(e.ToString()); Error(e.Message); }
            finally { if (!_released) UpdateTimer(); }
        };
        SystemEvents.UserPreferenceChanged += PreferencesChanged;
        UpdateIcon();
        UpdateMenu();
        _tray.Visible = true;
        core.Error += Error;
        core.Settings.Whitelist.ListChanged += Changed;
        Register(core.Settings);
        UpdateTimer();
        if (open) BeginInvoke(() => Open());
        if (core.LoadWarning != null) Error(Get("Backup") + " " + core.LoadWarning);
    }

    protected override void SetVisibleCore(bool value) => base.SetVisibleCore(false);

    private void UpdateIcon()
    {
        bool dark = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 1) is 0;
        int size = Math.Max(NativeHelper.GetSystemMetrics(NativeHelper.SM_CXICON), 32);
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        using (var pen = new Pen(dark ? Color.White : Color.FromArgb(24, 100, 193), size / 14f))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Snowflake.Draw(g, pen, size / 2f, size / 2f, size * .42f);
        }
        var handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            var old = _icon;
            _tray.Icon = _icon = (Icon)borrowed.Clone();
            old?.Dispose();
        }
        finally { NativeHelper.DestroyIcon(handle); }
    }

    private void PreferencesChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (_released || !IsHandleCreated) return;
        BeginInvoke(() =>
        {
            if (_released) return;
            if (e.Category == UserPreferenceCategory.General) UpdateIcon();
            FormStyle.RefreshMotion(_core.Settings);
            Send();
        });
    }

    private void UpdateMenu()
    {
        _tray.Text = Get("Title");
        while (_menu.Items.Count != 0) _menu.Items[0].Dispose();
        _menu.Items.Add(Get("Open"), null, (_, _) => Open());
        _menu.Items.Add(Get("UnfreezeAll"), null, (_, _) => _core.RestoreAll());
        _menu.Items.Add(Get("Settings"), null, (_, _) => Open(ShellPage.Settings));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(Get("Exit"), null, (_, _) => Close());
    }

    private void UpdateTimer()
    {
        int interval = _core.MonitorInterval;
        if (interval != 0 && interval != _timer.Interval) _timer.Interval = interval;
        _timer.Enabled = interval != 0;
    }

    private void Changed(object? sender, ListChangedEventArgs e)
    {
        if (_released) return;
        if (e.ListChangedType != ListChangedType.ItemChanged || e.PropertyDescriptor?.Name is nameof(TargetApp.AutoFreeze) or nameof(TargetApp.TimeoutSeconds))
            _core.SaveSettings();
        UpdateTimer();
        if (_shell == null || _pending) return;
        _pending = true;
        BeginInvoke(() => { _pending = false; Send(); });
    }

    internal void Open(ShellPage page = ShellPage.Home, string? executable = null, bool hidden = false)
    {
        if (_released || _exiting) return;
        try
        {
            if (_shell?.Exited == true)
            {
                // 子进程退出不等于已读完 stdout。Closed 排在最后一条命令后，等它处理完再给新界面发快照。
                _shell.Closed += _ => Open(page, executable, hidden);
                return;
            }
            if (_shell == null)
            {
                ShellReady = false;
                _shell = new ShellConnection(this, executable ?? ShellPath, hidden);
                _shell.Received += Execute;
                _shell.Closed += failed =>
                {
                    _shell?.Dispose();
                    _shell = null;
                    ShellReady = false;
                    if (failed) Error(Get("ShellError"));
                };
            }
            else if (!hidden)
            {
                nint window = _shell.Window;
                if (window != 0) NativeHelper.SetForegroundWindow(window);
            }
            Send(page);
        }
        catch (Exception e) { Trace.TraceError(e.ToString()); Error(Get("ShellError")); }
    }

    internal ShellSnapshot Snapshot(ShellPage page = ShellPage.None, string? error = null)
    {
        var prefs = new Preferences();
        prefs.ApplyPreferences(_core.Settings);
        return new(prefs, _core.Settings.Whitelist.Select(a => new AppRow(a.ExePath, a.AppName, a.State, a.AutoFreeze, a.TimeoutSeconds)).ToArray(),
            CoreManager.SystemBlacklist.Order(StringComparer.OrdinalIgnoreCase).ToArray(), FormStyle.SystemMotion, _hotkey != 0, page, error,
            _preferenceRevision);
    }

    private void Send(ShellPage page = ShellPage.None, string? error = null) => _shell?.Post(Snapshot(page, error));

    private void Error(string message)
    {
        if (_released) return;
        if (_shell != null) Send(error: message);
        else _tray.ShowBalloonTip(3500, Get("Title"), message, ToolTipIcon.Warning);
    }

    private bool Register(Preferences settings)
    {
        if (_hotkey != 0 && settings.HotkeyModifier == _core.Settings.HotkeyModifier && settings.HotkeyKey == _core.Settings.HotkeyKey) return true;
        int next = _hotkey == 9000 ? 9001 : 9000;
        if (!NativeHelper.RegisterHotKey(Handle, next, (uint)settings.HotkeyModifier | 0x4000, (uint)settings.HotkeyKey)) return false;
        if (_hotkey != 0) NativeHelper.UnregisterHotKey(Handle, _hotkey);
        _hotkey = next;
        return true;
    }

    private async void Execute(ShellCommand command)
    {
        try { await HandleCommand(command); }
        catch (Exception e) { Trace.TraceError(e.ToString()); Error(e.Message); }
    }

    internal async Task HandleCommand(ShellCommand command)
    {
        if (_exiting || _released) return;
        var list = _core.Settings.Whitelist;
        TargetApp? Find(string? path) => list.FirstOrDefault(a => StringComparer.OrdinalIgnoreCase.Equals(a.ExePath, path));
        switch (command.Action)
        {
            case ShellAction.Ready: ShellReady = true; return;
            case ShellAction.ResumeAll: _core.RestoreAll(); return;
            case ShellAction.Save:
                if (command.Options == null || (command.PreferenceRevision != 0 && command.PreferenceRevision <= _preferenceRevision)) return;
                var prefs = new Preferences();
                prefs.ApplyPreferences(command.Options);
                bool registered = Register(prefs);
                if (!registered)
                {
                    // Register 先试新组合再释放旧组合。冲突只回退这两个字段，不能丢掉同批其他更改。
                    prefs.HotkeyModifier = _core.Settings.HotkeyModifier;
                    prefs.HotkeyKey = _core.Settings.HotkeyKey;
                }
                bool languageChanged = prefs.Language != _core.Settings.Language;
                _core.Settings.ApplyPreferences(prefs);
                _preferenceRevision = command.PreferenceRevision == 0 ? _preferenceRevision + 1 : command.PreferenceRevision;
                _core.PreferencesChanged();
                UpdateTimer();
                FormStyle.RefreshMotion(_core.Settings);
                if (languageChanged) UpdateMenu();
                Send(ShellPage.Saved, registered ? null : _hotkey == 0 ? "HotkeyError" : "HotkeyConflict");
                return;
            case ShellAction.Add:
                using (var dialog = new OpenFileDialog { Filter = Get("ExeFilter"), Multiselect = true, RestoreDirectory = true })
                {
                    if (dialog.ShowDialog(new DialogOwner(_shell?.Window ?? Handle)) == DialogResult.OK)
                        foreach (var path in dialog.FileNames) Add(path);
                }
                return;
        }
        if (Find(command.Path) is not { } app) { Send(); return; }
        switch (command.Action)
        {
            case ShellAction.Freeze:
                if (!app.IsFrozen && !app.Busy) await _core.FreezeAsync(app);
                break;
            case ShellAction.Resume: if (app.IsFrozen) _core.Unfreeze(app); break;
            case ShellAction.Remove: if (!app.Busy && _core.Unfreeze(app)) list.Remove(app); break;
            case ShellAction.Automatic: app.AutoFreeze = command.Value != 0; break;
            case ShellAction.Timeout:
                if (command.Value is < 1 or > TargetApp.MaxTimeout) Error(Get("TimeoutError"));
                else app.TimeoutSeconds = command.Value;
                break;
            case ShellAction.Move:
                if (Find(command.Destination) is { } other && other != app)
                {
                    int index = list.IndexOf(other);
                    list.Remove(app);
                    list.Insert(index, app);
                }
                break;
        }
    }

    private sealed class DialogOwner(nint hwnd) : IWin32Window { public nint Handle => hwnd; }

    private TargetApp? Add(string path)
    {
        if (_core.IsBlacklisted(path)) { Error(Get("Protected")); return null; }
        var list = _core.Settings.Whitelist;
        var app = list.FirstOrDefault(a => StringComparer.OrdinalIgnoreCase.Equals(a.ExePath, path));
        if (app != null) return app;
        app = new() { ExePath = path, AppName = Path.GetFileNameWithoutExtension(path) };
        list.Add(app);
        return app;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312 && _hotkey != 0 && m.WParam == _hotkey && !_exiting) FreezeForeground();
        base.WndProc(ref m);
    }

    private async void FreezeForeground()
    {
        if (_core.Busy) { Error(Get("Busy")); return; }
        int pid = NativeHelper.ForegroundPid();
        if (pid == Environment.ProcessId || pid == _shell?.Pid || NativeHelper.Inspect(pid) is not { } target) return;
        if (Add(target.Path) is { IsFrozen: false } app) await _core.FreezeAsync(app, expected: target.Key);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        _exiting = true;
        _timer.Stop();
        if (!_core.RestoreAll())
        {
            e.Cancel = true;
            MessageBox.Show(Get("RestoreError"), Get("Title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        try { _core.Flush(); }
        catch (Exception ex)
        {
            Trace.TraceError(ex.ToString());
            if (MessageBox.Show(Get("ExitSave"), Get("Title"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) e.Cancel = true;
        }
        if (e.Cancel) { _exiting = false; UpdateTimer(); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_released)
        {
            _released = true;
            SystemEvents.UserPreferenceChanged -= PreferencesChanged;
            _core.Settings.Whitelist.ListChanged -= Changed;
            _core.Error -= Error;
            if (IsHandleCreated && _hotkey != 0) NativeHelper.UnregisterHotKey(Handle, _hotkey);
            _shell?.Dispose();
            OverlayForm.FinishTransitions();
            _timer.Dispose();
            _tray.Dispose();
            _icon?.Dispose();
            _menu.Dispose();
        }
        base.Dispose(disposing);
    }
}
