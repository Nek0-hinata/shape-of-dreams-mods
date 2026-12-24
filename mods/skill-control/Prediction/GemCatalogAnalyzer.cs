using System;
using System.Reflection;

namespace ShapeOfDreamsSkillControl
{
    public sealed class GemUpgradeProfile
    {
        public string GemKey;
        public GemEffectScope Scope;
        public bool RequiresCdr;
        public bool IsBurstChargeOnly;
        public bool IsRepeatModifier;
        public bool IsConditionalMod;
        public bool HealIsExcessOnly;
        public bool IsAmountChain;
        public bool IsOtherTarget;

        public bool IsGlobalModifier;
        public bool IsGlobalProc;
        public bool IsBasicAttackProc;
        public bool TriggersOnCast;
        public bool HealOnlyInternalCooldown;
        public bool UltimateOnlyCdr;

        /// <summary>-1 none, 0 Fire, 1 Cold, 2 Light, 3 Dark, -2 Invert.</summary>
        public int ConvertElement = -1;
        /// <summary>-1 none, 0 Fire, 1 Cold, 2 Light, 3 Dark.</summary>
        public int SynergyElement = -1;
        public float InternalCooldownSeconds;

        public float? OldCdFactor;
        public float? NewCdFactor;

        public float? CurModValue;
        public float? NextModValue;
        public bool IsReductionMod;

        public float? CurFlatBonus;
        public float? NextFlatBonus;

        public float? CurProcValue;
        public float? NextProcValue;
        /// <summary>Raw proc ratio before Ricochet probability (used by ColdStartSolver).</summary>
        public float? CurRawProcRatio;
        public float CurProcProb = 1f;
        /// <summary>Ratio of quality-scaling proc hit/projectile counts (c1 / c0) for S3 live ScalingVector composition.</summary>
        public float ProcCountRatio = 1f;
        public int CurEffectiveLevel;
        public int NextEffectiveLevel;

        public float? CurHealValue;
        public float? NextHealValue;

        public float? CurShieldValue;
        public float? NextShieldValue;

        public float? CurBuffValue;
        public float? NextBuffValue;

        public float? LightAmpOverride;
        public float? LightAmpOverrideNext;

        public int AddedChargesCur;
        public int AddedChargesNext;

        public bool IsGlobal
        {
            get { return Scope == GemEffectScope.Global; }
        }

        public bool HasGlobalEffect
        {
            get { return Scope == GemEffectScope.Global || Scope == GemEffectScope.Hybrid; }
        }

        public float EffectiveDamageIcdSeconds
        {
            get { return HealOnlyInternalCooldown ? 0f : InternalCooldownSeconds; }
        }
    }

    /// <summary>
    /// Registry-driven extractor covering all 105 Shape of Dreams essences via GemRegistry:
    /// resolves companion Ai_Gem_*/Se_Gem_* prefabs, IL-verified units/signs, runtime stacks,
    /// and blocks non-offensive fallback fields cleanly.
    /// </summary>
    internal static class GemCatalogAnalyzer
    {
        private const float DefaultCrucibleFallbackStacks = 5f;
        private const float DefaultEternalFlameStacks = 5f;
        private const float DefaultOmegaChargeFraction = 0.5f;
        private const float DefaultDirenessMissingFraction = 0.5f;
        private const float DefaultPanicUptime = 0.5f;
        private const float DefaultParanoiaUptime = 0.5f;
        private const float DefaultFlowLightEventsPerCycle = 2.0f;
        private const float DefaultMetalKillsPerSecond = 0.25f;

        /// <summary>
        /// IL verified (Gem_R_Shock::get_currentHitCount): FloorToInt((critChance + 0.1f) / critChanceForAdditionalHit) + baseHitCount.
        /// Live v1.3+ prefab defaults: baseHitCount = 2, critChanceForAdditionalHit = 0.20f.
        /// </summary>
        public static int EstimateShockHitCount(Gem gem, float critChance)
        {
            int baseCount = 2;
            float perCrit = 0.20f;
            if (gem != null)
            {
                object bObj = NativeExpressionEvaluator.ReadFieldPath(gem, "baseHitCount");
                if (bObj is int && (int)bObj > 0) baseCount = (int)bObj;
                object cObj = NativeExpressionEvaluator.ReadFieldPath(gem, "critChanceForAdditionalHit");
                if (cObj is float && (float)cObj > 0.001f) perCrit = (float)cObj;
            }
            float c = Math.Max(0f, critChance);
            return Math.Max(1, baseCount + (int)Math.Floor((c + 0.1f) / perCrit));
        }

        public static GemUpgradeProfile Analyze(
            Gem gem,
            int curQ,
            int nextQ,
            FinalStats curStats,
            FinalStats nextStats,
            PlayerEpochSnapshot epoch)
        {
            Hero hero = gem != null ? gem.owner : null;
            return Analyze(gem, curQ, nextQ, curStats, nextStats, epoch, hero);
        }

