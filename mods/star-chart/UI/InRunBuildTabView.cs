using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsStarChart.Core;
using ShapeOfDreamsStarChart.Lobby;
using ShapeOfDreamsStarChart.Run;

namespace ShapeOfDreamsStarChart.UI
{
    /// <summary>
    /// Tab 3: Mid-Run Party Constellation &amp; Loadout Inspector (Self + all Teammates).
    /// Displays native StarEffect icons, 0.5x cross-slot penalty pills, Continue-Save restored fallback,
    /// full localized star descriptions, active Memories/Essences, and 1-click SC1-R export.
    /// </summary>
    internal sealed class InRunBuildTabView : IStarChartTabView
    {
        private readonly ShapeOfDreamsStarChart _mod;
        private readonly Action<string, string> _onShowExport;

        private RectTransform _root;
        private RectTransform _partyBar;
        private RectTransform _starsContent;
        private TextMeshProUGUI _detailTitle;
        private TextMeshProUGUI _detailBody;
        private TextMeshProUGUI _buildSummaryText;
        private Button _refreshBtn;
        private Button _copyRunCodeBtn;
        private Button _copyRunCardBtn;
        private Button _pinChecklistBtn;

        private List<PartyMemberBuildView> _party = new List<PartyMemberBuildView>();
        private int _selectedMemberIdx;

        public RectTransform Root { get { return _root; } }
        public bool IsCapturingHotkey { get { return false; } }

        public InRunBuildTabView(ShapeOfDreamsStarChart mod, Transform parent, Action<string, string> onShowExport)
        {
            _mod = mod;
            _onShowExport = onShowExport;
            Build(parent);
        }

        private void Build(Transform parent)
        {
            _root = UiPrimitives.CreateRect("InRunBuildTab", parent);
            UiPrimitives.StretchFill(_root, 0f, 0f, 0f, 0f);

            // Top bar: Party Member buttons + Export actions
            Image top = UiPrimitives.CreatePanel("PartyTopBar", _root, UiTheme.PanelBg, UiTheme.BorderSubtle, false);
            RectTransform topRt = top.rectTransform;
            topRt.anchorMin = new Vector2(0f, 1f);
            topRt.anchorMax = new Vector2(1f, 1f);
            topRt.pivot = new Vector2(0.5f, 1f);
            topRt.anchoredPosition = Vector2.zero;
            topRt.sizeDelta = new Vector2(0f, 46f);

            HorizontalLayoutGroup hlg = topRt.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(8, 8, 5, 5);
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            _partyBar = UiPrimitives.CreateRect("PartyButtons", topRt);
            LayoutElement pbLe = _partyBar.gameObject.AddComponent<LayoutElement>();
            pbLe.flexibleWidth = 1f;
            HorizontalLayoutGroup phlg = _partyBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            phlg.spacing = 6f;
            phlg.childControlWidth = true;
            phlg.childControlHeight = true;
            phlg.childForceExpandWidth = false;
            phlg.childForceExpandHeight = true;

            _refreshBtn = UiPrimitives.CreateButton("RefreshBtn", topRt, string.Empty, 12.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, Refresh);
            _refreshBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 78f;

            _copyRunCodeBtn = UiPrimitives.CreateButton("CopyRunCodeBtn", topRt, string.Empty, 12.5f, UiTheme.PrimaryFill, UiTheme.PrimaryHover, UiTheme.BorderBright, OnCopySelectedCode);
            _copyRunCodeBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 126f;

            _copyRunCardBtn = UiPrimitives.CreateButton("CopyRunCardBtn", topRt, string.Empty, 12.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderGold, OnCopySelectedCard);
            _copyRunCardBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 112f;

            _pinChecklistBtn = UiPrimitives.CreateButton("PinFromPartyBtn", topRt, string.Empty, 12.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, OnPinSelectedChecklist);
            _pinChecklistBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 118f;

            // Left column: Constellations list (52%)
            Image leftPanel = UiPrimitives.CreatePanel("StarsPanel", _root, UiTheme.PanelBg, UiTheme.BorderSubtle, false);
            RectTransform leftRt = leftPanel.rectTransform;
            leftRt.anchorMin = new Vector2(0f, 0f);
            leftRt.anchorMax = new Vector2(0.52f, 1f);
            leftRt.offsetMin = new Vector2(0f, 0f);
            leftRt.offsetMax = new Vector2(-6f, -54f);

            ScrollRect scroll = UiPrimitives.CreateVerticalScrollView("StarsScroll", leftRt, 5f, out _starsContent);
            UiPrimitives.StretchFill((RectTransform)scroll.transform, 6f, 6f, 6f, 6f);

            // Right top: Selected Star Details (48%, top half)
            Image rightTop = UiPrimitives.CreatePanel("StarDetailPanel", _root, UiTheme.PanelBg, UiTheme.BorderSubtle, false);
            RectTransform rtRt = rightTop.rectTransform;
            rtRt.anchorMin = new Vector2(0.52f, 0.46f);
            rtRt.anchorMax = new Vector2(1f, 1f);
            rtRt.offsetMin = new Vector2(6f, 4f);
            rtRt.offsetMax = new Vector2(0f, -54f);

            _detailTitle = UiPrimitives.CreateText("DetailTitle", rtRt, string.Empty, 16f, UiTheme.AccentGold, TextAlignmentOptions.MidlineLeft, true);
            _detailTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            _detailTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            _detailTitle.rectTransform.pivot = new Vector2(0.5f, 1f);
            _detailTitle.rectTransform.anchoredPosition = new Vector2(0f, -8f);
            _detailTitle.rectTransform.sizeDelta = new Vector2(-20f, 28f);

            _detailBody = UiPrimitives.CreateText("DetailBody", rtRt, string.Empty, 13.5f, UiTheme.TextPrimary, TextAlignmentOptions.TopLeft, false);
            UiPrimitives.StretchFill(_detailBody.rectTransform, 12f, 40f, 12f, 10f);

            // Right bottom: Active Memories & Socketed Essences (48%, bottom half)
            Image rightBot = UiPrimitives.CreatePanel("LoadoutSummaryPanel", _root, UiTheme.PanelBg, UiTheme.BorderSubtle, false);
            RectTransform rbRt = rightBot.rectTransform;
            rbRt.anchorMin = new Vector2(0.52f, 0f);
            rbRt.anchorMax = new Vector2(1f, 0.46f);
            rbRt.offsetMin = new Vector2(6f, 0f);
            rbRt.offsetMax = new Vector2(0f, -4f);

            RectTransform summaryContent;
            ScrollRect sumScroll = UiPrimitives.CreateVerticalScrollView("BuildSummaryScroll", rbRt, 2f, out summaryContent);
            UiPrimitives.StretchFill((RectTransform)sumScroll.transform, 8f, 8f, 8f, 8f);
            _buildSummaryText = UiPrimitives.CreateText("BuildSummaryText", summaryContent, string.Empty, 13f, UiTheme.TextPrimary, TextAlignmentOptions.TopLeft, false);
            _buildSummaryText.overflowMode = TextOverflowModes.Overflow;
        }

