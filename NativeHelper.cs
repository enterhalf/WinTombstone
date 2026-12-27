using System.ComponentModel;
using System.Drawing.Imaging;
using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Text;

namespace WinTombstone
{
    public static class NativeHelper
    {
        private const uint Query = 0x1000, Synchronize = 0x100000, SetQuota = 0x100, Terminate = 1;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(SafeProcessHandle process, int flags, StringBuilder path, ref int size);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessTimes(SafeProcessHandle process, out long created, out long exited, out long kernel, out long user);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

        internal static SafeProcessHandle OpenForJob(int pid) => OpenProcess(Query | Synchronize | SetQuota | Terminate, false, pid);

        internal static ProcessTarget? Inspect(SafeProcessHandle handle, int pid)
        {
            if (handle.IsInvalid || !GetProcessTimes(handle, out long created, out _, out _, out _)) return null;
            var path = new StringBuilder(1024);
            int size = path.Capacity;
            if (!QueryFullProcessImageName(handle, 0, path, ref size)) return null;
            return new(new(pid, created), path.ToString());
        }

        internal static ProcessTarget? Inspect(int pid)
        {
            using var handle = OpenProcess(Query, false, pid);
            return Inspect(handle, pid);
        }

        internal static int ForegroundPid()
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
            return (int)pid;
        }

        [DllImport("user32.dll")]
        internal static extern bool DestroyIcon(IntPtr icon);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
        private static extern int SetWindowLong(nint hwnd, int index, int value);

        [DllImport("user32.dll")]
        internal static extern bool GetLayeredWindowAttributes(nint hwnd, out uint key, out byte alpha, out uint flags);

        [DllImport("user32.dll")]
        private static extern bool SetLayeredWindowAttributes(nint hwnd, uint key, byte alpha, uint flags);

        private const uint LWA_ALPHA = 0x2;

        // 只改现有分层表面的整体 alpha，不切换窗口样式或启用透明色键。
        internal static bool SetOverlayAlpha(nint window, byte alpha) =>
            SetLayeredWindowAttributes(window, 0, alpha, LWA_ALPHA);

        internal static bool HasOverlayAlpha(nint window, byte expected) =>
            (GetWindowLong(window, GWL_EXSTYLE) & (WS_EX_LAYERED | OverlayFadeStyles)) == WS_EX_LAYERED &&
            GetLayeredWindowAttributes(window, out _, out byte alpha, out uint flags) && flags == LWA_ALPHA && alpha == expected;

        [DllImport("user32.dll")]
        internal static extern bool IsZoomed(nint hwnd);

        internal const int OverlayFadeStyles = 0x20 | 0x08000000; // WS_EX_TRANSPARENT | WS_EX_NOACTIVATE

        internal static bool BeginOverlayFade(nint window)
        {
            // 沿用当前分层表面和像素，只切换输入。原样式含 WS_EX_LAYERED，成功时返回值必非零。
            int style = GetWindowLong(window, GWL_EXSTYLE);
            return (style & WS_EX_LAYERED) != 0 && SetWindowLong(window, GWL_EXSTYLE, style | OverlayFadeStyles) != 0;
        }

        internal static bool IsTopmost(nint window) => (GetWindowLong(window, GWL_EXSTYLE) & 0x8) != 0;

        // 隐藏的 IME 等窗口不参与遮挡。窗口链可能在遍历中变化，查不到确定的相邻关系就放弃。
        internal static bool IsDirectlyAbove(nint upper, nint lower)
        {
            if (IsTopmost(upper) != IsTopmost(lower)) return false;
            for (int i = 0; i < 64; i++)
            {
                lower = GetWindow(lower, GW_HWNDPREV);
                if (lower == 0) return false;
                if (IsWindowVisible(lower)) return lower == upper;
            }
            return false;
        }