        public static GemUpgradeProfile Analyze(
            Gem gem,
            int curQ,
            int nextQ,
            FinalStats curStats,
            FinalStats nextStats,
            PlayerEpochSnapshot epoch,
            Hero hero)
        {
            if (gem == null) return new GemUpgradeProfile();
            if (hero == null && DewPlayer.local != null) hero = DewPlayer.local.hero;
            object bonusCtx = gem.owner != null ? (object)gem : (object)hero;
            float curBonusHp = NativeExpressionEvaluator.ResolveBonusHealth(bonusCtx, curStats);
            float nextBonusHp = NativeExpressionEvaluator.ResolveBonusHealth(bonusCtx, nextStats);
            return Analyze(gem, curQ, nextQ, curStats, nextStats, curBonusHp, nextBonusHp, epoch, hero);
        }

        public static GemUpgradeProfile Analyze(
            Gem gem,
            int curQ,
            int nextQ,
            FinalStats curStats,
            FinalStats nextStats,
            float curBonusHp,
            float nextBonusHp,
            PlayerEpochSnapshot epoch,
            Hero hero)
        {
            GemUpgradeProfile p = new GemUpgradeProfile();
            if (gem == null) return p;

            string key = gem.GetType().Name;
            p.GemKey = key;
            int q0 = Math.Max(0, curQ);
            int q1 = Math.Max(0, nextQ);
            int l0 = Math.Max(1, q0) + 1;
            int l1 = Math.Max(1, q1) + 1;
            p.CurEffectiveLevel = l0;
            p.NextEffectiveLevel = l1;

            if (hero == null && DewPlayer.local != null) hero = DewPlayer.local.hero;

            GemDescriptor desc = GemRegistry.GetDescriptor(key);
            if (desc != null)
            {
                p.Scope = desc.Scope;
                p.RequiresCdr = desc.RequiresCdr;
                p.IsBurstChargeOnly = desc.IsBurstChargeOnly;
                p.IsRepeatModifier = desc.IsRepeatModifier;
                p.IsConditionalMod = desc.IsConditionalMod;
                p.HealIsExcessOnly = desc.HealIsExcessOnly;
                p.IsAmountChain = desc.IsAmountChain;
                p.IsOtherTarget = desc.IsOtherTarget;
                p.IsGlobalModifier = desc.IsGlobalModifier;
                p.IsGlobalProc = desc.IsGlobalProc;
                p.IsBasicAttackProc = desc.IsBasicAttackProc;
                p.TriggersOnCast = desc.TriggersOnCast;
                p.HealOnlyInternalCooldown = desc.HealOnlyInternalCooldown;
                p.ConvertElement = desc.ConvertElement;
                p.SynergyElement = desc.SynergyElement;

                float liveIcd = desc.InternalCooldownSeconds;
                try
                {
                    if (gem.isCooldownEnabled && gem.maxCooldown > 0.05f)
                    {
                        liveIcd = gem.maxCooldown;
                    }
                    else if (key == "Gem_E_Reflex")
                    {
                        object icdObj = NativeExpressionEvaluator.ReadFieldPath(gem, "internalCooldownTime");
                        if (icdObj is float && (float)icdObj > 0.05f) liveIcd = (float)icdObj;
                    }
                }
                catch
                {
                }
                p.InternalCooldownSeconds = liveIcd;

                ExtractCooldown(gem, desc, q0, q1, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, epoch, hero, p);
                ExtractModifier(gem, desc, q0, q1, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, epoch, hero, p);
                ExtractProc(gem, desc, q0, q1, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, p);
                ExtractSupport(gem, desc, q0, q1, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, p);
            }
            else
            {
                p.Scope = GemEffectScope.SlotLocal;
            }

            if (!p.CurModValue.HasValue
                && !p.CurProcValue.HasValue
                && !p.OldCdFactor.HasValue
                && !p.CurFlatBonus.HasValue
                && !p.IsBurstChargeOnly
                && !p.CurHealValue.HasValue
                && !p.CurShieldValue.HasValue
                && !p.CurBuffValue.HasValue)
            {
                ScanFallbackScalingFields(gem, key, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, p);
            }

            return p;
        }

