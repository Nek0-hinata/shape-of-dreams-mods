using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsSaveManager.Capture;
using ShapeOfDreamsSaveManager.Core;
using ShapeOfDreamsSaveManager.Recovery;

namespace ShapeOfDreamsSaveManager.UI
{
    internal sealed class SavesTabView
    {
        private sealed class RowBinding
        {
            internal Button Button;
            internal TMP_Text[] Texts;
            internal string SlotId;
            internal string RunGroupKey;
            internal bool IsGroupHeader;
        }

        private sealed class ListEntry
        {
            internal bool IsGroupHeader;
            internal string RunGroupKey;
            internal string HeaderText;
            internal SlotRecord Slot;
        }

        private readonly ShapeOfDreamsSaveManager _owner;
        private readonly SaveManagerWindow _window;
        private readonly List<LocalizedBinding> _bindings;
        private readonly List<RowBinding> _rows = new List<RowBinding>();
        private readonly HashSet<string> _collapsedRuns = new HashSet<string>(StringComparer.Ordinal);

        private TMP_Text _runStateText;
        private Button _quickSaveBtn;
        private Button _undoBtn;
        private Button _launchNowBtn;
        private Button _cancelRestoreBtn;
        private TMP_InputField _nameInput;
        private TMP_InputField _tagInput;
        private Button _createSaveBtn;
        private TMP_Dropdown _filterDropdown;
        private TMP_InputField _searchInput;
        private UI_Toggle _groupToggle;
        private Transform _listContent;
        private TMP_Text _emptyText;

        private TMP_Text _detailTitle;
        private TMP_Text _detailBody;
        private Button _playNowBtn;
        private Button _setContinueBtn;
        private Button _restoreBtn;
        private Button _protectBtn;
        private Button _renameBtn;
        private Button _exportBtn;
        private Button _deleteBtn;

        private string _selectedSlotId = "";
        private int _filterIndex;
        private bool _syncing;

        internal SavesTabView(ShapeOfDreamsSaveManager owner, SaveManagerWindow window, List<LocalizedBinding> bindings)
        {
            _owner = owner;
            _window = window;
            _bindings = bindings;
        }

        internal void ClearReferences()
        {
            _rows.Clear();
            _emptyText = null;
            _filterDropdown = null;
        }

