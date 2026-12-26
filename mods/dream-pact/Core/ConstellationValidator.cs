using System;
using System.Collections.Generic;
using System.Globalization;

namespace ShapeOfDreamsDreamPact.Core
{
    public sealed class SanitizedLoadoutPlan
    {
        public bool WasModified;
        public int ClampedSkillQ;
        public int ClampedSkillR;
        public int ClampedSkillTrait;
        public int ClampedSkillMovement;
        public bool ClearDejavu;
        public readonly List<StarEntrySnapshot> ValidDestruction = new List<StarEntrySnapshot>();
        public readonly List<StarEntrySnapshot> ValidLife = new List<StarEntrySnapshot>();
        public readonly List<StarEntrySnapshot> ValidImagination = new List<StarEntrySnapshot>();
        public readonly List<StarEntrySnapshot> ValidFlexible = new List<StarEntrySnapshot>();
    }

    /// <summary>
    /// Pure-C# Constellation, Loadout, Hero Pool & Deja Vu validator (AC-L01..AC-L07).
    /// Zero Unity/Dew dependencies; deterministic and host-mod aware.
    /// </summary>
    public static class ConstellationValidator
    {
        public static List<AnomalyRecord> Validate(
            LoadoutAuditInput input,
            HostModCompatibilityProfile compat,
            double nowSeconds,
            out SanitizedLoadoutPlan plan)
        {
            List<AnomalyRecord> anomalies = new List<AnomalyRecord>();
            plan = new SanitizedLoadoutPlan();
            if (input == null) return anomalies;

            bool relaxHeroPool = compat != null && compat.RelaxHeroAndStarPool;
            bool relaxLimboDejavu = compat != null && compat.RelaxLimboDejavu;

            // AC-L05: Playable hero pool check
            if (!relaxHeroPool && (!input.IsHeroIncludedInGame || input.IsHeroExcludedFromPool))
            {
                anomalies.Add(Make(
                    "AC-L05",
                    EvidenceTier.Tier1Deterministic,
                    input,
                    nowSeconds,
                    "非法或未开放的旅行者类型",
                    "Invalid or excluded traveler type",
                    "Hero=" + (input.HeroTypeName ?? "")));
            }

            // AC-L04: Loadout skill index bounds
            plan.ClampedSkillQ = CheckSkillIndex("Q", input.SkillQIndex, input.AvailableQCount, input, nowSeconds, anomalies, ref plan.WasModified);
            plan.ClampedSkillR = CheckSkillIndex("R", input.SkillRIndex, input.AvailableRCount, input, nowSeconds, anomalies, ref plan.WasModified);
            plan.ClampedSkillTrait = CheckSkillIndex("Identity", input.SkillTraitIndex, input.AvailableTraitCount, input, nowSeconds, anomalies, ref plan.WasModified);
            plan.ClampedSkillMovement = CheckSkillIndex("Movement", input.SkillMovementIndex, input.AvailableMovementCount, input, nowSeconds, anomalies, ref plan.WasModified);

            // AC-L06: Illegal Deja Vu item (e.g. Limbo allowDejavu == false, banned item, or excluded item)
            if (!string.IsNullOrEmpty(input.SelectedDejavuItem))
            {
                if (!relaxLimboDejavu && !input.AllowDejavu)
                {
                    plan.ClearDejavu = true;
                    plan.WasModified = true;
                    anomalies.Add(Make(
                        "AC-L06",
                        EvidenceTier.Tier1Deterministic,
                        input,
                        nowSeconds,
                        "在禁止既视感的模式（如迷失域）携带既视感道具",
                        "Deja Vu item equipped while Deja Vu is disabled (e.g. Limbo)",
                        "Item=" + input.SelectedDejavuItem));
                }
                else if (input.IsDejavuBanned || !input.IsDejavuIncludedInGame)
                {
                    plan.ClearDejavu = true;
                    plan.WasModified = true;
                    anomalies.Add(Make(
                        "AC-L06",
                        EvidenceTier.Tier1Deterministic,
                        input,
                        nowSeconds,
                        "携带已被禁用或非法的既视感道具",
                        "Banned or non-included Deja Vu item equipped",
                        "Item=" + input.SelectedDejavuItem));
                }
            }

            // Partition stars by category & validate AC-L01, AC-L02, AC-L03, AC-L07
            int[] categoryCounts = new int[4];
            int[] categoryCaps = new int[4];
            categoryCaps[(int)PactStarCategory.Destruction] = Math.Max(0, input.MaxDestructionSlots);
            categoryCaps[(int)PactStarCategory.Life] = Math.Max(0, input.MaxLifeSlots);
            categoryCaps[(int)PactStarCategory.Imagination] = Math.Max(0, input.MaxImaginationSlots);
            categoryCaps[(int)PactStarCategory.Flexible] = Math.Max(0, input.MaxFlexibleSlots);

            HashSet<string> seenStars = new HashSet<string>(StringComparer.Ordinal);
            List<StarEntrySnapshot> stars = input.Stars ?? new List<StarEntrySnapshot>();

            int overBudgetReportedMask = 0;

            for (int i = 0; i < stars.Count; i++)
            {
                StarEntrySnapshot s = stars[i];
                if (s == null || string.IsNullOrEmpty(s.Name))
                {
                    plan.WasModified = true;
                    continue;
                }

                int catIdx = (int)s.ListCategory;
                if (catIdx < 0 || catIdx > 3)
                {
                    plan.WasModified = true;
                    anomalies.Add(Make(
                        "AC-L03",
                        EvidenceTier.Tier1Deterministic,
                        input,
                        nowSeconds,
                        "星座槽位分类无效",
                        "Invalid constellation category",
                        "Star=" + s.Name));
                    continue;
                }

                // AC-L03a: Unknown / excluded star
                if (!relaxHeroPool && !s.IsIncludedInGame)
                {
                    plan.WasModified = true;
                    anomalies.Add(Make(
                        "AC-L03",
                        EvidenceTier.Tier1Deterministic,
                        input,
                        nowSeconds,
                        "携带未开放或不存在的星座",
                        "Non-included or unknown constellation star",
                        "Star=" + s.Name));
                    continue;
                }

                // AC-L03b: Duplicate star across any tree
                if (!seenStars.Add(s.Name))
                {
                    plan.WasModified = true;
                    anomalies.Add(Make(
                        "AC-L03",
                        EvidenceTier.Tier1Deterministic,
                        input,
                        nowSeconds,
                        "重复装备相同星座",
                        "Duplicate constellation star equipped",
                        "Star=" + s.Name));
                    continue;
                }

                // AC-L03c: Wrong-color star (Flexible accepts any color)
                if (s.ListCategory != PactStarCategory.Flexible && s.PrefabCategory != s.ListCategory)
                {
                    plan.WasModified = true;
                    anomalies.Add(Make(
                        "AC-L03",
                        EvidenceTier.Tier1Deterministic,
                        input,
                        nowSeconds,
                        "星座颜色与所属星座槽不匹配",
                        "Constellation star placed in wrong color tree",
                        "Star=" + s.Name + " List=" + s.ListCategory + " Prefab=" + s.PrefabCategory));
                    continue;
                }

                // AC-L03d: Wrong-hero or incompatible star
                if (!relaxHeroPool && (!s.MatchesHero || s.IsIncompatible))
                {
                    plan.WasModified = true;
                    anomalies.Add(Make(
                        "AC-L03",
                        EvidenceTier.Tier1Deterministic,
                        input,
                        nowSeconds,
                        "携带其他旅行者专属或不兼容星座",
                        "Wrong-traveler or incompatible constellation star",
                        "Star=" + s.Name + " Hero=" + (input.HeroTypeName ?? "")));
                    continue;
                }

                // AC-L01: Budget cap per category
                categoryCounts[catIdx]++;
                if (categoryCounts[catIdx] > categoryCaps[catIdx])
                {
                    plan.WasModified = true;
                    int bit = 1 << catIdx;
                    if ((overBudgetReportedMask & bit) == 0)
                    {
                        overBudgetReportedMask |= bit;
                        anomalies.Add(Make(
                            "AC-L01",
                            EvidenceTier.Tier1Deterministic,
                            input,
                            nowSeconds,
                            "星座槽位数量超出上限",
                            "Constellation star count exceeds traveler slot cap",
                            s.ListCategory + " cap=" + categoryCaps[catIdx].ToString(CultureInfo.InvariantCulture)));
                    }
                    continue;
                }

                // AC-L02: Star level bounds [1, maxStarLevel]
                int maxLvl = s.MaxLevel > 0 ? s.MaxLevel : 1;
                int clampedLevel = s.Level;
                if (s.Level < 1 || s.Level > maxLvl)
                {
                    plan.WasModified = true;
                    clampedLevel = s.Level < 1 ? 1 : maxLvl;
                    anomalies.Add(Make(
                        "AC-L02",
                        EvidenceTier.Tier1Deterministic,
                        input,
                        nowSeconds,
                        "星座等级超出合法上限",
                        "Constellation star level exceeds maxStarLevel",
                        string.Format(CultureInfo.InvariantCulture, "{0} lv={1} max={2}", s.Name, s.Level, maxLvl)));
                }

                // AC-L07: Mastery vs Star required level (Advisory Tier 3 only after 5s join grace)
                if (input.HasProfileStats && input.JoinedElapsedSeconds >= 5.0
                    && s.RequiredMasteryLevel > 0 && input.HeroMasteryLevel < s.RequiredMasteryLevel)
                {
                    anomalies.Add(Make(
                        "AC-L07",
                        EvidenceTier.Tier3HeuristicAdvisory,
                        input,
                        nowSeconds,
                        "星座熟练度要求高于上报档案等级（参考）",
                        "Star mastery requirement exceeds reported profile mastery (advisory)",
                        string.Format(CultureInfo.InvariantCulture, "{0} req={1} profile={2}", s.Name, s.RequiredMasteryLevel, input.HeroMasteryLevel)));
                }

                StarEntrySnapshot validCopy = new StarEntrySnapshot();
                validCopy.Name = s.Name;
                validCopy.Level = clampedLevel;
                validCopy.ListCategory = s.ListCategory;
                validCopy.PrefabCategory = s.PrefabCategory;
                validCopy.MaxLevel = maxLvl;
                validCopy.RequiredMasteryLevel = s.RequiredMasteryLevel;
                validCopy.IsIncludedInGame = s.IsIncludedInGame;
                validCopy.MatchesHero = s.MatchesHero;
                validCopy.IsIncompatible = s.IsIncompatible;

                if (s.ListCategory == PactStarCategory.Destruction) plan.ValidDestruction.Add(validCopy);
                else if (s.ListCategory == PactStarCategory.Life) plan.ValidLife.Add(validCopy);
                else if (s.ListCategory == PactStarCategory.Imagination) plan.ValidImagination.Add(validCopy);
                else plan.ValidFlexible.Add(validCopy);
            }

            return anomalies;
        }