        private static void ExtractCooldown(
            Gem gem,
            GemDescriptor desc,
            int q0,
            int q1,
            int l0,
            int l1,
            FinalStats curStats,
            FinalStats nextStats,
            float curBonusHp,
            float nextBonusHp,
            PlayerEpochSnapshot epoch,
            Hero hero,
            GemUpgradeProfile p)
        {
            if (desc.CooldownKind == GemCooldownKind.None || string.IsNullOrEmpty(desc.CooldownField)) return;
            float a, b;

            switch (desc.CooldownKind)
            {
                case GemCooldownKind.SkillHaste:
                    if (ReadFieldPair(gem, null, desc.CooldownField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b))
                    {
                        // Gem_L_Paranoia grants skillHaste for 6s after taking damage (uptime-weighted like Se_Gem_R_Panic).
                        float uptime = desc.IsUptimeWeightedHaste ? DefaultParanoiaUptime : 1f;
                        p.OldCdFactor = 1f / Math.Max(0.05f, 1f + a * uptime * 0.01f);
                        p.NewCdFactor = 1f / Math.Max(0.05f, 1f + b * uptime * 0.01f);
                    }
                    return;

                case GemCooldownKind.CooldownAmp:
                    // IL verified (Gem_E_Inversion::OnEquipSkill): SkillBonus.cooldownMultiplier = 1f + GetValue(cooldownAmp)
                    if (ReadFieldPair(gem, null, desc.CooldownField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b))
                    {
                        p.OldCdFactor = Math.Max(0.05f, 1f + a);
                        p.NewCdFactor = Math.Max(0.05f, 1f + b);
                    }
                    return;

                case GemCooldownKind.MissingHealthHaste:
                    // IL verified (Gem_E_Direness::ActiveLogicUpdate):
                    //   maxReducedRatio = 1 - 1 / (1 + maxAbilityHaste * 0.01) = maxAbilityHaste / (100 + maxAbilityHaste)
                    //   cooldownMultiplier = 1 - maxReducedRatio * t, where t = 1 - Clamp01((hpRatio - thr) / (1 - thr))
                    if (ReadFieldPair(gem, null, desc.CooldownField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b))
                    {
                        float t = DefaultDirenessMissingFraction;
                        float thr = 0.5f;
                        if (!string.IsNullOrEmpty(desc.ModifierSecondaryField))
                        {
                            float readThr;
                            if (NativeExpressionEvaluator.TryReadField(gem, null, desc.ModifierSecondaryField, l0, curStats, curBonusHp, out readThr)
                                && readThr > 0f && readThr < 0.99f)
                            {
                                thr = readThr;
                            }
                        }
                        if (hero != null && hero.Status != null && hero.isInCombat && hero.Status.maxHealth > 1.01f)
                        {
                            float hpRatio = hero.Status.currentHealth / hero.Status.maxHealth;
                            float norm = (hpRatio - thr) / Math.Max(0.01f, 1f - thr);
                            if (norm < 0f) norm = 0f;
                            else if (norm > 1f) norm = 1f;
                            t = 1f - norm;
                        }
                        float maxRed0 = a / Math.Max(1f, 100f + a);
                        float maxRed1 = b / Math.Max(1f, 100f + b);
                        p.OldCdFactor = Math.Max(0.05f, 1f - maxRed0 * t);
                        p.NewCdFactor = Math.Max(0.05f, 1f - maxRed1 * t);
                    }
                    return;

                case GemCooldownKind.BurningHaste:
                    // Out-of-combat shrines have _burningEnemies == 0; clamp to >= 1 so preview never collapses to 0%.
                    {
                        float burning = ReadRuntimeValue(epoch, gem, "burning", 1f);
                        if (burning < 1f) burning = 1f;
                        if (ReadFieldPair(gem, null, desc.CooldownField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b))
                        {
                            p.OldCdFactor = 1f / Math.Max(0.05f, 1f + a * burning * 0.01f);
                            p.NewCdFactor = 1f / Math.Max(0.05f, 1f + b * burning * 0.01f);
                        }
                        return;
                    }

                case GemCooldownKind.BurstChargeOnly:
                    // IL verified (Gem_E_Virtuousness + AbilityTrigger.LogicUpdate):
                    // Charges recharge sequentially one at a time -> burst capacity ONLY, NOT sustained CDR!
                    {
                        p.IsBurstChargeOnly = true;
                        float req;
                        if (NativeExpressionEvaluator.TryReadField(gem, null, desc.CooldownField, l0, curStats, curBonusHp, out req) && req >= 1f)
                        {
                            p.AddedChargesCur = 1 + (int)Math.Floor(q0 / req);
                            p.AddedChargesNext = 1 + (int)Math.Floor(q1 / req);
                        }
                        return;
                    }

                case GemCooldownKind.CompanionSkillHaste:
                    if (!string.IsNullOrEmpty(desc.CooldownCompanionType)
                        && ReadFieldPair(null, desc.CooldownCompanionType, desc.CooldownField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b))
                    {
                        p.OldCdFactor = 1f / Math.Max(0.05f, 1f + a * DefaultPanicUptime * 0.01f);
                        p.NewCdFactor = 1f / Math.Max(0.05f, 1f + b * DefaultPanicUptime * 0.01f);
                    }
                    return;

                case GemCooldownKind.FlatRefundOnEvent:
                    ExtractFlatRefundCooldown(gem, desc, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, epoch, p);
                    return;
            }
        }

