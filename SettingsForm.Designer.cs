#nullable enable
namespace WinTombstone;

partial class SettingsForm
{
    private readonly TabControl tabControl1 = new() { Dock = DockStyle.Fill };
    private readonly TabPage tabGeneral = new();
    private readonly TabPage tabBlacklist = new();
    private readonly TabPage tabLinked = new();
    private readonly TabPage tabAppearance = new();
    private readonly Label _previewLabel = FieldLabel();
    private readonly RadioButton _clear = new() { AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
    private readonly RadioButton _blurred = new() { AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
    private readonly CheckBox _animations = new() { AutoSize = true, Margin = new Padding(0, 20, 0, 0) };
    private readonly Label _clearHint = Hint(), _blurredHint = Hint(), _motionHint = Hint();
    private readonly Label lblLanguage = FieldLabel(), lblHotkey = FieldLabel(), lblInputTip = FieldLabel();
    private readonly Label lblMainAppInput = FieldLabel(), lblLinkedAppsInput = FieldLabel();
    private readonly ComboBox cmbLanguage = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly CheckBox _children = new() { AutoSize = true, Margin = new Padding(0, 14, 0, 0) };
    private readonly TextBox txtHotkey = Input(), txtBlacklistInput = Input(), txtMainApp = Input(), txtLinkedApps = Input();
    private readonly ListBox lstBlacklist = List(), lstLinkedApps = List();
    private readonly Button btnSave = ActionButton(), btnCancel = ActionButton();
    private readonly Button btnAddBlacklist = ActionButton(), btnRemoveBlacklist = ActionButton();
    private readonly Button btnAddLinked = ActionButton(), btnRemoveLinked = ActionButton();

    private static Label FieldLabel() => new() { AutoSize = true, ForeColor = FormStyle.Muted, Margin = new Padding(0, 10, 0, 5) };
    private static Label Hint() => new() { AutoSize = true, ForeColor = FormStyle.Muted, Margin = new Padding(20, 3, 0, 6) };
    private static TextBox Input() => new() { Dock = DockStyle.Fill, Margin = new Padding(0, 3, 0, 8) };
    private static ListBox List() => new() { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 5, 0, 0) };
    private static Button ActionButton() => new() { MinimumSize = new Size(92, 30), Size = new Size(92, 30), Margin = new Padding(9, 0, 0, 6) };

    private static TableLayoutPanel Page(TabPage tab)
    {
        tab.BackColor = Color.White;
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18, 8, 18, 18), ColumnCount = 2, RowCount = 5 };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (int i = 0; i < 4; i++) table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        tab.Controls.Add(table);
        return table;
    }

    private static void AddField(TableLayoutPanel table, int row, Label label, Control input, Button? action = null)
    {
        table.Controls.Add(label, 0, row);
        table.SetColumnSpan(label, 2);
        table.Controls.Add(input, 0, row + 1);
        if (action != null) table.Controls.Add(action, 1, row + 1);
        else table.SetColumnSpan(input, 2);
    }

    private void InitializeComponent()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(480, 410);
        BackColor = FormStyle.Surface;
        ForeColor = FormStyle.Ink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(14, 14, 14, 0);
        tabControl1.TabPages.AddRange([tabGeneral, tabBlacklist, tabLinked, tabAppearance]);
        var general = Page(tabGeneral);
        AddField(general, 0, lblLanguage, cmbLanguage);
        AddField(general, 2, lblHotkey, txtHotkey);
        general.Controls.Add(_children, 0, 4);
        txtHotkey.ReadOnly = true;
        txtHotkey.KeyDown += txtHotkey_KeyDown;

        var appearance = new TableLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true,
            Padding = new Padding(18, 8, 18, 18), BackColor = Color.White, ColumnCount = 1 };
        appearance.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        appearance.Controls.AddRange([_previewLabel, _clear, _clearHint, _blurred, _blurredHint, _animations, _motionHint]);
        tabAppearance.Controls.Add(appearance);

        var blacklist = Page(tabBlacklist);
        AddField(blacklist, 0, lblInputTip, txtBlacklistInput, btnAddBlacklist);
        blacklist.Controls.Add(lstBlacklist, 0, 4);
        blacklist.Controls.Add(btnRemoveBlacklist, 1, 4);
        btnAddBlacklist.Click += btnAddBlacklist_Click;
        btnRemoveBlacklist.Click += btnRemoveBlacklist_Click;

        var linked = Page(tabLinked);
        AddField(linked, 0, lblMainAppInput, txtMainApp);
        AddField(linked, 2, lblLinkedAppsInput, txtLinkedApps, btnAddLinked);
        linked.Controls.Add(lstLinkedApps, 0, 4);
        linked.Controls.Add(btnRemoveLinked, 1, 4);
        btnAddLinked.Click += btnAddLinked_Click;
        btnRemoveLinked.Click += btnRemoveLinked_Click;

        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft,
            Height = 60, Padding = new Padding(0, 14, 0, 0), WrapContents = false };
        footer.Controls.AddRange([btnSave, btnCancel]);
        btnCancel.DialogResult = DialogResult.Cancel;
        CancelButton = btnCancel;
        btnSave.Click += btnSave_Click;
        FormStyle.Button(btnSave, true);
        foreach (var button in new[] { btnCancel, btnAddBlacklist, btnRemoveBlacklist, btnAddLinked, btnRemoveLinked })
            FormStyle.Button(button, false);
        Controls.Add(tabControl1);
        Controls.Add(footer);
        ResumeLayout(true);
    }
}
