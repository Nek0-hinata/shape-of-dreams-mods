using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsStarChart.Core;
using ShapeOfDreamsStarChart.Lobby;

namespace ShapeOfDreamsStarChart.UI
{
    /// <summary>
    /// Tab 1: Unlimited Cross-Save-Safe Meta-Loadout Preset Manager + Vanilla A-E Slot Alias Bar +
    /// 1-Click Quick-Clear Deja Vu + 1-Click Undo.
    /// </summary>
    internal sealed class PresetsTabView : IStarChartTabView
    {
        private readonly ShapeOfDreamsStarChart _mod;
        private readonly Action<LobbyPresetData> _onRequestImportPreview;
        private readonly Action<string, string> _onShowExport;

        private RectTransform _root;
        private TMP_InputField _nameInput;
        private TMP_InputField _searchInput;
        private TMP_InputField _aliasInput;
        private Button _saveCurrentBtn;
        private Button _clearDejavuBtn;
        private Button _undoBtn;
        private Button _filterHeroBtn;
        private Button _saveAliasBtn;
        private TextMeshProUGUI _lobbySummaryText;
        private RectTransform _listContent;

        private bool _filterCurrentHeroOnly;
        private string _searchText = string.Empty;

        public RectTransform Root { get { return _root; } }
        public bool IsCapturingHotkey { get { return false; } }

        public PresetsTabView(
            ShapeOfDreamsStarChart mod,
            Transform parent,
            Action<LobbyPresetData> onRequestImportPreview,
            Action<string, string> onShowExport)
        {
            _mod = mod;
            _onRequestImportPreview = onRequestImportPreview;
            _onShowExport = onShowExport;
            Build(parent);
        }

        private void Build(Transform parent)
        {
            _root = UiPrimitives.CreateRect("PresetsTab", parent);
            UiPrimitives.StretchFill(_root, 0f, 0f, 0f, 0f);

            // Top action bar
            Image topBar = UiPrimitives.CreatePanel("TopBar", _root, UiTheme.PanelBg, UiTheme.BorderSubtle, false);
            RectTransform topRt = topBar.rectTransform;
            topRt.anchorMin = new Vector2(0f, 1f);
            topRt.anchorMax = new Vector2(1f, 1f);
            topRt.pivot = new Vector2(0.5f, 1f);
            topRt.anchoredPosition = Vector2.zero;
            topRt.sizeDelta = new Vector2(0f, 48f);

            HorizontalLayoutGroup hlg = topRt.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(8, 8, 6, 6);
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            _nameInput = UiPrimitives.CreateInputField("PresetNameInput", topRt, string.Empty, 13.5f, false, null);
            LayoutElement nameLe = _nameInput.gameObject.AddComponent<LayoutElement>();
            nameLe.flexibleWidth = 1f;
            nameLe.minWidth = 220f;

            _saveCurrentBtn = UiPrimitives.CreateButton("SaveCurrentBtn", topRt, string.Empty, 13.5f, UiTheme.PrimaryFill, UiTheme.PrimaryHover, UiTheme.BorderBright, OnSaveCurrentClicked);
            _saveCurrentBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 170f;

            _clearDejavuBtn = UiPrimitives.CreateButton("ClearDejavuBtn", topRt, string.Empty, 13.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, OnClearDejavuClicked);
            _clearDejavuBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 148f;

            _undoBtn = UiPrimitives.CreateButton("UndoBtn", topRt, string.Empty, 13.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderGold, OnUndoClicked);
            _undoBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 132f;

            // Second bar: Lobby context + Vanilla Slot A-E alias + Filter
            Image subBar = UiPrimitives.CreatePanel("SubBar", _root, UiTheme.PanelBg, UiTheme.BorderSubtle, false);
            RectTransform subRt = subBar.rectTransform;
            subRt.anchorMin = new Vector2(0f, 1f);
            subRt.anchorMax = new Vector2(1f, 1f);
            subRt.pivot = new Vector2(0.5f, 1f);
            subRt.anchoredPosition = new Vector2(0f, -54f);
            subRt.sizeDelta = new Vector2(0f, 44f);

            HorizontalLayoutGroup shlg = subRt.gameObject.AddComponent<HorizontalLayoutGroup>();
            shlg.padding = new RectOffset(8, 8, 5, 5);
            shlg.spacing = 8f;
            shlg.childControlWidth = true;
            shlg.childControlHeight = true;
            shlg.childForceExpandWidth = false;
            shlg.childForceExpandHeight = true;

            _lobbySummaryText = UiPrimitives.CreateText("LobbySummary", subRt, string.Empty, 13f, UiTheme.AccentCyan, TextAlignmentOptions.MidlineLeft, false);
            LayoutElement sumLe = _lobbySummaryText.gameObject.AddComponent<LayoutElement>();
            sumLe.flexibleWidth = 1f;
            sumLe.minWidth = 220f;

            _aliasInput = UiPrimitives.CreateInputField("AliasInput", subRt, string.Empty, 13f, false, null);
            _aliasInput.gameObject.AddComponent<LayoutElement>().preferredWidth = 160f;

            _saveAliasBtn = UiPrimitives.CreateButton("SaveAliasBtn", subRt, string.Empty, 13f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, OnSaveAliasClicked);
            _saveAliasBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 128f;

            _searchInput = UiPrimitives.CreateInputField("SearchInput", subRt, string.Empty, 13f, false, OnSearchChanged);
            _searchInput.gameObject.AddComponent<LayoutElement>().preferredWidth = 180f;

            _filterHeroBtn = UiPrimitives.CreateButton("FilterHeroBtn", subRt, string.Empty, 13f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, OnToggleHeroFilter);
            _filterHeroBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 132f;

            // Scrollable Preset List
            Image listPanel = UiPrimitives.CreatePanel("ListPanel", _root, UiTheme.PanelBg, UiTheme.BorderSubtle, false);
            UiPrimitives.StretchFill(listPanel.rectTransform, 0f, 106f, 0f, 0f);
            ScrollRect scroll = UiPrimitives.CreateVerticalScrollView("PresetScroll", listPanel.transform, 6f, out _listContent);
            UiPrimitives.StretchFill((RectTransform)scroll.transform, 6f, 6f, 6f, 6f);
        }

