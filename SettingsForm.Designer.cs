namespace WinTombstone
{
    partial class SettingsForm
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null)) components.Dispose();
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            this.tabControl1 = new System.Windows.Forms.TabControl();
            this.tabGeneral = new System.Windows.Forms.TabPage();
            this.numThrottleCpu = new System.Windows.Forms.NumericUpDown();
            this.lblThrottleCpu = new System.Windows.Forms.Label();
            this.cmbDefaultFreezeType = new System.Windows.Forms.ComboBox();
            this.lblDefaultFreezeType = new System.Windows.Forms.Label();
            this.txtHotkey = new System.Windows.Forms.TextBox();
            this.lblHotkey = new System.Windows.Forms.Label();
            this.cmbLanguage = new System.Windows.Forms.ComboBox();
            this.lblLanguage = new System.Windows.Forms.Label();
            this.tabBlacklist = new System.Windows.Forms.TabPage();
            this.btnRemoveBlacklist = new System.Windows.Forms.Button();
            this.btnAddBlacklist = new System.Windows.Forms.Button();
            this.txtBlacklistInput = new System.Windows.Forms.TextBox();
            this.lblInputTip = new System.Windows.Forms.Label();
            this.lstBlacklist = new System.Windows.Forms.ListBox();
            this.tabLinked = new System.Windows.Forms.TabPage();
            this.btnRemoveLinked = new System.Windows.Forms.Button();
            this.btnAddLinked = new System.Windows.Forms.Button();
            this.txtLinkedApps = new System.Windows.Forms.TextBox();
            this.lblLinkedAppsInput = new System.Windows.Forms.Label();
            this.txtMainApp = new System.Windows.Forms.TextBox();
            this.lblMainAppInput = new System.Windows.Forms.Label();
            this.lstLinkedApps = new System.Windows.Forms.ListBox();
            this.btnSave = new System.Windows.Forms.Button();
            this.tabControl1.SuspendLayout();
            this.tabGeneral.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numThrottleCpu)).BeginInit();
            this.tabBlacklist.SuspendLayout();
            this.tabLinked.SuspendLayout();
            this.SuspendLayout();
            //
            // tabControl1
            //
            this.tabControl1.Controls.Add(this.tabGeneral);
            this.tabControl1.Controls.Add(this.tabBlacklist);
            this.tabControl1.Controls.Add(this.tabLinked);
            this.tabControl1.Dock = System.Windows.Forms.DockStyle.Top;
            this.tabControl1.Location = new System.Drawing.Point(0, 0);
            this.tabControl1.Name = "tabControl1";
            this.tabControl1.SelectedIndex = 0;
            this.tabControl1.Size = new System.Drawing.Size(384, 300);
            this.tabControl1.TabIndex = 0;
            //
            // tabGeneral
            //
            this.tabGeneral.Controls.Add(this.numThrottleCpu);
            this.tabGeneral.Controls.Add(this.lblThrottleCpu);
            this.tabGeneral.Controls.Add(this.cmbDefaultFreezeType);
            this.tabGeneral.Controls.Add(this.lblDefaultFreezeType);
            this.tabGeneral.Controls.Add(this.txtHotkey);
            this.tabGeneral.Controls.Add(this.lblHotkey);
            this.tabGeneral.Controls.Add(this.cmbLanguage);
            this.tabGeneral.Controls.Add(this.lblLanguage);
            this.tabGeneral.Location = new System.Drawing.Point(4, 26);
            this.tabGeneral.Name = "tabGeneral";
            this.tabGeneral.Padding = new System.Windows.Forms.Padding(3);
            this.tabGeneral.Size = new System.Drawing.Size(376, 270);
            this.tabGeneral.TabIndex = 0;
            this.tabGeneral.Text = "常规";
            this.tabGeneral.UseVisualStyleBackColor = true;
            //
            // numThrottleCpu
            //
            this.numThrottleCpu.Location = new System.Drawing.Point(200, 195);
            this.numThrottleCpu.Minimum = new decimal(new int[] { 1, 0, 0, 0 });
            this.numThrottleCpu.Maximum = new decimal(new int[] { 100, 0, 0, 0 });
            this.numThrottleCpu.Name = "numThrottleCpu";
            this.numThrottleCpu.Size = new System.Drawing.Size(60, 23);
            this.numThrottleCpu.TabIndex = 7;
            this.numThrottleCpu.Value = new decimal(new int[] { 1, 0, 0, 0 });
            //
            // lblThrottleCpu
            //
            this.lblThrottleCpu.AutoSize = true;
            this.lblThrottleCpu.Location = new System.Drawing.Point(20, 197);
            this.lblThrottleCpu.Name = "lblThrottleCpu";
            this.lblThrottleCpu.Size = new System.Drawing.Size(80, 17);
            this.lblThrottleCpu.TabIndex = 6;
            this.lblThrottleCpu.Text = "CPU限制(%)";
            //
            // cmbDefaultFreezeType
            //
            this.cmbDefaultFreezeType.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.cmbDefaultFreezeType.FormattingEnabled = true;
            this.cmbDefaultFreezeType.Location = new System.Drawing.Point(20, 160);
            this.cmbDefaultFreezeType.Name = "cmbDefaultFreezeType";
            this.cmbDefaultFreezeType.Size = new System.Drawing.Size(150, 25);
            this.cmbDefaultFreezeType.TabIndex = 5;
            //
            // lblDefaultFreezeType
            //
            this.lblDefaultFreezeType.AutoSize = true;
            this.lblDefaultFreezeType.Location = new System.Drawing.Point(20, 140);
            this.lblDefaultFreezeType.Name = "lblDefaultFreezeType";
            this.lblDefaultFreezeType.Size = new System.Drawing.Size(80, 17);
            this.lblDefaultFreezeType.TabIndex = 4;
            this.lblDefaultFreezeType.Text = "默认冻结方式";
            //
            // txtHotkey
            //
            this.txtHotkey.Location = new System.Drawing.Point(20, 100);
            this.txtHotkey.Name = "txtHotkey";
            this.txtHotkey.Size = new System.Drawing.Size(200, 23);
            this.txtHotkey.TabIndex = 3;
            this.txtHotkey.KeyDown += new System.Windows.Forms.KeyEventHandler(this.txtHotkey_KeyDown);
            //
            // lblHotkey
            //
            this.lblHotkey.AutoSize = true;
            this.lblHotkey.Location = new System.Drawing.Point(20, 80);
            this.lblHotkey.Name = "lblHotkey";
            this.lblHotkey.Size = new System.Drawing.Size(126, 17);
            this.lblHotkey.TabIndex = 2;
            this.lblHotkey.Text = "激活快捷键";
            //
            // cmbLanguage
            //
            this.cmbLanguage.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.cmbLanguage.FormattingEnabled = true;
            this.cmbLanguage.Location = new System.Drawing.Point(20, 40);
            this.cmbLanguage.Name = "cmbLanguage";
            this.cmbLanguage.Size = new System.Drawing.Size(121, 25);
            this.cmbLanguage.TabIndex = 1;
            //
            // lblLanguage
            //
            this.lblLanguage.AutoSize = true;
            this.lblLanguage.Location = new System.Drawing.Point(20, 20);
            this.lblLanguage.Name = "lblLanguage";
            this.lblLanguage.Size = new System.Drawing.Size(32, 17);
            this.lblLanguage.TabIndex = 0;
            this.lblLanguage.Text = "语言";
            //
            // tabBlacklist
            //
            this.tabBlacklist.Controls.Add(this.btnRemoveBlacklist);
            this.tabBlacklist.Controls.Add(this.btnAddBlacklist);
            this.tabBlacklist.Controls.Add(this.txtBlacklistInput);
            this.tabBlacklist.Controls.Add(this.lblInputTip);
            this.tabBlacklist.Controls.Add(this.lstBlacklist);
            this.tabBlacklist.Location = new System.Drawing.Point(4, 26);
            this.tabBlacklist.Name = "tabBlacklist";
            this.tabBlacklist.Padding = new System.Windows.Forms.Padding(3);
            this.tabBlacklist.Size = new System.Drawing.Size(376, 270);
            this.tabBlacklist.TabIndex = 1;
            this.tabBlacklist.Text = "黑名单";
            this.tabBlacklist.UseVisualStyleBackColor = true;
            //
            // btnRemoveBlacklist
            //
            this.btnRemoveBlacklist.Location = new System.Drawing.Point(290, 60);
            this.btnRemoveBlacklist.Name = "btnRemoveBlacklist";
            this.btnRemoveBlacklist.Size = new System.Drawing.Size(75, 23);
            this.btnRemoveBlacklist.TabIndex = 4;
            this.btnRemoveBlacklist.Text = "移除";
            this.btnRemoveBlacklist.UseVisualStyleBackColor = true;
            this.btnRemoveBlacklist.Click += new System.EventHandler(this.btnRemoveBlacklist_Click);
            //
            // btnAddBlacklist
            //
            this.btnAddBlacklist.Location = new System.Drawing.Point(290, 30);
            this.btnAddBlacklist.Name = "btnAddBlacklist";
            this.btnAddBlacklist.Size = new System.Drawing.Size(75, 23);
            this.btnAddBlacklist.TabIndex = 3;
            this.btnAddBlacklist.Text = "添加";
            this.btnAddBlacklist.UseVisualStyleBackColor = true;
            this.btnAddBlacklist.Click += new System.EventHandler(this.btnAddBlacklist_Click);
            //
            // txtBlacklistInput
            //
            this.txtBlacklistInput.Location = new System.Drawing.Point(10, 30);
            this.txtBlacklistInput.Name = "txtBlacklistInput";
            this.txtBlacklistInput.Size = new System.Drawing.Size(270, 23);
            this.txtBlacklistInput.TabIndex = 2;
            //
            // lblInputTip
            //
            this.lblInputTip.AutoSize = true;
            this.lblInputTip.Location = new System.Drawing.Point(10, 10);
            this.lblInputTip.Name = "lblInputTip";
            this.lblInputTip.Size = new System.Drawing.Size(96, 17);
            this.lblInputTip.TabIndex = 1;
            this.lblInputTip.Text = "输入程序名";
            //
            // lstBlacklist
            //
            this.lstBlacklist.FormattingEnabled = true;
            this.lstBlacklist.ItemHeight = 17;
            this.lstBlacklist.Location = new System.Drawing.Point(10, 60);
            this.lstBlacklist.Name = "lstBlacklist";
            this.lstBlacklist.Size = new System.Drawing.Size(270, 174);
            this.lstBlacklist.TabIndex = 0;
            //
            // tabLinked
            //
            this.tabLinked.Controls.Add(this.btnRemoveLinked);
            this.tabLinked.Controls.Add(this.btnAddLinked);
            this.tabLinked.Controls.Add(this.txtLinkedApps);
            this.tabLinked.Controls.Add(this.lblLinkedAppsInput);
            this.tabLinked.Controls.Add(this.txtMainApp);
            this.tabLinked.Controls.Add(this.lblMainAppInput);
            this.tabLinked.Controls.Add(this.lstLinkedApps);
            this.tabLinked.Location = new System.Drawing.Point(4, 26);
            this.tabLinked.Name = "tabLinked";
            this.tabLinked.Padding = new System.Windows.Forms.Padding(3);
            this.tabLinked.Size = new System.Drawing.Size(376, 270);
            this.tabLinked.TabIndex = 2;
            this.tabLinked.Text = "关联程序";
            this.tabLinked.UseVisualStyleBackColor = true;
            //
            // btnRemoveLinked
            //
            this.btnRemoveLinked.Location = new System.Drawing.Point(290, 120);
            this.btnRemoveLinked.Name = "btnRemoveLinked";
            this.btnRemoveLinked.Size = new System.Drawing.Size(75, 23);
            this.btnRemoveLinked.TabIndex = 6;
            this.btnRemoveLinked.Text = "移除";
            this.btnRemoveLinked.UseVisualStyleBackColor = true;
            this.btnRemoveLinked.Click += new System.EventHandler(this.btnRemoveLinked_Click);
            //
            // btnAddLinked
            //
            this.btnAddLinked.Location = new System.Drawing.Point(290, 80);
            this.btnAddLinked.Name = "btnAddLinked";
            this.btnAddLinked.Size = new System.Drawing.Size(75, 23);
            this.btnAddLinked.TabIndex = 5;
            this.btnAddLinked.Text = "添加";
            this.btnAddLinked.UseVisualStyleBackColor = true;
            this.btnAddLinked.Click += new System.EventHandler(this.btnAddLinked_Click);
            //
            // txtLinkedApps
            //
            this.txtLinkedApps.Location = new System.Drawing.Point(10, 80);
            this.txtLinkedApps.Name = "txtLinkedApps";
            this.txtLinkedApps.Size = new System.Drawing.Size(270, 23);
            this.txtLinkedApps.TabIndex = 4;
            //
            // lblLinkedAppsInput
            //
            this.lblLinkedAppsInput.AutoSize = true;
            this.lblLinkedAppsInput.Location = new System.Drawing.Point(10, 60);
            this.lblLinkedAppsInput.Name = "lblLinkedAppsInput";
            this.lblLinkedAppsInput.Size = new System.Drawing.Size(56, 17);
            this.lblLinkedAppsInput.TabIndex = 3;
            this.lblLinkedAppsInput.Text = "关联程序";
            //
            // txtMainApp
            //
            this.txtMainApp.Location = new System.Drawing.Point(10, 30);
            this.txtMainApp.Name = "txtMainApp";
            this.txtMainApp.Size = new System.Drawing.Size(270, 23);
            this.txtMainApp.TabIndex = 2;
            //
            // lblMainAppInput
            //
            this.lblMainAppInput.AutoSize = true;
            this.lblMainAppInput.Location = new System.Drawing.Point(10, 10);
            this.lblMainAppInput.Name = "lblMainAppInput";
            this.lblMainAppInput.Size = new System.Drawing.Size(44, 17);
            this.lblMainAppInput.TabIndex = 1;
            this.lblMainAppInput.Text = "主程序";
            //
            // lstLinkedApps
            //
            this.lstLinkedApps.FormattingEnabled = true;
            this.lstLinkedApps.ItemHeight = 17;
            this.lstLinkedApps.Location = new System.Drawing.Point(10, 120);
            this.lstLinkedApps.Name = "lstLinkedApps";
            this.lstLinkedApps.Size = new System.Drawing.Size(270, 123);
            this.lstLinkedApps.TabIndex = 0;
            //
            // btnSave
            //
            this.btnSave.Location = new System.Drawing.Point(140, 335);
            this.btnSave.Name = "btnSave";
            this.btnSave.Size = new System.Drawing.Size(100, 30);
            this.btnSave.TabIndex = 1;
            this.btnSave.Text = "保存";
            this.btnSave.UseVisualStyleBackColor = true;
            this.btnSave.Click += new System.EventHandler(this.btnSave_Click);
            //
            // SettingsForm
            //
            this.AutoScaleDimensions = new System.Drawing.SizeF(7F, 17F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(384, 380);
            this.Controls.Add(this.btnSave);
            this.Controls.Add(this.tabControl1);
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.Name = "SettingsForm";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
            this.Text = "设置";
            this.tabControl1.ResumeLayout(false);
            this.tabGeneral.ResumeLayout(false);
            this.tabGeneral.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numThrottleCpu)).EndInit();
            this.tabBlacklist.ResumeLayout(false);
            this.tabBlacklist.PerformLayout();
            this.tabLinked.ResumeLayout(false);
            this.tabLinked.PerformLayout();
            this.ResumeLayout(false);
        }

        private System.Windows.Forms.TabControl tabControl1;
        private System.Windows.Forms.TabPage tabGeneral;
        private System.Windows.Forms.TabPage tabBlacklist;
        private System.Windows.Forms.TabPage tabLinked;
        private System.Windows.Forms.Label lblLanguage;
        private System.Windows.Forms.ComboBox cmbLanguage;
        private System.Windows.Forms.Label lblHotkey;
        private System.Windows.Forms.TextBox txtHotkey;
        private System.Windows.Forms.ListBox lstBlacklist;
        private System.Windows.Forms.Button btnRemoveBlacklist;
        private System.Windows.Forms.Button btnAddBlacklist;
        private System.Windows.Forms.TextBox txtBlacklistInput;
        private System.Windows.Forms.Label lblInputTip;
        private System.Windows.Forms.Button btnSave;

        private System.Windows.Forms.Label lblMainAppInput;
        private System.Windows.Forms.TextBox txtMainApp;
        private System.Windows.Forms.Label lblLinkedAppsInput;
        private System.Windows.Forms.TextBox txtLinkedApps;
        private System.Windows.Forms.Button btnAddLinked;
        private System.Windows.Forms.Button btnRemoveLinked;
        private System.Windows.Forms.ListBox lstLinkedApps;

        private System.Windows.Forms.Label lblDefaultFreezeType;
        private System.Windows.Forms.ComboBox cmbDefaultFreezeType;
        private System.Windows.Forms.Label lblThrottleCpu;
        private System.Windows.Forms.NumericUpDown numThrottleCpu;
    }
}