        private static void ExtractFlatRefundCooldown(
            Gem gem,
            GemDescriptor desc,
            int l0,
            int l1,
            FinalStats curStats,
            FinalStats nextStats,
            float curBonusHp,
            float nextBonusHp,
            PlayerEpochSnapshot epoch,
            GemUpgradeProfile p)
        {
            float a, b;
            bool ok = !string.IsNullOrEmpty(desc.CooldownCompanionType)
                ? ReadFieldPair(null, desc.CooldownCompanionType, desc.CooldownField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b)
                : ReadFieldPair(gem, null, desc.CooldownField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b);
            if (!ok) return;

            if (desc.GemTypeName == "Gem_R_Epiphany")
            {
                // IL verified (Gem_R_Epiphany::get_refundCooldownRatio / OnCastComplete):
                // refundCooldownRatio = 1 - 1/(1 + GetValue(refundAmount)) -> remaining fraction = 1/(1 + r),
                // ONLY applies when bound skill.type == SkillType.Ultimate!
                p.UltimateOnlyCdr = true;
                if (gem.skill != null && gem.skill.type != SkillType.Ultimate)
                {
                    return;
                }
                p.OldCdFactor = 1f / Math.Max(0.05f, 1f + Math.Max(0f, a));
                p.NewCdFactor = 1f / Math.Max(0.05f, 1f + Math.Max(0f, b));
                return;
            }

            if (desc.GemTypeName == "Gem_R_Flow")
            {
                // IL verified (Gem_R_Flow::OnOwnerDealDamage):
                // On any Light damage, refunds reduceRatio * procCoeff * (isUlt ? ultRatio(0.4) : 1f).
                float ultRatio = 0.4f;
                object urObj = NativeExpressionEvaluator.ReadFieldPath(gem, "ultRatio");
                if (urObj is float && (float)urObj > 0.01f) ultRatio = (float)urObj;
                bool isUlt = gem.skill != null && gem.skill.type == SkillType.Ultimate;
                float mult = isUlt ? ultRatio : 1f;
                p.OldCdFactor = 1f / Math.Max(0.05f, 1f + Math.Max(0f, a) * mult * DefaultFlowLightEventsPerCycle);
                p.NewCdFactor = 1f / Math.Max(0.05f, 1f + Math.Max(0f, b) * mult * DefaultFlowLightEventsPerCycle);
                return;
            }

            if (desc.GemTypeName == "Gem_E_Obsidian")
            {
                // IL verified (Se_Gem_E_Obsidian_EmpowerAttack): once per cast, empowered attack refunds reducedCooldown flat seconds.
                float baseCd = 6f;
                if (gem.skill != null && gem.skill.type != SkillType.Ultimate)
                {
                    float readCd = PredictionEngine.GetSkillCooldownOnLevel(gem.skill, Math.Max(1, gem.skill.level));
                    if (readCd > 0.25f) baseCd = readCd;
                }
                float r0 = Math.Max(0f, a) / baseCd;
                float r1 = Math.Max(0f, b) / baseCd;
                float f0 = r0 < 0.85f ? (1f - r0) : (0.15f / (1f + (r0 - 0.85f)));
                float f1 = r1 < 0.85f ? (1f - r1) : (0.15f / (1f + (r1 - 0.85f)));
                p.OldCdFactor = Math.Max(0.05f, f0);
                p.NewCdFactor = Math.Max(0.05f, f1);
                return;
            }

            if (desc.GemTypeName == "Gem_E_Fangs")
            {
                // IL verified (Gem_E_Fangs::EntityEventOnAttackHit): on crit basic attack, refunds cooldownReductionOnCrit flat seconds.
                // Continuous rate: cooldown decays at (1 + lambda * r) sec/sec => T_eff / C = 1 / (1 + lambda * r).
                float baRate0 = EstimateBasicAttackRate(epoch, curStats);
                float asRatio = (curStats.attackSpeedMultiplier > 0.01f && nextStats.attackSpeedMultiplier > 0.01f)
                    ? (nextStats.attackSpeedMultiplier / curStats.attackSpeedMultiplier)
                    : 1f;
                float crit0 = Math.Max(0.25f, Math.Min(1f, curStats.critChance));
                float crit1 = Math.Max(0.25f, Math.Min(1f, nextStats.critChance));
                float lambda0 = baRate0 * crit0;
                float lambda1 = baRate0 * asRatio * crit1;
                p.OldCdFactor = 1f / Math.Max(0.05f, 1f + Math.Max(0f, a) * lambda0);
                p.NewCdFactor = 1f / Math.Max(0.05f, 1f + Math.Max(0f, b) * lambda1);
                return;
            }

            if (desc.GemTypeName == "Gem_R_Momentum")
            {
                // IL verified (Gem_R_Momentum::ReduceCooldown): on attack-effect triggered, refunds reductionAmount * strength flat seconds.
                float baRate0 = EstimateBasicAttackRate(epoch, curStats);
                float asRatio = (curStats.attackSpeedMultiplier > 0.01f && nextStats.attackSpeedMultiplier > 0.01f)
                    ? (nextStats.attackSpeedMultiplier / curStats.attackSpeedMultiplier)
                    : 1f;
                p.OldCdFactor = 1f / Math.Max(0.05f, 1f + Math.Max(0f, a) * baRate0);
                p.NewCdFactor = 1f / Math.Max(0.05f, 1f + Math.Max(0f, b) * baRate0 * asRatio);
                return;
            }

            if (desc.GemTypeName == "Gem_E_Metal")
            {
                // IL verified (Gem_E_Metal::KillCallback): on enemy kill, refunds cooldownReduction flat seconds.
                p.OldCdFactor = 1f / Math.Max(0.05f, 1f + Math.Max(0f, a) * DefaultMetalKillsPerSecond);
                p.NewCdFactor = 1f / Math.Max(0.05f, 1f + Math.Max(0f, b) * DefaultMetalKillsPerSecond);
                return;
            }
        }

