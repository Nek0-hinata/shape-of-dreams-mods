using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Tab 1: Upgrade Advisor, Free 1-Way / 2-Way Socket Optimizer, Dream Dust Budget Planner,
    /// and Calibrated vs Cold-Start Ranking with Dust / Gold / Free Cost Badges.
    /// </summary>
    internal sealed class AdvisorTabView
    {
        private readonly CombatInsightWindow _host;
        private readonly ShapeOfDreamsSkillControl _mod;

        private readonly TextMeshProUGUI _advisorHint;
        private readonly Button _advSortDpsBtn;
        private readonly Button _advSortRoiBtn;
        private readonly Button _advStep50Btn;
        private readonly Button _advStep100Btn;
        private readonly Button _advRefreshBtn;
        private readonly ScrollRect _scroll;
        private readonly Transform _content;

        private readonly TextMeshProUGUI _swapHeader;
        private readonly List<SwapCardView> _swapPool = new List<SwapCardView>();

        private readonly GameObject _budgetCard;
        private readonly TextMeshProUGUI _budgetTitle;
        private readonly TextMeshProUGUI _budgetBody;

        private readonly TextMeshProUGUI _advCalHeader;
        private readonly List<AdvisorCardView> _advisorPool = new List<AdvisorCardView>();
        private readonly TextMeshProUGUI _advColdHeader;
        private readonly TextMeshProUGUI _advisorEmptyNote;

        // Cached computation keyed by (EpochVersion, Dust, Gold, Step, SortMode, Language)
        private string _lastRenderKey;

        private sealed class SwapCardView
        {
            public GameObject Root;
            public Image IconBorder;
            public Image Icon;
            public TextMeshProUGUI Glyph;
            public TextMeshProUGUI Title;
            public TextMeshProUGUI Sub;
            public TextMeshProUGUI Gain;
        }

        private sealed class AdvisorCardView
        {
            public GameObject Root;
            public Image Bg;
            public Outline Outline;
            public TextMeshProUGUI Rank;
            public Image IconBorder;
            public Image Icon;
            public TextMeshProUGUI Glyph;
            public TextMeshProUGUI Title;
            public TextMeshProUGUI Details;
            public RectTransform[] BarSegs;
            public Image BarImg;
            public TextMeshProUGUI Score;
            public TextMeshProUGUI ScoreSub;
        }

        public AdvisorTabView(CombatInsightWindow host, Transform pageRoot)
        {
            _host = host;
            _mod = host.Mod;

            GameObject advTop = UiFactory.Horizontal("AdvTop", pageRoot, 6f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(advTop, -1f, 32f, 1f, 0f);
            _advisorHint = UiFactory.Text("AdvHint", advTop.transform, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
            UiFactory.SetLayout(_advisorHint.gameObject, -1f, -1f, 1f, 0f);

            _advSortDpsBtn = UiFactory.Button("SortDps", advTop.transform, string.Empty, 11.5f, 94f, 26f, delegate
            {
                _mod.Config.AdvisorSortMode = AdvisorSortModes.BuildDps;
                InvalidateCache();
                RefreshButtons();
                Refresh(true);
            });
            _advSortRoiBtn = UiFactory.Button("SortRoi", advTop.transform, string.Empty, 11.5f, 108f, 26f, delegate
            {
                _mod.Config.AdvisorSortMode = AdvisorSortModes.DustRoi;
                InvalidateCache();
                RefreshButtons();
                Refresh(true);
            });
            _advStep50Btn = UiFactory.Button("Step50", advTop.transform, "+50%", 11.5f, 64f, 26f, delegate
            {
                _mod.Config.AdvisorGemQualityStep = 50;
                InvalidateCache();
                RefreshButtons();
                Refresh(true);
            });
            _advStep100Btn = UiFactory.Button("Step100", advTop.transform, "+100%", 11.5f, 70f, 26f, delegate
            {
                _mod.Config.AdvisorGemQualityStep = 100;
                InvalidateCache();
                RefreshButtons();
                Refresh(true);
            });
            _advRefreshBtn = UiFactory.Button("AdvRefresh", advTop.transform, string.Empty, 11.5f, 104f, 26f, delegate
            {
                InvalidateCache();
                Refresh(true);
            });

            GameObject scrollGo;
            _scroll = UiFactory.ScrollView(pageRoot, "AdvisorScroll", out scrollGo, out _content);
            UiFactory.SetLayout(scrollGo, -1f, -1f, 1f, 1f);

            _swapHeader = UiFactory.Text("SwapHeader", _content, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Gold, true, false);
            UiFactory.SetLayout(_swapHeader.gameObject, -1f, 22f, 1f, 0f);
            _swapHeader.gameObject.SetActive(false);

            // Dream Dust Budget Plan card
            _budgetCard = UiFactory.Card("DustBudgetCard", _content, new Color(0.082f, 0.116f, 0.150f, 0.96f), false);
            Outline bOut = _budgetCard.AddComponent<Outline>();
            bOut.effectColor = new Color(UiTheme.Accent.r, UiTheme.Accent.g, UiTheme.Accent.b, 0.50f);
            bOut.effectDistance = new Vector2(1f, -1f);
            VerticalLayoutGroup bvl = _budgetCard.AddComponent<VerticalLayoutGroup>();
            bvl.spacing = 4f;
            bvl.padding = new RectOffset(12, 12, 8, 8);
            bvl.childControlWidth = true;
            bvl.childControlHeight = true;
            bvl.childForceExpandWidth = true;
            bvl.childForceExpandHeight = false;
            ContentSizeFitter bcsf = _budgetCard.AddComponent<ContentSizeFitter>();
            bcsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _budgetTitle = UiFactory.Text("BudgetTitle", _budgetCard.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            _budgetBody = UiFactory.Text("BudgetBody", _budgetCard.transform, string.Empty, 11.5f, TextAlignmentOptions.TopLeft, UiTheme.Text, false, true);
            _budgetCard.SetActive(false);

            _advCalHeader = UiFactory.Text("CalHeader", _content, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            UiFactory.SetLayout(_advCalHeader.gameObject, -1f, 22f, 1f, 0f);
            _advCalHeader.gameObject.SetActive(false);

            _advColdHeader = UiFactory.Text("ColdHeader", _content, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, true, false);
            UiFactory.SetLayout(_advColdHeader.gameObject, -1f, 22f, 1f, 0f);
            _advColdHeader.gameObject.SetActive(false);

            _advisorEmptyNote = UiFactory.Text("AdvEmpty", _content, string.Empty, 12f, TextAlignmentOptions.Center, UiTheme.TextMuted, false, true);
            UiFactory.SetLayout(_advisorEmptyNote.gameObject, -1f, 36f, 1f, 0f);
        }

        public void InvalidateCache()
        {
            _lastRenderKey = null;
        }

        public void ResetScroll()
        {
            UiFactory.ResetScrollTop(_scroll);
        }

        public void RefreshLocalization()
        {
            _swapHeader.text = Loc.T("★ 零成本换槽优化建议", "★ FREE SOCKET OPTIMIZER");
            _advCalHeader.text = Loc.T("实战校准升级榜", "CALIBRATED UPGRADES");
            _advColdHeader.text = Loc.T("理论冷启动参考（暂无实战样本）", "COLD-START REFERENCE (NO LIVE DATA)");
            UiFactory.SetButtonText(_advRefreshBtn, Loc.T("刷新推演", "Refresh"));
            UiFactory.SetButtonText(_advSortDpsBtn, Loc.T("整套 DPS", "Build DPS"));
            UiFactory.SetButtonText(_advSortRoiBtn, Loc.T("梦尘性价比", "Dust ROI"));
            _advisorHint.text = Loc.T("对已装备记忆 (+1级) 与精粹进行反事实收益排名。", "Ranks equipped skills (+1 Lv) & essences by counterfactual gain.");
            InvalidateCache();
        }

        public void RefreshButtons()
        {
            UiFactory.SetButtonSelected(_advStep50Btn, _mod.Config.AdvisorGemQualityStep <= 75);
            UiFactory.SetButtonSelected(_advStep100Btn, _mod.Config.AdvisorGemQualityStep > 75);
            bool byRoi = _mod.Config.AdvisorSortMode == AdvisorSortModes.DustRoi;
            UiFactory.SetButtonSelected(_advSortDpsBtn, !byRoi);
            UiFactory.SetButtonSelected(_advSortRoiBtn, byRoi);
        }

        public bool Refresh(bool force)
        {
            DewPlayer player = DewPlayer.local;
            Hero hero = player != null ? player.hero : null;
            if (hero == null || hero.Skill == null)
            {
                _lastRenderKey = null;
                HidePools();
                _advisorEmptyNote.gameObject.SetActive(true);
                _advisorEmptyNote.text = Loc.T("进入对局后自动对全身记忆与精粹进行收益排名。", "Enter a run to rank all equipped skills & essences.");
                return false;
            }

            string pk = IdentityResolver.PlayerKey(player);
            PlayerEpochSnapshot ep = _mod.Combat.Epochs.GetSnapshot(pk);
            int epVer = ep != null ? ep.EpochVersion : -1;
            int dust = 0;
            int gold = 0;
            try { dust = player.dreamDust; gold = player.gold; } catch { }

            string key = pk + ":" + epVer + ":" + dust + ":" + gold + ":"
                + _mod.Config.AdvisorGemQualityStep + ":" + _mod.Config.AdvisorSortMode + ":"
                + _mod.Config.ExperienceTier + ":" + _mod.Config.TooltipDetailLevel + ":" + Loc.CurrentLanguage();
            if (!force && string.Equals(key, _lastRenderKey, StringComparison.Ordinal))
            {
                return false;
            }
            _lastRenderKey = key;

            List<SocketSwapRecommendation> swaps = _mod.Predictor.OptimizeSockets(player);
            DustBudgetPlan budgetPlan = dust > 0 ? _mod.Predictor.PlanDustBudget(player, dust, _mod.Config.AdvisorGemQualityStep) : null;
            List<UpgradeRecommendation> ranked = _mod.Predictor.RankBuildUpgrades(player, 1, _mod.Config.AdvisorGemQualityStep, _mod.Config.AdvisorSortMode);

            if ((swaps == null || swaps.Count == 0) && (ranked == null || ranked.Count == 0))
            {
                HidePools();
                _advisorEmptyNote.gameObject.SetActive(true);
                _advisorEmptyNote.text = Loc.T("当前没有可评估的已装备记忆或精粹。", "No equipped skills or essences available to rank.");
                return true;
            }
            _advisorEmptyNote.gameObject.SetActive(false);

            int sib = 0;

            // 1. Free Socket Optimizer section (1-way moves & 2-way swaps)
            bool hasSwaps = swaps != null && swaps.Count > 0;
            _swapHeader.gameObject.SetActive(hasSwaps);
            if (hasSwaps)
            {
                _swapHeader.transform.SetSiblingIndex(sib++);
                int sc = Math.Min(3, swaps.Count);
                while (_swapPool.Count < sc)
                {
                    GameObject card = UiFactory.Card("SwapCard" + _swapPool.Count, _content, new Color(0.11f, 0.145f, 0.135f, 0.96f), false);
                    UiFactory.SetLayout(card, -1f, 56f, 1f, 0f);
                    Outline o = card.AddComponent<Outline>();
                    o.effectColor = new Color(UiTheme.Gold.r, UiTheme.Gold.g, UiTheme.Gold.b, 0.45f);
                    o.effectDistance = new Vector2(1f, -1f);
                    HorizontalLayoutGroup hl = card.AddComponent<HorizontalLayoutGroup>();
                    hl.spacing = 10f;
                    hl.padding = new RectOffset(10, 14, 5, 5);
                    hl.childAlignment = TextAnchor.MiddleLeft;
                    hl.childControlWidth = true;
                    hl.childControlHeight = true;
                    hl.childForceExpandWidth = false;

                    SwapCardView sv = new SwapCardView { Root = card };
                    UiFactory.IconBadge(card.transform, 32f, out sv.IconBorder, out sv.Icon, out sv.Glyph);
                    GameObject col = UiFactory.Vertical("Col", card.transform, 2f, null, TextAnchor.MiddleLeft);
                    UiFactory.SetLayout(col, -1f, -1f, 1f, 0f);
                    sv.Title = UiFactory.Text("Title", col.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Gold, true, false);
                    UiFactory.SetLayout(sv.Title.gameObject, -1f, 20f, 1f, 0f);
                    sv.Sub = UiFactory.Text("Sub", col.transform, string.Empty, 11f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
                    sv.Sub.enableAutoSizing = true;
                    sv.Sub.fontSizeMin = 8.5f;
                    sv.Sub.fontSizeMax = 11f;
                    UiFactory.SetLayout(sv.Sub.gameObject, -1f, 18f, 1f, 0f);
                    sv.Gain = UiFactory.Text("Gain", card.transform, string.Empty, 15f, TextAlignmentOptions.MidlineRight, UiTheme.Positive, true, false);
                    UiFactory.SetLayout(sv.Gain.gameObject, 92f, -1f, 0f, 0f);
                    _swapPool.Add(sv);
                }
                for (int i = 0; i < _swapPool.Count; i++)
                {
                    SwapCardView sv = _swapPool[i];
                    if (i >= sc) { sv.Root.SetActive(false); continue; }
                    SocketSwapRecommendation sw = swaps[i];
                    sv.Root.SetActive(true);
                    sv.Root.transform.SetSiblingIndex(sib++);
                    UiFactory.ApplyIcon(sv.IconBorder, sv.Icon, sv.Glyph, UiIconCache.ResolveGem(sw.GemTypeKey, hero));
                    if (sw.IsCycleSwap && sw.CycleSteps != null && sw.CycleSteps.Count >= 2)
                    {
                        StringBuilder csb = new StringBuilder(128);
                        for (int c = 0; c < sw.CycleSteps.Count; c++)
                        {
                            SocketCycleStep st = sw.CycleSteps[c];
                            if (c > 0) csb.Append("  |  ");
                            csb.Append(st.GemDisplayName)
                                .Append(" [").Append(SkillSlotIds.Label(st.FromSlot))
                                .Append("→").Append(SkillSlotIds.Label(st.ToSlot)).Append(']');
                        }
                        sv.Title.enableAutoSizing = true;
                        sv.Title.fontSizeMin = 9f;
                        sv.Title.fontSizeMax = 12.5f;
                        sv.Title.text = csb.ToString();
                    }
                    else if (sw.IsTwoWaySwap && !string.IsNullOrEmpty(sw.SwapBackGemDisplayName))
                    {
                        sv.Title.text = string.Format(
                            "{0} [{1}] <-> {2} [{3}]",
                            sw.GemDisplayName, SkillSlotIds.Label(sw.FromSlot),
                            sw.SwapBackGemDisplayName, SkillSlotIds.Label(sw.ToSlot));
                    }
                    else
                    {
                        sv.Title.text = string.Format(
                            "{0}  [{1}] {2} → [{3}] {4}",
                            sw.GemDisplayName,
                            SkillSlotIds.Label(sw.FromSlot), sw.FromSkillName,
                            SkillSlotIds.Label(sw.ToSlot), sw.ToSkillName);
                    }
                    sv.Sub.text = sw.Reason;
                    sv.Gain.text = sw.BuildDpsGainPercent.ToString("+0.#;-0.#;0") + "%";
                }
            }
            else
            {
                for (int i = 0; i < _swapPool.Count; i++) _swapPool[i].Root.SetActive(false);
            }

            // 2. Dream Dust Budget Plan card
            bool hasBudget = budgetPlan != null && budgetPlan.Steps != null && budgetPlan.Steps.Count > 0;
            _budgetCard.SetActive(hasBudget);
            if (hasBudget)
            {
                _budgetCard.transform.SetSiblingIndex(sib++);
                _budgetTitle.text = string.Format(
                    Loc.T("★ 梦尘预算最优方案（可用 {0} 尘 · 花费 {1} · 预计 {2} DPS）", "★ DREAM DUST PLAN ({0} avail · spend {1} · est. {2} DPS)"),
                    budgetPlan.AvailableDust,
                    budgetPlan.TotalDustSpent,
                    budgetPlan.TotalBuildDpsPercent.ToString("+0.#;-0.#;0") + "%");
                StringBuilder bsb = new StringBuilder(256);
                for (int i = 0; i < budgetPlan.Steps.Count; i++)
                {
                    DustBudgetStep st = budgetPlan.Steps[i];
                    if (i > 0) bsb.Append('\n');
                    string range = st.IsSkill
                        ? string.Format("Lv.{0}→{1}", st.FromValue, st.ToValue)
                        : string.Format("{0}%→{1}%", st.FromValue, st.ToValue);
                    bsb.AppendFormat(
                        "  {0}. [{1}] <b>{2}</b> ({3})  <color=#ffd65c>{4}{5}</color>  <color=#70eb8f>{6}</color>",
                        i + 1,
                        SkillSlotIds.Label(st.Slot),
                        st.DisplayName,
                        range,
                        st.DustCost,
                        Loc.T("尘", " dust"),
                        st.GainBuildDpsPercent.ToString("+0.#;-0.#;0") + "%");
                }
                _budgetBody.text = bsb.ToString();
            }

            // 3. Calibrated + Cold-start Upgrade Rankings
            bool byRoi = _mod.Config.AdvisorSortMode == AdvisorSortModes.DustRoi;
            int calCount = 0;
            int coldCount = 0;
            float maxScore = 1f;
            for (int i = 0; i < ranked.Count; i++)
            {
                if (ranked[i].IsCalibrated) calCount++;
                else coldCount++;
                float metric = byRoi && ranked[i].DustRoiPercentPer100.HasValue ? ranked[i].DustRoiPercentPer100.Value : ranked[i].ScorePercent;
                if (Math.Abs(metric) > maxScore) maxScore = Math.Abs(metric);
            }

            while (_advisorPool.Count < ranked.Count)
            {
                GameObject card = UiFactory.Card("AdvCard" + _advisorPool.Count, _content, UiTheme.SurfaceCard, false);
                UiFactory.SetLayout(card, -1f, 68f, 1f, 0f);
                Outline o = card.AddComponent<Outline>();
                o.effectColor = new Color(UiTheme.Gold.r, UiTheme.Gold.g, UiTheme.Gold.b, 0.55f);
                o.effectDistance = new Vector2(1f, -1f);
                o.enabled = false;
                HorizontalLayoutGroup hl = card.AddComponent<HorizontalLayoutGroup>();
                hl.spacing = 10f;
                hl.padding = new RectOffset(10, 14, 6, 6);
                hl.childAlignment = TextAnchor.MiddleLeft;
                hl.childControlWidth = true;
                hl.childControlHeight = true;
                hl.childForceExpandWidth = false;

                AdvisorCardView av = new AdvisorCardView { Root = card, Bg = card.GetComponent<Image>(), Outline = o };
                av.Rank = UiFactory.Text("Rank", card.transform, string.Empty, 13.5f, TextAlignmentOptions.Center, UiTheme.Accent, true, false);
                UiFactory.SetLayout(av.Rank.gameObject, 44f, -1f, 0f, 0f);
                UiFactory.IconBadge(card.transform, 38f, out av.IconBorder, out av.Icon, out av.Glyph);
                GameObject col = UiFactory.Vertical("Col", card.transform, 2f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(col, -1f, -1f, 1f, 0f);
                av.Title = UiFactory.Text("Title", col.transform, string.Empty, 13f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
                UiFactory.SetLayout(av.Title.gameObject, -1f, 22f, 1f, 0f);
                av.Details = UiFactory.Text("Details", col.transform, string.Empty, 11f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
                av.Details.enableAutoSizing = true;
                av.Details.fontSizeMin = 8.5f;
                av.Details.fontSizeMax = 11f;
                UiFactory.SetLayout(av.Details.gameObject, -1f, 18f, 1f, 0f);
                UiFactory.SegmentBar(col.transform, 4f, out av.BarSegs, new[] { UiTheme.Positive });
                av.BarImg = av.BarSegs[0].GetComponent<Image>();
                GameObject rightCol = UiFactory.Vertical("ScoreCol", card.transform, 2f, null, TextAnchor.MiddleRight);
                UiFactory.SetLayout(rightCol, 108f, -1f, 0f, 0f);
                av.Score = UiFactory.Text("Score", rightCol.transform, string.Empty, 16.5f, TextAlignmentOptions.MidlineRight, UiTheme.Positive, true, false);
                av.Score.enableAutoSizing = true;
                av.Score.fontSizeMin = 11f;
                av.Score.fontSizeMax = 16.5f;
                UiFactory.SetLayout(av.Score.gameObject, -1f, 24f, 1f, 0f);
                av.ScoreSub = UiFactory.Text("ScoreSub", rightCol.transform, string.Empty, 10.5f, TextAlignmentOptions.MidlineRight, UiTheme.TextMuted, false, false);
                av.ScoreSub.enableAutoSizing = true;
                av.ScoreSub.fontSizeMin = 8f;
                av.ScoreSub.fontSizeMax = 10.5f;
                UiFactory.SetLayout(av.ScoreSub.gameObject, -1f, 18f, 1f, 0f);
                _advisorPool.Add(av);
            }

            bool calHeaderShown = false;
            bool coldHeaderShown = false;
            for (int i = 0; i < _advisorPool.Count; i++)
            {
                AdvisorCardView av = _advisorPool[i];
                if (i >= ranked.Count) { av.Root.SetActive(false); continue; }
                UpgradeRecommendation rec = ranked[i];
                if (rec.IsCalibrated && !calHeaderShown && calCount > 0 && coldCount > 0)
                {
                    calHeaderShown = true;
                    _advCalHeader.gameObject.SetActive(true);
                    _advCalHeader.transform.SetSiblingIndex(sib++);
                }
                if (!rec.IsCalibrated && !coldHeaderShown && coldCount > 0 && calCount > 0)
                {
                    coldHeaderShown = true;
                    _advColdHeader.gameObject.SetActive(true);
                    _advColdHeader.transform.SetSiblingIndex(sib++);
                }
                av.Root.SetActive(true);
                av.Root.transform.SetSiblingIndex(sib++);

                ImpactReport rep = rec.Report;
                bool isBest = i == 0 && (rec.IsCalibrated || calCount == 0);
                av.Bg.color = isBest ? new Color(0.11f, 0.125f, 0.145f, 0.96f) : (i % 2 == 0 ? UiTheme.SurfaceCard : UiTheme.SurfaceCardAlt);
                av.Outline.enabled = isBest;
                av.Rank.text = isBest ? "★ #1" : ("#" + (i + 1));
                float rankBaseSize = isBest ? 15f : 13.5f;
                av.Rank.fontSize = rankBaseSize;
                UiFontSizeTag rankTag = av.Rank.GetComponent<UiFontSizeTag>();
                if (rankTag != null) rankTag.BaseSize = rankBaseSize;
                av.Rank.color = isBest ? UiTheme.Gold : (i < 3 ? UiTheme.Accent : UiTheme.TextMuted);

                UiFactory.ApplyIcon(av.IconBorder, av.Icon, av.Glyph, UiIconCache.ResolveUpgrade(rec, hero));

                int detailRank = ExperienceTiers.Rank(_mod.Config.TooltipDetailLevel);
                string badge = detailRank == 0
                    ? string.Empty
                    : (rec.IsCalibrated
                        ? string.Format("  <color=#45c5d2>[{0} · {1}]</color>", Loc.T("实战校准", "Calibrated"), rep.SampleCount)
                        : string.Format("  <color=#9eb5c7>[{0}]</color>", Loc.T("理论预估", "Cold-start")));
                string slotTag = rec.IsSkill
                    ? ("[" + SkillSlotIds.Label(rec.Slot) + "]")
                    : ("[" + SkillSlotIds.Label(rec.Slot) + Loc.T("精粹", " Ess") + "]");
                string stepStr = rec.IsSkill
                    ? string.Format("Lv.{0} → Lv.{1}", rec.CurrentValue, rec.NextValue)
                    : string.Format("{0}% → {1}%", rec.CurrentValue, rec.NextValue);
                string costStr = FormatCostBadge(rec, rep);

                av.Title.text = string.Format("{0} <b>{1}</b>  <size=84%><color=#9eb5c7>{2}</color>{3}{4}</size>", slotTag, rec.DisplayName, stepStr, costStr, badge);
                av.Details.text = BuildAdvisorSummaryLine(rep, detailRank);

                float barMetric = byRoi && rec.DustRoiPercentPer100.HasValue ? rec.DustRoiPercentPer100.Value : rec.ScorePercent;
                Color barCol = barMetric >= 0f ? (isBest ? UiTheme.Gold : UiTheme.Positive) : UiTheme.Negative;
                av.BarImg.color = barCol;
                UiFactory.SetSegment(av.BarSegs[0], 0f, Mathf.Clamp01(Math.Abs(barMetric) / maxScore));

                string headline;
                string subMetric;
                if (byRoi && rec.DustRoiPercentPer100.HasValue)
                {
                    headline = rec.DustRoiPercentPer100.Value.ToString("+0.#;-0.#;0") + "%";
                    subMetric = Loc.T("每100尘", "/100 dust");
                }
                else if (rep.WholeBuildDpsPercent.HasValue)
                {
                    headline = rep.WholeBuildDpsPercent.Value.ToString("+0.#;-0.#;0") + "%";
                    subMetric = Loc.T("整套 DPS", "Build DPS");
                }
                else if (rep.SlotOutputPercent.HasValue)
                {
                    headline = rep.SlotOutputPercent.Value.ToString("+0.#;-0.#;0") + "%*";
                    subMetric = Loc.T("单槽预估", "Slot Est.");
                }
                else
                {
                    headline = "—";
                    subMetric = rep.IsUtilityChargeOnly ? Loc.T("充能上限", "Burst Charge") : Loc.T("辅助增益", "Utility");
                }
                av.Score.text = headline;
                av.Score.color = barMetric >= 0f ? UiTheme.Positive : UiTheme.Negative;
                av.ScoreSub.text = subMetric;
            }
            if (!calHeaderShown) _advCalHeader.gameObject.SetActive(false);
            if (!coldHeaderShown) _advColdHeader.gameObject.SetActive(false);

            // Ensure newly pooled Advisor/Swap cards receive configured font scale even when revisionChanged == false.
            if (_content != null && Math.Abs(_mod.Config.DetailWindowFontSize - 14f) > 0.1f)
            {
                UiFactory.ApplyFontScale(_content.gameObject, _mod.Config.DetailWindowFontSize);
            }
            return true;
        }

        private void HidePools()
        {
            _swapHeader.gameObject.SetActive(false);
            _budgetCard.SetActive(false);
            _advCalHeader.gameObject.SetActive(false);
            _advColdHeader.gameObject.SetActive(false);
            for (int i = 0; i < _swapPool.Count; i++) _swapPool[i].Root.SetActive(false);
            for (int i = 0; i < _advisorPool.Count; i++) _advisorPool[i].Root.SetActive(false);
        }

        private static string FormatCostBadge(UpgradeRecommendation rec, ImpactReport rep)
        {
            if (rep != null && string.Equals(rep.CostCurrency, "Free", StringComparison.OrdinalIgnoreCase))
            {
                return string.Format("  <color=#70eb8f>[{0}]</color>", Loc.T("免费", "Free"));
            }
            if (rep != null && string.Equals(rep.CostCurrency, "Gold", StringComparison.OrdinalIgnoreCase) && rep.GoldCost > 0)
            {
                return string.Format("  <color=#ffd35a>{0}{1}</color>", rep.GoldCost, Loc.T("金", "g"));
            }
            if (rec.DreamDustCost > 0)
            {
                return string.Format("  <color=#ffd35a>{0}{1}</color>", rec.DreamDustCost, Loc.T("尘", " dust"));
            }
            return string.Empty;
        }

        private static string BuildAdvisorSummaryLine(ImpactReport rep, int detailRank)
        {
            List<string> parts = new List<string>();
            if (rep.PrimaryHit != null && rep.PrimaryHit.HasChange)
            {
                parts.Add(string.Format("{0} {1}→{2}", Loc.T("均伤", "Hit"), UiFactory.FormatAmount(rep.PrimaryHit.Current), UiFactory.FormatAmount(rep.PrimaryHit.Next)));
            }
            if (rep.CooldownChange != null && rep.CooldownChange.HasChange)
            {
                if (rep.CooldownChange.Kind == MetricKind.Cooldown)
                {
                    parts.Add(string.Format("CD {0:0.##}→{1:0.##}s", rep.CooldownChange.Current, rep.CooldownChange.Next));
                }
                else
                {
                    parts.Add(string.Format("{0} {1:0.##}→{2:0.##}", rep.CooldownChange.Label, rep.CooldownChange.Current, rep.CooldownChange.Next));
                }
            }
            if (detailRank >= 1)
            {
                if (rep.DustRoiPercentPer100.HasValue && rep.DreamDustCost > 0)
                {
                    parts.Add(string.Format("{0}{1}", rep.DustRoiPercentPer100.Value.ToString("+0.#;-0.#;0"), Loc.T("%/100尘", "%/100d")));
                }
                else if (rep.GoldRoiPercentPer100.HasValue && rep.GoldCost > 0)
                {
                    parts.Add(string.Format("{0}{1}", rep.GoldRoiPercentPer100.Value.ToString("+0.#;-0.#;0"), Loc.T("%/100金", "%/100g")));
                }
            }
            int maxStats = detailRank == 0 ? 1 : 3;
            for (int i = 0; i < Math.Min(maxStats, rep.StatChanges.Count); i++)
            {
                MetricChange s = rep.StatChanges[i];
                if (s.Kind == MetricKind.Percent)
                {
                    // Explicit sign format prevents "+-5pp" on negative percent deltas.
                    parts.Add(string.Format("{0} {1:+0.#;-0.#;0}pp", s.Label, s.Delta * 100f));
                }
                else
                {
                    parts.Add(string.Format("{0} {1:+0.#;-0.#;0}", s.Label, s.Delta));
                }
            }
            int maxPrimary = detailRank == 0 ? 1 : 2;
            for (int i = 0; i < Math.Min(maxPrimary, rep.PrimaryMetrics.Count); i++)
            {
                MetricChange pm = rep.PrimaryMetrics[i];
                if (!pm.HasChange) continue;
                if (pm.Kind == MetricKind.Percent)
                {
                    parts.Add(string.Format("{0} {1:0.#}%→{2:0.#}%", pm.Label, pm.Current * 100f, pm.Next * 100f));
                }
                else
                {
                    parts.Add(string.Format("{0} {1}→{2}", pm.Label, UiFactory.FormatAmount(pm.Current), UiFactory.FormatAmount(pm.Next)));
                }
            }
            if (detailRank == 0 && parts.Count > 2)
            {
                parts.RemoveRange(2, parts.Count - 2);
            }
            if (detailRank >= 2)
            {
                if (rep.DetailMetrics.Count > 0 && rep.DetailMetrics[0] != null)
                {
                    MetricChange dm = rep.DetailMetrics[0];
                    if (dm.HasChange)
                    {
                        parts.Add(string.Format("{0} {1}→{2}", dm.Label, UiFactory.FormatAmount(dm.Current), UiFactory.FormatAmount(dm.Next)));
                    }
                    else
                    {
                        parts.Add(string.Format("{0} {1}", dm.Label, UiFactory.FormatAmount(dm.Current)));
                    }
                }
                else if (rep.Notes.Count > 0 && !string.IsNullOrEmpty(rep.Notes[0]))
                {
                    parts.Add(rep.Notes[0]);
                }
            }
            return parts.Count > 0 ? string.Join("  ·  ", parts.ToArray()) : Loc.T("详见技能悬浮窗展开拆解", "Hover item tooltip for breakdown");
        }
    }
}