        public void OnShow()
        {
            Refresh();
        }

        public void RefreshLocalization()
        {
            UiPrimitives.SetButtonLabel(_refreshBtn, Loc.T("刷新", "Refresh"));
            UiPrimitives.SetButtonLabel(_copyRunCodeBtn, Loc.T("复制单局码", "Copy SC1-R"));
            UiPrimitives.SetButtonLabel(_copyRunCardBtn, Loc.T("复制图文卡", "Copy Card"));
            UiPrimitives.SetButtonLabel(_pinChecklistBtn, Loc.T("置顶为清单", "Pin Checklist"));
        }

        public void Refresh()
        {
            UiPrimitives.ClearChildren(_partyBar);
            UiPrimitives.ClearChildren(_starsContent);

            _party = MidRunBuildInspector.InspectParty();
            bool hasParty = _party.Count > 0;
            _copyRunCodeBtn.interactable = hasParty;
            _copyRunCardBtn.interactable = hasParty;
            _pinChecklistBtn.interactable = hasParty;

            if (!hasParty)
            {
                _detailTitle.text = Loc.T("局内队伍与星座查看器", "Mid-Run Party & Constellation Viewer");
                _detailBody.text = Loc.T("进入对局后，可在此随时查看自己与所有队友的星座配置（含跨槽 0.5× 衰减标记与续档兼容）、记忆与精粹，并一键导出 SC1-R 构筑代码。", "Enter a run to inspect your own and teammates' Constellations (with 0.5x cross-slot penalties & Continue-Save fallback), Memories, and Essences, or export SC1-R snapshots.");
                _buildSummaryText.text = string.Empty;
                return;
            }

            if (_selectedMemberIdx < 0 || _selectedMemberIdx >= _party.Count) _selectedMemberIdx = 0;

            for (int i = 0; i < _party.Count; i++)
            {
                int idx = i;
                PartyMemberBuildView m = _party[i];
                string heroName = GameLocalizationBridge.Shared.GetHeroName(m.HeroKey);
                string label = m.PlayerName + " (" + heroName + ")";
                Button btn = UiPrimitives.CreateButton(
                    "Member_" + i,
                    _partyBar,
                    label,
                    12.5f,
                    i == _selectedMemberIdx ? UiTheme.PrimaryFill : UiTheme.SecondaryFill,
                    UiTheme.PrimaryHover,
                    i == _selectedMemberIdx ? UiTheme.BorderGold : UiTheme.BorderSubtle,
                    delegate { _selectedMemberIdx = idx; Refresh(); });
                btn.gameObject.AddComponent<LayoutElement>().preferredWidth = 156f;
            }

            RenderMember(_party[_selectedMemberIdx]);
        }