        private static float EstimateBasicAttackRate(PlayerEpochSnapshot epoch, FinalStats stats)
        {
            if (epoch != null && epoch.Slots != null)
            {
                SlotEpochStats ba;
                if (epoch.Slots.TryGetValue(SkillSlotIds.BasicAttack, out ba) && ba != null && ba.DirectHits >= 3)
                {
                    float sec = ba.EffectiveSlotSeconds(Math.Max(1f, epoch.ActiveCombatSeconds));
                    float rate = ba.DirectHits / sec;
                    if (rate >= 0.3f && rate <= 12f) return rate;
                }
            }
            float atkSpd = stats.attackSpeedMultiplier > 0.1f ? stats.attackSpeedMultiplier : 1f;
            return 1.2f * atkSpd;
        }

        private static void ExtractModifier(
            Gem gem,
            GemDescriptor desc,
            int q0,
            int q1,
            int l0,
            int l1,
            FinalStats curStats,
            FinalStats nextStats,
            float curBonusHp,
            float nextBonusHp,
            PlayerEpochSnapshot epoch,
            Hero hero,
            GemUpgradeProfile p)
        {
            if (desc.ModifierKind == GemModifierKind.None || string.IsNullOrEmpty(desc.ModifierField)) return;
            float a, b;

            switch (desc.ModifierKind)
            {
                case GemModifierKind.DirectAmp:
                    if (ReadFieldPair(gem, null, desc.ModifierField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b))
                    {
                        p.CurModValue = a;
                        p.NextModValue = b;
                    }
                    if (!string.IsNullOrEmpty(desc.ModifierSecondaryField))
                    {
                        float la0, la1;
                        if (ReadFieldPair(gem, null, desc.ModifierSecondaryField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out la0, out la1))
                        {
                            p.LightAmpOverride = la0;
                            p.LightAmpOverrideNext = la1;
                        }
                    }
                    return;

                case GemModifierKind.Reduction:
                    p.IsReductionMod = true;
                    if (ReadFieldPair(gem, null, desc.ModifierField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b))
                    {
                        p.CurModValue = a;
                        p.NextModValue = b;
                    }
                    return;

                case GemModifierKind.FlatBonus:
                    if (ReadFieldPair(gem, null, desc.ModifierField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b))
                    {
                        p.CurFlatBonus = a;
                        p.NextFlatBonus = b;
                    }
                    return;

                case GemModifierKind.MaxHealthAmp:
                    // IL verified (Gem_E_Might::ActiveLogicUpdate / Amplify):
                    // _currentDamageAmp = (maxHealth / unitHealthAmount) * GetValue(dmgAmpPerUnitHealth) — NO * 0.01f!
                    {
                        float unitHp;
                        if (!string.IsNullOrEmpty(desc.ModifierSecondaryField)
                            && NativeExpressionEvaluator.TryReadField(gem, null, desc.ModifierSecondaryField, l0, curStats, curBonusHp, out unitHp)
                            && unitHp > 0.001f
                            && ReadFieldPair(gem, null, desc.ModifierField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b))
                        {
                            p.CurModValue = (curStats.maxHealth / unitHp) * a;
                            p.NextModValue = (nextStats.maxHealth / unitHp) * b;
                        }
                        return;
                    }

                case GemModifierKind.CritChanceAmp:
                    if (ReadFieldPair(gem, null, desc.ModifierField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b))
                    {
                        p.CurModValue = a * curStats.critChance;
                        p.NextModValue = b * nextStats.critChance;
                    }
                    return;

                case GemModifierKind.MoveSpeedAmp:
                    if (ReadFieldPair(gem, null, desc.ModifierField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b))
                    {
                        p.CurModValue = Math.Max(0f, curStats.movementSpeedMultiplier - 1f) * a;
                        p.NextModValue = Math.Max(0f, nextStats.movementSpeedMultiplier - 1f) * b;
                    }
                    return;

                case GemModifierKind.StackAmp:
                    ExtractStackAmp(gem, desc, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, epoch, p);
                    return;

                case GemModifierKind.BurningAmp:
                    {
                        float burning = ReadRuntimeValue(epoch, gem, "burning", 1f);
                        if (burning < 1f) burning = 1f;
                        if (ReadFieldPair(gem, null, desc.ModifierField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b))
                        {
                            p.CurModValue = a * burning;
                            p.NextModValue = b * burning;
                        }
                        return;
                    }

                case GemModifierKind.GoldAmp:
                    // IL verified (Gem_L_HeartOfGold::get_currentAmp): (gold / 100f) * GetValue(ampPerHundredGold)
                    {
                        int gold = ResolveHeroGold(gem, hero);
                        float units = Math.Max(0f, gold / 100f);
                        if (ReadFieldPair(gem, null, desc.ModifierField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b))
                        {
                            p.CurModValue = a * units;
                            p.NextModValue = b * units;
                        }
                        return;
                    }

                case GemModifierKind.FireStackAmp:
                    // IL verified (Gem_U_EternalFlame::Processor): victim.Status.fireStack * GetValue(ampPerFireStack)
                    if (ReadFieldPair(gem, null, desc.ModifierField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b))
                    {
                        p.CurModValue = a * DefaultEternalFlameStacks;
                        p.NextModValue = b * DefaultEternalFlameStacks;
                    }
                    return;
            }
        }

