using System;
using System.Collections.Generic;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Layer B (Primary Engine): Telemetry-calibrated counterfactual impact solver.
    /// Projects exact native scaling/stat/cooldown ratios directly onto the player's
    /// empirical LoadoutEpoch causal graph — automatically capturing all 51 Stars,
    /// traveler passives, crits, armor, multi-hit counts, and real proc rates.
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
            if (epoch == null || epoch.TotalBuildDamage <= 0.001f)
            {
                return null;
            }
            SlotEpochStats slotStats;
            if (!epoch.Slots.TryGetValue(slot, out slotStats) || slotStats == null || slotStats.TotalDamage <= 0.001f)
            {
                return null;
            }

            float dmgRatio = 1f;
            bool hasDmgRatio = false;
            FinalStats dummy = new FinalStats();
            if (slotStats.ScalingSamples > 0)
            {
                float a;
                float b;
                // Wait: ScalingVector stores coefficients, so for skill-level-only scaling we compute
                // using a neutral stats vector? Better: overload provided below that passes live FinalStats.
                if (slotStats.TryEvaluateMeanBase(curLevel, dummy, out a)
                    && slotStats.TryEvaluateMeanBase(nextLevel, dummy, out b)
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

            return BuildSkillReport(
                epoch,
                slotStats,
                curCooldown,
                nextCooldown,
                canReceiveCdr,
                dmgRatio,
                hasDmgRatio,
                title);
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
            if (epoch == null || epoch.TotalBuildDamage <= 0.001f)
            {
                return null;
            }
            SlotEpochStats slotStats;
            if (!epoch.Slots.TryGetValue(slot, out slotStats) || slotStats == null || slotStats.TotalDamage <= 0.001f)
            {
                return null;
            }

            float dmgRatio = 1f;
            bool hasDmgRatio = false;
            if (slotStats.ScalingSamples > 0)
            {
                float a;
                float b;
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

            return BuildSkillReport(
                epoch,
                slotStats,
                curCooldown,
                nextCooldown,
                canReceiveCdr,
                dmgRatio,
                hasDmgRatio,
                title);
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
            float? curProcValue,
            float? nextProcValue,
            float? curHealValue,
            float? nextHealValue,
            float? curShieldValue,
            float? nextShieldValue,
            string title)
        {
            if (epoch == null || epoch.TotalBuildDamage <= 0.001f)
            {
                return null;
            }

            float totalGainDamage = 0f;
            float boundSlotGain = 0f;
            int samples = 0;
            bool anySignal = false;

            SlotEpochStats boundStats = null;
            if (boundSlot != SkillSlotIds.Unknown)
            {
                epoch.Slots.TryGetValue(boundSlot, out boundStats);
            }
            GemEpochStats gemStats = epoch.FindGem(gemTypeName, boundSlot);

            ImpactReport report = new ImpactReport();
            report.HeaderTitle = title;
            report.Mode = PredictionMode.TelemetryCalibrated;
            report.IsUpgrade = true;

            // 1. Whole-build stat-driven impact (uses native finalStatsProcessors result!).
            if (hasStatChange)
            {
                float hasteCdRatio = (curHasteCdMult > 0.0001f && nextHasteCdMult > 0.0001f)
                    ? curHasteCdMult / nextHasteCdMult
                    : 1f;
                float statGainAll = 0f;
                foreach (KeyValuePair<int, SlotEpochStats> kv in epoch.Slots)
                {
                    SlotEpochStats s = kv.Value;
                    if (s == null || s.TotalDamage <= 0.001f) continue;
                    float rStat = 1f;
                    if (s.ScalingSamples > 0)
                    {
                        float a;
                        float b;
                        if (s.TryEvaluateMeanBase(s.SkillLevel, projectedStats.Current, out a)
                            && s.TryEvaluateMeanBase(s.SkillLevel, projectedStats.Next, out b)
                            && a > 0.0001f)
                        {
                            rStat = b / a;
                        }
                    }
                    float basePart = s.DirectDamage + s.RatioChainDamage;
                    float indepPart = s.IndependentProcDamage;
                    float rCd;
                    if (kv.Key == SkillSlotIds.BasicAttack)
                    {
                        float curCrit = ColdStartSolver.BasicAttackCritMultiplier(projectedStats.Current.critChance, projectedStats.Current.critAmp);
                        float nextCrit = ColdStartSolver.BasicAttackCritMultiplier(projectedStats.Next.critChance, projectedStats.Next.critAmp);
                        if (curCrit > 0.0001f)
                        {
                            rStat *= nextCrit / curCrit;
                        }
                        rCd = (projectedStats.Current.attackSpeedMultiplier > 0.0001f && projectedStats.Next.attackSpeedMultiplier > 0.0001f)
                            ? (projectedStats.Next.attackSpeedMultiplier / projectedStats.Current.attackSpeedMultiplier)
                            : 1f;
                    }
                    else
                    {
                        rCd = kv.Key != SkillSlotIds.R ? hasteCdRatio : 1f;
                    }
                    float gain = basePart * (rStat * rCd - 1f) + indepPart * (rCd - 1f);
                    statGainAll += gain;
                    if (kv.Key == boundSlot) boundSlotGain += gain;
                    samples += s.TotalHits;
                }
                if (Math.Abs(statGainAll) > 0.001f)
                {
                    totalGainDamage += statGainAll;
                    anySignal = true;
                    report.DetailMetrics.Add(MetricChange.Create(
                        Loc.T("属性变化折算输出", "Stat-driven output shift"),
                        MetricKind.Damage,
                        epoch.TotalBuildDamage,
                        epoch.TotalBuildDamage + statGainAll));
                }
            }

            // 2. Cooldown gem factor rebase on bound slot.
            if (boundStats != null && boundSlotCanCdr
                && oldGemCdFactor.HasValue && newGemCdFactor.HasValue
                && oldGemCdFactor.Value > 0.0001f && newGemCdFactor.Value > 0.0001f
                && Math.Abs(newGemCdFactor.Value - oldGemCdFactor.Value) > 0.0001f)
            {
                float rCd = oldGemCdFactor.Value / newGemCdFactor.Value;
                float gain = boundStats.TotalDamage * (rCd - 1f);
                totalGainDamage += gain;
                boundSlotGain += gain;
                samples = Math.Max(samples, boundStats.TotalHits);
                anySignal = true;
                report.DetailMetrics.Add(MetricChange.Create(
                    Loc.T("冷却频率增益", "Cooldown cadence gain"),
                    MetricKind.Percent,
                    1f,
                    rCd));
            }

            // 3. Observed modifier counterfactual scaling (preserves actual uptime/stacks/distribution!).
            if (gemStats != null && gemStats.AffectedHits > 0
                && curModValue.HasValue && nextModValue.HasValue
                && Math.Abs(nextModValue.Value - curModValue.Value) > 0.0001f)
            {
                float curFactor = isReductionMod ? Math.Max(0.0001f, 1f - curModValue.Value) : (1f + curModValue.Value);
                float nextFactor = isReductionMod ? Math.Max(0.0001f, 1f - nextModValue.Value) : (1f + nextModValue.Value);
                if (curFactor > 0.0001f)
                {
                    float rMod = nextFactor / curFactor;
                    float gain = gemStats.AffectedHitDamage * (rMod - 1f);
                    totalGainDamage += gain;
                    boundSlotGain += gain;
                    samples = Math.Max(samples, gemStats.AffectedHits);
                    anySignal = true;
                    report.DetailMetrics.Add(MetricChange.Create(
                        Loc.T("命中乘区变化", "Hit multiplier shift"),
                        MetricKind.Number,
                        gemStats.GeometricMeanMultiplier,
                        gemStats.GeometricMeanMultiplier * rMod));
                }
            }

            // 4. Direct proc damage scaling.
            if (gemStats != null && (gemStats.DirectProcDamage + gemStats.DirectProcChainDamage) > 0.001f
                && curProcValue.HasValue && nextProcValue.HasValue
                && curProcValue.Value > 0.0001f
                && Math.Abs(nextProcValue.Value - curProcValue.Value) > 0.0001f)
            {
                float rProc = nextProcValue.Value / curProcValue.Value;
                float procTotal = gemStats.DirectProcDamage + gemStats.DirectProcChainDamage;
                float gain = procTotal * (rProc - 1f);
                totalGainDamage += gain;
                boundSlotGain += gain;
                samples = Math.Max(samples, gemStats.ProcHits);
                anySignal = true;
                report.DetailMetrics.Add(MetricChange.Create(
                    Loc.T("精粹直伤触发变化", "Essence proc damage"),
                    MetricKind.Damage,
                    procTotal,
                    procTotal * rProc));
            }

            // 5. Observed heal / shield scaling.
            if (gemStats != null && gemStats.EffectiveHealing > 0.001f
                && curHealValue.HasValue && nextHealValue.HasValue
                && curHealValue.Value > 0.0001f)
            {
                float rHeal = nextHealValue.Value / curHealValue.Value;
                anySignal = true;
                report.PrimaryMetrics.Add(MetricChange.Create(
                    Loc.T("实测有效治疗变化", "Effective healing shift"),
                    MetricKind.Heal,
                    gemStats.EffectiveHealing,
                    gemStats.EffectiveHealing * rHeal));
            }
            if (gemStats != null && gemStats.ShieldGranted > 0.001f
                && curShieldValue.HasValue && nextShieldValue.HasValue
                && curShieldValue.Value > 0.0001f)
            {
                float rShield = nextShieldValue.Value / curShieldValue.Value;
                anySignal = true;
                report.PrimaryMetrics.Add(MetricChange.Create(
                    Loc.T("实测护盾授予变化", "Shield granted shift"),
                    MetricKind.Shield,
                    gemStats.ShieldGranted,
                    gemStats.ShieldGranted * rShield));
            }

            if (!anySignal)
            {
                return null;
            }

            report.SampleCount = samples > 0 ? samples : (boundStats != null ? boundStats.TotalHits : 0);
            report.WholeBuildDpsPercent = totalGainDamage / epoch.TotalBuildDamage * 100f;
            if (boundStats != null && boundStats.TotalDamage > 0.001f)
            {
                report.SlotOutputPercent = boundSlotGain / boundStats.TotalDamage * 100f;
            }
            if (epoch.ActiveCombatSeconds >= 1f)
            {
                float curDps = epoch.TotalBuildDamage / epoch.ActiveCombatSeconds;
                float nextDps = (epoch.TotalBuildDamage + totalGainDamage) / epoch.ActiveCombatSeconds;
                report.CycleDpsChange = MetricChange.Create(
                    Loc.T("整套实测 DPS", "Build DPS"),
                    MetricKind.Dps,
                    curDps,
                    nextDps);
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
            bool hasCdChange = canReceiveCdr && curCooldown > 0.01f && nextCooldown > 0.01f
                && Math.Abs(nextCooldown - curCooldown) > 0.005f;
            if (hasCdChange)
            {
                cdRatio = curCooldown / nextCooldown;
            }
            if (!hasDmgRatio && !hasCdChange)
            {
                return null;
            }

            float basePart = slotStats.DirectDamage + slotStats.RatioChainDamage;
            float indepPart = slotStats.IndependentProcDamage;
            float slotTotal = basePart + indepPart;
            float slotGain = basePart * (dmgRatio * cdRatio - 1f) + indepPart * (cdRatio - 1f);

            ImpactReport report = new ImpactReport();
            report.HeaderTitle = title;
            report.Mode = PredictionMode.TelemetryCalibrated;
            report.SampleCount = slotStats.TotalHits;
            report.IsUpgrade = true;
            report.SlotOutputPercent = slotGain / slotTotal * 100f;
            report.WholeBuildDpsPercent = slotGain / epoch.TotalBuildDamage * 100f;

            if (slotStats.DirectHits > 0 && hasDmgRatio && Math.Abs(dmgRatio - 1f) > 0.0001f)
            {
                float avgHit = slotStats.AverageDirectHit;
                report.PrimaryHit = MetricChange.Create(
                    Loc.T("实测均伤（单次直伤）", "Observed avg hit"),
                    MetricKind.Damage,
                    avgHit,
                    avgHit * dmgRatio);
            }
            if (hasCdChange)
            {
                report.CooldownChange = MetricChange.Create(
                    Loc.T("冷却时间", "Cooldown"),
                    MetricKind.Cooldown,
                    curCooldown,
                    nextCooldown);
            }
            if (epoch.ActiveCombatSeconds >= 1f)
            {
                float curDps = epoch.TotalBuildDamage / epoch.ActiveCombatSeconds;
                float nextDps = (epoch.TotalBuildDamage + slotGain) / epoch.ActiveCombatSeconds;
                report.CycleDpsChange = MetricChange.Create(
                    Loc.T("整套实测 DPS", "Build DPS"),
                    MetricKind.Dps,
                    curDps,
                    nextDps);
            }

            report.DetailMetrics.Add(MetricChange.Create(
                Loc.T("本槽直伤", "Slot direct"),
                MetricKind.Damage,
                slotStats.DirectDamage,
                slotStats.DirectDamage * dmgRatio * cdRatio));
            if (slotStats.RatioChainDamage > 0.01f)
            {
                report.DetailMetrics.Add(MetricChange.Create(
                    Loc.T("源伤派生连锁", "Ratio-chain procs"),
                    MetricKind.Damage,
                    slotStats.RatioChainDamage,
                    slotStats.RatioChainDamage * dmgRatio * cdRatio));
            }
            if (slotStats.IndependentProcDamage > 0.01f)
            {
                report.DetailMetrics.Add(MetricChange.Create(
                    Loc.T("独立触发精粹", "Independent procs"),
                    MetricKind.Damage,
                    slotStats.IndependentProcDamage,
                    slotStats.IndependentProcDamage * cdRatio));
            }
            report.Notes.Add(Loc.T(
                "已基于当前配装实战因果图推演（含全部星辰、暴击、护甲与精粹连锁）。",
                "Calibrated from this loadout's live causal graph (Stars, crits, armor & essence chains included)."));
            return report;
        }
    }
}