        internal void Build(Transform parent)
        {
            _runStateText = NativeUiHelpers.AddText(parent, null, null, false, 30f);
            NativeUiHelpers.ConfigureCompactText(_runStateText, false);
            DewGUI.SetExpandWidth(_runStateText, true);

            HorizontalLayoutGroup topActions = NativeUiHelpers.CreateRow(parent, "TopActions", 48f, 10f);
            _quickSaveBtn = NativeUiHelpers.AddButton(topActions.transform, _bindings, "ui.action.quick_save", 165f, 44f);
            _quickSaveBtn.onClick.AddListener(delegate { _owner.QuickSave(); });
            _undoBtn = NativeUiHelpers.AddButton(topActions.transform, _bindings, "ui.action.undo_restore", 185f, 44f);
            _undoBtn.onClick.AddListener(ConfirmUndoLastRestore);
            Button refreshBtn = NativeUiHelpers.AddButton(topActions.transform, _bindings, "ui.action.refresh", 145f, 44f);
            refreshBtn.onClick.AddListener(delegate
            {
                _owner.Store.RebuildIndexFromDisk();
                _owner.SetStatus(I18n.FromKey("status.index_refreshed", _owner.Store.SlotCount));
            });

            _launchNowBtn = NativeUiHelpers.AddButton(topActions.transform, _bindings, "ui.action.launch_now", 165f, 44f);
            _launchNowBtn.onClick.AddListener(delegate { _owner.Recovery.ForceLaunchFromLobby(); });
            _cancelRestoreBtn = NativeUiHelpers.AddButton(topActions.transform, _bindings, "ui.action.cancel_restore", 155f, 44f);
            _cancelRestoreBtn.onClick.AddListener(delegate { _owner.Recovery.CancelPendingRestore(null); });

            HorizontalLayoutGroup createRow = NativeUiHelpers.CreateRow(parent, "CreateRow", 48f, 10f);
            _nameInput = NativeUiHelpers.AddInput(createRow.transform, _bindings, "ui.placeholder.name", 0f, 44f, false, 64);
            DewGUI.SetExpandWidth(_nameInput, 2f);
            _tagInput = NativeUiHelpers.AddInput(createRow.transform, _bindings, "ui.placeholder.tag", 180f, 44f, false, 24);
            _createSaveBtn = NativeUiHelpers.AddButton(createRow.transform, _bindings, "ui.action.create_save", 165f, 44f);
            _createSaveBtn.onClick.AddListener(delegate
            {
                if (_owner.CreateManualSave(_nameInput.text, _tagInput.text))
                {
                    _nameInput.text = "";
                    _tagInput.text = "";
                }
            });

            HorizontalLayoutGroup split = NativeUiHelpers.CreateRow(parent, "Split", 0f, 16f);
            split.childAlignment = TextAnchor.UpperLeft;
            split.childForceExpandHeight = true;
            DewGUI.SetExpandHeight(split, true);

            // Left column: filter + search + pooled save list
            VerticalLayoutGroup left = NativeUiHelpers.CreateColumn(split.transform, "ListPane", 8f);
            DewGUI.SetWidth(left, 650f);
            DewGUI.SetExpandHeight(left, true);

            HorizontalLayoutGroup filterRow = NativeUiHelpers.CreateRow(left.transform, "FilterRow", 44f, 8f);
            _filterDropdown = NativeUiHelpers.AddDropdown(filterRow.transform, 185f, 42f);
            _filterDropdown.onValueChanged.AddListener(delegate(int val)
            {
                if (!_syncing)
                {
                    _filterIndex = val;
                    _window.MarkDirty();
                }
            });
            _searchInput = NativeUiHelpers.AddInput(filterRow.transform, _bindings, "ui.placeholder.search", 0f, 42f, false, 64);
            DewGUI.SetExpandWidth(_searchInput, true);
            _searchInput.onValueChanged.AddListener(delegate { _window.MarkDirty(); });

            _groupToggle = NativeUiHelpers.AddToggleButton(filterRow.transform, _bindings, "ui.label.group_by_run", 150f, 42f);
            _groupToggle.isChecked = _owner.Store.ConfigSnapshot.GroupByRun;
            _groupToggle.onIsCheckedChanged.AddListener(delegate(bool on)
            {
                if (_syncing) return;
                ManagerConfig cfg = _owner.Store.ConfigSnapshot;
                cfg.GroupByRun = on;
                _owner.Store.SaveConfig(cfg);
                _window.MarkDirty();
            });

            ScrollRect listScroll;
            _listContent = NativeUiHelpers.CreateScrollContent(left.transform, "SaveList", out listScroll);

            // Right column: detail inspector + context actions
            VerticalLayoutGroup right = NativeUiHelpers.CreateColumn(split.transform, "DetailPane", 10f);
            DewGUI.SetExpandWidth(right, true);
            DewGUI.SetExpandHeight(right, true);

            _detailTitle = NativeUiHelpers.AddText(right.transform, null, null, true, 48f);
            NativeUiHelpers.ConfigureCompactText(_detailTitle, true);
            DewGUI.SetExpandWidth(_detailTitle, true);

            ScrollRect detailScroll;
            Transform detailContent = NativeUiHelpers.CreateScrollContent(right.transform, "DetailScroll", out detailScroll);
            _detailBody = NativeUiHelpers.AddText(detailContent, null, null, false, 0f);
            NativeUiHelpers.ConfigureWrappedText(_detailBody, 17f, 22f);
            _detailBody.alignment = TextAlignmentOptions.TopLeft;
            DewGUI.SetExpandWidth(_detailBody, true);
            ContentSizeFitter bodyFitter = _detailBody.gameObject.AddComponent<ContentSizeFitter>();
            bodyFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            HorizontalLayoutGroup primaryRow = NativeUiHelpers.CreateRow(right.transform, "PrimaryActions", 50f, 10f);
            _playNowBtn = NativeUiHelpers.AddButton(primaryRow.transform, _bindings, "ui.action.play_now", 0f, 46f);
            DewGUI.SetExpandWidth(_playNowBtn, 1f);
            _playNowBtn.onClick.AddListener(delegate { _owner.Recovery.LaunchFromTitle(GetSelectedSlot()); });

            _setContinueBtn = NativeUiHelpers.AddButton(primaryRow.transform, _bindings, "ui.action.set_continue", 0f, 46f);
            DewGUI.SetExpandWidth(_setContinueBtn, 1f);
            _setContinueBtn.onClick.AddListener(delegate { _owner.Recovery.SetAsContinue(GetSelectedSlot()); });

            _restoreBtn = NativeUiHelpers.AddButton(primaryRow.transform, _bindings, "ui.action.restore", 0f, 46f);
            DewGUI.SetExpandWidth(_restoreBtn, 1f);
            _restoreBtn.onClick.AddListener(ConfirmRestore);

            HorizontalLayoutGroup secondaryRow = NativeUiHelpers.CreateRow(right.transform, "SecondaryActions", 46f, 8f);
            _protectBtn = NativeUiHelpers.AddButton(secondaryRow.transform, null, null, 0f, 42f);
            DewGUI.SetExpandWidth(_protectBtn, 1f);
            _protectBtn.onClick.AddListener(ToggleProtectSelected);

            _renameBtn = NativeUiHelpers.AddButton(secondaryRow.transform, _bindings, "ui.action.rename", 0f, 42f);
            DewGUI.SetExpandWidth(_renameBtn, 1f);
            _renameBtn.onClick.AddListener(ShowRenameDialog);

            _exportBtn = NativeUiHelpers.AddButton(secondaryRow.transform, _bindings, "ui.action.export", 0f, 42f);
            DewGUI.SetExpandWidth(_exportBtn, 1f);
            _exportBtn.onClick.AddListener(ExportSelected);

            _deleteBtn = NativeUiHelpers.AddButton(secondaryRow.transform, _bindings, "ui.action.delete", 0f, 42f);
            DewGUI.SetExpandWidth(_deleteBtn, 1f);
            _deleteBtn.onClick.AddListener(ConfirmDeleteSelected);
        }

