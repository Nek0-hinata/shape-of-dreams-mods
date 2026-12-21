using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsSaveManager.Core;
using ShapeOfDreamsSaveManager.Patches;
using ShapeOfDreamsSaveManager.Recovery;

namespace ShapeOfDreamsSaveManager.UI
{
    internal sealed class SettingsToolsView
    {
        private readonly ShapeOfDreamsSaveManager _owner;
        private readonly SaveManagerWindow _window;
        private readonly List<LocalizedBinding> _bindings;

        private TMP_Text _autoStatusText;
        private UI_Toggle _stageToggle;
        private TMP_InputField _runLimitInput;
        private UI_Toggle _timedToggle;
        private TMP_InputField _intervalInput;
        private TMP_InputField _backupLimitInput;
        private UI_Toggle _closeAfterToggle;
        private UI_Toggle _partialPartyToggle;
        private Button _saveAutoNowBtn;
        private Button _clearRunBtn;
        private Button _clearAllBtn;

        private TMP_Text _healthText;
        private TMP_Text _storageText;

        private bool _syncing;
        private bool _dirty;

        internal SettingsToolsView(ShapeOfDreamsSaveManager owner, SaveManagerWindow window, List<LocalizedBinding> bindings)
        {
            _owner = owner;
            _window = window;
            _bindings = bindings;
        }

        internal bool IsDirty
        {
            get { return _dirty; }
        }

        internal void ClearDirty()
        {
            _dirty = false;
        }

        internal void ClearReferences()
        {
            _autoStatusText = null;
            _healthText = null;
            _storageText = null;
        }

        internal void BuildAutoSaveTab(Transform parent)
        {
            _autoStatusText = NativeUiHelpers.AddText(parent, null, null, false, 34f);
            NativeUiHelpers.ConfigureCompactText(_autoStatusText, false);
            DewGUI.SetExpandWidth(_autoStatusText, true);

            NativeUiHelpers.AddLabel(parent, _bindings, "ui.autosave.heading_stage", 34f);
            _stageToggle = AddToggleRow(parent, "ui.autosave.stage_toggle");
            _runLimitInput = AddIntRow(parent, "ui.autosave.run_limit", 3);

            NativeUiHelpers.AddLabel(parent, _bindings, "ui.autosave.heading_timed", 34f);
            _timedToggle = AddToggleRow(parent, "ui.autosave.timed_toggle");
            _intervalInput = AddIntRow(parent, "ui.autosave.interval", 3);

            NativeUiHelpers.AddLabel(parent, _bindings, "ui.autosave.heading_safety", 34f);
            _backupLimitInput = AddIntRow(parent, "ui.autosave.backup_limit", 2);
            _closeAfterToggle = AddToggleRow(parent, "ui.autosave.close_after");
            _partialPartyToggle = AddToggleRow(parent, "ui.autosave.allow_partial");

            HorizontalLayoutGroup actions = NativeUiHelpers.CreateRow(parent, "AutoActions", 52f, 12f);
            _saveAutoNowBtn = NativeUiHelpers.AddButton(actions.transform, _bindings, "ui.action.save_auto_now", 0f, 46f);
            DewGUI.SetExpandWidth(_saveAutoNowBtn, 1f);
            _saveAutoNowBtn.onClick.AddListener(delegate
            {
                string name = I18n.F("status.forced_default_name", DateTime.Now.ToString("MM-dd HH:mm"));
                _owner.Capture.CaptureMidRun(name, "Auto", SaveReason.Forced);
            });

            _clearRunBtn = NativeUiHelpers.AddButton(actions.transform, _bindings, "ui.action.clear_run_auto", 0f, 46f);
            DewGUI.SetExpandWidth(_clearRunBtn, 1f);
            _clearRunBtn.onClick.AddListener(ConfirmClearRunAuto);

            _clearAllBtn = NativeUiHelpers.AddButton(actions.transform, _bindings, "ui.action.clear_all_auto", 0f, 46f);
            DewGUI.SetExpandWidth(_clearAllBtn, 1f);
            _clearAllBtn.onClick.AddListener(ConfirmClearAllAuto);
        }

