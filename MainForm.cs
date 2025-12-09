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

        // 新增：用于拖拽排序的变量
        private Rectangle _dragBoxFromMouseDown;
        private int _rowIndexFromMouseDown;
        private int _rowIndexOfItemUnderMouseToDrop;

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

            // 绑定菜单退出事件
            exitMenuItem.Click += (s, e) => {
                _core.RestoreAll();
                Application.Exit();
            };

            // 新增：绑定托盘点击事件（修复点击小图标不弹出的问题）
            notifyIcon1.MouseClick += NotifyIcon1_MouseClick;

            // 新增：一键解冻按钮事件
            btnUnfreezeAll.Click += BtnUnfreezeAll_Click;
        }

        private void InitGrid()
        {
            dgvList.AutoGenerateColumns = false;
            dgvList.AllowUserToAddRows = false;

            // 新增：开启拖拽支持
            dgvList.AllowDrop = true;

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

            // 新增：绑定拖拽相关事件
            dgvList.MouseMove += DgvList_MouseMove;
            dgvList.MouseDown += DgvList_MouseDown;
            dgvList.DragOver += DgvList_DragOver;
            dgvList.DragDrop += DgvList_DragDrop;
        }

        // --- 新增：托盘图标点击处理 ---
        private void NotifyIcon1_MouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                this.Show();
                this.WindowState = FormWindowState.Normal;
                this.Activate();
            }
        }

        // --- 新增：一键全部解冻 ---
        private void BtnUnfreezeAll_Click(object sender, EventArgs e)
        {
            SetFreezeCooldown(2); // 防止解冻后立刻被定时器判定冻结
            _core.RestoreAll();
            RefreshGrid();
            _core.SaveSettings();
            MessageBox.Show("已执行全部解冻。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // --- 新增：拖拽排序逻辑开始 ---
        private void DgvList_MouseMove(object sender, MouseEventArgs e)
        {
            if ((e.Button & MouseButtons.Left) == MouseButtons.Left)
            {
                // 如果鼠标移动超过了拖拽矩形区域，则开始拖拽
                if (_dragBoxFromMouseDown != Rectangle.Empty && !_dragBoxFromMouseDown.Contains(e.X, e.Y))
                {
                    dgvList.DoDragDrop(dgvList.Rows[_rowIndexFromMouseDown], DragDropEffects.Move);
                }
            }
        }

        private void DgvList_MouseDown(object sender, MouseEventArgs e)
        {
            // 获取鼠标下的行索引
            _rowIndexFromMouseDown = dgvList.HitTest(e.X, e.Y).RowIndex;

            if (_rowIndexFromMouseDown != -1)
            {
                // 记住拖拽起始位置，设置一个敏感区域
                Size dragSize = SystemInformation.DragSize;
                _dragBoxFromMouseDown = new Rectangle(new Point(e.X - (dragSize.Width / 2), e.Y - (dragSize.Height / 2)), dragSize);
            }
            else
            {
                _dragBoxFromMouseDown = Rectangle.Empty;
            }
        }

        private void DgvList_DragOver(object sender, DragEventArgs e)
        {
            e.Effect = DragDropEffects.Move;
        }

        private void DgvList_DragDrop(object sender, DragEventArgs e)
        {
            // 获取屏幕坐标转换为客户端坐标
            Point clientPoint = dgvList.PointToClient(new Point(e.X, e.Y));

            // 获取目标行索引
            _rowIndexOfItemUnderMouseToDrop = dgvList.HitTest(clientPoint.X, clientPoint.Y).RowIndex;

            // 如果拖到了有效行，且不是同一行
            if (_rowIndexOfItemUnderMouseToDrop != -1 && _rowIndexFromMouseDown != -1 && _rowIndexFromMouseDown != _rowIndexOfItemUnderMouseToDrop)
            {
                var list = _core.Settings.Whitelist;
                var item = list[_rowIndexFromMouseDown];

                // 移动数据
                list.RemoveAt(_rowIndexFromMouseDown);
                list.Insert(_rowIndexOfItemUnderMouseToDrop, item);

                // 刷新显示并保存
                RefreshGrid();
                _core.SaveSettings();
            }
        }
        // --- 拖拽排序逻辑结束 ---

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

                if (path == Application.ExecutablePath ||
                    path.ToLower().Contains("windows\\system32") ||
                    path.ToLower().Contains("explorer.exe"))
                    return;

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
            if (DateTime.Now < _ignoreTimerUntil) return;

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

            foreach (var app in _core.Settings.Whitelist.ToList())
            {
                if (string.Equals(app.ExePath, fgPath, StringComparison.OrdinalIgnoreCase))
                {
                    app.LastActiveTime = DateTime.Now;

                    if (app.IsFrozen)
                    {
                        _core.UnfreezeApp(app);
                    }
                }
                else if (!app.IsFrozen && app.AutoFreeze)
                {
                    if ((DateTime.Now - app.LastActiveTime).TotalSeconds > app.TimeoutSeconds)
                    {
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