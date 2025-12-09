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

            _core.AppStateChanged += (app) =>
            {
                if (this.InvokeRequired) this.Invoke(new Action(RefreshGrid));
                else RefreshGrid();
            };

            NativeHelper.RegisterHotKey(this.Handle, HOTKEY_ID, (uint)_core.Settings.HotkeyModifier, (uint)_core.Settings.HotkeyKey);

            timerCheck.Start();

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

            if (dgvList.Columns[e.ColumnIndex] is DataGridViewButtonColumn)
            {
                if (app.IsFrozen) _core.UnfreezeApp(app);
                _core.Settings.Whitelist.RemoveAt(e.RowIndex);
                RefreshGrid();
                _core.SaveSettings();
            }
            else if (e.ColumnIndex == 1)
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
            bs?.ResetBindings(false);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == HOTKEY_ID)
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
                // 确保获取主模块路径（可能需要管理员权限）
                string path = p.MainModule.FileName;

                if (path == Application.ExecutablePath || path.ToLower().Contains("windows\\system32")) return;

                // 检查是否已存在
                if (!_core.Settings.Whitelist.Any(a => a.ExePath.Equals(path, StringComparison.OrdinalIgnoreCase)))
                {
                    string processName = Path.GetFileName(path); // 也可以用 p.ProcessName
                    var newApp = new TargetApp
                    {
                        AppName = processName, // 显示名称
                        ExePath = path,        // 唯一ID
                        LastActiveTime = DateTime.Now,
                        IsFrozen = false,
                        TimeoutSeconds = 30
                    };
                    _core.Settings.Whitelist.Add(newApp);
                    RefreshGrid();
                    _core.SaveSettings();
                    notifyIcon1.ShowBalloonTip(1000, "添加成功", $"{newApp.AppName} 已加入", ToolTipIcon.Info);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Main] 添加失败: {ex.Message}");
            }
        }

        private void timerCheck_Tick(object sender, EventArgs e)
        {
            // 获取当前前台窗口
            IntPtr fgWin = NativeHelper.GetForegroundWindow();
            if (fgWin == IntPtr.Zero) return;

            NativeHelper.GetWindowThreadProcessId(fgWin, out uint fgPid);
            string fgPath = string.Empty;

            try
            {
                Process p = Process.GetProcessById((int)fgPid);
                if (p != null && p.MainModule != null)
                {
                    fgPath = p.MainModule.FileName;
                }
            }
            catch { /* 忽略无法获取路径的系统进程 */ }

            if (string.IsNullOrEmpty(fgPath)) return;

            // 遍历白名单进行逻辑判断
            foreach (var app in _core.Settings.Whitelist.ToList())
            {
                // 1. 如果该App是当前前台
                if (string.Equals(app.ExePath, fgPath, StringComparison.OrdinalIgnoreCase))
                {
                    app.LastActiveTime = DateTime.Now;

                    // 如果它被标记为冻结（理论上冻结后不会成为前台，除非用户手动解冻或点击了任务栏）
                    // 这里的逻辑是：如果用户通过其他方式切回了窗口，我们更新状态
                    if (app.IsFrozen)
                    {
                        _core.UnfreezeApp(app);
                    }
                }
                // 2. 如果该App不是前台，且开启了自动冻结
                else if (!app.IsFrozen && app.AutoFreeze)
                {
                    if ((DateTime.Now - app.LastActiveTime).TotalSeconds > app.TimeoutSeconds)
                    {
                        Console.WriteLine($"[Auto] {app.AppName} 超时自动冻结");
                        _core.FreezeApp(app);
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
            }
        }
    }
}