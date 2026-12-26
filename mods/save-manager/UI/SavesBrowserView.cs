using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsSaveManager.Capture;
using ShapeOfDreamsSaveManager.Core;
using ShapeOfDreamsSaveManager.Recovery;

namespace ShapeOfDreamsSaveManager.UI
{
    internal sealed class SavesBrowserView
    {
        private sealed class ListEntry
        {
            internal bool IsGroupHeader;
            internal string RunGroupKey;
            internal int RunNumber;
            internal bool IsCurrentRun;
            internal bool Collapsed;
            internal int BucketCount;
            internal SlotRecord Slot;
        }

        private sealed class GroupHeaderRow
        {
            internal GameObject Root;
            internal Button Button;
            internal Image ChevronIcon;
            internal TMP_Text Title;
            internal UiBadge CurrentBadge;
            internal TMP_Text CountText;
            internal string RunGroupKey;
        }

        private sealed class SaveCardRow
        {
            internal GameObject Root;
            internal Button Button;
            internal UiButtonStyler Styler;
            internal Image AccentBar;
            internal UiHeroAvatar Avatar;
            internal TMP_Text NameText;
            internal UiBadge KindBadge;
            internal UiBadge TagBadge;
            internal UiBadge ProtectedBadge;
            internal UiBadge MismatchBadge;
            internal TMP_Text SubtitleText;
            internal TMP_Text DateText;
            internal TMP_Text SizeText;
            internal string SlotId;
        }

        private static readonly string[] FilterShortKeys = new string[]
        {
            "ui.filter.all_short",
            "ui.filter.current_run_short",
            "ui.filter.stage_entry_short",
            "ui.filter.manual_quick_short",
            "ui.filter.protected_short",
            "ui.filter.backups_short"
        };

        private readonly ShapeOfDreamsSaveManager _owner;
        private readonly SaveManagerWindow _window;
        private readonly List<LocalizedBinding> _bindings;
        private readonly DetailInspectorView _inspector;
        private readonly List<GroupHeaderRow> _headerPool = new List<GroupHeaderRow>();
        private readonly List<SaveCardRow> _cardPool = new List<SaveCardRow>();
        private readonly HashSet<string> _collapsedRuns = new HashSet<string>(StringComparer.Ordinal);
        private readonly int[] _filterCounts = new int[6];

        // Context toolbar
        private UiButton _quickSaveBtn;
        private UiButton _createSaveBtn;
        private GameObject _contextHintBox;
        private Image _contextHintDot;
        private TMP_Text _contextHintText;
        private UiButton _undoBtn;
        private UiButton _refreshBtn;

        // Lobby waiting overlay banner
        private GameObject _lobbyWaitBanner;
        private TMP_Text _lobbyWaitTitle;
        private TMP_Text _lobbyWaitStatus;
        private Image _lobbyWaitFill;
        private UiBadge _lobbyWaitProgressBadge;
        private UiButton _launchNowBtn;
        private UiButton _cancelRestoreBtn;

        // Filter chips + search + list
        private UiButton[] _filterChips;
        private UiInputField _searchInput;
        private UiButton _groupToggleBtn;
        private RectTransform _listContent;
        private GameObject _emptyState;
        private TMP_Text _emptyText;

        private string _selectedSlotId = "";
        private int _filterIndex;

        internal SavesBrowserView(ShapeOfDreamsSaveManager owner, SaveManagerWindow window, List<LocalizedBinding> bindings)
        {
            _owner = owner;
            _window = window;
            _bindings = bindings;
            _inspector = new DetailInspectorView(owner, window, bindings, delegate
            {
                _selectedSlotId = "";
            });
        }

        internal void ClearReferences()
        {
            _headerPool.Clear();
            _cardPool.Clear();
            _filterChips = null;
            _listContent = null;
            _emptyState = null;
            _inspector.ClearReferences();
        }