        // 仅在墓碑的首帧已画好后调用。返回成功只代表请求已发出，入场前仍要确认实际层序。
        internal static bool PlaceAbove(nint overlay, nint original)
        {
            const uint flags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER;
            nint previous = GetWindow(original, GW_HWNDPREV);
            if (previous != overlay)
            {
                // 只有原窗本身置顶时才进入置顶组。普通窗紧挨置顶组时仍用 HWND_TOP。
                if (IsTopmost(original))
                {
                    if (previous == 0) previous = -1; // HWND_TOPMOST
                }
                else if (previous != 0 && IsTopmost(previous)) previous = 0;
                if (!SetWindowPos(overlay, previous, 0, 0, 0, 0, flags)) return false;
            }
            // 跨线程 HWND_TOP + NOACTIVATE 可能成功却仍在原窗下。只交换同组相邻的两个可见窗，
            // 不越过别的应用，不激活，也不等待目标线程处理请求。
            return IsDirectlyAbove(overlay, original) || (IsDirectlyAbove(original, overlay) &&
                SetWindowPos(original, overlay, 0, 0, 0, 0, flags | SWP_ASYNCWINDOWPOS));
        }

        // ================== 墓碑绘制 ==================
        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfoHeader(int width, int height)
        {
            public uint Size = 40;
            public int Width = width, Height = -height; // 自上而下的 32 位 BI_RGB
            public ushort Planes = 1, Bits = 32;
            public uint Compression, ImageSize;
            public int XPelsPerMeter, YPelsPerMeter;
            public uint ColorsUsed, ColorsImportant;
        }

        [DllImport("gdi32.dll")]
        private static extern int SetStretchBltMode(nint dc, int mode);
        [DllImport("gdi32.dll")]
        private static extern bool SetBrushOrgEx(nint dc, int x, int y, out Point previous);
        [DllImport("gdi32.dll")]
        private static extern int StretchDIBits(nint dc, int x, int y, int w, int h, int sx, int sy, int sw, int sh,
            nint data, in BitmapInfoHeader info, uint usage, uint operation);
        // 直接从截图向窗口 DC 绘制。缩放受 WM_PAINT 裁剪区限制，不回读整窗。
        internal static bool PaintPreview(Graphics g, Bitmap image, Rectangle bounds)
        {
            int w = image.Width, h = image.Height;
            var pixels = image.LockBits(new(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                if (pixels.Stride != w * 4) return false;
                var dc = g.GetHdc();
                try
                {
                    const int colorOnColor = 3, halftone = 4;
                    const uint srcCopy = 0x00CC0020;
                    // 等大截图直接复制像素，避免窄边重绘时仍对整窗做半色调处理。
                    bool scaled = bounds.Width != w || bounds.Height != h;
                    int mode = SetStretchBltMode(dc, scaled ? halftone : colorOnColor);
                    if (mode == 0) return false;
                    Point origin = default;
                    bool restoreOrigin = scaled && SetBrushOrgEx(dc, 0, 0, out origin);
                    try
                    {
                        return StretchDIBits(dc, bounds.X, bounds.Y, bounds.Width, bounds.Height, 0, 0, w, h,
                            pixels.Scan0, new(w, h), 0, srcCopy) > 0;
                    }
                    finally
                    {
                        SetStretchBltMode(dc, mode);
                        if (restoreOrigin) SetBrushOrgEx(dc, origin.X, origin.Y, out _);
                    }
                }
                finally { g.ReleaseHdc(dc); }
            }
            finally { image.UnlockBits(pixels); }
        }

        // ================== 窗口操作 ==================
        private const uint SPI_GETCLIENTAREAANIMATION = 0x1042;
        private const uint DWMWA_TRANSITIONS_FORCEDISABLED = 3;

        [DllImport("user32.dll")]
        private static extern bool SystemParametersInfoW(uint action, uint param, out int value, uint flags);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(nint hwnd, uint attribute, in int value, uint size);

        internal static bool ClientAnimationsEnabled() =>
            SystemParametersInfoW(SPI_GETCLIENTAREAANIMATION, 0, out int enabled, 0) && enabled != 0;

        internal static void DisableWindowTransitions(nint hwnd)
        {
            // 仅设置自己的窗口，不修改目标窗口或系统选项。DWM 不支持时不影响冻结和恢复。
            int disabled = 1;
            _ = DwmSetWindowAttribute(hwnd, DWMWA_TRANSITIONS_FORCEDISABLED, in disabled, sizeof(int));
        }

        [DllImport("user32.dll")]
        public static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);

