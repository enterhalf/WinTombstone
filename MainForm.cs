using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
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

            // 监听核心状态变更事件，实现界面自动刷新（修复勾选框不同步问题）
            _core.AppStateChanged += (app) =>
            {
                if (this.InvokeRequired)
                {
                    this.Invoke(new Action(RefreshGrid));
                }
                else
                {
                    RefreshGrid();
                }
            };

            // 注册全局快捷键 (Ctrl + ~)
            bool hkSuccess = NativeHelper.RegisterHotKey(this.Handle, HOTKEY_ID, (uint)_core.Settings.HotkeyModifier, (uint)_core.Settings.HotkeyKey);
            Console.WriteLine($"[Main] 注册快捷键结果: {hkSuccess}");

            timerCheck.Start();

            // 拦截右键退出
            this.FormClosing += MainForm_FormClosing;
            exitMenuItem.Click += (s, e) => {
                Console.WriteLine("[Main] 用户点击托盘退出");
                _core.RestoreAll();
                Application.Exit();
            };
        }

        private void InitGrid()
        {
            dgvList.AutoGenerateColumns = false;
            dgvList.AllowUserToAddRows = false;

            // 列定义
            dgvList.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "程序名称", DataPropertyName = "AppName", ReadOnly = true });
            dgvList.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "冻结状态", DataPropertyName = "IsFrozen" });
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

        private void DgvList_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            var app = _core.Settings.Whitelist[e.RowIndex];

            // 删除按钮
            if (dgvList.Columns[e.ColumnIndex] is DataGridViewButtonColumn)
            {
                Console.WriteLine($"[UI] 用户删除: {app.AppName}");
                if (app.IsFrozen) _core.UnfreezeApp(app);
                _core.Settings.Whitelist.RemoveAt(e.RowIndex);
                RefreshGrid();
                _core.SaveSettings();
            }
            // 冻结状态切换 (复选框)
            else if (e.ColumnIndex == 1) // Column 1 是 IsFrozen
            {
                // 提交编辑，将状态同步到 app 对象
                dgvList.CommitEdit(DataGridViewDataErrorContexts.Commit);

                Console.WriteLine($"[UI] 点击状态切换: {app.AppName} -> {(app.IsFrozen ? "冻结" : "解冻")}");

                if (app.IsFrozen)
                {
                    _core.FreezeApp(app);
                }
                else
                {
                    _core.UnfreezeApp(app);
                }

                // 表格刷新交由 AppStateChanged 事件处理，这里不需要强制 Refresh
            }
        }

        private void DgvList_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            _core.SaveSettings();
        }

        private void RefreshGrid()
        {
            var bs = dgvList.DataSource as BindingSource;
            bs?.ResetBindings(false);
        }

        // 全局消息循环监听快捷键
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == HOTKEY_ID) // WM_HOTKEY
            {
                Console.WriteLine("[Main] 快捷键触发");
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

                // 排除自己和系统组件
                if (path == Application.ExecutablePath || path.ToLower().Contains("windows\\system32"))
                {
                    Console.WriteLine($"[Main] 忽略系统或自身进程: {path}");
                    return;
                }

                if (!_core.Settings.Whitelist.Any(a => a.ExePath == path))
                {
                    string processName = Path.GetFileName(path);

                    var newApp = new TargetApp
                    {
                        AppName = processName,
                        ExePath = path,
                        ProcessId = (int)pid,
                        LastActiveTime = DateTime.Now,
                        IsFrozen = false,
                        TimeoutSeconds = 30
                    };
                    _core.Settings.Whitelist.Add(newApp);
                    RefreshGrid();
                    _core.SaveSettings();

                    Console.WriteLine($"[Main] 添加新程序: {processName}");
                    notifyIcon1.ShowBalloonTip(1000, "添加成功", $"{newApp.AppName} 已加入白名单", ToolTipIcon.Info);
                }
                else
                {
                    Console.WriteLine("[Main] 程序已存在于列表中");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Main] 添加程序失败: {ex.Message}");
            }
        }

        // 定时检查：检测前台窗口和超时
        private void timerCheck_Tick(object sender, EventArgs e)
        {
            IntPtr fgWin = NativeHelper.GetForegroundWindow();
            NativeHelper.GetWindowThreadProcessId(fgWin, out uint fgPid);

            foreach (var app in _core.Settings.Whitelist.ToList())
            {
                // 如果该APP是前台
                if (app.ProcessId == fgPid)
                {
                    app.LastActiveTime = DateTime.Now;
                    if (app.IsFrozen)
                    {
                        Console.WriteLine($"[Auto] 检测到冻结程序 {app.AppName} 变为前台，自动解冻。");
                        _core.UnfreezeApp(app);
                        // RefreshGrid 由事件触发
                    }
                }
                // 如果APP不是前台，且开启了自动冻结
                else if (!app.IsFrozen && app.AutoFreeze)
                {
                    if ((DateTime.Now - app.LastActiveTime).TotalSeconds > app.TimeoutSeconds)
                    {
                        Console.WriteLine($"[Auto] {app.AppName} 后台超时，自动冻结。");
                        _core.FreezeApp(app);
                        // RefreshGrid 由事件触发
                    }
                }
            }
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                this.Hide();
                Console.WriteLine("[Main] 窗口隐藏到托盘");
            }
        }
    }
}