        internal void Build(Transform parent)
        {
            BuildToolbar(parent);
            BuildLobbyWaitingBanner(parent);

            HorizontalLayoutGroup split = UiPrimitives.CreateRow(parent, "Split", 0f, 16f, TextAnchor.UpperLeft);
            split.childForceExpandHeight = true;
            UiPrimitives.SetLayout(split.gameObject, -1f, -1f, 1f, -1f, -1f, 1f);

            BuildLeftListPane(split.transform);
            _inspector.Build(split.transform);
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
            string currentProfile = DewSave.profileMain == null ? "" : (DewSave.profileMain.guid ?? "");
            ManagerConfig cfg = _owner.Store.ConfigSnapshot;

            bool activeMode = cfg.EnableActiveRecovery;
            bool canMidRunCapture = isRunHost && activeMode;

            // Context-aware top toolbar (no disabled Create clutter on Title screen or Passive Mode)
            _quickSaveBtn.SetVisible(canMidRunCapture);
            _createSaveBtn.SetVisible(canMidRunCapture);
            _quickSaveBtn.SetInteractable(canMidRunCapture && idle);
            _createSaveBtn.SetInteractable(canMidRunCapture && idle);

            _contextHintBox.SetActive(!canMidRunCapture);
            if (!canMidRunCapture)
            {
                if (isRunHost && !activeMode)
                {
                    _contextHintDot.color = UiTheme.AccentEmerald;
                    _contextHintText.text = I18n.T("ui.toolbar.passive_run_hint");
                }
                else if (isLobbyHost)
                {
                    _contextHintDot.color = activeMode ? UiTheme.AccentCyan : UiTheme.AccentEmerald;
                    _contextHintText.text = I18n.T(activeMode ? "ui.toolbar.lobby_hint" : "ui.toolbar.passive_lobby_hint");
                }
                else if (isTitle)
                {
                    _contextHintDot.color = UiTheme.AccentCyan;
                    _contextHintText.text = I18n.T(activeMode ? "ui.toolbar.title_hint" : "ui.toolbar.passive_title_hint");
                }
                else
                {
                    _contextHintDot.color = UiTheme.AccentAmber;
                    _contextHintText.text = I18n.T("ui.toolbar.client_hint");
                }
            }

            bool hasUndo = _owner.Store.GetLastRestoreBackup() != null;
            bool canUndoHere = isTitle || (activeMode && (isLobbyHost || isRunHost));
            _undoBtn.SetVisible(hasUndo);
            _undoBtn.SetInteractable(hasUndo && idle && canUndoHere);

            // Lobby peer waiting banner
            _lobbyWaitBanner.SetActive(waitingLobby);
            if (waitingLobby)
            {
                int ready = _owner.Recovery.WaitingReadyCount;
                int expected = Math.Max(1, _owner.Recovery.WaitingExpectedCount);
                string pendingName = _owner.Recovery.PendingSlotName;
                _lobbyWaitTitle.text = string.IsNullOrEmpty(pendingName)
                    ? I18n.T("ui.lobby_wait.title")
                    : (I18n.T("ui.lobby_wait.title") + "  ·  " + pendingName);
                _lobbyWaitStatus.text = I18n.F(
                    _owner.Recovery.State == SessionRecoveryState.WaitingManualLaunch
                        ? "status.waiting_manual_launch"
                        : "status.waiting_peers",
                    ready,
                    _owner.Recovery.WaitingExpectedCount);
                _lobbyWaitProgressBadge.Set(
                    I18n.F("ui.lobby_wait.ready_progress", ready, _owner.Recovery.WaitingExpectedCount),
                    UiTheme.WithAlpha(UiTheme.AccentCyan, 0.16f),
                    UiTheme.WithAlpha(UiTheme.AccentCyan, 0.55f),
                    UiTheme.AccentCyan);
                float ratio = Mathf.Clamp01((float)ready / (float)expected);
                RectTransform fillRt = _lobbyWaitFill.rectTransform;
                fillRt.anchorMax = new Vector2(ratio, 1f);
                _launchNowBtn.SetVisible(isLobbyHost);
                _cancelRestoreBtn.SetVisible(isLobbyHost);
            }

            // Group toggle state
            _groupToggleBtn.SetSelected(cfg.GroupByRun);

            // Filter counts + filtered list
            List<SlotRecord> all = _owner.Store.GetSlotsSnapshot();
            string search = _searchInput == null ? "" : _searchInput.Text.Trim();
            ComputeFilterCounts(all, currentRunId, search);
            UpdateFilterChipLabels();

            List<SlotRecord> filtered = new List<SlotRecord>();
            for (int i = 0; i < all.Count; i++)
            {
                if (MatchesFilter(all[i], _filterIndex, currentRunId, search))
                {
                    filtered.Add(all[i]);
                }
            }

            if (FindInList(filtered, _selectedSlotId) == null)
            {
                _selectedSlotId = filtered.Count > 0 ? filtered[0].Id : "";
            }

            List<ListEntry> entries = BuildListEntries(filtered, currentRunId, cfg.GroupByRun);
            RenderListRows(entries, currentProfile);
            _inspector.Refresh(FindInList(filtered, _selectedSlotId), isTitle, isLobbyHost, isRunHost, idle);
        }

