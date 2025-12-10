using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace WinTombstone
{
    public partial class MainForm : Form
    {
        private readonly CoreManager _core;
        private const int HOTKEY_ID = 9000;
        private DateTime _ignoreTimerUntil = DateTime.MinValue;

        private Rectangle _dragBox;
        private int _dragRowIndex = -1;

        public MainForm()
        {
            InitializeComponent();
            InitializeCustomIcon(); // 生成并设置黑白雪花图标

            _core = new CoreManager();
            InitGrid();
            InitEvents();

            NativeHelper.RegisterHotKey(this.Handle, HOTKEY_ID, (uint)_core.Settings.HotkeyModifier, (uint)_core.Settings.HotkeyKey);
        }

        private void InitializeCustomIcon()
        {
            // 动态绘制一个黑白的雪花图标，不依赖外部文件
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;

                // 绘制黑色雪花
                using (Font f = new Font("Segoe UI Emoji", 20, FontStyle.Bold))
                {
                    // 居中绘制
                    var size = g.MeasureString("❄", f);
                    g.DrawString("❄", f, Brushes.Black, (32 - size.Width) / 2, (32 - size.Height) / 2);
                }

                this.Icon = Icon.FromHandle(bmp.GetHicon());
                notifyIcon1.Icon = this.Icon;
            }
        }

        private void InitGrid()
        {
            dgvList.AutoGenerateColumns = false;
            dgvList.AllowUserToAddRows = false;
            dgvList.AllowDrop = true;

            dgvList.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "程序名称", DataPropertyName = "AppName", ReadOnly = true });
            dgvList.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "冻结状态", DataPropertyName = "IsFrozen" });
            dgvList.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "自动冻结", DataPropertyName = "AutoFreeze" });
            dgvList.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "超时(秒)", DataPropertyName = "TimeoutSeconds" });

            var btnDel = new DataGridViewButtonColumn
            {
                HeaderText = "操作",
                Text = "删除",
                UseColumnTextForButtonValue = true
            };
            dgvList.Columns.Add(btnDel);

            dgvList.DataSource = new BindingSource { DataSource = _core.Settings.Whitelist };
        }

        private void InitEvents()
        {
            _core.AppStateChanged += (app) =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(RefreshGrid));
            };

            dgvList.CellContentClick += DgvList_CellContentClick;
            dgvList.CellValueChanged += (s, e) => _core.SaveSettings();

            dgvList.MouseMove += DgvList_MouseMove;
            dgvList.MouseDown += DgvList_MouseDown;
            dgvList.DragOver += (s, e) => e.Effect = DragDropEffects.Move;
            dgvList.DragDrop += DgvList_DragDrop;

            this.FormClosing += (s, e) => {
                if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            };

            exitMenuItem.Click += (s, e) => { _core.RestoreAll(); Application.Exit(); };

            notifyIcon1.MouseClick += (s, e) => {
                if (e.Button == MouseButtons.Left) { Show(); WindowState = FormWindowState.Normal; Activate(); }
            };

            btnUnfreezeAll.Click += (s, e) => {
                SetFreezeCooldown(2);
                _core.RestoreAll();
                RefreshGrid();
                _core.SaveSettings();
                MessageBox.Show("已执行全部解冻。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
        }

        private void DgvList_MouseDown(object sender, MouseEventArgs e)
        {
            _dragRowIndex = dgvList.HitTest(e.X, e.Y).RowIndex;
            if (_dragRowIndex != -1)
            {
                Size dragSize = SystemInformation.DragSize;
                _dragBox = new Rectangle(new Point(e.X - (dragSize.Width / 2), e.Y - (dragSize.Height / 2)), dragSize);
            }
            else
            {
                _dragBox = Rectangle.Empty;
            }
        }

        private void DgvList_MouseMove(object sender, MouseEventArgs e)
        {
            if ((e.Button & MouseButtons.Left) == MouseButtons.Left)
            {
                if (_dragBox != Rectangle.Empty && !_dragBox.Contains(e.X, e.Y))
                {
                    dgvList.DoDragDrop(dgvList.Rows[_dragRowIndex], DragDropEffects.Move);
                }
            }
        }

        private void DgvList_DragDrop(object sender, DragEventArgs e)
        {
            Point clientPoint = dgvList.PointToClient(new Point(e.X, e.Y));
            int targetRowIndex = dgvList.HitTest(clientPoint.X, clientPoint.Y).RowIndex;

            if (targetRowIndex != -1 && _dragRowIndex != -1 && _dragRowIndex != targetRowIndex)
            {
                var list = _core.Settings.Whitelist;
                var item = list[_dragRowIndex];
                list.RemoveAt(_dragRowIndex);
                list.Insert(targetRowIndex, item);
                RefreshGrid();
                _core.SaveSettings();
            }
        }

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
            // 冻结状态复选框
            else if (e.ColumnIndex == 1)
            {
                dgvList.CommitEdit(DataGridViewDataErrorContexts.Commit);
                SetFreezeCooldown(2);

                if (app.IsFrozen) _core.FreezeApp(app);
                else _core.UnfreezeApp(app);
            }
        }

        private void RefreshGrid() => (dgvList.DataSource as BindingSource)?.ResetBindings(false);

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == HOTKEY_ID)
            {
                AddNewAppAndFreezeFromForeground();
            }
            base.WndProc(ref m);
        }

        private void SetFreezeCooldown(double seconds) => _ignoreTimerUntil = DateTime.Now.AddSeconds(seconds);

        private void AddNewAppAndFreezeFromForeground()
        {
            IntPtr hWnd = NativeHelper.GetForegroundWindow();
            if (hWnd == IntPtr.Zero) return;

            NativeHelper.GetWindowThreadProcessId(hWnd, out uint pid);
            string path;
            try
            {
                path = Process.GetProcessById((int)pid).MainModule?.FileName;
            }
            catch { return; }

            if (string.IsNullOrEmpty(path)) return;

            if (path.Equals(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) ||
                path.IndexOf("windows\\system32", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("explorer.exe", StringComparison.OrdinalIgnoreCase) >= 0)
                return;

            SetFreezeCooldown(2.0);

            var targetApp = _core.Settings.Whitelist.FirstOrDefault(a => a.ExePath.Equals(path, StringComparison.OrdinalIgnoreCase));

            if (targetApp == null)
            {
                targetApp = new TargetApp
                {
                    AppName = Path.GetFileNameWithoutExtension(path),
                    ExePath = path,
                    LastActiveTime = DateTime.Now,
                    TimeoutSeconds = 30
                };
                _core.Settings.Whitelist.Add(targetApp);
                _core.SaveSettings();
                RefreshGrid();

                _core.FreezeApp(targetApp);
                notifyIcon1.ShowBalloonTip(1000, "添加成功", $"{targetApp.AppName} 已冻结", ToolTipIcon.Info);
            }
            else if (!targetApp.IsFrozen)
            {
                _core.FreezeApp(targetApp);
            }
        }

        private void timerCheck_Tick(object sender, EventArgs e)
        {
            if (DateTime.Now < _ignoreTimerUntil) return;

            IntPtr fgWin = NativeHelper.GetForegroundWindow();
            if (fgWin == IntPtr.Zero) return;

            NativeHelper.GetWindowThreadProcessId(fgWin, out uint fgPid);

            string fgPath = null;
            try
            {
                fgPath = Process.GetProcessById((int)fgPid).MainModule?.FileName;
            }
            catch { return; }

            if (string.IsNullOrEmpty(fgPath)) return;

            foreach (var app in _core.Settings.Whitelist)
            {
                bool isForeground = string.Equals(app.ExePath, fgPath, StringComparison.OrdinalIgnoreCase);

                if (isForeground)
                {
                    app.LastActiveTime = DateTime.Now;
                    if (app.IsFrozen && NativeHelper.IsWindowVisible(fgWin))
                    {
                        _core.UnfreezeApp(app);
                    }
                }
                else
                {
                    if (app.AutoFreeze && !app.IsFrozen)
                    {
                        if ((DateTime.Now - app.LastActiveTime).TotalSeconds > app.TimeoutSeconds)
                        {
                            Console.WriteLine($"[Auto] {app.AppName} 超时");
                            SetFreezeCooldown(1.0);
                            _core.FreezeApp(app);
                        }
                    }
                }
            }
        }
    }
}