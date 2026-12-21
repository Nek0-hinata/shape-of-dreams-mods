using System;
using System.Collections.Generic;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// 0-Cost Socket Optimizer &amp; Ground/Shop Essence Best-Socket Advisor.
    /// Computes exact Build DPS % gain from moving any non-global essence across equipped slots.
    /// </summary>
    internal static class SocketOptimizer
    {
        private static readonly HeroSkillLocation[] Slots =
        {
            HeroSkillLocation.Q,
            HeroSkillLocation.W,
            HeroSkillLocation.E,
            HeroSkillLocation.R,
            HeroSkillLocation.Identity,
            HeroSkillLocation.Movement,
        };

        public static List<SocketSwapRecommendation> OptimizeEquippedSockets(Hero hero, PlayerEpochSnapshot epoch)
        {
            List<SocketSwapRecommendation> results = new List<SocketSwapRecommendation>();
            if (hero == null || hero.Skill == null || hero.Skill.gems == null || epoch == null || epoch.CalibrationTotalBuildDamage <= 1f)
            {
                return results;
            }

            FinalStats stats = hero.Status != null ? hero.Status.finalStats : default(FinalStats);
            float buildTotal = epoch.CalibrationTotalBuildDamage;

            foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
            {
                Gem gem = pair.Value;
                if (gem == null) continue;
                int fromSlot = (int)pair.Key.skill;
                SlotEpochStats fromStats;
                if (!epoch.Slots.TryGetValue(fromSlot, out fromStats) || fromStats == null) continue;

                GemUpgradeProfile prof = GemCatalogAnalyzer.Analyze(gem, gem.quality, gem.quality, stats, stats, epoch);
                if (prof.IsGlobal) continue;

                bool hasMult = prof.CurModValue.HasValue && Math.Abs(prof.CurModValue.Value) > 0.005f;
                bool hasCd = prof.OldCdFactor.HasValue && Math.Abs(prof.OldCdFactor.Value - 1f) > 0.01f;
                if (!hasMult && !hasCd) continue;

                SkillTrigger fromSkill = hero.Skill.GetSkill(pair.Key.skill);
                int fromElem = fromSkill != null ? ColdStartSolver.InferElementFromTags((int)fromSkill.tags) : -1;
                bool fromCanCdr = epoch.GetSlotCanReceiveCdr(fromSlot, fromSlot != SkillSlotIds.R);
                float fromMult = EffectiveSlotMultiplier(prof, fromElem, fromCanCdr);
                if (fromMult <= 0.01f) continue;

                float fromBase = fromStats.CalibrationDirect + fromStats.CalibrationRatioChain;
                float fromIndep = fromStats.CalibrationIndependent;
                float cdOnlyFrom = (hasCd && fromCanCdr) ? (1f / Math.Max(0.05f, prof.OldCdFactor.Value)) : 1f;
                float lossOnFrom = fromBase * (1f - 1f / fromMult) + fromIndep * (1f - 1f / cdOnlyFrom);

                SocketSwapRecommendation best = null;
                for (int s = 0; s < Slots.Length; s++)
                {
                    int toSlot = (int)Slots[s];
                    if (toSlot == fromSlot) continue;
                    SkillTrigger toSkill = hero.Skill.GetSkill(Slots[s]);
                    if (toSkill == null) continue;
                    SlotEpochStats toStats;
                    if (!epoch.Slots.TryGetValue(toSlot, out toStats) || toStats == null || toStats.TotalPostArmorDamage <= 1f) continue;

                    int toElem = ColdStartSolver.InferElementFromTags((int)toSkill.tags);
                    bool toCanCdr = epoch.GetSlotCanReceiveCdr(toSlot, toSlot != SkillSlotIds.R);
                    float toMult = EffectiveSlotMultiplier(prof, toElem, toCanCdr);
                    float cdOnlyTo = (hasCd && toCanCdr) ? (1f / Math.Max(0.05f, prof.OldCdFactor.Value)) : 1f;
                    float toBase = toStats.CalibrationDirect + toStats.CalibrationRatioChain;
                    float toIndep = toStats.CalibrationIndependent;
                    float gainOnTo = toBase * (toMult - 1f) + toIndep * (cdOnlyTo - 1f);

                    float netGain = gainOnTo - lossOnFrom;
                    float netPct = netGain / buildTotal * 100f;
                    if (netPct < 1.5f) continue;
                    if (best == null || netPct > best.BuildDpsGainPercent)
                    {
                        best = new SocketSwapRecommendation
                        {
                            GemTypeKey = gem.GetType().Name,
                            GemDisplayName = IdentityResolver.LocalizeGem(gem),
                            FromSlot = fromSlot,
                            ToSlot = toSlot,
                            FromSkillName = fromSkill != null ? IdentityResolver.LocalizeSkill(fromSkill, fromSkill.currentConfigIndex) : SkillSlotIds.Label(fromSlot),
                            ToSkillName = IdentityResolver.LocalizeSkill(toSkill, toSkill.currentConfigIndex),
                            BuildDpsGainPercent = netPct,
                            FromSlotImpactPercent = fromStats.TotalPostArmorDamage > 1f ? (-lossOnFrom / fromStats.TotalPostArmorDamage * 100f) : 0f,
                            ToSlotImpactPercent = gainOnTo / toStats.TotalPostArmorDamage * 100f,
                            Reason = hasCd && !fromCanCdr && toCanCdr
                                ? Loc.T("原槽不吃冷却急速", "Source ignores CDR")
                                : Loc.T("高占比输出槽收益更高", "Higher DPS share slot")
                        };
                    }
                }
                if (best != null) results.Add(best);
            }

            results.Sort(delegate(SocketSwapRecommendation a, SocketSwapRecommendation b)
            {
                return b.BuildDpsGainPercent.CompareTo(a.BuildDpsGainPercent);
            });
            return results;
        }

        public static GroundGemAdvice EvaluateGroundGem(Hero hero, Gem gem, PlayerEpochSnapshot epoch)
        {
            if (hero == null || hero.Skill == null || gem == null) return null;
            FinalStats stats = hero.Status != null ? hero.Status.finalStats : default(FinalStats);
            GemUpgradeProfile prof = GemCatalogAnalyzer.Analyze(gem, gem.quality, gem.quality, stats, stats, epoch);

            GroundGemAdvice advice = new GroundGemAdvice();
            advice.GemDisplayName = IdentityResolver.LocalizeGem(gem);
            advice.IsGlobal = prof.IsGlobal;
            advice.BestSlot = SkillSlotIds.Unknown;
            advice.RunnerUpSlot = SkillSlotIds.Unknown;

            if (prof.IsGlobal)
            {
                advice.StatSummary = Loc.T("全局生效（任意槽位均可）", "Global effect (any socket)");
                return advice;
            }

            bool hasCalibrated = epoch != null && epoch.CalibrationTotalBuildDamage > 1f;
            List<KeyValuePair<int, float>> scores = new List<KeyValuePair<int, float>>();
            List<string> skillNames = new List<string>();
            if (hasCalibrated)
            {
                FillGroundScores(hero, epoch, prof, true, scores, skillNames);
            }
            if (scores.Count == 0)
            {
                hasCalibrated = false;
                FillGroundScores(hero, epoch, prof, false, scores, skillNames);
            }
            advice.IsCalibrated = hasCalibrated;

            if (scores.Count == 0) return null;

            int bestIdx = 0;
            int runIdx = -1;
            for (int i = 1; i < scores.Count; i++)
            {
                if (scores[i].Value > scores[bestIdx].Value)
                {
                    runIdx = bestIdx;
                    bestIdx = i;
                }
                else if (runIdx < 0 || scores[i].Value > scores[runIdx].Value)
                {
                    runIdx = i;
                }
            }

            if (Math.Abs(scores[bestIdx].Value) < 0.05f && !hasCalibrated) return null;

            advice.BestSlot = scores[bestIdx].Key;
            advice.BestSkillName = skillNames[bestIdx];
            advice.BestBuildDpsPercent = scores[bestIdx].Value;
            if (runIdx >= 0 && runIdx != bestIdx)
            {
                advice.RunnerUpSlot = scores[runIdx].Key;
                advice.RunnerUpSkillName = skillNames[runIdx];
                advice.RunnerUpBuildDpsPercent = scores[runIdx].Value;
            }
            return advice;
        }

        private static void FillGroundScores(
            Hero hero,
            PlayerEpochSnapshot epoch,
            GemUpgradeProfile prof,
            bool useCalibrated,
            List<KeyValuePair<int, float>> scores,
            List<string> skillNames)
        {
            for (int s = 0; s < Slots.Length; s++)
            {
                SkillTrigger st = hero.Skill.GetSkill(Slots[s]);
                if (st == null) continue;
                int slot = (int)Slots[s];
                int elem = ColdStartSolver.InferElementFromTags((int)st.tags);
                bool canCdr = useCalibrated ? epoch.GetSlotCanReceiveCdr(slot, slot != SkillSlotIds.R) : SlotHasCdr(st);
                float mult = EffectiveSlotMultiplier(prof, elem, canCdr);
                float pct;
                if (useCalibrated)
                {
                    SlotEpochStats ss;
                    if (!epoch.Slots.TryGetValue(slot, out ss) || ss == null || ss.TotalPostArmorDamage <= 1f) continue;
                    float basePart = ss.CalibrationDirect + ss.CalibrationRatioChain;
                    float indepPart = ss.CalibrationIndependent;
                    float cdOnly = (prof.OldCdFactor.HasValue && canCdr) ? (1f / Math.Max(0.05f, prof.OldCdFactor.Value)) : 1f;
                    float gain = basePart * (mult - 1f) + indepPart * (cdOnly - 1f);
                    pct = gain / epoch.CalibrationTotalBuildDamage * 100f;
                }
                else
                {
                    pct = (mult - 1f) * 100f;
                }
                scores.Add(new KeyValuePair<int, float>(slot, pct));
                skillNames.Add(IdentityResolver.LocalizeSkill(st, st.currentConfigIndex));
            }
        }

        private static float EffectiveSlotMultiplier(GemUpgradeProfile prof, int elem, bool canCdr)
        {
            float m = 1f;
            if (prof.CurModValue.HasValue)
            {
                float v = prof.CurModValue.Value;
                if (elem == 2 && prof.LightAmpOverride.HasValue) v = prof.LightAmpOverride.Value;
                m *= prof.IsReductionMod ? Math.Max(0.05f, 1f - Math.Max(0f, Math.Min(1f, v))) : (1f + v);
            }
            if (prof.OldCdFactor.HasValue && prof.OldCdFactor.Value > 0.05f && (!prof.RequiresCdr || canCdr))
            {
                m *= 1f / prof.OldCdFactor.Value;
            }
            return m;
        }

        private static bool SlotHasCdr(SkillTrigger st)
        {
            if (st == null || st.configs == null || st.configs.Length == 0) return false;
            int idx = st.currentConfigIndex;
            if (idx < 0 || idx >= st.configs.Length) idx = 0;
            return st.configs[idx] != null && st.configs[idx].canReceiveCooldownReduction;
        }
    }
}