        private static void ExtractStackAmp(
            Gem gem,
            GemDescriptor desc,
            int l0,
            int l1,
            FinalStats curStats,
            FinalStats nextStats,
            float curBonusHp,
            float nextBonusHp,
            PlayerEpochSnapshot epoch,
            GemUpgradeProfile p)
        {
            float a, b;
            if (desc.GemTypeName == "Gem_R_Crucible")
            {
                // Out of combat _stacks is 0 after casting; fall back to representative mid-stack count.
                float stacks = ReadRuntimeValue(epoch, gem, "stack", 0f);
                if (stacks <= 0f) stacks = DefaultCrucibleFallbackStacks;
                if (ReadFieldPair(gem, null, desc.ModifierField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b))
                {
                    float v0 = a * stacks;
                    float v1 = b * stacks;
                    float max0, max1;
                    if (!string.IsNullOrEmpty(desc.ModifierSecondaryField)
                        && ReadFieldPair(gem, null, desc.ModifierSecondaryField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out max0, out max1))
                    {
                        if (max0 > 0f) v0 = Math.Min(v0, max0);
                        if (max1 > 0f) v1 = Math.Min(v1, max1);
                    }
                    p.CurModValue = v0;
                    p.NextModValue = v1;
                }
                return;
            }

            if (desc.GemTypeName == "Gem_L_DivineFaith")
            {
                float perStack;
                if (!NativeExpressionEvaluator.TryReadField(gem, null, desc.ModifierField, l0, curStats, curBonusHp, out perStack) || perStack <= 0f)
                {
                    return;
                }
                float max0 = 0f, max1 = 0f;
                bool hasMax = !string.IsNullOrEmpty(desc.ModifierSecondaryField)
                    && ReadFieldPair(gem, null, desc.ModifierSecondaryField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out max0, out max1);

                float stacks = ReadRuntimeValue(epoch, gem, "stack", 0f);
                if (stacks <= 0f)
                {
                    object stObj = NativeExpressionEvaluator.ReadFieldPath(gem, "currentStack");
                    if (stObj is int) stacks = (int)stObj;
                    else if (stObj is float) stacks = (float)stObj;
                }

                if (l0 == l1)
                {
                    // Socket evaluation: use actual stacks if farmed, else conservative 50% of cap for unequipped/fresh gem.
                    float effStacks = stacks > 0f ? stacks : (hasMax ? max0 * 0.5f : 10f);
                    p.CurModValue = perStack * effStacks;
                    p.NextModValue = p.CurModValue;
                }
                else if (hasMax && stacks >= max0 - 0.5f && max1 > max0)
                {
                    // Upgrade unlocks higher Faith cap when near/at current cap.
                    p.CurModValue = perStack * max0;
                    p.NextModValue = perStack * max1;
                }
                else
                {
                    p.CurModValue = perStack * stacks;
                    p.NextModValue = perStack * stacks;
                }
                return;
            }

            if (desc.GemTypeName == "Gem_E_Omega")
            {
                // Gem_E_Omega: maxChargeAmount scales total amp across maxChargeCount (20) stacks.
                if (ReadFieldPair(gem, null, desc.ModifierField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b))
                {
                    float frac = DefaultOmegaChargeFraction;
                    if (gem.numberDisplay.HasValue && gem.numberDisplay.Value > 0)
                    {
                        float maxCnt;
                        if (NativeExpressionEvaluator.TryReadField(gem, null, desc.ModifierSecondaryField, l0, curStats, curBonusHp, out maxCnt) && maxCnt > 0f)
                        {
                            frac = Math.Max(0.15f, Math.Min(1f, gem.numberDisplay.Value / maxCnt));
                        }
                    }
                    p.CurModValue = a * frac;
                    p.NextModValue = b * frac;
                }
            }
        }