        private static int CheckSkillIndex(
            string slotLabel,
            int index,
            int availableCount,
            LoadoutAuditInput input,
            double nowSeconds,
            List<AnomalyRecord> anomalies,
            ref bool modified)
        {
            int maxValid = availableCount > 0 ? (availableCount - 1) : 0;
            if (index < 0 || index > maxValid)
            {
                modified = true;
                anomalies.Add(Make(
                    "AC-L04",
                    EvidenceTier.Tier1Deterministic,
                    input,
                    nowSeconds,
                    "初始技能索引越界",
                    "Loadout skill index out of bounds",
                    string.Format(CultureInfo.InvariantCulture, "{0}={1} max={2}", slotLabel, index, maxValid)));
                return 0;
            }
            return index;
        }

        private static AnomalyRecord Make(
            string ruleId,
            EvidenceTier tier,
            LoadoutAuditInput input,
            double nowSeconds,
            string zh,
            string en,
            string detail)
        {
            AnomalyRecord r = new AnomalyRecord();
            r.RuleId = ruleId;
            r.Tier = tier;
            r.PlayerGuid = input.PlayerGuid ?? string.Empty;
            r.PlayerName = input.PlayerName ?? string.Empty;
            r.SummaryZh = zh;
            r.SummaryEn = en;
            r.Detail = detail ?? string.Empty;
            r.TimestampSeconds = nowSeconds;
            return r;
        }
    }
}
