using System;
using System.Collections.Generic;
using System.Globalization;

namespace ShapeOfDreamsDreamPact.Core
{
    /// <summary>
    /// Pure-C# Stat Formula Auditor (AC-E01, AC-E02, AC-E03, AC-E05 invuln check).
    /// Replicates EntityStatus.CalculateStats + all 6 IL-verified Dew.Contents.dll finalStatsProcessors:
    ///   Priority 0   : Se_Star_Vesper_D_ConvertAPToAD, Se_Star_Yubar_D_ConvertADToAP
    ///   Priority 10  : Se_D_TheKillingFlow
    ///   Priority 11  : Se_R_AnnihilationStance
    ///   Priority 100 : Gem_L_Supersymmetry (MaxHP = 1)
    ///   Priority 101 : Se_Star_Cetus_D_AdApUpByBonusHp
    /// Explicitly exempts Loop 2+ infinite scaling (Predation, Divine Faith, Chaos, Excess Crit >100%).
    /// </summary>
    public static class StatAuditCalculator
    {
        public const float PrefabEpsilon = 0.05f;
        public const float ResidualRelTolerance = 0.05f;
        public const float ResidualAbsTolerance = 5.0f;
        public const int RequiredConsecutiveResidualTicks = 3;

        public static PureFinalStats ComputeExpectedFinalStats(
            PureBaseStats baseS,
            PureBonusStats scale,
            PureBonusStats bonus,
            int heroLevel,
            StatProcessorFlags proc)
        {
            if (proc == null) proc = new StatProcessorFlags();
            int lvlScale = Math.Max(0, heroLevel - 1);

            PureFinalStats s = new PureFinalStats();
            s.AttackDamage = baseS.AttackDamage;
            s.AbilityPower = baseS.AbilityPower;
            s.MaxHealth = baseS.MaxHealth;
            s.MaxMana = baseS.MaxMana;
            s.HealthRegen = baseS.HealthRegen;
            s.ManaRegen = baseS.ManaRegen;
            s.AttackSpeedMultiplier = 1f;
            s.CritAmp = baseS.CritAmp;
            s.CritChance = baseS.CritChance;
            s.Tenacity = baseS.Tenacity;
            s.AbilityHaste = baseS.AbilityHaste;
            s.MovementSpeedMultiplier = 1f;
            s.FireEffectAmp = baseS.FireEffectAmp;
            s.ColdEffectAmp = baseS.ColdEffectAmp;
            s.LightEffectAmp = baseS.LightEffectAmp;
            s.DarkEffectAmp = baseS.DarkEffectAmp;
            s.Armor = baseS.Armor;

            // Level scaling phase
            s.AttackDamage = (s.AttackDamage + scale.AttackDamageFlat * lvlScale) * (1f + scale.AttackDamagePercentage / 100f * lvlScale);
            s.AbilityPower = (s.AbilityPower + scale.AbilityPowerFlat * lvlScale) * (1f + scale.AbilityPowerPercentage / 100f * lvlScale);
            s.MaxHealth = (s.MaxHealth + scale.MaxHealthFlat * lvlScale) * (1f + scale.MaxHealthPercentage / 100f * lvlScale);
            s.MaxHealthWithoutBonus = s.MaxHealth;
            s.MaxMana = (s.MaxMana + scale.MaxManaFlat * lvlScale) * (1f + scale.MaxManaPercentage / 100f * lvlScale);
            s.HealthRegen = (s.HealthRegen + scale.HealthRegenFlat * lvlScale) * (1f + scale.HealthRegenPercentage / 100f * lvlScale);
            s.ManaRegen = (s.ManaRegen + scale.ManaRegenFlat * lvlScale) * (1f + scale.ManaRegenPercentage / 100f * lvlScale);
            s.AttackSpeedMultiplier += scale.AttackSpeedPercentage * lvlScale / 100f;
            s.CritAmp = (s.CritAmp + scale.CritAmpFlat * lvlScale) * (1f + scale.CritAmpPercentage / 100f * lvlScale);
            s.CritChance = (s.CritChance + scale.CritChanceFlat * lvlScale) * (1f + scale.CritChancePercentage / 100f * lvlScale);
            s.Tenacity = (s.Tenacity + scale.TenacityFlat * lvlScale) * (1f + scale.TenacityPercentage / 100f * lvlScale);
            s.AbilityHaste = (s.AbilityHaste + scale.AbilityHasteFlat * lvlScale) * (1f + scale.AbilityHastePercentage / 100f * lvlScale);
            s.MovementSpeedMultiplier += scale.MovementSpeedPercentage * lvlScale / 100f;
            s.FireEffectAmp += scale.FireEffectAmpFlat * lvlScale;
            s.ColdEffectAmp += scale.ColdEffectAmpFlat * lvlScale;
            s.LightEffectAmp += scale.LightEffectAmpFlat * lvlScale;
            s.DarkEffectAmp += scale.DarkEffectAmpFlat * lvlScale;
            s.Armor = (s.Armor + scale.ArmorFlat * lvlScale) * (1f + scale.ArmorPercentage / 100f * lvlScale);

            // Bonus stats phase
            s.AttackDamage = (s.AttackDamage + bonus.AttackDamageFlat) * (1f + bonus.AttackDamagePercentage / 100f);
            s.AbilityPower = (s.AbilityPower + bonus.AbilityPowerFlat) * (1f + bonus.AbilityPowerPercentage / 100f);
            s.MaxHealth = (s.MaxHealth + bonus.MaxHealthFlat) * (1f + bonus.MaxHealthPercentage / 100f);
            s.MaxMana = (s.MaxMana + bonus.MaxManaFlat) * (1f + bonus.MaxManaPercentage / 100f);
            s.HealthRegen = (s.HealthRegen + bonus.HealthRegenFlat) * (1f + bonus.HealthRegenPercentage / 100f);
            s.ManaRegen = (s.ManaRegen + bonus.ManaRegenFlat) * (1f + bonus.ManaRegenPercentage / 100f);
            s.AttackSpeedMultiplier += bonus.AttackSpeedPercentage / 100f;
            s.CritAmp = (s.CritAmp + bonus.CritAmpFlat) * (1f + bonus.CritAmpPercentage / 100f);
            s.CritChance = (s.CritChance + bonus.CritChanceFlat) * (1f + bonus.CritChancePercentage / 100f);
            s.Tenacity = (s.Tenacity + bonus.TenacityFlat) * (1f + bonus.TenacityPercentage / 100f);
            s.AbilityHaste = (s.AbilityHaste + bonus.AbilityHasteFlat) * (1f + bonus.AbilityHastePercentage / 100f);
            s.MovementSpeedMultiplier += bonus.MovementSpeedPercentage / 100f;
            s.FireEffectAmp += bonus.FireEffectAmpFlat;
            s.ColdEffectAmp += bonus.ColdEffectAmpFlat;
            s.LightEffectAmp += bonus.LightEffectAmpFlat;
            s.DarkEffectAmp += bonus.DarkEffectAmpFlat;
            s.Armor = (s.Armor + bonus.ArmorFlat) * (1f + bonus.ArmorPercentage / 100f);

            // Status effect speed/haste/armor phase
            if (proc.HasRoot)
            {
                s.MovementSpeedMultiplier = 0f;
            }
            else
            {
                s.MovementSpeedMultiplier *= (1f + proc.TotalSpeed / 100f);
                s.MovementSpeedMultiplier *= (1f - proc.TotalSlow / 100f);
                s.MovementSpeedMultiplier = SafeNonNegative(s.MovementSpeedMultiplier, 1f);
            }

            s.AttackSpeedMultiplier += proc.TotalHaste / 100f;
            s.AttackSpeedMultiplier *= (1f - proc.TotalCripple / 100f);
            s.AttackSpeedMultiplier = SafeNonNegative(s.AttackSpeedMultiplier, 1f);

            s.Armor += proc.TotalArmorFromStatusEffects;
            s.AbilityPower = Math.Max(1f, s.AbilityPower);
            s.AttackDamage = Math.Max(1f, s.AttackDamage);
            s.MaxHealth = Math.Max(1f, s.MaxHealth);
            s.HealthRegen = Math.Max(0f, s.HealthRegen);

            // Priority 0: Vesper AP->AD and Yubar AD->AP
            if (proc.HasVesperApToAd)
            {
                s.AttackDamage += s.AbilityPower * proc.VesperRatio * (1f + bonus.AttackDamagePercentage * 0.01f);
            }
            if (proc.HasYubarAdToAp)
            {
                s.AbilityPower += s.AttackDamage * proc.YubarRatio * (1f + bonus.AbilityPowerPercentage * 0.01f);
            }

            // Priority 10: Se_D_TheKillingFlow
            if (proc.HasKillingFlow && s.AttackSpeedMultiplier > 1f)
            {
                float extraPct = (s.AttackSpeedMultiplier - 1f) * 100f;
                s.AttackSpeedMultiplier = 1f;
                float gainedAd = extraPct * proc.KillingFlowRatio;
                s.AttackDamage += gainedAd * (1f + bonus.AttackDamagePercentage * 0.01f);
            }

            // Priority 11: Se_R_AnnihilationStance
            if (proc.HasAnnihilationStance)
            {
                s.AttackSpeedMultiplier += proc.AnnihilationAtkSpdPct * 0.01f;
            }

            // Priority 100: Gem_L_Supersymmetry
            if (proc.HasSupersymmetry)
            {
                s.MaxHealth = 1f;
            }

            // Priority 101: Se_Star_Cetus_D_AdApUpByBonusHp
            if (proc.HasCetusBonusHp)
            {
                float bonusHpGain = Math.Max(0f, s.MaxHealth - s.MaxHealthWithoutBonus) * proc.CetusAmp;
                s.AbilityPower += bonusHpGain * (1f + bonus.AbilityPowerPercentage * 0.01f);
                s.AttackDamage += bonusHpGain * (1f + bonus.AttackDamagePercentage * 0.01f);
            }

            return s;
        }

