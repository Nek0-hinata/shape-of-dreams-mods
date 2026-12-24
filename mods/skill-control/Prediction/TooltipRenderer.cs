using System;
using System.Text;

namespace ShapeOfDreamsSkillControl
{
    internal static class TooltipRenderer
    {
        private const string Accent = "#45c5d2";
        private const string Positive = "#7ee787";
        private const string Negative = "#ff8a80";
        private const string Gold = "#ffd35a";
        private const string Muted = "#9aa8ad";

        public static string Render(ImpactReport report)
        {
            return Render(report, ExperienceTiers.Standard, IsShowDetailsHeld(), true, true);
        }

        public static string Render(ImpactReport report, string detailLevel)
        {
            return Render(report, detailLevel, IsShowDetailsHeld(), true, true);
        }

        public static string Render(ImpactReport report, ModConfig config)
        {
            string lvl = config != null ? config.TooltipDetailLevel : ExperienceTiers.Standard;
            bool showRoi = config == null || config.ShowTooltipCostRoi;
            bool showHold = config == null || config.ShowTooltipHoldDetailsHint;
            return Render(report, lvl, IsShowDetailsHeld(), showRoi, showHold);
        }

        internal static string Render(ImpactReport report, string detailLevel, bool detailsHeld)
        {
            return Render(report, detailLevel, detailsHeld, true, true);
        }

