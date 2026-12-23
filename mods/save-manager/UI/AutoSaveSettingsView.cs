using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsSaveManager.Core;
using ShapeOfDreamsSaveManager.Recovery;

namespace ShapeOfDreamsSaveManager.UI
{
    internal sealed class AutoSaveSettingsView
    {
        private readonly ShapeOfDreamsSaveManager _owner;
        private readonly SaveManagerWindow _window;
        private readonly List<LocalizedBinding> _bindings;

        private Image _telemetryDot;
        private TMP_Text _autoStatusText;
        private UiButton _saveAutoNowBtn;

        private UiSwitch _stageSwitch;
        private UiStepper _runLimitStepper;
        private UiSwitch _timedSwitch;
        private UiStepper _intervalStepper;
        private UiStepper _backupLimitStepper;
        private UiSwitch _closeAfterSwitch;
        private UiSwitch _partialPartySwitch;

        private UiButton _clearRunBtn;
        private UiButton _clearAllBtn;
        private UiBadge _unsavedBadge;
        private UiButton _discardBtn;
        private UiButton _applyBtn;

        private bool _syncing;
        private bool _dirty;

        internal AutoSaveSettingsView(ShapeOfDreamsSaveManager owner, SaveManagerWindow window, List<LocalizedBinding> bindings)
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
            UpdateDirtyControls();
        }

        internal void ClearReferences()
        {
            _telemetryDot = null;
            _autoStatusText = null;
            _stageSwitch = null;
            _timedSwitch = null;
            _closeAfterSwitch = null;
            _partialPartySwitch = null;
        }

        internal void Build(Transform parent)
        {
            BuildTelemetryBanner(parent);

            UiScrollView scroll = UiPrimitives.CreateScrollView(parent, "AutoSaveScroll", 10f, 0, 4, 0, 2);

            // Card 1: Progress & Retention
            VerticalLayoutGroup stageCard = CreateSectionCard(scroll.Content, "StageCard", "ui.autosave.heading_stage");
            _stageSwitch = AddSwitchRow(stageCard.transform, "ui.autosave.stage_toggle", "ui.autosave.stage_desc");
            UiPrimitives.CreateDivider(stageCard.transform, "Div1", 1f);
            _runLimitStepper = AddStepperRow(stageCard.transform, "ui.autosave.run_limit", "ui.autosave.run_limit_desc", 1, 200, 5, 3);

            // Card 2: Timed Backup Fallback
            VerticalLayoutGroup timedCard = CreateSectionCard(scroll.Content, "TimedCard", "ui.autosave.heading_timed");
            _timedSwitch = AddSwitchRow(timedCard.transform, "ui.autosave.timed_toggle", "ui.autosave.timed_desc");
            UiPrimitives.CreateDivider(timedCard.transform, "Div2", 1f);
            _intervalStepper = AddStepperRow(timedCard.transform, "ui.autosave.interval", "ui.autosave.interval_desc", 1, 120, 1, 3);

            // Card 3: Safety & Restore
            VerticalLayoutGroup safetyCard = CreateSectionCard(scroll.Content, "SafetyCard", "ui.autosave.heading_safety");
            _backupLimitStepper = AddStepperRow(safetyCard.transform, "ui.autosave.backup_limit", "ui.autosave.backup_limit_desc", 1, 50, 1, 2);
            UiPrimitives.CreateDivider(safetyCard.transform, "Div3", 1f);
            _closeAfterSwitch = AddSwitchRow(safetyCard.transform, "ui.autosave.close_after", "ui.autosave.close_after_desc");
            UiPrimitives.CreateDivider(safetyCard.transform, "Div4", 1f);
            _partialPartySwitch = AddSwitchRow(safetyCard.transform, "ui.autosave.allow_partial", "ui.autosave.allow_partial_desc");

            BuildBottomBar(parent);
        }

