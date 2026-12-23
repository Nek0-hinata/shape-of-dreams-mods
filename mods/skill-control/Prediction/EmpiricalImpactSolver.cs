using System;
using System.Collections.Generic;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Layer B (Primary Engine): DPS-normalized, telemetry-calibrated counterfactual impact solver.
    /// - Uses per-slot SlotActiveSeconds / Calibration*Dps so granular ResetSlot never distorts cross-slot shares.
    /// - Honors per-slot canReceiveCooldownReduction, @global gem attributions, burst-charge-only essences,
    ///   internal-cooldown flat bonuses (Gem_C_Talc), and pure heal/shield upgrades.
    /// </summary>
    public static class EmpiricalImpactSolver
    {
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
            if (epoch == null || epoch.CalibrationTotalBuildDps <= 0.001f) return null;
            SlotEpochStats slotStats;
            if (!epoch.Slots.TryGetValue(slot, out slotStats) || slotStats == null || slotStats.TotalPostArmorDamage <= 0.001f) return null;

            float dmgRatio = 1f;
            bool hasDmgRatio = false;
            if (slotStats.ScalingSamples > 0)
            {
                float a, b;
                if (slotStats.TryEvaluateMeanBase(curLevel, curStats, out a)
                    && slotStats.TryEvaluateMeanBase(nextLevel, curStats, out b)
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

            return BuildSkillReport(epoch, slotStats, curCooldown, nextCooldown, canReceiveCdr, dmgRatio, hasDmgRatio, title);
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
            if (epoch == null || prof == null) return null;

            float buildDps = epoch.CalibrationTotalBuildDps;
            if (buildDps <= 0.001f) return null;

            float epochSec = Math.Max(1f, epoch.ActiveCombatSeconds);
            SlotEpochStats boundStats = null;
            if (boundSlot != SkillSlotIds.Unknown) epoch.Slots.TryGetValue(boundSlot, out boundStats);

            GemEpochStats slotGemStats = null;
            if (boundSlot != SkillSlotIds.Unknown)
            {
                epoch.Gems.TryGetValue(gemTypeName + "@slot:" + boundSlot, out slotGemStats);
            }
            GemEpochStats globalGemStats = null;
            epoch.Gems.TryGetValue(gemTypeName + "@slot:" + SkillSlotIds.Unknown, out globalGemStats);

            GemEpochStats primaryGemStats = slotGemStats != null ? slotGemStats : globalGemStats;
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

            float totalGainDps = 0f;
            float boundSlotGainDps = 0f;
            int samples = 0;
            bool anyDamageSignal = false;
            bool anySupportSignal = false;

            float rGemCd = 1f;
            if (boundStats != null && (!prof.RequiresCdr || boundSlotCanCdr)
                && prof.OldCdFactor.HasValue && prof.NewCdFactor.HasValue
                && prof.OldCdFactor.Value > 0.0001f && prof.NewCdFactor.Value > 0.0001f
                && Math.Abs(prof.NewCdFactor.Value - prof.OldCdFactor.Value) > 0.0001f)
            {
                rGemCd = prof.OldCdFactor.Value / prof.NewCdFactor.Value;
                samples = Math.Max(samples, boundStats.TotalHits);
                anyDamageSignal = true;
                report.DetailMetrics.Add(MetricChange.Create(Loc.T("冷却频率增益", "Cooldown cadence gain"), MetricKind.Percent, 1f, rGemCd));
            }

            float rMod = 1f;
            GemEpochStats modGemStats = (slotGemStats != null && slotGemStats.AffectedHits > 0)
                ? slotGemStats
                : ((globalGemStats != null && globalGemStats.AffectedHits > 0) ? globalGemStats : primaryGemStats);

            if (modGemStats != null && modGemStats.AffectedHits > 0
                && prof.CurModValue.HasValue && prof.NextModValue.HasValue
                && Math.Abs(prof.NextModValue.Value - prof.CurModValue.Value) > 0.0001f)
            {
                float curFactor = prof.IsReductionMod ? Math.Max(0.0001f, 1f - prof.CurModValue.Value) : (1f + prof.CurModValue.Value);
                float nextFactor = prof.IsReductionMod ? Math.Max(0.0001f, 1f - prof.NextModValue.Value) : (1f + prof.NextModValue.Value);
                if (curFactor > 0.0001f)
                {
                    rMod = nextFactor / curFactor;
                    samples = Math.Max(samples, modGemStats.AffectedHits);
                    anyDamageSignal = true;
                    report.DetailMetrics.Add(MetricChange.Create(Loc.T("命中乘区变化", "Hit multiplier shift"), MetricKind.Number, modGemStats.GeometricMeanMultiplier, modGemStats.GeometricMeanMultiplier * rMod));
                }
            }

            float flatDelta = 0f;
            if (prof.CurFlatBonus.HasValue && prof.NextFlatBonus.HasValue && Math.Abs(prof.NextFlatBonus.Value - prof.CurFlatBonus.Value) > 0.01f)
            {
                flatDelta = prof.NextFlatBonus.Value - prof.CurFlatBonus.Value;
            }

            float hasteCdRatio = (hasStatChange && curHasteCdMult > 0.0001f && nextHasteCdMult > 0.0001f)
                ? (curHasteCdMult / nextHasteCdMult)
                : 1f;

            // Track bound slot's total CD multiplier so proc scaling composes cleanly with zero overlap subtraction bugs.
            float boundSlotCdMult = 1f;
            float statOnlyTotalShiftDps = 0f;

            foreach (KeyValuePair<int, SlotEpochStats> kv in epoch.Slots)
            {
                SlotEpochStats s = kv.Value;
                if (s == null || s.TotalPostArmorDamage <= 0.001f) continue;

                float slotSec = s.EffectiveSlotSeconds(epochSec);
                float rStat = 1f;
                if (hasStatChange && s.ScalingSamples > 0)
                {
                    float a, b;
                    if (s.TryEvaluateMeanBase(s.SkillLevel, projectedStats.Current, out a)
                        && s.TryEvaluateMeanBase(s.SkillLevel, projectedStats.Next, out b)
                        && a > 0.0001f)
                    {
                        rStat = b / a;
                    }
                }

                bool slotCanCdr = epoch.GetSlotCanReceiveCdr(kv.Key, kv.Key != SkillSlotIds.R);
                float rSlotCd;
                if (kv.Key == SkillSlotIds.BasicAttack)
                {
                    if (hasStatChange)
                    {
                        float c0 = ColdStartSolver.BasicAttackCritMultiplier(projectedStats.Current.critChance, projectedStats.Current.critAmp);
                        float c1 = ColdStartSolver.BasicAttackCritMultiplier(projectedStats.Next.critChance, projectedStats.Next.critAmp);
                        if (c0 > 0.0001f) rStat *= c1 / c0;
                        rSlotCd = (projectedStats.Current.attackSpeedMultiplier > 0.0001f && projectedStats.Next.attackSpeedMultiplier > 0.0001f)
                            ? (projectedStats.Next.attackSpeedMultiplier / projectedStats.Current.attackSpeedMultiplier)
                            : 1f;
                    }
                    else rSlotCd = 1f;
                }
                else
                {
                    rSlotCd = slotCanCdr ? hasteCdRatio : 1f;
                }

                bool isBound = kv.Key == boundSlot;
                float slotGemCd = isBound ? rGemCd : 1f;
                if (isBound) boundSlotCdMult = rSlotCd * slotGemCd;

                float baseDps = s.CalibrationDirectDps(epochSec) + s.CalibrationRatioChainDps(epochSec);
                float indepDps = s.CalibrationIndependentDps(epochSec);

                float slotMod = 1f;
                if (Math.Abs(rMod - 1f) > 0.0001f && modGemStats != null)
                {
                    if (isBound && modGemStats.Slot != SkillSlotIds.Unknown)
                    {
                        float affectedDps = modGemStats.CalibrationAffectedHitDamage / slotSec;
                        float cov = baseDps > 0.0001f
                            ? Math.Min(1f, Math.Max(0f, affectedDps / baseDps))
                            : 0f;
                        slotMod = 1f + cov * (rMod - 1f);
                    }
                    else if (modGemStats.Slot == SkillSlotIds.Unknown)
                    {
                        float affectedDps = modGemStats.CalibrationAffectedHitDamage / epochSec;
                        float cov = buildDps > 0.0001f
                            ? Math.Min(1f, Math.Max(0f, affectedDps / buildDps))
                            : 0f;
                        slotMod = 1f + cov * (rMod - 1f);
                    }
                }

                // Internal-cooldown-aware flat damage gain (fixes Gem_C_Talc 8s CD overestimation).
                float slotFlatGainDps = 0f;
                if (isBound && Math.Abs(flatDelta) > 0.01f && s.DirectHits > 0 && s.CalibrationDirect > 0.01f)
                {
                    float avgDirect = s.CalibrationDirect / s.DirectHits;
                    float empoweredFraction = 1f;
                    if (prof.InternalCooldownSeconds > 0.1f)
                    {
                        if (slotGemStats != null && slotGemStats.AffectedHits > 0)
                        {
                            empoweredFraction = Math.Min(1f, (float)slotGemStats.AffectedHits / Math.Max(1, s.DirectHits));
                        }
                        else
                        {
                            float maxProcs = Math.Max(1f, slotSec / prof.InternalCooldownSeconds);
                            empoweredFraction = Math.Min(1f, maxProcs / Math.Max(1f, s.DirectHits));
                        }
                    }
                    slotFlatGainDps = baseDps * (flatDelta / Math.Max(1f, avgDirect)) * empoweredFraction;
                }

                float combinedGainDps = baseDps * (rStat * rSlotCd * slotGemCd * slotMod - 1f)
                    + indepDps * (rSlotCd * slotGemCd - 1f)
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

            // Direct / ratio-chain proc scaling (handles both slot-bound and @global procs without double-counting rGemCd).
            if (prof.CurProcValue.HasValue && prof.NextProcValue.HasValue
                && prof.CurProcValue.Value > 0.0001f
                && Math.Abs(prof.NextProcValue.Value - prof.CurProcValue.Value) > 0.0001f)
            {
                float rProc = prof.NextProcValue.Value / prof.CurProcValue.Value;
                float procGainDps = 0f;
                float procBaseDps = 0f;
                int procSamples = 0;

                if (slotGemStats != null && slotGemStats.CalibrationDirectProcTotal > 0.001f)
                {
                    float pSec = boundStats != null ? boundStats.EffectiveSlotSeconds(epochSec) : epochSec;
                    float pDps = slotGemStats.CalibrationDirectProcTotal / pSec;
                    // Slot loop already scaled indepDps/baseDps by boundSlotCdMult; add ONLY the proc-value increment.
                    float gDps = pDps * (rProc - 1f) * boundSlotCdMult;
                    procBaseDps += pDps;
                    procGainDps += gDps;
                    boundSlotGainDps += gDps;
                    procSamples += slotGemStats.ProcHits;
                }

                if (globalGemStats != null && globalGemStats != slotGemStats && globalGemStats.CalibrationDirectProcTotal > 0.001f)
                {
                    float pDps = globalGemStats.CalibrationDirectProcTotal / epochSec;
                    float gDps = pDps * (rProc - 1f);
                    procBaseDps += pDps;
                    procGainDps += gDps;
                    procSamples += globalGemStats.ProcHits;
                }

                if (procBaseDps <= 0.001f && primaryGemStats != null && primaryGemStats != slotGemStats && primaryGemStats != globalGemStats
                    && primaryGemStats.CalibrationDirectProcTotal > 0.001f)
                {
                    float pSec = (boundStats != null && primaryGemStats.Slot == boundSlot) ? boundStats.EffectiveSlotSeconds(epochSec) : epochSec;
                    float pDps = primaryGemStats.CalibrationDirectProcTotal / pSec;
                    float cdScale = (primaryGemStats.Slot == boundSlot) ? boundSlotCdMult : 1f;
                    float gDps = pDps * (rProc - 1f) * cdScale;
                    procBaseDps += pDps;
                    procGainDps += gDps;
                    if (primaryGemStats.Slot == boundSlot) boundSlotGainDps += gDps;
                    procSamples += primaryGemStats.ProcHits;
                }

                if (procBaseDps > 0.001f)
                {
                    totalGainDps += procGainDps;
                    samples = Math.Max(samples, procSamples);
                    anyDamageSignal = true;
                    report.DetailMetrics.Add(MetricChange.Create(
                        Loc.T("精粹直伤触发变化", "Essence proc damage"),
                        MetricKind.Dps,
                        procBaseDps,
                        procBaseDps * rProc));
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

            // Heal / shield scaling (aggregate slot + global gem telemetry)
            float obsHeal = SumGemHeal(slotGemStats, globalGemStats, primaryGemStats);
            float obsShield = SumGemShield(slotGemStats, globalGemStats, primaryGemStats);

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
                if (boundStats != null && boundStats.CalibrationTotalDps(epochSec) > 0.001f)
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

        private static ImpactReport BuildSkillReport(
            PlayerEpochSnapshot epoch,
            SlotEpochStats slotStats,
            float curCooldown,
            float nextCooldown,
            bool canReceiveCdr,
            float dmgRatio,
            bool hasDmgRatio,
            string title)
        {
            float cdRatio = 1f;
            bool hasCdChange = canReceiveCdr && curCooldown > 0.01f && nextCooldown > 0.01f && Math.Abs(nextCooldown - curCooldown) > 0.005f;
            if (hasCdChange) cdRatio = curCooldown / nextCooldown;
            if (!hasDmgRatio && !hasCdChange) return null;

            float epochSec = Math.Max(1f, epoch.ActiveCombatSeconds);
            float buildDps = epoch.CalibrationTotalBuildDps;
            if (buildDps <= 0.001f) return null;

            float baseDps = slotStats.CalibrationDirectDps(epochSec) + slotStats.CalibrationRatioChainDps(epochSec);
            float indepDps = slotStats.CalibrationIndependentDps(epochSec);
            float slotTotalDps = baseDps + indepDps;
            if (slotTotalDps <= 0.001f) return null;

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
                report.CooldownChange = MetricChange.Create(Loc.T("冷却时间", "Cooldown"), MetricKind.Cooldown, curCooldown, nextCooldown);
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

        private static float SumGemHeal(GemEpochStats slotGs, GemEpochStats globalGs, GemEpochStats primaryGs)
        {
            float total = 0f;
            if (slotGs != null) total += slotGs.EffectiveHealing;
            if (globalGs != null && globalGs != slotGs) total += globalGs.EffectiveHealing;
            if (total <= 0.001f && primaryGs != null && primaryGs != slotGs && primaryGs != globalGs) total += primaryGs.EffectiveHealing;
            return total;
        }

        private static float SumGemShield(GemEpochStats slotGs, GemEpochStats globalGs, GemEpochStats primaryGs)
        {
            float total = 0f;
            if (slotGs != null) total += slotGs.ShieldGranted;
            if (globalGs != null && globalGs != slotGs) total += globalGs.ShieldGranted;
            if (total <= 0.001f && primaryGs != null && primaryGs != slotGs && primaryGs != globalGs) total += primaryGs.ShieldGranted;
            return total;
        }
    }
}