        internal void RefreshLocalization()
        {
            if (_filterDropdown == null) return;
            _syncing = true;
            try
            {
                _filterDropdown.options = new List<TMP_Dropdown.OptionData>
                {
                    new TMP_Dropdown.OptionData(I18n.T("ui.filter.all")),
                    new TMP_Dropdown.OptionData(I18n.T("ui.filter.current_run")),
                    new TMP_Dropdown.OptionData(I18n.T("ui.filter.stage_entry")),
                    new TMP_Dropdown.OptionData(I18n.T("ui.filter.manual_quick")),
                    new TMP_Dropdown.OptionData(I18n.T("ui.filter.protected")),
                    new TMP_Dropdown.OptionData(I18n.T("ui.filter.backups"))
                };
                _filterDropdown.value = Mathf.Clamp(_filterIndex, 0, _filterDropdown.options.Count - 1);
                _filterDropdown.RefreshShownValue();
            }
            finally
            {
                _syncing = false;
            }
        }

        internal void Refresh()
        {
            if (_listContent == null) return;

            bool isTitle = SessionRecoveryService.IsTitleScreen();
            bool isLobbyHost = SessionRecoveryService.IsLobbyHost();
            bool isRunHost = SessionRecoveryService.IsActiveRunHost();
            bool idle = !_owner.Recovery.IsBusy;
            bool waitingLobby = _owner.Recovery.IsWaitingInLobby;
            string currentRunId = isRunHost && GameManager.softInstance != null ? (GameManager.softInstance.runId ?? "") : "";
            ManagerConfig cfg = _owner.Store.ConfigSnapshot;

            if (waitingLobby)
            {
                _runStateText.text = I18n.F(
                    _owner.Recovery.State == SessionRecoveryState.WaitingManualLaunch
                        ? "status.waiting_manual_launch"
                        : "status.waiting_peers",
                    _owner.Recovery.WaitingReadyCount,
                    _owner.Recovery.WaitingExpectedCount);
            }
            else if (isRunHost)
            {
                int node = ZoneManager.softInstance == null ? 0 : ZoneManager.softInstance.currentNodeIndex + 1;
                int runAuto = _owner.Store.CountAutoSavesForRun(currentRunId);
                _runStateText.text = I18n.F("ui.run.active", node, runAuto, cfg.AutoSaveLimitPerRun);
            }
            else if (isLobbyHost)
            {
                _runStateText.text = I18n.T("ui.run.lobby_host");
            }
            else if (isTitle)
            {
                _runStateText.text = I18n.T("ui.run.idle");
            }
            else
            {
                _runStateText.text = I18n.T("ui.run.client");
            }

            _quickSaveBtn.interactable = isRunHost && idle;
            _createSaveBtn.interactable = isRunHost && idle;
            _undoBtn.interactable = _owner.Store.GetLastRestoreBackup() != null && idle && (isTitle || isLobbyHost || isRunHost);
            _launchNowBtn.gameObject.SetActive(waitingLobby && isLobbyHost);
            _cancelRestoreBtn.gameObject.SetActive(waitingLobby && isLobbyHost);

            _syncing = true;
            if (_groupToggle != null) _groupToggle.isChecked = cfg.GroupByRun;
            _syncing = false;

            List<SlotRecord> all = _owner.Store.GetSlotsSnapshot();
            string search = _searchInput == null ? "" : (_searchInput.text ?? "").Trim();
            List<SlotRecord> filtered = new List<SlotRecord>();
            for (int i = 0; i < all.Count; i++)
            {
                if (MatchesFilter(all[i], currentRunId, search)) filtered.Add(all[i]);
            }

            if (FindInList(filtered, _selectedSlotId) == null)
            {
                _selectedSlotId = filtered.Count > 0 ? filtered[0].Id : "";
            }

            List<ListEntry> entries = BuildListEntries(filtered, currentRunId, cfg.GroupByRun);
            RenderListRows(entries);
            RefreshDetailPane(FindInList(filtered, _selectedSlotId), isTitle, isLobbyHost, isRunHost, idle);
        }