        public void OnShow()
        {
            Refresh();
        }

        public void RefreshLocalization()
        {
            UiPrimitives.SetButtonLabel(_saveCurrentBtn, Loc.T("保存当前大厅配装", "Save Current Lobby"));
            UiPrimitives.SetButtonLabel(_clearDejavuBtn, Loc.T("清空既视感", "Clear Deja Vu"));
            UiPrimitives.SetButtonLabel(_undoBtn, Loc.T("撤销上次应用", "Undo Apply"));
            UiPrimitives.SetButtonLabel(_saveAliasBtn, Loc.T("命名当前槽位", "Label Slot"));
            SetPlaceholder(_nameInput, Loc.T("输入新预设名称（可留空自动命名）", "New preset name (optional)..."));
            SetPlaceholder(_aliasInput, Loc.T("当前 A-E 栏位别名", "Slot A-E display alias..."));
            SetPlaceholder(_searchInput, Loc.T("搜索名称 / 角色 / 标签", "Search name / hero / tag..."));
            UpdateFilterButtonLabel();
        }

        public void Refresh()
        {
            string heroKey = string.Empty;
            int slotIndex = 0;
            HeroLoadoutData loadout = null;
            string storageHero = string.Empty;
            bool inLobby = _mod.Lobby != null && _mod.Lobby.TryGetLobbyTarget(out heroKey, out slotIndex, out loadout, out storageHero);

            _saveCurrentBtn.interactable = inLobby;
            _clearDejavuBtn.interactable = inLobby;
            _saveAliasBtn.interactable = inLobby;
            _undoBtn.interactable = inLobby && _mod.Presets != null && _mod.Presets.HasUndoSnapshot;

            if (inLobby)
            {
                string heroName = GameLocalizationBridge.Shared.GetHeroName(heroKey);
                string alias = _mod.Presets.GetVanillaSlotAlias(heroKey, slotIndex);
                string slotLabel = LobbyPresetService.SlotLetter(slotIndex) + (string.IsNullOrEmpty(alias) ? string.Empty : (" · " + alias));
                _lobbySummaryText.text = string.Format(
                    Loc.T("当前大厅：{0} · 栏位 {1}", "Lobby: {0} · Slot {1}"),
                    heroName,
                    slotLabel);
            }
            else
            {
                _lobbySummaryText.text = Loc.T("不在大厅：可浏览、导出或管理预设（进入大厅后一键应用）", "Outside Lobby: browse & export presets (enter Lobby to apply)");
            }

            UpdateFilterButtonLabel();
            RebuildPresetList(inLobby ? heroKey : string.Empty);
        }

