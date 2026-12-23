using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    public struct ProjectedStats
    {
        public FinalStats Current;
        public FinalStats Next;
        public float CurrentBonusHealth;
        public float NextBonusHealth;
        public bool HasAnyStatChange;
    }

    /// <summary>
    /// Client-safe, zero-side-effect stat projector replicating EntityStatus.CalculateStats
    /// and all 6 Dew.Contents.dll finalStatsProcessors in exact priority order without
    /// ever invoking live server processors or dirtying Mirror SyncVars.
    /// </summary>
    internal static class NativeStatProjector
    {
        private static readonly FieldInfo VesperRatioField =
            typeof(Se_Star_Vesper_D_ConvertAPToAD).GetField("ratio", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo YubarRatioField =
            typeof(Se_Star_Yubar_D_ConvertADToAP).GetField("ratio", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo KillingFlowRatioField =
            typeof(Se_D_TheKillingFlow).GetField("atkSpdPercentageToAdRatio", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo AnnihilationAtkSpdField =
            typeof(Se_R_AnnihilationStance).GetField("atkSpdPercentage", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo CetusAmpField =
            typeof(Se_Star_Cetus_D_AdApUpByBonusHp).GetField("ampValue", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        public static ProjectedStats Project(Hero hero, BonusStats delta)
        {
            ProjectedStats result = new ProjectedStats();
            if (hero == null || hero.Status == null) return result;

            EntityStatus status = hero.Status;
            result.Current = status.finalStats;
            result.CurrentBonusHealth = GetEffectiveBonusHealth(status, result.Current);

            if (IsZeroDelta(delta))
            {
                result.Next = result.Current;
                result.NextBonusHealth = result.CurrentBonusHealth;
                return result;
            }

            // Compute pure managed baselines with identical read-only processor replicas
            // so clients (where status.finalStatsProcessors is empty) and servers produce
            // exact incremental deltas with zero SyncVar mutation and zero phantom jumps.
            bool hasSupersymmetry;
            FinalStats simCurrent = ComputeFinalStatsPure(hero, status, default(BonusStats), out hasSupersymmetry);
            bool hasSupersymmetryNext;
            FinalStats simNext = ComputeFinalStatsPure(hero, status, delta, out hasSupersymmetryNext);

            result.Next = ApplySimulatedDelta(result.Current, simCurrent, simNext, hasSupersymmetry || hasSupersymmetryNext);
            result.NextBonusHealth = CalculateBonusHealth(result.Next.maxHealth, result.Next.maxHealthWithoutBonus, status.bonusStats + delta);
            result.HasAnyStatChange = HasDifference(result.Current, result.Next)
                || Math.Abs(result.NextBonusHealth - result.CurrentBonusHealth) > 0.05f;
            return result;
        }

        public static BonusStats ComputeGemStatDelta(Gem gem, Entity owner, int curQ, int nextQ, PlayerEpochSnapshot epoch)
        {
            BonusStats delta = new BonusStats();
            if (gem == null || curQ == nextQ) return delta;

            string key = gem.GetType().Name;
            EntityStatus status = owner != null ? owner.Status : null;
            FinalStats stats = status != null ? status.finalStats : default(FinalStats);
            float bonusHp = GetEffectiveBonusHealth(status, stats);
            int curLvl = Math.Max(1, curQ) + 1;
            int nextLvl = Math.Max(1, nextQ) + 1;

            if (key == "Gem_L_Perfect")
            {
                float d;
                if (TryDiff(gem, "adAmount", curLvl, nextLvl, stats, bonusHp, out d)) delta.attackDamageFlat += d;
                if (TryDiff(gem, "apAmount", curLvl, nextLvl, stats, bonusHp, out d)) delta.abilityPowerFlat += d;
                if (TryDiff(gem, "healthAmount", curLvl, nextLvl, stats, bonusHp, out d)) delta.maxHealthFlat += d;
                if (TryDiff(gem, "attackSpeedAmount", curLvl, nextLvl, stats, bonusHp, out d)) delta.attackSpeedPercentage += d;
                if (TryDiff(gem, "criticalChanceAmount", curLvl, nextLvl, stats, bonusHp, out d)) delta.critChanceFlat += d;
                if (TryDiff(gem, "skillHasteAmount", curLvl, nextLvl, stats, bonusHp, out d)) delta.abilityHasteFlat += d;
            }
            else if (key == "Gem_E_Might")
            {
                float d;
                if (TryDiff(gem, "healthBonus", curLvl, nextLvl, stats, bonusHp, out d)) delta.maxHealthFlat += d;
            }
            else if (key == "Gem_C_Sulfur")
            {
                float d;
                if (TryDiff(gem, "fireAmpBonus", curLvl, nextLvl, stats, bonusHp, out d)) delta.fireEffectAmpFlat += d;
            }
            else if (key == "Gem_E_Domination")
            {
                // A2: Raising critAmpMaxValue unlocks extra critAmpFlat when at/near cap (IL verified).
                float max0, max1;
                if (NativeExpressionEvaluator.TryReadField(gem, null, "critAmpMaxValue", curLvl, stats, bonusHp, out max0)
                    && NativeExpressionEvaluator.TryReadField(gem, null, "critAmpMaxValue", nextLvl, stats, bonusHp, out max1)
                    && max1 > max0 + 0.0001f)
                {
                    float gained = ReadGemRuntimeValue(epoch, gem, "critAmp", -1f);
                    if (gained < 0f)
                    {
                        object raw = NativeExpressionEvaluator.ReadFieldPath(gem, "gainedCritAmp");
                        if (raw is float) gained = (float)raw;
                        else if (gem.numberDisplay.HasValue) gained = gem.numberDisplay.Value * 0.01f;
                    }
                    if (gained >= max0 - 0.015f)
                    {
                        delta.critAmpFlat += (max1 - max0);
                    }
                }
            }
            else if (key == "Gem_L_DivineFaith")
            {
                // A2: Raising maxStacks unlocks extra maxHealthFlat = maxHealthPerStack * deltaCap when at/near cap (IL verified).
                float hpPerStack, max0, max1;
                if (NativeExpressionEvaluator.TryReadField(gem, null, "maxHealthPerStack", curLvl, stats, bonusHp, out hpPerStack)
                    && hpPerStack > 0f
                    && NativeExpressionEvaluator.TryReadField(gem, null, "maxStacks", curLvl, stats, bonusHp, out max0)
                    && NativeExpressionEvaluator.TryReadField(gem, null, "maxStacks", nextLvl, stats, bonusHp, out max1)
                    && max1 > max0 + 0.5f)
                {
                    float stacks = ReadGemRuntimeValue(epoch, gem, "stack", -1f);
                    if (stacks < 0f)
                    {
                        object raw = NativeExpressionEvaluator.ReadFieldPath(gem, "currentStack");
                        if (raw is int) stacks = (int)raw;
                        else if (raw is float) stacks = (float)raw;
                        else if (gem.numberDisplay.HasValue) stacks = gem.numberDisplay.Value;
                    }
                    if (stacks >= max0 - 0.5f)
                    {
                        delta.maxHealthFlat += hpPerStack * (max1 - max0);
                    }
                }
            }
            return delta;
        }

        /// <summary>
        /// A2: Computes the full permanent global BonusStats gained by equipping an unequipped ground/shop essence
        /// at the given quality (IL-verified against Dew.Contents.dll OnEquipGem implementations).
        /// </summary>
        public static BonusStats ComputeGemEquipStatDelta(Gem gem, Hero hero, int effectiveQ, PlayerEpochSnapshot epoch)
        {
            BonusStats delta = new BonusStats();
            if (gem == null) return delta;

            string key = gem.GetType().Name;
            EntityStatus status = hero != null ? hero.Status : null;
            FinalStats stats = status != null ? status.finalStats : default(FinalStats);
            float bonusHp = GetEffectiveBonusHealth(status, stats);
            int lvl = Math.Max(1, effectiveQ > 0 ? effectiveQ : gem.quality) + 1;

            float v;
            if (key == "Gem_L_Perfect")
            {
                if (NativeExpressionEvaluator.TryReadField(gem, null, "adAmount", lvl, stats, bonusHp, out v)) delta.attackDamageFlat += v;
                if (NativeExpressionEvaluator.TryReadField(gem, null, "apAmount", lvl, stats, bonusHp, out v)) delta.abilityPowerFlat += v;
                if (NativeExpressionEvaluator.TryReadField(gem, null, "healthAmount", lvl, stats, bonusHp, out v)) delta.maxHealthFlat += v;
                if (NativeExpressionEvaluator.TryReadField(gem, null, "attackSpeedAmount", lvl, stats, bonusHp, out v)) delta.attackSpeedPercentage += v;
                if (NativeExpressionEvaluator.TryReadField(gem, null, "criticalChanceAmount", lvl, stats, bonusHp, out v)) delta.critChanceFlat += v;
                if (NativeExpressionEvaluator.TryReadField(gem, null, "skillHasteAmount", lvl, stats, bonusHp, out v)) delta.abilityHasteFlat += v;
            }
            else if (key == "Gem_E_Might")
            {
                if (NativeExpressionEvaluator.TryReadField(gem, null, "healthBonus", lvl, stats, bonusHp, out v)) delta.maxHealthFlat += v;
            }
            else if (key == "Gem_C_Sulfur")
            {
                if (NativeExpressionEvaluator.TryReadField(gem, null, "fireAmpBonus", lvl, stats, bonusHp, out v)) delta.fireEffectAmpFlat += v;
            }
            else if (key == "Gem_E_Domination")
            {
                if (NativeExpressionEvaluator.TryReadField(gem, null, "critChanceBonusAmount", lvl, stats, bonusHp, out v)) delta.critChanceFlat += v;
                if (NativeExpressionEvaluator.TryReadField(gem, null, "critAmpMaxValue", lvl, stats, bonusHp, out v) && v > 0f)
                {
                    // Conservative 50% stacked critAmp estimate for a freshly picked up Domination.
                    delta.critAmpFlat += v * 0.5f;
                }
            }
            else if (key == "Gem_L_DivineFaith")
            {
                float hpPerStack, maxSt;
                if (NativeExpressionEvaluator.TryReadField(gem, null, "maxHealthPerStack", lvl, stats, bonusHp, out hpPerStack)
                    && NativeExpressionEvaluator.TryReadField(gem, null, "maxStacks", lvl, stats, bonusHp, out maxSt)
                    && hpPerStack > 0f && maxSt > 0f)
                {
                    delta.maxHealthFlat += hpPerStack * maxSt * 0.5f;
                }
            }
            else if (key == "Gem_E_OurStory_Completed")
            {
                if (NativeExpressionEvaluator.TryReadField(gem, null, "statPercentage", lvl, stats, bonusHp, out v))
                {
                    delta.attackDamagePercentage += v;
                    delta.abilityPowerPercentage += v;
                }
            }
            else if (key == "Gem_R_Crucible")
            {
                if (NativeExpressionEvaluator.TryReadField(gem, null, "critChanceBonus", lvl, stats, bonusHp, out v))
                {
                    delta.critChanceFlat += v;
                }
            }
            else if (key == "Gem_L_MetalCrystal")
            {
                // IL verified: Gem_L_MetalCrystal::OnEquipGem checks `newOwner is Hero_Bismuth`.
                if (hero is Hero_Bismuth
                    && NativeExpressionEvaluator.TryReadField(gem, null, "healthBonusPercentage", lvl, stats, bonusHp, out v))
                {
                    delta.maxHealthPercentage += v;
                }
            }
            return delta;
        }

        /// <summary>
        /// A2: Exact IL-verified mapping from Shrine_Chaos.UserCode_CmdChoose to hero BonusStats delta.
        /// </summary>
        public static BonusStats MapChaosRewardToBonusStats(ChaosReward reward)
        {
            BonusStats delta = new BonusStats();
            switch (reward.type)
            {
                case ChaosRewardType.MaxHealth:
                    delta.maxHealthFlat += reward.quantity;
                    break;
                case ChaosRewardType.AttackDamage:
                    delta.attackDamageFlat += reward.quantity;
                    break;
                case ChaosRewardType.AttackSpeed:
                    delta.attackSpeedPercentage += reward.quantity;
                    break;
                case ChaosRewardType.AbilityPower:
                    delta.abilityPowerFlat += reward.quantity;
                    break;
                case ChaosRewardType.AbilityHaste:
                    delta.abilityHasteFlat += reward.quantity;
                    break;
                case ChaosRewardType.Armor:
                    delta.armorFlat += reward.quantity;
                    break;
            }
            return delta;
        }

        private static float ReadGemRuntimeValue(PlayerEpochSnapshot epoch, Gem gem, string suffix, float fallback)
        {
            if (epoch == null || epoch.ServerRuntimeValues == null || gem == null) return fallback;
            int slot = gem.skill != null ? (int)gem.skill.skillType : SkillSlotIds.Unknown;
            string key = gem.GetType().Name + "@slot:" + slot + ":" + suffix;
            float val;
            return epoch.ServerRuntimeValues.TryGetValue(key, out val) ? val : fallback;
        }

        /// <summary>
        /// Computes effective bonus health matching EntityStatus.GetBonusHealth(),
        /// preserving flat bonus HP even when Gem_L_Supersymmetry overrides maxHealth to 1.
        /// </summary>
        public static float GetEffectiveBonusHealth(EntityStatus status, FinalStats stats)
        {
            if (status != null)
            {
                try
                {
                    if (Math.Abs(stats.maxHealth - status.finalStats.maxHealth) < 0.5f)
                    {
                        return Math.Max(0f, status.GetBonusHealth());
                    }
                }
                catch
                {
                }
                return CalculateBonusHealth(stats.maxHealth, stats.maxHealthWithoutBonus, status.bonusStats);
            }
            return Math.Max(0f, stats.maxHealth - stats.maxHealthWithoutBonus);
        }

        /// <summary>
        /// Replicates EntityStatus.CalculateTotalBonusStat(maxHealth, maxHealthFlat, maxHealthPercentage).
        /// </summary>
        public static float CalculateBonusHealth(float maxHealth, float maxHealthWithoutBonus, BonusStats bonus)
        {
            float pctFactor = 1f + bonus.maxHealthPercentage * 0.01f;
            if (pctFactor > 0.0001f)
            {
                float val = bonus.maxHealthFlat + maxHealth * (1f - 1f / pctFactor);
                if (!float.IsNaN(val) && !float.IsInfinity(val))
                {
                    return Math.Max(0f, val);
                }
            }
            return Math.Max(0f, maxHealth - maxHealthWithoutBonus);
        }

        public static bool IsZeroDelta(BonusStats d)
        {
            return Math.Abs(d.attackDamageFlat) < 1e-5f
                && Math.Abs(d.attackDamagePercentage) < 1e-5f
                && Math.Abs(d.abilityPowerFlat) < 1e-5f
                && Math.Abs(d.abilityPowerPercentage) < 1e-5f
                && Math.Abs(d.maxHealthFlat) < 1e-5f
                && Math.Abs(d.maxHealthPercentage) < 1e-5f
                && Math.Abs(d.critChanceFlat) < 1e-5f
                && Math.Abs(d.critChancePercentage) < 1e-5f
                && Math.Abs(d.critAmpFlat) < 1e-5f
                && Math.Abs(d.critAmpPercentage) < 1e-5f
                && Math.Abs(d.abilityHasteFlat) < 1e-5f
                && Math.Abs(d.abilityHastePercentage) < 1e-5f
                && Math.Abs(d.armorFlat) < 1e-5f
                && Math.Abs(d.armorPercentage) < 1e-5f
                && Math.Abs(d.movementSpeedPercentage) < 1e-5f
                && Math.Abs(d.attackSpeedPercentage) < 1e-5f
                && Math.Abs(d.fireEffectAmpFlat) < 1e-5f
                && Math.Abs(d.coldEffectAmpFlat) < 1e-5f
                && Math.Abs(d.lightEffectAmpFlat) < 1e-5f
                && Math.Abs(d.darkEffectAmpFlat) < 1e-5f;
        }

        private static bool HasDifference(FinalStats a, FinalStats b)
        {
            return Math.Abs(a.attackDamage - b.attackDamage) > 0.01f
                || Math.Abs(a.abilityPower - b.abilityPower) > 0.01f
                || Math.Abs(a.maxHealth - b.maxHealth) > 0.01f
                || Math.Abs(a.armor - b.armor) > 0.01f
                || Math.Abs(a.critChance - b.critChance) > 0.0001f
                || Math.Abs(a.critAmp - b.critAmp) > 0.0001f
                || Math.Abs(a.abilityHaste - b.abilityHaste) > 0.01f
                || Math.Abs(a.attackSpeedMultiplier - b.attackSpeedMultiplier) > 0.0001f
                || Math.Abs(a.movementSpeedMultiplier - b.movementSpeedMultiplier) > 0.0001f
                || Math.Abs(a.fireEffectAmp - b.fireEffectAmp) > 0.0001f
                || Math.Abs(a.coldEffectAmp - b.coldEffectAmp) > 0.0001f
                || Math.Abs(a.lightEffectAmp - b.lightEffectAmp) > 0.0001f
                || Math.Abs(a.darkEffectAmp - b.darkEffectAmp) > 0.0001f;
        }

        private static bool TryDiff(object obj, string fieldPath, int curLvl, int nextLvl, FinalStats stats, float bonusHp, out float diff)
        {
            diff = 0f;
            float a;
            float b;
            if (!NativeExpressionEvaluator.TryReadField(obj, null, fieldPath, curLvl, stats, bonusHp, out a)) return false;
            if (!NativeExpressionEvaluator.TryReadField(obj, null, fieldPath, nextLvl, stats, bonusHp, out b)) return false;
            diff = b - a;
            return true;
        }

        private static FinalStats ApplySimulatedDelta(FinalStats liveCurrent, FinalStats simCurrent, FinalStats simNext, bool hasSupersymmetry)
        {
            FinalStats next = liveCurrent;
            next.attackDamage = Mathf.Max(1f, liveCurrent.attackDamage + (simNext.attackDamage - simCurrent.attackDamage));
            next.abilityPower = Mathf.Max(1f, liveCurrent.abilityPower + (simNext.abilityPower - simCurrent.abilityPower));
            next.maxHealth = hasSupersymmetry
                ? 1f
                : Mathf.Max(1f, liveCurrent.maxHealth + (simNext.maxHealth - simCurrent.maxHealth));
            next.maxHealthWithoutBonus = liveCurrent.maxHealthWithoutBonus;
            next.maxMana = liveCurrent.maxMana + (simNext.maxMana - simCurrent.maxMana);
            next.healthRegen = Mathf.Max(0f, liveCurrent.healthRegen + (simNext.healthRegen - simCurrent.healthRegen));
            next.manaRegen = liveCurrent.manaRegen + (simNext.manaRegen - simCurrent.manaRegen);
            next.attackSpeedMultiplier = Mathf.Max(0f, liveCurrent.attackSpeedMultiplier + (simNext.attackSpeedMultiplier - simCurrent.attackSpeedMultiplier));
            next.critAmp = liveCurrent.critAmp + (simNext.critAmp - simCurrent.critAmp);
            next.critChance = liveCurrent.critChance + (simNext.critChance - simCurrent.critChance);
            next.tenacity = liveCurrent.tenacity + (simNext.tenacity - simCurrent.tenacity);
            next.abilityHaste = liveCurrent.abilityHaste + (simNext.abilityHaste - simCurrent.abilityHaste);
            next.movementSpeedMultiplier = Mathf.Max(0f, liveCurrent.movementSpeedMultiplier + (simNext.movementSpeedMultiplier - simCurrent.movementSpeedMultiplier));
            next.fireEffectAmp = liveCurrent.fireEffectAmp + (simNext.fireEffectAmp - simCurrent.fireEffectAmp);
            next.coldEffectAmp = liveCurrent.coldEffectAmp + (simNext.coldEffectAmp - simCurrent.coldEffectAmp);
            next.lightEffectAmp = liveCurrent.lightEffectAmp + (simNext.lightEffectAmp - simCurrent.lightEffectAmp);
            next.darkEffectAmp = liveCurrent.darkEffectAmp + (simNext.darkEffectAmp - simCurrent.darkEffectAmp);
            next.armor = liveCurrent.armor + (simNext.armor - simCurrent.armor);
            return next;
        }

        private static FinalStats ComputeFinalStatsPure(
            Hero hero,
            EntityStatus status,
            BonusStats extra,
            out bool hasSupersymmetry)
        {
            hasSupersymmetry = false;
            BaseStats baseS = status.baseStats;
            BonusStats scale = status.scalingStats;
            BonusStats bonus = status.bonusStats + extra;
            int lvlScale = Math.Max(0, status.level - 1);

            FinalStats s = new FinalStats();
            s.attackDamage = baseS.attackDamage;
            s.abilityPower = baseS.abilityPower;
            s.maxHealth = baseS.maxHealth;
            s.maxMana = baseS.maxMana;
            s.healthRegen = baseS.healthRegen;
            s.manaRegen = baseS.manaRegen;
            s.attackSpeedMultiplier = 1f;
            s.critAmp = baseS.critAmp;
            s.critChance = baseS.critChance;
            s.tenacity = baseS.tenacity;
            s.abilityHaste = baseS.abilityHaste;
            s.movementSpeedMultiplier = 1f;
            s.fireEffectAmp = baseS.fireEffectAmp;
            s.coldEffectAmp = baseS.coldEffectAmp;
            s.lightEffectAmp = baseS.lightEffectAmp;
            s.darkEffectAmp = baseS.darkEffectAmp;
            s.armor = baseS.armor;

            s.attackDamage = (s.attackDamage + scale.attackDamageFlat * lvlScale) * (1f + scale.attackDamagePercentage / 100f * lvlScale);
            s.abilityPower = (s.abilityPower + scale.abilityPowerFlat * lvlScale) * (1f + scale.abilityPowerPercentage / 100f * lvlScale);
            s.maxHealth = (s.maxHealth + scale.maxHealthFlat * lvlScale) * (1f + scale.maxHealthPercentage / 100f * lvlScale);
            s.maxHealthWithoutBonus = s.maxHealth;
            s.maxMana = (s.maxMana + scale.maxManaFlat * lvlScale) * (1f + scale.maxManaPercentage / 100f * lvlScale);
            s.healthRegen = (s.healthRegen + scale.healthRegenFlat * lvlScale) * (1f + scale.healthRegenPercentage / 100f * lvlScale);
            s.manaRegen = (s.manaRegen + scale.manaRegenFlat * lvlScale) * (1f + scale.manaRegenPercentage / 100f * lvlScale);
            s.attackSpeedMultiplier += scale.attackSpeedPercentage * lvlScale / 100f;
            s.critAmp = (s.critAmp + scale.critAmpFlat * lvlScale) * (1f + scale.critAmpPercentage / 100f * lvlScale);
            s.critChance = (s.critChance + scale.critChanceFlat * lvlScale) * (1f + scale.critChancePercentage / 100f * lvlScale);
            s.tenacity = (s.tenacity + scale.tenacityFlat * lvlScale) * (1f + scale.tenacityPercentage / 100f * lvlScale);
            s.abilityHaste = (s.abilityHaste + scale.abilityHasteFlat * lvlScale) * (1f + scale.abilityHastePercentage / 100f * lvlScale);
            s.movementSpeedMultiplier += scale.movementSpeedPercentage * lvlScale / 100f;
            s.fireEffectAmp += scale.fireEffectAmpFlat * lvlScale;
            s.coldEffectAmp += scale.coldEffectAmpFlat * lvlScale;
            s.lightEffectAmp += scale.lightEffectAmpFlat * lvlScale;
            s.darkEffectAmp += scale.darkEffectAmpFlat * lvlScale;
            s.armor = (s.armor + scale.armorFlat * lvlScale) * (1f + scale.armorPercentage / 100f * lvlScale);

            s.attackDamage = (s.attackDamage + bonus.attackDamageFlat) * (1f + bonus.attackDamagePercentage / 100f);
            s.abilityPower = (s.abilityPower + bonus.abilityPowerFlat) * (1f + bonus.abilityPowerPercentage / 100f);
            s.maxHealth = (s.maxHealth + bonus.maxHealthFlat) * (1f + bonus.maxHealthPercentage / 100f);
            s.maxMana = (s.maxMana + bonus.maxManaFlat) * (1f + bonus.maxManaPercentage / 100f);
            s.healthRegen = (s.healthRegen + bonus.healthRegenFlat) * (1f + bonus.healthRegenPercentage / 100f);
            s.manaRegen = (s.manaRegen + bonus.manaRegenFlat) * (1f + bonus.manaRegenPercentage / 100f);
            s.attackSpeedMultiplier += bonus.attackSpeedPercentage / 100f;
            s.critAmp = (s.critAmp + bonus.critAmpFlat) * (1f + bonus.critAmpPercentage / 100f);
            s.critChance = (s.critChance + bonus.critChanceFlat) * (1f + bonus.critChancePercentage / 100f);
            s.tenacity = (s.tenacity + bonus.tenacityFlat) * (1f + bonus.tenacityPercentage / 100f);
            s.abilityHaste = (s.abilityHaste + bonus.abilityHasteFlat) * (1f + bonus.abilityHastePercentage / 100f);
            s.movementSpeedMultiplier += bonus.movementSpeedPercentage / 100f;
            s.fireEffectAmp += bonus.fireEffectAmpFlat;
            s.coldEffectAmp += bonus.coldEffectAmpFlat;
            s.lightEffectAmp += bonus.lightEffectAmpFlat;
            s.darkEffectAmp += bonus.darkEffectAmpFlat;
            s.armor = (s.armor + bonus.armorFlat) * (1f + bonus.armorPercentage / 100f);

            if (status.hasRoot)
            {
                s.movementSpeedMultiplier = 0f;
            }
            else
            {
                s.movementSpeedMultiplier *= (1f + status.totalSpeed / 100f);
                s.movementSpeedMultiplier *= (1f - status.totalSlow / 100f);
                Dew.FilterNonOkayValues(ref s.movementSpeedMultiplier, 1f);
                s.movementSpeedMultiplier = Mathf.Max(0f, s.movementSpeedMultiplier);
            }

            s.attackSpeedMultiplier += status.totalHaste / 100f;
            s.attackSpeedMultiplier *= (1f - status.totalCripple / 100f);
            Dew.FilterNonOkayValues(ref s.attackSpeedMultiplier, 1f);
            s.attackSpeedMultiplier = Mathf.Max(0f, s.attackSpeedMultiplier);

            s.armor += status.totalArmorFromStatusEffects;
            s.abilityPower = Mathf.Max(1f, s.abilityPower);
            s.attackDamage = Mathf.Max(1f, s.attackDamage);
            s.maxHealth = Mathf.Max(1f, s.maxHealth);
            s.healthRegen = Mathf.Max(0f, s.healthRegen);

            ApplyManagedFinalStatsProcessors(hero, status, bonus, ref s, out hasSupersymmetry);
            return s;
        }

        /// <summary>
        /// Pure read-only replicas of all 6 Dew.Contents.dll finalStatsProcessors in exact
        /// IL registration priority order:
        ///   0   : Se_Star_Vesper_D_ConvertAPToAD, Se_Star_Yubar_D_ConvertADToAP
        ///   10  : Se_D_TheKillingFlow
        ///   11  : Se_R_AnnihilationStance
        ///   100 : Gem_L_Supersymmetry
        ///   101 : Se_Star_Cetus_D_AdApUpByBonusHp
        /// </summary>
        private static void ApplyManagedFinalStatsProcessors(
            Hero hero,
            EntityStatus status,
            BonusStats projectedBonus,
            ref FinalStats s,
            out bool hasSupersymmetry)
        {
            hasSupersymmetry = false;
            Se_D_TheKillingFlow killingFlow = null;
            Se_R_AnnihilationStance annihilationStance = null;
            Se_Star_Cetus_D_AdApUpByBonusHp cetusBonusHp = null;

            List<StatusEffect> effects = status.statusEffects;
            if (effects != null)
            {
                // Priority 0: Vesper AP->AD and Yubar AD->AP (processed in statusEffect list order)
                for (int i = 0; i < effects.Count; i++)
                {
                    StatusEffect se = effects[i];
                    if (se == null || !se.isActive) continue;

                    Se_Star_Vesper_D_ConvertAPToAD vesper = se as Se_Star_Vesper_D_ConvertAPToAD;
                    if (vesper != null)
                    {
                        float ratio;
                        if (TryReadStarScaling(vesper, VesperRatioField, out ratio))
                        {
                            s.attackDamage += s.abilityPower * ratio * (1f + projectedBonus.attackDamagePercentage * 0.01f);
                        }
                        continue;
                    }

                    Se_Star_Yubar_D_ConvertADToAP yubar = se as Se_Star_Yubar_D_ConvertADToAP;
                    if (yubar != null)
                    {
                        float ratio;
                        if (TryReadStarScaling(yubar, YubarRatioField, out ratio))
                        {
                            s.abilityPower += s.attackDamage * ratio * (1f + projectedBonus.abilityPowerPercentage * 0.01f);
                        }
                        continue;
                    }

                    if (killingFlow == null) killingFlow = se as Se_D_TheKillingFlow;
                    if (annihilationStance == null) annihilationStance = se as Se_R_AnnihilationStance;
                    if (cetusBonusHp == null) cetusBonusHp = se as Se_Star_Cetus_D_AdApUpByBonusHp;
                }
            }

            // Priority 10: Se_D_TheKillingFlow (clamps attackSpeedMultiplier to 1f, converts excess to AD)
            if (killingFlow != null && s.attackSpeedMultiplier > 1f)
            {
                float ratio;
                if (TryReadAbilityScaling(killingFlow, KillingFlowRatioField, s, projectedBonus, out ratio))
                {
                    float extraPct = (s.attackSpeedMultiplier - 1f) * 100f;
                    s.attackSpeedMultiplier = 1f;
                    float gainedAd = extraPct * ratio;
                    s.attackDamage += gainedAd * (1f + projectedBonus.attackDamagePercentage * 0.01f);
                }
            }

            // Priority 11: Se_R_AnnihilationStance (adds atkSpdPercentage * 0.01f AFTER KillingFlow)
            if (annihilationStance != null)
            {
                float atkSpdPct;
                if (TryReadAbilityScaling(annihilationStance, AnnihilationAtkSpdField, s, projectedBonus, out atkSpdPct))
                {
                    s.attackSpeedMultiplier += atkSpdPct * 0.01f;
                }
            }

            // Priority 100: Gem_L_Supersymmetry (overrides maxHealth to 1f BEFORE Cetus priority 101)
            if (hero != null && hero.Skill != null && hero.Skill.gems != null)
            {
                foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
                {
                    Gem_L_Supersymmetry ss = pair.Value as Gem_L_Supersymmetry;
                    if (ss != null && !ActorCheck.IsNullOrInactive(ss))
                    {
                        hasSupersymmetry = true;
                        s.maxHealth = 1f;
                        break;
                    }
                }
            }

            // Priority 101: Se_Star_Cetus_D_AdApUpByBonusHp (uses post-Supersymmetry s.maxHealth - s.maxHealthWithoutBonus)
            if (cetusBonusHp != null)
            {
                float amp;
                if (TryReadStarScaling(cetusBonusHp, CetusAmpField, out amp))
                {
                    float bonusHpGain = Mathf.Max(0f, s.maxHealth - s.maxHealthWithoutBonus) * amp;
                    s.abilityPower += bonusHpGain * (1f + projectedBonus.abilityPowerPercentage * 0.01f);
                    s.attackDamage += bonusHpGain * (1f + projectedBonus.attackDamagePercentage * 0.01f);
                }
            }
        }

        private static bool TryReadStarScaling(StarEffect star, FieldInfo field, out float value)
        {
            value = 0f;
            if (star == null || field == null) return false;
            try
            {
                object raw = field.GetValue(star);
                if (raw is StarScalingValue)
                {
                    StarScalingValue ssv = (StarScalingValue)raw;
                    value = ssv.GetValue(Math.Max(1, star.effectiveLevel), star.strength);
                    return !float.IsNaN(value) && !float.IsInfinity(value);
                }
            }
            catch
            {
            }
            return false;
        }

        private static bool TryReadAbilityScaling(
            AbilityInstance instance,
            FieldInfo field,
            FinalStats stats,
            BonusStats projectedBonus,
            out float value)
        {
            value = 0f;
            if (instance == null || field == null) return false;
            int? prevOverride = ScalingValue.levelOverride;
            try
            {
                object raw = field.GetValue(instance);
                if (raw is ScalingValue)
                {
                    ScalingValue sv = (ScalingValue)raw;
                    ScalingValue.levelOverride = null;
                    float bonusHp = CalculateBonusHealth(stats.maxHealth, stats.maxHealthWithoutBonus, projectedBonus);
                    value = sv.GetValue(
                        Math.Max(1, instance.effectiveLevel),
                        stats.attackDamage,
                        stats.abilityPower,
                        stats.armor,
                        bonusHp,
                        stats.critChance);
                    return !float.IsNaN(value) && !float.IsInfinity(value);
                }
            }
            catch
            {
            }
            finally
            {
                ScalingValue.levelOverride = prevOverride;
            }
            return false;
        }
    }
}