        private bool MatchesFilter(SlotRecord slot, string currentRunId, string search)
        {
            if (slot == null) return false;
            switch (_filterIndex)
            {
                case 1:
                    if (slot.IsBackup || string.IsNullOrEmpty(currentRunId) || !string.Equals(slot.RunId, currentRunId, StringComparison.Ordinal)) return false;
                    break;
                case 2:
                    if (slot.IsBackup || slot.Kind != SlotKind.StageEntry) return false;
                    break;
                case 3:
                    if (slot.IsBackup || slot.IsAutoSave) return false;
                    break;
                case 4:
                    if (!slot.IsProtected) return false;
                    break;
                case 5:
                    if (!slot.IsBackup) return false;
                    break;
            }

            if (string.IsNullOrEmpty(search)) return true;
            return ContainsIgnoreCase(slot.Name, search) ||
                   ContainsIgnoreCase(slot.Tag, search) ||
                   ContainsIgnoreCase(I18n.TagDisplay(slot.Tag), search) ||
                   ContainsIgnoreCase(GameDataAdapter.GetPrimaryHeroName(slot), search) ||
                   ContainsIgnoreCase(GameDataAdapter.GetLocalizedZoneName(slot.ZoneName), search);
        }

        private List<ListEntry> BuildListEntries(List<SlotRecord> filtered, string currentRunId, bool groupByRun)
        {
            List<ListEntry> entries = new List<ListEntry>();
            if (!groupByRun)
            {
                for (int i = 0; i < filtered.Count; i++)
                {
                    ListEntry e = new ListEntry();
                    e.Slot = filtered[i];
                    entries.Add(e);
                }
                return entries;
            }

            Dictionary<string, List<SlotRecord>> groups = new Dictionary<string, List<SlotRecord>>(StringComparer.Ordinal);
            List<string> order = new List<string>();
            for (int i = 0; i < filtered.Count; i++)
            {
                SlotRecord s = filtered[i];
                string key = string.IsNullOrEmpty(s.RunId) ? "__none__" : s.RunId;
                List<SlotRecord> bucket;
                if (!groups.TryGetValue(key, out bucket))
                {
                    bucket = new List<SlotRecord>();
                    groups[key] = bucket;
                    order.Add(key);
                }
                bucket.Add(s);
            }

            int runNum = order.Count;
            for (int i = 0; i < order.Count; i++)
            {
                string key = order[i];
                List<SlotRecord> bucket = groups[key];
                bool collapsed = _collapsedRuns.Contains(key);
                string arrow = collapsed ? "▸" : "▾";
                string label;
                if (key == "__none__")
                {
                    label = arrow + " " + I18n.T("ui.run.group_unknown") + " (" + bucket.Count + ")";
                }
                else
                {
                    string marker = !string.IsNullOrEmpty(currentRunId) && string.Equals(key, currentRunId, StringComparison.Ordinal)
                        ? I18n.T("ui.run.group_current")
                        : "";
                    label = I18n.F("ui.run.group_header", arrow, runNum, marker, bucket.Count).Replace("  ", " ");
                }

                ListEntry header = new ListEntry();
                header.IsGroupHeader = true;
                header.RunGroupKey = key;
                header.HeaderText = label;
                entries.Add(header);

                if (!collapsed)
                {
                    for (int j = 0; j < bucket.Count; j++)
                    {
                        ListEntry row = new ListEntry();
                        row.Slot = bucket[j];
                        entries.Add(row);
                    }
                }
                runNum--;
            }
            return entries;
        }