        private void RebuildPresetList(string activeHero)
        {
            UiPrimitives.ClearChildren(_listContent);
            string heroFilter = _filterCurrentHeroOnly && !string.IsNullOrEmpty(activeHero) ? activeHero : string.Empty;
            List<LobbyPresetData> items = _mod.Presets.GetAllSnapshot(heroFilter, _searchText, string.Empty);

            if (items.Count == 0)
            {
                TextMeshProUGUI empty = UiPrimitives.CreateText(
                    "EmptyText",
                    _listContent,
                    Loc.T("暂无已保存的配装预设。进入大厅配好星座/既视感/禁用/清醒梦后，点击上方“保存当前大厅配装”即可永久收藏。", "No saved presets yet. Configure your Traveler in the Lobby and click 'Save Current Lobby' to archive unlimited Cross-Save-safe presets."),
                    14f,
                    UiTheme.TextMuted,
                    TextAlignmentOptions.Center,
                    false);
                empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 72f;
                return;
            }

            for (int i = 0; i < items.Count; i++)
            {
                BuildPresetRow(items[i]);
            }
        }

        private void BuildPresetRow(LobbyPresetData preset)
        {
            Image card = UiPrimitives.CreatePanel("Preset_" + preset.Id, _listContent, UiTheme.CardBg, preset.Favorite ? UiTheme.BorderGold : UiTheme.BorderSubtle, false);
            card.gameObject.AddComponent<LayoutElement>().preferredHeight = 74f;

            HorizontalLayoutGroup hlg = card.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(10, 10, 6, 6);
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            // Hero Icon
            CachedIconInfo icon = UiIconCache.ResolveHero(preset.HeroKey);
            RectTransform iconBox = UiPrimitives.CreateRect("IconBox", card.transform);
            iconBox.gameObject.AddComponent<LayoutElement>().preferredWidth = 52f;
            Image iconImg = iconBox.gameObject.AddComponent<Image>();
            iconImg.sprite = icon.Sprite != null ? icon.Sprite : UiPrimitives.RoundedFill;
            iconImg.color = icon.Sprite != null ? Color.white : icon.Tint;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            // Info column
            RectTransform infoCol = UiPrimitives.CreateRect("Info", card.transform);
            LayoutElement infoLe = infoCol.gameObject.AddComponent<LayoutElement>();
            infoLe.flexibleWidth = 1f;
            VerticalLayoutGroup vlg = infoCol.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 2f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            string heroName = GameLocalizationBridge.Shared.GetHeroName(preset.HeroKey);
            string favMark = preset.Favorite ? "<color=#F4CC72>★ </color>" : string.Empty;
            TextMeshProUGUI titleTxt = UiPrimitives.CreateText(
                "Name",
                infoCol,
                favMark + "<b>" + preset.Name + "</b>  <color=#74D6FF>[" + heroName + "]</color>",
                15f,
                UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft,
                false);
            titleTxt.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;

            int starCount = preset.StarsDestruction.Count + preset.StarsLife.Count + preset.StarsImagination.Count + preset.StarsFlexible.Count;
            string meta = string.Format(
                Loc.T("星座 {0} · 禁用 {1} · 清醒梦 {2}", "Stars {0} · Bans {1} · Lucids {2}"),
                starCount,
                preset.BannedGameItems.Count,
                preset.LucidDreams.Count);
            if (preset.HasDejavu && !string.IsNullOrEmpty(preset.DejavuItemKey))
            {
                meta += " · " + GameLocalizationBridge.Shared.GetItemName(preset.DejavuItemKey);
            }
            if (preset.Planned != null && !preset.Planned.IsEmpty)
            {
                meta += " · <color=#5EE09C>" + Loc.T("含局内清单", "+Checklist") + "</color>";
            }
            TextMeshProUGUI subTxt = UiPrimitives.CreateText("Sub", infoCol, meta, 12.5f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, false);
            subTxt.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

            // Action buttons
            LobbyPresetData captured = preset;
            Button favBtn = UiPrimitives.CreateButton("Fav", card.transform, preset.Favorite ? "★" : "☆", 15f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, delegate
            {
                _mod.Presets.ToggleFavorite(captured.Id);
                Refresh();
            });
            favBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 36f;

            Button applyBtn = UiPrimitives.CreateButton("Apply", card.transform, Loc.T("预览/应用", "Apply"), 13f, UiTheme.PrimaryFill, UiTheme.PrimaryHover, UiTheme.BorderBright, delegate
            {
                if (_onRequestImportPreview != null) _onRequestImportPreview(captured.Clone());
            });
            applyBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 88f;

            Button copyCodeBtn = UiPrimitives.CreateButton("CopyCode", card.transform, Loc.T("复制码", "Code"), 13f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderGold, delegate
            {
                bool incCos = _mod.Config != null && _mod.Config.IncludeCosmeticsOnExport;
                string code = BuildCodeCodec.EncodeLobbyPreset(captured, incCos);
                if (ReflectionHelper.CopyToClipboard(code))
                {
                    _mod.SetStatus(string.Format(Loc.T("已复制 {0} 的构筑代码（{1} 字符）。", "Copied SC1-L code for {0} ({1} chars)."), captured.Name, code.Length));
                }
                else if (_onShowExport != null)
                {
                    _onShowExport(code, string.Empty);
                }
            });
            copyCodeBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 74f;

            Button dupBtn = UiPrimitives.CreateButton("Dup", card.transform, Loc.T("克隆", "Clone"), 12.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, delegate
            {
                _mod.Presets.Duplicate(captured.Id, null);
                _mod.SetStatus(Loc.T("已克隆配装预设。", "Duplicated preset."));
                Refresh();
            });
            dupBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 62f;

            Button delBtn = UiPrimitives.CreateButton("Del", card.transform, Loc.T("删除", "Del"), 12.5f, UiTheme.DangerFill, UiTheme.DangerHover, UiTheme.BorderSubtle, delegate
            {
                _mod.Presets.Delete(captured.Id);
                _mod.SetStatus(string.Format(Loc.T("已删除预设：{0}", "Deleted preset: {0}"), captured.Name));
                Refresh();
            });
            delBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 58f;
        }