        internal static string Render(ImpactReport report, string detailLevel, bool detailsHeld, bool showCostRoi, bool showHoldHint)
        {
            if (report == null || !report.HasContent) return null;

            int baseRank = ExperienceTiers.Rank(detailLevel);
            int effRank = Math.Min(2, baseRank + (detailsHeld ? 1 : 0));
            StringBuilder sb = new StringBuilder(448);

            sb.Append("<color=").Append(Accent).Append("><b>")
                .Append(report.HeaderTitle ?? Loc.T("收益分析", "Impact"))
                .Append("</b></color>");

            if (effRank >= 1)
            {
                string badge = report.Mode == PredictionMode.TelemetryCalibrated
                    ? string.Format(Loc.T("实战校准 · {0}次", "Calibrated · {0} hits"), report.SampleCount)
                    : Loc.T("理论预估", "Cold-start");
                sb.Append(" <size=80%><color=").Append(Muted).Append(">[")
                    .Append(badge).Append("]</color></size>");
            }

            if (report.IsUtilityChargeOnly)
            {
                sb.Append(" <size=80%><color=").Append(Accent).Append(">[")
                    .Append(Loc.T("充能上限", "Burst cap"))
                    .Append("]</color></size>");
            }

            if (report.BuildRank > 0 && report.BuildRankTotal >= 2)
            {
                if (report.BuildRank == 1)
                {
                    sb.Append(" <size=82%><color=").Append(Gold).Append("><b>")
                        .Append(string.Format(Loc.T("★ 全身 #1/{0}", "★ #1/{0} Best"), report.BuildRankTotal))
                        .Append("</b></color></size>");
                }
                else if (report.BuildRank <= 3)
                {
                    sb.Append(" <size=82%><color=").Append(Accent).Append("><b>")
                        .Append(string.Format("#{0}/{1}", report.BuildRank, report.BuildRankTotal))
                        .Append("</b></color></size>");
                }
                else
                {
                    sb.Append(" <size=80%><color=").Append(Muted).Append(">")
                        .Append(string.Format("#{0}/{1}", report.BuildRank, report.BuildRankTotal))
                        .Append("</color></size>");
                }
            }

            bool isFree = string.Equals(report.CostCurrency, "Free", StringComparison.Ordinal);
            bool hasGoldRoi = showCostRoi && string.Equals(report.CostCurrency, "Gold", StringComparison.Ordinal)
                && report.GoldCost > 0
                && report.GoldRoiPercentPer100.HasValue;
            bool hasGoldCostOnly = showCostRoi && string.Equals(report.CostCurrency, "Gold", StringComparison.Ordinal)
                && report.GoldCost > 0
                && !report.GoldRoiPercentPer100.HasValue;
            bool hasDustRoi = showCostRoi && !isFree && !hasGoldRoi && !hasGoldCostOnly
                && report.DustRoiPercentPer100.HasValue
                && report.DreamDustCost > 0;

            if (effRank == 0)
            {
                // L1 Lite: concise 1-line verdict; hold Show Details to step up to L2 core breakdown.
                bool showedHeadline = false;
                if (report.WholeBuildDpsPercent.HasValue || report.SlotOutputPercent.HasValue || isFree)
                {
                    sb.Append('\n');
                    bool first = true;
                    if (report.WholeBuildDpsPercent.HasValue)
                    {
                        float pct = report.WholeBuildDpsPercent.Value;
                        sb.Append(Loc.T("整套 DPS ", "Build DPS "))
                            .Append("<color=").Append(PercentColor(pct)).Append("><b>")
                            .Append(pct.ToString("+0.#;-0.#;0")).Append("%</b></color>");
                        first = false;
                        showedHeadline = true;
                    }
                    else if (report.SlotOutputPercent.HasValue)
                    {
                        float pct = report.SlotOutputPercent.Value;
                        sb.Append(Loc.T("本槽 ", "Slot "))
                            .Append("<color=").Append(PercentColor(pct)).Append("><b>")
                            .Append(pct.ToString("+0.#;-0.#;0")).Append("%</b></color>");
                        first = false;
                        showedHeadline = true;
                    }
                    if (isFree)
                    {
                        if (!first) sb.Append("  ·  ");
                        sb.Append("<color=").Append(Positive).Append("><b>")
                            .Append(Loc.T("免费", "Free"))
                            .Append("</b></color>");
                        showedHeadline = true;
                    }
                }

                // Utility/support fallback so L1 never renders an empty header-only card.
                MetricChange shownFallbackMetric = null;
                if (!showedHeadline)
                {
                    if (report.PrimaryMetrics.Count > 0) shownFallbackMetric = report.PrimaryMetrics[0];
                    else if (report.StatChanges.Count > 0) shownFallbackMetric = report.StatChanges[0];
                    else if (report.CooldownChange != null) shownFallbackMetric = report.CooldownChange;
                    else if (report.PrimaryHit != null) shownFallbackMetric = report.PrimaryHit;
                    else if (report.CycleDpsChange != null) shownFallbackMetric = report.CycleDpsChange;

                    if (shownFallbackMetric != null)
                    {
                        AppendMetric(sb, shownFallbackMetric);
                        showedHeadline = true;
                    }
                    else if (report.Notes.Count > 0)
                    {
                        sb.Append("\n<size=84%><color=").Append(Muted).Append(">").Append(report.Notes[0]).Append("</color></size>");
                    }
                }

                bool hasHiddenMore = (report.WholeBuildDpsPercent.HasValue && report.SlotOutputPercent.HasValue)
                    || hasDustRoi || hasGoldRoi || hasGoldCostOnly
                    || (report.PrimaryHit != null && report.PrimaryHit != shownFallbackMetric)
                    || (report.CooldownChange != null && report.CooldownChange != shownFallbackMetric)
                    || (report.CycleDpsChange != null && report.CycleDpsChange != shownFallbackMetric)
                    || report.StatChanges.Count > (shownFallbackMetric != null && report.StatChanges.Count > 0 && report.StatChanges[0] == shownFallbackMetric ? 1 : 0)
                    || report.PrimaryMetrics.Count > (shownFallbackMetric != null && report.PrimaryMetrics.Count > 0 && report.PrimaryMetrics[0] == shownFallbackMetric ? 1 : 0)
                    || report.DetailMetrics.Count > 0
                    || report.Notes.Count > (showedHeadline ? 0 : 1);

                if (showHoldHint && hasHiddenMore)
                {
                    sb.Append("\n<size=78%><color=").Append(Muted).Append(">")
                        .Append(Loc.T("按住“显示详情”查看变化明细", "Hold Show Details for more"))
                        .Append("</color></size>");
                }
                return sb.ToString();
            }

            if (report.WholeBuildDpsPercent.HasValue
                || report.SlotOutputPercent.HasValue
                || isFree
                || hasGoldRoi
                || hasGoldCostOnly
                || hasDustRoi)
            {
                sb.Append('\n');
                bool first = true;
                if (report.WholeBuildDpsPercent.HasValue)
                {
                    float pct = report.WholeBuildDpsPercent.Value;
                    sb.Append(Loc.T("整套 DPS ", "Build DPS "))
                        .Append("<color=").Append(PercentColor(pct)).Append("><b>")
                        .Append(pct.ToString("+0.#;-0.#;0")).Append("%</b></color>");
                    first = false;
                }
                if (report.SlotOutputPercent.HasValue)
                {
                    if (!first) sb.Append("  ·  ");
                    float pct = report.SlotOutputPercent.Value;
                    sb.Append(Loc.T("本槽 ", "Slot "))
                        .Append("<color=").Append(PercentColor(pct)).Append("><b>")
                        .Append(pct.ToString("+0.#;-0.#;0")).Append("%</b></color>");
                    first = false;
                }
                if (isFree)
                {
                    if (!first) sb.Append("  ·  ");
                    sb.Append("<color=").Append(Positive).Append("><b>")
                        .Append(Loc.T("免费", "Free"))
                        .Append("</b></color>");
                }
                else if (hasGoldRoi)
                {
                    if (!first) sb.Append("  ·  ");
                    sb.Append("<color=").Append(Gold).Append(">")
                        .Append(report.GoldRoiPercentPer100.Value.ToString("+0.#;-0.#;0"))
                        .Append(Loc.T("%/100金", "%/100g"))
                        .Append("</color>");
                }
                else if (hasGoldCostOnly)
                {
                    if (!first) sb.Append("  ·  ");
                    sb.Append("<color=").Append(Gold).Append(">")
                        .Append(string.Format(Loc.T("{0}金", "{0}g"), report.GoldCost))
                        .Append("</color>");
                }
                else if (hasDustRoi)
                {
                    if (!first) sb.Append("  ·  ");
                    sb.Append("<color=").Append(Gold).Append(">")
                        .Append(report.DustRoiPercentPer100.Value.ToString("+0.#;-0.#;0"))
                        .Append(Loc.T("%/100尘", "%/100 dust"))
                        .Append("</color>");
                }
            }

            if (report.PrimaryHit != null) AppendMetric(sb, report.PrimaryHit);
            if (report.CooldownChange != null) AppendMetric(sb, report.CooldownChange);
            if (report.CycleDpsChange != null) AppendMetric(sb, report.CycleDpsChange);

            for (int i = 0; i < report.StatChanges.Count; i++) AppendMetric(sb, report.StatChanges[i]);
            for (int i = 0; i < report.PrimaryMetrics.Count; i++) AppendMetric(sb, report.PrimaryMetrics[i]);

            if (effRank >= 2)
            {
                for (int i = 0; i < report.DetailMetrics.Count; i++) AppendMetric(sb, report.DetailMetrics[i]);
                for (int i = 0; i < report.Notes.Count; i++)
                {
                    sb.Append("\n<size=80%><color=").Append(Muted).Append(">").Append(report.Notes[i]).Append("</color></size>");
                }
            }
            else if (showHoldHint && (report.DetailMetrics.Count > 0 || report.Notes.Count > 0))
            {
                sb.Append("\n<size=78%><color=").Append(Muted).Append(">")
                    .Append(Loc.T("按住“显示详情”展开因果拆解", "Hold Show Details for breakdown"))
                    .Append("</color></size>");
            }

            return sb.ToString();
        }