        private void RenderListRows(List<ListEntry> entries)
        {
            if (_emptyText == null)
            {
                _emptyText = NativeUiHelpers.AddText(_listContent, null, null, false, 60f);
                _emptyText.alignment = TextAlignmentOptions.Center;
                DewGUI.SetExpandWidth(_emptyText, true);
            }

            if (entries.Count == 0)
            {
                _emptyText.gameObject.SetActive(true);
                _emptyText.text = I18n.T("ui.label.empty_list");
                for (int i = 0; i < _rows.Count; i++) _rows[i].Button.gameObject.SetActive(false);
                return;
            }
            _emptyText.gameObject.SetActive(false);

            while (_rows.Count < entries.Count)
            {
                Button btn = UnityEngine.Object.Instantiate(DewGUI.widgetButton, _listContent, false);
                btn.onClick = new Button.ButtonClickedEvent();
                NativeUiHelpers.StripLocalizationComponents(btn.gameObject);
                DewGUI.SetExpandWidth(btn, true);
                DewGUI.SetHeight(btn, 62f);

                TMP_Text[] texts = btn.GetComponentsInChildren<TMP_Text>(true);
                for (int t = 0; t < texts.Length; t++)
                {
                    NativeUiHelpers.ConfigureCompactText(texts[t], false);
                    texts[t].alignment = TextAlignmentOptions.MidlineLeft;
                }

                RowBinding binding = new RowBinding();
                binding.Button = btn;
                binding.Texts = texts;
                RowBinding captured = binding;
                btn.onClick.AddListener(delegate
                {
                    if (captured.IsGroupHeader)
                    {
                        if (_collapsedRuns.Contains(captured.RunGroupKey)) _collapsedRuns.Remove(captured.RunGroupKey);
                        else _collapsedRuns.Add(captured.RunGroupKey);
                        _window.MarkDirty();
                    }
                    else
                    {
                        _selectedSlotId = captured.SlotId;
                        _window.MarkDirty();
                    }
                });
                _rows.Add(binding);
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                RowBinding row = _rows[i];
                if (i >= entries.Count)
                {
                    row.Button.gameObject.SetActive(false);
                    continue;
                }

                ListEntry entry = entries[i];
                row.Button.gameObject.SetActive(true);
                row.IsGroupHeader = entry.IsGroupHeader;
                row.RunGroupKey = entry.RunGroupKey;
                row.SlotId = entry.Slot == null ? "" : entry.Slot.Id;

                if (entry.IsGroupHeader)
                {
                    DewGUI.SetHeight(row.Button, 42f);
                    if (row.Texts.Length > 0) row.Texts[0].text = entry.HeaderText;
                    for (int t = 1; t < row.Texts.Length; t++) row.Texts[t].text = "";
                }
                else
                {
                    SlotRecord s = entry.Slot;
                    bool selected = string.Equals(s.Id, _selectedSlotId, StringComparison.Ordinal);
                    DewGUI.SetHeight(row.Button, 62f);
                    string prefix = selected ? "▶ " : "";
                    if (s.IsProtected) prefix += "★ ";
                    else if (s.IsBackup) prefix += "↺ ";
                    string line1 = prefix + "[" + I18n.TagDisplay(s.Tag) + "] " + s.Name;
                    string line2 = GameDataAdapter.FormatCompactRowSubtitle(s) + " · " + I18n.FormatDate(s.CreatedUtc);

                    if (row.Texts.Length > 1)
                    {
                        row.Texts[0].text = line1;
                        row.Texts[1].text = line2;
                    }
                    else if (row.Texts.Length == 1)
                    {
                        row.Texts[0].text = line1 + "\n" + line2;
                    }
                }
            }
        }