        public static List<AnomalyRecord> Evaluate(
            StatAuditInput input,
            PlayerAuditState state,
            HostModCompatibilityProfile compat,
            double nowSeconds)
        {
            List<AnomalyRecord> anomalies = new List<AnomalyRecord>();
            if (input == null) return anomalies;

            PureFinalStats expected = ComputeExpectedFinalStats(
                input.LiveBase,
                input.LiveScaling,
                input.LiveBonus,
                input.HeroLevel,
                input.Processors);

            if (state != null)
            {
                state.LastExpectedStats = expected;
                state.LastActualStats = input.LiveFinal;
            }

            bool relaxStats = compat != null && compat.ShouldDowngradeStatEnforcement();

            // AC-E01: Prefab baseStats & scalingStats integrity check (Tier 1 Deterministic)
            if (input.HasPrefabBaseline && !relaxStats)
            {
                string diff = FindPrefabTamperDetail(input.PrefabBase, input.LiveBase, input.PrefabScaling, input.LiveScaling);
                if (!string.IsNullOrEmpty(diff))
                {
                    anomalies.Add(Make(
                        "AC-E01",
                        EvidenceTier.Tier1Deterministic,
                        input,
                        nowSeconds,
                        "角色基础/成长面板被篡改（与原版模板不一致）",
                        "Hero baseStats or scalingStats tampered vs unmodified prefab",
                        diff));
                }
            }

            // AC-E02: FinalStats deterministic formula residual check (Tier 2, 3 consecutive ticks)
            string residualDetail = FindFinalStatsResidualDetail(expected, input.LiveFinal);
            if (!string.IsNullOrEmpty(residualDetail))
            {
                int streak = 1;
                if (state != null)
                {
                    state.ConsecutiveFinalStatMismatches++;
                    streak = state.ConsecutiveFinalStatMismatches;
                }
                if (streak >= RequiredConsecutiveResidualTicks)
                {
                    anomalies.Add(Make(
                        "AC-E02",
                        relaxStats ? EvidenceTier.Tier3HeuristicAdvisory : EvidenceTier.Tier2CausalMismatch,
                        input,
                        nowSeconds,
                        "最终属性与原版结算公式存在持续偏差",
                        "Live FinalStats diverge from deterministic vanilla formula across 3 ticks",
                        residualDetail));
                }
            }
            else if (state != null)
            {
                state.ConsecutiveFinalStatMismatches = 0;
            }

            // AC-E03: Zone 0 Room 0 spawn-time extreme outlier (Tier 3 Advisory ONLY — NEVER caps Loop 1+!)
            bool isZone0Fresh = input.ZoneIndex == 0
                && input.LoopIndex == 0
                && input.ClearedCombatRooms == 0
                && input.ElapsedGameTime < 60f
                && !input.IsContinueSave;

            if (isZone0Fresh)
            {
                if (input.LiveBonus.AttackDamageFlat > 300f
                    || input.LiveBonus.AbilityPowerFlat > 300f
                    || input.LiveBonus.MaxHealthFlat > 3000f
                    || input.LiveBonus.ArmorFlat > 300f
                    || input.LiveBonus.CritChanceFlat > 1.5f)
                {
                    anomalies.Add(Make(
                        "AC-E03",
                        EvidenceTier.Tier3HeuristicAdvisory,
                        input,
                        nowSeconds,
                        "开局首房额外属性异常偏高（参考）",
                        "Extreme starting bonusStats on Zone 0 Room 0 (advisory)",
                        string.Format(CultureInfo.InvariantCulture,
                            "AD+{0:0.#} AP+{1:0.#} HP+{2:0.#} Armor+{3:0.#} Crit+{4:0.##}",
                            input.LiveBonus.AttackDamageFlat,
                            input.LiveBonus.AbilityPowerFlat,
                            input.LiveBonus.MaxHealthFlat,
                            input.LiveBonus.ArmorFlat,
                            input.LiveBonus.CritChanceFlat)));
                }

                if (input.Gold > 50000 || input.DreamDust > 10000 || input.PlatinumCoin > 20)
                {
                    anomalies.Add(Make(
                        "AC-E04",
                        EvidenceTier.Tier3HeuristicAdvisory,
                        input,
                        nowSeconds,
                        "开局首房货币数量异常偏高（参考）",
                        "Extreme starting currency on Zone 0 Room 0 (advisory)",
                        string.Format(CultureInfo.InvariantCulture,
                            "Gold={0} Dust={1} Plat={2}",
                            input.Gold,
                            input.DreamDust,
                            input.PlatinumCoin)));
                }
            }

            // AC-E05: Unattributed infinite invulnerability / ConsoleInvul on Hero (Tier 1)
            if (input.HasInfiniteUnattributedInvuln)
            {
                anomalies.Add(Make(
                    "AC-E05",
                    EvidenceTier.Tier1Deterministic,
                    input,
                    nowSeconds,
                    "检测到异常永久无敌状态",
                    "Unattributed permanent Invulnerability effect active on Hero",
                    "Effect=" + (string.IsNullOrEmpty(input.InvulnSourceId) ? "InfiniteInvuln" : input.InvulnSourceId)));
            }

            return anomalies;
        }