        internal void LoadSettingsIntoControls()
        {
            if (_stageSwitch == null) return;
            ManagerConfig cfg = _owner.Store.ConfigSnapshot;
            _syncing = true;
            try
            {
                _stageSwitch.SetChecked(cfg.AutoSaveOnStageAdvance, false);
                _runLimitStepper.SetValueWithoutNotify(cfg.AutoSaveLimitPerRun);
                _timedSwitch.SetChecked(cfg.TimedAutoSaveEnabled, false);
                _intervalStepper.SetValueWithoutNotify(cfg.TimedAutoSaveIntervalMinutes);
                _backupLimitStepper.SetValueWithoutNotify(cfg.BackupLimit);
                _closeAfterSwitch.SetChecked(cfg.CloseWindowAfterRestore, false);
                _partialPartySwitch.SetChecked(cfg.AllowPartialPartyRestore, false);
                _dirty = false;
            }
            finally
            {
                _syncing = false;
            }
            UpdateDirtyControls();
        }

        internal void ApplySettingsFromControls()
        {
            int runLimit;
            int interval;
            int backupLimit;
            if (!_runLimitStepper.TryGetValue(out runLimit) ||
                !_intervalStepper.TryGetValue(out interval) ||
                !_backupLimitStepper.TryGetValue(out backupLimit))
            {
                _owner.SetStatus(I18n.FromKey("err.invalid_number"));
                return;
            }

            ManagerConfig cfg = _owner.Store.ConfigSnapshot;
            cfg.AutoSaveOnStageAdvance = _stageSwitch.IsChecked;
            cfg.AutoSaveLimitPerRun = runLimit;
            cfg.TimedAutoSaveEnabled = _timedSwitch.IsChecked;
            cfg.TimedAutoSaveIntervalMinutes = interval;
            cfg.BackupLimit = backupLimit;
            cfg.CloseWindowAfterRestore = _closeAfterSwitch.IsChecked;
            cfg.AllowPartialPartyRestore = _partialPartySwitch.IsChecked;
            cfg.Normalize();
            _owner.Store.SaveConfig(cfg);
            _owner.Capture.ResetTimer();

            LoadSettingsIntoControls();
            _owner.SetStatus(I18n.FromKey("status.settings_applied"));
        }

        internal void RefreshLocalization()
        {
            if (_stageSwitch != null) _stageSwitch.RefreshLocalization();
            if (_timedSwitch != null) _timedSwitch.RefreshLocalization();
            if (_closeAfterSwitch != null) _closeAfterSwitch.RefreshLocalization();
            if (_partialPartySwitch != null) _partialPartySwitch.RefreshLocalization();
            if (_unsavedBadge != null)
            {
                _unsavedBadge.Set(
                    I18n.T("ui.autosave.unsaved_badge"),
                    UiTheme.WithAlpha(UiTheme.AccentAmber, 0.16f),
                    UiTheme.WithAlpha(UiTheme.AccentAmber, 0.55f),
                    UiTheme.AccentAmber);
            }
        }

        internal void Refresh()
        {
            bool isRunHost = SessionRecoveryService.IsActiveRunHost();
            bool idle = !_owner.Recovery.IsBusy;
            if (_saveAutoNowBtn != null) _saveAutoNowBtn.SetInteractable(isRunHost && idle);
            if (_clearRunBtn != null) _clearRunBtn.SetInteractable(isRunHost && idle);
            if (_clearAllBtn != null) _clearAllBtn.SetInteractable(idle);
            UpdateStatusText();
            UpdateDirtyControls();
        }

        internal void UpdateStatusText()
        {
            if (_autoStatusText == null) return;
            ManagerConfig cfg = _owner.Store.ConfigSnapshot;
            bool isRunHost = SessionRecoveryService.IsActiveRunHost();

            if (!cfg.TimedAutoSaveEnabled)
            {
                if (_telemetryDot != null) _telemetryDot.color = cfg.AutoSaveOnStageAdvance ? UiTheme.AccentCyan : UiTheme.AccentSlate;
                _autoStatusText.text = I18n.T("ui.autosave.status_off");
            }
            else if (!isRunHost)
            {
                if (_telemetryDot != null) _telemetryDot.color = UiTheme.AccentAmber;
                _autoStatusText.text = I18n.T("ui.autosave.status_wait");
            }
            else
            {
                if (_telemetryDot != null) _telemetryDot.color = UiTheme.AccentEmerald;
                string runId = GameManager.softInstance == null ? "" : (GameManager.softInstance.runId ?? "");
                int count = _owner.Store.CountAutoSavesForRun(runId);
                string countdown = I18n.FormatCountdown(_owner.Capture.TimedRemainingSeconds);
                _autoStatusText.text = I18n.F("ui.autosave.status_on", count, cfg.AutoSaveLimitPerRun, countdown);
            }
        }

