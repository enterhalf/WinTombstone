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

        // 新增：用于在执行手动操作后暂时忽略定时器检查，防止“秒解冻”
        private DateTime _ignoreTimerUntil = DateTime.MinValue;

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

            // 按钮点击
            if (dgvList.Columns[e.ColumnIndex] is DataGridViewButtonColumn)
            {
                if (app.IsFrozen) _core.UnfreezeApp(app);
                _core.Settings.Whitelist.RemoveAt(e.RowIndex);
                RefreshGrid();
                _core.SaveSettings();
            }
            // 复选框点击
            else if (e.ColumnIndex == 1)
            {
                dgvList.CommitEdit(DataGridViewDataErrorContexts.Commit);

                // 设置冷静期，防止点击复选框冻结时，定时器正好跑过来把它解冻了
                SetFreezeCooldown(2);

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
                AddNewAppAndFreezeFromForeground();
            }
            base.WndProc(ref m);
        }

        // 辅助方法：设置定时器冷静期（秒）
        private void SetFreezeCooldown(double seconds)
        {
            _ignoreTimerUntil = DateTime.Now.AddSeconds(seconds);
        }

        private void AddNewAppAndFreezeFromForeground()
        {
            IntPtr hWnd = NativeHelper.GetForegroundWindow();
            if (hWnd == IntPtr.Zero) return;

            NativeHelper.GetWindowThreadProcessId(hWnd, out uint pid);

            try
            {
                Process p = Process.GetProcessById((int)pid);
                string path = p.MainModule.FileName;

                // 过滤自身和系统敏感进程
                if (path == Application.ExecutablePath ||
                    path.ToLower().Contains("windows\\system32") ||
                    path.ToLower().Contains("explorer.exe"))
                    return;

                // 核心修复：在这里设置冷静期
                // 因为我们即将冻结当前前台窗口，如果不暂停定时器，定时器会发现"它是前台且被冻结"，然后立刻执行解冻
                SetFreezeCooldown(2.0);

                var existingApp = _core.Settings.Whitelist.FirstOrDefault(a => a.ExePath.Equals(path, StringComparison.OrdinalIgnoreCase));

                if (existingApp == null)
                {
                    string processName = Path.GetFileNameWithoutExtension(path);
                    var newApp = new TargetApp
                    {
                        AppName = processName,
                        ExePath = path,
                        LastActiveTime = DateTime.Now,
                        IsFrozen = false,
                        TimeoutSeconds = 30
                    };
                    _core.Settings.Whitelist.Add(newApp);
                    _core.SaveSettings();
                    RefreshGrid();

                    _core.FreezeApp(newApp);
                    notifyIcon1.ShowBalloonTip(1000, "操作成功", $"{processName} 已添加并冻结", ToolTipIcon.Info);
                }
                else
                {
                    // 如果已存在但未冻结，则冻结
                    if (!existingApp.IsFrozen)
                    {
                        _core.FreezeApp(existingApp);
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Main] Error: {ex.Message}");
            }
        }

        private void timerCheck_Tick(object sender, EventArgs e)
        {
            // 核心修复：如果处于冷静期，直接跳过本次检查
            if (DateTime.Now < _ignoreTimerUntil) return;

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
            catch { return; }

            if (string.IsNullOrEmpty(fgPath)) return;

            // 遍历判断
            foreach (var app in _core.Settings.Whitelist.ToList())
            {
                // 1. 如果该 App 是当前前台
                if (string.Equals(app.ExePath, fgPath, StringComparison.OrdinalIgnoreCase))
                {
                    app.LastActiveTime = DateTime.Now;

                    // 这里的逻辑原本是：如果你手动切回了被冻结的程序，程序会自动感知并更新状态为解冻。
                    // 之前的BUG就是因为冻结动作还没完全生效（窗口还没彻底隐藏），这里就误判了。
                    // 加上 _ignoreTimerUntil 后，这里就安全了。
                    if (app.IsFrozen)
                    {
                        _core.UnfreezeApp(app);
                    }
                }
                // 2. 自动冻结逻辑
                else if (!app.IsFrozen && app.AutoFreeze)
                {
                    if ((DateTime.Now - app.LastActiveTime).TotalSeconds > app.TimeoutSeconds)
                    {
                        // 自动冻结也加个保护，虽然不是必须，但以防万一
                        SetFreezeCooldown(1.0);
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