        private void RefreshDetailPane(SlotRecord slot, bool isTitle, bool isLobbyHost, bool isRunHost, bool idle)
        {
            bool hasSlot = slot != null;
            string currentProfile = DewSave.profileMain == null ? "" : (DewSave.profileMain.guid ?? "");
            bool profileMatch = hasSlot && !string.IsNullOrEmpty(currentProfile) && string.Equals(slot.ProfileGuid, currentProfile, StringComparison.Ordinal);
            bool canHostRestore = isLobbyHost || isRunHost;

            _playNowBtn.gameObject.SetActive(isTitle);
            _setContinueBtn.gameObject.SetActive(isTitle);
            _restoreBtn.gameObject.SetActive(!isTitle);

            if (!hasSlot)
            {
                _detailTitle.text = I18n.T("ui.title");
                _detailBody.text = I18n.T("ui.label.no_selection");
                _playNowBtn.interactable = false;
                _setContinueBtn.interactable = false;
                _restoreBtn.interactable = false;
                _protectBtn.interactable = false;
                _renameBtn.interactable = false;
                _exportBtn.interactable = false;
                _deleteBtn.interactable = false;
                NativeUiHelpers.SetAllTexts(_protectBtn.gameObject, I18n.T("ui.action.protect"));
                return;
            }

            _detailTitle.text = slot.Name;
            StringBuilder sb = new StringBuilder(512);
            sb.AppendLine(I18n.F("ui.detail.kind", I18n.KindDisplay(slot.Kind) + (slot.IsProtected ? " · " + I18n.T("ui.label.protected_badge") : "")));
            sb.AppendLine(I18n.F("ui.detail.created", I18n.FormatDate(slot.CreatedUtc)));

            string zoneText = GameDataAdapter.GetLocalizedZoneName(slot.ZoneName);
            string zoneDisplay = string.IsNullOrEmpty(zoneText)
                ? I18n.F("ui.label.zone", Math.Max(1, slot.ZoneIndex + 1))
                : I18n.F("ui.label.zone_named", zoneText, Math.Max(1, slot.ZoneIndex + 1));
            string nodeDisplay = I18n.F("ui.label.node", Math.Max(1, slot.NodeIndex + 1));
            sb.AppendLine(I18n.F("ui.detail.progress", zoneDisplay, nodeDisplay));

            string mode = GameDataAdapter.GetLocalizedGameMode(slot);
            string diff = GameDataAdapter.GetLocalizedDifficulty(slot.DifficultyName);
            sb.AppendLine(I18n.F("ui.detail.mode", mode, diff));
            sb.AppendLine(I18n.F("ui.detail.elapsed", I18n.FormatDuration(slot.ElapsedSeconds)));

            string kb = I18n.F("ui.label.kb", Math.Round(slot.CompressedBytes / 1024.0, 1).ToString("0.0"));
            string rawKb = I18n.F("ui.label.kb", Math.Round(slot.UncompressedBytes / 1024.0, 1).ToString("0.0"));
            string ratio = slot.CompressedBytes > 0
                ? I18n.F("ui.label.ratio", Math.Round((double)slot.UncompressedBytes / slot.CompressedBytes, 1).ToString("0.0"))
                : "-";
            sb.AppendLine(I18n.F("ui.detail.size", kb, rawKb, ratio));

            string integrity = slot.Kind == SlotKind.StageEntry
                ? I18n.T("ui.label.room_entry")
                : (slot.HasCurrentRoomData ? I18n.T("ui.label.room_complete") : I18n.T("ui.label.room_missing"));
            integrity += " · " + I18n.T(string.IsNullOrEmpty(slot.PayloadSha256) ? "ui.label.sha_missing" : "ui.label.sha_recorded");
            sb.AppendLine(I18n.F("ui.detail.integrity", integrity));

            sb.AppendLine();
            sb.AppendLine(I18n.F("ui.detail.party", slot.Players == null ? 0 : slot.Players.Count));
            if (slot.Players != null)
            {
                for (int i = 0; i < slot.Players.Count; i++)
                {
                    PlayerSummary p = slot.Players[i];
                    if (p == null) continue;
                    sb.AppendLine(I18n.F(
                        "ui.detail.player_line",
                        string.IsNullOrEmpty(p.Name) ? "-" : p.Name,
                        GameDataAdapter.GetLocalizedHeroName(p.HeroType),
                        p.Level,
                        p.Gold,
                        p.DreamDust,
                        p.PlatinumCoin,
                        p.SkillIds == null ? 0 : p.SkillIds.Count,
                        p.GemIds == null ? 0 : p.GemIds.Count,
                        p.IsKnockedOut ? I18n.T("ui.detail.player_ko") : ""));
                }
            }

            sb.AppendLine();
            if (!profileMatch) sb.AppendLine(I18n.T("ui.detail.hint_profile_mismatch"));
            else if (!idle) sb.AppendLine(I18n.T("ui.detail.hint_restoring"));
            else if (isTitle) sb.AppendLine(I18n.T("ui.detail.hint_title"));
            else if (isLobbyHost) sb.AppendLine(I18n.T("ui.detail.hint_lobby"));
            else if (!isRunHost) sb.AppendLine(I18n.T("ui.detail.hint_client"));
            if (slot.Kind == SlotKind.StageEntry) sb.AppendLine(I18n.T("ui.detail.hint_entry"));
            else if (!slot.HasCurrentRoomData) sb.AppendLine(I18n.T("ui.detail.hint_missing_room"));

            _detailBody.text = sb.ToString();

            _playNowBtn.interactable = isTitle && profileMatch && idle;
            _setContinueBtn.interactable = isTitle && profileMatch && idle;
            _restoreBtn.interactable = canHostRestore && profileMatch && idle;
            _protectBtn.interactable = !slot.IsBackup;
            _renameBtn.interactable = !slot.IsBackup;
            _exportBtn.interactable = true;
            _deleteBtn.interactable = !slot.IsBackup && !slot.IsProtected;
            NativeUiHelpers.SetAllTexts(_protectBtn.gameObject, I18n.T(slot.IsProtected ? "ui.action.unprotect" : "ui.action.protect"));
        }

