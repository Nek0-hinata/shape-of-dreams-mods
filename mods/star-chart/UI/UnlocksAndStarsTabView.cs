using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsStarChart.Core;
using ShapeOfDreamsStarChart.Lobby;
using ShapeOfDreamsStarChart.Run;

namespace ShapeOfDreamsStarChart.UI
{
    /// <summary>
    /// Tab 4: Way of Stars 9-Traveler Mastery/Story-Node Matrix + Live Unlock / Reverie / Secret Boss Pinboard (1-5 goals).
    /// Strictly read-only over DewProfile.storyNodes, TravelerStoryPresenter, AchievementManager, and QuestManager.
    /// </summary>
    internal sealed class UnlocksAndStarsTabView : IStarChartTabView
    {
        private readonly ShapeOfDreamsStarChart _mod;
        private RectTransform _root;
        private RectTransform _wayContent;
        private RectTransform _goalsContent;
        private TextMeshProUGUI _wayHeader;
        private TextMeshProUGUI _goalsHeader;
        private Button _refreshBtn;
        private Button _clearChecklistBtn;

        public RectTransform Root { get { return _root; } }
        public bool IsCapturingHotkey { get { return false; } }

        public UnlocksAndStarsTabView(ShapeOfDreamsStarChart mod, Transform parent)
        {
            _mod = mod;
            Build(parent);
        }

        private void Build(Transform parent)
        {
            _root = UiPrimitives.CreateRect("UnlocksTab", parent);
            UiPrimitives.StretchFill(_root, 0f, 0f, 0f, 0f);

            // Top bar
            Image top = UiPrimitives.CreatePanel("UnlocksTop", _root, UiTheme.PanelBg, UiTheme.BorderSubtle, false);
            RectTransform topRt = top.rectTransform;
            topRt.anchorMin = new Vector2(0f, 1f);
            topRt.anchorMax = new Vector2(1f, 1f);
            topRt.pivot = new Vector2(0.5f, 1f);
            topRt.anchoredPosition = Vector2.zero;
            topRt.sizeDelta = new Vector2(0f, 44f);

            HorizontalLayoutGroup hlg = topRt.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(10, 10, 5, 5);
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            _wayHeader = UiPrimitives.CreateText("WayHdr", topRt, string.Empty, 14f, UiTheme.AccentGold, TextAlignmentOptions.MidlineLeft, true);
            _wayHeader.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            _clearChecklistBtn = UiPrimitives.CreateButton("ClearChecklist", topRt, string.Empty, 12.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, delegate
            {
                _mod.Unlocks.ClearActiveChecklist();
                if (_mod.Config != null)
                {
                    _mod.Config.ActiveChecklistCode = string.Empty;
                    _mod.SaveConfigSilent();
                }
                _mod.SetStatus(Loc.T("已清除置顶的局内构筑清单。", "Cleared pinned mid-run build checklist."));
            });
            _clearChecklistBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 148f;

            _refreshBtn = UiPrimitives.CreateButton("RefreshUnlocks", topRt, string.Empty, 12.5f, UiTheme.PrimaryFill, UiTheme.PrimaryHover, UiTheme.BorderBright, delegate
            {
                _mod.Unlocks.ForceRefreshNow();
                Refresh();
            });
            _refreshBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 90f;

            // Left: Way of Stars 9-Traveler Matrix (48%)
            Image leftPanel = UiPrimitives.CreatePanel("WayPanel", _root, UiTheme.PanelBg, UiTheme.BorderSubtle, false);
            RectTransform lRt = leftPanel.rectTransform;
            lRt.anchorMin = new Vector2(0f, 0f);
            lRt.anchorMax = new Vector2(0.48f, 1f);
            lRt.offsetMin = Vector2.zero;
            lRt.offsetMax = new Vector2(-6f, -52f);

            ScrollRect wayScroll = UiPrimitives.CreateVerticalScrollView("WayScroll", lRt, 5f, out _wayContent);
            UiPrimitives.StretchFill((RectTransform)wayScroll.transform, 6f, 6f, 6f, 6f);

            // Right: Unlock / Reverie / Secret Pinboard (52%)
            Image rightPanel = UiPrimitives.CreatePanel("GoalsPanel", _root, UiTheme.PanelBg, UiTheme.BorderSubtle, false);
            RectTransform rRt = rightPanel.rectTransform;
            rRt.anchorMin = new Vector2(0.48f, 0f);
            rRt.anchorMax = new Vector2(1f, 1f);
            rRt.offsetMin = new Vector2(6f, 0f);
            rRt.offsetMax = new Vector2(0f, -52f);

            _goalsHeader = UiPrimitives.CreateText("GoalsHdr", rRt, string.Empty, 13.5f, UiTheme.AccentCyan, TextAlignmentOptions.MidlineLeft, true);
            _goalsHeader.rectTransform.anchorMin = new Vector2(0f, 1f);
            _goalsHeader.rectTransform.anchorMax = new Vector2(1f, 1f);
            _goalsHeader.rectTransform.pivot = new Vector2(0.5f, 1f);
            _goalsHeader.rectTransform.anchoredPosition = new Vector2(0f, -6f);
            _goalsHeader.rectTransform.sizeDelta = new Vector2(-16f, 24f);

            ScrollRect goalScroll = UiPrimitives.CreateVerticalScrollView("GoalsScroll", rRt, 5f, out _goalsContent);
            UiPrimitives.StretchFill((RectTransform)goalScroll.transform, 6f, 34f, 6f, 6f);
        }

