using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess; // 必须引用此命名空间

namespace WinTombstone
{
    // 修改：继承自 ServiceBase
    public class SysService : ServiceBase
    {
        private const string PIPE_NAME = "WinTombstoneSysPipe";
        private bool _running = false;
        private Thread _serverThread;
        private CancellationTokenSource _cts;

        public SysService()
        {
            this.ServiceName = "WinTombstoneService";
            this.CanStop = true;
            this.CanPauseAndContinue = false;
        }

        // 修改：OnStart 是服务入口，必须快速返回，不能阻塞
        protected override void OnStart(string[] args)
        {
            try
            {
                // 提升权限
                EnableDebugPrivilege();

                _running = true;
                _cts = new CancellationTokenSource();

                // 在后台线程启动管道监听，主线程立即返回，告诉SCM服务已启动
                _serverThread = new Thread(PipeServerLoop);
                _serverThread.IsBackground = true;
                _serverThread.Start();
            }
            catch (Exception ex)
            {
                // 记录日志或处理启动失败
                EventLog.WriteEntry("WinTombstoneService", $"Start failed: {ex.Message}", EventLogEntryType.Error);
                throw;
            }
        }

        protected override void OnStop()
        {
            _running = false;
            _cts?.Cancel();

            // 此时管道可能正在阻塞等待连接，可以通过连接一次管道来打破阻塞，或者强行结束
            // 简单处理：ServiceBase 退出后进程会结束
        }

        private void PipeServerLoop()
        {
            while (_running)
            {
                try
                {
                    var pipeSecurity = new PipeSecurity();
                    pipeSecurity.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));

                    using (var pipeServer = NamedPipeServerStreamAcl.Create(
                        PIPE_NAME,
                        PipeDirection.InOut,
                        NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous,
                        0, 0, pipeSecurity))
                    {
                        // 使用 Task 以便支持取消或非阻塞检查
                        var connectTask = Task.Factory.FromAsync(pipeServer.BeginWaitForConnection, pipeServer.EndWaitForConnection, null);

                        // 等待连接或停止信号
                        connectTask.Wait(3000);

                        if (pipeServer.IsConnected)
                        {
                            try
                            {
                                int command = pipeServer.ReadByte(); // 0 = Suspend, 1 = Resume
                                int b1 = pipeServer.ReadByte();
                                int b2 = pipeServer.ReadByte();
                                int b3 = pipeServer.ReadByte();
                                int b4 = pipeServer.ReadByte();

                                int pid = b1 | (b2 << 8) | (b3 << 16) | (b4 << 24);

                                if (pid > 0)
                                {
                                    if (command == 0) DoSuspend(pid);
                                    else if (command == 1) DoResume(pid);
                                }
                            }
                            catch { }
                            // 完成一次请求后断开，准备下一次循环
                            pipeServer.Disconnect();
                        }
                    }
                }
                catch (Exception)
                {
                    // 防止崩溃
                    Thread.Sleep(1000);
                }
            }
        }

        private void DoSuspend(int pid)
        {
            try
            {
                // 修改：使用 PROCESS_ALL_ACCESS (0x1F0FFF) 配合 SeDebugPrivilege
                // 这样可以绕过常规的 ACL 检查，强制获取句柄
                IntPtr hProcess = NativeHelper.OpenProcess(NativeHelper.PROCESS_ALL_ACCESS, false, pid);
                if (hProcess != IntPtr.Zero)
                {
                    NativeHelper.NtSuspendProcess(hProcess);
                    NativeHelper.CloseHandle(hProcess);
                }
            }
            catch (Exception ex)
            {
                // 可以在此处记录日志调试
                // EventLog.WriteEntry("WinTombstoneService", $"Suspend error: {ex.Message}", EventLogEntryType.Warning);
            }
        }

        private void DoResume(int pid)
        {
            try
            {
                // 修改：同样使用最高权限打开句柄
                IntPtr hProcess = NativeHelper.OpenProcess(NativeHelper.PROCESS_ALL_ACCESS, false, pid);
                if (hProcess != IntPtr.Zero)
                {
                    NativeHelper.NtResumeProcess(hProcess);
                    NativeHelper.CloseHandle(hProcess);
                }
            }
            catch { }
        }

        // ================= NATIVE / PRIVILEGE METHODS =================

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool LookupPrivilegeValue(string lpSystemName, string lpName, out long lpLuid);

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

        /// <summary>
        /// 启用当前进程的 SeDebugPrivilege，允许访问系统级或其他用户的高权限进程
        /// </summary>
        private static void EnableDebugPrivilege()
        {
            IntPtr hToken = IntPtr.Zero;
            try
            {
                // 1. 打开当前进程的令牌
                if (!OpenProcessToken(Process.GetCurrentProcess().Handle, TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out hToken))
                {
                    return;
                }

                // 2. 查找 SeDebugPrivilege 的 LUID
                TOKEN_PRIVILEGES tp = new TOKEN_PRIVILEGES();
                tp.PrivilegeCount = 1;
                tp.Attributes = SE_PRIVILEGE_ENABLED;

                if (!LookupPrivilegeValue(null, "SeDebugPrivilege", out tp.Luid))
                {
                    return;
                }

                // 3. 调整令牌权限
                // 注意：如果 AdjustTokenPrivileges 返回 true，仍需检查 GetLastError 确保不是 ERROR_NOT_ALL_ASSIGNED
                // 但对于 SYSTEM 服务，通常都会成功
                if (!AdjustTokenPrivileges(hToken, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero))
                {
                    // 提权失败
                }
            }
            catch
            {
                // 忽略异常，尽力而为
            }
            finally
            {
                if (hToken != IntPtr.Zero)
                {
                    NativeHelper.CloseHandle(hToken);
                }
            }
        }
    }
}