        private SlotRecord GetSelectedSlot()
        {
            return string.IsNullOrEmpty(_selectedSlotId) ? null : _owner.Store.FindSlot(_selectedSlotId);
        }

        private static SlotRecord FindInList(List<SlotRecord> list, string id)
        {
            if (list == null || string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Id, id, StringComparison.Ordinal)) return list[i];
            }
            return null;
        }

        private static bool ContainsIgnoreCase(string source, string needle)
        {
            return !string.IsNullOrEmpty(source) && source.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void ToggleProtectSelected()
        {
            SlotRecord slot = GetSelectedSlot();
            if (slot == null) return;
            try
            {
                SlotRecord updated = _owner.Store.ToggleProtection(slot.Id);
                _owner.SetStatus(I18n.FromKey(updated.IsProtected ? "status.protected" : "status.unprotected"));
            }
            catch (Exception ex)
            {
                _owner.SetStatus(I18n.FromKey("err.delete_failed", ex.Message));
            }
        }

        private void ExportSelected()
        {
            SlotRecord slot = GetSelectedSlot();
            if (slot == null) return;
            try
            {
                string dest = _owner.Store.ExportSlot(slot.Id, null);
                _owner.SetStatus(I18n.FromKey("status.exported", dest));
            }
            catch (Exception ex)
            {
                _owner.SetStatus(I18n.FromKey("err.export_failed", ex.Message));
            }
        }

        private void ConfirmDeleteSelected()
        {
            SlotRecord slot = GetSelectedSlot();
            if (slot == null) return;
            if (slot.IsBackup || slot.IsProtected)
            {
                _owner.SetStatus(I18n.FromKey("err.protected_delete"));
                return;
            }
            string id = slot.Id;
            string name = slot.Name;
            _window.ShowConfirmation(
                I18n.FromKey("dialog.delete.title"),
                I18n.FromKey("dialog.delete.body", name),
                I18n.FromKey("dialog.delete.confirm"),
                delegate
                {
                    try
                    {
                        _owner.Store.DeleteSlot(id);
                        if (string.Equals(_selectedSlotId, id, StringComparison.Ordinal)) _selectedSlotId = "";
                        _owner.SetStatus(I18n.FromKey("status.deleted", name));
                    }
                    catch (Exception ex)
                    {
                        _owner.SetStatus(I18n.FromKey("err.delete_failed", ex.Message));
                    }
                });
        }

        private void ConfirmRestore()
        {
            SlotRecord slot = GetSelectedSlot();
            if (slot == null) return;
            bool allowPartial = _owner.Store.ConfigSnapshot.AllowPartialPartyRestore;
            string bodyKey = SessionRecoveryService.IsLobbyHost() ? "dialog.restore_lobby.body" : "dialog.restore.body";
            _window.ShowConfirmation(
                I18n.FromKey("dialog.restore.title"),
                I18n.FromKey(bodyKey, slot.Name),
                I18n.FromKey("dialog.restore.confirm"),
                delegate
                {
                    _owner.Recovery.RestoreSlot(slot, allowPartial);
                });
        }

        private void ConfirmUndoLastRestore()
        {
            SlotRecord backup = _owner.Store.GetLastRestoreBackup();
            if (backup == null)
            {
                _owner.SetStatus(I18n.FromKey("err.no_undo_backup"));
                return;
            }
            _window.ShowConfirmation(
                I18n.FromKey("dialog.undo.title"),
                I18n.FromKey("dialog.undo.body", backup.Name),
                I18n.FromKey("dialog.undo.confirm"),
                delegate
                {
                    _owner.Recovery.UndoLastRestore();
                });
        }

        private void ShowRenameDialog()
        {
            SlotRecord slot = GetSelectedSlot();
            if (slot == null || slot.IsBackup) return;
            string id = slot.Id;
            string tag = slot.Tag;
            _window.ShowInputDialog(
                I18n.FromKey("dialog.rename.title"),
                "ui.placeholder.name",
                slot.Name,
                I18n.FromKey("dialog.rename.confirm"),
                delegate(string text)
                {
                    if (string.IsNullOrWhiteSpace(text)) return;
                    SlotRecord updated = _owner.Store.RenameSlot(id, text.Trim(), tag);
                    _owner.SetStatus(I18n.FromKey("status.renamed", updated.Name));
                });
        }
    }
}