        public void OnShow()
        {
            _mod.Unlocks.ForceRefreshNow();
            Refresh();
        }

        public void RefreshLocalization()
        {
            UiPrimitives.SetButtonLabel(_refreshBtn, Loc.T("刷新", "Refresh"));
            UiPrimitives.SetButtonLabel(_clearChecklistBtn, Loc.T("清除构筑清单", "Clear Checklist"));
        }

        public void Refresh()
        {
            CompendiumProgressSummary comp = _mod.Unlocks.Compendium;
            _wayHeader.text = string.Format(
                Loc.T("星之路与图鉴 · 记忆 {0}/{1} · 精粹 {2}/{3} · 遗物 {4}/{5} · 清醒梦 {6}/{7}",
                      "Way of Stars & Compendium · Mem {0}/{1} · Ess {2}/{3} · Art {4}/{5} · Lucid {6}/{7}"),
                comp.SkillsDiscovered, comp.SkillsTotal,
                comp.GemsDiscovered, comp.GemsTotal,
                comp.ArtifactsDiscovered, comp.ArtifactsTotal,
                comp.LucidDreamsUnlocked, comp.LucidDreamsTotal);

            int pinCount = _mod.Config != null && _mod.Config.PinnedGoalIds != null ? _mod.Config.PinnedGoalIds.Count : 0;
            int maxPins = _mod.Config != null ? _mod.Config.MaxPinnedGoals : 5;
            _goalsHeader.text = string.Format(
                Loc.T("局内追踪看板（已置顶 {0}/{1} · 按 Shift+F4 在战斗中常驻查看）",
                      "In-Run Unlock Pinboard (Pinned {0}/{1} · Shift+F4 overlay)"),
                pinCount, maxPins);

            RebuildWayOfStarsList();
            RebuildGoalsList();
        }

