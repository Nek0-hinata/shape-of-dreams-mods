using System;
using System.Reflection;

namespace ShapeOfDreamsSkillControl
{
    public sealed class GemUpgradeProfile
    {
        public string GemKey;
        public bool IsGlobal;
        public bool RequiresCdr;
        public int ConvertElement = -1; // -1 none, 0 Fire, 1 Cold, 2 Light, 3 Dark, -2 Invert

        public float? OldCdFactor;
        public float? NewCdFactor;

        public float? CurModValue;
        public float? NextModValue;
        public bool IsReductionMod;

        public float? CurFlatBonus;
        public float? NextFlatBonus;

        public float? CurProcValue;
        public float? NextProcValue;

        public float? CurHealValue;
        public float? NextHealValue;

        public float? CurShieldValue;
        public float? NextShieldValue;

        public float? LightAmpOverride;
    }

    /// <summary>
    /// Metadata-driven extractor covering all 105 Shape of Dreams essences:
    /// combines IL-verified special formulas (incl. runtime stacks from PlayerEpochSnapshot)
    /// with automatic ScalingValue field discovery as a zero-hardcode fallback.
    /// </summary>
    internal static class GemCatalogAnalyzer
    {
        public static GemUpgradeProfile Analyze(
            Gem gem,
            int curQ,
            int nextQ,
            FinalStats curStats,
            FinalStats nextStats,
            PlayerEpochSnapshot epoch)
        {
            GemUpgradeProfile p = new GemUpgradeProfile();
            if (gem == null) return p;

            string key = gem.GetType().Name;
            p.GemKey = key;
            int l0 = Math.Max(1, curQ) + 1;
            int l1 = Math.Max(1, nextQ) + 1;

            p.IsGlobal = key == "Gem_E_Apathy"
                || key == "Gem_L_Supersymmetry"
                || key == "Gem_L_Perfect"
                || key == "Gem_E_OurStory_Completed"
                || key == "Gem_L_MetalCrystal"
                || key == "Gem_C_Sulfur"
                || key == "Gem_E_Domination"
                || key == "Gem_L_DivineFaith";

            // 1. Cooldown / haste / charge factors (IL-verified units)
            ExtractCooldown(gem, key, l0, l1, curStats, nextStats, epoch, p);

            // 2. Modifier amps / reductions / flat bonuses
            ExtractModifier(gem, key, l0, l1, curStats, nextStats, epoch, p);

            // 3. Direct proc damage (fixing Gem_R_Ricochet -> Ai_Gem_R_Ricochet!)
            ExtractProc(gem, key, l0, l1, curStats, nextStats, p);

            // 4. Heal & Shield values
            TryReadFirstField(gem, new[] { "healAmount", "healPerHit", "healPerStack", "conversionRatio", "healByShieldRatio", "healPerQuality", "healMaxHpRatio", "healMaxHealthRatio" }, l0, l1, curStats, nextStats, out p.CurHealValue, out p.NextHealValue);
            TryReadFirstField(gem, new[] { "shieldAmount", "shieldRatio", "shieldHpRatio" }, l0, l1, curStats, nextStats, out p.CurShieldValue, out p.NextShieldValue);

            // 5. Metadata fallback scan across all ScalingValue fields for any unlisted essence
            if (!p.CurModValue.HasValue && !p.CurProcValue.HasValue && !p.OldCdFactor.HasValue && !p.CurFlatBonus.HasValue)
            {
                ScanFallbackScalingFields(gem, l0, l1, curStats, nextStats, p);
            }

            return p;
        }

        public static float EstimateGemMultiplierAtQuality(Gem gem, int quality, int skillElement, FinalStats stats, PlayerEpochSnapshot epoch)
        {
            if (gem == null) return 1f;
            GemUpgradeProfile p = Analyze(gem, quality, quality, stats, stats, epoch);
            float mult = 1f;
            if (p.CurModValue.HasValue)
            {
                float v = p.CurModValue.Value;
                if (skillElement == 2 && p.LightAmpOverride.HasValue) v = p.LightAmpOverride.Value;
                mult *= p.IsReductionMod ? Math.Max(0.05f, 1f - Math.Max(0f, Math.Min(1f, v))) : (1f + v);
            }
            if (p.OldCdFactor.HasValue && p.OldCdFactor.Value > 0.05f)
            {
                mult *= 1f / p.OldCdFactor.Value;
            }
            return mult;
        }

