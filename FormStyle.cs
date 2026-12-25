namespace WinTombstone;

internal static class FormStyle
{
    public static readonly Color Ink = Color.FromArgb(26, 44, 66);
    public static readonly Color Muted = Color.FromArgb(86, 104, 127);
    public static readonly Color Accent = Color.FromArgb(23, 91, 194);
    public static readonly Color Surface = Color.FromArgb(242, 246, 251);
    public static readonly Color Line = Color.FromArgb(224, 232, 242);

    // 动效策略与截图质量无关。新建/重建句柄及保存设置时均应用到自己的窗口。
    public static bool AllowMotion(AppSettings settings) => settings.EnableAnimations &&
        !SystemInformation.TerminalServerSession && NativeHelper.ClientAnimationsEnabled();

    public static void BindMotion(Form window, AppSettings settings)
    {
        void Apply() => NativeHelper.SetWindowAnimations(window.Handle, AllowMotion(settings));
        window.HandleCreated += (_, _) => Apply();
        if (window.IsHandleCreated) Apply();
    }

    public static void RefreshMotion(AppSettings settings)
    {
        bool enabled = AllowMotion(settings);
        foreach (Form form in Application.OpenForms)
            if (form.IsHandleCreated && form is MainForm or SettingsForm or OverlayForm)
                NativeHelper.SetWindowAnimations(form.Handle, enabled);
    }

    public static void Button(Button button, bool primary)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = primary ? 0 : 1;
        button.FlatAppearance.BorderColor = Line;
        button.BackColor = primary ? Accent : Color.White;
        button.ForeColor = primary ? Color.White : Ink;
        button.Cursor = Cursors.Hand;
    }
}
