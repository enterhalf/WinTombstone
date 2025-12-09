using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AppFreezer
{
    public partial class MainForm : Form
    {
        private CoreManager _core;
        private const int HOTKEY_ID = 9000;

        public MainForm()
        {
            InitializeComponent();
            _core = new CoreManager();
            InitGrid();

            // 注册全局快捷键 (Ctrl + ~)
            NativeHelper.RegisterHotKey(this.Handle, HOTKEY_ID, (uint)_core.Settings.HotkeyModifier, (uint)_core.Settings.HotkeyKey);

            timerCheck.Start();

            // 托盘右键退出
            this.FormClosing += MainForm_FormClosing;
            exitMenuItem.Click += (s, e) => {
                _core.RestoreAll();
                Application.Exit();
            };
        }

        private void InitGrid()
        {
            dgvList.AutoGenerateColumns = false;
            dgvList.AllowUserToAddRows = false;

            // 添加列
            dgvList.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "程序名", DataPropertyName = "AppName", ReadOnly = true });
            dgvList.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "冻结状态", DataPropertyName = "IsFrozen" }); // 点击触发解冻/冻结
            dgvList.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "自动冻结", DataPropertyName = "AutoFreeze" });
            dgvList.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "超时(秒)", DataPropertyName = "TimeoutSeconds" });

            DataGridViewButtonColumn btnDel = new DataGridViewButtonColumn();
            btnDel.HeaderText = "操作";
            btnDel.Text = "删除";
            btnDel.UseColumnTextForButtonValue = true;
            dgvList.Columns.Add(btnDel);

            dgvList.DataSource = new BindingSource { DataSource = _core.Settings.Whitelist };

            dgvList.CellContentClick += DgvList_CellContentClick;
            dgvList.CellValueChanged += DgvList_CellValueChanged;
        }

        // 处理复选框和按钮点击
        private void DgvList_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            var app = _core.Settings.Whitelist[e.RowIndex];

            // 删除按钮
            if (dgvList.Columns[e.ColumnIndex] is DataGridViewButtonColumn)
            {
                if (app.IsFrozen) _core.UnfreezeApp(app);
                _core.Settings.Whitelist.RemoveAt(e.RowIndex);
                RefreshGrid();
                _core.SaveSettings();
            }
            // 冻结状态切换 (需要提交更改后在 ValueChanged 处理，或者这里立即处理)
            else if (e.ColumnIndex == 1) // 假设第1列是冻结状态
            {
                dgvList.CommitEdit(DataGridViewDataErrorContexts.Commit);
                if (app.IsFrozen) _core.FreezeApp(app);
                else _core.UnfreezeApp(app);
            }
        }

        private void DgvList_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            _core.SaveSettings();
        }

        private void RefreshGrid()
        {
            var bs = dgvList.DataSource as BindingSource;
            bs.ResetBindings(false);
        }

        // 全局消息循环处理快捷键
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == HOTKEY_ID) // WM_HOTKEY
            {
                AddNewAppFromForeground();
            }
            base.WndProc(ref m);
        }

        private void AddNewAppFromForeground()
        {
            IntPtr hWnd = NativeHelper.GetForegroundWindow();
            NativeHelper.GetWindowThreadProcessId(hWnd, out uint pid);

            try
            {
                Process p = Process.GetProcessById((int)pid);
                string path = p.MainModule.FileName;

                // 黑名单检查 (自己和系统关键进程)
                if (path == Application.ExecutablePath || path.ToLower().Contains("windows")) return;

                if (!_core.Settings.Whitelist.Any(a => a.ExePath == path))
                {
                    var newApp = new TargetApp
                    {
                        AppName = p.MainWindowTitle,
                        ExePath = path,
                        ProcessId = (int)pid,
                        LastActiveTime = DateTime.Now
                    };
                    _core.Settings.Whitelist.Add(newApp);
                    RefreshGrid();
                    _core.SaveSettings();

                    // 气泡提示
                    notifyIcon1.ShowBalloonTip(1000, "添加成功", $"{newApp.AppName} 已加入白名单", ToolTipIcon.Info);
                }
            }
            catch { /* 权限不足或无法获取 */ }
        }

        // 定时器：监控前台窗口和超时
        private void timerCheck_Tick(object sender, EventArgs e)
        {
            IntPtr fgWin = NativeHelper.GetForegroundWindow();
            NativeHelper.GetWindowThreadProcessId(fgWin, out uint fgPid);

            foreach (var app in _core.Settings.Whitelist)
            {
                // 更新当前进程ID (因为程序可能重启过，这里简化处理，实际应该用路径匹配进程)
                // 生产环境需编写一个由路径查找PID的方法，这里假设PID已同步或App未重启

                if (app.ProcessId == fgPid)
                {
                    app.LastActiveTime = DateTime.Now;
                    if (app.IsFrozen) _core.UnfreezeApp(app); // 如果用户手动切回来了，解冻
                }
                else if (!app.IsFrozen && app.AutoFreeze)
                {
                    if ((DateTime.Now - app.LastActiveTime).TotalSeconds > app.TimeoutSeconds)
                    {
                        // 确保PID有效
                        try
                        {
                            Process.GetProcessById(app.ProcessId); // 检查存活
                            _core.FreezeApp(app);
                            RefreshGrid();
                        }
                        catch { /* 进程已退 */ }
                    }
                }
            }
        }

        // 窗口关闭只隐藏，右键托盘才退出
        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                this.Hide();
            }
        }
    }
}