        public static string RenderGroundGemAdvice(GroundGemAdvice advice)
        {
            return RenderGroundGemAdvice(advice, ExperienceTiers.Standard, IsShowDetailsHeld(), true, true);
        }

        public static string RenderGroundGemAdvice(GroundGemAdvice advice, string detailLevel)
        {
            return RenderGroundGemAdvice(advice, detailLevel, IsShowDetailsHeld(), true, true);
        }

        public static string RenderGroundGemAdvice(GroundGemAdvice advice, ModConfig config)
        {
            string lvl = config != null ? config.TooltipDetailLevel : ExperienceTiers.Standard;
            bool showRoi = config == null || config.ShowTooltipCostRoi;
            bool showHold = config == null || config.ShowTooltipHoldDetailsHint;
            return RenderGroundGemAdvice(advice, lvl, IsShowDetailsHeld(), showRoi, showHold);
        }

        internal static string RenderGroundGemAdvice(GroundGemAdvice advice, string detailLevel, bool detailsHeld)
        {
            return RenderGroundGemAdvice(advice, detailLevel, detailsHeld, true, true);
        }

        internal static string RenderGroundGemAdvice(GroundGemAdvice advice, string detailLevel, bool detailsHeld, bool showCostRoi, bool showHoldHint)
        {
            if (advice == null) return null;
            bool hasSocketAdvice = advice.IsGlobal || advice.BestSlot != SkillSlotIds.Unknown;
            bool hasCostInfo = showCostRoi && (advice.DismantleDustAmount > 0 || advice.ShopGoldCost > 0);
            if (!advice.HasDuplicateEquipped && !hasSocketAdvice && !hasCostInfo)
            {
                return null;
            }

            int baseRank = ExperienceTiers.Rank(detailLevel);
            int effRank = Math.Min(2, baseRank + (detailsHeld ? 1 : 0));
            StringBuilder sb = new StringBuilder(320);
            float? primaryActionDps = null;

            if (advice.HasDuplicateEquipped)
            {
                sb.Append("<color=").Append(Accent).Append("><b>")
                    .Append(Loc.T("合并升级预估", "Merge Upgrade"))
                    .Append("</b></color>");
                if (effRank >= 1)
                {
                    sb.Append(" <size=80%><color=").Append(Muted).Append(">[")
                        .Append(advice.IsCalibrated ? Loc.T("实战校准", "Calibrated") : Loc.T("理论预估", "Cold-start"))
                        .Append("]</color></size>");
                }

                sb.Append('\n').Append("<color=").Append(Gold).Append("><b>★ ")
                    .Append(SkillSlotIds.Label(advice.DuplicateSlot)).Append(" · ").Append(advice.DuplicateSkillName)
                    .Append("</b></color>  Q").Append(advice.DuplicateCurrentQuality)
                    .Append(" → <color=").Append(Positive).Append("><b>Q").Append(advice.MergedQuality).Append("</b></color>");

                if (advice.MergeBuildDpsPercent.HasValue)
                {
                    float pct = advice.MergeBuildDpsPercent.Value;
                    primaryActionDps = pct;
                    sb.Append("  <color=").Append(PercentColor(pct)).Append("><b>")
                        .Append(pct.ToString("+0.#;-0.#;0")).Append("%</b></color> <size=82%><color=").Append(Muted).Append(">")
                        .Append(Loc.T("整套 DPS", "Build DPS")).Append("</color></size>");
                }
            }
            else if (advice.IsGlobal)
            {
                sb.Append("<color=").Append(Accent).Append("><b>")
                    .Append(Loc.T("全局精粹预估", "Global Essence Impact"))
                    .Append("</b></color>");
                if (advice.GlobalBuildDpsPercent.HasValue)
                {
                    if (effRank >= 1)
                    {
                        sb.Append(" <size=80%><color=").Append(Muted).Append(">[")
                            .Append(advice.IsCalibrated ? Loc.T("实战校准", "Calibrated") : Loc.T("理论预估", "Cold-start"))
                            .Append("]</color></size>");
                    }
                    float gPct = advice.GlobalBuildDpsPercent.Value;
                    primaryActionDps = gPct;
                    sb.Append('\n').Append(Loc.T("整套 DPS ", "Build DPS "))
                        .Append("<color=").Append(PercentColor(gPct)).Append("><b>")
                        .Append(gPct.ToString("+0.#;-0.#;0")).Append("%</b></color>");
                    if (effRank >= 1 && !string.IsNullOrEmpty(advice.StatSummary))
                    {
                        sb.Append("  <size=84%><color=").Append(Muted).Append(">(")
                            .Append(advice.StatSummary).Append(")</color></size>");
                    }
                }
                else
                {
                    sb.Append('\n').Append(advice.StatSummary ?? Loc.T("全局生效（任意槽位均可）", "Global effect (any socket)"));
                }
            }
            else if (advice.BestSlot != SkillSlotIds.Unknown)
            {
                string tag = advice.IsCalibrated
                    ? Loc.T("整套 DPS", "Build DPS")
                    : Loc.T("槽位倍率", "Slot mult");
                sb.Append("<color=").Append(Accent).Append("><b>")
                    .Append(Loc.T("最佳镶嵌槽位", "Best Socket"))
                    .Append("</b></color>");
                if (effRank >= 1)
                {
                    sb.Append(" <size=80%><color=").Append(Muted).Append(">[")
                        .Append(advice.IsCalibrated ? Loc.T("实战校准", "Calibrated") : Loc.T("理论预估", "Cold-start"))
                        .Append("]</color></size>");
                }
                sb.Append('\n').Append("<color=").Append(Gold).Append("><b>★ ")
                    .Append(SkillSlotIds.Label(advice.BestSlot)).Append(" · ").Append(advice.BestSkillName)
                    .Append("</b></color>  <color=").Append(PercentColor(advice.BestBuildDpsPercent)).Append("><b>")
                    .Append(advice.BestBuildDpsPercent.ToString("+0.#;-0.#;0")).Append("%</b></color> <size=82%><color=").Append(Muted).Append(">")
                    .Append(tag).Append("</color></size>");
                if (advice.IsCalibrated) primaryActionDps = advice.BestBuildDpsPercent;

                if (effRank >= 1 && advice.RunnerUpSlot != SkillSlotIds.Unknown)
                {
                    sb.Append("\n<size=85%><color=").Append(Muted).Append(">#2 ")
                        .Append(SkillSlotIds.Label(advice.RunnerUpSlot)).Append(" · ").Append(advice.RunnerUpSkillName)
                        .Append(" (").Append(advice.RunnerUpBuildDpsPercent.ToString("+0.#;-0.#;0")).Append("%)</color></size>");
                }
            }
            else
            {
                sb.Append("<color=").Append(Accent).Append("><b>")
                    .Append(Loc.T("精粹价值参考", "Essence Value"))
                    .Append("</b></color>");
            }

            if (showCostRoi && effRank >= 1 && advice.ShopGoldCost > 0)
            {
                sb.Append("\n<size=85%><color=").Append(Gold).Append(">");
                if (advice.ShopGoldRoiPer100.HasValue)
                {
                    sb.Append(string.Format(
                        Loc.T("商店 {0}金 · {1}%/100金", "Shop {0}g · {1}%/100g"),
                        advice.ShopGoldCost,
                        advice.ShopGoldRoiPer100.Value.ToString("+0.#;-0.#;0")));
                }
                else
                {
                    sb.Append(string.Format(Loc.T("商店 {0}金", "Shop {0}g"), advice.ShopGoldCost));
                }
                sb.Append("</color></size>");
            }

            if (showCostRoi && advice.DismantleDustAmount > 0)
            {
                sb.Append("\n<size=85%><color=").Append(Muted).Append(">")
                    .Append(string.Format(Loc.T("拆解 +{0} 梦尘", "Dismantle +{0} dust"), advice.DismantleDustAmount));
                if (effRank >= 1 && advice.DismantleEquivalentBuildDpsPercent.HasValue && !string.IsNullOrEmpty(advice.BestUpgradeWithDismantleName))
                {
                    float eqPct = advice.DismantleEquivalentBuildDpsPercent.Value;
                    sb.Append("  ·  <color=").Append(PercentColor(eqPct)).Append(">")
                        .Append(string.Format(
                            Loc.T("≈ {0}%（投给 {1}）", "≈ {0}% (into {1})"),
                            eqPct.ToString("+0.#;-0.#;0"),
                            advice.BestUpgradeWithDismantleName))
                        .Append("</color>");
                }
                sb.Append("</color></size>");
            }

            if (showCostRoi && effRank >= 2 && primaryActionDps.HasValue && advice.DismantleEquivalentBuildDpsPercent.HasValue)
            {
                float diff = primaryActionDps.Value - advice.DismantleEquivalentBuildDpsPercent.Value;
                sb.Append("\n<size=82%>");
                if (diff >= 0.5f)
                {
                    sb.Append("<color=").Append(Positive).Append(">")
                        .Append(string.Format(Loc.T("建议：优先保留/镶嵌（领先拆解 +{0:0.#}% DPS）", "Verdict: Keep/Equip (+{0:0.#}% DPS over dismantle)"), diff))
                        .Append("</color>");
                }
                else if (diff <= -0.5f)
                {
                    sb.Append("<color=").Append(Gold).Append(">")
                        .Append(string.Format(Loc.T("建议：拆解再投资更优（领先 +{0:0.#}% DPS）", "Verdict: Dismantle & reinvest (+{0:0.#}% DPS)"), -diff))
                        .Append("</color>");
                }
                else
                {
                    sb.Append("<color=").Append(Muted).Append(">")
                        .Append(string.Format(Loc.T("建议：镶嵌与拆解收益接近（差值 {0}%）", "Verdict: Equip ≈ Dismantle ({0}%)"), diff.ToString("+0.#;-0.#;0")))
                        .Append("</color>");
                }
                sb.Append("</size>");
            }
            else if (showHoldHint && effRank == 0)
            {
                bool hasMore = advice.RunnerUpSlot != SkillSlotIds.Unknown
                    || (showCostRoi && (advice.ShopGoldCost > 0 || advice.DismantleEquivalentBuildDpsPercent.HasValue))
                    || (!string.IsNullOrEmpty(advice.StatSummary) && advice.IsGlobal && advice.GlobalBuildDpsPercent.HasValue);
                if (hasMore)
                {
                    sb.Append("\n<size=78%><color=").Append(Muted).Append(">")
                        .Append(Loc.T("按住“显示详情”对比次选与拆解价值", "Hold Show Details for runner-up & value"))
                        .Append("</color></size>");
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// Compact 1-2 line ground advice for world-space floor drop interact cards (UI_InGame_Interact_Gem.shortText).
        /// </summary>
        public static string RenderCompactGroundGemAdvice(GroundGemAdvice advice)
        {
            return RenderCompactGroundGemAdvice(advice, ExperienceTiers.Standard, true);
        }

        public static string RenderCompactGroundGemAdvice(GroundGemAdvice advice, string detailLevel)
        {
            return RenderCompactGroundGemAdvice(advice, detailLevel, true);
        }

        public static string RenderCompactGroundGemAdvice(GroundGemAdvice advice, ModConfig config)
        {
            string lvl = config != null ? config.TooltipDetailLevel : ExperienceTiers.Standard;
            bool showRoi = config == null || config.ShowTooltipCostRoi;
            return RenderCompactGroundGemAdvice(advice, lvl, showRoi);
        }

        internal static string RenderCompactGroundGemAdvice(GroundGemAdvice advice, string detailLevel, bool showCostRoi)
        {
            if (advice == null) return null;
            bool hasSocketAdvice = advice.IsGlobal || advice.BestSlot != SkillSlotIds.Unknown;
            bool hasDismantle = showCostRoi && advice.DismantleDustAmount > 0;
            if (!advice.HasDuplicateEquipped && !hasSocketAdvice && !hasDismantle)
            {
                return null;
            }

            int rank = ExperienceTiers.Rank(detailLevel);
            StringBuilder sb = new StringBuilder(224);
            bool hasPrimary = false;

            if (advice.HasDuplicateEquipped)
            {
                sb.Append("<size=86%><color=").Append(Accent).Append("><b>")
                    .Append(Loc.T("合并", "Merge"))
                    .Append("</b></color> <color=").Append(Gold).Append("><b>★ ")
                    .Append(SkillSlotIds.Label(advice.DuplicateSlot))
                    .Append("</b></color> Q").Append(advice.DuplicateCurrentQuality)
                    .Append("→<color=").Append(Positive).Append("><b>Q").Append(advice.MergedQuality).Append("</b></color>");
                if (advice.MergeBuildDpsPercent.HasValue)
                {
                    float pct = advice.MergeBuildDpsPercent.Value;
                    sb.Append(" <color=").Append(PercentColor(pct)).Append("><b>")
                        .Append(pct.ToString("+0.#;-0.#;0")).Append("%</b></color> <color=").Append(Muted).Append(">")
                        .Append(Loc.T("整套 DPS", "Build DPS")).Append("</color>");
                }
                sb.Append("</size>");
                hasPrimary = true;
            }
            else if (advice.IsGlobal)
            {
                sb.Append("<size=86%><color=").Append(Accent).Append("><b>")
                    .Append(Loc.T("全局", "Global"))
                    .Append("</b></color> ");
                if (advice.GlobalBuildDpsPercent.HasValue)
                {
                    float gPct = advice.GlobalBuildDpsPercent.Value;
                    sb.Append(Loc.T("整套 DPS ", "Build DPS "))
                        .Append("<color=").Append(PercentColor(gPct)).Append("><b>")
                        .Append(gPct.ToString("+0.#;-0.#;0")).Append("%</b></color>");
                    if (rank >= 1 && !string.IsNullOrEmpty(advice.StatSummary))
                    {
                        sb.Append(" <color=").Append(Muted).Append(">(").Append(advice.StatSummary).Append(")</color>");
                    }
                }
                else
                {
                    sb.Append("<color=").Append(Muted).Append(">")
                        .Append(advice.StatSummary ?? Loc.T("全局生效（任意槽位均可）", "Global effect (any socket)"))
                        .Append("</color>");
                }
                sb.Append("</size>");
                hasPrimary = true;
            }
            else if (advice.BestSlot != SkillSlotIds.Unknown)
            {
                string tag = advice.IsCalibrated
                    ? Loc.T("整套 DPS", "Build DPS")
                    : Loc.T("槽位倍率", "Slot mult");
                sb.Append("<size=86%><color=").Append(Accent).Append("><b>")
                    .Append(Loc.T("最佳镶嵌槽位", "Best Socket"))
                    .Append("</b></color> <color=").Append(Gold).Append("><b>★ ")
                    .Append(SkillSlotIds.Label(advice.BestSlot)).Append(" · ").Append(advice.BestSkillName)
                    .Append("</b></color> <color=").Append(PercentColor(advice.BestBuildDpsPercent)).Append("><b>")
                    .Append(advice.BestBuildDpsPercent.ToString("+0.#;-0.#;0")).Append("%</b></color> <color=").Append(Muted).Append(">")
                    .Append(tag).Append("</color></size>");
                hasPrimary = true;
            }

            if (hasDismantle && (rank >= 1 || !hasPrimary))
            {
                if (hasPrimary) sb.Append('\n');
                sb.Append("<size=82%><color=").Append(Muted).Append(">")
                    .Append(string.Format(Loc.T("拆解 +{0} 梦尘", "Dismantle +{0} dust"), advice.DismantleDustAmount));
                if (rank >= 1 && advice.DismantleEquivalentBuildDpsPercent.HasValue && !string.IsNullOrEmpty(advice.BestUpgradeWithDismantleName))
                {
                    float eqPct = advice.DismantleEquivalentBuildDpsPercent.Value;
                    sb.Append(" · <color=").Append(PercentColor(eqPct)).Append(">")
                        .Append(string.Format(
                            Loc.T("≈ {0}%（投给 {1}）", "≈ {0}% (into {1})"),
                            eqPct.ToString("+0.#;-0.#;0"),
                            advice.BestUpgradeWithDismantleName))
                        .Append("</color>");
                }
                sb.Append("</color></size>");
            }

            return sb.ToString();
        }

        /// <summary>
        /// A2: Compact 1-2 line Chaos / Corrupted Chaos Altar card projection (fits cleanly inside descText).
        /// </summary>
        public static string RenderChaosReward(ImpactReport report)
        {
            return RenderChaosReward(report, ExperienceTiers.Standard, IsShowDetailsHeld());
        }

        public static string RenderChaosReward(ImpactReport report, string detailLevel)
        {
            return RenderChaosReward(report, detailLevel, IsShowDetailsHeld());
        }

        public static string RenderChaosReward(ImpactReport report, ModConfig config)
        {
            string lvl = config != null ? config.TooltipDetailLevel : ExperienceTiers.Standard;
            return RenderChaosReward(report, lvl, IsShowDetailsHeld());
        }

        internal static string RenderChaosReward(ImpactReport report, string detailLevel, bool detailsHeld)
        {
            if (report == null || !report.HasContent) return null;
            int baseRank = ExperienceTiers.Rank(detailLevel);
            int effRank = Math.Min(2, baseRank + (detailsHeld ? 1 : 0));

            StringBuilder sb = new StringBuilder(192);
            bool any = false;

            if (report.WholeBuildDpsPercent.HasValue)
            {
                float pct = report.WholeBuildDpsPercent.Value;
                sb.Append("<color=").Append(Accent).Append("><b>")
                    .Append(Loc.T("整套 DPS ", "Build DPS "))
                    .Append("</b></color><color=").Append(PercentColor(pct)).Append("><b>")
                    .Append(pct.ToString("+0.#;-0.#;0")).Append("%</b></color>");
                any = true;
            }
            else if (report.SlotOutputPercent.HasValue)
            {
                float pct = report.SlotOutputPercent.Value;
                sb.Append("<color=").Append(Accent).Append("><b>")
                    .Append(Loc.T("本槽 ", "Slot "))
                    .Append("</b></color><color=").Append(PercentColor(pct)).Append("><b>")
                    .Append(pct.ToString("+0.#;-0.#;0")).Append("%</b></color>");
                any = true;
            }

            int maxPrimary = effRank == 0 ? (any ? 0 : 1) : report.PrimaryMetrics.Count;
            int addedPrimary = 0;
            for (int i = 0; i < report.PrimaryMetrics.Count && addedPrimary < maxPrimary; i++)
            {
                MetricChange pm = report.PrimaryMetrics[i];
                if (pm == null || !pm.HasChange) continue;
                if (any) sb.Append("  ·  ");
                bool good = pm.Kind == MetricKind.Cooldown ? pm.Delta < 0f : pm.Delta > 0f;
                string col = good ? Positive : Negative;
                sb.Append("<color=").Append(col).Append("><b>")
                    .Append(pm.Label).Append(' ').Append(FormatCompactMetricDelta(pm))
                    .Append("</b></color>");
                any = true;
                addedPrimary++;
            }

            bool hasNote = report.Notes.Count > 0 && !string.IsNullOrEmpty(report.Notes[0]);
            if (!any && !hasNote) return null;

            string modeBadge = report.Mode == PredictionMode.TelemetryCalibrated
                ? Loc.T("实战校准", "Calibrated")
                : Loc.T("理论预估", "Cold-start");

            if (any)
            {
                if (effRank >= 1)
                {
                    sb.Append(" <size=80%><color=").Append(Muted).Append(">[")
                        .Append(modeBadge).Append("]</color></size>");
                }
                if (effRank >= 1 && hasNote)
                {
                    sb.Append("\n<size=84%><color=").Append(Gold).Append(">").Append(report.Notes[0]).Append("</color></size>");
                }
            }
            else
            {
                sb.Append("<color=").Append(Accent).Append("><b>")
                    .Append(report.HeaderTitle ?? Loc.T("混沌收益预估", "Chaos Impact"))
                    .Append("</b></color>");
                if (effRank >= 1)
                {
                    sb.Append(" <size=80%><color=").Append(Muted).Append(">[")
                        .Append(modeBadge).Append("]</color></size>");
                }
                sb.Append("\n<size=84%><color=").Append(Gold).Append(">").Append(report.Notes[0]).Append("</color></size>");
            }

            if (effRank >= 2)
            {
                if (report.StatChanges.Count > 0)
                {
                    sb.Append("\n<size=80%><color=").Append(Muted).Append(">");
                    int sc = Math.Min(3, report.StatChanges.Count);
                    for (int i = 0; i < sc; i++)
                    {
                        MetricChange st = report.StatChanges[i];
                        if (i > 0) sb.Append(" · ");
                        sb.Append(st.Label).Append(' ').Append(FormatCompactMetricDelta(st));
                    }
                    sb.Append("</color></size>");
                }
                for (int i = 1; i < report.Notes.Count && i < 3; i++)
                {
                    if (!string.IsNullOrEmpty(report.Notes[i]))
                    {
                        sb.Append("\n<size=78%><color=").Append(Muted).Append(">").Append(report.Notes[i]).Append("</color></size>");
                    }
                }
            }

            return sb.ToString();
        }

        private static string FormatCompactMetricDelta(MetricChange pm)
        {
            if (pm.Kind == MetricKind.Percent)
            {
                return (pm.Delta * 100f).ToString("+0.#;-0.#;0")
                    + (Math.Abs(pm.Current) > 0.0001f ? Loc.T("pp", "pp") : "%");
            }
            if (pm.Kind == MetricKind.Cooldown)
            {
                return FormatMetricValue(pm.Kind, pm.Current) + "→" + FormatMetricValue(pm.Kind, pm.Next);
            }
            if (pm.Kind == MetricKind.Number)
            {
                if (Math.Abs(pm.Current) > 0.0001f)
                {
                    return FormatMetricValue(pm.Kind, pm.Current) + "→" + FormatMetricValue(pm.Kind, pm.Next);
                }
                return pm.Delta.ToString("+0.##;-0.##;0");
            }
            if (Math.Abs(pm.Current) > 0.0001f)
            {
                return pm.RelativePercent.ToString("+0.#;-0.#;0") + "%";
            }
            return pm.Delta.ToString("+0.#;-0.#;0");
        }

        private static string PercentColor(float pct)
        {
            if (Math.Abs(pct) < 0.05f) return Muted;
            return pct > 0f ? Positive : Negative;
        }

        private static void AppendMetric(StringBuilder sb, MetricChange m)
        {
            if (m == null) return;
            sb.Append('\n').Append(m.Label).Append(": ");
            string curStr = FormatMetricValue(m.Kind, m.Current);
            if (!m.HasChange)
            {
                sb.Append("<color=").Append(Gold).Append(">").Append(curStr).Append("</color>");
                return;
            }
            string nextStr = FormatMetricValue(m.Kind, m.Next);
            bool good = m.Kind == MetricKind.Cooldown ? m.Delta < 0f : m.Delta > 0f;
            string col = good ? Positive : Negative;
            sb.Append(curStr).Append(" → <color=").Append(col).Append(">").Append(nextStr).Append("</color>");
            if (Math.Abs(m.Current) > 0.0001f && m.Kind != MetricKind.Percent)
            {
                sb.Append(" <size=85%><color=").Append(col).Append(">(")
                    .Append(m.RelativePercent.ToString("+0.#;-0.#;0")).Append("%)</color></size>");
            }
            else if (m.Kind == MetricKind.Percent)
            {
                sb.Append(" <size=85%><color=").Append(col).Append(">(")
                    .Append((m.Delta * 100f).ToString("+0.#;-0.#;0")).Append(Loc.T("pp", "pp")).Append(")</color></size>");
            }
        }

        private static string FormatMetricValue(MetricKind kind, float value)
        {
            if (kind == MetricKind.Percent) return (value * 100f).ToString("0.#") + "%";
            if (kind == MetricKind.Cooldown) return value.ToString("0.##") + Loc.T("秒", "s");
            if (kind == MetricKind.Damage || kind == MetricKind.Dps || kind == MetricKind.Heal || kind == MetricKind.Shield)
                return UiFactory.FormatAmount(value);
            if (Math.Abs(value) >= 100f) return value.ToString("0");
            return value.ToString("0.##");
        }

        private static bool IsShowDetailsHeld()
        {
            try
            {
                return DewSave.profileMain != null
                    && DewInput.GetButton(DewSave.profileMain.controls.showDetails, false);
            }
            catch
            {
                return false;
            }
        }
    }
}
