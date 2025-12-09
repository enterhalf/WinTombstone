using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace AppFreezer
{
    public static class NativeHelper
    {
        // 挂起和恢复进程
        [DllImport("ntdll.dll", PreserveSig = false)]
        public static extern void NtSuspendProcess(IntPtr processHandle);

        [DllImport("ntdll.dll", PreserveSig = false)]
        public static extern void NtResumeProcess(IntPtr processHandle);

        // 窗口操作
        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        public const int SW_HIDE = 0;
        public const int SW_SHOW = 5;
        public const int SW_RESTORE = 9;

        // 获取前台窗口
        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        // 判断窗口是否可见
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        // 枚举窗口相关
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        // 截图相关
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);

        public const uint PW_CLIENTONLY = 0x00000001;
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

        // 全局快捷键
        [DllImport("user32.dll")]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        // 窗口位置设置
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;

        // --- 获取窗口Z序相关 ---
        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
        public const uint GW_HWNDPREV = 3; // 获取Z序的上一个窗口
        public const uint GW_OWNER = 4;    // 获取窗口的所有者

        // --- 新增：窗口样式获取，用于判断是否为任务栏窗口 ---
        [DllImport("user32.dll", SetLastError = true)]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_APPWINDOW = 0x00040000;
        public const int WS_EX_TOOLWINDOW = 0x00000080;

        /// <summary>
        /// 判断窗口是否应该显示在任务栏（主窗口判断逻辑）
        /// </summary>
        public static bool IsTaskbarWindow(IntPtr hWnd)
        {
            // 1. 必须是可见的
            if (!IsWindowVisible(hWnd)) return false;

            int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);

            // 2. 如果包含 APPWINDOW 样式，即使有 Owner 也会显示在任务栏
            if ((exStyle & WS_EX_APPWINDOW) != 0) return true;

            // 3. 如果包含 TOOLWINDOW 样式，则不显示在任务栏
            if ((exStyle & WS_EX_TOOLWINDOW) != 0) return false;

            // 4. 如果没有 APPWINDOW 且有 Owner，通常不显示在任务栏（例如模态对话框）
            if (GetWindow(hWnd, GW_OWNER) != IntPtr.Zero) return false;

            return true;
        }

        /// <summary>
        /// 获取指定进程ID的所有可见窗口句柄
        /// </summary>
        public static List<IntPtr> GetVisibleWindowsForProcess(int processId)
        {
            List<IntPtr> handles = new List<IntPtr>();
            EnumWindows(delegate (IntPtr hWnd, IntPtr lParam)
            {
                GetWindowThreadProcessId(hWnd, out uint pid);
                if (pid == processId && IsWindowVisible(hWnd))
                {
                    GetWindowRect(hWnd, out RECT r);
                    if (r.Width > 0 && r.Height > 0)
                    {
                        handles.Add(hWnd);
                    }
                }
                return true;
            }, IntPtr.Zero);
            return handles;
        }
    }
}