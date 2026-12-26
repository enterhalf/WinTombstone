namespace WinTombstone;

internal static class FormStyle
{
    // 动效策略与截图质量无关。新建/重建句柄及保存设置时均应用到自己的窗口。
    public static bool SystemMotion =>
        !SystemInformation.TerminalServerSession && NativeHelper.ClientAnimationsEnabled();

    public static bool AllowMotion(Preferences settings) => settings.MotionAllowed(SystemMotion);

    public static void BindMotion(OverlayForm window, AppSettings settings)
    {
        void Apply()
        {
            // 系统默认的弹出/关闭转场会与边缘亮起和淡出重叠。只由墓碑自己播放动效。
            NativeHelper.DisableWindowTransitions(window.Handle);
            window.MotionEnabled = AllowMotion(settings);
        }
        window.HandleCreated += (_, _) => Apply();
        if (window.IsHandleCreated) Apply();
    }

    public static void RefreshMotion(AppSettings settings)
    {
        bool enabled = AllowMotion(settings);
        if (!enabled) OverlayForm.FinishTransitions();
        foreach (Form form in Application.OpenForms)
            if (form.IsHandleCreated && form is OverlayForm overlay)
            {
                overlay.MotionEnabled = enabled;
                overlay.Invalidate();
            }
    }
}