        private static string FindPrefabTamperDetail(
            PureBaseStats pb, PureBaseStats lb,
            PureBonusStats ps, PureBonusStats ls)
        {
            if (DiffExceeds(pb.AttackDamage, lb.AttackDamage, PrefabEpsilon))
                return FmtDiff("base.AD", pb.AttackDamage, lb.AttackDamage);
            if (DiffExceeds(pb.AbilityPower, lb.AbilityPower, PrefabEpsilon))
                return FmtDiff("base.AP", pb.AbilityPower, lb.AbilityPower);
            if (DiffExceeds(pb.MaxHealth, lb.MaxHealth, PrefabEpsilon))
                return FmtDiff("base.MaxHP", pb.MaxHealth, lb.MaxHealth);
            if (DiffExceeds(pb.Armor, lb.Armor, PrefabEpsilon))
                return FmtDiff("base.Armor", pb.Armor, lb.Armor);
            if (DiffExceeds(pb.CritChance, lb.CritChance, 0.005f))
                return FmtDiff("base.Crit", pb.CritChance, lb.CritChance);
            if (DiffExceeds(pb.CritAmp, lb.CritAmp, 0.01f))
                return FmtDiff("base.CritAmp", pb.CritAmp, lb.CritAmp);
            if (DiffExceeds(pb.AbilityHaste, lb.AbilityHaste, PrefabEpsilon))
                return FmtDiff("base.Haste", pb.AbilityHaste, lb.AbilityHaste);

            if (DiffExceeds(ps.AttackDamageFlat, ls.AttackDamageFlat, PrefabEpsilon))
                return FmtDiff("scale.AD", ps.AttackDamageFlat, ls.AttackDamageFlat);
            if (DiffExceeds(ps.AbilityPowerFlat, ls.AbilityPowerFlat, PrefabEpsilon))
                return FmtDiff("scale.AP", ps.AbilityPowerFlat, ls.AbilityPowerFlat);
            if (DiffExceeds(ps.MaxHealthFlat, ls.MaxHealthFlat, PrefabEpsilon))
                return FmtDiff("scale.MaxHP", ps.MaxHealthFlat, ls.MaxHealthFlat);
            if (DiffExceeds(ps.ArmorFlat, ls.ArmorFlat, PrefabEpsilon))
                return FmtDiff("scale.Armor", ps.ArmorFlat, ls.ArmorFlat);
            return string.Empty;
        }