        private void RenderMember(PartyMemberBuildView m)
        {
            string heroName = GameLocalizationBridge.Shared.GetHeroName(m.HeroKey);
            _detailTitle.text = m.PlayerName + " · " + heroName + " Lv." + m.HeroLevel;
            if (m.IsRestoredLoadout)
            {
                _detailBody.text = Loc.T("（已自动从续档状态效果还原星座列表）点击左侧任意星座查看完整数值说明。", "(Restored Continue-Save detected: reading live StarEffects) Click any Star on the left to inspect full localized effects.");
            }
            else
            {
                _detailBody.text = Loc.T("点击左侧任意星座查看完整等级与衰减后说明。", "Click any Star on the left to inspect its full scaled description.");
            }

            if (m.Stars.Count == 0)
            {
                TextMeshProUGUI empty = UiPrimitives.CreateText("NoStars", _starsContent, Loc.T("该旅行者当前未装备任何星座。", "No Constellations equipped on this Traveler."), 13.5f, UiTheme.TextMuted, TextAlignmentOptions.Center, false);
                empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 48f;
            }
            else
            {
                for (int i = 0; i < m.Stars.Count; i++)
                {
                    AddStarRow(m.Stars[i]);
                }
            }

            // Build summary (Memories + Socketed Essences)
            StringBuilder sb = new StringBuilder(384);
            sb.Append("<color=#F4CC72><b>").Append(Loc.T("局内记忆与精粹", "Equipped Memories & Essences")).AppendLine("</b></color>");
            Dictionary<SkillSlotLocation, List<RunGemEntry>> bySlot = new Dictionary<SkillSlotLocation, List<RunGemEntry>>();
            for (int i = 0; i < m.Gems.Count; i++)
            {
                RunGemEntry g = m.Gems[i];
                List<RunGemEntry> list;
                if (!bySlot.TryGetValue(g.SkillLocation, out list))
                {
                    list = new List<RunGemEntry>();
                    bySlot[g.SkillLocation] = list;
                }
                list.Add(g);
            }

            for (int i = 0; i < m.Skills.Count; i++)
            {
                RunSkillEntry sk = m.Skills[i];
                sb.Append("<color=#74D6FF><b>[").Append(BuildCardFormatter.SlotCode(sk.Location)).Append("]</b></color> ")
                  .Append(GameLocalizationBridge.Shared.GetSkillName(sk.SkillKey))
                  .Append(" <color=#B4C2DC>+").Append(sk.Level).AppendLine("</color>");
                List<RunGemEntry> attached;
                if (bySlot.TryGetValue(sk.Location, out attached) && attached.Count > 0)
                {
                    for (int j = 0; j < attached.Count; j++)
                    {
                        sb.Append("    ◆ ").Append(GameLocalizationBridge.Shared.GetGemName(attached[j].GemKey))
                          .Append(" <color=#F4CC72>").Append(attached[j].Quality).AppendLine("%</color>");
                    }
                }
            }
            _buildSummaryText.text = sb.ToString().TrimEnd();
        }