        private void BuildTelemetryBanner(Transform parent)
        {
            Image banner = UiPrimitives.CreatePanel(parent, "AutoSaveTelemetry", UiTheme.CardBg, UiTheme.Rounded12, true);
            UiPrimitives.AddBorderOverlay(banner.transform, UiTheme.Border12, UiTheme.SecondaryBorder);
            UiPrimitives.SetLayout(banner.gameObject, -1f, -1f, 1f, 64f, 64f, 0f);

            HorizontalLayoutGroup row = banner.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(18, 16, 12, 12);
            row.spacing = 12f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;

            _telemetryDot = UiPrimitives.CreateDot(banner.transform, "StatusDot", 10f, UiTheme.AccentCyan);

            _autoStatusText = UiPrimitives.CreateText(
                banner.transform, "AutoStatus", "", UiTheme.HeadingFont, 15.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.SetLayout(_autoStatusText.gameObject, 120f, -1f, 1f, 26f, 26f, 0f);

            _saveAutoNowBtn = UiPrimitives.CreateFittedButton(
                banner.transform, "Btn_SaveAutoNow", _bindings, "ui.action.save_auto_now", UiButtonStyle.Primary, 38f, 14f, 18, delegate
                {
                    string name = I18n.F("status.forced_default_name", DateTime.Now.ToString("MM-dd HH:mm"));
                    _owner.Capture.CaptureMidRun(name, "Auto", SaveReason.Forced);
                });
        }

        private VerticalLayoutGroup CreateSectionCard(Transform parent, string name, string headingKey)
        {
            VerticalLayoutGroup card = UiPrimitives.CreateCard(
                parent, name, UiTheme.CardBg, UiTheme.CardBorder, UiTheme.Rounded12, UiTheme.Border12, 18, 12, 8f);

            TextMeshProUGUI heading = UiPrimitives.CreateText(
                card.transform, "Heading", "", UiTheme.HeadingBoldFont, 15f, UiTheme.AccentCyan, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.BindLocalized(_bindings, heading, headingKey);
            UiPrimitives.SetLayout(heading.gameObject, -1f, -1f, 1f, 22f, 22f, 0f);

            UiPrimitives.CreateDivider(card.transform, "HeadingDiv", 1f);
            return card;
        }

        private UiSwitch AddSwitchRow(Transform parent, string titleKey, string descKey)
        {
            HorizontalLayoutGroup row = UiPrimitives.CreateRow(parent, titleKey, 44f, 16f, TextAnchor.MiddleLeft);
            BuildRowLabels(row.transform, titleKey, descKey);
            UiSwitch sw = UiPrimitives.CreateSwitch(row.transform, "Switch_" + titleKey, delegate
            {
                if (_syncing) return;
                MarkDirty();
            });
            return sw;
        }

        private UiStepper AddStepperRow(Transform parent, string titleKey, string descKey, int minVal, int maxVal, int step, int maxDigits)
        {
            HorizontalLayoutGroup row = UiPrimitives.CreateRow(parent, titleKey, 44f, 16f, TextAnchor.MiddleLeft);
            BuildRowLabels(row.transform, titleKey, descKey);
            UiStepper stepper = UiPrimitives.CreateStepper(row.transform, "Stepper_" + titleKey, minVal, maxVal, step, maxDigits, delegate
            {
                if (_syncing) return;
                MarkDirty();
            });
            return stepper;
        }

        private void BuildRowLabels(Transform parent, string titleKey, string descKey)
        {
            VerticalLayoutGroup col = UiPrimitives.CreateColumn(parent, "Labels", 1f);
            UiPrimitives.SetLayout(col.gameObject, 180f, -1f, 1f, 40f, 40f, 0f);

            TextMeshProUGUI title = UiPrimitives.CreateText(
                col.transform, "Title", "", UiTheme.BodyFont, 14.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
            title.fontStyle = FontStyles.Bold;
            UiPrimitives.BindLocalized(_bindings, title, titleKey);
            UiPrimitives.SetLayout(title.gameObject, -1f, -1f, 1f, 21f, 21f, 0f);

            TextMeshProUGUI desc = UiPrimitives.CreateText(
                col.transform, "Desc", "", UiTheme.BodyFont, 12.5f, UiTheme.TextMuted, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.BindLocalized(_bindings, desc, descKey);
            UiPrimitives.SetLayout(desc.gameObject, -1f, -1f, 1f, 17f, 17f, 0f);
        }

        private void BuildBottomBar(Transform parent)
        {
            UiPrimitives.CreateDivider(parent, "BottomDiv", 1f);

            HorizontalLayoutGroup bar = UiPrimitives.CreateRow(parent, "AutoSaveBottomBar", 46f, 10f, TextAnchor.MiddleLeft);

            _clearRunBtn = UiPrimitives.CreateFittedButton(
                bar.transform, "Btn_ClearRunAuto", _bindings, "ui.action.clear_run_auto", UiButtonStyle.Secondary, 40f, 14f, 16, ConfirmClearRunAuto);
            _clearAllBtn = UiPrimitives.CreateFittedButton(
                bar.transform, "Btn_ClearAllAuto", _bindings, "ui.action.clear_all_auto", UiButtonStyle.Danger, 40f, 14f, 16, ConfirmClearAllAuto);

            GameObject spacer = new GameObject("Spacer", typeof(RectTransform));
            spacer.transform.SetParent(bar.transform, false);
            UiPrimitives.SetLayout(spacer, 0f, -1f, 1f, 1f, 1f, 0f);

            _unsavedBadge = UiPrimitives.CreateBadge(bar.transform, "UnsavedBadge", 12f, 10, 4);
            _unsavedBadge.SetVisible(false);

            _discardBtn = UiPrimitives.CreateFittedButton(
                bar.transform, "Btn_DiscardSettings", _bindings, "ui.action.discard", UiButtonStyle.Ghost, 40f, 14f, 14, LoadSettingsIntoControls);
            _discardBtn.SetVisible(false);

            _applyBtn = UiPrimitives.CreateFittedButton(
                bar.transform, "Btn_ApplySettings", _bindings, "ui.apply", UiButtonStyle.Primary, 40f, 14.5f, 20, ApplySettingsFromControls);
        }

        private void MarkDirty()
        {
            _dirty = true;
            UpdateDirtyControls();
        }

        private void UpdateDirtyControls()
        {
            if (_unsavedBadge != null) _unsavedBadge.SetVisible(_dirty);
            if (_discardBtn != null) _discardBtn.SetVisible(_dirty);
            if (_applyBtn != null)
            {
                _applyBtn.SetInteractable(_dirty);
                _applyBtn.SetStyle(_dirty ? UiButtonStyle.Primary : UiButtonStyle.Secondary);
            }
            _window.SetAutoSaveDirtyIndicator(_dirty);
        }

        private void ConfirmClearRunAuto()
        {
            string runId = GameManager.softInstance == null ? "" : (GameManager.softInstance.runId ?? "");
            if (string.IsNullOrEmpty(runId)) return;
            _window.ShowConfirmation(
                I18n.FromKey("dialog.clear_run.title"),
                I18n.FromKey("dialog.clear_run.body"),
                I18n.FromKey("dialog.clear_run.confirm"),
                true,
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
                true,
                delegate
                {
                    int removed = _owner.Store.ClearAutoSaves(null);
                    _owner.SetStatus(I18n.FromKey("status.cleared_all", removed));
                });
        }
    }
}