        private static string FindFinalStatsResidualDetail(PureFinalStats exp, PureFinalStats act)
        {
            if (ResidualExceeds(exp.AttackDamage, act.AttackDamage))
                return FmtDiff("final.AD", exp.AttackDamage, act.AttackDamage);
            if (ResidualExceeds(exp.AbilityPower, act.AbilityPower))
                return FmtDiff("final.AP", exp.AbilityPower, act.AbilityPower);
            if (ResidualExceeds(exp.MaxHealth, act.MaxHealth))
                return FmtDiff("final.MaxHP", exp.MaxHealth, act.MaxHealth);
            if (ResidualExceeds(exp.Armor, act.Armor))
                return FmtDiff("final.Armor", exp.Armor, act.Armor);
            if (ResidualExceedsSmall(exp.CritChance, act.CritChance, 0.05f, 0.05f))
                return FmtDiff("final.CritChance", exp.CritChance, act.CritChance);
            if (ResidualExceedsSmall(exp.AttackSpeedMultiplier, act.AttackSpeedMultiplier, 0.08f, 0.15f))
                return FmtDiff("final.AtkSpd", exp.AttackSpeedMultiplier, act.AttackSpeedMultiplier);
            if (ResidualExceedsSmall(exp.MovementSpeedMultiplier, act.MovementSpeedMultiplier, 0.08f, 0.15f))
                return FmtDiff("final.MoveSpd", exp.MovementSpeedMultiplier, act.MovementSpeedMultiplier);
            return string.Empty;
        }

