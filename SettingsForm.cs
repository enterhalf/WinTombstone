using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace WinTombstone
{
    public partial class SettingsForm : Form
    {
        private readonly CoreManager _core;
        private int _tempModifier;
        private int _tempKey;

        public bool LanguageChanged { get; private set; } = false;

        public SettingsForm(CoreManager core)
        {
            InitializeComponent();
            _core = core;

            // 初始化数据
            _tempModifier = _core.Settings.HotkeyModifier;
            _tempKey = _core.Settings.HotkeyKey;

            // 语言
            cmbLanguage.Items.Add("CN");
            cmbLanguage.Items.Add("EN");
            cmbLanguage.SelectedItem = Localization.CurrentLanguage;

            // 快捷键显示
            UpdateHotkeyDisplay();

            // 刷新列表
            RefreshBlacklist();
            RefreshLinkedApps();

            ApplyLocalization();
        }

        private void ApplyLocalization()
        {
            this.Text = Localization.Get("SetTitle");

            // Tabs
            tabGeneral.Text = Localization.Get("TabGeneral");
            tabBlacklist.Text = Localization.Get("TabBlacklist");
            tabLinked.Text = Localization.Get("TabLinked");

            // General
            lblLanguage.Text = Localization.Get("LblLang");
            lblHotkey.Text = Localization.Get("LblHotkey");
            btnSave.Text = Localization.Get("BtnSave");

            // Blacklist
            lblInputTip.Text = Localization.Get("LblBlacklistInput");
            btnAddBlacklist.Text = Localization.Get("BtnAdd");
            btnRemoveBlacklist.Text = Localization.Get("BtnRemove");

            // Linked Apps
            lblMainAppInput.Text = Localization.Get("LblMainAppInput");
            lblLinkedAppsInput.Text = Localization.Get("LblLinkedAppsInput");
            btnAddLinked.Text = Localization.Get("BtnAdd");
            btnRemoveLinked.Text = Localization.Get("BtnRemove");
        }

        private void UpdateHotkeyDisplay()
        {
            string mod = "";
            if ((_tempModifier & 1) != 0) mod += "Alt + ";
            if ((_tempModifier & 2) != 0) mod += "Ctrl + ";
            if ((_tempModifier & 4) != 0) mod += "Shift + ";

            Keys k = (Keys)_tempKey;
            txtHotkey.Text = mod + k.ToString();
        }

        private void txtHotkey_KeyDown(object sender, KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.Menu) return;

            int mods = 0;
            if (e.Alt) mods += 1;
            if (e.Control) mods += 2;
            if (e.Shift) mods += 4;

            if (mods == 0) return;

            _tempModifier = mods;
            _tempKey = (int)e.KeyCode;
            UpdateHotkeyDisplay();
        }

        // ================= BLACKLIST LOGIC =================

        private void RefreshBlacklist()
        {
            lstBlacklist.Items.Clear();
            foreach (var item in CoreManager.SystemBlacklist)
            {
                lstBlacklist.Items.Add($"[System] {item}");
            }
            foreach (var item in _core.Settings.Blacklist)
            {
                lstBlacklist.Items.Add(item);
            }
        }

        private void btnAddBlacklist_Click(object sender, EventArgs e)
        {
            string name = txtBlacklistInput.Text.Trim().ToLower();
            if (string.IsNullOrEmpty(name)) return;
            if (!name.EndsWith(".exe")) name += ".exe";

            if (CoreManager.SystemBlacklist.Contains(name) || _core.Settings.Blacklist.Contains(name))
            {
                MessageBox.Show(Localization.Get("MsgExists"));
                return;
            }

            _core.Settings.Blacklist.Add(name);
            txtBlacklistInput.Clear();
            RefreshBlacklist();
        }

        private void btnRemoveBlacklist_Click(object sender, EventArgs e)
        {
            if (lstBlacklist.SelectedItem == null) return;
            string item = lstBlacklist.SelectedItem.ToString();

            if (item.StartsWith("[System]"))
            {
                MessageBox.Show(Localization.Get("MsgProtected"));
                return;
            }

            _core.Settings.Blacklist.Remove(item);
            RefreshBlacklist();
        }

        // ================= LINKED APPS LOGIC =================

        private void RefreshLinkedApps()
        {
            lstLinkedApps.Items.Clear();
            if (_core.Settings.LinkedApps == null) return;

            foreach (var kvp in _core.Settings.LinkedApps)
            {
                string linkedStr = string.Join(", ", kvp.Value);
                lstLinkedApps.Items.Add($"{kvp.Key} => {linkedStr}");
            }
        }

        private void btnAddLinked_Click(object sender, EventArgs e)
        {
            string mainApp = txtMainApp.Text.Trim().ToLower();
            string linkedAppsRaw = txtLinkedApps.Text.Trim();

            if (string.IsNullOrEmpty(mainApp) || string.IsNullOrEmpty(linkedAppsRaw))
            {
                MessageBox.Show(Localization.Get("MsgInvalidInput"));
                return;
            }

            if (!mainApp.EndsWith(".exe")) mainApp += ".exe";

            if (_core.Settings.LinkedApps.ContainsKey(mainApp))
            {
                var result = MessageBox.Show(Localization.Get("MsgExists") + " Overwrite?", "Confirm", MessageBoxButtons.YesNo);
                if (result == DialogResult.No) return;
            }

            // Parse linked apps
            var list = linkedAppsRaw.Split(new[] { ',', '，', ';' }, StringSplitOptions.RemoveEmptyEntries)
                                    .Select(x => x.Trim().ToLower())
                                    .Where(x => !string.IsNullOrEmpty(x))
                                    .Select(x => x.EndsWith(".exe") ? x : x + ".exe") // Ensure .exe
                                    .ToList();

            if (list.Count > 0)
            {
                _core.Settings.LinkedApps[mainApp] = list;
                txtMainApp.Clear();
                txtLinkedApps.Clear();
                RefreshLinkedApps();
            }
        }

        private void btnRemoveLinked_Click(object sender, EventArgs e)
        {
            if (lstLinkedApps.SelectedItem == null) return;

            // Format is "front.exe => back1.exe, back2.exe"
            string selected = lstLinkedApps.SelectedItem.ToString();
            string mainKey = selected.Split(new[] { " => " }, StringSplitOptions.None)[0].Trim();

            if (_core.Settings.LinkedApps.ContainsKey(mainKey))
            {
                _core.Settings.LinkedApps.Remove(mainKey);
                RefreshLinkedApps();
            }
        }

        // ================= SAVE & EXIT =================

        private void btnSave_Click(object sender, EventArgs e)
        {
            // 保存语言
            string newLang = cmbLanguage.SelectedItem.ToString();
            if (Localization.CurrentLanguage != newLang)
            {
                Localization.CurrentLanguage = newLang;
                LanguageChanged = true;
            }

            // 保存快捷键
            _core.Settings.HotkeyModifier = _tempModifier;
            _core.Settings.HotkeyKey = _tempKey;

            // 保存所有设置
            _core.SaveSettings();

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}