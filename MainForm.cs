using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using Microsoft.Win32;
using static WinTombstone.Localization;

namespace WinTombstone;

public partial class MainForm : Form
{
    private readonly CoreManager _core;
    private readonly Label _heading = new() { AutoSize = true, ForeColor = FormStyle.Ink };
    private readonly Label _summary = new() { AutoSize = true, ForeColor = FormStyle.Muted };
    private readonly Label _status = new() { AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Bottom };
    private readonly Font _titleFont = new("Segoe UI", 14, FontStyle.Bold);
    private readonly Font _headerFont = new("Segoe UI", 9, FontStyle.Bold);
    private readonly BindingSource _source = new();
    private Icon? _trayImage;
    private int _hotkeyId;
    private bool _exitRequested, _released, _settingsOpen;
    private TargetApp? _dragItem;
    private Rectangle _dragBox;
    private int Px(int value) => LogicalToDeviceUnits(value);

    public MainForm() : this(new CoreManager()) { }

    internal MainForm(CoreManager core)
    {
        _core = core;
        InitializeComponent();
        FormStyle.BindMotion(this, core.Settings);
        _core.Error += ShowError;
        InitGrid();
        InitEvents();
        ApplyLanguage();
        UpdateThemedIcon();
        SystemEvents.UserPreferenceChanged += UserPreferenceChanged;
        Shown += (_, _) =>
        {
            if (!RegisterShortcut(_core.Settings)) ShowError(Get("HotkeyError"));
            else Ready();
            if (_core.LoadWarning != null) ShowError(Get("Backup") + " " + _core.LoadWarning);
            timerCheck.Start();
        };
    }