        private static bool DiffExceeds(float expected, float actual, float eps)
        {
            if (float.IsNaN(actual) || float.IsInfinity(actual)) return true;
            return Math.Abs(actual - expected) > eps;
        }

        private static bool ResidualExceeds(float expected, float actual)
        {
            if (float.IsNaN(actual) || float.IsInfinity(actual)) return true;
            float diff = Math.Abs(actual - expected);
            float tol = Math.Max(ResidualAbsTolerance, Math.Abs(expected) * ResidualRelTolerance);
            return diff > tol;
        }

        private static bool ResidualExceedsSmall(float expected, float actual, float relTol, float absTol)
        {
            if (float.IsNaN(actual) || float.IsInfinity(actual)) return true;
            float diff = Math.Abs(actual - expected);
            float tol = Math.Max(absTol, Math.Abs(expected) * relTol);
            return diff > tol;
        }

        private static float SafeNonNegative(float val, float fallback)
        {
            if (float.IsNaN(val) || float.IsInfinity(val)) return fallback;
            return val < 0f ? 0f : val;
        }

        private static string FmtDiff(string label, float exp, float act)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} exp={1:0.##} act={2:0.##}", label, exp, act);
        }

        private static AnomalyRecord Make(
            string ruleId,
            EvidenceTier tier,
            StatAuditInput input,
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