        private void AddStarRow(InspectedStarRow star)
        {
            Color catCol = UiTheme.GetStarColor(star.NativeCategory);
            Button btn = UiPrimitives.CreateButton("Star_" + star.StarKey, _starsContent, string.Empty, 13f, UiTheme.CardBg, UiTheme.CardHover, new Color(catCol.r, catCol.g, catCol.b, 0.55f), delegate
            {
                ShowStarDetail(star);
            });
            btn.gameObject.AddComponent<LayoutElement>().preferredHeight = 46f;

            // Replace centered default label with icon + star text
            TMP_Text oldLbl = btn.GetComponentInChildren<TMP_Text>(true);
            if (oldLbl != null) oldLbl.text = string.Empty;

            CachedIconInfo icon = UiIconCache.ResolveStar(star.StarKey);
            RectTransform iconRt = UiPrimitives.CreateRect("Icon", btn.transform);
            iconRt.anchorMin = new Vector2(0f, 0.5f);
            iconRt.anchorMax = new Vector2(0f, 0.5f);
            iconRt.pivot = new Vector2(0f, 0.5f);
            iconRt.anchoredPosition = new Vector2(10f, 0f);
            iconRt.sizeDelta = new Vector2(30f, 30f);
            Image img = iconRt.gameObject.AddComponent<Image>();
            img.sprite = icon.Sprite != null ? icon.Sprite : UiPrimitives.RoundedFill;
            img.color = catCol;
            img.preserveAspect = true;
            img.raycastTarget = false;

            string penalty = star.IsPenalized ? "  <color=#F6B64C>[0.5x]</color>" : string.Empty;
            string lvText = star.MaxLevel > 1 ? (" <color=#B4C2DC>" + star.Level + "/" + star.MaxLevel + "</color>") : string.Empty;
            TextMeshProUGUI txt = UiPrimitives.CreateText(
                "StarTxt",
                btn.transform,
                "<b>" + star.DisplayName + "</b>" + lvText + penalty,
                13.5f,
                UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft,
                false);
            UiPrimitives.StretchFill(txt.rectTransform, 48f, 2f, 10f, 2f);
        }

        private void ShowStarDetail(InspectedStarRow star)
        {
            string penaltyNote = star.IsPenalized
                ? "\n<color=#F6B64C>" + Loc.T("跨色槽位衰减：当前效果强度 50%（0.5×）", "Cross-slot penalty: active strength is 50% (0.5x)") + "</color>"
                : string.Empty;
            _detailTitle.text = star.DisplayName + "  (Lv." + star.Level + "/" + star.MaxLevel + ")";
            _detailBody.text = (string.IsNullOrEmpty(star.Description) ? star.StarKey : star.Description) + penaltyNote;
        }

        private PartyMemberBuildView GetSelectedMember()
        {
            if (_party == null || _selectedMemberIdx < 0 || _selectedMemberIdx >= _party.Count) return null;
            return _party[_selectedMemberIdx];
        }

        private void OnCopySelectedCode()
        {
            PartyMemberBuildView m = GetSelectedMember();
            if (m == null || m.Snapshot == null) return;
            string code = BuildCodeCodec.EncodeRunSnapshot(m.Snapshot);
            if (ReflectionHelper.CopyToClipboard(code))
            {
                _mod.SetStatus(string.Format(Loc.T("已复制 {0} 的单局构筑代码 SC1-R。", "Copied SC1-R snapshot code for {0}."), m.PlayerName));
            }
            else if (_onShowExport != null)
            {
                _onShowExport(code, string.Empty);
            }
        }

        private void OnCopySelectedCard()
        {
            PartyMemberBuildView m = GetSelectedMember();
            if (m == null || m.Snapshot == null) return;
            string code = BuildCodeCodec.EncodeRunSnapshot(m.Snapshot);
            BuildCardFormat fmt = _mod.Config != null ? _mod.Config.DefaultCardFormat : BuildCardFormat.Plain;
            string card = BuildCardFormatter.FormatRunCard(m.Snapshot, code, fmt, GameLocalizationBridge.Shared, GameLocalizationBridge.CreateLocalizedCardLabels());
            if (ReflectionHelper.CopyToClipboard(card))
            {
                _mod.SetStatus(string.Format(Loc.T("已复制 {0} 的多语言图文构筑卡。", "Copied localized Build Card for {0}."), m.PlayerName));
            }
            else if (_onShowExport != null)
            {
                _onShowExport(code, card);
            }
        }

        private void OnPinSelectedChecklist()
        {
            PartyMemberBuildView m = GetSelectedMember();
            if (m == null || m.Snapshot == null) return;
            LobbyPresetData conv = BuildCodeCodec.ConvertRunToLobbyPreset(m.Snapshot, m.PlayerName);
            if (conv == null || conv.Planned == null || conv.Planned.IsEmpty) return;
            _mod.Unlocks.SetActiveChecklist(conv.Planned, m.PlayerName);
            if (_mod.Config != null)
            {
                _mod.Config.ActiveChecklistCode = BuildCodeCodec.EncodeRunSnapshot(m.Snapshot);
                _mod.SaveConfigSilent();
            }
            _mod.SetStatus(string.Format(Loc.T("已将 {0} 的构筑置顶为局内清单。", "Pinned {0}'s build as mid-run checklist."), m.PlayerName));
        }
    }
}
