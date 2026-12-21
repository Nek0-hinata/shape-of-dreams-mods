using System;
using System.Collections.Generic;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Layer B (Primary Engine): Telemetry-calibrated counterfactual impact solver.
    /// - Uses PostArmorDamage (overkill-free calibration track) when available.
    /// - Honors per-slot canReceiveCooldownReduction (never hardcoding slot != R).
    /// - Composes multi-effect gem shifts multiplicatively instead of linearly summing.
    /// </summary>
    public static class EmpiricalImpactSolver
    {
        public static ImpactReport SolveSkillUpgrade(
            PlayerEpochSnapshot epoch,
            int slot,
            int curLevel,
            int nextLevel,
            float curCooldown,
            float nextCooldown,
            bool canReceiveCdr,
            float fallbackBaseRatio,
            string title)
        {
            return SolveSkillUpgradeWithStats(epoch, slot, curLevel, nextLevel, default(FinalStats), curCooldown, nextCooldown, canReceiveCdr, fallbackBaseRatio, title);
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
            if (epoch == null || epoch.CalibrationTotalBuildDamage <= 0.001f) return null;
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
            float? oldGemCdFactor,
            float? newGemCdFactor,
            bool boundSlotCanCdr,
            float? curModValue,
            float? nextModValue,
            bool isReductionMod,
            float? curFlatBonus,
            float? nextFlatBonus,
            float? curProcValue,
            float? nextProcValue,
            float? curHealValue,
            float? nextHealValue,
            float? curShieldValue,
            float? nextShieldValue,
            string title)
        {
            if (epoch == null || epoch.CalibrationTotalBuildDamage <= 0.001f) return null;

            float buildTotal = epoch.CalibrationTotalBuildDamage;
            float totalGainDamage = 0f;
            float boundSlotGain = 0f;
            int samples = 0;
            bool anySignal = false;

            SlotEpochStats boundStats = null;
            if (boundSlot != SkillSlotIds.Unknown) epoch.Slots.TryGetValue(boundSlot, out boundStats);
            GemEpochStats gemStats = epoch.FindGem(gemTypeName, boundSlot);

            ImpactReport report = new ImpactReport();
            report.HeaderTitle = title;
            report.Mode = PredictionMode.TelemetryCalibrated;
            report.IsUpgrade = true;

            float rGemCd = 1f;
            if (boundStats != null && boundSlotCanCdr
                && oldGemCdFactor.HasValue && newGemCdFactor.HasValue
                && oldGemCdFactor.Value > 0.0001f && newGemCdFactor.Value > 0.0001f
                && Math.Abs(newGemCdFactor.Value - oldGemCdFactor.Value) > 0.0001f)
            {
                rGemCd = oldGemCdFactor.Value / newGemCdFactor.Value;
                samples = Math.Max(samples, boundStats.TotalHits);
                anySignal = true;
                report.DetailMetrics.Add(MetricChange.Create(Loc.T("冷却频率增益", "Cooldown cadence gain"), MetricKind.Percent, 1f, rGemCd));
            }

            float rMod = 1f;
            if (gemStats != null && gemStats.AffectedHits > 0
                && curModValue.HasValue && nextModValue.HasValue
                && Math.Abs(nextModValue.Value - curModValue.Value) > 0.0001f)
            {
                float curFactor = isReductionMod ? Math.Max(0.0001f, 1f - curModValue.Value) : (1f + curModValue.Value);
                float nextFactor = isReductionMod ? Math.Max(0.0001f, 1f - nextModValue.Value) : (1f + nextModValue.Value);
                if (curFactor > 0.0001f)
                {
                    rMod = nextFactor / curFactor;
                    samples = Math.Max(samples, gemStats.AffectedHits);
                    anySignal = true;
                    report.DetailMetrics.Add(MetricChange.Create(Loc.T("命中乘区变化", "Hit multiplier shift"), MetricKind.Number, gemStats.GeometricMeanMultiplier, gemStats.GeometricMeanMultiplier * rMod));
                }
            }

            float flatDelta = 0f;
            if (curFlatBonus.HasValue && nextFlatBonus.HasValue && Math.Abs(nextFlatBonus.Value - curFlatBonus.Value) > 0.01f)
            {
                flatDelta = nextFlatBonus.Value - curFlatBonus.Value;
            }

            float rProc = 1f;
            bool hasProcChange = gemStats != null && gemStats.CalibrationDirectProcTotal > 0.001f
                && curProcValue.HasValue && nextProcValue.HasValue
                && curProcValue.Value > 0.0001f && Math.Abs(nextProcValue.Value - curProcValue.Value) > 0.0001f;
            if (hasProcChange)
            {
                rProc = nextProcValue.Value / curProcValue.Value;
                float procTotal = gemStats.CalibrationDirectProcTotal;
                float procGain = procTotal * (rProc * rGemCd - 1f);
                totalGainDamage += procGain;
                boundSlotGain += procGain;
                samples = Math.Max(samples, gemStats.ProcHits);
                anySignal = true;
                report.DetailMetrics.Add(MetricChange.Create(Loc.T("精粹直伤触发变化", "Essence proc damage"), MetricKind.Damage, procTotal, procTotal * rProc));
            }

            // Multiplicative per-slot composition across stat + haste + gem CD + modifier + flat bonus!
            float hasteCdRatio = (hasStatChange && curHasteCdMult > 0.0001f && nextHasteCdMult > 0.0001f)
                ? (curHasteCdMult / nextHasteCdMult)
                : 1f;

            float statOnlyTotalShift = 0f;
            foreach (KeyValuePair<int, SlotEpochStats> kv in epoch.Slots)
            {
                SlotEpochStats s = kv.Value;
                if (s == null || s.TotalPostArmorDamage <= 0.001f) continue;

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

                float basePart = s.CalibrationDirect + s.CalibrationRatioChain;
                float indepPart = s.CalibrationIndependent;

                float slotMod = 1f;
                if (Math.Abs(rMod - 1f) > 0.0001f && gemStats != null)
                {
                    if (isBound && gemStats.Slot != SkillSlotIds.Unknown)
                    {
                        float cov = basePart > 0.0001f
                            ? Math.Min(1f, Math.Max(0f, gemStats.CalibrationAffectedHitDamage / basePart))
                            : 0f;
                        slotMod = 1f + cov * (rMod - 1f);
                    }
                    else if (gemStats.Slot == SkillSlotIds.Unknown)
                    {
                        float cov = buildTotal > 0.0001f
                            ? Math.Min(1f, Math.Max(0f, gemStats.CalibrationAffectedHitDamage / buildTotal))
                            : 0f;
                        slotMod = 1f + cov * (rMod - 1f);
                    }
                }

                float slotFlatGain = 0f;
                if (isBound && Math.Abs(flatDelta) > 0.01f && s.DirectHits > 0 && s.CalibrationDirect > 0.01f)
                {
                    float avgDirect = s.CalibrationDirect / s.DirectHits;
                    slotFlatGain = basePart * (flatDelta / Math.Max(1f, avgDirect));
                }

                float combinedGain = basePart * (rStat * rSlotCd * slotGemCd * slotMod - 1f)
                    + indepPart * (rSlotCd * slotGemCd - 1f)
                    + slotFlatGain;

                if (Math.Abs(combinedGain) > 0.0001f)
                {
                    totalGainDamage += combinedGain;
                    if (isBound) boundSlotGain += combinedGain;
                    if (hasStatChange) statOnlyTotalShift += basePart * (rStat * rSlotCd - 1f) + indepPart * (rSlotCd - 1f);
                    samples += s.TotalHits;
                    anySignal = true;
                }
            }

            // If proc already counted inside bound slot's indepPart via rGemCd, avoid double-counting when slot also has rGemCd != 1
            if (hasProcChange && boundStats != null && Math.Abs(rGemCd - 1f) > 0.0001f)
            {
                float overlap = gemStats.CalibrationDirectProcTotal * (rGemCd - 1f);
                totalGainDamage -= overlap;
                boundSlotGain -= overlap;
            }

            if (hasStatChange && Math.Abs(statOnlyTotalShift) > 0.001f)
            {
                report.DetailMetrics.Add(MetricChange.Create(Loc.T("属性变化折算输出", "Stat-driven output shift"), MetricKind.Damage, buildTotal, buildTotal + statOnlyTotalShift));
            }

            // Heal / shield scaling
            if (gemStats != null && gemStats.EffectiveHealing > 0.001f && curHealValue.HasValue && nextHealValue.HasValue && curHealValue.Value > 0.0001f)
            {
                float rHeal = nextHealValue.Value / curHealValue.Value;
                anySignal = true;
                report.PrimaryMetrics.Add(MetricChange.Create(Loc.T("实测有效治疗变化", "Effective healing shift"), MetricKind.Heal, gemStats.EffectiveHealing, gemStats.EffectiveHealing * rHeal));
            }
            if (gemStats != null && gemStats.ShieldGranted > 0.001f && curShieldValue.HasValue && nextShieldValue.HasValue && curShieldValue.Value > 0.0001f)
            {
                float rShield = nextShieldValue.Value / curShieldValue.Value;
                anySignal = true;
                report.PrimaryMetrics.Add(MetricChange.Create(Loc.T("实测护盾授予变化", "Shield granted shift"), MetricKind.Shield, gemStats.ShieldGranted, gemStats.ShieldGranted * rShield));
            }

            if (!anySignal) return null;

            report.SampleCount = samples > 0 ? samples : (boundStats != null ? boundStats.TotalHits : 0);
            report.WholeBuildDpsPercent = totalGainDamage / buildTotal * 100f;
            if (boundStats != null && boundStats.TotalPostArmorDamage > 0.001f)
            {
                report.SlotOutputPercent = boundSlotGain / boundStats.TotalPostArmorDamage * 100f;
            }
            if (epoch.ActiveCombatSeconds >= 1f)
            {
                float curDps = epoch.TotalBuildDamage / epoch.ActiveCombatSeconds;
                float nextDps = curDps * (1f + totalGainDamage / buildTotal);
                report.CycleDpsChange = MetricChange.Create(Loc.T("整套实测 DPS", "Build DPS"), MetricKind.Dps, curDps, nextDps);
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

            float basePart = slotStats.CalibrationDirect + slotStats.CalibrationRatioChain;
            float indepPart = slotStats.CalibrationIndependent;
            float slotTotal = basePart + indepPart;
            float slotGain = basePart * (dmgRatio * cdRatio - 1f) + indepPart * (cdRatio - 1f);

            ImpactReport report = new ImpactReport();
            report.HeaderTitle = title;
            report.Mode = PredictionMode.TelemetryCalibrated;
            report.SampleCount = slotStats.TotalHits;
            report.IsUpgrade = true;
            report.SlotOutputPercent = slotGain / slotTotal * 100f;
            report.WholeBuildDpsPercent = slotGain / epoch.CalibrationTotalBuildDamage * 100f;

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
                float nextDps = curDps * (1f + slotGain / epoch.CalibrationTotalBuildDamage);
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
    }
}