        private static void ExtractProc(
            Gem gem,
            GemDescriptor desc,
            int q0,
            int q1,
            int l0,
            int l1,
            FinalStats curStats,
            FinalStats nextStats,
            float curBonusHp,
            float nextBonusHp,
            GemUpgradeProfile p)
        {
            if (string.IsNullOrEmpty(desc.ProcDamageField)) return;
            float a, b;
            bool ok = !string.IsNullOrEmpty(desc.ProcPrefabType)
                ? ReadFieldPair(null, desc.ProcPrefabType, desc.ProcDamageField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b)
                : ReadFieldPair(gem, null, desc.ProcDamageField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b);
            if (!ok) return;

            // Optional secondary proc damage field (e.g., Charcoal fireDamage, Wound explodeDamage)
            if (!string.IsNullOrEmpty(desc.ProcSecondaryDamageField))
            {
                float a2, b2;
                bool ok2 = !string.IsNullOrEmpty(desc.ProcPrefabType)
                    ? ReadFieldPair(null, desc.ProcPrefabType, desc.ProcSecondaryDamageField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a2, out b2)
                    : ReadFieldPair(gem, null, desc.ProcSecondaryDamageField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a2, out b2);
                if (ok2)
                {
                    if (desc.GemTypeName == "Gem_C_Charcoal")
                    {
                        // Charcoal picks fireDamage when bound skill is Fire (incl. multi-element St_R_Smite), otherwise normalDamage
                        bool isFire = gem.skill != null && ColdStartSolver.TagsMatchElement((int)gem.skill.tags, GemRegistry.ElementFire);
                        if (isFire)
                        {
                            a = a2;
                            b = b2;
                        }
                    }
                    else if (desc.GemTypeName == "Gem_R_Wound")
                    {
                        // IL verified (Se_Gem_R_Wound_Wounded::OwnerAttacked): explodeStage=3 deals (explodeStage-1)=2x hitDamage + 1x explodeDamage.
                        int explodeStage = 3;
                        object prefab = NativeExpressionEvaluator.GetResourcePrefab("Se_Gem_R_Wound_Wounded");
                        object stObj = prefab != null ? NativeExpressionEvaluator.ReadFieldPath(prefab, "explodeStage") : null;
                        if (stObj is int && (int)stObj >= 2) explodeStage = (int)stObj;
                        int hitRepeats = Math.Max(1, explodeStage - 1);
                        a = a * hitRepeats + a2;
                        b = b * hitRepeats + b2;
                    }
                    else
                    {
                        a += a2;
                        b += b2;
                    }
                }
            }

            // Optional quality-scaling hit count / fire rate on Gem (Blade.baseCount, Scorched.maxCount, Thunder.maxCharge, Insight.maxHitCount, Spiral.shootSpeed)
            if (!string.IsNullOrEmpty(desc.ProcCountFieldOnGem))
            {
                float c0, c1;
                if (ReadFieldPair(gem, null, desc.ProcCountFieldOnGem, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out c0, out c1)
                    && c0 > 0.001f && c1 > 0.001f)
                {
                    if (desc.GemTypeName == "Gem_R_Spiral")
                    {
                        // IL verified (Gem_R_Spiral::ActiveLogicUpdate): shootSpeed clamped to maxShootSpeed.
                        object maxObj = NativeExpressionEvaluator.ReadFieldPath(gem, "maxShootSpeed");
                        if (maxObj is float && (float)maxObj > 0.001f)
                        {
                            float maxSpd = (float)maxObj;
                            if (c0 > maxSpd) c0 = maxSpd;
                            if (c1 > maxSpd) c1 = maxSpd;
                        }
                    }
                    a *= c0;
                    b *= c1;
                    p.ProcCountRatio *= (c1 / c0);
                }
            }

            // Gem_R_Shock: chain hit count scales with critChance (IL verified).
            if (desc.GemTypeName == "Gem_R_Shock" && Math.Abs(nextStats.critChance - curStats.critChance) > 0.0001f)
            {
                int h0 = EstimateShockHitCount(gem, curStats.critChance);
                int h1 = EstimateShockHitCount(gem, nextStats.critChance);
                if (h0 > 0 && h1 > 0 && h0 != h1)
                {
                    float rHit = (float)h1 / h0;
                    a *= h0;
                    b *= h1;
                    p.ProcCountRatio *= rHit;
                }
            }

            p.CurRawProcRatio = a;

            if (desc.ScalesWithRicochetChance)
            {
                // IL verified (Gem_R_Ricochet::get_ricochetChance): 1 - 1 / (1 + quality * 0.01f)
                float p0 = 1f - 1f / (1f + q0 * 0.01f);
                float p1 = 1f - 1f / (1f + q1 * 0.01f);
                p.CurProcProb = p0;
                if (p0 > 0.0001f) p.ProcCountRatio *= (p1 / p0);
                p.CurProcValue = a * p0;
                p.NextProcValue = b * p1;
                return;
            }

            p.CurProcValue = a;
            p.NextProcValue = b;
        }

