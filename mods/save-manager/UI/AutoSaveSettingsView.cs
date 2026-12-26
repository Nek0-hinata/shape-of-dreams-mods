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
        private static readonly int[] ThresholdPresets = new int[] { 0, 50, 67, 100 };

        private readonly ShapeOfDreamsSaveManager _owner;
        private readonly SaveManagerWindow _window;
        private readonly List<LocalizedBinding> _bindings;

        private UiScrollView _scroll;
        private Image _telemetryDot;
        private TMP_Text _autoStatusText;
        private UiButton _saveAutoNowBtn;

        // Mode & Cross-Play Safety
        private UiSwitch _activeRecoverySwitch;

        // Wipe Recovery & Vote settings
        private UiButton _previewWipeBtn;
        private UiButton _wipeModeOffBtn;
        private UiButton _wipeModeVoteBtn;
        private UiButton _wipeModeAutoBtn;
        private WipeRecoveryMode _selectedWipeMode = WipeRecoveryMode.Vote;
        private UiStepper _wipeCountdownStepper;
        private UiStepper _wipeAutoDelayStepper;
        private UiButton[] _thresholdPresetBtns;
        private UiStepper _wipeThresholdStepper;
        private UiButton _wipeTargetLatestBtn;
        private UiButton _wipeTargetStageBtn;
        private WipeSavePreference _selectedWipeTarget = WipeSavePreference.LatestAny;
        private UiSwitch _wipeMusicSwitch;
        private UiSwitch _wipeSfxSwitch;

        // Core auto-save settings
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
            _scroll = null;
            _telemetryDot = null;
            _autoStatusText = null;
            _saveAutoNowBtn = null;
            _activeRecoverySwitch = null;
            _previewWipeBtn = null;
            _wipeModeOffBtn = null;
            _wipeModeVoteBtn = null;
            _wipeModeAutoBtn = null;
            _wipeCountdownStepper = null;
            _wipeAutoDelayStepper = null;
            _thresholdPresetBtns = null;
            _wipeThresholdStepper = null;
            _wipeTargetLatestBtn = null;
            _wipeTargetStageBtn = null;
            _wipeMusicSwitch = null;
            _wipeSfxSwitch = null;
            _stageSwitch = null;
            _runLimitStepper = null;
            _timedSwitch = null;
            _intervalStepper = null;
            _backupLimitStepper = null;
            _closeAfterSwitch = null;
            _partialPartySwitch = null;
            _clearRunBtn = null;
            _clearAllBtn = null;
            _unsavedBadge = null;
            _discardBtn = null;
            _applyBtn = null;
        }

        internal void Build(Transform parent)
        {
            BuildTelemetryBanner(parent);

            _scroll = UiPrimitives.CreateScrollView(parent, "AutoSaveScroll", 10f, 0, 6, 0, 4);

            // Card 0: Unified Zero-[MOD] Default & Cross-Play Safety Mode
            VerticalLayoutGroup modeCard = CreateSectionCard(_scroll.Content, "ModeSafetyCard", "ui.autosave.heading_mode");
            _activeRecoverySwitch = AddSwitchRow(modeCard.transform, "ui.autosave.active_recovery_toggle", "ui.autosave.active_recovery_desc");

            // Card 1 (Flagship v2.1): Wipe Recovery & Vote
            BuildWipeRecoveryCard(_scroll.Content);

            // Card 2: Progress & Retention
            VerticalLayoutGroup stageCard = CreateSectionCard(_scroll.Content, "StageCard", "ui.autosave.heading_stage");
            _stageSwitch = AddSwitchRow(stageCard.transform, "ui.autosave.stage_toggle", "ui.autosave.stage_desc");
            UiPrimitives.CreateDivider(stageCard.transform, "Div1", 1f);
            _runLimitStepper = AddStepperRow(stageCard.transform, "ui.autosave.run_limit", "ui.autosave.run_limit_desc", 1, 200, 5, 3);

            // Card 3: Timed Backup Fallback
            VerticalLayoutGroup timedCard = CreateSectionCard(_scroll.Content, "TimedCard", "ui.autosave.heading_timed");
            _timedSwitch = AddSwitchRow(timedCard.transform, "ui.autosave.timed_toggle", "ui.autosave.timed_desc");
            UiPrimitives.CreateDivider(timedCard.transform, "Div2", 1f);
            _intervalStepper = AddStepperRow(timedCard.transform, "ui.autosave.interval", "ui.autosave.interval_desc", 1, 120, 1, 3);

            // Card 4: Safety & Restore
            VerticalLayoutGroup safetyCard = CreateSectionCard(_scroll.Content, "SafetyCard", "ui.autosave.heading_safety");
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
                if (_activeRecoverySwitch != null) _activeRecoverySwitch.SetChecked(cfg.EnableActiveRecovery, false);
                _selectedWipeMode = cfg.WipeMode;
                UpdateWipeModeButtons();
                _wipeCountdownStepper.SetValueWithoutNotify(cfg.WipeCountdownSeconds);
                _wipeAutoDelayStepper.SetValueWithoutNotify(cfg.WipeAutoDelaySeconds);
                _wipeThresholdStepper.SetValueWithoutNotify(cfg.WipeVoteThresholdPercent);
                UpdateThresholdPresetSelection(cfg.WipeVoteThresholdPercent);
                _selectedWipeTarget = cfg.WipeTargetPreference;
                UpdateWipeTargetButtons();
                _wipeMusicSwitch.SetChecked(cfg.WipePlayMusic, false);
                _wipeSfxSwitch.SetChecked(cfg.WipePlaySfx, false);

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
            int wipeCountdown;
            int wipeAutoDelay;
            int wipeThreshold;
            if (!_runLimitStepper.TryGetValue(out runLimit) ||
                !_intervalStepper.TryGetValue(out interval) ||
                !_backupLimitStepper.TryGetValue(out backupLimit) ||
                !_wipeCountdownStepper.TryGetValue(out wipeCountdown) ||
                !_wipeAutoDelayStepper.TryGetValue(out wipeAutoDelay) ||
                !_wipeThresholdStepper.TryGetValue(out wipeThreshold))
            {
                _owner.SetStatus(I18n.FromKey("err.invalid_number"));
                return;
            }

            ManagerConfig cfg = _owner.Store.ConfigSnapshot;
            bool prevActive = cfg.EnableActiveRecovery;
            cfg.EnableActiveRecovery = _activeRecoverySwitch != null && _activeRecoverySwitch.IsChecked;
            cfg.WipeMode = _selectedWipeMode;
            cfg.WipeCountdownSeconds = wipeCountdown;
            cfg.WipeAutoDelaySeconds = wipeAutoDelay;
            cfg.WipeVoteThresholdPercent = wipeThreshold;
            cfg.WipeTargetPreference = _selectedWipeTarget;
            cfg.WipePlayMusic = _wipeMusicSwitch.IsChecked;
            cfg.WipePlaySfx = _wipeSfxSwitch.IsChecked;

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

            bool modeChanged = prevActive != cfg.EnableActiveRecovery;
            _owner.SyncGameplayAlteringState(modeChanged);

            LoadSettingsIntoControls();
            if (!modeChanged)
            {
                _owner.SetStatus(I18n.FromKey("status.settings_applied"));
            }
        }

        internal void RefreshLocalization()
        {
            if (_activeRecoverySwitch != null) _activeRecoverySwitch.RefreshLocalization();
            if (_wipeMusicSwitch != null) _wipeMusicSwitch.RefreshLocalization();
            if (_wipeSfxSwitch != null) _wipeSfxSwitch.RefreshLocalization();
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
            bool activeMode = _owner.IsActiveRecoveryEnabled;
            if (_saveAutoNowBtn != null) _saveAutoNowBtn.SetInteractable(isRunHost && activeMode && idle);
            if (_previewWipeBtn != null) _previewWipeBtn.SetInteractable(idle && _owner.WipeRecovery != null);
            if (_clearRunBtn != null) _clearRunBtn.SetInteractable(isRunHost && idle);
            if (_clearAllBtn != null) _clearAllBtn.SetInteractable(idle);
            if (!_dirty && _activeRecoverySwitch != null && _activeRecoverySwitch.IsChecked != activeMode)
            {
                _syncing = true;
                try { _activeRecoverySwitch.SetChecked(activeMode, false); }
                finally { _syncing = false; }
            }
            UpdateStatusText();
            UpdateDirtyControls();
        }

        internal void ResetScrollToTop()
        {
            if (_scroll != null && _scroll.Scroll != null && _scroll.Scroll.gameObject.activeInHierarchy)
            {
                Canvas.ForceUpdateCanvases();
                _scroll.Scroll.verticalNormalizedPosition = 1f;
            }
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

        private void BuildWipeRecoveryCard(Transform parent)
        {
            VerticalLayoutGroup card = UiPrimitives.CreateCard(
                parent,
                "WipeRecoveryCard",
                UiTheme.CardBg,
                UiTheme.WithAlpha(UiTheme.AccentCyan, 0.45f),
                UiTheme.Rounded12,
                UiTheme.Border12,
                18,
                12,
                7f);

            // Header row with Preview button
            HorizontalLayoutGroup hdr = UiPrimitives.CreateRow(card.transform, "WipeCardHeader", 34f, 12f, TextAnchor.MiddleLeft);

            Image emblem = UiPrimitives.CreatePanel(hdr.transform, "WipeEmblem", UiTheme.AccentCyan, UiTheme.IconStarDiamond, false);
            emblem.preserveAspect = true;
            UiPrimitives.SetLayout(emblem.gameObject, 18f, 18f, 0f, 18f, 18f, 0f);

            TextMeshProUGUI heading = UiPrimitives.CreateText(
                hdr.transform, "Heading", "", UiTheme.HeadingBoldFont, 15.5f, UiTheme.AccentCyan, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.BindLocalized(_bindings, heading, "ui.autosave.heading_wipe");
            UiPrimitives.SetLayout(heading.gameObject, 140f, -1f, 1f, 24f, 24f, 0f);

            _previewWipeBtn = UiPrimitives.CreateFittedButton(
                hdr.transform, "Btn_PreviewWipe", _bindings, "ui.autosave.wipe_preview", UiButtonStyle.Secondary, 32f, 13f, 14, OnPreviewWipeClicked);
            Image playIcon = UiPrimitives.CreatePanel(_previewWipeBtn.Root.transform, "PlayIcon", UiTheme.AccentCyan, UiTheme.IconPlay, false);
            playIcon.preserveAspect = true;
            playIcon.transform.SetAsFirstSibling();
            UiPrimitives.SetLayout(playIcon.gameObject, 14f, 14f, 0f, 14f, 14f, 0f);

            UiPrimitives.CreateDivider(card.transform, "WipeHeadingDiv", 1f);

            // Row 1: Mode segmented chips
            HorizontalLayoutGroup modeRow = UiPrimitives.CreateRow(card.transform, "WipeModeRow", 42f, 16f, TextAnchor.MiddleLeft);
            BuildRowLabels(modeRow.transform, "ui.autosave.wipe_mode", "ui.autosave.wipe_mode_desc");
            HorizontalLayoutGroup modeChips = UiPrimitives.CreateRow(modeRow.transform, "WipeModeChips", 34f, 6f, TextAnchor.MiddleRight);
            UiPrimitives.SetLayout(modeChips.gameObject, -1f, -1f, 0f, 34f, 34f, 0f);
            _wipeModeOffBtn = UiPrimitives.CreateFittedButton(
                modeChips.transform, "Btn_WipeModeOff", _bindings, "ui.autosave.wipe_mode_off", UiButtonStyle.Chip, 32f, 13f, 14, delegate
                {
                    SelectWipeMode(WipeRecoveryMode.Off);
                });
            _wipeModeVoteBtn = UiPrimitives.CreateFittedButton(
                modeChips.transform, "Btn_WipeModeVote", _bindings, "ui.autosave.wipe_mode_vote", UiButtonStyle.Chip, 32f, 13f, 14, delegate
                {
                    SelectWipeMode(WipeRecoveryMode.Vote);
                });
            _wipeModeAutoBtn = UiPrimitives.CreateFittedButton(
                modeChips.transform, "Btn_WipeModeAuto", _bindings, "ui.autosave.wipe_mode_auto", UiButtonStyle.Chip, 32f, 13f, 14, delegate
                {
                    SelectWipeMode(WipeRecoveryMode.AutoRollback);
                });

            UiPrimitives.CreateDivider(card.transform, "WipeDiv1", 1f);

            // Row 2: Vote countdown seconds (5..30)
            _wipeCountdownStepper = AddStepperRow(
                card.transform,
                "ui.autosave.wipe_countdown",
                "ui.autosave.wipe_countdown_desc",
                WipeVoteSession.MinCountdownSeconds,
                WipeVoteSession.MaxCountdownSeconds,
                1,
                2);

            UiPrimitives.CreateDivider(card.transform, "WipeDiv2", 1f);

            // Row 3: Auto-rollback delay seconds (0..10)
            _wipeAutoDelayStepper = AddStepperRow(
                card.transform,
                "ui.autosave.wipe_auto_delay",
                "ui.autosave.wipe_auto_delay_desc",
                WipeVoteSession.MinAutoDelaySeconds,
                WipeVoteSession.MaxAutoDelaySeconds,
                1,
                2);

            UiPrimitives.CreateDivider(card.transform, "WipeDiv3", 1f);

            // Row 4: Vote pass threshold presets + exact stepper (0..100%)
            HorizontalLayoutGroup threshRow = UiPrimitives.CreateRow(card.transform, "WipeThresholdRow", 42f, 12f, TextAnchor.MiddleLeft);
            BuildRowLabels(threshRow.transform, "ui.autosave.wipe_threshold", "ui.autosave.wipe_threshold_desc");

            HorizontalLayoutGroup threshRight = UiPrimitives.CreateRow(threshRow.transform, "WipeThresholdControls", 36f, 6f, TextAnchor.MiddleRight);
            UiPrimitives.SetLayout(threshRight.gameObject, -1f, -1f, 0f, 36f, 36f, 0f);

            string[] presetKeys = new string[]
            {
                "ui.autosave.wipe_preset_any",
                "ui.autosave.wipe_preset_half",
                "ui.autosave.wipe_preset_maj",
                "ui.autosave.wipe_preset_all"
            };
            string[] presetNames = new string[]
            {
                "Btn_WipeThresh0",
                "Btn_WipeThresh50",
                "Btn_WipeThresh67",
                "Btn_WipeThresh100"
            };
            _thresholdPresetBtns = new UiButton[ThresholdPresets.Length];
            for (int i = 0; i < ThresholdPresets.Length; i++)
            {
                int val = ThresholdPresets[i];
                _thresholdPresetBtns[i] = UiPrimitives.CreateFittedButton(
                    threshRight.transform, presetNames[i], _bindings, presetKeys[i], UiButtonStyle.Chip, 30f, 12.5f, 10, delegate
                    {
                        if (_wipeThresholdStepper != null)
                        {
                            _wipeThresholdStepper.SetValueWithoutNotify(val);
                        }
                        UpdateThresholdPresetSelection(val);
                        if (!_syncing) MarkDirty();
                    });
            }

            _wipeThresholdStepper = UiPrimitives.CreateStepper(
                threshRight.transform,
                "Stepper_WipeThreshold",
                WipeVoteSession.MinThresholdPercent,
                WipeVoteSession.MaxThresholdPercent,
                5,
                3,
                delegate
                {
                    int cur;
                    if (_wipeThresholdStepper.TryGetValue(out cur))
                    {
                        UpdateThresholdPresetSelection(cur);
                    }
                    else
                    {
                        UpdateThresholdPresetSelection(-1);
                    }
                    if (!_syncing) MarkDirty();
                });

            UiPrimitives.CreateDivider(card.transform, "WipeDiv4", 1f);

            // Row 5: Target save preference chips
            HorizontalLayoutGroup targetRow = UiPrimitives.CreateRow(card.transform, "WipeTargetRow", 42f, 16f, TextAnchor.MiddleLeft);
            BuildRowLabels(targetRow.transform, "ui.autosave.wipe_target", "ui.autosave.wipe_target_desc");
            HorizontalLayoutGroup targetChips = UiPrimitives.CreateRow(targetRow.transform, "WipeTargetChips", 34f, 6f, TextAnchor.MiddleRight);
            UiPrimitives.SetLayout(targetChips.gameObject, -1f, -1f, 0f, 34f, 34f, 0f);
            _wipeTargetLatestBtn = UiPrimitives.CreateFittedButton(
                targetChips.transform, "Btn_WipeTargetLatest", _bindings, "ui.autosave.wipe_target_latest", UiButtonStyle.Chip, 32f, 13f, 14, delegate
                {
                    SelectWipeTarget(WipeSavePreference.LatestAny);
                });
            _wipeTargetStageBtn = UiPrimitives.CreateFittedButton(
                targetChips.transform, "Btn_WipeTargetStage", _bindings, "ui.autosave.wipe_target_stage", UiButtonStyle.Chip, 32f, 13f, 14, delegate
                {
                    SelectWipeTarget(WipeSavePreference.PreferStageEntry);
                });

            UiPrimitives.CreateDivider(card.transform, "WipeDiv5", 1f);

            // Row 6: Countdown Background Music toggle
            _wipeMusicSwitch = AddSwitchRow(card.transform, "ui.autosave.wipe_music", "ui.autosave.wipe_music_desc");

            UiPrimitives.CreateDivider(card.transform, "WipeDiv6", 1f);

            // Row 7: Countdown & Vote Confirmation SFX toggle
            _wipeSfxSwitch = AddSwitchRow(card.transform, "ui.autosave.wipe_sfx", "ui.autosave.wipe_sfx_desc");
        }

        private void OnPreviewWipeClicked()
        {
            if (_owner == null || _owner.WipeRecovery == null) return;
            if (_dirty)
            {
                ApplySettingsFromControls();
                if (_dirty) return;
            }
            _owner.WipeRecovery.StartSettingsPreview();
        }

        private void SelectWipeMode(WipeRecoveryMode mode)
        {
            if (_selectedWipeMode == mode) return;
            _selectedWipeMode = mode;
            if (mode != WipeRecoveryMode.Off && _activeRecoverySwitch != null && !_activeRecoverySwitch.IsChecked)
            {
                _activeRecoverySwitch.SetChecked(true, false);
            }
            UpdateWipeModeButtons();
            if (!_syncing) MarkDirty();
        }

        private void UpdateWipeModeButtons()
        {
            if (_wipeModeOffBtn != null) _wipeModeOffBtn.SetSelected(_selectedWipeMode == WipeRecoveryMode.Off);
            if (_wipeModeVoteBtn != null) _wipeModeVoteBtn.SetSelected(_selectedWipeMode == WipeRecoveryMode.Vote);
            if (_wipeModeAutoBtn != null) _wipeModeAutoBtn.SetSelected(_selectedWipeMode == WipeRecoveryMode.AutoRollback);
        }

        private void SelectWipeTarget(WipeSavePreference pref)
        {
            if (_selectedWipeTarget == pref) return;
            _selectedWipeTarget = pref;
            UpdateWipeTargetButtons();
            if (!_syncing) MarkDirty();
        }

        private void UpdateWipeTargetButtons()
        {
            if (_wipeTargetLatestBtn != null) _wipeTargetLatestBtn.SetSelected(_selectedWipeTarget == WipeSavePreference.LatestAny);
            if (_wipeTargetStageBtn != null) _wipeTargetStageBtn.SetSelected(_selectedWipeTarget == WipeSavePreference.PreferStageEntry);
        }

        private void UpdateThresholdPresetSelection(int value)
        {
            if (_thresholdPresetBtns == null) return;
            for (int i = 0; i < _thresholdPresetBtns.Length && i < ThresholdPresets.Length; i++)
            {
                if (_thresholdPresetBtns[i] != null)
                {
                    _thresholdPresetBtns[i].SetSelected(value == ThresholdPresets[i]);
                }
            }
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
            HorizontalLayoutGroup row = UiPrimitives.CreateRow(parent, titleKey, 42f, 16f, TextAnchor.MiddleLeft);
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
            HorizontalLayoutGroup row = UiPrimitives.CreateRow(parent, titleKey, 42f, 16f, TextAnchor.MiddleLeft);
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
            UiPrimitives.SetLayout(col.gameObject, 180f, -1f, 1f, 39f, 39f, 0f);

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
