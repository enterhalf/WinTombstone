namespace WinTombstone
{
    partial class MainForm
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                ReleaseResources();
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();
            this.dgvList = new System.Windows.Forms.DataGridView();
            this.cmsMain = new System.Windows.Forms.ContextMenuStrip(this.components);
            this.settingsMenuItemMain = new System.Windows.Forms.ToolStripMenuItem();
            this.notifyIcon1 = new System.Windows.Forms.NotifyIcon(this.components);
            this.cmsTray = new System.Windows.Forms.ContextMenuStrip(this.components);
            this.settingsMenuItemTray = new System.Windows.Forms.ToolStripMenuItem();
            this.exitMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.timerCheck = new System.Windows.Forms.Timer(this.components);
            this.pnlTop = new System.Windows.Forms.Panel();
            this.btnSettings = new System.Windows.Forms.Button();
            this.btnHelp = new System.Windows.Forms.Button();
            this.btnUnfreezeAll = new System.Windows.Forms.Button();
            ((System.ComponentModel.ISupportInitialize)(this.dgvList)).BeginInit();
            this.cmsMain.SuspendLayout();
            this.cmsTray.SuspendLayout();
            this.pnlTop.SuspendLayout();
            this.SuspendLayout();
            //
            // dgvList
            //
            this.dgvList.AllowUserToAddRows = false;
            this.dgvList.AllowUserToDeleteRows = false;
            this.dgvList.AllowUserToResizeRows = false;
            this.dgvList.AutoSizeColumnsMode = System.Windows.Forms.DataGridViewAutoSizeColumnsMode.Fill;
            this.dgvList.BackgroundColor = System.Drawing.Color.White;
            this.dgvList.BorderStyle = System.Windows.Forms.BorderStyle.None;
            this.dgvList.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            this.dgvList.ContextMenuStrip = this.cmsMain;
            this.dgvList.Dock = System.Windows.Forms.DockStyle.Fill;
            this.dgvList.Location = new System.Drawing.Point(0, 50);
            this.dgvList.MultiSelect = false;
            this.dgvList.Name = "dgvList";
            this.dgvList.RowHeadersVisible = false;
            this.dgvList.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
            this.dgvList.Size = new System.Drawing.Size(800, 400);
            this.dgvList.TabIndex = 1;
            //
            // cmsMain
            //
            this.cmsMain.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.settingsMenuItemMain});
            this.cmsMain.Name = "cmsMain";
            this.cmsMain.Size = new System.Drawing.Size(101, 26);
            //
            // settingsMenuItemMain
            //
            this.settingsMenuItemMain.Name = "settingsMenuItemMain";
            this.settingsMenuItemMain.Size = new System.Drawing.Size(100, 22);
            this.settingsMenuItemMain.Text = "设置";
            //
            // notifyIcon1
            //
            this.notifyIcon1.ContextMenuStrip = this.cmsTray;
            this.notifyIcon1.Text = "WinTombstone";
            this.notifyIcon1.Visible = true;
            //
            // cmsTray
            //
            this.cmsTray.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.settingsMenuItemTray,
            this.exitMenuItem});
            this.cmsTray.Name = "cmsTray";
            this.cmsTray.Size = new System.Drawing.Size(101, 48);
            //
            // settingsMenuItemTray
            //
            this.settingsMenuItemTray.Name = "settingsMenuItemTray";
            this.settingsMenuItemTray.Size = new System.Drawing.Size(100, 22);
            this.settingsMenuItemTray.Text = "设置";
            //
            // exitMenuItem
            //
            this.exitMenuItem.Name = "exitMenuItem";
            this.exitMenuItem.Size = new System.Drawing.Size(100, 22);
            this.exitMenuItem.Text = "退出";
            //
            // timerCheck
            //
            this.timerCheck.Enabled = false;
            this.timerCheck.Interval = 1000;
            this.timerCheck.Tick += new System.EventHandler(this.timerCheck_Tick);
            //
            // pnlTop
            //
            this.pnlTop.Controls.Add(this.btnSettings);
            this.pnlTop.Controls.Add(this.btnHelp);
            this.pnlTop.Controls.Add(this.btnUnfreezeAll);
            this.pnlTop.Dock = System.Windows.Forms.DockStyle.Top;
            this.pnlTop.Location = new System.Drawing.Point(0, 0);
            this.pnlTop.Name = "pnlTop";
            this.pnlTop.Padding = new System.Windows.Forms.Padding(10);
            this.pnlTop.Size = new System.Drawing.Size(800, 50);
            this.pnlTop.TabIndex = 0;
            //
            // btnSettings
            //
            this.btnSettings.Dock = System.Windows.Forms.DockStyle.Right;
            this.btnSettings.Location = new System.Drawing.Point(640, 10);
            this.btnSettings.Name = "btnSettings";
            this.btnSettings.Size = new System.Drawing.Size(75, 30);
            this.btnSettings.TabIndex = 2;
            this.btnSettings.Text = "设置";
            this.btnSettings.UseVisualStyleBackColor = true;
            //
            // btnHelp
            //
            this.btnHelp.Dock = System.Windows.Forms.DockStyle.Right;
            this.btnHelp.Location = new System.Drawing.Point(715, 10);
            this.btnHelp.Name = "btnHelp";
            this.btnHelp.Size = new System.Drawing.Size(75, 30);
            this.btnHelp.TabIndex = 1;
            this.btnHelp.Text = "说明";
            this.btnHelp.UseVisualStyleBackColor = true;
            //
            // btnUnfreezeAll
            //
            this.btnUnfreezeAll.Dock = System.Windows.Forms.DockStyle.Left;
            this.btnUnfreezeAll.Location = new System.Drawing.Point(10, 10);
            this.btnUnfreezeAll.Name = "btnUnfreezeAll";
            this.btnUnfreezeAll.Size = new System.Drawing.Size(120, 30);
            this.btnUnfreezeAll.TabIndex = 0;
            this.btnUnfreezeAll.Text = "一键全部解冻";
            this.btnUnfreezeAll.UseVisualStyleBackColor = true;
            //
            // MainForm
            //
            this.AutoScaleDimensions = new System.Drawing.SizeF(7F, 17F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(800, 450);
            this.ContextMenuStrip = this.cmsMain;
            this.Controls.Add(this.dgvList);
            this.Controls.Add(this.pnlTop);
            this.Name = "MainForm";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.Text = "Win墓碑 WinTombstone";
            ((System.ComponentModel.ISupportInitialize)(this.dgvList)).EndInit();
            this.cmsMain.ResumeLayout(false);
            this.cmsTray.ResumeLayout(false);
            this.pnlTop.ResumeLayout(false);
            this.ResumeLayout(false);

        }

        #endregion

        private System.Windows.Forms.DataGridView dgvList;
        private System.Windows.Forms.NotifyIcon notifyIcon1;
        private System.Windows.Forms.ContextMenuStrip cmsTray;
        private System.Windows.Forms.ToolStripMenuItem exitMenuItem;
        private System.Windows.Forms.ToolStripMenuItem settingsMenuItemTray;
        private System.Windows.Forms.Timer timerCheck;
        private System.Windows.Forms.Panel pnlTop;
        private System.Windows.Forms.Button btnUnfreezeAll;
        private System.Windows.Forms.Button btnHelp;
        private System.Windows.Forms.ContextMenuStrip cmsMain;
        private System.Windows.Forms.ToolStripMenuItem settingsMenuItemMain;
        private System.Windows.Forms.Button btnSettings;
    }
}