        public const int SW_HIDE = 0;
        public const int SW_SHOW = 5;
        public const int SW_SHOWMINNOACTIVE = 7;
        public const int SW_SHOWNA = 8;
        public const int SW_RESTORE = 9;

        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPLACEMENT
        {
            public int length;
            public int flags;
            public int showCmd;
            public Point ptMinPosition;
            public Point ptMaxPosition;
            public RECT rcNormalPosition;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Point
        {
            public int X;
            public int Y;
        }

        // ================== 进程树查找 ==================
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseHandle(IntPtr hObject);

        private const uint TH32CS_SNAPPROCESS = 0x00000002;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct PROCESSENTRY32
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szExeFile;
        }

        internal static ProcessCatalog Snapshot()
        {
            List<ProcessRow> rows = [];
            var handle = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
            if (handle == -1) throw new Win32Exception();
            try
            {
                var pe = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32>() };
                if (!Process32FirstW(handle, ref pe)) throw new Win32Exception();
                do
                {
                    rows.Add(new((int)pe.th32ProcessID, (int)pe.th32ParentProcessID, pe.szExeFile));
                } while (Process32NextW(handle, ref pe));
                if (Marshal.GetLastWin32Error() != 18) throw new Win32Exception(); // ERROR_NO_MORE_FILES
            }
            finally { CloseHandle(handle); }
            return new ProcessCatalog(rows, Inspect);
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern SafeFileHandle CreateJobObjectW(IntPtr attributes, IntPtr name);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(SafeFileHandle job, int kind, ref JobLimits info, uint size);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(SafeFileHandle job, int kind, ref FreezeInfo info, uint size);

        // x64 JOBOBJECT_EXTENDED_LIMIT_INFORMATION；避免后续新建的子进程隐式继承冻结 Job。
        [StructLayout(LayoutKind.Sequential)]
        private struct JobLimits
        {
            public long ProcessTime, JobTime;
            public uint Flags;
            public nuint MinWorkingSet, MaxWorkingSet;
            public uint ActiveLimit;
            public nuint Affinity;
            public uint Priority, Scheduling;
            public ulong ReadCount, WriteCount, OtherCount, ReadBytes, WriteBytes, OtherBytes;
            public nuint ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
        }

        [StructLayout(LayoutKind.Sequential, Size = 16)]
        private struct FreezeInfo { public uint Flags; public byte Freeze; }

        internal static SafeFileHandle AssignJob(SafeProcessHandle process)
        {
            var job = CreateJobObjectW(0, 0);
            try
            {
                if (job.IsInvalid) throw new Win32Exception();
                var limits = new JobLimits { Flags = 0x1000 }; // JOB_OBJECT_LIMIT_SILENT_BREAKAWAY_OK
                if (!SetInformationJobObject(job, 9, ref limits, (uint)Marshal.SizeOf<JobLimits>())) throw new Win32Exception();
                if (!AssignProcessToJobObject(job, process)) throw new Win32Exception();
                return job;
            }
            catch { job.Dispose(); throw; }
        }

        internal static void SetFrozen(SafeFileHandle job, bool frozen)
        {
            var info = new FreezeInfo { Flags = 1, Freeze = frozen ? (byte)1 : (byte)0 };
            if (!SetInformationJobObject(job, 18, ref info, (uint)Marshal.SizeOf<FreezeInfo>())) throw new Win32Exception();
        }

        // ================== 鼠标捕获释放 ==================
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ClipCursor(IntPtr lpRect);

        [DllImport("user32.dll")]
        private static extern bool GetClipCursor(out RECT rect);

