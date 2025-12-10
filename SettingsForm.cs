using System;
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

            // 黑名单
            RefreshBlacklist();

            ApplyLocalization();
        }

        private void ApplyLocalization()
        {
            this.Text = Localization.Get("SetTitle");
            tabGeneral.Text = Localization.Get("TabGeneral");
            tabBlacklist.Text = Localization.Get("TabBlacklist");
            lblLanguage.Text = Localization.Get("LblLang");
            lblHotkey.Text = Localization.Get("LblHotkey");
            lblInputTip.Text = Localization.Get("LblBlacklistInput");
            btnAddBlacklist.Text = Localization.Get("BtnAdd");
            btnRemoveBlacklist.Text = Localization.Get("BtnRemove");
            btnSave.Text = Localization.Get("BtnSave");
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
            e.SuppressKeyPress = true; // 阻止输入字符

            if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.Menu)
                return; // 只有修饰键不处理

            int mods = 0;
            if (e.Alt) mods += 1;
            if (e.Control) mods += 2;
            if (e.Shift) mods += 4;

            if (mods == 0) return; // 必须有修饰键

            _tempModifier = mods;
            _tempKey = (int)e.KeyCode;
            UpdateHotkeyDisplay();
        }

        private void RefreshBlacklist()
        {
            lstBlacklist.Items.Clear();
            // 先添加系统默认（显示为灰色或加星号）
            foreach (var item in CoreManager.SystemBlacklist)
            {
                lstBlacklist.Items.Add($"[System] {item}");
            }
            // 用户自定义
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

            // 保存（黑名单已经实时修改了List，这里统一写入磁盘）
            _core.SaveSettings();

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}