    private void UserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (!IsHandleCreated || _released) return;
        BeginInvoke(() =>
        {
            if (_released) return;
            if (e.Category == UserPreferenceCategory.General) UpdateThemedIcon();
            FormStyle.RefreshMotion(_core.Settings);
        });
    }

    private void UpdateThemedIcon()
    {
        bool dark = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 1) is 0;
        int size = Math.Max(NativeHelper.GetSystemMetrics(NativeHelper.SM_CXICON), 32);
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        using (var pen = new Pen(dark ? Color.White : FormStyle.Accent, Math.Max(1.5f, size / 16f)))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Snowflake.Draw(g, pen, size / 2f, size / 2f, size * .42f);
        }
        var handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            var old = _trayImage;
            _trayImage = (Icon)borrowed.Clone();
            Icon = notifyIcon1.Icon = _trayImage;
            old?.Dispose();
        }
        finally { NativeHelper.DestroyIcon(handle); }
    }

    private void InitGrid()
    {
        MinimumSize = new Size(Px(690), Px(385));
        BackColor = FormStyle.Surface;
        Padding = new Padding(Px(20), 0, Px(20), 0);
        pnlTop.Height = Px(84);
        pnlTop.Padding = new Padding(0, Px(24), 0, Px(24));
        _heading.Location = new(Px(44), Px(15));
        _heading.Font = _titleFont;
        _summary.Location = new(Px(46), Px(46));
        pnlTop.Paint += (_, e) => DrawMark(e.Graphics, Px(18), Px(41), Px(15));
        pnlTop.Controls.AddRange([_heading, _summary]);
        btnUnfreezeAll.Dock = DockStyle.Right;
        btnUnfreezeAll.Width = Px(126);
        btnHelp.Width = btnSettings.Width = Px(78);
        FormStyle.Button(btnUnfreezeAll, true);
        FormStyle.Button(btnSettings, false);
        FormStyle.Button(btnHelp, false);
        _status.Height = Px(42);
        Controls.Add(_status);
        _status.SendToBack();

        dgvList.EnableHeadersVisualStyles = false;
        dgvList.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        dgvList.ColumnHeadersHeight = Px(40);
        dgvList.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        dgvList.ColumnHeadersDefaultCellStyle = new() { Font = _headerFont, ForeColor = FormStyle.Muted,
            BackColor = Color.FromArgb(229, 237, 247), Alignment = DataGridViewContentAlignment.MiddleCenter };
        dgvList.DefaultCellStyle = new() { ForeColor = FormStyle.Ink, BackColor = Color.White,
            SelectionForeColor = FormStyle.Ink, SelectionBackColor = Color.FromArgb(228, 240, 255),
            Alignment = DataGridViewContentAlignment.MiddleCenter };
        dgvList.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        dgvList.GridColor = FormStyle.Line;
        dgvList.RowTemplate.Height = Px(46);
        dgvList.AllowDrop = true;
        dgvList.AutoGenerateColumns = false;
        dgvList.Columns.AddRange(
            new DataGridViewTextBoxColumn { Name = "ColName", DataPropertyName = nameof(TargetApp.AppName), ReadOnly = true, FillWeight = 185 },
            new DataGridViewButtonColumn { Name = "ColFrozen", FlatStyle = FlatStyle.Flat, ReadOnly = true, FillWeight = 107 },
            new DataGridViewCheckBoxColumn { Name = "ColAuto", DataPropertyName = nameof(TargetApp.AutoFreeze), FillWeight = 95 },
            new DataGridViewTextBoxColumn { Name = "ColTimeout", DataPropertyName = nameof(TargetApp.TimeoutSeconds), FillWeight = 105 },
            new DataGridViewButtonColumn { Name = "ColAction", FlatStyle = FlatStyle.Flat, ReadOnly = true, FillWeight = 75 });
        foreach (DataGridViewColumn col in dgvList.Columns) col.SortMode = DataGridViewColumnSortMode.NotSortable;
        dgvList.Columns[0].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        dgvList.Columns[0].DefaultCellStyle.Padding = new Padding(Px(14), 0, 0, 0);
        dgvList.Columns[0].HeaderCell.Style = dgvList.Columns[0].DefaultCellStyle.Clone();
        dgvList.CellFormatting += FormatCell;
        dgvList.CellPainting += PaintAction;
        dgvList.Paint += PaintEmpty;
        _source.DataSource = _core.Settings.Whitelist;
        dgvList.DataSource = _source;
    }

    private static void DrawMark(Graphics g, int x, int y, int r)
    {
        using var pen = new Pen(FormStyle.Accent, Math.Max(2, r / 7f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Snowflake.Draw(g, pen, x, y, r);
    }

    private void PaintEmpty(object? sender, PaintEventArgs e)
    {
        if (dgvList.Rows.Count > 0) return;
        int mid = (dgvList.Height + dgvList.ColumnHeadersHeight) / 2;
        DrawMark(e.Graphics, dgvList.Width / 2, mid - Px(37), Px(24));
        TextRenderer.DrawText(e.Graphics, Get("EmptyTitle"), _titleFont, new Rectangle(0, mid, dgvList.Width, Px(32)), FormStyle.Ink, TextFormatFlags.HorizontalCenter);
        string message = _hotkeyId == 0 ? Get("HotkeyError") : string.Format(Get("EmptyBody"), Shortcut());
        TextRenderer.DrawText(e.Graphics, message, Font, new Rectangle(0, mid + Px(36), dgvList.Width, Px(45)), FormStyle.Muted, TextFormatFlags.HorizontalCenter);
    }

    private void FormatCell(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || dgvList.Rows[e.RowIndex].DataBoundItem is not TargetApp app) return;
        if (e.ColumnIndex == 1) e.Value = Get(app.Busy ? "Busy" : app.NeedsRetry ? "Retry" : app.IsFrozen ? "Thaw" : "Freeze");
        if (e.ColumnIndex == 4) e.Value = Get("ActionDelete");
        if (e.ColumnIndex == 0 && e.CellStyle != null)
            e.CellStyle.ForeColor = app.NeedsRetry ? Color.Firebrick : app.IsFrozen ? FormStyle.Accent : FormStyle.Ink;
    }

    private void PaintAction(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex is not (1 or 4) || e.Graphics == null ||
            dgvList.Rows[e.RowIndex].DataBoundItem is not TargetApp app) return;
        e.PaintBackground(e.CellBounds, true);
        bool remove = e.ColumnIndex == 4;
        var color = remove || app.NeedsRetry ? Color.Firebrick : FormStyle.Accent;
        if (app.Busy) color = FormStyle.Muted;
        var box = e.CellBounds;
        box.Inflate(-Px(8), -Px(8));
        if (!remove)
        {
            using var brush = new SolidBrush(app.NeedsRetry ? Color.MistyRose : app.IsFrozen ? FormStyle.Accent : FormStyle.Surface);
            e.Graphics.FillRectangle(brush, box);
            if (app.IsFrozen && !app.NeedsRetry) color = Color.White;
        }
        TextRenderer.DrawText(e.Graphics, e.FormattedValue?.ToString(), Font, box, color,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        e.Handled = true;
    }

    private void UpdateSummary() => _summary.Text = string.Format(Get("Count"), _source.Count, _core.Settings.Whitelist.Count(a => a.IsFrozen));

    private void ApplyLanguage()
    {
        Text = notifyIcon1.Text = Get("Title");
        _heading.Text = "WinTombstone";
        foreach (DataGridViewColumn column in dgvList.Columns) column.HeaderText = Get(column.Name);
        btnUnfreezeAll.Text = Get("UnfreezeAll");
        btnHelp.Text = Get("Help");
        btnSettings.Text = settingsMenuItemMain.Text = settingsMenuItemTray.Text = Get("Settings");
        exitMenuItem.Text = Get("Exit");
        UpdateSummary();
        Ready();
    }

    private string Shortcut()
    {
        var settings = _core.Settings;
        int mods = settings.HotkeyModifier;
        string key = settings.HotkeyKey == (int)Keys.Oemtilde ? "~" : ((Keys)settings.HotkeyKey).ToString();
        return ((mods & 2) != 0 ? "Ctrl + " : "") + ((mods & 1) != 0 ? "Alt + " : "") + ((mods & 4) != 0 ? "Shift + " : "") + key;
    }

    private void Ready()
    {
        _status.ForeColor = FormStyle.Muted;
        _status.Text = _hotkeyId == 0 ? Get("HotkeyError") : $"{Get("Ready")}   {Shortcut()}";
        dgvList.Invalidate();
    }

    private void ShowError(string message)
    {
        if (_released) return;
        _status.ForeColor = Color.Firebrick;
        _status.Text = message;
        if (!Visible || WindowState == FormWindowState.Minimized) notifyIcon1.ShowBalloonTip(3000, Text, message, ToolTipIcon.Warning);
    }

    private bool RegisterShortcut(AppSettings settings)
    {
        if (_hotkeyId != 0 && settings.HotkeyModifier == _core.Settings.HotkeyModifier && settings.HotkeyKey == _core.Settings.HotkeyKey) return true;
        int next = _hotkeyId == 9000 ? 9001 : 9000;
        if (!NativeHelper.RegisterHotKey(Handle, next, (uint)settings.HotkeyModifier | 0x4000, (uint)settings.HotkeyKey)) return false;
        if (_hotkeyId != 0) NativeHelper.UnregisterHotKey(Handle, _hotkeyId);
        _hotkeyId = next;
        return true;
    }

    private void OpenSettings(object? sender, EventArgs e)
    {
        if (_settingsOpen) return;
        _settingsOpen = true;
        try
        {
            using var dialog = new SettingsForm(_core.Settings, draft =>
            {
                if (!RegisterShortcut(draft)) { MessageBox.Show(Get("HotkeyError"), Text); return false; }
                _core.Settings.ApplyPreferences(draft);
                _core.PreferencesChanged();
                FormStyle.RefreshMotion(_core.Settings);
                return true;
            });
            if (dialog.ShowDialog(this) == DialogResult.OK) ApplyLanguage();
        }
        finally { _settingsOpen = false; }
    }

    private void InitEvents()
    {
        _core.Settings.Whitelist.ListChanged += (_, e) =>
        {
            if (_released) return;
            UpdateSummary();
            if (e.ListChangedType != ListChangedType.ItemChanged || e.PropertyDescriptor?.Name is nameof(TargetApp.AutoFreeze) or nameof(TargetApp.TimeoutSeconds))
                _core.SaveSettings();
            if (e.NewIndex >= 0 && e.NewIndex < dgvList.RowCount) dgvList.InvalidateRow(e.NewIndex);
        };
        dgvList.CellContentClick += CellClicked;
        dgvList.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (dgvList.IsCurrentCellDirty && dgvList.CurrentCell is DataGridViewCheckBoxCell)
                dgvList.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        dgvList.CellValidating += (_, e) =>
        {
            if (e.ColumnIndex != 3 || !dgvList.IsCurrentCellInEditMode) return;
            if (!int.TryParse(e.FormattedValue?.ToString(), out int value) || value is < 1 or > TargetApp.MaxTimeout)
            {
                e.Cancel = true;
                ShowError(Get("TimeoutError"));
            }
            else Ready();
        };
        dgvList.DataError += (_, e) => { e.ThrowException = false; ShowError(Get("TimeoutError")); };
        dgvList.CellToolTipTextNeeded += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == 0 && dgvList.Rows[e.RowIndex].DataBoundItem is TargetApp app) e.ToolTipText = app.ExePath;
        };
        dgvList.MouseDown += (_, e) =>
        {
            var hit = dgvList.HitTest(e.X, e.Y);
            _dragItem = hit is { ColumnIndex: 0, RowIndex: >= 0 } ? dgvList.Rows[hit.RowIndex].DataBoundItem as TargetApp : null;
            _dragBox = new(e.Location, Size.Empty);
            _dragBox.Inflate(SystemInformation.DragSize);
        };
        dgvList.MouseMove += (_, e) =>
        {
            if (_dragItem == null || e.Button != MouseButtons.Left || _dragBox.Contains(e.Location)) return;
            dgvList.DoDragDrop(_dragItem, DragDropEffects.Move);
            _dragItem = null;
        };
        dgvList.DragOver += (_, e) => e.Effect = _dragItem == null ? DragDropEffects.None : DragDropEffects.Move;
        dgvList.DragDrop += (_, e) =>
        {
            var pt = dgvList.PointToClient(new(e.X, e.Y));
            int row = dgvList.HitTest(pt.X, pt.Y).RowIndex;
            var list = _core.Settings.Whitelist;
            if (row < 0 || _dragItem == null || !list.Contains(_dragItem) || row == list.IndexOf(_dragItem)) return;
            list.Remove(_dragItem);
            list.Insert(row, _dragItem);
        };
        btnSettings.Click += OpenSettings;
        settingsMenuItemMain.Click += OpenSettings;
        settingsMenuItemTray.Click += OpenSettings;
        btnHelp.Click += (_, _) => MessageBox.Show(this, Get("HelpContent"), Get("HelpTitle"));
        notifyIcon1.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) { Show(); WindowState = FormWindowState.Normal; Activate(); } };
        btnUnfreezeAll.CausesValidation = false;
        btnUnfreezeAll.Click += (_, _) => { if (_core.RestoreAll()) { Ready(); _status.Text = Get("MsgAllRestored"); } };
        exitMenuItem.Click += (_, _) => { _exitRequested = true; Close(); };
    }

    private async void CellClicked(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || dgvList.Rows[e.RowIndex].DataBoundItem is not TargetApp app || app.Busy) return;
        if (e.ColumnIndex == 4)
        {
            if (_core.Unfreeze(app)) _core.Settings.Whitelist.Remove(app);
        }
        else if (e.ColumnIndex == 1)
        {
            Ready();
            if (app.IsFrozen) _core.Unfreeze(app);
            else await _core.FreezeAsync(app);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312 && _hotkeyId != 0 && m.WParam == _hotkeyId && !_exitRequested) FreezeForeground();
        base.WndProc(ref m);
    }

    private async void FreezeForeground()
    {
        if (_core.Busy) { ShowError(Get("Busy")); return; }
        int pid = NativeHelper.ForegroundPid();
        if (pid == Environment.ProcessId || NativeHelper.Inspect(pid) is not { } target) return;
        if (_core.IsBlacklisted(target.Path)) { ShowError(Get("Protected")); return; }
        var list = _core.Settings.Whitelist;
        var app = list.FirstOrDefault(a => StringComparer.OrdinalIgnoreCase.Equals(a.ExePath, target.Path));
        if (app == null)
        {
            app = new() { ExePath = target.Path, AppName = Path.GetFileNameWithoutExtension(target.Path) };
            list.Add(app);
        }
        if (!app.IsFrozen && await _core.FreezeAsync(app, expected: target.Key) && !_released)
            notifyIcon1.ShowBalloonTip(1000, Get("MsgFrozen"), app.AppName, ToolTipIcon.Info);
    }

    private async void timerCheck_Tick(object? sender, EventArgs e)
    {
        try { await _core.TickAsync(); }
        catch (Exception ex) { Trace.TraceError(ex.ToString()); ShowError(ex.Message); }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.CloseReason == CloseReason.UserClosing && !_exitRequested)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        timerCheck.Stop();
        dgvList.EndEdit();
        if (!_core.RestoreAll())
        {
            e.Cancel = true;
            MessageBox.Show(Get("RestoreError"), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        try { _core.Flush(); }
        catch (Exception ex)
        {
            Trace.TraceError(ex.ToString());
            if (MessageBox.Show(Get("ExitSave"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) e.Cancel = true;
        }
        if (e.Cancel) { _exitRequested = false; timerCheck.Start(); }
    }

    private void ReleaseResources()
    {
        if (_released) return;
        _released = true;
        SystemEvents.UserPreferenceChanged -= UserPreferenceChanged;
        if (IsHandleCreated && _hotkeyId != 0) NativeHelper.UnregisterHotKey(Handle, _hotkeyId);
        notifyIcon1.Visible = false;
        _core.Dispose();
        _source.Dispose();
        _titleFont.Dispose();
        _headerFont.Dispose();
        _trayImage?.Dispose();
    }
}