        private static void ExtractSupport(
            Gem gem,
            GemDescriptor desc,
            int q0,
            int q1,
            int l0,
            int l1,
            FinalStats curStats,
            FinalStats nextStats,
            float curBonusHp,
            float nextBonusHp,
            GemUpgradeProfile p)
        {
            float a, b;
            if (!string.IsNullOrEmpty(desc.HealField))
            {
                bool ok = !string.IsNullOrEmpty(desc.HealPrefabType)
                    ? ReadFieldPair(null, desc.HealPrefabType, desc.HealField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b)
                    : ReadFieldPair(gem, null, desc.HealField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b);
                if (ok)
                {
                    if (desc.GemTypeName == "Gem_U_SoulPrison")
                    {
                        // IL verified (Se_Gem_U_SoulPrison_DeathInterrupt::<OnCreate>b__3_1):
                        // Heal(healPerQuality).ApplyRawMultiplier(gem.quality)
                        a *= Math.Max(1, q0);
                        b *= Math.Max(1, q1);
                    }
                    p.CurHealValue = a;
                    p.NextHealValue = b;
                }
            }

            if (!string.IsNullOrEmpty(desc.ShieldField))
            {
                bool ok = !string.IsNullOrEmpty(desc.ShieldPrefabType)
                    ? ReadFieldPair(null, desc.ShieldPrefabType, desc.ShieldField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b)
                    : ReadFieldPair(gem, null, desc.ShieldField, l0, l1, curStats, nextStats, curBonusHp, nextBonusHp, out a, out b);
                if (ok)
                {
                    p.CurShieldValue = a;
                    p.NextShieldValue = b;
                }
            }

            if (desc.ScalesWithAbyssChance)
            {
                // IL verified (Gem_R_Abyss::get_atkEffectChance): 1 - 1 / (1 + quality * 0.0075f)
                p.CurBuffValue = 1f - 1f / (1f + q0 * 0.0075f);
                p.NextBuffValue = 1f - 1f / (1f + q1 * 0.0075f);
            }
        }

        private static void ScanFallbackScalingFields(
            Gem gem,
            string key,
            int l0,
            int l1,
            FinalStats curStats,
            FinalStats nextStats,
            float curBonusHp,
            float nextBonusHp,
            GemUpgradeProfile p)
        {
            FieldInfo[] fields = NativeExpressionEvaluator.EnumerateTypeScalingFields(gem.GetType());
            for (int i = 0; i < fields.Length; i++)
            {
                string rawName = fields[i].Name;
                if (GemRegistry.IsNonOffensiveField(key, rawName)) continue;

                string fn = rawName.ToLowerInvariant();
                object raw;
                try { raw = fields[i].GetValue(gem); } catch { continue; }
                float v0, v1;
                if (!NativeExpressionEvaluator.TryConvertScaling(raw, l0, curStats, curBonusHp, out v0)) continue;
                if (!NativeExpressionEvaluator.TryConvertScaling(raw, l1, nextStats, nextBonusHp, out v1)) continue;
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

        private static bool ReadFieldPair(
            object contextObj,
            string explicitTypeName,
            string fieldPath,
            int l0,
            int l1,
            FinalStats curStats,
            FinalStats nextStats,
            float curBonusHp,
            float nextBonusHp,
            out float v0,
            out float v1)
        {
            v0 = 0f;
            v1 = 0f;
            if (!string.IsNullOrEmpty(explicitTypeName))
            {
                if (!GemRegistry.TryReadCompanionScaling(explicitTypeName, fieldPath, l0, curStats, curBonusHp, out v0)) return false;
                if (!GemRegistry.TryReadCompanionScaling(explicitTypeName, fieldPath, l1, nextStats, nextBonusHp, out v1)) return false;
                return true;
            }
            if (!NativeExpressionEvaluator.TryReadField(contextObj, null, fieldPath, l0, curStats, curBonusHp, out v0)) return false;
            if (!NativeExpressionEvaluator.TryReadField(contextObj, null, fieldPath, l1, nextStats, nextBonusHp, out v1)) return false;
            return true;
        }

        private static int ResolveHeroGold(Gem gem, Hero hero)
        {
            try
            {
                if (gem != null && gem.owner != null && gem.owner.owner != null) return gem.owner.owner.gold;
                if (hero != null && hero.owner != null) return hero.owner.gold;
                if (DewPlayer.local != null) return DewPlayer.local.gold;
            }
            catch
            {
            }
            return 0;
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
