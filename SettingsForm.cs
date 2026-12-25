using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace WinTombstone
{
    public partial class SettingsForm : Form
    {
        private readonly AppSettings _draft;
        private readonly Func<AppSettings, bool> _apply;
        private int _tempModifier;
        private int _tempKey;


        public SettingsForm(AppSettings settings, Func<AppSettings, bool> apply)
        {
            InitializeComponent();
            FormStyle.BindMotion(this, settings);
            _draft = settings.CopyPreferences();
            _apply = apply;
            _children.Checked = _draft.FreezeChildProcesses;
            _clear.Checked = !_draft.BlurScreenshots;
            _blurred.Checked = _draft.BlurScreenshots;
            _animations.Checked = _draft.EnableAnimations;
            _children.Text = Localization.Get("ChildOption");
            btnCancel.Text = Localization.Get("Cancel");
            _tempModifier = _draft.HotkeyModifier;
            _tempKey = _draft.HotkeyKey;

            cmbLanguage.Items.Add("CN");
            cmbLanguage.Items.Add("EN");
            cmbLanguage.SelectedItem = Localization.CurrentLanguage;

            UpdateHotkeyDisplay();
            RefreshBlacklist();
            RefreshLinkedApps();

            ApplyLocalization();
        }

        private void ApplyLocalization()
        {
            this.Text = Localization.Get("SetTitle");

            tabGeneral.Text = Localization.Get("TabGeneral");
            tabAppearance.Text = Localization.Get("TabAppearance");
            _previewLabel.Text = Localization.Get("PreviewLabel");
            _clear.Text = Localization.Get("ClearPreview");
            _clearHint.Text = Localization.Get("ClearHint");
            _blurred.Text = Localization.Get("BlurredPreview");
            _blurredHint.Text = Localization.Get("BlurredHint");
            _animations.Text = Localization.Get("WindowAnimations");
            _motionHint.Text = Localization.Get("MotionHint");
            tabBlacklist.Text = Localization.Get("TabBlacklist");
            tabLinked.Text = Localization.Get("TabLinked");

            lblLanguage.Text = Localization.Get("LblLang");
            lblHotkey.Text = Localization.Get("LblHotkey");
            btnSave.Text = Localization.Get("BtnSave");
            lblInputTip.Text = Localization.Get("LblBlacklistInput");
            lblMainAppInput.Text = Localization.Get("LblMainAppInput");
            lblLinkedAppsInput.Text = Localization.Get("LblLinkedAppsInput");
            btnAddBlacklist.Text = btnAddLinked.Text = Localization.Get("BtnAdd");
            btnRemoveBlacklist.Text = btnRemoveLinked.Text = Localization.Get("BtnRemove");
        }

        private void UpdateHotkeyDisplay()
        {
            string mod = "";
            if ((_tempModifier & 1) != 0) mod += "Alt + ";
            if ((_tempModifier & 2) != 0) mod += "Ctrl + ";
            if ((_tempModifier & 4) != 0) mod += "Shift + ";

            Keys k = (Keys)_tempKey;
            txtHotkey.Text = mod + (k == Keys.Oemtilde ? "~" : k.ToString());
        }

        private void txtHotkey_KeyDown(object? sender, KeyEventArgs e)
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

        private void RefreshBlacklist()
        {
            lstBlacklist.Items.Clear();
            foreach (var item in CoreManager.SystemBlacklist.Order(StringComparer.OrdinalIgnoreCase))
            {
                lstBlacklist.Items.Add($"[System] {item}");
            }
            foreach (var item in _draft.Blacklist)
            {
                lstBlacklist.Items.Add(item);
            }
        }

        private void btnAddBlacklist_Click(object? sender, EventArgs e)
        {
            string name = Path.GetFileName(txtBlacklistInput.Text.Trim()).ToLowerInvariant();
            if (string.IsNullOrEmpty(name)) return;
            if (!name.EndsWith(".exe")) name += ".exe";

            if (CoreManager.SystemBlacklist.Contains(name) || _draft.Blacklist.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                MessageBox.Show(Localization.Get("MsgExists"));
                return;
            }

            _draft.Blacklist.Add(name);
            txtBlacklistInput.Clear();
            RefreshBlacklist();
        }

        private void btnRemoveBlacklist_Click(object? sender, EventArgs e)
        {
            if (lstBlacklist.SelectedItem == null) return;
            string item = (string)lstBlacklist.SelectedItem;

            if (item.StartsWith("[System]"))
            {
                MessageBox.Show(Localization.Get("MsgProtected"));
                return;
            }

            _draft.Blacklist.Remove(item);
            RefreshBlacklist();
        }

        private void RefreshLinkedApps()
        {
            lstLinkedApps.Items.Clear();
            if (_draft.LinkedApps == null) return;

            foreach (var kvp in _draft.LinkedApps)
            {
                string linkedStr = string.Join(", ", kvp.Value);
                lstLinkedApps.Items.Add($"{kvp.Key} => {linkedStr}");
            }
        }

        private void btnAddLinked_Click(object? sender, EventArgs e)
        {
            string mainApp = Path.GetFileName(txtMainApp.Text.Trim()).ToLowerInvariant();
            string linkedAppsRaw = txtLinkedApps.Text.Trim();

            if (string.IsNullOrEmpty(mainApp) || string.IsNullOrEmpty(linkedAppsRaw))
            {
                MessageBox.Show(Localization.Get("MsgInvalidInput"));
                return;
            }

            if (!mainApp.EndsWith(".exe")) mainApp += ".exe";

            if (_draft.LinkedApps.ContainsKey(mainApp))
            {
                var result = MessageBox.Show(Localization.Get("Overwrite"), Text, MessageBoxButtons.YesNo);
                if (result == DialogResult.No) return;
            }

            var list = linkedAppsRaw.Split(new[] { ',', '，', ';' }, StringSplitOptions.RemoveEmptyEntries)
                                    .Select(x => Path.GetFileName(x.Trim()).ToLowerInvariant())
                                    .Where(x => !string.IsNullOrEmpty(x))
                                    .Select(x => x.EndsWith(".exe") ? x : x + ".exe")
                                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            if (list.Count > 0)
            {
                _draft.LinkedApps[mainApp] = list;
                txtMainApp.Clear();
                txtLinkedApps.Clear();
                RefreshLinkedApps();
            }
        }

        private void btnRemoveLinked_Click(object? sender, EventArgs e)
        {
            if (lstLinkedApps.SelectedItem == null) return;
            string selected = (string)lstLinkedApps.SelectedItem;
            string mainKey = selected.Split(new[] { " => " }, StringSplitOptions.None)[0].Trim();

            if (_draft.LinkedApps.ContainsKey(mainKey))
            {
                _draft.LinkedApps.Remove(mainKey);
                RefreshLinkedApps();
            }
        }

        private void btnSave_Click(object? sender, EventArgs e)
        {
            _draft.Language = (string?)cmbLanguage.SelectedItem ?? "CN";
            _draft.HotkeyModifier = _tempModifier;
            _draft.HotkeyKey = _tempKey;
            _draft.FreezeChildProcesses = _children.Checked;
            _draft.BlurScreenshots = _blurred.Checked;
            _draft.EnableAnimations = _animations.Checked;
            if (!_apply(_draft)) return;
            DialogResult = DialogResult.OK;
        }
    }
}