        private void BuildToolbar(Transform parent)
        {
            HorizontalLayoutGroup bar = UiPrimitives.CreateRow(parent, "ContextToolbar", 42f, 10f, TextAnchor.MiddleLeft);

            _quickSaveBtn = UiPrimitives.CreateFittedButton(
                bar.transform, "Btn_QuickSave", _bindings, "ui.action.quick_save", UiButtonStyle.Primary, 40f, 14.5f, 18, delegate
                {
                    _owner.QuickSave();
                });

            _createSaveBtn = UiPrimitives.CreateFittedButton(
                bar.transform, "Btn_CreateSave", _bindings, "ui.action.new_save_modal", UiButtonStyle.Secondary, 40f, 14.5f, 16, delegate
                {
                    _window.ShowCreateSaveDialog(delegate(string name, string tag)
                    {
                        _owner.CreateManualSave(name, tag);
                    });
                });

            // Context hint pill shown on Title / Lobby / Client
            Image hintBox = UiPrimitives.CreatePanel(bar.transform, "ContextHint", UiTheme.WellBg, UiTheme.Rounded8, false);
            UiPrimitives.AddBorderOverlay(hintBox.transform, UiTheme.Border8, UiTheme.WellBorder);
            UiPrimitives.SetLayout(hintBox.gameObject, 120f, -1f, 1f, 38f, 38f, 0f);
            HorizontalLayoutGroup hintRow = hintBox.gameObject.AddComponent<HorizontalLayoutGroup>();
            hintRow.padding = new RectOffset(12, 12, 6, 6);
            hintRow.spacing = 8f;
            hintRow.childAlignment = TextAnchor.MiddleLeft;
            hintRow.childControlWidth = true;
            hintRow.childControlHeight = true;
            hintRow.childForceExpandWidth = false;
            hintRow.childForceExpandHeight = false;

            _contextHintDot = UiPrimitives.CreateDot(hintBox.transform, "Dot", 8f, UiTheme.AccentCyan);
            _contextHintText = UiPrimitives.CreateText(
                hintBox.transform, "HintText", "", UiTheme.BodyFont, 13.5f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.SetLayout(_contextHintText.gameObject, 60f, -1f, 1f, 22f, 22f, 0f);
            _contextHintBox = hintBox.gameObject;

            GameObject spacer = new GameObject("Spacer", typeof(RectTransform));
            spacer.transform.SetParent(bar.transform, false);
            UiPrimitives.SetLayout(spacer, 0f, -1f, 1f, 1f, 1f, 0f);

            _undoBtn = UiPrimitives.CreateFittedButton(
                bar.transform, "Btn_UndoRestore", _bindings, "ui.action.undo_restore", UiButtonStyle.Secondary, 40f, 14f, 14, ConfirmUndoLastRestore);

            _refreshBtn = UiPrimitives.CreateFittedButton(
                bar.transform, "Btn_Refresh", _bindings, "ui.action.refresh", UiButtonStyle.Ghost, 40f, 14f, 14, delegate
                {
                    _owner.Store.RebuildIndexFromDisk();
                    _owner.SetStatus(I18n.FromKey("status.index_refreshed", _owner.Store.SlotCount));
                });
        }

        private void BuildLobbyWaitingBanner(Transform parent)
        {
            Image bg = UiPrimitives.CreatePanel(parent, "LobbyWaitBanner", UiTheme.WithAlpha(UiTheme.AccentCyan, 0.10f), UiTheme.Rounded8, true);
            UiPrimitives.AddBorderOverlay(bg.transform, UiTheme.Border8, UiTheme.WithAlpha(UiTheme.AccentCyan, 0.55f));
            UiPrimitives.SetLayout(bg.gameObject, -1f, -1f, 1f, 68f, 68f, 0f);

            HorizontalLayoutGroup row = bg.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(16, 16, 10, 10);
            row.spacing = 14f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;

            UiPrimitives.CreateDot(bg.transform, "WaitDot", 10f, UiTheme.AccentCyan);

            VerticalLayoutGroup info = UiPrimitives.CreateColumn(bg.transform, "Info", 3f);
            UiPrimitives.SetLayout(info.gameObject, 120f, -1f, 1f, 46f, 46f, 0f);
            _lobbyWaitTitle = UiPrimitives.CreateText(info.transform, "Title", "", UiTheme.HeadingFont, 15f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
            _lobbyWaitTitle.fontStyle = FontStyles.Bold;
            UiPrimitives.SetLayout(_lobbyWaitTitle.gameObject, -1f, -1f, 1f, 22f, 22f, 0f);
            _lobbyWaitStatus = UiPrimitives.CreateText(info.transform, "Status", "", UiTheme.BodyFont, 13f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.SetLayout(_lobbyWaitStatus.gameObject, -1f, -1f, 1f, 20f, 20f, 0f);

            VerticalLayoutGroup progressCol = UiPrimitives.CreateColumn(bg.transform, "Progress", 5f);
            progressCol.childAlignment = TextAnchor.MiddleCenter;
            UiPrimitives.SetLayout(progressCol.gameObject, 150f, 150f, 0f, 42f, 42f, 0f);
            _lobbyWaitProgressBadge = UiPrimitives.CreateBadge(progressCol.transform, "ProgressBadge", 12f, 10, 2);

            Image track = UiPrimitives.CreatePanel(progressCol.transform, "Track", UiTheme.WellBg, UiTheme.Pill, false);
            UiPrimitives.SetLayout(track.gameObject, 140f, 140f, 0f, 8f, 8f, 0f);
            _lobbyWaitFill = UiPrimitives.CreatePanel(track.transform, "Fill", UiTheme.AccentCyan, UiTheme.Pill, false);
            _lobbyWaitFill.rectTransform.anchorMin = Vector2.zero;
            _lobbyWaitFill.rectTransform.anchorMax = new Vector2(0f, 1f);
            _lobbyWaitFill.rectTransform.offsetMin = Vector2.zero;
            _lobbyWaitFill.rectTransform.offsetMax = Vector2.zero;

            _launchNowBtn = UiPrimitives.CreateFittedButton(
                bg.transform, "Btn_LaunchNow", _bindings, "ui.action.launch_now", UiButtonStyle.Primary, 38f, 14f, 16, delegate
                {
                    _owner.Recovery.ForceLaunchFromLobby();
                });
            _cancelRestoreBtn = UiPrimitives.CreateFittedButton(
                bg.transform, "Btn_CancelRestore", _bindings, "ui.action.cancel_restore", UiButtonStyle.Danger, 38f, 14f, 14, delegate
                {
                    _owner.Recovery.CancelPendingRestore(null);
                });

            _lobbyWaitBanner = bg.gameObject;
            _lobbyWaitBanner.SetActive(false);
        }

        private void BuildLeftListPane(Transform parent)
        {
            VerticalLayoutGroup left = UiPrimitives.CreateColumn(parent, "SavesListPane", 10f);
            UiPrimitives.SetLayout(left.gameObject, 520f, 790f, 0.56f, -1f, -1f, 1f);

            // Filter Chip Bar
            HorizontalLayoutGroup chipsRow = UiPrimitives.CreateRow(left.transform, "FilterChips", 32f, 6f, TextAnchor.MiddleLeft);
            _filterChips = new UiButton[FilterShortKeys.Length];
            for (int i = 0; i < FilterShortKeys.Length; i++)
            {
                int capturedIdx = i;
                UiButton chip = UiPrimitives.CreateFittedButton(
                    chipsRow.transform, "FilterChip_" + i, null, null, UiButtonStyle.Chip, 30f, 12.5f, 11, delegate
                    {
                        _filterIndex = capturedIdx;
                        _window.MarkDirty();
                    });
                chip.SetSelected(i == _filterIndex);
                _filterChips[i] = chip;
            }

            // Search + Group Row
            HorizontalLayoutGroup searchRow = UiPrimitives.CreateRow(left.transform, "SearchRow", 38f, 8f, TextAnchor.MiddleLeft);
            _searchInput = UiPrimitives.CreateInputField(
                searchRow.transform, "SearchInput", _bindings, "ui.placeholder.search", 0f, 38f, false, 64, true, TextAlignmentOptions.MidlineLeft);
            _searchInput.Input.onValueChanged.AddListener(delegate { _window.MarkDirty(); });

            _groupToggleBtn = UiPrimitives.CreateFittedButton(
                searchRow.transform, "Btn_GroupByRun", _bindings, "ui.label.group_by_run", UiButtonStyle.Chip, 38f, 13.5f, 14, delegate
                {
                    ManagerConfig cfg = _owner.Store.ConfigSnapshot;
                    cfg.GroupByRun = !cfg.GroupByRun;
                    _owner.Store.SaveConfig(cfg);
                    _window.MarkDirty();
                });

            // Recessed Scroll Container
            Image listWell = UiPrimitives.CreatePanel(left.transform, "ListContainer", UiTheme.WellBg, UiTheme.Rounded12, true);
            UiPrimitives.AddBorderOverlay(listWell.transform, UiTheme.Border12, UiTheme.WellBorder);
            UiPrimitives.SetLayout(listWell.gameObject, -1f, -1f, 1f, -1f, -1f, 1f);

            UiScrollView scroll = UiPrimitives.CreateScrollView(listWell.transform, "SaveScroll", 6f, 8, 6, 8, 8);
            UiPrimitives.Stretch(scroll.Root.GetComponent<RectTransform>(), 0f);
            _listContent = scroll.Content;

            // Empty list state
            VerticalLayoutGroup empty = UiPrimitives.CreateColumn(_listContent, "EmptyList", 6f);
            empty.childAlignment = TextAnchor.MiddleCenter;
            UiPrimitives.SetLayout(empty.gameObject, -1f, -1f, 1f, 180f, 180f, 0f);
            _emptyText = UiPrimitives.CreateText(empty.transform, "EmptyText", "", UiTheme.BodyFont, 15f, UiTheme.TextMuted, TextAlignmentOptions.Center, true);
            UiPrimitives.SetLayout(_emptyText.gameObject, -1f, -1f, 1f, 40f, 40f, 0f);
            _emptyState = empty.gameObject;
        }

        private void ComputeFilterCounts(List<SlotRecord> all, string currentRunId, string search)
        {
            for (int f = 0; f < _filterCounts.Length; f++) _filterCounts[f] = 0;
            for (int i = 0; i < all.Count; i++)
            {
                SlotRecord s = all[i];
                for (int f = 0; f < _filterCounts.Length; f++)
                {
                    if (MatchesFilter(s, f, currentRunId, search)) _filterCounts[f]++;
                }
            }
        }

        private void UpdateFilterChipLabels()
        {
            if (_filterChips == null) return;
            for (int i = 0; i < _filterChips.Length; i++)
            {
                string label = I18n.T(FilterShortKeys[i]);
                if (_filterCounts[i] > 0 || i == 0)
                {
                    label = label + " (" + _filterCounts[i].ToString() + ")";
                }
                _filterChips[i].SetLabel(label);
                _filterChips[i].SetSelected(i == _filterIndex);
            }
        }

        private static bool MatchesFilter(SlotRecord slot, int filterIndex, string currentRunId, string search)
        {
            if (slot == null) return false;
            switch (filterIndex)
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

                ListEntry header = new ListEntry();
                header.IsGroupHeader = true;
                header.RunGroupKey = key;
                header.RunNumber = runNum;
                header.IsCurrentRun = key != "__none__" && !string.IsNullOrEmpty(currentRunId) && string.Equals(key, currentRunId, StringComparison.Ordinal);
                header.Collapsed = collapsed;
                header.BucketCount = bucket.Count;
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

        private void RenderListRows(List<ListEntry> entries, string currentProfile)
        {
            if (entries.Count == 0)
            {
                _emptyState.SetActive(true);
                _emptyText.text = I18n.T("ui.label.empty_list");
                for (int i = 0; i < _headerPool.Count; i++) _headerPool[i].Root.SetActive(false);
                for (int i = 0; i < _cardPool.Count; i++) _cardPool[i].Root.SetActive(false);
                return;
            }
            _emptyState.SetActive(false);

            int usedHeaders = 0;
            int usedCards = 0;
            int siblingIdx = 0;

            for (int i = 0; i < entries.Count; i++)
            {
                ListEntry entry = entries[i];
                if (entry.IsGroupHeader)
                {
                    if (usedHeaders >= _headerPool.Count)
                    {
                        _headerPool.Add(CreateGroupHeaderRow(_listContent));
                    }
                    GroupHeaderRow hdr = _headerPool[usedHeaders++];
                    hdr.Root.SetActive(true);
                    hdr.Root.transform.SetSiblingIndex(siblingIdx++);
                    hdr.RunGroupKey = entry.RunGroupKey;
                    hdr.ChevronIcon.sprite = entry.Collapsed ? UiTheme.IconChevronRight : UiTheme.IconChevronDown;
                    hdr.Title.text = entry.RunGroupKey == "__none__"
                        ? I18n.T("ui.run.group_unknown")
                        : I18n.F("ui.group.run_title", entry.RunNumber);

                    if (entry.IsCurrentRun)
                    {
                        hdr.CurrentBadge.Set(
                            I18n.T("ui.group.current_badge"),
                            UiTheme.WithAlpha(UiTheme.AccentEmerald, 0.16f),
                            UiTheme.WithAlpha(UiTheme.AccentEmerald, 0.55f),
                            UiTheme.AccentEmerald);
                    }
                    hdr.CurrentBadge.SetVisible(entry.IsCurrentRun);
                    hdr.CountText.text = I18n.F("ui.group.count", entry.BucketCount);
                }
                else
                {
                    if (usedCards >= _cardPool.Count)
                    {
                        _cardPool.Add(CreateSaveCardRow(_listContent));
                    }
                    SaveCardRow card = _cardPool[usedCards++];
                    card.Root.SetActive(true);
                    card.Root.transform.SetSiblingIndex(siblingIdx++);
                    BindSaveCard(card, entry.Slot, currentProfile);
                }
            }

            for (int i = usedHeaders; i < _headerPool.Count; i++) _headerPool[i].Root.SetActive(false);
            for (int i = usedCards; i < _cardPool.Count; i++) _cardPool[i].Root.SetActive(false);
        }

        private GroupHeaderRow CreateGroupHeaderRow(Transform parent)
        {
            Image bg = UiPrimitives.CreatePanel(parent, "RunGroupHeader", UiTheme.Hex(0x101A2F, 0.92f), UiTheme.Rounded6, true);
            UiPrimitives.AddBorderOverlay(bg.transform, UiTheme.Border6, UiTheme.Hex(0x1E2E4E, 0.85f));
            UiPrimitives.SetLayout(bg.gameObject, -1f, -1f, 1f, 34f, 34f, 0f);

            HorizontalLayoutGroup row = bg.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(10, 12, 4, 4);
            row.spacing = 8f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;

            Image chevron = UiPrimitives.CreatePanel(bg.transform, "Chevron", UiTheme.AccentCyan, UiTheme.IconChevronDown, false);
            chevron.preserveAspect = true;
            UiPrimitives.SetLayout(chevron.gameObject, 13f, 13f, 0f, 13f, 13f, 0f);

            TextMeshProUGUI title = UiPrimitives.CreateText(bg.transform, "Title", "", UiTheme.HeadingFont, 14f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
            title.fontStyle = FontStyles.Bold;
            title.overflowMode = TextOverflowModes.Overflow;

            UiBadge curBadge = UiPrimitives.CreateBadge(bg.transform, "CurrentBadge", 11f, 8, 2);
            curBadge.SetVisible(false);

            GameObject spacer = new GameObject("Spacer", typeof(RectTransform));
            spacer.transform.SetParent(bg.transform, false);
            UiPrimitives.SetLayout(spacer, 0f, -1f, 1f, 1f, 1f, 0f);

            TextMeshProUGUI countText = UiPrimitives.CreateText(bg.transform, "Count", "", UiTheme.BodyFont, 12.5f, UiTheme.TextMuted, TextAlignmentOptions.MidlineRight, false);
            countText.overflowMode = TextOverflowModes.Overflow;

            Button btn = bg.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.targetGraphic = bg;

            GroupHeaderRow hdr = new GroupHeaderRow();
            hdr.Root = bg.gameObject;
            hdr.Button = btn;
            hdr.ChevronIcon = chevron;
            hdr.Title = title;
            hdr.CurrentBadge = curBadge;
            hdr.CountText = countText;

            btn.onClick.AddListener(delegate
            {
                UiTheme.PlayTick();
                if (_collapsedRuns.Contains(hdr.RunGroupKey)) _collapsedRuns.Remove(hdr.RunGroupKey);
                else _collapsedRuns.Add(hdr.RunGroupKey);
                _window.MarkDirty();
            });
            return hdr;
        }

        private SaveCardRow CreateSaveCardRow(Transform parent)
        {
            Image bg = UiPrimitives.CreatePanel(parent, "SaveCard", UiTheme.CardBg, UiTheme.Rounded8, true);
            Image border = UiPrimitives.AddBorderOverlay(bg.transform, UiTheme.Border8, UiTheme.CardBorder);
            UiPrimitives.SetLayout(bg.gameObject, -1f, -1f, 1f, 76f, 76f, 0f);

            HorizontalLayoutGroup row = bg.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(8, 12, 0, 0);
            row.spacing = 10f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;

            // Sleek floating left accent pill
            Image accentBar = UiPrimitives.CreatePanel(bg.transform, "AccentBar", UiTheme.AccentCyan, UiTheme.Pill, false);
            UiPrimitives.SetLayout(accentBar.gameObject, 4f, 4f, 0f, 52f, 52f, 0f);

            // Hero portrait
            UiHeroAvatar avatar = UiPrimitives.CreateHeroAvatar(bg.transform, "HeroAvatar", 46f);

            // Middle 2-line info
            VerticalLayoutGroup mid = UiPrimitives.CreateColumn(bg.transform, "InfoCol", 5f);
            UiPrimitives.SetLayout(mid.gameObject, 120f, -1f, 1f, 56f, 56f, 0f);

            HorizontalLayoutGroup line1 = UiPrimitives.CreateRow(mid.transform, "Line1", 24f, 6f, TextAnchor.MiddleLeft);
            TextMeshProUGUI nameText = UiPrimitives.CreateText(
                line1.transform, "Name", "", UiTheme.HeadingFont, 15.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
            nameText.fontStyle = FontStyles.Bold;
            UiPrimitives.SetLayout(nameText.gameObject, 60f, -1f, 1f, 22f, 22f, 0f);

            UiBadge kindBadge = UiPrimitives.CreateBadge(line1.transform, "Kind", 11f, 7, 2);
            UiBadge tagBadge = UiPrimitives.CreateBadge(line1.transform, "Tag", 11f, 7, 2);
            UiBadge protBadge = UiPrimitives.CreateBadge(line1.transform, "Protected", 11f, 6, 2);
            UiBadge mismatchBadge = UiPrimitives.CreateBadge(line1.transform, "Mismatch", 11f, 7, 2);

            TextMeshProUGUI subText = UiPrimitives.CreateText(
                mid.transform, "Subtitle", "", UiTheme.BodyFont, 13f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.SetLayout(subText.gameObject, 60f, -1f, 1f, 20f, 20f, 0f);

            // Right meta column (date + size)
            VerticalLayoutGroup right = UiPrimitives.CreateColumn(bg.transform, "MetaCol", 4f);
            right.childAlignment = TextAnchor.MiddleRight;
            UiPrimitives.SetLayout(right.gameObject, 94f, 94f, 0f, 44f, 44f, 0f);

            TextMeshProUGUI dateText = UiPrimitives.CreateText(right.transform, "Date", "", UiTheme.BodyFont, 12f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineRight, false);
            UiPrimitives.SetLayout(dateText.gameObject, -1f, -1f, 1f, 18f, 18f, 0f);
            TextMeshProUGUI sizeText = UiPrimitives.CreateText(right.transform, "Size", "", UiTheme.BodyFont, 12f, UiTheme.TextMuted, TextAlignmentOptions.MidlineRight, false);
            UiPrimitives.SetLayout(sizeText.gameObject, -1f, -1f, 1f, 18f, 18f, 0f);

            Button btn = bg.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.targetGraphic = bg;

            UiButtonStyler styler = bg.gameObject.AddComponent<UiButtonStyler>();
            styler.Fill = bg;
            styler.Border = border;
            styler.Style = UiButtonStyle.Card;
            styler.Interactable = true;
            styler.ApplyVisuals();

            SaveCardRow card = new SaveCardRow();
            card.Root = bg.gameObject;
            card.Button = btn;
            card.Styler = styler;
            card.AccentBar = accentBar;
            card.Avatar = avatar;
            card.NameText = nameText;
            card.KindBadge = kindBadge;
            card.TagBadge = tagBadge;
            card.ProtectedBadge = protBadge;
            card.MismatchBadge = mismatchBadge;
            card.SubtitleText = subText;
            card.DateText = dateText;
            card.SizeText = sizeText;

            btn.onClick.AddListener(delegate
            {
                UiTheme.PlayTick();
                _selectedSlotId = card.SlotId;
                _window.MarkDirty();
            });
            return card;
        }

        private void BindSaveCard(SaveCardRow card, SlotRecord slot, string currentProfile)
        {
            card.SlotId = slot.Id;
            bool selected = string.Equals(slot.Id, _selectedSlotId, StringComparison.Ordinal);
            card.Styler.Selected = selected;
            card.Styler.ApplyVisuals();

            string primaryHeroType = (slot.Players != null && slot.Players.Count > 0 && slot.Players[0] != null)
                ? slot.Players[0].HeroType
                : "";
            string primaryHeroName = GameDataAdapter.GetPrimaryHeroName(slot);
            HeroVisual heroVis = UiTheme.GetHeroVisual(primaryHeroType, primaryHeroName);

            card.AccentBar.color = slot.Kind == SlotKind.MidRun ? heroVis.AccentColor : UiTheme.KindAccent(slot.Kind);
            card.Avatar.SetHero(primaryHeroType, primaryHeroName);
            card.NameText.text = slot.Name;

            card.KindBadge.Set(
                I18n.KindDisplay(slot.Kind),
                UiTheme.KindBadgeBg(slot.Kind),
                UiTheme.KindBadgeBorder(slot.Kind),
                UiTheme.KindAccent(slot.Kind));
            card.KindBadge.SetVisible(true);

            string tagText = I18n.TagDisplay(slot.Tag);
            bool showTag = !slot.IsBackup && !string.IsNullOrEmpty(tagText) &&
                           !string.Equals(slot.Tag, "Auto", StringComparison.OrdinalIgnoreCase);
            if (showTag)
            {
                card.TagBadge.Set(
                    tagText,
                    UiTheme.SecondaryFill,
                    UiTheme.SecondaryBorder,
                    UiTheme.TextSecondary);
            }
            card.TagBadge.SetVisible(showTag);

            if (slot.IsProtected)
            {
                card.ProtectedBadge.SetWithIcon(
                    UiTheme.IconStar,
                    "",
                    UiTheme.WithAlpha(UiTheme.AccentGold, 0.18f),
                    UiTheme.WithAlpha(UiTheme.AccentGold, 0.55f),
                    UiTheme.AccentGold);
            }
            card.ProtectedBadge.SetVisible(slot.IsProtected);

            bool profileMismatch = !string.IsNullOrEmpty(currentProfile) &&
                                   !string.Equals(slot.ProfileGuid, currentProfile, StringComparison.Ordinal);
            if (profileMismatch)
            {
                card.MismatchBadge.Set(
                    I18n.T("ui.card.profile_mismatch"),
                    UiTheme.WithAlpha(UiTheme.AccentRose, 0.16f),
                    UiTheme.WithAlpha(UiTheme.AccentRose, 0.50f),
                    UiTheme.AccentRose);
            }
            card.MismatchBadge.SetVisible(profileMismatch);

            card.SubtitleText.text = GameDataAdapter.FormatCompactRowSubtitle(slot);
            card.DateText.text = I18n.FormatShortDate(slot.CreatedUtc);
            card.SizeText.text = I18n.F("ui.label.kb", Math.Round(slot.CompressedBytes / 1024.0, 1).ToString("0.0"));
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
                false,
                delegate
                {
                    _owner.Recovery.UndoLastRestore();
                });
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
    }
}