        internal void BuildToolsTab(Transform parent)
        {
            NativeUiHelpers.AddLabel(parent, _bindings, "ui.tools.heading_health", 34f);
            _healthText = NativeUiHelpers.AddText(parent, null, null, false, 150f);
            NativeUiHelpers.ConfigureWrappedText(_healthText, 17f, 22f);
            _healthText.alignment = TextAlignmentOptions.TopLeft;
            DewGUI.SetExpandWidth(_healthText, true);

            _storageText = NativeUiHelpers.AddText(parent, null, null, false, 78f);
            NativeUiHelpers.ConfigureWrappedText(_storageText, 16f, 21f);
            _storageText.alignment = TextAlignmentOptions.TopLeft;
            DewGUI.SetExpandWidth(_storageText, true);

            NativeUiHelpers.AddLabel(parent, _bindings, "ui.tools.heading_transfer", 34f);
            HorizontalLayoutGroup transferRow = NativeUiHelpers.CreateRow(parent, "TransferRow", 50f, 12f);
            Button importDtzBtn = NativeUiHelpers.AddButton(transferRow.transform, _bindings, "ui.action.import_dtz", 0f, 46f);
            DewGUI.SetExpandWidth(importDtzBtn, 1f);
            importDtzBtn.onClick.AddListener(ShowImportDialog);

            NativeUiHelpers.AddLabel(parent, _bindings, "ui.tools.heading_recovery", 34f);
            HorizontalLayoutGroup maintRow = NativeUiHelpers.CreateRow(parent, "MaintRow", 50f, 12f);
            Button reloadModsBtn = NativeUiHelpers.AddButton(maintRow.transform, _bindings, "ui.action.reload_mods", 0f, 46f);
            DewGUI.SetExpandWidth(reloadModsBtn, 1f);
            reloadModsBtn.onClick.AddListener(ConfirmReloadMods);
        }

        internal void LoadSettingsIntoControls()
        {
            if (_stageToggle == null) return;
            ManagerConfig cfg = _owner.Store.ConfigSnapshot;
            _syncing = true;
            try
            {
                _stageToggle.isChecked = cfg.AutoSaveOnStageAdvance;
                _runLimitInput.text = cfg.AutoSaveLimitPerRun.ToString();
                _timedToggle.isChecked = cfg.TimedAutoSaveEnabled;
                _intervalInput.text = cfg.TimedAutoSaveIntervalMinutes.ToString();
                _backupLimitInput.text = cfg.BackupLimit.ToString();
                _closeAfterToggle.isChecked = cfg.CloseWindowAfterRestore;
                _partialPartyToggle.isChecked = cfg.AllowPartialPartyRestore;
                _dirty = false;
                RefreshLocalization();
            }
            finally
            {
                _syncing = false;
            }
            UpdateApplyButton();
        }

        internal void ApplySettingsFromControls()
        {
            int runLimit;
            int interval;
            int backupLimit;
            if (!int.TryParse(_runLimitInput.text, out runLimit) ||
                !int.TryParse(_intervalInput.text, out interval) ||
                !int.TryParse(_backupLimitInput.text, out backupLimit))
            {
                _owner.SetStatus(I18n.FromKey("err.invalid_number"));
                return;
            }

            ManagerConfig cfg = _owner.Store.ConfigSnapshot;
            cfg.AutoSaveOnStageAdvance = _stageToggle.isChecked;
            cfg.AutoSaveLimitPerRun = runLimit;
            cfg.TimedAutoSaveEnabled = _timedToggle.isChecked;
            cfg.TimedAutoSaveIntervalMinutes = interval;
            cfg.BackupLimit = backupLimit;
            cfg.CloseWindowAfterRestore = _closeAfterToggle.isChecked;
            cfg.AllowPartialPartyRestore = _partialPartyToggle.isChecked;
            cfg.Normalize();
            _owner.Store.SaveConfig(cfg);
            _owner.Capture.ResetTimer();

            LoadSettingsIntoControls();
            _owner.SetStatus(I18n.FromKey("status.settings_applied"));
        }

        internal void RefreshLocalization()
        {
            UpdateToggleText(_stageToggle);
            UpdateToggleText(_timedToggle);
            UpdateToggleText(_closeAfterToggle);
            UpdateToggleText(_partialPartyToggle);
        }

        internal void UpdateApplyButton()
        {
            _window.SetApplyInteractable(_dirty);
        }

        internal void RefreshAutoSaveTab()
        {
            bool isRunHost = SessionRecoveryService.IsActiveRunHost();
            bool idle = !_owner.Recovery.IsBusy;
            if (_saveAutoNowBtn != null) _saveAutoNowBtn.interactable = isRunHost && idle;
            if (_clearRunBtn != null) _clearRunBtn.interactable = isRunHost && idle;
            if (_clearAllBtn != null) _clearAllBtn.interactable = idle;
            UpdateAutoSaveStatusText();
        }

        internal void UpdateAutoSaveStatusText()
        {
            if (_autoStatusText == null) return;
            ManagerConfig cfg = _owner.Store.ConfigSnapshot;
            bool isRunHost = SessionRecoveryService.IsActiveRunHost();
            if (!cfg.TimedAutoSaveEnabled)
            {
                _autoStatusText.text = I18n.T("ui.autosave.status_off");
            }
            else if (!isRunHost)
            {
                _autoStatusText.text = I18n.T("ui.autosave.status_wait");
            }
            else
            {
                string runId = GameManager.softInstance == null ? "" : (GameManager.softInstance.runId ?? "");
                int count = _owner.Store.CountAutoSavesForRun(runId);
                string countdown = I18n.FormatCountdown(_owner.Capture.TimedRemainingSeconds);
                _autoStatusText.text = I18n.F("ui.autosave.status_on", count, cfg.AutoSaveLimitPerRun, countdown);
            }
        }

