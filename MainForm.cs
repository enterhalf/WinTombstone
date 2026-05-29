using Microsoft.Win32;
using System.Diagnostics;
using System.Threading;

namespace WinTombstone
{
    public partial class MainForm : Form
    {
        private readonly CoreManager _core;
        private const int HOTKEY_ID = 9000;
        private DateTime _ignoreTimerUntil = DateTime.MinValue;

        private Rectangle _dragBox;
        private int _dragRowIndex = -1;
        private int _timerBusy;

        public MainForm()
        {
            InitializeComponent();
            InitializeCustomIcon();

            _core = new CoreManager();

            InitGrid();
            InitEvents();
            ApplyLanguage();

            RegisterGlobalHotkey();
        }

        private void InitializeCustomIcon()
        {
            UpdateThemedIcon();
            SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                if (e.Category == UserPreferenceCategory.General)
                {
                    BeginInvoke(new Action(UpdateThemedIcon));
                }
            };
        }

        private void UpdateThemedIcon()
        {
            bool isDark = IsSystemDarkMode();
            Color iconColor = isDark ? Color.White : Color.Black;

            int iconSize = NativeHelper.GetSystemMetrics(NativeHelper.SM_CXICON);
            if (iconSize < 32) iconSize = 32;

            using (Bitmap bmp = new Bitmap(iconSize, iconSize))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

                float cx = iconSize / 2f;
                float cy = iconSize / 2f;
                float radius = iconSize * 0.42f;

                using (Pen pen = new Pen(iconColor, Math.Max(1.5f, iconSize / 16f)))
                {
                    pen.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                    pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    DrawSnowflake(g, pen, cx, cy, radius);
                }

                var oldIcon = this.Icon;
                Icon newIcon = Icon.FromHandle(bmp.GetHicon());
                this.Icon = newIcon;
                notifyIcon1.Icon = newIcon;

                if (oldIcon != null && oldIcon != newIcon) oldIcon.Dispose();
            }
        }

        private static void DrawSnowflake(Graphics g, Pen pen, float cx, float cy, float radius)
        {
            const int arms = 6;
            float branchAngle = (float)(Math.PI / 4);
            float branchStart = 0.45f;
            float branchEnd = 0.75f;
            float branchLen = radius * 0.38f;

            for (int i = 0; i < arms; i++)
            {
                float angle = (float)(i * Math.PI * 2 / arms - Math.PI / 2);
                float dx = (float)Math.Cos(angle);
                float dy = (float)Math.Sin(angle);

                float ex = cx + dx * radius;
                float ey = cy + dy * radius;
                g.DrawLine(pen, cx, cy, ex, ey);

                for (int s = -1; s <= 1; s += 2)
                {
                    float bAngle = angle + branchAngle * s;
                    float bdx = (float)Math.Cos(bAngle);
                    float bdy = (float)Math.Sin(bAngle);

                    float bx1 = cx + dx * radius * branchStart;
                    float by1 = cy + dy * radius * branchStart;
                    g.DrawLine(pen, bx1, by1, bx1 + bdx * branchLen, by1 + bdy * branchLen);

                    float bx2 = cx + dx * radius * branchEnd;
                    float by2 = cy + dy * radius * branchEnd;
                    g.DrawLine(pen, bx2, by2, bx2 + bdx * branchLen * 0.7f, by2 + bdy * branchLen * 0.7f);
                }
            }
        }

        private bool IsSystemDarkMode()
        {
            try
            {
                const string keyName = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
                object value = Registry.GetValue(keyName, "SystemUsesLightTheme", null);
                if (value == null) value = Registry.GetValue(keyName, "AppsUseLightTheme", 1);
                if (value is int intVal) return intVal == 0;
            }
            catch { }
            return false;
        }

        private void InitGrid()
        {
            dgvList.AutoGenerateColumns = false;
            dgvList.AllowUserToAddRows = false;
            dgvList.AllowDrop = true;

            dgvList.Columns.Add(new DataGridViewTextBoxColumn { Name = "colName", DataPropertyName = "AppName", ReadOnly = true });
            dgvList.Columns.Add(new DataGridViewCheckBoxColumn { Name = "colFrozen", DataPropertyName = "IsFrozen" });
            dgvList.Columns.Add(new DataGridViewCheckBoxColumn { Name = "colAuto", DataPropertyName = "AutoFreeze" });
            dgvList.Columns.Add(new DataGridViewTextBoxColumn { Name = "colTimeout", DataPropertyName = "TimeoutSeconds" });

            var colType = new DataGridViewComboBoxColumn
            {
                Name = "colType",
                DataPropertyName = "FreezeType",
                DataSource = Enum.GetValues(typeof(FreezeType)),
                FlatStyle = FlatStyle.Flat
            };
            dgvList.Columns.Add(colType);

            var btnDel = new DataGridViewButtonColumn
            {
                Name = "colAction",
                UseColumnTextForButtonValue = true
            };
            dgvList.Columns.Add(btnDel);

            dgvList.DataSource = new BindingSource { DataSource = _core.Settings.Whitelist };
        }

        private void ApplyLanguage()
        {
            Text = Localization.Get("Title");
            notifyIcon1.Text = Localization.Get("Title");

            dgvList.Columns["colName"].HeaderText = Localization.Get("ColName");
            dgvList.Columns["colFrozen"].HeaderText = Localization.Get("ColFrozen");
            dgvList.Columns["colAuto"].HeaderText = Localization.Get("ColAuto");
            dgvList.Columns["colTimeout"].HeaderText = Localization.Get("ColTimeout");
            dgvList.Columns["colType"].HeaderText = Localization.Get("ColType");
            dgvList.Columns["colAction"].HeaderText = Localization.Get("ColAction");
            (dgvList.Columns["colAction"] as DataGridViewButtonColumn).Text = Localization.Get("ActionDelete");

            btnUnfreezeAll.Text = Localization.Get("UnfreezeAll");
            btnHelp.Text = Localization.Get("Help");
            btnSettings.Text = Localization.Get("Settings");

            settingsMenuItemMain.Text = Localization.Get("Settings");
            settingsMenuItemTray.Text = Localization.Get("Settings");
            exitMenuItem.Text = Localization.Get("Exit");

            RefreshGrid();
        }

        private void RegisterGlobalHotkey()
        {
            NativeHelper.UnregisterHotKey(this.Handle, HOTKEY_ID);
            NativeHelper.RegisterHotKey(this.Handle, HOTKEY_ID, (uint)_core.Settings.HotkeyModifier, (uint)_core.Settings.HotkeyKey);
        }

        private void InitEvents()
        {
            _core.AppStateChanged += (app) =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(RefreshGrid));
            };

            dgvList.CellContentClick += DgvList_CellContentClick;
            dgvList.CellValueChanged += (s, e) =>
            {
                if (e.RowIndex < 0) return;

                string colName = dgvList.Columns[e.ColumnIndex].Name;

                if (colName == "colAuto" || colName == "colTimeout" || colName == "colType")
                {
                    _core.SaveSettings();
                }
            };
            dgvList.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (dgvList.IsCurrentCellDirty)
                {
                    if (dgvList.CurrentCell is DataGridViewCheckBoxCell || dgvList.CurrentCell is DataGridViewComboBoxCell)
                        dgvList.CommitEdit(DataGridViewDataErrorContexts.Commit);
                }
            };

            dgvList.MouseMove += DgvList_MouseMove;
            dgvList.MouseDown += DgvList_MouseDown;
            dgvList.DragOver += (s, e) => e.Effect = DragDropEffects.Move;
            dgvList.DragDrop += DgvList_DragDrop;

            this.FormClosing += (s, e) => {
                if (e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    Hide();
                    _core.SaveSettings();
                }
                else
                {
                    _core.SaveSettings(forceImmediate: true);
                }
            };

            exitMenuItem.Click += (s, e) => {
                _core.RestoreAll();
                _core.SaveSettings(forceImmediate: true);
                Application.Exit();
            };

            settingsMenuItemMain.Click += OpenSettings;
            settingsMenuItemTray.Click += OpenSettings;
            btnSettings.Click += OpenSettings;

            btnHelp.Click += (s, e) => MessageBox.Show(Localization.Get("HelpContent"), Localization.Get("HelpTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);

            notifyIcon1.MouseClick += (s, e) => {
                if (e.Button == MouseButtons.Left) { Show(); WindowState = FormWindowState.Normal; Activate(); }
            };

            btnUnfreezeAll.Click += (s, e) => {
                SetFreezeCooldown(2);
                _core.RestoreAll();
                RefreshGrid();
                _core.SaveSettings();
                notifyIcon1.ShowBalloonTip(2000, Localization.Get("MsgOpDone"), Localization.Get("MsgAllRestored"), ToolTipIcon.Info);
            };
        }

        private void OpenSettings(object sender, EventArgs e)
        {
            using (var settingsForm = new SettingsForm(_core))
            {
                if (settingsForm.ShowDialog() == DialogResult.OK)
                {
                    RegisterGlobalHotkey();
                    if (settingsForm.LanguageChanged)
                    {
                        ApplyLanguage();
                    }
                }
            }
        }

        private void DgvList_MouseDown(object sender, MouseEventArgs e)
        {
            _dragRowIndex = dgvList.HitTest(e.X, e.Y).RowIndex;
            if (_dragRowIndex != -1)
            {
                Size dragSize = SystemInformation.DragSize;
                _dragBox = new Rectangle(new Point(e.X - (dragSize.Width / 2), e.Y - (dragSize.Height / 2)), dragSize);
            }
            else _dragBox = Rectangle.Empty;
        }

        private void DgvList_MouseMove(object sender, MouseEventArgs e)
        {
            if ((e.Button & MouseButtons.Left) == MouseButtons.Left)
            {
                if (_dragBox != Rectangle.Empty && !_dragBox.Contains(e.X, e.Y))
                    dgvList.DoDragDrop(dgvList.Rows[_dragRowIndex], DragDropEffects.Move);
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

            if (dgvList.Columns[e.ColumnIndex].Name == "colAction")
            {
                if (app.IsFrozen) _core.UnfreezeApp(app);
                _core.Settings.Whitelist.RemoveAt(e.RowIndex);
                RefreshGrid();
                _core.SaveSettings();
            }
            else if (dgvList.Columns[e.ColumnIndex].Name == "colFrozen")
            {
                dgvList.CommitEdit(DataGridViewDataErrorContexts.Commit);
                SetFreezeCooldown(2);
                if (app.IsFrozen)
                {
                    app.IsAutoFrozen = false;
                    _core.FreezeApp(app);
                }
                else
                {
                    _core.UnfreezeApp(app);
                }
            }
        }

        private void RefreshGrid()
        {
            if (dgvList.IsCurrentCellInEditMode) return;
            (dgvList.DataSource as BindingSource)?.ResetBindings(false);
        }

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

            string path = NativeHelper.GetRealProcessPath((int)pid);

            if (string.IsNullOrEmpty(path))
            {
                System.Diagnostics.Debug.WriteLine($"[Error] 无法获取进程路径, PID: {pid}");
                return;
            }

            if (_core.IsBlacklisted(path))
            {
                Console.WriteLine($"[Core] 跳过黑名单应用: {path}");
                return;
            }

            SetFreezeCooldown(2.0);

            var targetApp = _core.Settings.Whitelist.FirstOrDefault(a => a.ExePath.Equals(path, StringComparison.OrdinalIgnoreCase));

            if (targetApp == null)
            {
                targetApp = new TargetApp
                {
                    AppName = Path.GetFileNameWithoutExtension(path),
                    ExePath = path,
                    LastActiveTime = DateTime.Now,
                    TimeoutSeconds = 30,
                    FreezeType = _core.Settings.DefaultFreezeType
                };
                _core.Settings.Whitelist.Add(targetApp);
                _core.SaveSettings();
                RefreshGrid();

                targetApp.IsAutoFrozen = false;
                _core.FreezeApp(targetApp);
                string mode = targetApp.FreezeType == FreezeType.Throttle ? Localization.Get("MsgThrottled") : Localization.Get("MsgFrozen");
                notifyIcon1.ShowBalloonTip(1000, Localization.Get("MsgAddSuccess"), $"{targetApp.AppName} " + mode, ToolTipIcon.Info);
            }
            else if (!targetApp.IsFrozen)
            {
                targetApp.IsAutoFrozen = false;
                _core.FreezeApp(targetApp);
            }
        }

        private async void timerCheck_Tick(object sender, EventArgs e)
        {
            if (DateTime.Now < _ignoreTimerUntil) return;
            if (Interlocked.CompareExchange(ref _timerBusy, 1, 0) != 0) return;

            try
            {
                IntPtr fgWin = NativeHelper.GetForegroundWindow();
                string fgPath = null;

                if (fgWin != IntPtr.Zero)
                {
                    NativeHelper.GetWindowThreadProcessId(fgWin, out uint fgPid);
                    fgPath = NativeHelper.GetRealProcessPath((int)fgPid);
                }

                TargetApp toUnfreeze = null;
                TargetApp toFreeze = null;

                foreach (var app in _core.Settings.Whitelist)
                {
                    bool isForeground = fgPath != null &&
                        string.Equals(app.ExePath, fgPath, StringComparison.OrdinalIgnoreCase);

                    if (isForeground)
                    {
                        app.LastActiveTime = DateTime.Now;
                        // 只有自动冻结的才在回到前台时自动解冻，手动冻结的不管
                        if (app.IsFrozen && app.IsAutoFrozen)
                            toUnfreeze = app;
                    }
                    else
                    {
                        if (app.AutoFreeze && !app.IsFrozen)
                        {
                            if ((DateTime.Now - app.LastActiveTime).TotalSeconds > app.TimeoutSeconds)
                            {
                                SetFreezeCooldown(1.0);
                                toFreeze = app;
                            }
                        }
                    }
                }

                if (toUnfreeze != null)
                {
                    toUnfreeze.IsAutoFrozen = false;
                    await Task.Run(() => _core.UnfreezeApp(toUnfreeze));
                }
                else if (toFreeze != null)
                {
                    toFreeze.IsAutoFrozen = true;
                    await Task.Run(() => _core.FreezeApp(toFreeze));
                }
            }
            finally
            {
                Interlocked.Exchange(ref _timerBusy, 0);
            }
        }
    }
}