        private void RebuildWayOfStarsList()
        {
            UiPrimitives.ClearChildren(_wayContent);
            List<TravelerWayOfStarsRow> rows = WayOfStarsAdapter.ReadAllTravelers();
            if (rows.Count == 0)
            {
                TextMeshProUGUI empty = UiPrimitives.CreateText("NoProfile", _wayContent, Loc.T("尚未加载存档数据。", "Profile data not loaded yet."), 13.5f, UiTheme.TextMuted, TextAlignmentOptions.Center, false);
                empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 44f;
                return;
            }

            for (int i = 0; i < rows.Count; i++)
            {
                TravelerWayOfStarsRow r = rows[i];
                Image card = UiPrimitives.CreatePanel("Way_" + r.HeroKey, _wayContent, UiTheme.CardBg, r.PolarisNodeUnlocked ? UiTheme.BorderGold : UiTheme.BorderSubtle, false);
                card.gameObject.AddComponent<LayoutElement>().preferredHeight = 62f;

                string heroName = GameLocalizationBridge.Shared.GetHeroName(r.HeroKey);
                string lockTag = r.IsUnlocked ? string.Empty : (" <color=#F6B64C>[" + Loc.T("未解锁", "Locked") + "]</color>");
                string polarisTag = r.PolarisNodeUnlocked
                    ? (" <color=#5EE09C>[" + Loc.T("可破雕像", "Polaris Ready") + "]</color>")
                    : string.Empty;
                string claimTag = r.StoryNodesClaimable > 0
                    ? (" <color=#F4CC72>+" + r.StoryNodesClaimable + "!</color>")
                    : string.Empty;

                string line1 = "<b>" + heroName + "</b>" + lockTag + "  <color=#74D6FF>Lv." + r.MasteryLevel + "</color>  ·  " +
                               string.Format(Loc.T("迷失域 {0}/{1}", "Limbo {0}/{1}"), r.CompletedLimboDepth, r.MaxLimboDepth) + polarisTag;

                string storyPart = r.StoryNodesTotal > 0
                    ? string.Format(Loc.T("星之路 {0}/{1}", "Story {0}/{1}"), r.StoryNodesUnlocked, r.StoryNodesTotal) + claimTag
                    : string.Format(Loc.T("熟练度 {0}/{1}", "XP {0}/{1}"), r.CurrentMasteryPoints, Math.Max(1L, r.NextLevelMasteryPoints));

                string slotPart = string.Format(Loc.T("星座槽 {0}/{1}", "Star Slots {0}/{1}"), r.UnlockedStarSlots, r.MaxStarSlots);
                if (r.UnlockedStarSlots < r.MaxStarSlots && r.NextSlotRequiredLevel > 0)
                {
                    slotPart += string.Format(Loc.T("（下槽 Lv.{0}/{1}星尘）", " (Next Lv.{0}/{1} Dust)"), r.NextSlotRequiredLevel, r.NextSlotRequiredStardust);
                }

                TextMeshProUGUI txt = UiPrimitives.CreateText("Txt", card.transform, line1 + "\n<color=#B4C2DC>" + storyPart + "  ·  " + slotPart + "</color>", 12.8f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
                UiPrimitives.StretchFill(txt.rectTransform, 10f, 4f, 10f, 4f);
            }
        }

        private void RebuildGoalsList()
        {
            UiPrimitives.ClearChildren(_goalsContent);
            IList<TrackedGoalState> goals = _mod.Unlocks.AllGoals;
            if (goals == null || goals.Count == 0)
            {
                TextMeshProUGUI empty = UiPrimitives.CreateText("NoGoals", _goalsContent, Loc.T("暂无待追踪的成就、幻想或隐藏前置。", "No active Achievements, Reveries, or Secret Goals."), 13.5f, UiTheme.TextMuted, TextAlignmentOptions.Center, false);
                empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 48f;
                return;
            }

            int shown = Math.Min(goals.Count, 60);
            for (int i = 0; i < shown; i++)
            {
                TrackedGoalState g = goals[i];
                Image card = UiPrimitives.CreatePanel("Goal_" + i, _goalsContent, UiTheme.CardBg, g.Pinned ? UiTheme.BorderGold : UiTheme.BorderSubtle, false);
                card.gameObject.AddComponent<LayoutElement>().preferredHeight = 46f;

                HorizontalLayoutGroup hlg = card.gameObject.AddComponent<HorizontalLayoutGroup>();
                hlg.padding = new RectOffset(10, 8, 4, 4);
                hlg.spacing = 8f;
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                hlg.childForceExpandWidth = false;
                hlg.childForceExpandHeight = true;

                string kindColor = g.Kind == TrackedGoalKind.SecretBoss ? "#F4CC72" : (g.Kind == TrackedGoalKind.Reverie ? "#B694FF" : "#74D6FF");
                string doneMark = g.Completed ? "<color=#5EE09C>[✓]</color> " : string.Empty;
                TextMeshProUGUI txt = UiPrimitives.CreateText(
                    "Txt",
                    card.transform,
                    doneMark + "<color=" + kindColor + "><b>" + g.DisplayTitle + "</b></color>  <color=#B4C2DC>" + g.SubText + "</color>",
                    12.8f,
                    UiTheme.TextPrimary,
                    TextAlignmentOptions.MidlineLeft,
                    false);
                txt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

                string capturedId = g.GoalId;
                bool isPinned = g.Pinned;
                Button pinBtn = UiPrimitives.CreateButton(
                    "PinBtn",
                    card.transform,
                    isPinned ? Loc.T("已置顶", "Pinned") : Loc.T("置顶", "Pin"),
                    12f,
                    isPinned ? UiTheme.PrimaryFill : UiTheme.SecondaryFill,
                    UiTheme.PrimaryHover,
                    isPinned ? UiTheme.BorderGold : UiTheme.BorderSubtle,
                    delegate { TogglePin(capturedId); });
                pinBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 74f;
            }
        }

        private void TogglePin(string goalId)
        {
            if (_mod.Config == null || string.IsNullOrEmpty(goalId)) return;
            if (_mod.Config.PinnedGoalIds == null) _mod.Config.PinnedGoalIds = new List<string>();

            int idx = _mod.Config.PinnedGoalIds.IndexOf(goalId);
            if (idx >= 0)
            {
                _mod.Config.PinnedGoalIds.RemoveAt(idx);
            }
            else
            {
                int cap = _mod.Config.MaxPinnedGoals;
                if (cap < 1) cap = 1;
                if (cap > 5) cap = 5;
                if (_mod.Config.PinnedGoalIds.Count >= cap)
                {
                    _mod.SetStatus(string.Format(Loc.T("最多同时置顶 {0} 个目标，请先取消一个。", "Maximum {0} pinned goals reached; unpin one first."), cap));
                    return;
                }
                _mod.Config.PinnedGoalIds.Add(goalId);
            }

            _mod.SaveConfigSilent();
            _mod.Unlocks.ForceRefreshNow();
            Refresh();
        }
    }
}