        private void OnSaveCurrentClicked()
        {
            string requested = _nameInput != null ? _nameInput.text : string.Empty;
            bool includeCos = _mod.Config != null && _mod.Config.IncludeCosmeticsOnExport;
            LobbyPresetData preset = _mod.Lobby.CaptureCurrentLobbyPreset(requested, includeCos);
            if (preset == null)
            {
                _mod.SetStatus(Loc.T("仅可在大厅保存当前配装。", "Enter Lobby first to capture current loadout."));
                return;
            }
            LobbyPresetData saved = _mod.Presets.SaveOrUpdate(preset);
            if (_nameInput != null) _nameInput.text = string.Empty;
            _mod.SetStatus(string.Format(Loc.T("已保存配装预设：{0}", "Saved preset: {0}"), saved.Name));
            Refresh();
        }

        private void OnClearDejavuClicked()
        {
            string msg;
            _mod.Lobby.QuickClearDejavu(out msg);
            _mod.SetStatus(msg);
            Refresh();
        }

        private void OnUndoClicked()
        {
            _mod.Lobby.BeginUndoLastApply(_mod, delegate(bool ok, string msg)
            {
                _mod.SetStatus(msg);
                Refresh();
            });
        }

        private void OnSaveAliasClicked()
        {
            string heroKey;
            int slotIndex;
            HeroLoadoutData loadout;
            string storageHero;
            if (!_mod.Lobby.TryGetLobbyTarget(out heroKey, out slotIndex, out loadout, out storageHero)) return;
            string alias = _aliasInput != null ? _aliasInput.text : string.Empty;
            _mod.Presets.SetVanillaSlotAlias(heroKey, slotIndex, alias);
            if (_aliasInput != null) _aliasInput.text = string.Empty;
            _mod.SetStatus(string.Format(
                Loc.T("已更新栏位 {0} 别名（仅存本地，不改原版存档）。", "Updated local alias for slot {0} (Cross-Save untouched)."),
                LobbyPresetService.SlotLetter(slotIndex)));
            Refresh();
        }

        private void OnSearchChanged(string text)
        {
            _searchText = text ?? string.Empty;
            Refresh();
        }

        private void OnToggleHeroFilter()
        {
            _filterCurrentHeroOnly = !_filterCurrentHeroOnly;
            Refresh();
        }

        private void UpdateFilterButtonLabel()
        {
            UiPrimitives.SetButtonLabel(_filterHeroBtn, _filterCurrentHeroOnly
                ? Loc.T("筛选：当前角色", "Filter: Current")
                : Loc.T("筛选：全部角色", "Filter: All"));
            UiPrimitives.SetButtonFill(_filterHeroBtn, _filterCurrentHeroOnly ? UiTheme.PrimaryFill : UiTheme.SecondaryFill);
        }

        private static void SetPlaceholder(TMP_InputField field, string text)
        {
            if (field == null) return;
            TMP_Text ph = field.placeholder as TMP_Text;
            if (ph != null) ph.text = text;
        }
    }
}
