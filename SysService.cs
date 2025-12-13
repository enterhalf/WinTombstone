using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;

namespace WinTombstone
{
    public class SysService : ServiceBase
    {
        private const string WORKER_ARG = "--sys-worker";
        private Process _workerProcess;

        public SysService()
        {
            this.ServiceName = "WinTombstoneService";
            this.CanStop = true;
            this.CanPauseAndContinue = false;
        }

        // ================= SERVICE 控制部分 =================

        protected override void OnStart(string[] args)
        {
            try
            {
                // 获取当前 EXE 的绝对路径
                string exePath = Process.GetCurrentProcess().MainModule.FileName;

                // 启动子进程，继承 SYSTEM 权限
                _workerProcess = new Process();
                _workerProcess.StartInfo.FileName = exePath;
                _workerProcess.StartInfo.Arguments = WORKER_ARG;
                _workerProcess.StartInfo.UseShellExecute = false;
                _workerProcess.StartInfo.CreateNoWindow = true; // 必须无窗口
                _workerProcess.StartInfo.WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory;

                // 启动
                _workerProcess.Start();

                Log("Service started, worker spawned with PID: " + _workerProcess.Id);
            }
            catch (Exception ex)
            {
                Log($"Service Start Error: {ex.Message}");
                throw;
            }
        }

        protected override void OnStop()
        {
            try
            {
                if (_workerProcess != null && !_workerProcess.HasExited)
                {
                    _workerProcess.Kill(); // 服务停止时强制结束 Worker
                }
            }
            catch { }
        }

        // ================= WORKER 逻辑部分 (运行在子进程中) =================

        private const string PIPE_NAME = "WinTombstoneSysPipe";
        private static bool _keepRunning = true;

        public static void RunWorkerLogic()
        {
            try
            {
                Log("[Worker] SYSTEM Worker Process Started.");

                // 1. 提权 (SeDebugPrivilege)
                if (EnableDebugPrivilege())
                {
                    Log("[Worker] SeDebugPrivilege enabled successfully.");
                }
                else
                {
                    Log("[Worker] Failed to enable SeDebugPrivilege.");
                }

                // 2. 启动管道监听
                StartPipeServer();
            }
            catch (Exception ex)
            {
                Log($"[Worker] Fatal Crash: {ex.Message}");
            }
        }

        private static void StartPipeServer()
        {
            while (_keepRunning)
            {
                try
                {
                    var pipeSecurity = new PipeSecurity();
                    // 允许所有用户 (WorldSid) 读写此管道，解决权限隔离问题
                    pipeSecurity.AddAccessRule(new PipeAccessRule(
                        new SecurityIdentifier(WellKnownSidType.WorldSid, null),
                        PipeAccessRights.ReadWrite,
                        AccessControlType.Allow));

                    using (var pipeServer = NamedPipeServerStreamAcl.Create(
                        PIPE_NAME,
                        PipeDirection.InOut,
                        NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous,
                        0, 0, pipeSecurity))
                    {
                        // 阻塞等待连接
                        pipeServer.WaitForConnection();

                        // 读取指令
                        int command = pipeServer.ReadByte(); // 0=Suspend, 1=Resume
                        byte[] buffer = new byte[4];
                        if (pipeServer.Read(buffer, 0, 4) == 4)
                        {
                            int pid = BitConverter.ToInt32(buffer, 0);
                            Log($"[Worker] Received Command: {(command == 0 ? "Freeze" : "Unfreeze")} PID: {pid}");

                            if (command == 0) DoSuspend(pid);
                            else if (command == 1) DoResume(pid);
                        }

                        // 断开
                        pipeServer.Disconnect();
                    }
                }
                catch (Exception ex)
                {
                    Log($"[Worker] Pipe Loop Error: {ex.Message}");
                    Thread.Sleep(1000); // 防止死循环占满CPU
                }
            }
        }

        private static void DoSuspend(int pid)
        {
            IntPtr hProcess = IntPtr.Zero;
            try
            {
                // 使用 PROCESS_ALL_ACCESS 配合 SYSTEM 权限强行打开
                hProcess = NativeHelper.OpenProcess(NativeHelper.PROCESS_ALL_ACCESS, false, pid);
                if (hProcess != IntPtr.Zero)
                {
                    NativeHelper.NtSuspendProcess(hProcess);
                    Log($"[Worker] Suspend Success: {pid}");
                }
                else
                {
                    Log($"[Worker] OpenProcess Failed for PID {pid}. LastError: {Marshal.GetLastWin32Error()}");
                }
            }
            catch (Exception ex)
            {
                Log($"[Worker] Suspend Exception: {ex.Message}");
            }
            finally
            {
                if (hProcess != IntPtr.Zero) NativeHelper.CloseHandle(hProcess);
            }
        }

        private static void DoResume(int pid)
        {
            IntPtr hProcess = IntPtr.Zero;
            try
            {
                hProcess = NativeHelper.OpenProcess(NativeHelper.PROCESS_ALL_ACCESS, false, pid);
                if (hProcess != IntPtr.Zero)
                {
                    NativeHelper.NtResumeProcess(hProcess);
                    Log($"[Worker] Resume Success: {pid}");
                }
            }
            catch { }
            finally
            {
                if (hProcess != IntPtr.Zero) NativeHelper.CloseHandle(hProcess);
            }
        }

        // ================= 辅助: 提权代码 =================

        private static bool EnableDebugPrivilege()
        {
            IntPtr hToken = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(Process.GetCurrentProcess().Handle, TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out hToken))
                    return false;

                TOKEN_PRIVILEGES tp = new TOKEN_PRIVILEGES();
                tp.PrivilegeCount = 1;
                tp.Attributes = SE_PRIVILEGE_ENABLED;

                if (!LookupPrivilegeValue(null, "SeDebugPrivilege", out tp.Luid))
                    return false;

                if (!AdjustTokenPrivileges(hToken, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero))
                    return false;

                return Marshal.GetLastWin32Error() == 0; // ERROR_SUCCESS
            }
            catch
            {
                return false;
            }
            finally
            {
                if (hToken != IntPtr.Zero) NativeHelper.CloseHandle(hToken);
            }
        }

        // 简单的文件日志，用于调试确认
        private static void Log(string msg)
        {
            try
            {
                string logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "WinTombstone_Worker.log");
                File.AppendAllText(logPath, $"[{DateTime.Now}] {msg}{Environment.NewLine}");
            }
            catch { }
        }

        // ================= Native Declarations =================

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
    }
}