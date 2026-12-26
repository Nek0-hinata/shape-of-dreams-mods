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
    internal sealed class DetailInspectorView
    {
        private sealed class MetricTile
        {
            internal TMP_Text Label;
            internal TMP_Text Value;
            internal TMP_Text SubValue;
        }

        private sealed class PlayerCardRow
        {
            internal GameObject Root;
            internal UiHeroAvatar Avatar;
            internal TMP_Text PlayerName;
            internal TMP_Text HeroName;
            internal UiBadge LevelBadge;
            internal UiBadge KoBadge;
            internal TMP_Text GoldText;
            internal TMP_Text DustText;
            internal TMP_Text PlatText;
            internal TMP_Text BuildText;
        }

        private readonly ShapeOfDreamsSaveManager _owner;
        private readonly SaveManagerWindow _window;
        private readonly List<LocalizedBinding> _bindings;
        private readonly List<PlayerCardRow> _playerCards = new List<PlayerCardRow>();

        private GameObject _emptyState;
        private GameObject _populatedState;

        private UiHeroAvatar _headerAvatar;
        private TMP_Text _titleText;
        private UiBadge _kindBadge;
        private UiBadge _tagBadge;
        private UiBadge _protectedBadge;
        private TMP_Text _createdText;

        private MetricTile _progressTile;
        private MetricTile _modeTile;
        private MetricTile _elapsedTile;
        private MetricTile _sizeTile;

        private Image _integrityDot;
        private TMP_Text _integrityText;
        private UiBadge _shaBadge;
        private UiBadge _versionBadge;

        private TMP_Text _partyHeading;
        private Transform _partyContainer;

        private GameObject _calloutRoot;
        private Image _calloutBg;
        private Image _calloutAccent;
        private TMP_Text _calloutText;

        private UiButton _playNowBtn;
        private UiButton _setContinueBtn;
        private UiButton _restoreBtn;
        private UiButton _protectBtn;
        private UiButton _renameBtn;
        private UiButton _exportBtn;
        private UiButton _deleteBtn;

        private SlotRecord _currentSlot;
        private Action _onSlotDeleted;

        internal DetailInspectorView(
            ShapeOfDreamsSaveManager owner,
            SaveManagerWindow window,
            List<LocalizedBinding> bindings,
            Action onSlotDeleted)
        {
            _owner = owner;
            _window = window;
            _bindings = bindings;
            _onSlotDeleted = onSlotDeleted;
        }

        internal void ClearReferences()
        {
            _playerCards.Clear();
            _emptyState = null;
            _populatedState = null;
            _currentSlot = null;
        }

        internal void Build(Transform parent)
        {
            VerticalLayoutGroup card = UiPrimitives.CreateCard(
                parent,
                "DetailInspectorCard",
                UiTheme.CardBg,
                UiTheme.CardBorder,
                UiTheme.Rounded12,
                UiTheme.Border12,
                18,
                16,
                12f);
            UiPrimitives.SetLayout(card.gameObject, 420f, 600f, 0.44f, -1f, -1f, 1f);

            BuildEmptyState(card.transform);
            BuildPopulatedState(card.transform);
        }

        internal void Refresh(SlotRecord slot, bool isTitle, bool isLobbyHost, bool isRunHost, bool idle)
        {
            _currentSlot = slot;
            if (_emptyState == null || _populatedState == null) return;

            bool hasSlot = slot != null;
            _emptyState.SetActive(!hasSlot);
            _populatedState.SetActive(hasSlot);

            if (!hasSlot) return;

            string currentProfile = DewSave.profileMain == null ? "" : (DewSave.profileMain.guid ?? "");
            bool profileMatch = !string.IsNullOrEmpty(currentProfile) &&
                                string.Equals(slot.ProfileGuid, currentProfile, StringComparison.Ordinal);
            bool canHostRestore = isLobbyHost || isRunHost;

            // Header
            string primaryHeroType = (slot.Players != null && slot.Players.Count > 0 && slot.Players[0] != null)
                ? slot.Players[0].HeroType
                : "";
            string primaryHeroName = GameDataAdapter.GetPrimaryHeroName(slot);
            _headerAvatar.SetHero(primaryHeroType, primaryHeroName);
            _titleText.text = slot.Name;
            _createdText.text = I18n.FormatDate(slot.CreatedUtc);

            _kindBadge.Set(
                I18n.KindDisplay(slot.Kind),
                UiTheme.KindBadgeBg(slot.Kind),
                UiTheme.KindBadgeBorder(slot.Kind),
                UiTheme.KindAccent(slot.Kind));
            _kindBadge.SetVisible(true);

            string tagLabel = I18n.TagDisplay(slot.Tag);
            bool showTag = !string.IsNullOrEmpty(tagLabel) && !slot.IsBackup;
            if (showTag)
            {
                _tagBadge.Set(
                    tagLabel,
                    UiTheme.WithAlpha(UiTheme.SecondaryFill, 0.95f),
                    UiTheme.SecondaryBorder,
                    UiTheme.TextSecondary);
            }
            _tagBadge.SetVisible(showTag);

            if (slot.IsProtected)
            {
                _protectedBadge.SetWithIcon(
                    UiTheme.IconStar,
                    I18n.T("ui.label.protected_badge"),
                    UiTheme.WithAlpha(UiTheme.AccentGold, 0.16f),
                    UiTheme.WithAlpha(UiTheme.AccentGold, 0.55f),
                    UiTheme.AccentGold);
            }
            _protectedBadge.SetVisible(slot.IsProtected);

            // 2x2 Metrics
            string zoneText = GameDataAdapter.GetLocalizedZoneName(slot.ZoneName);
            string zoneDisplay = string.IsNullOrEmpty(zoneText)
                ? I18n.F("ui.label.zone", Math.Max(1, slot.ZoneIndex + 1))
                : I18n.F("ui.label.zone_named", zoneText, Math.Max(1, slot.ZoneIndex + 1));
            string nodeDisplay = I18n.F("ui.label.node", Math.Max(1, slot.NodeIndex + 1));
            _progressTile.Value.text = zoneDisplay;
            _progressTile.SubValue.text = nodeDisplay;
            _progressTile.SubValue.gameObject.SetActive(true);

            _modeTile.Value.text = GameDataAdapter.GetLocalizedGameMode(slot);
            _modeTile.SubValue.text = GameDataAdapter.GetLocalizedDifficulty(slot.DifficultyName);
            _modeTile.SubValue.gameObject.SetActive(true);

            _elapsedTile.Value.text = I18n.FormatDuration(slot.ElapsedSeconds);
            _elapsedTile.SubValue.gameObject.SetActive(false);

            string kb = I18n.F("ui.label.kb", Math.Round(slot.CompressedBytes / 1024.0, 1).ToString("0.0"));
            string rawKb = I18n.F("ui.label.kb", Math.Round(slot.UncompressedBytes / 1024.0, 1).ToString("0.0"));
            string ratio = slot.CompressedBytes > 0
                ? I18n.F("ui.label.ratio", Math.Round((double)slot.UncompressedBytes / slot.CompressedBytes, 1).ToString("0.0"))
                : "-";
            _sizeTile.Value.text = kb;
            _sizeTile.SubValue.text = rawKb + " · " + ratio;
            _sizeTile.SubValue.gameObject.SetActive(true);

            // Integrity Strip
            bool roomHealthy = slot.Kind == SlotKind.StageEntry || slot.HasCurrentRoomData;
            _integrityDot.color = roomHealthy ? UiTheme.AccentEmerald : UiTheme.AccentRose;
            _integrityText.text = slot.Kind == SlotKind.StageEntry
                ? I18n.T("ui.label.room_entry")
                : (slot.HasCurrentRoomData ? I18n.T("ui.label.room_complete") : I18n.T("ui.label.room_missing"));

            if (!string.IsNullOrEmpty(slot.PayloadSha256))
            {
                string shortSha = slot.PayloadSha256.Length > 8 ? slot.PayloadSha256.Substring(0, 8) : slot.PayloadSha256;
                _shaBadge.Set(
                    "SHA " + shortSha,
                    UiTheme.WithAlpha(UiTheme.AccentEmerald, 0.14f),
                    UiTheme.WithAlpha(UiTheme.AccentEmerald, 0.45f),
                    UiTheme.AccentEmerald);
            }
            else
            {
                _shaBadge.Set(
                    I18n.T("ui.label.sha_missing"),
                    UiTheme.WithAlpha(UiTheme.AccentAmber, 0.14f),
                    UiTheme.WithAlpha(UiTheme.AccentAmber, 0.45f),
                    UiTheme.AccentAmber);
            }
            _shaBadge.SetVisible(true);

            bool hasVersion = !string.IsNullOrEmpty(slot.GameVersion);
            if (hasVersion)
            {
                _versionBadge.Set(
                    slot.GameVersion,
                    UiTheme.SecondaryFill,
                    UiTheme.SecondaryBorder,
                    UiTheme.TextSecondary);
            }
            _versionBadge.SetVisible(hasVersion);

            // Party Snapshot Cards
            int playerCount = slot.Players == null ? 0 : slot.Players.Count;
            _partyHeading.text = I18n.F("ui.detail.party_heading", playerCount);
            RenderPartyCards(slot.Players);

            bool activeMode = _owner.IsActiveRecoveryEnabled;
            string hint = "";
            Color calloutColor = UiTheme.AccentCyan;
            if (!profileMatch)
            {
                hint = I18n.T("ui.detail.hint_profile_mismatch");
                calloutColor = UiTheme.AccentRose;
            }
            else if (!idle)
            {
                hint = I18n.T("ui.detail.hint_restoring");
                calloutColor = UiTheme.AccentAmber;
            }
            else if (slot.Kind != SlotKind.StageEntry && !slot.HasCurrentRoomData)
            {
                hint = I18n.T("ui.detail.hint_missing_room");
                calloutColor = UiTheme.AccentRose;
            }
            else if (!activeMode && (isLobbyHost || isRunHost))
            {
                hint = I18n.T("ui.detail.hint_passive_locked");
                calloutColor = UiTheme.AccentEmerald;
            }
            else if (!activeMode && isTitle)
            {
                hint = I18n.T("ui.detail.hint_passive_title");
                calloutColor = UiTheme.AccentEmerald;
            }
            else if (slot.Kind == SlotKind.StageEntry)
            {
                hint = I18n.T("ui.detail.hint_entry");
                calloutColor = UiTheme.AccentViolet;
            }
            else if (isTitle)
            {
                hint = I18n.T("ui.detail.hint_title");
                calloutColor = UiTheme.AccentCyan;
            }
            else if (isLobbyHost)
            {
                hint = I18n.T("ui.detail.hint_lobby");
                calloutColor = UiTheme.AccentCyan;
            }
            else if (!isRunHost)
            {
                hint = I18n.T("ui.detail.hint_client");
                calloutColor = UiTheme.AccentAmber;
            }

            bool showCallout = !string.IsNullOrEmpty(hint);
            _calloutRoot.SetActive(showCallout);
            if (showCallout)
            {
                _calloutBg.color = UiTheme.WithAlpha(calloutColor, 0.10f);
                _calloutAccent.color = calloutColor;
                _calloutText.text = hint;
                _calloutText.color = Color.Lerp(UiTheme.TextPrimary, calloutColor, 0.25f);
            }

            // Action Dock
            _playNowBtn.SetVisible(isTitle);
            _setContinueBtn.SetVisible(isTitle);
            _restoreBtn.SetVisible(!isTitle);

            _playNowBtn.SetInteractable(isTitle && activeMode && profileMatch && idle);
            _setContinueBtn.SetInteractable(isTitle && profileMatch && idle);
            _restoreBtn.SetInteractable(canHostRestore && activeMode && profileMatch && idle);

            _protectBtn.SetInteractable(!slot.IsBackup);
            _protectBtn.SetLabel(I18n.T(slot.IsProtected ? "ui.action.unprotect" : "ui.action.protect"));
            _renameBtn.SetInteractable(!slot.IsBackup);
            _exportBtn.SetInteractable(true);
            _deleteBtn.SetInteractable(!slot.IsBackup && !slot.IsProtected);
        }

        private void BuildEmptyState(Transform parent)
        {
            VerticalLayoutGroup empty = UiPrimitives.CreateColumn(parent, "EmptyState", 10f);
            empty.childAlignment = TextAnchor.MiddleCenter;
            UiPrimitives.SetLayout(empty.gameObject, -1f, -1f, 1f, -1f, -1f, 1f);

            Image icon = UiPrimitives.CreatePanel(empty.transform, "Icon", UiTheme.WithAlpha(UiTheme.AccentCyan, 0.50f), UiTheme.IconStarDiamond, false);
            icon.preserveAspect = true;
            UiPrimitives.SetLayout(icon.gameObject, 44f, 44f, 0f, 44f, 44f, 0f);

            TextMeshProUGUI heading = UiPrimitives.CreateText(
                empty.transform, "Heading", "", UiTheme.HeadingBoldFont, 18f, UiTheme.TextSecondary, TextAlignmentOptions.Center, false);
            UiPrimitives.BindLocalized(_bindings, heading, "ui.detail.empty_title");
            UiPrimitives.SetLayout(heading.gameObject, -1f, -1f, 1f, 26f, 26f, 0f);

            TextMeshProUGUI prompt = UiPrimitives.CreateText(
                empty.transform, "Prompt", "", UiTheme.BodyFont, 14.5f, UiTheme.TextMuted, TextAlignmentOptions.Center, true);
            UiPrimitives.BindLocalized(_bindings, prompt, "ui.label.no_selection");
            UiPrimitives.SetLayout(prompt.gameObject, -1f, -1f, 1f, 40f, 40f, 0f);

            _emptyState = empty.gameObject;
        }

        private void BuildPopulatedState(Transform parent)
        {
            VerticalLayoutGroup root = UiPrimitives.CreateColumn(parent, "PopulatedState", 10f);
            UiPrimitives.SetLayout(root.gameObject, -1f, -1f, 1f, -1f, -1f, 1f);

            // Header
            HorizontalLayoutGroup header = UiPrimitives.CreateRow(root.transform, "Header", 60f, 12f, TextAnchor.MiddleLeft);
            _headerAvatar = UiPrimitives.CreateHeroAvatar(header.transform, "HeroAvatar", 54f);

            VerticalLayoutGroup titleCol = UiPrimitives.CreateColumn(header.transform, "TitleCol", 5f);
            UiPrimitives.SetLayout(titleCol.gameObject, 100f, -1f, 1f, 56f, 56f, 0f);

            _titleText = UiPrimitives.CreateText(
                titleCol.transform, "SaveTitle", "", UiTheme.HeadingBoldFont, 19.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.SetLayout(_titleText.gameObject, 60f, -1f, 1f, 28f, 28f, 0f);

            HorizontalLayoutGroup badgeRow = UiPrimitives.CreateRow(titleCol.transform, "BadgeRow", 22f, 6f, TextAnchor.MiddleLeft);
            _kindBadge = UiPrimitives.CreateBadge(badgeRow.transform, "KindBadge", 11.5f, 8, 2);
            _tagBadge = UiPrimitives.CreateBadge(badgeRow.transform, "TagBadge", 11.5f, 8, 2);
            _protectedBadge = UiPrimitives.CreateBadge(badgeRow.transform, "ProtectedBadge", 11.5f, 8, 2);

            _createdText = UiPrimitives.CreateText(
                badgeRow.transform, "CreatedText", "", UiTheme.BodyFont, 12f, UiTheme.TextMuted, TextAlignmentOptions.MidlineRight, false);
            UiPrimitives.SetLayout(_createdText.gameObject, 60f, -1f, 1f, 20f, 20f, 0f);

            UiPrimitives.CreateDivider(root.transform, "HeaderDiv", 1f);

            // Scrollable inspector body
            UiScrollView bodyScroll = UiPrimitives.CreateScrollView(root.transform, "DetailScroll", 10f, 0, 4, 2, 4);

            // 2x2 Metric Grid (symmetrical 50/50 columns, 76px tall so 3 lines never clip)
            HorizontalLayoutGroup gridRow1 = UiPrimitives.CreateRow(bodyScroll.Content, "MetricsRow1", 76f, 10f, TextAnchor.MiddleLeft);
            gridRow1.childForceExpandWidth = true;
            _progressTile = CreateMetricTile(gridRow1.transform, "ProgressTile", "ui.detail.metric_progress");
            _modeTile = CreateMetricTile(gridRow1.transform, "ModeTile", "ui.detail.metric_mode");

            HorizontalLayoutGroup gridRow2 = UiPrimitives.CreateRow(bodyScroll.Content, "MetricsRow2", 76f, 10f, TextAnchor.MiddleLeft);
            gridRow2.childForceExpandWidth = true;
            _elapsedTile = CreateMetricTile(gridRow2.transform, "ElapsedTile", "ui.detail.metric_elapsed");
            _sizeTile = CreateMetricTile(gridRow2.transform, "SizeTile", "ui.detail.metric_size");

            // Integrity Strip
            Image integrityBox = UiPrimitives.CreatePanel(bodyScroll.Content, "IntegrityStrip", UiTheme.WellBg, UiTheme.Rounded8, false);
            UiPrimitives.AddBorderOverlay(integrityBox.transform, UiTheme.Border8, UiTheme.WellBorder);
            UiPrimitives.SetLayout(integrityBox.gameObject, -1f, -1f, 1f, 38f, 38f, 0f);
            HorizontalLayoutGroup intRow = integrityBox.gameObject.AddComponent<HorizontalLayoutGroup>();
            intRow.padding = new RectOffset(12, 10, 6, 6);
            intRow.spacing = 8f;
            intRow.childAlignment = TextAnchor.MiddleLeft;
            intRow.childControlWidth = true;
            intRow.childControlHeight = true;
            intRow.childForceExpandWidth = false;
            intRow.childForceExpandHeight = false;

            _integrityDot = UiPrimitives.CreateDot(integrityBox.transform, "Dot", 8f, UiTheme.AccentEmerald);
            _integrityText = UiPrimitives.CreateText(
                integrityBox.transform, "IntegrityText", "", UiTheme.BodyFont, 13.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.SetLayout(_integrityText.gameObject, 60f, -1f, 1f, 22f, 22f, 0f);
            _shaBadge = UiPrimitives.CreateBadge(integrityBox.transform, "ShaBadge", 11.5f, 8, 2);
            _versionBadge = UiPrimitives.CreateBadge(integrityBox.transform, "VersionBadge", 11.5f, 8, 2);

            // Party Section
            _partyHeading = UiPrimitives.CreateText(
                bodyScroll.Content, "PartyHeading", "", UiTheme.HeadingFont, 13f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, false);
            _partyHeading.fontStyle = FontStyles.Bold;
            UiPrimitives.SetLayout(_partyHeading.gameObject, -1f, -1f, 1f, 22f, 22f, 0f);

            VerticalLayoutGroup partyCol = UiPrimitives.CreateColumn(bodyScroll.Content, "PartyList", 8f);
            _partyContainer = partyCol.transform;

            // Contextual Callout Banner
            Image calloutBg = UiPrimitives.CreatePanel(bodyScroll.Content, "Callout", UiTheme.WithAlpha(UiTheme.AccentCyan, 0.10f), UiTheme.Rounded8, false);
            HorizontalLayoutGroup calloutRow = calloutBg.gameObject.AddComponent<HorizontalLayoutGroup>();
            calloutRow.padding = new RectOffset(10, 12, 8, 8);
            calloutRow.spacing = 10f;
            calloutRow.childAlignment = TextAnchor.MiddleLeft;
            calloutRow.childControlWidth = true;
            calloutRow.childControlHeight = true;
            calloutRow.childForceExpandWidth = false;
            calloutRow.childForceExpandHeight = true;

            Image calloutBar = UiPrimitives.CreatePanel(calloutBg.transform, "AccentBar", UiTheme.AccentCyan, UiTheme.Pill, false);
            UiPrimitives.SetLayout(calloutBar.gameObject, 4f, 4f, 0f, 18f, -1f, 1f);

            _calloutText = UiPrimitives.CreateText(
                calloutBg.transform, "CalloutText", "", UiTheme.BodyFont, 13.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, true);
            UiPrimitives.SetLayout(_calloutText.gameObject, 80f, -1f, 1f, 20f, -1f, 0f);

            _calloutRoot = calloutBg.gameObject;
            _calloutBg = calloutBg;
            _calloutAccent = calloutBar;

            // Sticky Action Dock
            UiPrimitives.CreateDivider(root.transform, "DockDiv", 1f);

            HorizontalLayoutGroup primaryRow = UiPrimitives.CreateRow(root.transform, "PrimaryActions", 44f, 10f, TextAnchor.MiddleLeft);
            _playNowBtn = UiPrimitives.CreateButton(
                primaryRow.transform, "Btn_PlayNow", _bindings, "ui.action.play_now", UiButtonStyle.Primary, 0f, 44f, 15.5f, delegate
                {
                    _owner.Recovery.LaunchFromTitle(GetLiveSelectedSlot());
                });
            _setContinueBtn = UiPrimitives.CreateButton(
                primaryRow.transform, "Btn_SetContinue", _bindings, "ui.action.set_continue", UiButtonStyle.Secondary, 0f, 44f, 15f, delegate
                {
                    _owner.Recovery.SetAsContinue(GetLiveSelectedSlot());
                });
            _restoreBtn = UiPrimitives.CreateButton(
                primaryRow.transform, "Btn_Restore", _bindings, "ui.action.restore", UiButtonStyle.Primary, 0f, 44f, 15.5f, ConfirmRestore);

            HorizontalLayoutGroup secondaryRow = UiPrimitives.CreateRow(root.transform, "SecondaryActions", 38f, 8f, TextAnchor.MiddleLeft);
            _protectBtn = UiPrimitives.CreateButton(
                secondaryRow.transform, "Btn_Protect", null, null, UiButtonStyle.Secondary, 0f, 38f, 14f, ToggleProtectSelected);
            _renameBtn = UiPrimitives.CreateButton(
                secondaryRow.transform, "Btn_Rename", _bindings, "ui.action.rename", UiButtonStyle.Secondary, 0f, 38f, 14f, ShowRenameDialog);
            _exportBtn = UiPrimitives.CreateButton(
                secondaryRow.transform, "Btn_Export", _bindings, "ui.action.export", UiButtonStyle.Secondary, 0f, 38f, 14f, ExportSelected);
            _deleteBtn = UiPrimitives.CreateButton(
                secondaryRow.transform, "Btn_Delete", _bindings, "ui.action.delete", UiButtonStyle.Danger, 0f, 38f, 14f, ConfirmDeleteSelected);

            _populatedState = root.gameObject;
            _populatedState.SetActive(false);
        }

        private MetricTile CreateMetricTile(Transform parent, string name, string labelKey)
        {
            VerticalLayoutGroup box = UiPrimitives.CreateCard(
                parent, name, UiTheme.WellBg, UiTheme.WellBorder, UiTheme.Rounded8, UiTheme.Border8, 12, 7, 2f);
            UiPrimitives.SetLayout(box.gameObject, 0f, 0f, 1f, 76f, 76f, 0f);

            TextMeshProUGUI lbl = UiPrimitives.CreateText(
                box.transform, "Label", "", UiTheme.BodyFont, 11.5f, UiTheme.TextMuted, TextAlignmentOptions.MidlineLeft, false);
            lbl.fontStyle = FontStyles.Bold;
            UiPrimitives.BindLocalized(_bindings, lbl, labelKey);
            UiPrimitives.SetLayout(lbl.gameObject, -1f, -1f, 1f, 16f, 16f, 0f);

            TextMeshProUGUI val = UiPrimitives.CreateText(
                box.transform, "Value", "-", UiTheme.HeadingFont, 14.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
            val.fontStyle = FontStyles.Bold;
            UiPrimitives.SetLayout(val.gameObject, -1f, -1f, 1f, 22f, 22f, 0f);

            TextMeshProUGUI sub = UiPrimitives.CreateText(
                box.transform, "SubValue", "", UiTheme.BodyFont, 12.5f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.SetLayout(sub.gameObject, -1f, -1f, 1f, 18f, 18f, 0f);

            MetricTile tile = new MetricTile();
            tile.Label = lbl;
            tile.Value = val;
            tile.SubValue = sub;
            return tile;
        }

        private void RenderPartyCards(List<PlayerSummary> players)
        {
            int count = players == null ? 0 : players.Count;
            while (_playerCards.Count < count)
            {
                _playerCards.Add(CreatePlayerCardRow(_partyContainer));
            }

            for (int i = 0; i < _playerCards.Count; i++)
            {
                PlayerCardRow row = _playerCards[i];
                if (i >= count || players[i] == null)
                {
                    row.Root.SetActive(false);
                    continue;
                }

                PlayerSummary p = players[i];
                row.Root.SetActive(true);
                string heroName = GameDataAdapter.GetLocalizedHeroName(p.HeroType);
                row.Avatar.SetHero(p.HeroType, heroName);
                row.PlayerName.text = string.IsNullOrEmpty(p.Name) ? "-" : p.Name;
                row.HeroName.text = heroName;
                row.LevelBadge.Set(
                    "Lv." + p.Level.ToString(),
                    UiTheme.WithAlpha(UiTheme.AccentCyan, 0.14f),
                    UiTheme.WithAlpha(UiTheme.AccentCyan, 0.45f),
                    UiTheme.AccentCyan);

                if (p.IsKnockedOut)
                {
                    row.KoBadge.Set(
                        I18n.T("ui.detail.player_ko").Trim(),
                        UiTheme.WithAlpha(UiTheme.AccentRose, 0.16f),
                        UiTheme.WithAlpha(UiTheme.AccentRose, 0.50f),
                        UiTheme.AccentRose);
                }
                row.KoBadge.SetVisible(p.IsKnockedOut);

                row.GoldText.text = I18n.F("ui.detail.stat_gold", p.Gold);
                row.DustText.text = I18n.F("ui.detail.stat_dust", p.DreamDust);
                row.PlatText.text = I18n.F("ui.detail.stat_plat", p.PlatinumCoin);
                int skills = p.SkillIds == null ? 0 : p.SkillIds.Count;
                int gems = p.GemIds == null ? 0 : p.GemIds.Count;
                row.BuildText.text = I18n.F("ui.detail.stat_build", skills, gems);
            }
        }

        private static PlayerCardRow CreatePlayerCardRow(Transform parent)
        {
            VerticalLayoutGroup card = UiPrimitives.CreateCard(
                parent, "PlayerCard", UiTheme.WellBg, UiTheme.WellBorder, UiTheme.Rounded8, UiTheme.Border8, 10, 8, 6f);

            HorizontalLayoutGroup top = UiPrimitives.CreateRow(card.transform, "Top", 32f, 8f, TextAnchor.MiddleLeft);
            UiHeroAvatar avatar = UiPrimitives.CreateHeroAvatar(top.transform, "Avatar", 30f);

            TextMeshProUGUI pName = UiPrimitives.CreateText(
                top.transform, "PlayerName", "", UiTheme.HeadingFont, 14.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
            pName.fontStyle = FontStyles.Bold;
            UiPrimitives.SetLayout(pName.gameObject, 40f, -1f, 0.6f, 22f, 22f, 0f);

            TextMeshProUGUI hName = UiPrimitives.CreateText(
                top.transform, "HeroName", "", UiTheme.BodyFont, 13.5f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.SetLayout(hName.gameObject, 40f, -1f, 0.4f, 22f, 22f, 0f);

            UiBadge lvBadge = UiPrimitives.CreateBadge(top.transform, "Level", 11.5f, 8, 2);
            UiBadge koBadge = UiPrimitives.CreateBadge(top.transform, "KO", 11.5f, 8, 2);
            koBadge.SetVisible(false);

            HorizontalLayoutGroup stats = UiPrimitives.CreateRow(card.transform, "Stats", 20f, 12f, TextAnchor.MiddleLeft);
            TextMeshProUGUI gold = UiPrimitives.CreateText(stats.transform, "Gold", "", UiTheme.BodyFont, 12.5f, UiTheme.StatGold, TextAlignmentOptions.MidlineLeft, false);
            gold.overflowMode = TextOverflowModes.Overflow;
            TextMeshProUGUI dust = UiPrimitives.CreateText(stats.transform, "Dust", "", UiTheme.BodyFont, 12.5f, UiTheme.StatDust, TextAlignmentOptions.MidlineLeft, false);
            dust.overflowMode = TextOverflowModes.Overflow;
            TextMeshProUGUI plat = UiPrimitives.CreateText(stats.transform, "Plat", "", UiTheme.BodyFont, 12.5f, UiTheme.StatPlat, TextAlignmentOptions.MidlineLeft, false);
            plat.overflowMode = TextOverflowModes.Overflow;

            TextMeshProUGUI build = UiPrimitives.CreateText(stats.transform, "Build", "", UiTheme.BodyFont, 12.5f, UiTheme.StatSkill, TextAlignmentOptions.MidlineRight, false);
            UiPrimitives.SetLayout(build.gameObject, 60f, -1f, 1f, 18f, 18f, 0f);

            PlayerCardRow row = new PlayerCardRow();
            row.Root = card.gameObject;
            row.Avatar = avatar;
            row.PlayerName = pName;
            row.HeroName = hName;
            row.LevelBadge = lvBadge;
            row.KoBadge = koBadge;
            row.GoldText = gold;
            row.DustText = dust;
            row.PlatText = plat;
            row.BuildText = build;
            return row;
        }

        private SlotRecord GetLiveSelectedSlot()
        {
            if (_currentSlot == null || string.IsNullOrEmpty(_currentSlot.Id)) return null;
            return _owner.Store.FindSlot(_currentSlot.Id);
        }

        private void ToggleProtectSelected()
        {
            SlotRecord slot = GetLiveSelectedSlot();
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
            SlotRecord slot = GetLiveSelectedSlot();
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
            SlotRecord slot = GetLiveSelectedSlot();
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
                true,
                delegate
                {
                    try
                    {
                        _owner.Store.DeleteSlot(id);
                        if (_onSlotDeleted != null) _onSlotDeleted();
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
            SlotRecord slot = GetLiveSelectedSlot();
            if (slot == null) return;
            bool allowPartial = _owner.Store.ConfigSnapshot.AllowPartialPartyRestore;
            string bodyKey = SessionRecoveryService.IsLobbyHost() ? "dialog.restore_lobby.body" : "dialog.restore.body";
            _window.ShowConfirmation(
                I18n.FromKey("dialog.restore.title"),
                I18n.FromKey(bodyKey, slot.Name),
                I18n.FromKey("dialog.restore.confirm"),
                false,
                delegate
                {
                    _owner.Recovery.RestoreSlot(slot, allowPartial);
                });
        }

        private void ShowRenameDialog()
        {
            SlotRecord slot = GetLiveSelectedSlot();
            if (slot == null || slot.IsBackup) return;
            string id = slot.Id;
            string origTag = slot.Tag;
            _window.ShowRenameDialog(
                slot.Name,
                slot.Tag,
                delegate(string newName, string newTag)
                {
                    if (string.IsNullOrWhiteSpace(newName)) return;
                    string finalTag = string.IsNullOrWhiteSpace(newTag) ? origTag : newTag.Trim();
                    SlotRecord updated = _owner.Store.RenameSlot(id, newName.Trim(), finalTag);
                    _owner.SetStatus(I18n.FromKey("status.renamed", updated.Name));
                });
        }
    }
}