        private static void ExtractCooldown(
            Gem gem,
            string key,
            int l0,
            int l1,
            FinalStats curStats,
            FinalStats nextStats,
            PlayerEpochSnapshot epoch,
            GemUpgradeProfile p)
        {
            float a, b;
            if (key == "Gem_C_Efficiency" || key == "Gem_L_Paranoia" || key == "Gem_R_Lightweight")
            {
                p.RequiresCdr = true;
                if (NativeExpressionEvaluator.TryReadField(gem, null, "skillHaste", l0, curStats, out a)
                    && NativeExpressionEvaluator.TryReadField(gem, null, "skillHaste", l1, nextStats, out b))
                {
                    p.OldCdFactor = 1f / (1f + a * 0.01f);
                    p.NewCdFactor = 1f / (1f + b * 0.01f);
                }
            }
            else if (key == "Gem_E_Inversion")
            {
                p.RequiresCdr = true;
                if (NativeExpressionEvaluator.TryReadField(gem, null, "cooldownAmp", l0, curStats, out a)
                    && NativeExpressionEvaluator.TryReadField(gem, null, "cooldownAmp", l1, nextStats, out b))
                {
                    p.OldCdFactor = Math.Max(0.05f, a);
                    p.NewCdFactor = Math.Max(0.05f, b);
                }
            }
            else if (key == "Gem_E_Direness")
            {
                p.RequiresCdr = true;
                if (NativeExpressionEvaluator.TryReadField(gem, null, "maxAbilityHaste", l0, curStats, out a)
                    && NativeExpressionEvaluator.TryReadField(gem, null, "maxAbilityHaste", l1, nextStats, out b))
                {
                    // Conservative 50% missing-HP effective haste when evaluating cold upgrades
                    p.OldCdFactor = 1f / (1f + a * 0.005f);
                    p.NewCdFactor = 1f / (1f + b * 0.005f);
                }
            }
            else if (key == "Gem_L_Embertail")
            {
                p.RequiresCdr = true;
                float burning = ReadRuntimeValue(epoch, gem, "burning", 1f);
                if (burning < 0f) burning = 0f;
                if (NativeExpressionEvaluator.TryReadField(gem, null, "skillHastePerBurning", l0, curStats, out a)
                    && NativeExpressionEvaluator.TryReadField(gem, null, "skillHastePerBurning", l1, nextStats, out b))
                {
                    p.OldCdFactor = 1f / (1f + a * burning * 0.01f);
                    p.NewCdFactor = 1f / (1f + b * burning * 0.01f);
                }
            }
            else if (key == "Gem_E_Virtuousness")
            {
                float req;
                if (NativeExpressionEvaluator.TryReadField(gem, null, "requiredQualityPerCharge", l0, curStats, out req) && req >= 1f)
                {
                    int c0 = 1 + (int)Math.Floor((l0 - 1) / req);
                    int c1 = 1 + (int)Math.Floor((l1 - 1) / req);
                    if (c0 > 0 && c1 > 0 && c1 != c0)
                    {
                        p.OldCdFactor = 1f / c0;
                        p.NewCdFactor = 1f / c1;
                    }
                }
            }
        }

