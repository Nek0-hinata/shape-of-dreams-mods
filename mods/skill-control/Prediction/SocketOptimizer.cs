using System;
using System.Collections.Generic;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Capacity-aware 0-Cost Socket Optimizer (1-way moves + 2-way swaps),
    /// Ground/Shop Essence Advisor (Duplicate Merge + Dismantle Comparison + Shop Gold ROI),
    /// and Live Drag-Equip Delta Evaluator.
    /// Uses DPS-normalized per-slot calibration so granular ResetSlot never skews recommendations.
    /// </summary>
    internal static class SocketOptimizer
    {
        private const float ConditionalFallbackUptime = 0.55f;
        private const float MinSwapGainPercent = 1.5f;

        private static readonly HeroSkillLocation[] Slots =
        {
            HeroSkillLocation.Q,
            HeroSkillLocation.W,
            HeroSkillLocation.E,
            HeroSkillLocation.R,
            HeroSkillLocation.Identity,
            HeroSkillLocation.Movement,
        };

        private sealed class EquippedGemEntry
        {
            public Gem Gem;
            public string TypeKey;
            public int Slot;
            public SkillTrigger Skill;
            public GemUpgradeProfile Profile;
            public float ObservedUptime;
        }

        public static List<SocketSwapRecommendation> OptimizeEquippedSockets(Hero hero, PlayerEpochSnapshot epoch)
        {
            List<SocketSwapRecommendation> results = new List<SocketSwapRecommendation>();
            if (hero == null || hero.Skill == null || hero.Skill.gems == null || epoch == null || epoch.CalibrationTotalBuildDps <= 0.001f)
            {
                return results;
            }

            FinalStats stats = hero.Status != null ? hero.Status.finalStats : default(FinalStats);
            float buildDps = epoch.CalibrationTotalBuildDps;
            float epochSec = Math.Max(1f, epoch.ActiveCombatSeconds);

            // Count occupied & max capacity per slot so we never suggest moving into 0-socket or full slots without a 2-way swap.
            Dictionary<int, int> occupiedCount = new Dictionary<int, int>();
            Dictionary<int, int> maxCapacity = new Dictionary<int, int>();
            Dictionary<int, List<EquippedGemEntry>> gemsBySlot = new Dictionary<int, List<EquippedGemEntry>>();
            for (int s = 0; s < Slots.Length; s++)
            {
                int slotId = (int)Slots[s];
                occupiedCount[slotId] = 0;
                maxCapacity[slotId] = SafeGetMaxGemCount(hero.Skill, Slots[s]);
                gemsBySlot[slotId] = new List<EquippedGemEntry>();
            }

            List<EquippedGemEntry> allEntries = new List<EquippedGemEntry>();
            foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
            {
                Gem gem = pair.Value;
                if (gem == null) continue;
                int slotId = (int)pair.Key.skill;
                if (occupiedCount.ContainsKey(slotId)) occupiedCount[slotId] = occupiedCount[slotId] + 1;

                string key = gem.GetType().Name;
                if (GemRegistry.IsGlobalOnly(key)) continue;

                GemUpgradeProfile prof = GemCatalogAnalyzer.Analyze(gem, gem.quality, gem.quality, stats, stats, epoch, hero);
                if (!HasSocketRelevantEffect(prof)) continue;

                SlotEpochStats fromStats;
                epoch.Slots.TryGetValue(slotId, out fromStats);
                float obsUptime = ComputeObservedUptime(epoch, key, slotId, fromStats, prof, epochSec);

                EquippedGemEntry entry = new EquippedGemEntry
                {
                    Gem = gem,
                    TypeKey = key,
                    Slot = slotId,
                    Skill = hero.Skill.GetSkill(pair.Key.skill),
                    Profile = prof,
                    ObservedUptime = obsUptime,
                };
                allEntries.Add(entry);
                if (gemsBySlot.ContainsKey(slotId)) gemsBySlot[slotId].Add(entry);
            }

            HashSet<string> seenTwoWayPairs = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < allEntries.Count; i++)
            {
                EquippedGemEntry a = allEntries[i];
                SlotEpochStats fromStats;
                epoch.Slots.TryGetValue(a.Slot, out fromStats);

                float lossA = EstimateRemoveLossDps(a.Profile, a.Skill, fromStats, epoch, a.ObservedUptime, epochSec);
                SocketSwapRecommendation best = null;

                for (int s = 0; s < Slots.Length; s++)
                {
                    int toSlot = (int)Slots[s];
                    if (toSlot == a.Slot) continue;
                    int cap;
                    if (!maxCapacity.TryGetValue(toSlot, out cap) || cap <= 0) continue;

                    SkillTrigger toSkill = hero.Skill.GetSkill(Slots[s]);
                    if (toSkill == null) continue;
                    SlotEpochStats toStats;
                    epoch.Slots.TryGetValue(toSlot, out toStats);

                    int occ = occupiedCount.ContainsKey(toSlot) ? occupiedCount[toSlot] : 0;
                    float targetUptime = a.Profile.IsConditionalMod ? ConditionalFallbackUptime : 1f;
                    float gainA = EstimateAddGainDps(a.Profile, toSkill, toStats, epoch, targetUptime, epochSec);

                    if (occ < cap)
                    {
                        // 1-way move into an open socket
                        float netGainDps = gainA - lossA;
                        float netPct = netGainDps / buildDps * 100f;
                        if (netPct < MinSwapGainPercent) continue;
                        if (best == null || netPct > best.BuildDpsGainPercent)
                        {
                            best = BuildRecommendation(a, toSlot, toSkill, netPct, null, epoch);
                        }
                    }
                    else
                    {
                        // Target slot is full -> evaluate 2-way swaps (a@from <-> b@to)
                        List<EquippedGemEntry> targetGems;
                        if (!gemsBySlot.TryGetValue(toSlot, out targetGems) || targetGems.Count == 0) continue;

                        for (int j = 0; j < targetGems.Count; j++)
                        {
                            EquippedGemEntry b = targetGems[j];
                            if (b.Gem == a.Gem) continue;

                            string pairKey = string.CompareOrdinal(a.TypeKey, b.TypeKey) <= 0
                                ? (a.TypeKey + "|" + b.TypeKey)
                                : (b.TypeKey + "|" + a.TypeKey);
                            if (seenTwoWayPairs.Contains(pairKey)) continue;

                            float lossB = EstimateRemoveLossDps(b.Profile, toSkill, toStats, epoch, b.ObservedUptime, epochSec);
                            float bTargetUptime = b.Profile.IsConditionalMod ? ConditionalFallbackUptime : 1f;
                            float gainB = EstimateAddGainDps(b.Profile, a.Skill, fromStats, epoch, bTargetUptime, epochSec);

                            float netGainDps = (gainA - lossA) + (gainB - lossB);
                            float netPct = netGainDps / buildDps * 100f;
                            if (netPct < MinSwapGainPercent) continue;

                            if (best == null || netPct > best.BuildDpsGainPercent)
                            {
                                best = BuildRecommendation(a, toSlot, toSkill, netPct, b, epoch);
                            }
                        }
                    }
                }

                if (best != null)
                {
                    if (best.IsTwoWaySwap && !string.IsNullOrEmpty(best.SwapBackGemTypeKey))
                    {
                        string pairKey = string.CompareOrdinal(best.GemTypeKey, best.SwapBackGemTypeKey) <= 0
                            ? (best.GemTypeKey + "|" + best.SwapBackGemTypeKey)
                            : (best.SwapBackGemTypeKey + "|" + best.GemTypeKey);
                        seenTwoWayPairs.Add(pairKey);
                    }
                    results.Add(best);
                }
            }

            results.Sort(delegate(SocketSwapRecommendation x, SocketSwapRecommendation y)
            {
                return y.BuildDpsGainPercent.CompareTo(x.BuildDpsGainPercent);
            });
            return results;
        }

        public static GroundGemAdvice EvaluateGroundGem(Hero hero, Gem gem, PlayerEpochSnapshot epoch)
        {
            return EvaluateGroundGem(hero, gem, epoch, -1, -1, hero != null ? hero.owner : DewPlayer.local, null);
        }

        public static GroundGemAdvice EvaluateGroundGem(
            Hero hero,
            Gem gem,
            PlayerEpochSnapshot epoch,
            int overrideQuality,
            int shopGoldCost,
            DewPlayer player,
            PredictionEngine engine)
        {
            if (hero == null || hero.Skill == null || gem == null) return null;
            if (player == null) player = hero.owner != null ? hero.owner : DewPlayer.local;

            int effectiveQ = overrideQuality > 0 ? overrideQuality : gem.quality;
            FinalStats stats = hero.Status != null ? hero.Status.finalStats : default(FinalStats);
            GemUpgradeProfile prof = GemCatalogAnalyzer.Analyze(gem, effectiveQ, effectiveQ, stats, stats, epoch, hero);

            GroundGemAdvice advice = new GroundGemAdvice();
            advice.GemDisplayName = IdentityResolver.LocalizeGem(gem);
            advice.IsGlobal = prof.IsGlobal;
            advice.BestSlot = SkillSlotIds.Unknown;
            advice.RunnerUpSlot = SkillSlotIds.Unknown;
            advice.DuplicateSlot = SkillSlotIds.Unknown;

            // 1. Check duplicate-gem merge rule (IL: HeroSkill.EquipGem forbids duplicates and merges via Gem.GetMergedQuality).
            GemLocation dupLoc;
            Gem dupGem;
            if (hero.Skill.TryGetEquippedGemOfSameType(gem.GetType(), out dupLoc, out dupGem) && dupGem != null)
            {
                advice.HasDuplicateEquipped = true;
                advice.DuplicateSlot = (int)dupLoc.skill;
                SkillTrigger dupSkill = hero.Skill.GetSkill(dupLoc.skill);
                advice.DuplicateSkillName = dupSkill != null
                    ? IdentityResolver.LocalizeSkill(dupSkill, dupSkill.currentConfigIndex)
                    : SkillSlotIds.Label(advice.DuplicateSlot);
                advice.DuplicateCurrentQuality = dupGem.quality;
                advice.MergedQuality = Gem.GetMergedQuality(dupGem.quality, effectiveQ);
                advice.IsCalibrated = epoch != null && epoch.CalibrationTotalBuildDps > 0.001f;

                if (engine != null && advice.MergedQuality > dupGem.quality)
                {
                    ImpactReport mergeRep = engine.PredictGemUpgrade(player, dupGem, advice.MergedQuality, 0, 0, "Free");
                    if (mergeRep != null)
                    {
                        advice.MergeBuildDpsPercent = mergeRep.WholeBuildDpsPercent.HasValue
                            ? mergeRep.WholeBuildDpsPercent
                            : mergeRep.SlotOutputPercent;
                        advice.IsCalibrated = mergeRep.Mode == PredictionMode.TelemetryCalibrated;
                    }
                }
            }
            else if (prof.IsGlobal)
            {
                advice.StatSummary = Loc.T("全局生效（任意槽位均可）", "Global effect (any socket)");
            }
            else
            {
                bool hasCalibrated = epoch != null && epoch.CalibrationTotalBuildDps > 0.001f;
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

                if (scores.Count > 0)
                {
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

                    if (hasCalibrated || Math.Abs(scores[bestIdx].Value) >= 0.05f || prof.SynergyElement >= 0)
                    {
                        advice.BestSlot = scores[bestIdx].Key;
                        advice.BestSkillName = skillNames[bestIdx];
                        advice.BestBuildDpsPercent = scores[bestIdx].Value;
                        if (runIdx >= 0 && runIdx != bestIdx)
                        {
                            advice.RunnerUpSlot = scores[runIdx].Key;
                            advice.RunnerUpSkillName = skillNames[runIdx];
                            advice.RunnerUpBuildDpsPercent = scores[runIdx].Value;
                        }
                    }
                }
            }

            // 2. Native Dismantle value comparison (using ScalingValue.levelOverride = effectiveQ for prefab/shop accuracy!)
            int dismantleDust = TryGetDismantleDust(gem, player, effectiveQ);
            if (dismantleDust > 0)
            {
                advice.DismantleDustAmount = dismantleDust;
                if (engine != null && player != null)
                {
                    int gemStep = PredictionEngine.GetDefaultGemUpgradeStep(100);
                    List<UpgradeRecommendation> ranked = engine.RankBuildUpgrades(player, 1, gemStep, AdvisorSortModes.DustRoi);
                    if (ranked != null)
                    {
                        for (int i = 0; i < ranked.Count; i++)
                        {
                            UpgradeRecommendation r = ranked[i];
                            if (r != null && r.DreamDustCost > 0 && r.Report != null && r.Report.WholeBuildDpsPercent.HasValue && r.Report.WholeBuildDpsPercent.Value > 0.01f)
                            {
                                advice.BestUpgradeWithDismantleName = r.DisplayName;
                                advice.DismantleEquivalentBuildDpsPercent = r.Report.WholeBuildDpsPercent.Value * (dismantleDust / (float)r.DreamDustCost);
                                break;
                            }
                        }
                    }
                }
            }

            // 3. Shop Gold ROI
            if (shopGoldCost > 0)
            {
                advice.ShopGoldCost = shopGoldCost;
                float? gainPct = advice.HasDuplicateEquipped
                    ? advice.MergeBuildDpsPercent
                    : (advice.BestSlot != SkillSlotIds.Unknown ? (float?)advice.BestBuildDpsPercent : null);
                if (gainPct.HasValue)
                {
                    advice.ShopGoldRoiPer100 = gainPct.Value / (shopGoldCost / 100f);
                }
            }

            if (!advice.HasDuplicateEquipped && !advice.IsGlobal && advice.BestSlot == SkillSlotIds.Unknown && advice.DismantleDustAmount <= 0)
            {
                return null;
            }
            return advice;
        }

        /// <summary>
        /// Live drag-and-drop preview when hovering a dragged gem over a skill slot / existing gem.
        /// </summary>
        public static ImpactReport EvaluateGemEquipDelta(
            Hero hero,
            SkillTrigger targetSkill,
            Gem prevGem,
            Gem newGem,
            PlayerEpochSnapshot epoch,
            DewPlayer player,
            PredictionEngine engine)
        {
            if (hero == null || targetSkill == null || newGem == null) return null;

            // Duplicate merge drag
            if (prevGem != null && prevGem.GetType() == newGem.GetType() && engine != null)
            {
                int mergedQ = Gem.GetMergedQuality(prevGem.quality, newGem.quality);
                if (mergedQ > prevGem.quality)
                {
                    ImpactReport mergeRep = engine.PredictGemUpgrade(player, prevGem, mergedQ, 0, 0, "Free");
                    if (mergeRep != null)
                    {
                        mergeRep.HeaderTitle = Loc.T("合并升级预估", "Merge Upgrade");
                        return mergeRep;
                    }
                }
            }

            FinalStats stats = hero.Status != null ? hero.Status.finalStats : default(FinalStats);
            GemUpgradeProfile newProf = GemCatalogAnalyzer.Analyze(newGem, newGem.quality, newGem.quality, stats, stats, epoch, hero);
            bool newAlreadyOnHero = newGem.owner == hero && newGem.skill != null;
            int toSlot = (int)targetSkill.skillType;
            int fromSlot = newAlreadyOnHero ? (int)newGem.skill.skillType : SkillSlotIds.Unknown;
            if (newAlreadyOnHero && fromSlot == toSlot) return null;

            if (epoch == null || epoch.CalibrationTotalBuildDps <= 0.001f)
            {
                int tags = (int)targetSkill.tags;
                int elem = ColdStartSolver.InferElementFromTags(tags);
                bool canCdr = PredictionEngine.GetSkillCanReceiveCdr(targetSkill);
                float newMult = newProf.IsGlobal ? 1f : EffectiveSlotMultiplier(newProf, elem, canCdr, newProf.IsConditionalMod ? ConditionalFallbackUptime : 1f, tags);
                float prevMult = 1f;
                if (prevGem != null && prevGem != newGem)
                {
                    GemUpgradeProfile prevProf = GemCatalogAnalyzer.Analyze(prevGem, prevGem.quality, prevGem.quality, stats, stats, epoch, hero);
                    if (!prevProf.IsGlobal)
                    {
                        prevMult = EffectiveSlotMultiplier(prevProf, elem, canCdr, prevProf.IsConditionalMod ? ConditionalFallbackUptime : 1f, tags);
                    }
                }
                if (prevMult <= 0.05f) prevMult = 0.05f;
                float slotShiftPct = (newMult / prevMult - 1f) * 100f;
                if (Math.Abs(slotShiftPct) < 0.05f) return null;

                ImpactReport coldRep = new ImpactReport();
                coldRep.HeaderTitle = Loc.T("精粹替换对比", "Essence Swap Preview");
                coldRep.Mode = PredictionMode.ColdStartModel;
                coldRep.IsUpgrade = false;
                coldRep.SlotOutputPercent = slotShiftPct;
                coldRep.Notes.Add(Loc.T("当前无实战样本，按本槽理论倍率变化预估。", "No live samples yet; shows theoretical slot multiplier shift."));
                return coldRep;
            }

            SlotEpochStats toStats;
            epoch.Slots.TryGetValue(toSlot, out toStats);
            float buildDps = epoch.CalibrationTotalBuildDps;
            float epochSec = Math.Max(1f, epoch.ActiveCombatSeconds);

            float netDps = 0f;
            float toSlotDeltaDps = 0f;

            if (!newProf.IsGlobal)
            {
                float gainNewOnTo = EstimateAddGainDps(newProf, targetSkill, toStats, epoch, newProf.IsConditionalMod ? ConditionalFallbackUptime : 1f, epochSec);
                netDps += gainNewOnTo;
                toSlotDeltaDps += gainNewOnTo;

                if (newAlreadyOnHero)
                {
                    SlotEpochStats fromStats;
                    epoch.Slots.TryGetValue(fromSlot, out fromStats);
                    float obsUp = ComputeObservedUptime(epoch, newProf.GemKey, fromSlot, fromStats, newProf, epochSec);
                    float lossNewFrom = EstimateRemoveLossDps(newProf, newGem.skill, fromStats, epoch, obsUp, epochSec);
                    netDps -= lossNewFrom;
                }
            }

            if (prevGem != null && prevGem != newGem)
            {
                GemUpgradeProfile prevProf = GemCatalogAnalyzer.Analyze(prevGem, prevGem.quality, prevGem.quality, stats, stats, epoch, hero);
                if (!prevProf.IsGlobal)
                {
                    float prevObsUp = ComputeObservedUptime(epoch, prevProf.GemKey, toSlot, toStats, prevProf, epochSec);
                    float lossPrevOnTo = EstimateRemoveLossDps(prevProf, targetSkill, toStats, epoch, prevObsUp, epochSec);
                    netDps -= lossPrevOnTo;
                    toSlotDeltaDps -= lossPrevOnTo;

                    // If dragging an already-equipped gem onto another gem, game performs a 2-way swap!
                    if (newAlreadyOnHero && fromSlot != SkillSlotIds.Unknown)
                    {
                        SlotEpochStats fromStats;
                        epoch.Slots.TryGetValue(fromSlot, out fromStats);
                        float gainPrevOnFrom = EstimateAddGainDps(prevProf, newGem.skill, fromStats, epoch, prevProf.IsConditionalMod ? ConditionalFallbackUptime : 1f, epochSec);
                        netDps += gainPrevOnFrom;
                    }
                }
            }

            if (Math.Abs(netDps) <= 0.001f && Math.Abs(toSlotDeltaDps) <= 0.001f) return null;

            ImpactReport report = new ImpactReport();
            report.HeaderTitle = Loc.T("精粹替换对比", "Essence Swap Preview");
            report.Mode = PredictionMode.TelemetryCalibrated;
            report.IsUpgrade = false;
            report.SampleCount = toStats != null ? toStats.TotalHits : 0;
            report.WholeBuildDpsPercent = netDps / buildDps * 100f;
            if (toStats != null && toStats.CalibrationTotalDps(epochSec) > 0.001f)
            {
                report.SlotOutputPercent = toSlotDeltaDps / toStats.CalibrationTotalDps(epochSec) * 100f;
            }
            report.Notes.Add(Loc.T("替换后整套 DPS 预估变化。", "Projected build DPS shift from this socket change."));
            return report;
        }

        private static SocketSwapRecommendation BuildRecommendation(
            EquippedGemEntry a,
            int toSlot,
            SkillTrigger toSkill,
            float netPct,
            EquippedGemEntry swapBack,
            PlayerEpochSnapshot epoch)
        {
            bool fromCanCdr = epoch.GetSlotCanReceiveCdr(a.Slot, a.Slot != SkillSlotIds.R);
            bool toCanCdr = epoch.GetSlotCanReceiveCdr(toSlot, toSlot != SkillSlotIds.R);
            bool hasCd = a.Profile.OldCdFactor.HasValue && Math.Abs(a.Profile.OldCdFactor.Value - 1f) > 0.01f;
            int toElem = ColdStartSolver.InferElementFromTags((int)toSkill.tags);

            string reason;
            if (swapBack != null)
            {
                reason = Loc.T("对调收益更高", "Higher net DPS via 2-way swap");
            }
            else if (a.Profile.IsReductionMod)
            {
                reason = Loc.T("减伤词条移至低占比槽", "Moves damage penalty off main DPS slot");
            }
            else if (hasCd && a.Profile.RequiresCdr && !fromCanCdr && toCanCdr)
            {
                reason = Loc.T("原槽不吃冷却急速", "Source ignores CDR");
            }
            else if (a.Profile.SynergyElement >= 0 && toElem == a.Profile.SynergyElement)
            {
                reason = Loc.T("元素联动收益更高", "Stronger elemental synergy");
            }
            else
            {
                reason = Loc.T("高占比输出槽收益更高", "Higher DPS share slot");
            }

            return new SocketSwapRecommendation
            {
                GemTypeKey = a.TypeKey,
                GemDisplayName = IdentityResolver.LocalizeGem(a.Gem),
                FromSlot = a.Slot,
                ToSlot = toSlot,
                FromSkillName = a.Skill != null ? IdentityResolver.LocalizeSkill(a.Skill, a.Skill.currentConfigIndex) : SkillSlotIds.Label(a.Slot),
                ToSkillName = IdentityResolver.LocalizeSkill(toSkill, toSkill.currentConfigIndex),
                BuildDpsGainPercent = netPct,
                Reason = reason,
                IsTwoWaySwap = swapBack != null,
                SwapBackGemTypeKey = swapBack != null ? swapBack.TypeKey : null,
                SwapBackGemDisplayName = swapBack != null ? IdentityResolver.LocalizeGem(swapBack.Gem) : null,
            };
        }

        private static void FillGroundScores(
            Hero hero,
            PlayerEpochSnapshot epoch,
            GemUpgradeProfile prof,
            bool useCalibrated,
            List<KeyValuePair<int, float>> scores,
            List<string> skillNames)
        {
            float buildDps = useCalibrated ? epoch.CalibrationTotalBuildDps : 0f;
            float epochSec = useCalibrated ? Math.Max(1f, epoch.ActiveCombatSeconds) : 1f;
            float uptime = prof.IsConditionalMod ? ConditionalFallbackUptime : 1f;

            for (int s = 0; s < Slots.Length; s++)
            {
                if (SafeGetMaxGemCount(hero.Skill, Slots[s]) <= 0) continue;
                SkillTrigger st = hero.Skill.GetSkill(Slots[s]);
                if (st == null) continue;
                int slot = (int)Slots[s];

                float pct;
                if (useCalibrated)
                {
                    SlotEpochStats ss;
                    if (!epoch.Slots.TryGetValue(slot, out ss) || ss == null || ss.TotalPostArmorDamage <= 0.001f) continue;
                    float gainDps = EstimateAddGainDps(prof, st, ss, epoch, uptime, epochSec);
                    pct = gainDps / buildDps * 100f;
                }
                else
                {
                    int elem = ColdStartSolver.InferElementFromTags((int)st.tags);
                    bool canCdr = PredictionEngine.GetSkillCanReceiveCdr(st);
                    float mult = EffectiveSlotMultiplier(prof, elem, canCdr, uptime, (int)st.tags);
                    pct = (mult - 1f) * 100f;
                }
                scores.Add(new KeyValuePair<int, float>(slot, pct));
                skillNames.Add(IdentityResolver.LocalizeSkill(st, st.currentConfigIndex));
            }
        }

        private static float EstimateRemoveLossDps(
            GemUpgradeProfile prof,
            SkillTrigger skill,
            SlotEpochStats slotStats,
            PlayerEpochSnapshot epoch,
            float uptime,
            float epochSec)
        {
            if (slotStats == null || slotStats.TotalPostArmorDamage <= 0.001f) return 0f;
            int slot = slotStats.Slot;
            int tags = skill != null ? (int)skill.tags : 0;
            int elem = ColdStartSolver.InferElementFromTags(tags);
            bool canCdr = epoch.GetSlotCanReceiveCdr(slot, slot != SkillSlotIds.R);

            float mult = EffectiveSlotMultiplier(prof, elem, canCdr, uptime, tags);
            if (mult <= 0.05f) mult = 0.05f;
            float cdOnly = (prof.OldCdFactor.HasValue && (!prof.RequiresCdr || canCdr))
                ? (1f / Math.Max(0.05f, prof.OldCdFactor.Value))
                : 1f;

            float baseDps = slotStats.CalibrationDirectDps(epochSec) + slotStats.CalibrationRatioChainDps(epochSec);
            float indepDps = slotStats.CalibrationIndependentDps(epochSec);
            return baseDps * (1f - 1f / mult) + indepDps * (1f - 1f / cdOnly);
        }

        private static float EstimateAddGainDps(
            GemUpgradeProfile prof,
            SkillTrigger skill,
            SlotEpochStats slotStats,
            PlayerEpochSnapshot epoch,
            float uptime,
            float epochSec)
        {
            if (slotStats == null || slotStats.TotalPostArmorDamage <= 0.001f) return 0f;
            int slot = slotStats.Slot;
            int tags = skill != null ? (int)skill.tags : 0;
            int elem = ColdStartSolver.InferElementFromTags(tags);
            bool canCdr = epoch.GetSlotCanReceiveCdr(slot, slot != SkillSlotIds.R);

            float mult = EffectiveSlotMultiplier(prof, elem, canCdr, uptime, tags);
            float cdOnly = (prof.OldCdFactor.HasValue && (!prof.RequiresCdr || canCdr))
                ? (1f / Math.Max(0.05f, prof.OldCdFactor.Value))
                : 1f;

            float baseDps = slotStats.CalibrationDirectDps(epochSec) + slotStats.CalibrationRatioChainDps(epochSec);
            float indepDps = slotStats.CalibrationIndependentDps(epochSec);
            return baseDps * (mult - 1f) + indepDps * (cdOnly - 1f);
        }

        private static float EffectiveSlotMultiplier(GemUpgradeProfile prof, int elem, bool canCdr, float uptime, int skillTags)
        {
            float m = 1f;
            if (prof.CurModValue.HasValue)
            {
                float v = prof.CurModValue.Value;
                if (elem == GemRegistry.ElementLight && prof.LightAmpOverride.HasValue) v = prof.LightAmpOverride.Value;
                float eff = prof.IsConditionalMod ? (v * uptime) : v;
                // Element-conditional modifiers get boosted when skill matches synergy element
                if (prof.GemKey == "Gem_R_Bleak" && (elem == GemRegistry.ElementCold || (skillTags & (int)DescriptionTags.HardCC) != 0))
                {
                    eff = v * 0.85f;
                }
                else if (prof.GemKey == "Gem_U_EternalFlame" && elem != GemRegistry.ElementFire)
                {
                    eff = v * 0.25f;
                }
                m *= prof.IsReductionMod
                    ? Math.Max(0.05f, 1f - Math.Max(0f, Math.Min(0.95f, eff)))
                    : Math.Max(0.05f, 1f + eff);
            }

            // Amount-chain proc gems (Pain, Accuracy, Ricochet) scale slot output proportionally!
            if (prof.IsAmountChain && prof.CurProcValue.HasValue && prof.CurProcValue.Value > 0.005f)
            {
                float chainWeight = prof.IsOtherTarget ? 0.65f : 0.75f;
                m *= 1f + prof.CurProcValue.Value * chainWeight;
            }

            if (prof.OldCdFactor.HasValue && prof.OldCdFactor.Value > 0.05f && (!prof.RequiresCdr || canCdr))
            {
                m *= 1f / prof.OldCdFactor.Value;
            }

            // Elemental/tag synergy tie-breaker for utility/proc gems (Apathy Cold, Frost Cold, Rigidity Cold, GlacialCore Cold, Charcoal Fire, Umbra/NightSky Dark)
            if (prof.SynergyElement >= 0)
            {
                if (elem == prof.SynergyElement)
                {
                    if (prof.GemKey == "Gem_E_Apathy" || prof.GemKey == "Gem_R_Frost" || prof.GemKey == "Gem_R_Rigidity" || prof.GemKey == "Gem_U_GlacialCore")
                    {
                        m *= 1.10f;
                    }
                    else if (!prof.CurModValue.HasValue && !prof.OldCdFactor.HasValue)
                    {
                        m *= 1.06f;
                    }
                }
                else if (prof.GemKey == "Gem_R_Frost")
                {
                    // Frost ONLY procs on Cold damage!
                    return 1f;
                }
            }

            // Independent proc / heal / shield gems scale slightly better on faster / higher-hit slots (represented via small tie-breaker)
            if (!prof.CurModValue.HasValue && !prof.OldCdFactor.HasValue && !prof.IsAmountChain
                && (prof.CurProcValue.HasValue || prof.CurHealValue.HasValue || prof.CurShieldValue.HasValue))
            {
                if (prof.CurProcValue.HasValue && prof.CurProcValue.Value > 0f) m *= 1.05f;
                else if (prof.CurHealValue.HasValue || prof.CurShieldValue.HasValue) m *= 1.03f;
            }

            return m;
        }

        private static bool HasSocketRelevantEffect(GemUpgradeProfile prof)
        {
            if (prof == null || prof.IsGlobal || prof.IsBurstChargeOnly) return false;
            if (prof.CurModValue.HasValue && Math.Abs(prof.CurModValue.Value) > 0.005f) return true;
            if (prof.OldCdFactor.HasValue && Math.Abs(prof.OldCdFactor.Value - 1f) > 0.01f) return true;
            if (prof.IsAmountChain && prof.CurProcValue.HasValue && prof.CurProcValue.Value > 0.005f) return true;
            if (prof.SynergyElement >= 0 && (prof.CurProcValue.HasValue || prof.CurHealValue.HasValue || prof.CurShieldValue.HasValue)) return true;
            return false;
        }

        private static float ComputeObservedUptime(
            PlayerEpochSnapshot epoch,
            string gemKey,
            int slotId,
            SlotEpochStats slotStats,
            GemUpgradeProfile prof,
            float epochSec)
        {
            if (!prof.IsConditionalMod) return 1f;
            if (epoch == null || slotStats == null) return ConditionalFallbackUptime;
            float baseDps = slotStats.CalibrationDirectDps(epochSec) + slotStats.CalibrationRatioChainDps(epochSec);
            if (baseDps <= 0.001f) return ConditionalFallbackUptime;

            GemEpochStats gs;
            if (epoch.Gems.TryGetValue(gemKey + "@slot:" + slotId, out gs) && gs != null && gs.AffectedHits > 0)
            {
                float slotSec = slotStats.EffectiveSlotSeconds(epochSec);
                float cov = (gs.CalibrationAffectedHitDamage / slotSec) / baseDps;
                if (cov > 0.05f) return Math.Min(1f, cov);
            }
            return ConditionalFallbackUptime;
        }

        private static int SafeGetMaxGemCount(HeroSkill heroSkill, HeroSkillLocation loc)
        {
            if (heroSkill == null) return 0;
            try { return heroSkill.GetMaxGemCount(loc); }
            catch { return 0; }
        }

        private static int TryGetDismantleDust(Gem gem, DewPlayer player, int overrideQuality)
        {
            if (gem == null) return 0;
            int? prev = ScalingValue.levelOverride;
            try
            {
                if (overrideQuality > 0) ScalingValue.levelOverride = overrideQuality;
                return gem.GetDismantleAmount(player);
            }
            catch
            {
                return 0;
            }
            finally
            {
                ScalingValue.levelOverride = prev;
            }
        }
    }
}