        [DllImport("user32.dll")]
        private static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);

        [StructLayout(LayoutKind.Sequential)]
        private struct GUITHREADINFO
        {
            public int cbSize, flags;
            public nint hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
            public RECT rcCaret;
        }

        [DllImport("user32.dll")]
        public static extern bool GetCursorInfo(ref CURSORINFO pci);

        [StructLayout(LayoutKind.Sequential)]
        public struct CURSORINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hCursor;
            public Point ptScreenPos;
        }

        private static bool HiddenOrCaptured(nint original, Rectangle bounds)
        {
            var cursor = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
            // 触屏/笔导致的 CURSOR_SUPPRESSED 不等于应用隐藏。捕获也只查前台线程，不释放宿主的捕获。
            if (GetCursorInfo(ref cursor) && cursor.flags == 0 && bounds.Contains(cursor.ptScreenPos.X, cursor.ptScreenPos.Y)) return true;
            var info = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
            return GetGUIThreadInfo(0, ref info) && info.hwndActive == original && info.hwndCapture != 0;
        }

        internal static bool ReleaseMouse(FreezeMouse mouse, nint original, nint overlay, Rectangle bounds, bool final)
        {
            nint foreground = GetForegroundWindow();
            if (foreground != original && foreground != overlay) return false;
            // ClipCursor 是桌面全局状态，没有所有者查询。仅认落在目标窗口内、确实限制虚拟桌面的剪裁。
            bool clipped = GetClipCursor(out RECT r) && IsTargetClip(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom),
                bounds, SystemInformation.VirtualScreen);
            bool held = !final && foreground == original && !clipped && HiddenOrCaptured(original, bounds);
            var (unclip, activate) = mouse.Check(foreground, clipped, held, final);
            if (unclip)
            {
                if (GetForegroundWindow() != foreground) return false;
                ClipCursor(IntPtr.Zero);
            }
            // 只尝试一次交接，让游戏处理失焦；不更改显示计数、指针形状或位置。
            if (activate)
            {
                if (GetForegroundWindow() != original) return false;
                SetForegroundWindow(overlay);
            }
            return true;
        }

        internal static bool IsTargetClip(Rectangle clip, Rectangle bounds, Rectangle desktop) =>
            clip.Width >= 0 && clip.Height >= 0 && bounds.Contains(clip) && !clip.Contains(desktop);

        // ================== 原有辅助方法 ==================

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int nIndex);

        public const int SM_CXICON = 11;
        public const int SM_CYICON = 12;

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        internal static extern bool GetUpdateRect(nint hwnd, out RECT rect, bool erase);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);

        public const uint PW_RENDERFULLCONTENT = 0x00000002;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
            public int Width => Right - Left;
            public int Height => Bottom - Top;
        }

        [DllImport("user32.dll")]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        public const uint SWP_ASYNCWINDOWPOS = 0x4000;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;
        internal const uint SWP_NOOWNERZORDER = 0x0200;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
        public const uint GW_HWNDPREV = 3;
        public const uint GW_OWNER = 4;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        public const int GWL_EXSTYLE = -20;
        internal const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_APPWINDOW = 0x00040000;
        public const int WS_EX_TOOLWINDOW = 0x00000080;

        public static bool IsTaskbarWindow(IntPtr hWnd)
        {
            if (!IsWindowVisible(hWnd)) return false;
            int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
            if ((exStyle & WS_EX_APPWINDOW) != 0) return true;
            if ((exStyle & WS_EX_TOOLWINDOW) != 0) return false;
            if (GetWindow(hWnd, GW_OWNER) != IntPtr.Zero) return false;
            return true;
        }

        internal static List<(int Pid, nint Window)> TaskbarWindows(HashSet<int> pids)
        {
            var result = new List<(int, nint)>();
            if (!EnumWindows((window, _) =>
            {
                GetWindowThreadProcessId(window, out uint pid);
                if (pids.Contains((int)pid) && IsTaskbarWindow(window)) result.Add(((int)pid, window));
                return true;
            }, 0)) throw new Win32Exception();
            return result;
        }

        // ================== SeDebugPrivilege 提权 ==================
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool LookupPrivilegeValue(string? lpSystemName, string lpName, out long lpLuid);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool AdjustTokenPrivileges(IntPtr TokenHandle, bool DisableAllPrivileges, ref TOKEN_PRIVILEGES NewState, uint BufferLength, IntPtr PreviousState, IntPtr ReturnLength);

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct TOKEN_PRIVILEGES
        {
            public int PrivilegeCount;
            public long Luid;
            public int Attributes;
        }

        private const int SE_PRIVILEGE_ENABLED = 0x00000002;
        private const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
        private const uint TOKEN_QUERY = 0x0008;

        public static bool EnableDebugPrivilege()
        {
            IntPtr hToken = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(new IntPtr(-1), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out hToken))
                    return false;

                TOKEN_PRIVILEGES tp = new TOKEN_PRIVILEGES();
                tp.PrivilegeCount = 1;
                tp.Attributes = SE_PRIVILEGE_ENABLED;

                if (!LookupPrivilegeValue(null, "SeDebugPrivilege", out tp.Luid))
                    return false;

                if (!AdjustTokenPrivileges(hToken, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero))
                    return false;

                return Marshal.GetLastWin32Error() == 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (hToken != IntPtr.Zero) CloseHandle(hToken);
            }
        }
    }
}
