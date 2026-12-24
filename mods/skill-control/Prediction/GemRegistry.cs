using System;
using System.Collections.Generic;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Scope of an essence's gameplay effects relative to its socketed Memory.
    /// </summary>
    public enum GemEffectScope
    {
        /// <summary>Effects depend on or apply exclusively to the bound Memory.</summary>
        SlotLocal = 0,
        /// <summary>Has both a global hero passive/trigger AND a bound-Memory effect (still socket-sensitive).</summary>
        Hybrid = 1,
        /// <summary>100% socket-agnostic; placing in any slot yields identical behavior.</summary>
        Global = 2,
    }

    public enum GemCooldownKind
    {
        None = 0,
        /// <summary>1 / (1 + skillHaste * 0.01f): Efficiency, Paranoia, Lightweight.</summary>
        SkillHaste = 1,
        /// <summary>1 + cooldownAmp (increases cooldown!): Inversion.</summary>
        CooldownAmp = 2,
        /// <summary>Missing-HP linear reducedRatio cap: Direness.</summary>
        MissingHealthHaste = 3,
        /// <summary>1 / (1 + skillHastePerBurning * burning * 0.01f): Embertail.</summary>
        BurningHaste = 4,
        /// <summary>Adds maxCharges burst capacity only, NOT sustained cast rate: Virtuousness.</summary>
        BurstChargeOnly = 5,
        /// <summary>Skill haste ScalingValue on companion StatusEffect: Panic (Se_Gem_R_Panic.memoryHaste).</summary>
        CompanionSkillHaste = 6,
        /// <summary>Flat seconds or ratio refunded on combat events (kill/attack/crit/cast/element): Metal, Momentum, Fangs, Opportunity, Epiphany, Flow, Obsidian.</summary>
        FlatRefundOnEvent = 7,
    }

    public enum GemModifierKind
    {
        None = 0,
        /// <summary>Standard multiplicative damage amp (1 + v): Sulfur, Inversion, Shatter, Overload, Contempt, Predation, Bleak, Confidence, Lethality, Vengeance.</summary>
        DirectAmp = 1,
        /// <summary>Standard damage reduction (1 - v): Apathy, Lightweight, Blossom.</summary>
        Reduction = 2,
        /// <summary>Flat added damage (+v): Talc.</summary>
        FlatBonus = 3,
        /// <summary>(maxHealth / unitHealthAmount) * dmgAmpPerUnitHealth (NO * 0.01f): Might.</summary>
        MaxHealthAmp = 4,
        /// <summary>dmgAmpCritConversionRatio * critChance: Umbra.</summary>
        CritChanceAmp = 5,
        /// <summary>max(0, moveSpeedMultiplier - 1) * dmgPerMoveSpeedRatio: Slippery.</summary>
        MoveSpeedAmp = 6,
        /// <summary>Stack-scaled amp: Crucible, DivineFaith, Omega.</summary>
        StackAmp = 7,
        /// <summary>ampPerBurning * burningEnemies: Embertail.</summary>
        BurningAmp = 8,
        /// <summary>(gold / 100f) * ampPerHundredGold: HeartOfGold.</summary>
        GoldAmp = 9,
        /// <summary>fireStacks * ampPerFireStack: EternalFlame.</summary>
        FireStackAmp = 10,
    }

    /// <summary>
    /// IL-verified descriptor for a Shape of Dreams essence (all 105 Dew.Contents.dll Gem subclasses).
    /// </summary>
    public sealed class GemDescriptor
    {
        public string GemTypeName;
        public GemEffectScope Scope;

        public bool RequiresCdr;
        public bool IsBurstChargeOnly;
        public bool IsRepeatModifier;
        public bool IsConditionalMod;
        public bool HasQualityScalingStats;

        /// <summary>True when the essence's damage/taken-damage modifier hooks owner globally rather than bound skill only (Apathy, Flexibility).</summary>
        public bool IsGlobalModifier;
        /// <summary>True when the essence's proc triggers globally (take-dmg, take-heal, periodic, basic-attack) rather than on bound skill hits/casts.</summary>
        public bool IsGlobalProc;
        /// <summary>True when the essence's proc scales with Basic Attack cadence / Attack Speed (Embertail, Fangs, Crimson, Shock).</summary>
        public bool IsBasicAttackProc;
        /// <summary>True when the essence's slot-local proc triggers on skill cast rather than on each damage hit.</summary>
        public bool TriggersOnCast;
        /// <summary>True when InternalCooldownSeconds applies only to the heal hook, not the damage proc (GlacialCore).</summary>
        public bool HealOnlyInternalCooldown;
        /// <summary>True when SkillHaste is conditional/duration-limited (e.g. Paranoia 6s after taking damage) rather than 100% permanent.</summary>
        public bool IsUptimeWeightedHaste;
        /// <summary>True when the essence scales with Gem_R_Abyss's hyperbolic attack-effect chance 1 - 1/(1 + quality * 0.0075f).</summary>
        public bool ScalesWithAbyssChance;

        /// <summary>-1 none, 0 Fire, 1 Cold, 2 Light, 3 Dark, -2 Invert.</summary>
        public int ConvertElement;
        /// <summary>-1 none, 0 Fire, 1 Cold, 2 Light, 3 Dark.</summary>
        public int SynergyElement;
        public float InternalCooldownSeconds;

        public GemCooldownKind CooldownKind;
        public string CooldownField;
        public string CooldownCompanionType;

        public GemModifierKind ModifierKind;
        public string ModifierField;
        public string ModifierSecondaryField;
        public bool IsReductionMod;

        /// <summary>Companion Ai_Gem_* / Se_Gem_* / Ai_R_* / Ai_E_* prefab type name (null if field lives on Gem itself).</summary>
        public string ProcPrefabType;
        public string ProcDamageField;
        public string ProcSecondaryDamageField;
        public string ProcCountFieldOnGem;
        public bool IsAmountChain;
        public bool IsOtherTarget;
        public bool ScalesWithRicochetChance;

        public string HealPrefabType;
        public string HealField;
        public bool HealIsExcessOnly;

        public string ShieldPrefabType;
        public string ShieldField;

        public string BuffPrefabType;
        public string BuffField;

        public GemDescriptor(string gemTypeName, GemEffectScope scope)
        {
            GemTypeName = gemTypeName;
            Scope = scope;
            ConvertElement = -1;
            SynergyElement = -1;
        }
    }

    /// <summary>
    /// Single source of truth for all 105 Shape of Dreams essences (verified against Dew.Contents.dll IL).
    /// Unifies scope classification, companion Ai_Gem_*/Se_Gem_* prefab scaling fields,
    /// cooldown/modifier/proc/heal/shield mappings, and non-offensive fallback exclusions.
    /// </summary>
    public static class GemRegistry
    {
        public const int ElementNone = -1;
        public const int ElementFire = 0;
        public const int ElementCold = 1;
        public const int ElementLight = 2;
        public const int ElementDark = 3;
        public const int ElementInvert = -2;

        private static readonly Dictionary<string, GemDescriptor> Descriptors =
            new Dictionary<string, GemDescriptor>(128, StringComparer.Ordinal);

        private static readonly HashSet<string> GlobalNonOffensiveFields =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "critampmaxvalue",
                "castdamagehpratio",
                "dmgdivideamount",
                "dmgreduceamount",
                "currenthpsacrificeratio",
                "cooldownamp",
                "cooldowntime",
                "ratelimittime",
                "ratelimitcount",
                "damagereduction",
                "reduceddamageratio",
                "sacrificedquality",
                "spentgoldratio",
                "healamp",
                "healamppercoldskill",
                "shieldamponlowhp",
                "healmaxhpratio",
                "healmaxhealthratio",
                "shieldhpratio",
                "shieldamount",
                "shieldratio",
                "fireampbonus",
                "healthbonus",
                "armoramount",
                "addedarmoramount",
                "armorflatamount",
                "armorperhit",
                "maxstacks",
                "maxchargecount",
                "requiredqualitypercharge",
            };

        private static readonly HashSet<string> PerGemNonOffensiveFields =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Gem_E_Domination::critAmpMaxValue",
                "Gem_L_Supersymmetry::castDamageHpRatio",
                "Gem_E_Flexibility::dmgDivideAmount",
                "Gem_L_SuppressedArcanum::currentHpSacrificeRatio",
                "Gem_E_Inversion::cooldownAmp",
                "Gem_E_Apathy::reducedDamageRatio",
                "Gem_R_Lightweight::damageReduction",
                "Gem_E_Blossom::damageReduction",
                "Gem_C_Guidance::healAmp",
                "Gem_R_Glass::healAmpPerColdSkill",
                "Gem_C_Sulfur::fireAmpBonus",
            };

        static GemRegistry()
        {
            RegisterAll105Gems();
        }

        public static int Count
        {
            get { return Descriptors.Count; }
        }

        public static GemDescriptor GetDescriptor(string gemTypeName)
        {
            if (string.IsNullOrEmpty(gemTypeName)) return null;
            GemDescriptor desc;
            return Descriptors.TryGetValue(gemTypeName, out desc) ? desc : null;
        }

        public static GemEffectScope GetScope(string gemTypeName)
        {
            GemDescriptor desc = GetDescriptor(gemTypeName);
            return desc != null ? desc.Scope : GemEffectScope.SlotLocal;
        }

        /// <summary>
        /// True ONLY when the essence is 100% socket-agnostic (never depends on bound skill).
        /// Hybrid essences (Sulfur, DivineFaith, Apathy, Might, Crucible, Embertail, etc.) return false
        /// so SocketOptimizer still optimizes their bound-skill component.
        /// </summary>
        public static bool IsGlobalOnly(string gemTypeName)
        {
            return GetScope(gemTypeName) == GemEffectScope.Global;
        }

        /// <summary>
        /// True when the essence has any global hero-level passive/trigger (Global OR Hybrid).
        /// </summary>
        public static bool HasGlobalEffect(string gemTypeName)
        {
            GemEffectScope scope = GetScope(gemTypeName);
            return scope == GemEffectScope.Global || scope == GemEffectScope.Hybrid;
        }

        /// <summary>
        /// Blocks non-offensive / defensive / self-cost fields from ever being misclassified
        /// as offensive damage amps or procs by fallback ScalingValue scanners.
        /// </summary>
        public static bool IsNonOffensiveField(string gemTypeName, string fieldName)
        {
            if (string.IsNullOrEmpty(fieldName)) return true;
            if (GlobalNonOffensiveFields.Contains(fieldName)) return true;
            if (!string.IsNullOrEmpty(gemTypeName) && PerGemNonOffensiveFields.Contains(gemTypeName + "::" + fieldName))
            {
                return true;
            }
            return false;
        }

        /// <summary>
        /// Safely evaluates a ScalingValue or numeric field on a companion Ai_Gem_* / Se_Gem_* prefab
        /// using DewResources.GetByShortTypeName (cached via NativeExpressionEvaluator).
        /// </summary>
        public static bool TryReadCompanionScaling(
            string prefabTypeName,
            string fieldName,
            int level,
            FinalStats stats,
            out float value)
        {
            value = 0f;
            if (string.IsNullOrEmpty(prefabTypeName) || string.IsNullOrEmpty(fieldName)) return false;
            return NativeExpressionEvaluator.TryReadField(null, prefabTypeName, fieldName, level, stats, out value);
        }

        /// <summary>
        /// Overload accepting explicit bonus health (accurate under Gem_L_Supersymmetry).
        /// </summary>
        public static bool TryReadCompanionScaling(
            string prefabTypeName,
            string fieldName,
            int level,
            FinalStats stats,
            float bonusHp,
            out float value)
        {
            value = 0f;
            if (string.IsNullOrEmpty(prefabTypeName) || string.IsNullOrEmpty(fieldName)) return false;
            return NativeExpressionEvaluator.TryReadField(null, prefabTypeName, fieldName, level, stats, bonusHp, out value);
        }

        public static ICollection<GemDescriptor> GetAllDescriptors()
        {
            return Descriptors.Values;
        }

        private static GemDescriptor Reg(string typeName, GemEffectScope scope)
        {
            GemDescriptor d = new GemDescriptor(typeName, scope);
            Descriptors[typeName] = d;
            return d;
        }

        private static void RegisterAll105Gems()
        {
            GemDescriptor d;

            // ================= COMMON (18) =================

            // 1. Gem_C_CamillasGiftRuined (inert ruined state)
            Reg("Gem_C_CamillasGiftRuined", GemEffectScope.Global);

            // 2. Gem_C_Charcoal: OnDealDamage -> Ai_Gem_C_Charcoal_Projectile[normalDamage, fireDamage]
            d = Reg("Gem_C_Charcoal", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_Gem_C_Charcoal_Projectile";
            d.ProcDamageField = "normalDamage";
            d.ProcSecondaryDamageField = "fireDamage";
            d.SynergyElement = ElementFire;

            // 3. Gem_C_Confidence: OnEquipSkill dmgAmp to nearby enemies (OnEquipGem is client range FX only)
            d = Reg("Gem_C_Confidence", GemEffectScope.SlotLocal);
            d.ModifierKind = GemModifierKind.DirectAmp;
            d.ModifierField = "dmgAmp";
            d.IsConditionalMod = true;

            // 4. Gem_C_Efficiency: OnEquipSkill skillHaste
            d = Reg("Gem_C_Efficiency", GemEffectScope.SlotLocal);
            d.CooldownKind = GemCooldownKind.SkillHaste;
            d.CooldownField = "skillHaste";
            d.RequiresCdr = true;

            // 5. Gem_C_Guidance: OnEquipSkill healAmp + OnDoHeal converts discardedAmount (excess heal) * shieldRatio
            d = Reg("Gem_C_Guidance", GemEffectScope.SlotLocal);
            d.HealField = "healAmp";
            d.HealIsExcessOnly = true;
            d.ShieldField = "shieldRatio";

            // 6. Gem_C_Lethality: OnEquipSkill dmgAmp vs >=70% HP targets
            d = Reg("Gem_C_Lethality", GemEffectScope.SlotLocal);
            d.ModifierKind = GemModifierKind.DirectAmp;
            d.ModifierField = "dmgAmp";
            d.IsConditionalMod = true;

            // 7. Gem_C_Love: OnDoHeal -> Se_Gem_C_Love[bonusAmount]
            d = Reg("Gem_C_Love", GemEffectScope.SlotLocal);
            d.BuffPrefabType = "Se_Gem_C_Love";
            d.BuffField = "bonusAmount";

            // 8. Gem_C_Nap: OnDealDamage stunChance
            d = Reg("Gem_C_Nap", GemEffectScope.SlotLocal);
            d.BuffField = "stunChance";

            // 9. Gem_C_Quicksilver: OnCastComplete/OnDealDamage -> Se_Gem_C_Quicksilver[speedAmount] (Fire bonus)
            d = Reg("Gem_C_Quicksilver", GemEffectScope.SlotLocal);
            d.BuffPrefabType = "Se_Gem_C_Quicksilver";
            d.BuffField = "speedAmount";
            d.SynergyElement = ElementFire;

            // 10. Gem_C_Regeneration: OnCastComplete -> Se_Gem_Regeneration[healPerTick]
            d = Reg("Gem_C_Regeneration", GemEffectScope.SlotLocal);
            d.HealPrefabType = "Se_Gem_Regeneration";
            d.HealField = "healPerTick";

            // 11. Gem_C_Responsibility: OnCastCompleteBeforePrepare (8s ICD) -> totalDamage
            d = Reg("Gem_C_Responsibility", GemEffectScope.SlotLocal);
            d.ProcDamageField = "totalDamage";
            d.InternalCooldownSeconds = 8f;
            d.TriggersOnCast = true;

            // 12. Gem_C_Sharp: OnCastComplete -> Ai_Gem_C_Sharp_Arrow[arrowDamage]
            d = Reg("Gem_C_Sharp", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_Gem_C_Sharp_Arrow";
            d.ProcDamageField = "arrowDamage";
            d.TriggersOnCast = true;

            // 13. Gem_C_Shatter: Every 8s empowered cast -> dmgAmp (dmgAmpLight on Light)
            d = Reg("Gem_C_Shatter", GemEffectScope.SlotLocal);
            d.ModifierKind = GemModifierKind.DirectAmp;
            d.ModifierField = "dmgAmp";
            d.ModifierSecondaryField = "dmgAmpLight";
            d.SynergyElement = ElementLight;
            d.InternalCooldownSeconds = 8f;
            d.IsConditionalMod = true;

            // 14. Gem_C_Sulfur: HYBRID (global fireAmpBonus + bound skill Setablazee ampAmount & Fire conversion)
            d = Reg("Gem_C_Sulfur", GemEffectScope.Hybrid);
            d.ConvertElement = ElementFire;
            d.ModifierKind = GemModifierKind.DirectAmp;
            d.ModifierField = "ampAmount";
            d.HasQualityScalingStats = true;

            // 15. Gem_C_Talc: Every 8s empowered cast -> flat addedDamage once per enemy
            d = Reg("Gem_C_Talc", GemEffectScope.SlotLocal);
            d.ModifierKind = GemModifierKind.FlatBonus;
            d.ModifierField = "addedDamage";
            d.InternalCooldownSeconds = 8f;
            d.IsConditionalMod = true;

            // 16. Gem_C_Vengeance: HYBRID (global take-dmg blades Ai_Gem_C_Vengence_Projectile[damage] + bound skill 5s ampAmount)
            d = Reg("Gem_C_Vengeance", GemEffectScope.Hybrid);
            d.ModifierKind = GemModifierKind.DirectAmp;
            d.ModifierField = "ampAmount";
            d.IsConditionalMod = true;
            d.ProcPrefabType = "Ai_Gem_C_Vengence_Projectile";
            d.ProcDamageField = "damage";
            d.IsGlobalProc = true;

            // 17. Gem_C_Void: OnCastComplete -> Ai_Gem_C_Void_Explosion[damage]
            d = Reg("Gem_C_Void", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_Gem_C_Void_Explosion";
            d.ProcDamageField = "damage";
            d.TriggersOnCast = true;

            // 18. Gem_C_Wind: OnCastComplete -> Se_Gem_C_Wind[hasteAmount]
            d = Reg("Gem_C_Wind", GemEffectScope.SlotLocal);
            d.BuffPrefabType = "Se_Gem_C_Wind";
            d.BuffField = "hasteAmount";

            // ================= EPIC (29) =================

            // 19. Gem_E_Aftershock: OnCastComplete -> Ai_E_Aftershock_Damage[dmgFactor] + Se_E_Aftershock_Armor[armorPerHit]
            d = Reg("Gem_E_Aftershock", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_E_Aftershock_Damage";
            d.ProcDamageField = "dmgFactor";
            d.BuffPrefabType = "Se_E_Aftershock_Armor";
            d.BuffField = "armorPerHit";
            d.TriggersOnCast = true;

            // 20. Gem_E_Apathy: HYBRID (global -25% damage on owner.dealtDamageProcessor + bound skill Cold hit -> Se_Gem_E_Apathy_Armor[addedArmorAmount])
            d = Reg("Gem_E_Apathy", GemEffectScope.Hybrid);
            d.ModifierKind = GemModifierKind.Reduction;
            d.ModifierField = "reducedDamageRatio";
            d.IsReductionMod = true;
            d.IsGlobalModifier = true;
            d.SynergyElement = ElementCold;
            d.BuffPrefabType = "Se_Gem_E_Apathy_Armor";
            d.BuffField = "addedArmorAmount";

            // 21. Gem_E_Blossom: OnEquipSkill -70% damageReduction (repeat modifier) + conversionRatio ally heal
            d = Reg("Gem_E_Blossom", GemEffectScope.SlotLocal);
            d.ModifierKind = GemModifierKind.Reduction;
            d.ModifierField = "damageReduction";
            d.IsReductionMod = true;
            d.IsRepeatModifier = true;
            d.HealField = "conversionRatio";

            // 22. Gem_E_Clemency: OnEquipSkill conversionRatio self-heal from damage dealt
            d = Reg("Gem_E_Clemency", GemEffectScope.SlotLocal);
            d.HealField = "conversionRatio";

            // 23. Gem_E_Crimson: GLOBAL (every 4th attack -> Ai_Gem_E_Crimson[dmgFactor, healPerHit])
            d = Reg("Gem_E_Crimson", GemEffectScope.Global);
            d.ProcPrefabType = "Ai_Gem_E_Crimson";
            d.ProcDamageField = "dmgFactor";
            d.HealPrefabType = "Ai_Gem_E_Crimson";
            d.HealField = "healPerHit";
            d.SynergyElement = ElementDark;
            d.IsGlobalProc = true;
            d.IsBasicAttackProc = true;

            // 24. Gem_E_Direness: OnEquipSkill missing-HP cooldown reduction up to maxReducedRatio at 50% HP
            d = Reg("Gem_E_Direness", GemEffectScope.SlotLocal);
            d.CooldownKind = GemCooldownKind.MissingHealthHaste;
            d.CooldownField = "maxAbilityHaste";
            d.ModifierSecondaryField = "maxAbilityHasteHpThreshold";
            d.RequiresCdr = true;

            // 25. Gem_E_Domination: GLOBAL (+20% critChance + stacking critAmp up to critAmpMaxValue)
            d = Reg("Gem_E_Domination", GemEffectScope.Global);
            d.BuffField = "critAmpMaxValue";

            // 26. Gem_E_Fangs: HYBRID (global 4th-atk crit & Ai_Gem_E_Fangs_Projectile[damage] + bound skill cooldownReductionOnCrit)
            d = Reg("Gem_E_Fangs", GemEffectScope.Hybrid);
            d.CooldownKind = GemCooldownKind.FlatRefundOnEvent;
            d.CooldownField = "cooldownReductionOnCrit";
            d.RequiresCdr = true;
            d.ProcPrefabType = "Ai_Gem_E_Fangs_Projectile";
            d.ProcDamageField = "damage";
            d.IsGlobalProc = true;
            d.IsBasicAttackProc = true;

            // 27. Gem_E_Fever: OnDealDamage (Fire-gated) -> Se_Gem_E_Fever_LivingBomb -> Ai_Gem_E_Fever_Explosion[dmgFactor]
            d = Reg("Gem_E_Fever", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_Gem_E_Fever_Explosion";
            d.ProcDamageField = "dmgFactor";
            d.SynergyElement = ElementFire;

            // 28. Gem_E_Flexibility: Slot-dependent (global takenDamageProcessor requires bound skill on CD to stagger taken damage by dmgDivideAmount)
            d = Reg("Gem_E_Flexibility", GemEffectScope.SlotLocal);
            d.BuffField = "dmgDivideAmount";
            d.IsGlobalModifier = true;

            // 29. Gem_E_Insensitivity: OnCastComplete -> Ai_Gem_E_Insensitivity_Bomb[dmgFactor]
            d = Reg("Gem_E_Insensitivity", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_Gem_E_Insensitivity_Bomb";
            d.ProcDamageField = "dmgFactor";
            d.TriggersOnCast = true;

            // 30. Gem_E_Insight: OnDealDamage (3s ICD) -> Ai_Gem_E_Insight_Damage[damage] (maxHitCount) + Se_Gem_E_Insight_Buff[gainedAbilityHaste]
            d = Reg("Gem_E_Insight", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_Gem_E_Insight_Damage";
            d.ProcDamageField = "damage";
            d.ProcCountFieldOnGem = "maxHitCount";
            d.BuffPrefabType = "Se_Gem_E_Insight_Buff";
            d.BuffField = "gainedAbilityHaste";
            d.InternalCooldownSeconds = 3f;

            // 31. Gem_E_Inversion: OnEquipSkill cooldownMultiplier = 1f + cooldownAmp (INCREASES CD!) + dmgAmp + element invert
            d = Reg("Gem_E_Inversion", GemEffectScope.SlotLocal);
            d.ConvertElement = ElementInvert;
            d.CooldownKind = GemCooldownKind.CooldownAmp;
            d.CooldownField = "cooldownAmp";
            d.RequiresCdr = true;
            d.ModifierKind = GemModifierKind.DirectAmp;
            d.ModifierField = "dmgAmp";

            // 32. Gem_E_Metal: HYBRID (global kill hook reduces bound skill cooldown by cooldownReduction)
            d = Reg("Gem_E_Metal", GemEffectScope.Hybrid);
            d.CooldownKind = GemCooldownKind.FlatRefundOnEvent;
            d.CooldownField = "cooldownReduction";
            d.RequiresCdr = true;

            // 33. Gem_E_Might: HYBRID (global healthBonus + bound skill amp = (maxHealth / unitHealthAmount) * dmgAmpPerUnitHealth, NO * 0.01f)
            d = Reg("Gem_E_Might", GemEffectScope.Hybrid);
            d.ModifierKind = GemModifierKind.MaxHealthAmp;
            d.ModifierField = "dmgAmpPerUnitHealth";
            d.ModifierSecondaryField = "unitHealthAmount";
            d.HasQualityScalingStats = true;

            // 34. Gem_E_Obsidian: OnCastComplete -> Se_Gem_E_Obsidian_EmpowerAttack[damage, reducedCooldown]
            d = Reg("Gem_E_Obsidian", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Se_Gem_E_Obsidian_EmpowerAttack";
            d.ProcDamageField = "damage";
            d.CooldownKind = GemCooldownKind.FlatRefundOnEvent;
            d.CooldownCompanionType = "Se_Gem_E_Obsidian_EmpowerAttack";
            d.CooldownField = "reducedCooldown";
            d.RequiresCdr = true;
            d.TriggersOnCast = true;

            // 35. Gem_E_Omega: Finality — stacks while bound skill off CD up to maxChargeCount, empowers cast by maxChargeAmount
            d = Reg("Gem_E_Omega", GemEffectScope.SlotLocal);
            d.ModifierKind = GemModifierKind.StackAmp;
            d.ModifierField = "maxChargeAmount";
            d.ModifierSecondaryField = "maxChargeCount";
            d.IsConditionalMod = true;

            // 36. Gem_E_Opportunity: OnCastComplete (8s ICD) reduces Dodge (HeroSkill.Movement) cooldown by reductionAmount (0 bound-skill CDR)
            d = Reg("Gem_E_Opportunity", GemEffectScope.SlotLocal);
            d.BuffField = "reductionAmount";
            d.InternalCooldownSeconds = 8f;

            // 37. Gem_E_OurStory_Completed: GLOBAL (+statPercentage% AD/AP & dodgeEffectAmp)
            d = Reg("Gem_E_OurStory_Completed", GemEffectScope.Global);
            d.BuffField = "statPercentage";

            // 38. Gem_E_OurStory_Unfinished: GLOBAL (kill tracker -> transforms into Completed)
            Reg("Gem_E_OurStory_Unfinished", GemEffectScope.Global);

            // 39. Gem_E_Overload: OnCastCompleteBeforePrepare sacrifices 20% current HP -> amp dmg/heal
            d = Reg("Gem_E_Overload", GemEffectScope.SlotLocal);
            d.ModifierKind = GemModifierKind.DirectAmp;
            d.ModifierField = "amp";
            d.IsConditionalMod = true;

            // 40. Gem_E_Pain: OnEquipSkill splash damageRatio to nearby enemies
            d = Reg("Gem_E_Pain", GemEffectScope.SlotLocal);
            d.ProcDamageField = "damageRatio";
            d.IsAmountChain = true;
            d.IsOtherTarget = true;

            // 41. Gem_E_Predation: HYBRID (global boss/hunter kill orb pickups + bound skill boss/hunter amp)
            d = Reg("Gem_E_Predation", GemEffectScope.Hybrid);
            d.ModifierKind = GemModifierKind.DirectAmp;
            d.ModifierField = "amp";
            d.IsConditionalMod = true;
            d.BuffPrefabType = "Ai_Gem_E_Predation_Pickup";
            d.BuffField = "addedHealth";

            // 42. Gem_E_Protection: OnCastComplete (5s ICD) -> Se_Gem_E_Protection[armorAmount, armorDuration]
            d = Reg("Gem_E_Protection", GemEffectScope.SlotLocal);
            d.BuffPrefabType = "Se_Gem_E_Protection";
            d.BuffField = "armorAmount";
            d.InternalCooldownSeconds = 5f;

            // 43. Gem_E_Reflex: GLOBAL (on-take-damage 0.4s ICD Ai_Gem_E_Reflex_IceJet[dmgFactor] + Se_Gem_E_Reflex_ArmorBonus[armorFlatAmount])
            d = Reg("Gem_E_Reflex", GemEffectScope.Global);
            d.ProcPrefabType = "Ai_Gem_E_Reflex_IceJet";
            d.ProcDamageField = "dmgFactor";
            d.BuffPrefabType = "Se_Gem_E_Reflex_ArmorBonus";
            d.BuffField = "armorFlatAmount";
            d.InternalCooldownSeconds = 0.4f;
            d.IsGlobalProc = true;

            // 44. Gem_E_Thunder: HYBRID (global any-skill-cast charges up to maxCharge -> released on bound skill cast via Ai_Gem_E_Thunder[damage])
            d = Reg("Gem_E_Thunder", GemEffectScope.Hybrid);
            d.ProcPrefabType = "Ai_Gem_E_Thunder";
            d.ProcDamageField = "damage";
            d.ProcCountFieldOnGem = "maxCharge";
            d.TriggersOnCast = true;

            // 45. Gem_E_Twilight: HYBRID (global basic attacks -> Dark + bound skill consumes 3+ Dark stacks for dmgPerStack & healPerStack)
            d = Reg("Gem_E_Twilight", GemEffectScope.Hybrid);
            d.ProcDamageField = "dmgPerStack";
            d.HealField = "healPerStack";
            d.SynergyElement = ElementDark;

            // 46. Gem_E_Umbra: OnEquipSkill dmgAmpCritConversionRatio * critChance + Dark conversionRatio heal
            d = Reg("Gem_E_Umbra", GemEffectScope.SlotLocal);
            d.ModifierKind = GemModifierKind.CritChanceAmp;
            d.ModifierField = "dmgAmpCritConversionRatio";
            d.HealField = "conversionRatio";
            d.SynergyElement = ElementDark;

            // 47. Gem_E_Virtuousness: OnEquipSkill adds charges (1 + floor(q/150)) — burst capacity ONLY, NOT sustained CDR!
            d = Reg("Gem_E_Virtuousness", GemEffectScope.SlotLocal);
            d.CooldownKind = GemCooldownKind.BurstChargeOnly;
            d.CooldownField = "requiredQualityPerCharge";
            d.IsBurstChargeOnly = true;

            // ================= LEGENDARY (15) =================

            // 48. Gem_L_CamillasGift: GLOBAL (sell gold per zone; breaks below healthThreshold)
            Reg("Gem_L_CamillasGift", GemEffectScope.Global);

            // 49. Gem_L_ChaosApple: Slot-local (replaces bound skill each room with castPerRoomCount charges)
            d = Reg("Gem_L_ChaosApple", GemEffectScope.SlotLocal);
            d.BuffField = "castPerRoomCount";

            // 50. Gem_L_Culinary: Slot-local (bound skill kills drop food at dropChance)
            d = Reg("Gem_L_Culinary", GemEffectScope.SlotLocal);
            d.BuffField = "dropChance";

            // 51. Gem_L_DivineFaith: HYBRID (global maxHealthPerStack * stacks + bound skill TrackKills & dmgAmpPerStack * stacks)
            d = Reg("Gem_L_DivineFaith", GemEffectScope.Hybrid);
            d.ModifierKind = GemModifierKind.StackAmp;
            d.ModifierField = "dmgAmpPerStack";
            d.ModifierSecondaryField = "maxStacks";
            d.IsConditionalMod = true;

            // 52. Gem_L_Embertail: HYBRID (global fireEffectAmp + attack ricochet Ai_Gem_L_Embertail_Projectile[damage] + bound skill ampPerBurning & skillHastePerBurning)
            d = Reg("Gem_L_Embertail", GemEffectScope.Hybrid);
            d.ModifierKind = GemModifierKind.BurningAmp;
            d.ModifierField = "ampPerBurning";
            d.IsConditionalMod = true;
            d.CooldownKind = GemCooldownKind.BurningHaste;
            d.CooldownField = "skillHastePerBurning";
            d.RequiresCdr = true;
            d.ProcPrefabType = "Ai_Gem_L_Embertail_Projectile";
            d.ProcDamageField = "damage";
            d.SynergyElement = ElementFire;
            d.IsGlobalProc = true;
            d.IsBasicAttackProc = true;

            // 53. Gem_L_HeartOfGold: Slot-local (bound skill cast spends 3% gold -> ampPerHundredGold * (gold/100))
            d = Reg("Gem_L_HeartOfGold", GemEffectScope.SlotLocal);
            d.ModifierKind = GemModifierKind.GoldAmp;
            d.ModifierField = "ampPerHundredGold";
            d.IsConditionalMod = true;

            // 54. Gem_L_Infinity: Slot-local (Se_Gem_L_Infinity empowers bound skill)
            Reg("Gem_L_Infinity", GemEffectScope.SlotLocal);

            // 55. Gem_L_Liberty: OnCastComplete -> Se_Gem_L_Liberty_Buff[adBonus, apBonus, maxHealthBonus]
            d = Reg("Gem_L_Liberty", GemEffectScope.SlotLocal);
            d.BuffPrefabType = "Se_Gem_L_Liberty_Buff";
            d.BuffField = "adBonus";

            // 56. Gem_L_MetalCrystal: GLOBAL (+healthBonusPercentage% MaxHealth)
            d = Reg("Gem_L_MetalCrystal", GemEffectScope.Global);
            d.BuffField = "healthBonusPercentage";

            // 57. Gem_L_Paranoia: HYBRID (global take-dmg trigger -> grants bound skill skillHaste for 6s & auto-casts bound skill)
            d = Reg("Gem_L_Paranoia", GemEffectScope.Hybrid);
            d.CooldownKind = GemCooldownKind.SkillHaste;
            d.CooldownField = "skillHaste";
            d.RequiresCdr = true;
            d.IsUptimeWeightedHaste = true;

            // 58. Gem_L_Perfect: GLOBAL (6 quality-scaling permanent stats)
            d = Reg("Gem_L_Perfect", GemEffectScope.Global);
            d.HasQualityScalingStats = true;

            // 59. Gem_L_PureWhite: OnCastCompleteBeforePrepare (10s ICD) -> Ai_Gem_L_PureWhite_Projectile[damageMultiplier] (SetAmountOrigin, 3 + Light stacks)
            d = Reg("Gem_L_PureWhite", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_Gem_L_PureWhite_Projectile";
            d.ProcDamageField = "damageMultiplier";
            d.IsAmountChain = true;
            d.SynergyElement = ElementLight;
            d.InternalCooldownSeconds = 10f;
            d.TriggersOnCast = true;

            // 60. Gem_L_SolarEye: HYBRID (global +100% Fire DoT via statBonus + OnCastComplete 20s ICD -> Ai_Gem_L_SolarEye[dmgFactor])
            d = Reg("Gem_L_SolarEye", GemEffectScope.Hybrid);
            d.ProcPrefabType = "Ai_Gem_L_SolarEye";
            d.ProcDamageField = "dmgFactor";
            d.SynergyElement = ElementFire;
            d.InternalCooldownSeconds = 20f;
            d.TriggersOnCast = true;

            // 61. Gem_L_Supersymmetry: GLOBAL (MaxHP=1, shieldHpRatio shield, castDamageHpRatio self-shield cost)
            d = Reg("Gem_L_Supersymmetry", GemEffectScope.Global);
            d.ShieldField = "shieldHpRatio";

            // 62. Gem_L_SuppressedArcanum: OnCastComplete -> Ai_Gem_L_SuppressedArcanum[damage, shieldAmount]
            d = Reg("Gem_L_SuppressedArcanum", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_Gem_L_SuppressedArcanum";
            d.ProcDamageField = "damage";
            d.ShieldPrefabType = "Ai_Gem_L_SuppressedArcanum";
            d.ShieldField = "shieldAmount";
            d.TriggersOnCast = true;

            // ================= RARE (37) =================

            // 63. Gem_R_Abyss: OnEquipSkill Dark conversion + OnDealDamage attack-effect proc on 3+ Dark stacks (chance = 1 - 1/(1 + q*0.0075))
            d = Reg("Gem_R_Abyss", GemEffectScope.SlotLocal);
            d.ConvertElement = ElementDark;
            d.SynergyElement = ElementDark;
            d.BuffField = "atkEffectChance";
            d.ScalesWithAbyssChance = true;

            // 64. Gem_R_Accuracy: OnDealDamage distant enemy -> Ai_Gem_R_Accuracy_Projectile[damageRatio] (OnEquipGem is range FX only)
            d = Reg("Gem_R_Accuracy", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_Gem_R_Accuracy_Projectile";
            d.ProcDamageField = "damageRatio";
            d.IsAmountChain = true;
            d.IsOtherTarget = false;

            // 65. Gem_R_Adventure: Slot-dependent (upgrades sibling gems in the SAME skill slot on room load + quality-scaling goldAmount)
            d = Reg("Gem_R_Adventure", GemEffectScope.SlotLocal);
            d.BuffField = "goldAmount";

            // 66. Gem_R_Blade: OnDealDamage (2s per-enemy CD) -> Ai_Gem_R_Blade[dmgFactor] x baseCount
            d = Reg("Gem_R_Blade", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_Gem_R_Blade";
            d.ProcDamageField = "dmgFactor";
            d.ProcCountFieldOnGem = "baseCount";
            d.InternalCooldownSeconds = 2f;

            // 67. Gem_R_Bleak: OnEquipSkill dmgAmp vs Cold/Slow/Root/Stun enemies
            d = Reg("Gem_R_Bleak", GemEffectScope.SlotLocal);
            d.ModifierKind = GemModifierKind.DirectAmp;
            d.ModifierField = "dmgAmp";
            d.SynergyElement = ElementCold;
            d.IsConditionalMod = true;

            // 68. Gem_R_Blood: GLOBAL (low-HP emergency heal healMaxHpRatio sacrificing quality)
            d = Reg("Gem_R_Blood", GemEffectScope.Global);
            d.HealField = "healMaxHpRatio";
            d.InternalCooldownSeconds = 4f;

            // 69. Gem_R_Celestial: OnCastCompleteBeforePrepare (8s ICD) -> Ai_Gem_R_Celestial[starDamage]
            d = Reg("Gem_R_Celestial", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_Gem_R_Celestial";
            d.ProcDamageField = "starDamage";
            d.InternalCooldownSeconds = 8f;
            d.TriggersOnCast = true;

            // 70. Gem_R_Composure: OnCastComplete -> Se_R_Composure_Buff[critBonus]
            d = Reg("Gem_R_Composure", GemEffectScope.SlotLocal);
            d.BuffPrefabType = "Se_R_Composure_Buff";
            d.BuffField = "critBonus";

            // 71. Gem_R_Contempt: OnEquipSkill missing-HP amp vs target (up to amp at 20% HP)
            d = Reg("Gem_R_Contempt", GemEffectScope.SlotLocal);
            d.ModifierKind = GemModifierKind.DirectAmp;
            d.ModifierField = "amp";
            d.IsConditionalMod = true;

            // 72. Gem_R_Control: OnDealDamage -> Se_Gem_R_Control_Debuff[slowRatio]
            d = Reg("Gem_R_Control", GemEffectScope.SlotLocal);
            d.BuffPrefabType = "Se_Gem_R_Control_Debuff";
            d.BuffField = "slowRatio";

            // 73. Gem_R_Crucible: HYBRID (global +25% critChance & crit-attack stacks -> bound skill cast ampPerStack up to maxAmp)
            d = Reg("Gem_R_Crucible", GemEffectScope.Hybrid);
            d.ModifierKind = GemModifierKind.StackAmp;
            d.ModifierField = "ampPerStack";
            d.ModifierSecondaryField = "maxAmp";
            d.IsConditionalMod = true;

            // 74. Gem_R_Dusk: OnCastComplete -> Ai_Gem_R_Dusk_Projectile[damage]
            d = Reg("Gem_R_Dusk", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_Gem_R_Dusk_Projectile";
            d.ProcDamageField = "damage";
            d.TriggersOnCast = true;

            // 75. Gem_R_Epiphany: OnCastComplete -> Se_Gem_R_Epiphany_ApBuff[apEmpowerAmount] + Ultimate refundAmount (10s CD)
            d = Reg("Gem_R_Epiphany", GemEffectScope.SlotLocal);
            d.CooldownKind = GemCooldownKind.FlatRefundOnEvent;
            d.CooldownField = "refundAmount";
            d.RequiresCdr = true;
            d.BuffPrefabType = "Se_Gem_R_Epiphany_ApBuff";
            d.BuffField = "apEmpowerAmount";
            d.InternalCooldownSeconds = 10f;

            // 76. Gem_R_Flow: HYBRID (any Light damage reduces bound skill CD by reduceRatio + shares CDR to sibling essences)
            d = Reg("Gem_R_Flow", GemEffectScope.Hybrid);
            d.CooldownKind = GemCooldownKind.FlatRefundOnEvent;
            d.CooldownField = "reduceRatio";
            d.RequiresCdr = true;
            d.SynergyElement = ElementLight;

            // 77. Gem_R_Frost: HYBRID (bound skill Cold damage deals damageRatio*MaxHP + permanently grants global gainedMaxHp)
            d = Reg("Gem_R_Frost", GemEffectScope.Hybrid);
            d.ProcDamageField = "damageRatio";
            d.SynergyElement = ElementCold;
            d.InternalCooldownSeconds = 5f;

            // 78. Gem_R_Glaciate: OnCastComplete -> Ai_Gem_R_Glaciate[damage]
            d = Reg("Gem_R_Glaciate", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_Gem_R_Glaciate";
            d.ProcDamageField = "damage";
            d.SynergyElement = ElementCold;
            d.TriggersOnCast = true;

            // 79. Gem_R_Glass: HYBRID (global in-combat shield->heal healByShieldRatio + bound skill healAmpPerColdSkill)
            d = Reg("Gem_R_Glass", GemEffectScope.Hybrid);
            d.HealField = "healByShieldRatio";
            d.SynergyElement = ElementCold;

            // 80. Gem_R_Hedgehog: HYBRID (bound skill cast spawns Se_Gem_R_Hedgehog_Aura[dmgFactor] + global take-dmg empowers aura)
            d = Reg("Gem_R_Hedgehog", GemEffectScope.Hybrid);
            d.ProcPrefabType = "Se_Gem_R_Hedgehog_Aura";
            d.ProcDamageField = "dmgFactor";
            d.TriggersOnCast = true;

            // 81. Gem_R_Insatiable: OnCastComplete -> Se_Gem_R_Insatiable[healAmount, bonusAttackDamagePercentage]
            d = Reg("Gem_R_Insatiable", GemEffectScope.SlotLocal);
            d.HealPrefabType = "Se_Gem_R_Insatiable";
            d.HealField = "healAmount";
            d.BuffPrefabType = "Se_Gem_R_Insatiable";
            d.BuffField = "bonusAttackDamagePercentage";

            // 82. Gem_R_Lava: OnCastCompleteBeforePrepare (4s ICD, Fire-gated) -> Ai_R_Lava_LavaField[dmgFactor] + Se_R_Lava_Debuff[fireDamageAmp]
            d = Reg("Gem_R_Lava", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_R_Lava_LavaField";
            d.ProcDamageField = "dmgFactor";
            d.BuffPrefabType = "Se_R_Lava_Debuff";
            d.BuffField = "fireDamageAmp";
            d.SynergyElement = ElementFire;
            d.InternalCooldownSeconds = 4f;
            d.TriggersOnCast = true;

            // 83. Gem_R_Lightweight: OnEquipSkill skillHaste + -40% damageReduction
            d = Reg("Gem_R_Lightweight", GemEffectScope.SlotLocal);
            d.CooldownKind = GemCooldownKind.SkillHaste;
            d.CooldownField = "skillHaste";
            d.RequiresCdr = true;
            d.ModifierKind = GemModifierKind.Reduction;
            d.ModifierField = "damageReduction";
            d.IsReductionMod = true;

            // 84. Gem_R_Momentum: HYBRID (global attack effect triggers reduce bound skill CD by reductionAmount)
            d = Reg("Gem_R_Momentum", GemEffectScope.Hybrid);
            d.CooldownKind = GemCooldownKind.FlatRefundOnEvent;
            d.CooldownField = "reductionAmount";
            d.RequiresCdr = true;

            // 85. Gem_R_Mortality: OnDealDamage execute killChance
            d = Reg("Gem_R_Mortality", GemEffectScope.SlotLocal);
            d.BuffField = "killChance";

            // 86. Gem_R_NightSky: HYBRID (bound skill hits grant perHitAtkSpd up to maxAtkSpdNormal/maxAtkSpdDark; attacks refresh)
            d = Reg("Gem_R_NightSky", GemEffectScope.Hybrid);
            d.BuffField = "perHitAtkSpd";
            d.SynergyElement = ElementDark;

            // 87. Gem_R_Panic: HYBRID (global take-dmg -> Se_Gem_R_Panic[memoryHaste on bound skill, speedAmount global])
            d = Reg("Gem_R_Panic", GemEffectScope.Hybrid);
            d.CooldownKind = GemCooldownKind.CompanionSkillHaste;
            d.CooldownCompanionType = "Se_Gem_R_Panic";
            d.CooldownField = "memoryHaste";
            d.RequiresCdr = true;
            d.BuffPrefabType = "Se_Gem_R_Panic";
            d.BuffField = "speedAmount";

            // 88. Gem_R_Purity: OnCastComplete (4s ICD) cleanses elemental stacks -> healPerElemental
            d = Reg("Gem_R_Purity", GemEffectScope.SlotLocal);
            d.HealField = "healPerElemental";
            d.InternalCooldownSeconds = 4f;

            // 89. Gem_R_Rejuvenation: OnCastCompleteBeforePrepare (15s ICD) -> conversionRatio heal over time
            d = Reg("Gem_R_Rejuvenation", GemEffectScope.SlotLocal);
            d.HealField = "conversionRatio";
            d.InternalCooldownSeconds = 15f;

            // 90. Gem_R_Ricochet: OnEquipSkill ricochets dmg/heal with ricochetChance (1 - 1/(1+q*0.01)) * Ai_Gem_R_Ricochet[ricochetRatio]
            d = Reg("Gem_R_Ricochet", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_Gem_R_Ricochet";
            d.ProcDamageField = "ricochetRatio";
            d.IsAmountChain = true;
            d.IsOtherTarget = true;
            d.ScalesWithRicochetChance = true;

            // 91. Gem_R_Rigidity: OnEquipSkill shieldAmount (2x on Cold)
            d = Reg("Gem_R_Rigidity", GemEffectScope.SlotLocal);
            d.ShieldField = "shieldAmount";
            d.SynergyElement = ElementCold;

            // 92. Gem_R_Scorched: OnCastComplete -> maxCount fireballs Ai_Gem_R_Scorched_Meteor[dmgFactor]
            d = Reg("Gem_R_Scorched", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_Gem_R_Scorched_Meteor";
            d.ProcDamageField = "dmgFactor";
            d.ProcCountFieldOnGem = "maxCount";
            d.SynergyElement = ElementFire;
            d.TriggersOnCast = true;

            // 93. Gem_R_Shock: GLOBAL (every 4th basic attack -> Ai_Gem_R_Shock_Lightning[chainDamage])
            d = Reg("Gem_R_Shock", GemEffectScope.Global);
            d.ProcPrefabType = "Ai_Gem_R_Shock_Lightning";
            d.ProcDamageField = "chainDamage";
            d.SynergyElement = ElementLight;
            d.IsGlobalProc = true;
            d.IsBasicAttackProc = true;

            // 94. Gem_R_Slippery: HYBRID (global +10% move speed + bound skill dmgPerMoveSpeedRatio * bonus move speed)
            d = Reg("Gem_R_Slippery", GemEffectScope.Hybrid);
            d.ModifierKind = GemModifierKind.MoveSpeedAmp;
            d.ModifierField = "dmgPerMoveSpeedRatio";

            // 95. Gem_R_Snow: GLOBAL (recharging shieldAmount + periodic snowballs Ai_Gem_R_Snow_Projectile[damage])
            d = Reg("Gem_R_Snow", GemEffectScope.Global);
            d.ShieldField = "shieldAmount";
            d.ProcPrefabType = "Ai_Gem_R_Snow_Projectile";
            d.ProcDamageField = "damage";
            d.SynergyElement = ElementCold;
            d.IsGlobalProc = true;

            // 96. Gem_R_Spiral: GLOBAL (ActiveLogicUpdate periodic fireballs Ai_Gem_R_Spiral_Fireball[damage] at shootSpeed)
            d = Reg("Gem_R_Spiral", GemEffectScope.Global);
            d.ProcPrefabType = "Ai_Gem_R_Spiral_Fireball";
            d.ProcDamageField = "damage";
            d.ProcCountFieldOnGem = "shootSpeed";
            d.SynergyElement = ElementFire;
            d.IsGlobalProc = true;

            // 97. Gem_R_Stillness: OnCastCompleteBeforePrepare (5s ICD) -> Ai_Gem_R_Stillness[damage]
            d = Reg("Gem_R_Stillness", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_Gem_R_Stillness";
            d.ProcDamageField = "damage";
            d.InternalCooldownSeconds = 5f;
            d.TriggersOnCast = true;

            // 98. Gem_R_Wealth: OnEquipSkill killGold
            d = Reg("Gem_R_Wealth", GemEffectScope.SlotLocal);
            d.BuffField = "killGold";

            // 99. Gem_R_Wound: OnDealDamage -> Se_Gem_R_Wound_Wounded[hitDamage, explodeDamage]
            d = Reg("Gem_R_Wound", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Se_Gem_R_Wound_Wounded";
            d.ProcDamageField = "hitDamage";
            d.ProcSecondaryDamageField = "explodeDamage";

            // ================= UNIQUE (6) =================

            // 100. Gem_U_EternalFlame: OnEquipSkill ampPerFireStack per Burn stack on victim + Fire curse
            d = Reg("Gem_U_EternalFlame", GemEffectScope.SlotLocal);
            d.ModifierKind = GemModifierKind.FireStackAmp;
            d.ModifierField = "ampPerFireStack";
            d.SynergyElement = ElementFire;
            d.IsConditionalMod = true;

            // 101. Gem_U_GlacialCore: HYBRID (bound skill 5s healMaxHealthRatio [2x Cold] + global all-heal converts healToDamageRatio to ice shards)
            d = Reg("Gem_U_GlacialCore", GemEffectScope.Hybrid);
            d.HealField = "healMaxHealthRatio";
            d.ProcDamageField = "healToDamageRatio";
            d.SynergyElement = ElementCold;
            d.InternalCooldownSeconds = 5f;
            d.IsGlobalProc = true;
            d.HealOnlyInternalCooldown = true;

            // 102. Gem_U_GuidingCompass_Charged: GLOBAL (quest/rift utility)
            Reg("Gem_U_GuidingCompass_Charged", GemEffectScope.Global);

            // 103. Gem_U_GuidingCompass_NotCharged: GLOBAL (charge tracker -> transforms into Charged)
            Reg("Gem_U_GuidingCompass_NotCharged", GemEffectScope.Global);

            // 104. Gem_U_LastStarlight: OnCastComplete (15s ICD) -> Ai_Gem_U_LastStarlight[tickDamage]
            d = Reg("Gem_U_LastStarlight", GemEffectScope.SlotLocal);
            d.ProcPrefabType = "Ai_Gem_U_LastStarlight";
            d.ProcDamageField = "tickDamage";
            d.InternalCooldownSeconds = 15f;
            d.TriggersOnCast = true;

            // 105. Gem_U_SoulPrison: GLOBAL (death-interrupt save -> Se_Gem_U_SoulPrison_DeathInterrupt[healPerQuality, invulTime])
            d = Reg("Gem_U_SoulPrison", GemEffectScope.Global);
            d.HealPrefabType = "Se_Gem_U_SoulPrison_DeathInterrupt";
            d.HealField = "healPerQuality";
        }
    }
}