        private static void ExtractModifier(
            Gem gem,
            string key,
            int l0,
            int l1,
            FinalStats curStats,
            FinalStats nextStats,
            PlayerEpochSnapshot epoch,
            GemUpgradeProfile p)
        {
            float a, b;
            switch (key)
            {
                case "Gem_C_Sulfur":
                    p.ConvertElement = 0;
                    ReadPair(gem, "ampAmount", l0, l1, curStats, nextStats, out p.CurModValue, out p.NextModValue);
                    return;
                case "Gem_R_Abyss":
                    p.ConvertElement = 3;
                    return;
                case "Gem_E_Inversion":
                    p.ConvertElement = -2;
                    ReadPair(gem, "dmgAmp", l0, l1, curStats, nextStats, out p.CurModValue, out p.NextModValue);
                    return;
                case "Gem_C_Talc":
                    ReadPair(gem, "addedDamage", l0, l1, curStats, nextStats, out p.CurFlatBonus, out p.NextFlatBonus);
                    return;
                case "Gem_C_Shatter":
                    ReadPair(gem, "dmgAmp", l0, l1, curStats, nextStats, out p.CurModValue, out p.NextModValue);
                    float la;
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "dmgAmpLight", l0, curStats, out la)) p.LightAmpOverride = la;
                    return;
                case "Gem_E_Overload":
                case "Gem_R_Contempt":
                case "Gem_E_Predation":
                    ReadPair(gem, "amp", l0, l1, curStats, nextStats, out p.CurModValue, out p.NextModValue);
                    return;
                case "Gem_R_Bleak":
                case "Gem_C_Confidence":
                case "Gem_C_Lethality":
                    ReadPair(gem, "dmgAmp", l0, l1, curStats, nextStats, out p.CurModValue, out p.NextModValue);
                    return;
                case "Gem_E_Might":
                    {
                        float unitHp;
                        if (NativeExpressionEvaluator.TryReadField(gem, null, "unitHealthAmount", l0, curStats, out unitHp)
                            && unitHp > 0.001f
                            && NativeExpressionEvaluator.TryReadField(gem, null, "dmgAmpPerUnitHealth", l0, curStats, out a)
                            && NativeExpressionEvaluator.TryReadField(gem, null, "dmgAmpPerUnitHealth", l1, nextStats, out b))
                        {
                            // IL confirmed: active damage amp is (maxHealth / unitHealthAmount) * GetValue(dmgAmpPerUnitHealth) / 100
                            p.CurModValue = (curStats.maxHealth / unitHp) * a * 0.01f;
                            p.NextModValue = (nextStats.maxHealth / unitHp) * b * 0.01f;
                        }
                        return;
                    }
                case "Gem_E_Umbra":
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "dmgAmpCritConversionRatio", l0, curStats, out a)
                        && NativeExpressionEvaluator.TryReadField(gem, null, "dmgAmpCritConversionRatio", l1, nextStats, out b))
                    {
                        p.CurModValue = a * curStats.critChance;
                        p.NextModValue = b * nextStats.critChance;
                    }
                    return;
                case "Gem_R_Slippery":
                    if (NativeExpressionEvaluator.TryReadField(gem, null, "dmgPerMoveSpeedRatio", l0, curStats, out a)
                        && NativeExpressionEvaluator.TryReadField(gem, null, "dmgPerMoveSpeedRatio", l1, nextStats, out b))
                    {
                        p.CurModValue = Math.Max(0f, curStats.movementSpeedMultiplier - 1f) * a;
                        p.NextModValue = Math.Max(0f, nextStats.movementSpeedMultiplier - 1f) * b;
                    }
                    return;
                case "Gem_R_Crucible":
                    {
                        float stacks = ReadRuntimeValue(epoch, gem, "stack", 1f);
                        if (stacks < 1f) stacks = 1f;
                        float max0, max1;
                        if (NativeExpressionEvaluator.TryReadField(gem, null, "ampPerStack", l0, curStats, out a)
                            && NativeExpressionEvaluator.TryReadField(gem, null, "ampPerStack", l1, nextStats, out b))
                        {
                            float v0 = a * stacks;
                            float v1 = b * stacks;
                            if (NativeExpressionEvaluator.TryReadField(gem, null, "maxAmp", l0, curStats, out max0) && max0 > 0f) v0 = Math.Min(v0, max0);
                            if (NativeExpressionEvaluator.TryReadField(gem, null, "maxAmp", l1, nextStats, out max1) && max1 > 0f) v1 = Math.Min(v1, max1);
                            p.CurModValue = v0;
                            p.NextModValue = v1;
                        }
                        return;
                    }
                case "Gem_L_Embertail":
                    {
                        float burning = Math.Max(1f, ReadRuntimeValue(epoch, gem, "burning", 1f));
                        if (NativeExpressionEvaluator.TryReadField(gem, null, "ampPerBurning", l0, curStats, out a)
                            && NativeExpressionEvaluator.TryReadField(gem, null, "ampPerBurning", l1, nextStats, out b))
                        {
                            p.CurModValue = a * burning;
                            p.NextModValue = b * burning;
                        }
                        return;
                    }
                case "Gem_U_EternalFlame":
                    ReadPair(gem, "ampPerFireStack", l0, l1, curStats, nextStats, out p.CurModValue, out p.NextModValue);
                    return;
                case "Gem_L_HeartOfGold":
                    ReadPair(gem, "ampPerHundredGold", l0, l1, curStats, nextStats, out p.CurModValue, out p.NextModValue);
                    return;
                case "Gem_E_Apathy":
                    p.IsReductionMod = true;
                    ReadPair(gem, "reducedDamageRatio", l0, l1, curStats, nextStats, out p.CurModValue, out p.NextModValue);
                    return;
                case "Gem_R_Lightweight":
                case "Gem_E_Blossom":
                    p.IsReductionMod = true;
                    ReadPair(gem, "damageReduction", l0, l1, curStats, nextStats, out p.CurModValue, out p.NextModValue);
                    return;
            }
        }

        private static void ExtractProc(
            Gem gem,
            string key,
            int l0,
            int l1,
            FinalStats curStats,
            FinalStats nextStats,
            GemUpgradeProfile p)
        {
            if (key == "Gem_R_Ricochet")
            {
                // IL verified: ricochetRatio lives on Ai_Gem_R_Ricochet, NOT Gem_R_Ricochet!
                float a, b;
                if (NativeExpressionEvaluator.TryReadField(null, "Ai_Gem_R_Ricochet", "ricochetRatio", l0, curStats, out a)
                    && NativeExpressionEvaluator.TryReadField(null, "Ai_Gem_R_Ricochet", "ricochetRatio", l1, nextStats, out b))
                {
                    p.CurProcValue = a;
                    p.NextProcValue = b;
                }
                return;
            }
            TryReadFirstField(gem, new[] { "dmgFactor", "damage", "arrowDamage", "starDamage", "chainDamage", "damageRatio", "dmgPerStack" }, l0, l1, curStats, nextStats, out p.CurProcValue, out p.NextProcValue);
        }

        private static void ScanFallbackScalingFields(
            Gem gem,
            int l0,
            int l1,
            FinalStats curStats,
            FinalStats nextStats,
            GemUpgradeProfile p)
        {
            FieldInfo[] fields = NativeExpressionEvaluator.EnumerateTypeScalingFields(gem.GetType());
            for (int i = 0; i < fields.Length; i++)
            {
                string fn = fields[i].Name.ToLowerInvariant();
                object raw;
                try { raw = fields[i].GetValue(gem); } catch { continue; }
                float v0, v1;
                if (!NativeExpressionEvaluator.TryConvertScaling(raw, l0, curStats, out v0)) continue;
                if (!NativeExpressionEvaluator.TryConvertScaling(raw, l1, nextStats, out v1)) continue;
                if (Math.Abs(v1 - v0) <= 0.0001f && l0 != l1) continue;

                if (fn.Contains("amp") && !fn.Contains("cooldown") && !fn.Contains("heal") && !fn.Contains("shield"))
                {
                    p.CurModValue = v0;
                    p.NextModValue = v1;
                    return;
                }
                if (fn.Contains("reduction") && fn.Contains("dam"))
                {
                    p.IsReductionMod = true;
                    p.CurModValue = v0;
                    p.NextModValue = v1;
                    return;
                }
                if (fn.Contains("damage") || fn.Contains("dmg"))
                {
                    p.CurProcValue = v0;
                    p.NextProcValue = v1;
                    return;
                }
            }
        }

        private static void ReadPair(Gem gem, string field, int l0, int l1, FinalStats curStats, FinalStats nextStats, out float? v0, out float? v1)
        {
            v0 = null;
            v1 = null;
            float a, b;
            if (NativeExpressionEvaluator.TryReadField(gem, null, field, l0, curStats, out a)
                && NativeExpressionEvaluator.TryReadField(gem, null, field, l1, nextStats, out b))
            {
                v0 = a;
                v1 = b;
            }
        }

        private static void TryReadFirstField(Gem gem, string[] candidates, int l0, int l1, FinalStats curStats, FinalStats nextStats, out float? v0, out float? v1)
        {
            v0 = null;
            v1 = null;
            for (int i = 0; i < candidates.Length; i++)
            {
                ReadPair(gem, candidates[i], l0, l1, curStats, nextStats, out v0, out v1);
                if (v0.HasValue) return;
            }
        }

        private static float ReadRuntimeValue(PlayerEpochSnapshot epoch, Gem gem, string suffix, float fallback)
        {
            if (epoch == null || epoch.ServerRuntimeValues == null || gem == null) return fallback;
            int slot = gem.skill != null ? (int)gem.skill.skillType : SkillSlotIds.Unknown;
            string key = gem.GetType().Name + "@slot:" + slot + ":" + suffix;
            float val;
            return epoch.ServerRuntimeValues.TryGetValue(key, out val) ? val : fallback;
        }
    }
}