        internal void RefreshToolsTab()
        {
            if (_healthText != null)
            {
                StringBuilder sb = new StringBuilder(256);
                sb.AppendLine(I18n.T("ui.tools.recovery_mode"));
                IList<CapabilityStatus> caps = _owner.Patches.Capabilities;
                for (int i = 0; i < caps.Count; i++)
                {
                    CapabilityStatus c = caps[i];
                    string state = I18n.T(c.IsHealthy ? "ui.tools.health_ok" : "ui.tools.health_fail");
                    string detail = string.IsNullOrEmpty(c.ErrorSummary) ? "" : (" (" + c.ErrorSummary + ")");
                    sb.AppendLine(I18n.F("ui.tools.health_line", I18n.T(c.Key), state, detail));
                }
                _healthText.text = sb.ToString();
            }

            if (_storageText != null)
            {
                string dir = string.IsNullOrEmpty(_owner.Store.RootDirectory) ? "-" : _owner.Store.RootDirectory;
                string diskKb = Math.Round(_owner.Store.TotalDiskBytes / 1024.0, 1).ToString("0.0");
                _storageText.text =
                    I18n.F("ui.tools.storage_dir", dir) + "\n" +
                    I18n.F("ui.tools.storage_summary", _owner.Store.SlotCount, _owner.Store.BackupCount, diskKb, _owner.Store.PendingWrites);
            }
        }

        private UI_Toggle AddToggleRow(Transform parent, string labelKey)
        {
            HorizontalLayoutGroup row = NativeUiHelpers.CreateRow(parent, labelKey, 46f, 12f);
            TMP_Text label = NativeUiHelpers.AddText(row.transform, _bindings, labelKey, false, 0f);
            DewGUI.SetExpandWidth(label, true);
            UI_Toggle toggle = NativeUiHelpers.AddToggleButton(row.transform, null, null, 130f, 40f);
            toggle.onIsCheckedChanged.AddListener(delegate
            {
                if (_syncing) return;
                UpdateToggleText(toggle);
                _dirty = true;
                UpdateApplyButton();
            });
            return toggle;
        }

        private TMP_InputField AddIntRow(Transform parent, string labelKey, int maxLen)
        {
            HorizontalLayoutGroup row = NativeUiHelpers.CreateRow(parent, labelKey, 46f, 12f);
            TMP_Text label = NativeUiHelpers.AddText(row.transform, _bindings, labelKey, false, 0f);
            DewGUI.SetExpandWidth(label, true);
            TMP_InputField input = NativeUiHelpers.AddInput(row.transform, null, null, 130f, 40f, true, maxLen);
            input.onValueChanged.AddListener(delegate
            {
                if (_syncing) return;
                _dirty = true;
                UpdateApplyButton();
            });
            return input;
        }

        private static void UpdateToggleText(UI_Toggle toggle)
        {
            if (toggle == null) return;
            NativeUiHelpers.SetAllTexts(toggle.gameObject, I18n.T(toggle.isChecked ? "ui.label.on" : "ui.label.off"));
        }

        private void ConfirmClearRunAuto()
        {
            string runId = GameManager.softInstance == null ? "" : (GameManager.softInstance.runId ?? "");
            if (string.IsNullOrEmpty(runId)) return;
            _window.ShowConfirmation(
                I18n.FromKey("dialog.clear_run.title"),
                I18n.FromKey("dialog.clear_run.body"),
                I18n.FromKey("dialog.clear_run.confirm"),
                delegate
                {
                    int removed = _owner.Store.ClearAutoSaves(runId);
                    _owner.SetStatus(I18n.FromKey("status.cleared_run", removed));
                });
        }

        private void ConfirmClearAllAuto()
        {
            _window.ShowConfirmation(
                I18n.FromKey("dialog.clear_all.title"),
                I18n.FromKey("dialog.clear_all.body"),
                I18n.FromKey("dialog.clear_all.confirm"),
                delegate
                {
                    int removed = _owner.Store.ClearAutoSaves(null);
                    _owner.SetStatus(I18n.FromKey("status.cleared_all", removed));
                });
        }

        private void ConfirmReloadMods()
        {
            _window.ShowConfirmation(
                I18n.FromKey("dialog.reload_mods.title"),
                I18n.FromKey("dialog.reload_mods.body"),
                I18n.FromKey("dialog.reload_mods.confirm"),
                _owner.ReloadAllMods);
        }

        private void ShowImportDialog()
        {
            _window.ShowInputDialog(
                I18n.FromKey("dialog.import_dtz.title"),
                "ui.placeholder.path",
                "",
                I18n.FromKey("dialog.import_dtz.confirm"),
                delegate(string path)
                {
                    try
                    {
                        SlotRecord imported = _owner.Store.ImportArchiveFile(path);
                        _owner.SetStatus(I18n.FromKey("status.imported", imported.Name));
                    }
                    catch (Exception ex)
                    {
                        _owner.SetStatus(I18n.FromKey("err.import_failed", ex.Message));
                    }
                });
        }
    }
}
