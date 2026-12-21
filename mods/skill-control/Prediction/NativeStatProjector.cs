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
        public float CurrentMaxHealthBeforeOverride;
        public float NextMaxHealthBeforeOverride;
        public bool HasAnyStatChange;
        public BonusStats AppliedDelta;
    }

    internal static class NativeStatProjector
    {
        private static readonly FieldInfo SupersymmetryBaseHpField =
            typeof(Gem_L_Supersymmetry).GetField("_baseMaxHealth", BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>
        /// Exact replica of EntityStatus.CalculateStats (verified against Dew.Core.dll IL),
        /// including running finalStatsProcessors with a strict save/restore guard so live
        /// actors (Gem_L_Supersymmetry, St_D_TheKillingFlow) are never mutated.
        /// </summary>
        public static ProjectedStats Project(Hero hero, BonusStats delta)
        {
            ProjectedStats result = new ProjectedStats();
            result.AppliedDelta = delta;
            if (hero == null || hero.Status == null)
            {
                return result;
            }

            EntityStatus status = hero.Status;
            result.Current = status.finalStats;
            result.CurrentMaxHealthBeforeOverride = status.maxHealthBeforeOverride;

            if (IsZeroDelta(delta))
            {
                result.Next = result.Current;
                result.NextMaxHealthBeforeOverride = result.CurrentMaxHealthBeforeOverride;
                return result;
            }

            float nextBeforeOverride;
            result.Next = ComputeFinalStatsWithProcessors(hero, status, delta, out nextBeforeOverride);
            result.NextMaxHealthBeforeOverride = nextBeforeOverride;
            result.HasAnyStatChange = HasDifference(result.Current, result.Next);
            return result;
        }

        public static BonusStats ComputeGemStatDelta(Gem gem, Entity owner, int curQ, int nextQ)
        {
            BonusStats delta = new BonusStats();
            if (gem == null || curQ == nextQ)
            {
                return delta;
            }

            string key = gem.GetType().Name;
            FinalStats stats = owner != null && owner.Status != null ? owner.Status.finalStats : default(FinalStats);
            int curLvl = Math.Max(1, curQ) + 1;
            int nextLvl = Math.Max(1, nextQ) + 1;

            if (key == "Gem_L_Perfect")
            {
                float d;
                if (TryDiff(gem, "adAmount", curLvl, nextLvl, stats, out d)) delta.attackDamageFlat += d;
                if (TryDiff(gem, "apAmount", curLvl, nextLvl, stats, out d)) delta.abilityPowerFlat += d;
                if (TryDiff(gem, "healthAmount", curLvl, nextLvl, stats, out d)) delta.maxHealthFlat += d;
                if (TryDiff(gem, "criticalChanceAmount", curLvl, nextLvl, stats, out d)) delta.critChanceFlat += d;
                if (TryDiff(gem, "skillHasteAmount", curLvl, nextLvl, stats, out d)) delta.abilityHasteFlat += d;
            }
            else if (key == "Gem_E_Might")
            {
                float d;
                if (TryDiff(gem, "healthBonus", curLvl, nextLvl, stats, out d)) delta.maxHealthFlat += d;
            }
            else if (key == "Gem_E_OurStory_Completed")
            {
                float d;
                if (TryDiff(gem, "statPercentage", curLvl, nextLvl, stats, out d))
                {
                    delta.attackDamagePercentage += d;
                    delta.abilityPowerPercentage += d;
                }
            }
            else if (key == "Gem_C_Sulfur")
            {
                float d;
                if (TryDiff(gem, "fireAmpBonus", curLvl, nextLvl, stats, out d)) delta.fireEffectAmpFlat += d;
            }
            else if (key == "Gem_L_Embertail" || key == "Gem_L_SolarEye")
            {
                float d;
                if (TryDiff(gem, "statBonus._fireEffectAmpFlat", curLvl, nextLvl, stats, out d)) delta.fireEffectAmpFlat += d;
            }
            else if (key == "Gem_L_DivineFaith")
            {
                float stacks = 0f;
                object stObj = NativeExpressionEvaluator.ReadFieldPath(gem, "currentStack");
                if (stObj is int) stacks = (int)stObj;
                else if (stObj is float) stacks = (float)stObj;
                if (stacks > 0f)
                {
                    float d;
                    if (TryDiff(gem, "maxHealthPerStack", curLvl, nextLvl, stats, out d))
                    {
                        delta.maxHealthFlat += d * stacks;
                    }
                }
            }
            else if (key == "Gem_E_Domination")
            {
                float d;
                if (TryDiff(gem, "critChanceBonusAmount", curLvl, nextLvl, stats, out d))
                {
                    delta.critChanceFlat += d;
                }
            }
            else if (key == "Gem_R_Crucible")
            {
                float d;
                if (TryDiff(gem, "critChanceBonus", curLvl, nextLvl, stats, out d))
                {
                    delta.critChanceFlat += d;
                }
            }
            return delta;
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

        private static bool TryDiff(object obj, string fieldPath, int curLvl, int nextLvl, FinalStats stats, out float diff)
        {
            diff = 0f;
            float a;
            float b;
            if (!NativeExpressionEvaluator.TryReadField(obj, null, fieldPath, curLvl, stats, out a)) return false;
            if (!NativeExpressionEvaluator.TryReadField(obj, null, fieldPath, nextLvl, stats, out b)) return false;
            diff = b - a;
            return true;
        }

        private static FinalStats ComputeFinalStatsWithProcessors(
            Hero hero,
            EntityStatus status,
            BonusStats extra,
            out float maxHealthBeforeOverride)
        {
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

            // Level scaling stats (exact order from EntityStatus.CalculateStats IL).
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

            // Bonus stats (exact order from IL).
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
            maxHealthBeforeOverride = s.maxHealth;

            // Side-effect guard before executing live finalStatsProcessors!
            List<KeyValuePair<Gem_L_Supersymmetry, float>> savedSupersymmetry = new List<KeyValuePair<Gem_L_Supersymmetry, float>>();
            List<KeyValuePair<St_D_TheKillingFlow, int>> savedKillingFlow = new List<KeyValuePair<St_D_TheKillingFlow, int>>();

            try
            {
                if (hero.Skill != null && hero.Skill.gems != null && SupersymmetryBaseHpField != null)
                {
                    foreach (KeyValuePair<GemLocation, Gem> pair in hero.Skill.gems)
                    {
                        Gem_L_Supersymmetry ss = pair.Value as Gem_L_Supersymmetry;
                        if (ss != null)
                        {
                            object val = SupersymmetryBaseHpField.GetValue(ss);
                            if (val is float)
                            {
                                savedSupersymmetry.Add(new KeyValuePair<Gem_L_Supersymmetry, float>(ss, (float)val));
                            }
                        }
                    }
                }
                if (hero.Skill != null)
                {
                    SkillTrigger[] triggers = { hero.Skill.Q, hero.Skill.W, hero.Skill.E, hero.Skill.R, hero.Skill.Identity, hero.Skill.Movement };
                    for (int i = 0; i < triggers.Length; i++)
                    {
                        St_D_TheKillingFlow kf = triggers[i] as St_D_TheKillingFlow;
                        if (kf != null)
                        {
                            savedKillingFlow.Add(new KeyValuePair<St_D_TheKillingFlow, int>(kf, kf.gainedAd));
                        }
                    }
                }

                if (status.finalStatsProcessors != null && status.finalStatsProcessors.count > 0)
                {
                    status.finalStatsProcessors.Process(ref s);
                }
            }
            catch
            {
            }
            finally
            {
                for (int i = 0; i < savedSupersymmetry.Count; i++)
                {
                    try { SupersymmetryBaseHpField.SetValue(savedSupersymmetry[i].Key, savedSupersymmetry[i].Value); } catch { }
                }
                for (int i = 0; i < savedKillingFlow.Count; i++)
                {
                    try { savedKillingFlow[i].Key.gainedAd = savedKillingFlow[i].Value; } catch { }
                }
            }

            return s;
        }
    }
}
