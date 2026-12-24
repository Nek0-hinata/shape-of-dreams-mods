using System;
using System.Collections.Generic;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// S5: Engine-verified physical cast cycle constraints extracted from SkillTrigger.configs[currentConfigIndex].
    /// Cooldown begins after channel.duration (unscaled by haste) and is bounded by minimumDelay and postDelay.
    /// </summary>
    public struct AbilityTimingConstraints
    {
        public bool HasData;
        public float ChannelDuration;
        public float MinimumDelay;
        public float PostDelay;
        public bool LockCooldownUntilKilled;
        public bool IsUltimate;

        public static AbilityTimingConstraints FromSkill(SkillTrigger skill)
        {
            AbilityTimingConstraints t = new AbilityTimingConstraints();
            if (skill == null || skill.configs == null || skill.configs.Length == 0) return t;
            try
            {
                t.IsUltimate = skill.type == SkillType.Ultimate;
                int idx = skill.currentConfigIndex;
                if (idx < 0 || idx >= skill.configs.Length) idx = 0;
                TriggerConfig cfg = skill.configs[idx];
                if (cfg == null) return t;
                t.HasData = true;
                t.ChannelDuration = cfg.channel != null ? Math.Max(0f, cfg.channel.duration) : 0f;
                t.MinimumDelay = Math.Max(0f, cfg.minimumDelay);
                t.PostDelay = Math.Max(0f, cfg.postDelay);
                t.LockCooldownUntilKilled = cfg.lockCooldownUntilKilled;
            }
            catch
            {
            }
            return t;
        }
    }

    /// <summary>
    /// A1: Pure-data descriptor of an equipped sibling gem whose effect shifts when hero stats change
    /// (e.g., Gem_E_Might via maxHealth, Gem_E_Umbra via critChance, Gem_R_Slippery via moveSpeed, Gem_R_Shock via critChance).
    /// </summary>
    public struct CoupledGemState
    {
        public string GemTypeName;
        public int BoundSlot;
        public bool IsReduction;
        public bool IsRepeatModifier;
        public bool IsGlobal;
        public float CurAmpValue;
        public float NextAmpValue;
        public float ProcCountRatio;
        public float ExtraProcScaleRatio;
    }

    /// <summary>
    /// Layer B (Primary Engine): DPS-normalized, telemetry-calibrated counterfactual impact solver.
    /// - S1/S2: Uses pre-registered per-slot SlotActiveSeconds & unified GemEpochKey ("@global" / "@slot:N").
    /// - S3: Uses live GemEpochStats bilinear ScalingVectors & Supersymmetry-safe bonus HP across all proc gems.
    /// - S4: Uses unbiased modifier estimation ΔD = (k-1)(D_aff - B_aff) and exact post-armor flat counterfactuals (Talc).
    /// - S5: Enforces engine physical cast-cycle floor T_min(CD) = channel + max(CD, minDelay, postDelay) and 4-bucket proc separation.
    /// - A1: Incorporates fire/dark/light elemental amplification and cross-gem stat coupling (Might/Umbra/Slippery/Shock/Frost).
    /// </summary>
    public static class EmpiricalImpactSolver
    {
        /// <summary>
        /// S5: Computes physically bounded cast cadence ratio T_eff(curCd) / T_eff(nextCd).
        /// </summary>
        public static float ComputeEffectiveCadenceRatio(
            float curCd,
            float nextCd,
            AbilityTimingConstraints timing,
            int observedCasts,
            float slotSeconds)
        {
            if (curCd <= 0.005f || nextCd <= 0.005f) return 1f;
            // IL verified (SkillTrigger::ChargeUltimate): Ultimate cooldownTime is 70-150 charge points (NOT seconds);
            // never mix charge points with ChannelDuration or ObservedCasts seconds.
            if (timing.IsUltimate || (!timing.HasData && observedCasts < 3))
            {
                return Math.Max(0.05f, curCd / nextCd);
            }

            float floorDelay = Math.Max(timing.MinimumDelay, timing.PostDelay);
            float tMin0 = timing.ChannelDuration + Math.Max(curCd, floorDelay);
            float tMin1 = timing.ChannelDuration + Math.Max(nextCd, floorDelay);
            if (tMin0 <= 0.005f || tMin1 <= 0.005f) return Math.Max(0.05f, curCd / nextCd);

            float slack = 0f;
            if (observedCasts >= 3 && slotSeconds >= 5f)
            {
                float tObs = slotSeconds / observedCasts;
                float rawSlack = Math.Max(0f, tObs - tMin0);
                // Cap human/downtime slack to 2x T_min unless lockCooldownUntilKilled structurally locks cooldown.
                slack = timing.LockCooldownUntilKilled ? rawSlack : Math.Min(rawSlack, 2f * Math.Max(0.25f, tMin0));
            }

            float tEff0 = tMin0 + slack;
            float tEff1 = tMin1 + slack;
            return tEff1 > 0.005f ? Math.Max(0.05f, tEff0 / tEff1) : 1f;
        }

        public static float ComputeEffectiveCadenceFromFactor(
            float curCd,
            float oldCdFactor,
            float newCdFactor,
            AbilityTimingConstraints timing,
            int observedCasts,
            float slotSeconds)
        {
            if (oldCdFactor <= 0.0001f || newCdFactor <= 0.0001f) return 1f;
            if (Math.Abs(newCdFactor - oldCdFactor) <= 0.0001f) return 1f;
            if (!timing.IsUltimate && curCd > 0.01f && (timing.HasData || observedCasts >= 3))
            {
                float nextCd = curCd * (newCdFactor / oldCdFactor);
                return ComputeEffectiveCadenceRatio(curCd, nextCd, timing, observedCasts, slotSeconds);
            }
            return Math.Max(0.05f, oldCdFactor / newCdFactor);
        }

        internal static float SafeGetHasteCdMultiplier(float abilityHaste)
        {
            try
            {
                return AbilityTrigger.GetCooldownTimeMultiplierByAbilityHaste(abilityHaste);
            }
            catch
            {
                return 1f / Math.Max(0.05f, 1f + abilityHaste * 0.01f);
            }
        }

        /// <summary>
        /// Collects equipped sibling gems whose scaling shifts under a projected hero stat delta (A1).
        /// </summary>
        public static List<CoupledGemState> CollectCoupledGems(
            Hero hero,
            Gem excludeGem,
            ProjectedStats projected,
            PlayerEpochSnapshot epoch)
        {
            List<CoupledGemState> list = new List<CoupledGemState>();
            if (hero == null || hero.Skill == null || hero.Skill.gems == null || !projected.HasAnyStatChange) return list;

            float curBonusHp = ResolveProjectedBonusHp(projected, true);
            float nextBonusHp = ResolveProjectedBonusHp(projected, false);

            foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
            {
                Gem g = pair.Value;
                if (g == null || ReferenceEquals(g, excludeGem)) continue;
                string key = g.GetType().Name;
                int slot = (int)pair.Key.skill;

                if (key == "Gem_E_Might" || key == "Gem_E_Umbra" || key == "Gem_R_Slippery")
                {
                    GemUpgradeProfile p = GemCatalogAnalyzer.Analyze(
                        g, g.quality, g.quality, projected.Current, projected.Next, curBonusHp, nextBonusHp, epoch, hero);
                    if (p.CurModValue.HasValue && p.NextModValue.HasValue && Math.Abs(p.NextModValue.Value - p.CurModValue.Value) > 0.0001f)
                    {
                        list.Add(new CoupledGemState
                        {
                            GemTypeName = key,
                            BoundSlot = slot,
                            IsReduction = p.IsReductionMod,
                            IsRepeatModifier = p.IsRepeatModifier,
                            IsGlobal = false,
                            CurAmpValue = p.CurModValue.Value,
                            NextAmpValue = p.NextModValue.Value,
                            ProcCountRatio = 1f,
                            ExtraProcScaleRatio = 1f,
                        });
                    }
                }
                else if (key == "Gem_R_Shock" && Math.Abs(projected.Next.critChance - projected.Current.critChance) > 0.0001f)
                {
                    int h0 = GemCatalogAnalyzer.EstimateShockHitCount(g, projected.Current.critChance);
                    int h1 = GemCatalogAnalyzer.EstimateShockHitCount(g, projected.Next.critChance);
                    if (h0 > 0 && h1 > 0 && h0 != h1)
                    {
                        list.Add(new CoupledGemState
                        {
                            GemTypeName = key,
                            BoundSlot = SkillSlotIds.Unknown,
                            IsGlobal = true,
                            ProcCountRatio = (float)h1 / h0,
                            ExtraProcScaleRatio = 1f,
                        });
                    }
                }
                else if (key == "Gem_R_Frost" && projected.Current.maxHealth > 1f && Math.Abs(projected.Next.maxHealth - projected.Current.maxHealth) > 0.5f)
                {
                    list.Add(new CoupledGemState
                    {
                        GemTypeName = key,
                        BoundSlot = slot,
                        IsGlobal = false,
                        ProcCountRatio = 1f,
                        ExtraProcScaleRatio = projected.Next.maxHealth / projected.Current.maxHealth,
                    });
                }
            }
            return list;
        }

        public static ImpactReport SolveSkillUpgradeWithStats(
            PlayerEpochSnapshot epoch,
            int slot,
            int curLevel,
            int nextLevel,
            FinalStats curStats,
            float curCooldown,
            float nextCooldown,
            bool canReceiveCdr,
            float fallbackBaseRatio,
            string title)
        {
            float bonusHp = Math.Max(0f, curStats.maxHealth - curStats.maxHealthWithoutBonus);
            return SolveSkillUpgradeWithStats(
                epoch, slot, curLevel, nextLevel, curStats, bonusHp,
                curCooldown, nextCooldown, canReceiveCdr, default(AbilityTimingConstraints), fallbackBaseRatio, title);
        }

        public static ImpactReport SolveSkillUpgradeWithStats(
            PlayerEpochSnapshot epoch,
            int slot,
            int curLevel,
            int nextLevel,
            FinalStats curStats,
            float effectiveBonusHp,
            float curCooldown,
            float nextCooldown,
            bool canReceiveCdr,
            AbilityTimingConstraints timing,
            float fallbackBaseRatio,
            string title)
        {
            if (epoch == null || epoch.CalibrationTotalBuildDps <= 0.001f) return null;
            SlotEpochStats slotStats;
            if (!epoch.Slots.TryGetValue(slot, out slotStats) || slotStats == null || slotStats.TotalPostArmorDamage <= 0.001f) return null;

            float dmgRatio = 1f;
            bool hasDmgRatio = false;
            if (slotStats.ScalingSamples > 0)
            {
                float a, b;
                if (slotStats.TryEvaluateMeanBase(curLevel, curStats, effectiveBonusHp, out a)
                    && slotStats.TryEvaluateMeanBase(nextLevel, curStats, effectiveBonusHp, out b)
                    && a > 0.0001f)
                {
                    dmgRatio = b / a;
                    hasDmgRatio = true;
                }
            }
            if (!hasDmgRatio && fallbackBaseRatio > 0.0001f)
            {
                dmgRatio = fallbackBaseRatio;
                hasDmgRatio = true;
            }

            return BuildSkillReport(epoch, slotStats, curCooldown, nextCooldown, canReceiveCdr, timing, dmgRatio, hasDmgRatio, title);
        }

        public static ImpactReport SolveGemUpgradeCore(
            PlayerEpochSnapshot epoch,
            string gemTypeName,
            int boundSlot,
            ProjectedStats projectedStats,
            bool hasStatChange,
            float curHasteCdMult,
            float nextHasteCdMult,
            GemUpgradeProfile prof,
            bool boundSlotCanCdr,
            string title)
        {
            return SolveGemUpgradeCore(
                epoch, gemTypeName, boundSlot, projectedStats, hasStatChange,
                curHasteCdMult, nextHasteCdMult, prof, boundSlotCanCdr,
                0f, default(AbilityTimingConstraints), null, null, null, title);
        }

        public static ImpactReport SolveGemUpgradeCore(
            PlayerEpochSnapshot epoch,
            string gemTypeName,
            int boundSlot,
            ProjectedStats projectedStats,
            bool hasStatChange,
            float curHasteCdMult,
            float nextHasteCdMult,
            GemUpgradeProfile prof,
            bool boundSlotCanCdr,
            float boundCurCd,
            AbilityTimingConstraints boundTiming,
            Dictionary<int, float> slotCurCds,
            Dictionary<int, AbilityTimingConstraints> slotTimings,
            IList<CoupledGemState> coupledGems,
            string title)
        {
            if (epoch == null || prof == null) return null;

            float buildDps = epoch.CalibrationTotalBuildDps;
            if (buildDps <= 0.001f) return null;

            float epochSec = Math.Max(1f, epoch.ActiveCombatSeconds);
            SlotEpochStats boundStats = null;
            if (boundSlot != SkillSlotIds.Unknown) epoch.Slots.TryGetValue(boundSlot, out boundStats);

            // S2: Unified GemEpochKey lookups ("@slot:N", "@global", and "@slot:100" BasicAttack for hybrid procs like Embertail/Fangs).
            GemEpochStats slotGemStats = null;
            if (boundSlot != SkillSlotIds.Unknown)
            {
                epoch.Gems.TryGetValue(LoadoutEpochTracker.GemEpochKey(gemTypeName, boundSlot), out slotGemStats);
            }
            GemEpochStats globalGemStats = null;
            epoch.Gems.TryGetValue(LoadoutEpochTracker.GemEpochKey(gemTypeName, SkillSlotIds.Unknown), out globalGemStats);
            GemEpochStats basicAtkGemStats = null;
            if (boundSlot != SkillSlotIds.BasicAttack)
            {
                epoch.Gems.TryGetValue(LoadoutEpochTracker.GemEpochKey(gemTypeName, SkillSlotIds.BasicAttack), out basicAtkGemStats);
            }

            GemEpochStats primaryGemStats = slotGemStats != null ? slotGemStats : (globalGemStats != null ? globalGemStats : basicAtkGemStats);
            if (primaryGemStats == null) primaryGemStats = epoch.FindGem(gemTypeName, boundSlot);

            ImpactReport report = new ImpactReport();
            report.HeaderTitle = title;
            report.Mode = PredictionMode.TelemetryCalibrated;
            report.IsUpgrade = true;

            // Burst-charge-only essence (e.g. Gem_E_Virtuousness): NEVER fabricate sustained CDR!
            if (prof.IsBurstChargeOnly)
            {
                if (prof.AddedChargesNext > prof.AddedChargesCur)
                {
                    report.IsUtilityChargeOnly = true;
                    report.SampleCount = boundStats != null ? boundStats.TotalHits : 0;
                    report.PrimaryMetrics.Add(MetricChange.Create(
                        Loc.T("额外充能上限", "Bonus max charges"),
                        MetricKind.Number,
                        prof.AddedChargesCur,
                        prof.AddedChargesNext));
                    report.Notes.Add(Loc.T(
                        "增加充能上限以提升爆发窗口，不提高持续冷却回复速率。",
                        "Increases max charges for burst windows; does not increase sustained cooldown recovery rate."));
                    return report;
                }
                return null;
            }

            float curBonusHp = ResolveProjectedBonusHp(projectedStats, true);
            float nextBonusHp = ResolveProjectedBonusHp(projectedStats, false);

            float totalGainDps = 0f;
            float boundSlotGainDps = 0f;
            int samples = 0;
            bool anyDamageSignal = false;
            bool anySupportSignal = false;

            float rGemCd = 1f;
            if (boundStats != null && (!prof.RequiresCdr || boundSlotCanCdr)
                && (!prof.UltimateOnlyCdr || boundTiming.IsUltimate)
                && prof.OldCdFactor.HasValue && prof.NewCdFactor.HasValue
                && prof.OldCdFactor.Value > 0.0001f && prof.NewCdFactor.Value > 0.0001f
                && Math.Abs(prof.NewCdFactor.Value - prof.OldCdFactor.Value) > 0.0001f)
            {
                rGemCd = ComputeEffectiveCadenceFromFactor(
                    boundCurCd,
                    prof.OldCdFactor.Value,
                    prof.NewCdFactor.Value,
                    boundTiming,
                    boundStats.ObservedCasts,
                    boundStats.EffectiveSlotSeconds(epochSec));
                if (Math.Abs(rGemCd - 1f) > 0.0001f)
                {
                    samples = Math.Max(samples, boundStats.TotalHits);
                    anyDamageSignal = true;
                    report.DetailMetrics.Add(MetricChange.Create(Loc.T("冷却频率增益", "Cooldown cadence gain"), MetricKind.Percent, 1f, rGemCd));
                }
            }

            GemEpochStats modGemStats = (slotGemStats != null && slotGemStats.AffectedHits > 0)
                ? slotGemStats
                : ((globalGemStats != null && globalGemStats.AffectedHits > 0) ? globalGemStats : primaryGemStats);

            bool hasModShift = modGemStats != null && modGemStats.AffectedHits > 0
                && prof.CurModValue.HasValue && prof.NextModValue.HasValue
                && Math.Abs(prof.NextModValue.Value - prof.CurModValue.Value) > 0.0001f;

            float rModFallback = 1f;
            if (hasModShift)
            {
                float curFactor = prof.IsReductionMod ? Math.Max(0.0001f, 1f - prof.CurModValue.Value) : (1f + prof.CurModValue.Value);
                float nextFactor = prof.IsReductionMod ? Math.Max(0.0001f, 1f - prof.NextModValue.Value) : (1f + prof.NextModValue.Value);
                if (curFactor > 0.0001f)
                {
                    rModFallback = nextFactor / curFactor;
                    samples = Math.Max(samples, modGemStats.AffectedHits);
                    anyDamageSignal = true;

                    float meanCur = modGemStats.GeometricMeanMultiplier;
                    float meanNext = meanCur;
                    if (modGemStats.PostArmorAffectedUnampedBase > 0.001f && Math.Abs(prof.CurModValue.Value) > 0.0001f)
                    {
                        float k = prof.NextModValue.Value / prof.CurModValue.Value;
                        meanNext = 1f + (meanCur - 1f) * k;
                    }
                    else
                    {
                        meanNext = meanCur * rModFallback;
                    }
                    report.DetailMetrics.Add(MetricChange.Create(Loc.T("命中乘区变化", "Hit multiplier shift"), MetricKind.Number, meanCur, meanNext));
                }
            }

            float flatDelta = 0f;
            if (prof.CurFlatBonus.HasValue && prof.NextFlatBonus.HasValue && Math.Abs(prof.NextFlatBonus.Value - prof.CurFlatBonus.Value) > 0.01f)
            {
                flatDelta = prof.NextFlatBonus.Value - prof.CurFlatBonus.Value;
            }

            float boundSlotCdMult = 1f;
            float basicAtkSpdRatio = 1f;
            if (hasStatChange && projectedStats.Current.attackSpeedMultiplier > 0.0001f && projectedStats.Next.attackSpeedMultiplier > 0.0001f)
            {
                basicAtkSpdRatio = projectedStats.Next.attackSpeedMultiplier / projectedStats.Current.attackSpeedMultiplier;
            }

            float statOnlyTotalShiftDps = 0f;
            bool globalModApplied = false;

            foreach (KeyValuePair<int, SlotEpochStats> kv in epoch.Slots)
            {
                SlotEpochStats s = kv.Value;
                if (s == null || s.TotalPostArmorDamage <= 0.001f) continue;

                float slotSec = s.EffectiveSlotSeconds(epochSec);
                float rStat = 1f;
                if (hasStatChange && s.ScalingSamples > 0)
                {
                    float a, b;
                    if (s.TryEvaluateMeanBase(s.SkillLevel, projectedStats.Current, curBonusHp, out a)
                        && s.TryEvaluateMeanBase(s.SkillLevel, projectedStats.Next, nextBonusHp, out b)
                        && a > 0.0001f)
                    {
                        rStat = b / a;
                    }
                }

                // IL verified: Ultimates (R) DO receive CDR; Movement/Dodge skills do NOT.
                bool slotCanCdr = epoch.GetSlotCanReceiveCdr(kv.Key, kv.Key != SkillSlotIds.Movement);
                float rSlotCd = 1f;
                if (kv.Key == SkillSlotIds.BasicAttack)
                {
                    if (hasStatChange)
                    {
                        float c0 = ColdStartSolver.BasicAttackCritMultiplier(projectedStats.Current.critChance, projectedStats.Current.critAmp);
                        float c1 = ColdStartSolver.BasicAttackCritMultiplier(projectedStats.Next.critChance, projectedStats.Next.critAmp);
                        if (c0 > 0.0001f) rStat *= c1 / c0;
                        rSlotCd = basicAtkSpdRatio;
                    }
                }
                else
                {
                    if (hasStatChange && Math.Abs(s.SumCritPctW) <= 1e-6)
                    {
                        rStat *= ComputeSkillCritAsMultiplierRatio(
                            s.SkillKey, s.SkillLevel, projectedStats.Current, projectedStats.Next, curBonusHp, nextBonusHp);
                    }
                    if (slotCanCdr && hasStatChange && curHasteCdMult > 0.0001f && nextHasteCdMult > 0.0001f && Math.Abs(nextHasteCdMult - curHasteCdMult) > 0.0001f)
                    {
                        float sCd = 0f;
                        if (slotCurCds != null) slotCurCds.TryGetValue(kv.Key, out sCd);
                        else if (kv.Key == boundSlot) sCd = boundCurCd;
                        AbilityTimingConstraints sTiming = default(AbilityTimingConstraints);
                        if (slotTimings != null) slotTimings.TryGetValue(kv.Key, out sTiming);
                        else if (kv.Key == boundSlot) sTiming = boundTiming;
                        rSlotCd = ComputeEffectiveCadenceFromFactor(sCd, curHasteCdMult, nextHasteCdMult, sTiming, s.ObservedCasts, slotSec);
                    }
                }

                bool isBound = kv.Key == boundSlot;
                float slotGemCd = isBound ? rGemCd : 1f;
                float totalSlotCd = rSlotCd * slotGemCd;
                if (isBound) boundSlotCdMult = totalSlotCd;

                float directDps = s.CalibrationDirectDps(epochSec);
                float ratioChainDps = s.CalibrationRatioChainDps(epochSec);
                float baseDps = directDps + ratioChainDps;
                float indepDps = s.CalibrationIndependentDps(epochSec);
                // S5: ICD-capped procs and Burn DoT do NOT linearly scale with CDR.

                // S4: Unbiased modifier delta on slot-bound modifiers (exact ΔD = (k-1)(D_aff - B_aff), zero Jensen bias).
                float slotModDeltaDps = 0f;
                if (hasModShift && modGemStats != null)
                {
                    if (isBound && modGemStats.Slot != SkillSlotIds.Unknown && !prof.IsGlobalModifier)
                    {
                        slotModDeltaDps = ComputeUnbiasedModifierGainDps(
                            modGemStats, s, epochSec,
                            prof.CurModValue.Value, prof.NextModValue.Value,
                            prof.IsReductionMod, prof.IsRepeatModifier, false,
                            baseDps, directDps, ratioChainDps, rModFallback);
                    }
                    else if ((modGemStats.Slot == SkillSlotIds.Unknown || prof.IsGlobalModifier) && !globalModApplied)
                    {
                        // Global processor modifier (Apathy / etc.): apply exact unbiased build-wide delta once.
                        float globalDelta = ComputeUnbiasedModifierGainDps(
                            modGemStats, null, epochSec,
                            prof.CurModValue.Value, prof.NextModValue.Value,
                            prof.IsReductionMod, true, true,
                            buildDps, buildDps, 0f, rModFallback);
                        totalGainDps += globalDelta;
                        globalModApplied = true;
                        samples = Math.Max(samples, modGemStats.AffectedHits);
                        anyDamageSignal = true;
                    }
                }

                // S4: Exact post-armor flat bonus delta for Gem_C_Talc (respects 8s ICD — never scaled by totalSlotCd!).
                float slotFlatGainDps = 0f;
                if (isBound && Math.Abs(flatDelta) > 0.01f && s.DirectHits > 0 && s.CalibrationDirect > 0.01f)
                {
                    float flatCdScale = prof.EffectiveDamageIcdSeconds >= 0.5f ? 1f : totalSlotCd;
                    if (slotGemStats != null && slotGemStats.PostArmorFlatCounterfactualSum > 0.001f
                        && prof.CurFlatBonus.HasValue && prof.CurFlatBonus.Value > 0.001f)
                    {
                        float flatRatio = prof.NextFlatBonus.Value / prof.CurFlatBonus.Value;
                        float directFlat = (flatRatio - 1f) * (slotGemStats.PostArmorFlatCounterfactualSum / slotSec);
                        float chainFlat = directDps > 0.001f ? (ratioChainDps * (directFlat / directDps)) : 0f;
                        slotFlatGainDps = (directFlat + chainFlat) * flatCdScale;
                    }
                    else
                    {
                        float avgDirect = s.CalibrationDirect / s.DirectHits;
                        float empoweredFraction = 1f;
                        if (prof.EffectiveDamageIcdSeconds > 0.1f)
                        {
                            if (slotGemStats != null && slotGemStats.AffectedHits > 0)
                            {
                                empoweredFraction = Math.Min(1f, (float)slotGemStats.AffectedHits / Math.Max(1, s.DirectHits));
                            }
                            else
                            {
                                float maxProcs = Math.Max(1f, slotSec / prof.EffectiveDamageIcdSeconds);
                                empoweredFraction = Math.Min(1f, maxProcs / Math.Max(1f, s.DirectHits));
                            }
                        }
                        slotFlatGainDps = baseDps * (flatDelta / Math.Max(1f, avgDirect)) * empoweredFraction * flatCdScale;
                    }
                }

                // Compose multiplicative shifts cleanly: (baseDps + slotModDelta) * rStat * totalSlotCd - baseDps
                float combinedGainDps = baseDps * (rStat * totalSlotCd - 1f)
                    + slotModDeltaDps * rStat * totalSlotCd
                    + indepDps * (totalSlotCd - 1f)
                    + slotFlatGainDps;

                if (Math.Abs(combinedGainDps) > 0.0001f)
                {
                    totalGainDps += combinedGainDps;
                    if (isBound) boundSlotGainDps += combinedGainDps;
                    if (hasStatChange) statOnlyTotalShiftDps += baseDps * (rStat * rSlotCd - 1f) + indepDps * (rSlotCd - 1f);
                    samples += s.TotalHits;
                    anyDamageSignal = true;
                }
            }

            // S3: Direct / ratio-chain proc scaling for the upgraded gem itself (prefers live GemEpochStats ScalingVector!).
            float procGainDps = 0f;
            float procBaseDps = 0f;
            int procSamples = 0;
            bool handledPrimaryProcGem = false;

            float rProcFallback = 1f;
            bool hasProfileProcRatio = prof.CurProcValue.HasValue && prof.NextProcValue.HasValue
                && prof.CurProcValue.Value > 0.0001f
                && Math.Abs(prof.NextProcValue.Value - prof.CurProcValue.Value) > 0.0001f;
            if (hasProfileProcRatio) rProcFallback = prof.NextProcValue.Value / prof.CurProcValue.Value;

            if (hasProfileProcRatio || hasStatChange || Math.Abs(prof.ProcCountRatio - 1f) > 0.0001f)
            {
                if (slotGemStats != null && slotGemStats.CalibrationDirectProcTotal > 0.001f)
                {
                    float rProc = ComputeGemProcRatio(slotGemStats, prof, projectedStats, curBonusHp, nextBonusHp, rProcFallback, hasProfileProcRatio);
                    if (Math.Abs(rProc - 1f) > 0.0001f)
                    {
                        float pSec = boundStats != null ? boundStats.EffectiveSlotSeconds(epochSec) : epochSec;
                        float pDps = slotGemStats.CalibrationDirectProcTotal / pSec;
                        // ICD-capped procs & global/basic-attack procs do NOT scale linearly with boundSlotCdMult.
                        float cdScale = (prof.IsGlobalProc || prof.IsBasicAttackProc || prof.EffectiveDamageIcdSeconds >= 0.5f) ? 1f : boundSlotCdMult;
                        float gDps = pDps * (rProc - 1f) * cdScale;
                        procBaseDps += pDps;
                        procGainDps += gDps;
                        if (!prof.IsGlobalProc && !prof.IsBasicAttackProc) boundSlotGainDps += gDps;
                        procSamples += slotGemStats.ProcHits;
                        handledPrimaryProcGem = true;
                    }
                }

                if (globalGemStats != null && globalGemStats != slotGemStats && globalGemStats.CalibrationDirectProcTotal > 0.001f)
                {
                    float rProc = ComputeGemProcRatio(globalGemStats, prof, projectedStats, curBonusHp, nextBonusHp, rProcFallback, hasProfileProcRatio);
                    float cadence = (prof.IsBasicAttackProc && hasStatChange) ? basicAtkSpdRatio : 1f;
                    float totalMult = rProc * cadence;
                    if (Math.Abs(totalMult - 1f) > 0.0001f)
                    {
                        float pDps = globalGemStats.CalibrationDirectProcTotal / epochSec;
                        float gDps = pDps * (totalMult - 1f);
                        procBaseDps += pDps;
                        procGainDps += gDps;
                        procSamples += globalGemStats.ProcHits;
                        handledPrimaryProcGem = true;
                    }
                }

                // Hybrid BasicAttack procs (e.g. Gem_L_Embertail, Gem_E_Fangs) record procs at @slot:100
                // while their bound-slot modifiers live at @slot:N — evaluate @slot:100 explicitly!
                if (basicAtkGemStats != null && basicAtkGemStats != slotGemStats && basicAtkGemStats != globalGemStats
                    && basicAtkGemStats.CalibrationDirectProcTotal > 0.001f)
                {
                    float rProc = ComputeGemProcRatio(basicAtkGemStats, prof, projectedStats, curBonusHp, nextBonusHp, rProcFallback, hasProfileProcRatio);
                    if (Math.Abs(rProc - 1f) > 0.0001f)
                    {
                        SlotEpochStats baSlot;
                        float pSec = (epoch.Slots.TryGetValue(SkillSlotIds.BasicAttack, out baSlot) && baSlot != null)
                            ? baSlot.EffectiveSlotSeconds(epochSec)
                            : epochSec;
                        float pDps = basicAtkGemStats.CalibrationDirectProcTotal / pSec;
                        // BasicAttack slot loop already applied (basicAtkSpdRatio - 1) to indepDps; multiply (rProc - 1) by basicAtkSpdRatio cleanly.
                        float gDps = pDps * (rProc - 1f) * (hasStatChange ? basicAtkSpdRatio : 1f);
                        procBaseDps += pDps;
                        procGainDps += gDps;
                        procSamples += basicAtkGemStats.ProcHits;
                        handledPrimaryProcGem = true;
                    }
                }

                if (!handledPrimaryProcGem && primaryGemStats != null && primaryGemStats != slotGemStats && primaryGemStats != globalGemStats && primaryGemStats != basicAtkGemStats
                    && primaryGemStats.CalibrationDirectProcTotal > 0.001f)
                {
                    float rProc = ComputeGemProcRatio(primaryGemStats, prof, projectedStats, curBonusHp, nextBonusHp, rProcFallback, hasProfileProcRatio);
                    if (Math.Abs(rProc - 1f) > 0.0001f)
                    {
                        float pSec = (boundStats != null && primaryGemStats.Slot == boundSlot) ? boundStats.EffectiveSlotSeconds(epochSec) : epochSec;
                        float pDps = primaryGemStats.CalibrationDirectProcTotal / pSec;
                        float cdScale = (primaryGemStats.Slot == boundSlot && !prof.IsGlobalProc && !prof.IsBasicAttackProc && prof.EffectiveDamageIcdSeconds < 0.5f) ? boundSlotCdMult : 1f;
                        float gDps = pDps * (rProc - 1f) * cdScale;
                        procBaseDps += pDps;
                        procGainDps += gDps;
                        if (primaryGemStats.Slot == boundSlot && !prof.IsGlobalProc && !prof.IsBasicAttackProc) boundSlotGainDps += gDps;
                        procSamples += primaryGemStats.ProcHits;
                        handledPrimaryProcGem = true;
                    }
                }

                if (procBaseDps > 0.001f && Math.Abs(procGainDps) > 0.0001f)
                {
                    totalGainDps += procGainDps;
                    samples = Math.Max(samples, procSamples);
                    anyDamageSignal = true;
                    report.DetailMetrics.Add(MetricChange.Create(
                        Loc.T("精粹直伤触发变化", "Essence proc damage"),
                        MetricKind.Dps,
                        procBaseDps,
                        procBaseDps + procGainDps));
                }
            }

            // S3 + A1: Global stat penetration across ALL other proc gems' live ScalingVectors, elemental amps, and coupled sibling gems!
            if (hasStatChange)
            {
                float crossProcStatGain = ComputeCrossGemProcStatGainDps(
                    epoch, gemTypeName, projectedStats, curBonusHp, nextBonusHp, basicAtkSpdRatio, epochSec);
                float elemAmpGain = ComputeElementalAmpGainDps(epoch, projectedStats, epochSec);
                float coupledSiblingGain = ComputeCoupledSiblingGemGainDps(epoch, coupledGems, basicAtkSpdRatio, epochSec);

                float extraGlobalGain = crossProcStatGain + elemAmpGain + coupledSiblingGain;
                if (Math.Abs(extraGlobalGain) > 0.0001f)
                {
                    totalGainDps += extraGlobalGain;
                    statOnlyTotalShiftDps += extraGlobalGain;
                    anyDamageSignal = true;
                }
            }

            if (hasStatChange && Math.Abs(statOnlyTotalShiftDps) > 0.001f)
            {
                report.DetailMetrics.Add(MetricChange.Create(
                    Loc.T("属性变化折算输出", "Stat-driven output shift"),
                    MetricKind.Dps,
                    buildDps,
                    buildDps + statOnlyTotalShiftDps));
            }

            // Heal / shield scaling (aggregate slot + global + basic-attack gem telemetry)
            float obsHeal = SumGemHeal(slotGemStats, globalGemStats, basicAtkGemStats, primaryGemStats);
            float obsShield = SumGemShield(slotGemStats, globalGemStats, basicAtkGemStats, primaryGemStats);

            if (obsHeal > 0.001f && prof.CurHealValue.HasValue && prof.NextHealValue.HasValue
                && prof.CurHealValue.Value > 0.0001f && Math.Abs(prof.NextHealValue.Value - prof.CurHealValue.Value) > 0.0001f)
            {
                float rHeal = prof.NextHealValue.Value / prof.CurHealValue.Value;
                anySupportSignal = true;
                report.PrimaryMetrics.Add(MetricChange.Create(
                    Loc.T("实测有效治疗变化", "Effective healing shift"),
                    MetricKind.Heal,
                    obsHeal,
                    obsHeal * rHeal));
            }
            if (obsShield > 0.001f && prof.CurShieldValue.HasValue && prof.NextShieldValue.HasValue
                && prof.CurShieldValue.Value > 0.0001f && Math.Abs(prof.NextShieldValue.Value - prof.CurShieldValue.Value) > 0.0001f)
            {
                float rShield = prof.NextShieldValue.Value / prof.CurShieldValue.Value;
                anySupportSignal = true;
                report.PrimaryMetrics.Add(MetricChange.Create(
                    Loc.T("实测护盾授予变化", "Shield granted shift"),
                    MetricKind.Shield,
                    obsShield,
                    obsShield * rShield));
            }

            if (!anyDamageSignal && !anySupportSignal) return null;

            report.SampleCount = samples > 0 ? samples : (boundStats != null ? boundStats.TotalHits : 0);

            // Pure heal/shield upgrades emit WholeBuildDpsPercent = null (NEVER misleading 0% DPS!).
            if (anyDamageSignal)
            {
                report.WholeBuildDpsPercent = totalGainDps / buildDps * 100f;
                // Global-only essences (Spiral, Shock, Crimson, Snow, Reflex, Perfect) are socket-agnostic:
                // emit SlotOutputPercent = null rather than a misleading "Slot +0%".
                if (!prof.IsGlobal && boundStats != null && boundStats.CalibrationTotalDps(epochSec) > 0.001f)
                {
                    report.SlotOutputPercent = boundSlotGainDps / boundStats.CalibrationTotalDps(epochSec) * 100f;
                }
                if (epoch.ActiveCombatSeconds >= 1f)
                {
                    float curDps = epoch.TotalBuildDamage / epoch.ActiveCombatSeconds;
                    float nextDps = curDps * (1f + totalGainDps / buildDps);
                    report.CycleDpsChange = MetricChange.Create(Loc.T("整套实测 DPS", "Build DPS"), MetricKind.Dps, curDps, nextDps);
                }
            }

            report.Notes.Add(Loc.T(
                "已基于当前配装实战因果图推演（含全部星辰、暴击、护甲与真实触发率）。",
                "Calibrated from this loadout's live causal graph (Stars, crits, armor & real proc rates included)."));
            return report;
        }

        /// <summary>
        /// A2: Evaluates a pure global stat projection (Chaos Altar stat reward or unequipped Global Essence)
        /// across all slots, BasicAttack, live proc gem ScalingVectors, Burn/Dark/Light elemental amps, and coupled sibling gems.
        /// </summary>
        public static ImpactReport SolveGlobalStatDelta(
            PlayerEpochSnapshot epoch,
            ProjectedStats projected,
            Dictionary<int, float> slotCurCds,
            Dictionary<int, AbilityTimingConstraints> slotTimings,
            IList<CoupledGemState> coupledGems,
            string title)
        {
            if (epoch == null || !projected.HasAnyStatChange) return null;
            float buildDps = epoch.CalibrationTotalBuildDps;
            if (buildDps <= 0.001f) return null;

            float epochSec = Math.Max(1f, epoch.ActiveCombatSeconds);
            float curBonusHp = ResolveProjectedBonusHp(projected, true);
            float nextBonusHp = ResolveProjectedBonusHp(projected, false);
            float curHasteCd = 1f;
            float nextHasteCd = 1f;
            if (Math.Abs(projected.Next.abilityHaste - projected.Current.abilityHaste) > 0.0001f)
            {
                curHasteCd = SafeGetHasteCdMultiplier(projected.Current.abilityHaste);
                nextHasteCd = SafeGetHasteCdMultiplier(projected.Next.abilityHaste);
            }
            float basicAtkSpdRatio = (projected.Current.attackSpeedMultiplier > 0.0001f && projected.Next.attackSpeedMultiplier > 0.0001f)
                ? (projected.Next.attackSpeedMultiplier / projected.Current.attackSpeedMultiplier)
                : 1f;

            float totalGainDps = 0f;
            int totalSamples = 0;

            foreach (KeyValuePair<int, SlotEpochStats> kv in epoch.Slots)
            {
                SlotEpochStats s = kv.Value;
                if (s == null || s.TotalPostArmorDamage <= 0.001f) continue;

                float slotSec = s.EffectiveSlotSeconds(epochSec);
                float rStat = 1f;
                if (s.ScalingSamples > 0)
                {
                    float a, b;
                    if (s.TryEvaluateMeanBase(s.SkillLevel, projected.Current, curBonusHp, out a)
                        && s.TryEvaluateMeanBase(s.SkillLevel, projected.Next, nextBonusHp, out b)
                        && a > 0.0001f)
                    {
                        rStat = b / a;
                    }
                }

                float rSlotCd = 1f;
                if (kv.Key == SkillSlotIds.BasicAttack)
                {
                    float c0 = ColdStartSolver.BasicAttackCritMultiplier(projected.Current.critChance, projected.Current.critAmp);
                    float c1 = ColdStartSolver.BasicAttackCritMultiplier(projected.Next.critChance, projected.Next.critAmp);
                    if (c0 > 0.0001f) rStat *= c1 / c0;
                    rSlotCd = basicAtkSpdRatio;
                }
                else
                {
                    if (Math.Abs(s.SumCritPctW) <= 1e-6)
                    {
                        rStat *= ComputeSkillCritAsMultiplierRatio(
                            s.SkillKey, s.SkillLevel, projected.Current, projected.Next, curBonusHp, nextBonusHp);
                    }
                    bool canCdr = epoch.GetSlotCanReceiveCdr(kv.Key, kv.Key != SkillSlotIds.Movement);
                    if (canCdr && curHasteCd > 0.0001f && nextHasteCd > 0.0001f && Math.Abs(nextHasteCd - curHasteCd) > 0.0001f)
                    {
                        float sCd = 0f;
                        if (slotCurCds != null) slotCurCds.TryGetValue(kv.Key, out sCd);
                        AbilityTimingConstraints sTiming = default(AbilityTimingConstraints);
                        if (slotTimings != null) slotTimings.TryGetValue(kv.Key, out sTiming);
                        rSlotCd = ComputeEffectiveCadenceFromFactor(sCd, curHasteCd, nextHasteCd, sTiming, s.ObservedCasts, slotSec);
                    }
                }

                float baseDps = s.CalibrationDirectDps(epochSec) + s.CalibrationRatioChainDps(epochSec);
                float indepDps = s.CalibrationIndependentDps(epochSec);
                float g = baseDps * (rStat * rSlotCd - 1f) + indepDps * (rSlotCd - 1f);
                totalGainDps += g;
                totalSamples += s.TotalHits;
            }

            totalGainDps += ComputeCrossGemProcStatGainDps(epoch, null, projected, curBonusHp, nextBonusHp, basicAtkSpdRatio, epochSec);
            totalGainDps += ComputeElementalAmpGainDps(epoch, projected, epochSec);
            totalGainDps += ComputeCoupledSiblingGemGainDps(epoch, coupledGems, basicAtkSpdRatio, epochSec);

            ImpactReport report = new ImpactReport();
            report.HeaderTitle = title;
            report.Mode = PredictionMode.TelemetryCalibrated;
            report.SampleCount = totalSamples;
            report.IsUpgrade = true;
            report.WholeBuildDpsPercent = totalGainDps / buildDps * 100f;
            if (epoch.ActiveCombatSeconds >= 1f)
            {
                float curDps = epoch.TotalBuildDamage / epoch.ActiveCombatSeconds;
                float nextDps = curDps * (1f + totalGainDps / buildDps);
                report.CycleDpsChange = MetricChange.Create(Loc.T("整套实测 DPS", "Build DPS"), MetricKind.Dps, curDps, nextDps);
            }
            return report;
        }

        /// <summary>
        /// IL-verified Crit / Attack Speed scaling ratio for memories whose tick rate or empowered-cast
        /// multiplier depends directly on critChance or attackSpeedMultiplier outside ScalingValue damage.
        /// </summary>
        internal static float ComputeSkillCritAsMultiplierRatio(
            string skillKey,
            int skillLevel,
            FinalStats curStats,
            FinalStats nextStats,
            float curBonusHp,
            float nextBonusHp)
        {
            if (string.IsNullOrEmpty(skillKey)) return 1f;
            bool critChanged = Math.Abs(nextStats.critChance - curStats.critChance) > 0.0001f;
            bool asChanged = Math.Abs(nextStats.attackSpeedMultiplier - curStats.attackSpeedMultiplier) > 0.0001f;
            if (!critChanged && !asChanged) return 1f;

            // Extract short type name if prefixed (e.g. "skill:St_C_Whirlwind" or "St_C_Whirlwind").
            string key = skillKey;
            int colon = key.LastIndexOf(':');
            if (colon >= 0 && colon + 1 < key.Length) key = key.Substring(colon + 1);
            int lvl = Math.Max(1, skillLevel);

            if (asChanged && (key == "St_C_Whirlwind" || key == "St_U_Hysteria"))
            {
                // IL verified (Ai_C_Whirlwind::GetTickInterval, Se_U_Hysteria::ActiveLogicUpdate):
                // interval = baseInterval / Mathf.Max(1f, attackSpeedMultiplier).
                float a0 = Math.Max(1f, curStats.attackSpeedMultiplier);
                float a1 = Math.Max(1f, nextStats.attackSpeedMultiplier);
                return a1 / a0;
            }

            if (critChanged && key == "St_E_ShadowVolley")
            {
                // IL verified (Ai_E_ShadowVolley::OnCreateSequenced): _totalShootCount = RoundToInt(baseShootCount * (1 + critChance)).
                float m0 = 1f + Math.Max(0f, curStats.critChance);
                float m1 = 1f + Math.Max(0f, nextStats.critChance);
                return m1 / m0;
            }

            if (!critChanged) return 1f;

            if (key == "St_C_DarkBolt")
            {
                float p0 = ReadEmpowerProbability("Ai_C_DarkBolt", "empowerChance", lvl, curStats, curBonusHp);
                float p1 = ReadEmpowerProbability("Ai_C_DarkBolt", "empowerChance", lvl, nextStats, nextBonusHp);
                float amp = ReadPrefabFloat("Ai_C_DarkBolt", "ampEmpoweredDmg", 0.5f);
                return (1f + p1 * amp) / Math.Max(0.05f, 1f + p0 * amp);
            }

            if (key == "St_C_DarkSpear")
            {
                float p0 = ReadEmpowerProbability("Ai_C_DarkSpear", "empowerChance", lvl, curStats, curBonusHp);
                float p1 = ReadEmpowerProbability("Ai_C_DarkSpear", "empowerChance", lvl, nextStats, nextBonusHp);
                float amp = ReadPrefabFloat("Ai_C_DarkSpear", "dmgAmpByEmpowered", 0.5f);
                return (1f + p1 * amp) / Math.Max(0.05f, 1f + p0 * amp);
            }

            if (key == "St_R_BlackArbalest")
            {
                float p0 = ReadEmpowerProbability("Ai_R_BlackArbalest", "empowerChance", lvl, curStats, curBonusHp);
                float p1 = ReadEmpowerProbability("Ai_R_BlackArbalest", "empowerChance", lvl, nextStats, nextBonusHp);
                float amp = ReadPrefabFloat("Ai_R_BlackArbalest", "empoweredAmpDamage", 0.5f);
                return (1f + p1 * amp) / Math.Max(0.05f, 1f + p0 * amp);
            }

            if (key == "St_R_Scattershot")
            {
                float p0 = ReadEmpowerProbability("Ai_R_Scattershot_Spawner", "empowerChance", lvl, curStats, curBonusHp);
                float p1 = ReadEmpowerProbability("Ai_R_Scattershot_Spawner", "empowerChance", lvl, nextStats, nextBonusHp);
                float baseCnt;
                if (!NativeExpressionEvaluator.TryReadField(null, "Ai_R_Scattershot_Spawner", "shootCount", lvl, curStats, curBonusHp, out baseCnt) || baseCnt <= 0.1f)
                {
                    baseCnt = 4f;
                }
                float addCnt = ReadPrefabFloat("Ai_R_Scattershot_Spawner", "addedShootCount", 2f);
                float dAmp = ReadPrefabFloat("Ai_R_Scattershot_Projectile", "damageIncrByEmpoweredCrit", 0.3f);
                float e0 = (baseCnt + p0 * addCnt) * (1f + p0 * dAmp);
                float e1 = (baseCnt + p1 * addCnt) * (1f + p1 * dAmp);
                return e0 > 0.001f ? (e1 / e0) : 1f;
            }

            if (key == "St_R_ShadowWalk")
            {
                float p0 = ReadEmpowerProbability("Ai_R_ShadowWalk", "empowerChance", lvl, curStats, curBonusHp);
                float p1 = ReadEmpowerProbability("Ai_R_ShadowWalk", "empowerChance", lvl, nextStats, nextBonusHp);
                float baseCnt = ReadPrefabFloat("Ai_R_ShadowWalk", "spawnCount", 4f);
                float addCnt = ReadPrefabFloat("Ai_R_ShadowWalk", "addedSpawnCountByEmpowered", 2f);
                float e0 = baseCnt + p0 * addCnt;
                float e1 = baseCnt + p1 * addCnt;
                return e0 > 0.001f ? (e1 / e0) : 1f;
            }

            if (key == "St_R_ShadowOverdrive")
            {
                float p0 = Math.Max(0f, Math.Min(1f, curStats.critChance));
                float p1 = Math.Max(0f, Math.Min(1f, nextStats.critChance));
                float baseCnt = ReadPrefabFloat("Se_R_ShadowOverdrive_Initial", "missileCount", 6f);
                float addCnt = ReadPrefabFloat("Se_R_ShadowOverdrive_Initial", "addedEmpoweredMissileCount", 3f);
                float e0 = baseCnt + p0 * addCnt;
                float e1 = baseCnt + p1 * addCnt;
                return e0 > 0.001f ? (e1 / e0) : 1f;
            }

            return 1f;
        }

        private static float ReadEmpowerProbability(string prefabType, string field, int level, FinalStats stats, float bonusHp)
        {
            float pct;
            if (NativeExpressionEvaluator.TryReadField(null, prefabType, field, level, stats, bonusHp, out pct))
            {
                float prob = pct > 1.001f ? (pct * 0.01f) : pct;
                if (prob < 0f) prob = 0f;
                if (prob > 1f) prob = 1f;
                return prob;
            }
            float fallback = stats.critChance;
            if (fallback < 0f) fallback = 0f;
            if (fallback > 1f) fallback = 1f;
            return fallback;
        }

        private static float ReadPrefabFloat(string prefabType, string field, float fallback)
        {
            object prefab = NativeExpressionEvaluator.GetResourcePrefab(prefabType);
            object raw = prefab != null ? NativeExpressionEvaluator.ReadFieldPath(prefab, field) : null;
            if (raw is float && (float)raw > 0f) return (float)raw;
            if (raw is int && (int)raw > 0) return (int)raw;
            return fallback;
        }

        internal static float ComputeUnbiasedModifierGainDps(
            GemEpochStats gs,
            SlotEpochStats slotStats,
            float epochSec,
            float curModVal,
            float nextModVal,
            bool isReduction,
            bool isRepeatModifier,
            bool isGlobalScope,
            float fallbackTargetDps,
            float slotDirectDps,
            float slotRatioChainDps,
            float fallbackRMod)
        {
            if (gs == null || gs.AffectedHits <= 0) return 0f;
            float denomSec = (!isGlobalScope && slotStats != null) ? slotStats.EffectiveSlotSeconds(epochSec) : Math.Max(1f, epochSec);

            // S4 exact unbiased estimator: ΔD = (k - 1) * (D_aff - B_aff), exact for both amps & reductions, zero Jensen bias!
            if (gs.PostArmorAffectedUnampedBase > 0.001f && Math.Abs(curModVal) > 0.0001f)
            {
                float k = nextModVal / curModVal;
                if (!isGlobalScope && !isRepeatModifier && gs.PostArmorAffectedDirectUnampedBase > 0.001f)
                {
                    float directDelta = (k - 1f) * (gs.PostArmorAffectedDirectDamage - gs.PostArmorAffectedDirectUnampedBase) / denomSec;
                    float chainLift = slotDirectDps > 0.001f ? (slotRatioChainDps * (directDelta / slotDirectDps)) : 0f;
                    return directDelta + chainLift;
                }
                return (k - 1f) * (gs.PostArmorAffectedHitDamage - gs.PostArmorAffectedUnampedBase) / denomSec;
            }

            // Fallback for legacy v3/v4 restored snapshots or curModVal == 0.
            float affectedDps = gs.CalibrationAffectedHitDamage / denomSec;
            float cov = fallbackTargetDps > 0.0001f ? Math.Min(1f, Math.Max(0f, affectedDps / fallbackTargetDps)) : 0f;
            return fallbackTargetDps * cov * (fallbackRMod - 1f);
        }

        internal static float ComputeGemProcRatio(
            GemEpochStats gs,
            GemUpgradeProfile prof,
            ProjectedStats projected,
            float curBonusHp,
            float nextBonusHp,
            float fallbackRatio,
            bool hasProfileRatio)
        {
            // S3: Prefer live captured GemEpochStats ScalingVector (captures Charcoal dual-formula live mix & stat coupling).
            if (gs != null && gs.ScalingSamples > 0 && !prof.IsAmountChain)
            {
                int l0 = prof.CurEffectiveLevel > 0 ? prof.CurEffectiveLevel : Math.Max(2, gs.ObservedEffectiveLevel);
                int l1 = prof.NextEffectiveLevel > 0 ? prof.NextEffectiveLevel : l0;
                float v0, v1;
                if (gs.TryEvaluateMeanBase(l0, projected.Current, curBonusHp, out v0)
                    && gs.TryEvaluateMeanBase(l1, projected.Next, nextBonusHp, out v1)
                    && v0 > 0.0001f)
                {
                    float ratio = (v1 / v0) * (prof.ProcCountRatio > 0.0001f ? prof.ProcCountRatio : 1f);
                    // Only apply Frost MaxHealth fallback when ScalingVector did not already capture MaxHpCoeff (SumMaxHpW <= 1e-6).
                    if (prof.GemKey == "Gem_R_Frost" && gs.SumMaxHpW <= 1e-6
                        && projected.Current.maxHealth > 1f && projected.Next.maxHealth > 1f)
                    {
                        ratio *= projected.Next.maxHealth / projected.Current.maxHealth;
                    }
                    return ratio;
                }
            }
            return hasProfileRatio ? fallbackRatio : 1f;
        }

        internal static float ComputeCrossGemProcStatGainDps(
            PlayerEpochSnapshot epoch,
            string excludeGemTypeName,
            ProjectedStats projected,
            float curBonusHp,
            float nextBonusHp,
            float basicAtkSpdRatio,
            float epochSec)
        {
            if (epoch == null || epoch.Gems == null || epoch.Gems.Count == 0) return 0f;
            float gain = 0f;
            foreach (KeyValuePair<string, GemEpochStats> kv in epoch.Gems)
            {
                GemEpochStats g = kv.Value;
                if (g == null) continue;
                if (!string.IsNullOrEmpty(excludeGemTypeName) && string.Equals(g.GemTypeName, excludeGemTypeName, StringComparison.Ordinal)) continue;
                float procTot = g.CalibrationIndependentProcOnly;
                if (procTot <= 0.001f) continue;

                GemDescriptor gd = GemRegistry.GetDescriptor(g.GemTypeName);
                bool isGlobalBasicAtkProc = g.Slot == SkillSlotIds.Unknown && gd != null && gd.IsBasicAttackProc;

                float rStat = 1f;
                if (g.ScalingSamples > 0)
                {
                    int effLvl = g.ObservedEffectiveLevel > 0 ? g.ObservedEffectiveLevel : 2;
                    float v0, v1;
                    if (g.TryEvaluateMeanBase(effLvl, projected.Current, curBonusHp, out v0)
                        && g.TryEvaluateMeanBase(effLvl, projected.Next, nextBonusHp, out v1)
                        && v0 > 0.0001f)
                    {
                        rStat = v1 / v0;
                    }
                }
                else if (!isGlobalBasicAtkProc)
                {
                    continue;
                }

                float pSec = epochSec;
                SlotEpochStats slotStats;
                if (g.Slot != SkillSlotIds.Unknown && epoch.Slots.TryGetValue(g.Slot, out slotStats) && slotStats != null)
                {
                    pSec = slotStats.EffectiveSlotSeconds(epochSec);
                }
                float pDps = procTot / pSec;

                if (isGlobalBasicAtkProc)
                {
                    // Shock / Crimson stored at @global (GlobalPeriodicDamage) were NOT scaled by BasicAttack's slot loop:
                    // apply combined rStat * basicAtkSpdRatio directly (even when rStat == 1f on pure Attack Speed buffs!).
                    float combined = rStat * basicAtkSpdRatio;
                    if (Math.Abs(combined - 1f) > 0.0001f)
                    {
                        gain += pDps * (combined - 1f);
                    }
                }
                else if (Math.Abs(rStat - 1f) > 0.0001f)
                {
                    // BasicAttack-slotted procs (Embertail/Fangs at @slot:100) already got (basicAtkSpdRatio - 1) from BasicAttack slot loop.
                    float cadence = g.Slot == SkillSlotIds.BasicAttack ? basicAtkSpdRatio : 1f;
                    gain += pDps * (rStat - 1f) * cadence;
                }
            }
            return gain;
        }

        internal static float ComputeElementalAmpGainDps(PlayerEpochSnapshot epoch, ProjectedStats projected, float epochSec)
        {
            if (epoch == null) return 0f;
            float gain = 0f;

            // IL verified (Se_Elm_Fire::DoFireDamage): ApplyAmplification(fireEffectAmp) -> proportional to (1 + fireEffectAmp).
            if (epoch.PostArmorBurnTotal > 0.001f && Math.Abs(projected.Next.fireEffectAmp - projected.Current.fireEffectAmp) > 0.0001f)
            {
                float f0 = Math.Max(0.05f, 1f + projected.Current.fireEffectAmp);
                float f1 = Math.Max(0.05f, 1f + projected.Next.fireEffectAmp);
                gain += (epoch.PostArmorBurnTotal / epochSec) * (f1 / f0 - 1f);
            }

            // IL verified (Se_Elm_Dark::DamageAmplifier): amp = stack * (0.05f + darkEffectAmp).
            if (epoch.DarkAmpUnampedBase > 0.001f && Math.Abs(projected.Next.darkEffectAmp - projected.Current.darkEffectAmp) > 0.0001f)
            {
                float d0 = Math.Max(0.005f, 0.05f + projected.Current.darkEffectAmp);
                float d1 = Math.Max(0.005f, 0.05f + projected.Next.darkEffectAmp);
                float k = d1 / d0;
                gain += (k - 1f) * (epoch.DarkAmpAffectedDamage - epoch.DarkAmpUnampedBase) / epochSec;
            }

            // IL verified (Se_Elm_Light::DamageAmplifier): amp = stack * (0.05f + lightEffectAmp).
            if (epoch.LightAmpUnampedBase > 0.001f && Math.Abs(projected.Next.lightEffectAmp - projected.Current.lightEffectAmp) > 0.0001f)
            {
                float l0 = Math.Max(0.005f, 0.05f + projected.Current.lightEffectAmp);
                float l1 = Math.Max(0.005f, 0.05f + projected.Next.lightEffectAmp);
                float k = l1 / l0;
                gain += (k - 1f) * (epoch.LightAmpAffectedDamage - epoch.LightAmpUnampedBase) / epochSec;
            }

            return gain;
        }

        internal static float ComputeCoupledSiblingGemGainDps(
            PlayerEpochSnapshot epoch,
            IList<CoupledGemState> coupledGems,
            float basicAtkSpdRatio,
            float epochSec)
        {
            if (epoch == null || coupledGems == null || coupledGems.Count == 0) return 0f;
            float gain = 0f;
            for (int i = 0; i < coupledGems.Count; i++)
            {
                CoupledGemState cg = coupledGems[i];
                if (Math.Abs(cg.NextAmpValue - cg.CurAmpValue) > 0.0001f)
                {
                    GemEpochStats gs = epoch.FindGem(cg.GemTypeName, cg.BoundSlot);
                    if (gs != null && gs.AffectedHits > 0)
                    {
                        SlotEpochStats ss = null;
                        if (cg.BoundSlot != SkillSlotIds.Unknown) epoch.Slots.TryGetValue(cg.BoundSlot, out ss);
                        float directDps = ss != null ? ss.CalibrationDirectDps(epochSec) : 0f;
                        float chainDps = ss != null ? ss.CalibrationRatioChainDps(epochSec) : 0f;
                        float targetDps = cg.IsGlobal ? epoch.CalibrationTotalBuildDps : (directDps + chainDps);
                        float c0 = cg.IsReduction ? Math.Max(0.0001f, 1f - cg.CurAmpValue) : (1f + cg.CurAmpValue);
                        float c1 = cg.IsReduction ? Math.Max(0.0001f, 1f - cg.NextAmpValue) : (1f + cg.NextAmpValue);
                        float rFallback = c0 > 0.0001f ? (c1 / c0) : 1f;
                        gain += ComputeUnbiasedModifierGainDps(
                            gs, ss, epochSec, cg.CurAmpValue, cg.NextAmpValue,
                            cg.IsReduction, cg.IsRepeatModifier, cg.IsGlobal,
                            targetDps, directDps, chainDps, rFallback);
                    }
                }

                float procScale = (cg.ProcCountRatio > 0.0001f ? cg.ProcCountRatio : 1f)
                    * (cg.ExtraProcScaleRatio > 0.0001f ? cg.ExtraProcScaleRatio : 1f);
                if (Math.Abs(procScale - 1f) > 0.0001f)
                {
                    GemEpochStats gs = epoch.FindGem(cg.GemTypeName, cg.BoundSlot);
                    if (gs != null && gs.CalibrationDirectProcTotal > 0.001f)
                    {
                        // Avoid double-multiplying Gem_R_Frost's MaxHealth scaling when live ScalingVector already recorded MaxHpCoeff (SumMaxHpW > 1e-6).
                        if (cg.GemTypeName == "Gem_R_Frost" && gs.ScalingSamples > 0 && gs.SumMaxHpW > 1e-6)
                        {
                            continue;
                        }
                        float pSec = epochSec;
                        SlotEpochStats ss;
                        if (gs.Slot != SkillSlotIds.Unknown && epoch.Slots.TryGetValue(gs.Slot, out ss) && ss != null)
                        {
                            pSec = ss.EffectiveSlotSeconds(epochSec);
                        }
                        float pDps = gs.CalibrationDirectProcTotal / pSec;
                        float cadence = (cg.GemTypeName == "Gem_R_Shock" || gs.Slot == SkillSlotIds.BasicAttack) ? basicAtkSpdRatio : 1f;
                        gain += pDps * (procScale - 1f) * cadence;
                    }
                }
            }
            return gain;
        }

        internal static float ResolveProjectedBonusHp(ProjectedStats projected, bool current)
        {
            if (current)
            {
                return projected.CurrentBonusHealth > 0.001f
                    ? projected.CurrentBonusHealth
                    : Math.Max(0f, projected.Current.maxHealth - projected.Current.maxHealthWithoutBonus);
            }
            return projected.NextBonusHealth > 0.001f
                ? projected.NextBonusHealth
                : Math.Max(0f, projected.Next.maxHealth - projected.Next.maxHealthWithoutBonus);
        }

        private static ImpactReport BuildSkillReport(
            PlayerEpochSnapshot epoch,
            SlotEpochStats slotStats,
            float curCooldown,
            float nextCooldown,
            bool canReceiveCdr,
            AbilityTimingConstraints timing,
            float dmgRatio,
            bool hasDmgRatio,
            string title)
        {
            float epochSec = Math.Max(1f, epoch.ActiveCombatSeconds);
            float slotSec = slotStats.EffectiveSlotSeconds(epochSec);

            float cdRatio = 1f;
            bool hasCdChange = canReceiveCdr && curCooldown > 0.01f && nextCooldown > 0.01f && Math.Abs(nextCooldown - curCooldown) > 0.005f;
            if (hasCdChange)
            {
                cdRatio = ComputeEffectiveCadenceRatio(curCooldown, nextCooldown, timing, slotStats.ObservedCasts, slotSec);
            }
            if (!hasDmgRatio && !hasCdChange) return null;

            float buildDps = epoch.CalibrationTotalBuildDps;
            if (buildDps <= 0.001f) return null;

            float baseDps = slotStats.CalibrationDirectDps(epochSec) + slotStats.CalibrationRatioChainDps(epochSec);
            float indepDps = slotStats.CalibrationIndependentDps(epochSec);
            float icdDps = slotStats.CalibrationIcdProcDps(epochSec);
            float burnDps = slotStats.CalibrationBurnDps(epochSec);
            float slotTotalDps = baseDps + indepDps + icdDps + burnDps;
            if (slotTotalDps <= 0.001f) return null;

            // S5: Direct + RatioChain scale by dmgRatio * cdRatio; CastUncapped procs scale by cdRatio;
            // ICD-capped procs & Burn DoT do NOT linearly scale with CDR.
            float slotGainDps = baseDps * (dmgRatio * cdRatio - 1f) + indepDps * (cdRatio - 1f);

            ImpactReport report = new ImpactReport();
            report.HeaderTitle = title;
            report.Mode = PredictionMode.TelemetryCalibrated;
            report.SampleCount = slotStats.TotalHits;
            report.IsUpgrade = true;
            report.SlotOutputPercent = slotGainDps / slotTotalDps * 100f;
            report.WholeBuildDpsPercent = slotGainDps / buildDps * 100f;

            if (slotStats.DirectHits > 0 && hasDmgRatio && Math.Abs(dmgRatio - 1f) > 0.0001f)
            {
                float avgHit = slotStats.AverageDirectHit;
                report.PrimaryHit = MetricChange.Create(Loc.T("实测均伤（单次直伤）", "Observed avg hit"), MetricKind.Damage, avgHit, avgHit * dmgRatio);
            }
            if (hasCdChange)
            {
                if (timing.IsUltimate)
                {
                    report.CooldownChange = MetricChange.Create(Loc.T("终极充能", "Ult Charge"), MetricKind.Number, curCooldown, nextCooldown);
                }
                else
                {
                    report.CooldownChange = MetricChange.Create(Loc.T("冷却时间", "Cooldown"), MetricKind.Cooldown, curCooldown, nextCooldown);
                }
            }
            if (epoch.ActiveCombatSeconds >= 1f)
            {
                float curDps = epoch.TotalBuildDamage / epoch.ActiveCombatSeconds;
                float nextDps = curDps * (1f + slotGainDps / buildDps);
                report.CycleDpsChange = MetricChange.Create(Loc.T("整套实测 DPS", "Build DPS"), MetricKind.Dps, curDps, nextDps);
            }

            report.DetailMetrics.Add(MetricChange.Create(Loc.T("本槽直伤", "Slot direct"), MetricKind.Damage, slotStats.DirectDamage, slotStats.DirectDamage * dmgRatio * cdRatio));
            if (slotStats.RatioChainDamage > 0.01f)
                report.DetailMetrics.Add(MetricChange.Create(Loc.T("源伤派生连锁", "Ratio-chain procs"), MetricKind.Damage, slotStats.RatioChainDamage, slotStats.RatioChainDamage * dmgRatio * cdRatio));
            if (slotStats.IndependentProcDamage > 0.01f)
                report.DetailMetrics.Add(MetricChange.Create(Loc.T("独立触发精粹", "Independent procs"), MetricKind.Damage, slotStats.IndependentProcDamage, slotStats.IndependentProcDamage * cdRatio));
            report.Notes.Add(Loc.T(
                "已基于当前配装实战因果图推演（含全部星辰、暴击、护甲与精粹连锁）。",
                "Calibrated from this loadout's live causal graph (Stars, crits, armor & essence chains included)."));
            return report;
        }

        private static float SumGemHeal(GemEpochStats slotGs, GemEpochStats globalGs, GemEpochStats basicAtkGs, GemEpochStats primaryGs)
        {
            float total = 0f;
            if (slotGs != null) total += slotGs.EffectiveHealing;
            if (globalGs != null && globalGs != slotGs) total += globalGs.EffectiveHealing;
            if (basicAtkGs != null && basicAtkGs != slotGs && basicAtkGs != globalGs) total += basicAtkGs.EffectiveHealing;
            if (total <= 0.001f && primaryGs != null && primaryGs != slotGs && primaryGs != globalGs && primaryGs != basicAtkGs) total += primaryGs.EffectiveHealing;
            return total;
        }

        private static float SumGemShield(GemEpochStats slotGs, GemEpochStats globalGs, GemEpochStats basicAtkGs, GemEpochStats primaryGs)
        {
            float total = 0f;
            if (slotGs != null) total += slotGs.ShieldGranted;
            if (globalGs != null && globalGs != slotGs) total += globalGs.ShieldGranted;
            if (basicAtkGs != null && basicAtkGs != slotGs && basicAtkGs != globalGs) total += basicAtkGs.ShieldGranted;
            if (total <= 0.001f && primaryGs != null && primaryGs != slotGs && primaryGs != globalGs && primaryGs != basicAtkGs) total += primaryGs.ShieldGranted;
            return total;
        }
    }
}
