using System;
using System.Collections.Generic;

namespace ShapeOfDreamsSkillControl
{
    public enum TracePhase
    {
        Entry = 0,
        Outgoing = 1,
        Incoming = 2,
        Defense = 3,
    }

    public static class SkillSlotIds
    {
        public const int Unknown = -1;
        public const int Q = 0;
        public const int W = 1;
        public const int E = 2;
        public const int R = 3;
        public const int Identity = 4;
        public const int Movement = 5;
        public const int BasicAttack = 100;

        public static string Label(int slot)
        {
            if (slot == Q) return "Q";
            if (slot == W) return "W";
            if (slot == E) return "E";
            if (slot == R) return "R";
            if (slot == Identity) return Loc.T("身份", "ID");
            if (slot == Movement) return Loc.T("闪避", "Dash");
            if (slot == BasicAttack) return Loc.T("普攻", "Atk");
            return Loc.T("其他", "Other");
        }
    }

    public struct ScalingVector
    {
        public bool HasData;
        public int EffectiveLevel;
        public float Base;
        public float Level;
        public float AttackDamage;
        public float AbilityPower;
        public float Armor;
        public float BonusHealth;
        public float MaxHealth;
        public float CritChance;
        public float ScalingMultiplier;
        public float ExtraMultiplier;
        public float ScaledTotal;

        public float BaseCoeff;
        public float LvlCoeff;
        public float AdCoeff;
        public float ApCoeff;
        public float ArmorCoeff;
        public float AddedHpCoeff;
        public float MaxHpCoeff;
        public float CritPctCoeff;
        public int LevelingMode;
        public float AddedMultPerLevel;

        public static ScalingVector FromScalingValue(
            ScalingValue sv,
            Entity statEntity,
            int level,
            float extraMultiplier)
        {
            if (ScalingValue.levelOverride.HasValue)
            {
                level = ScalingValue.levelOverride.Value;
            }
            level = Math.Max(1, level);
            if (float.IsNaN(extraMultiplier) || float.IsInfinity(extraMultiplier) || extraMultiplier < 0f)
            {
                extraMultiplier = 1f;
            }

            float ad = 0f;
            float ap = 0f;
            float armor = 0f;
            float bonusHp = 0f;
            float crit = 0f;
            try
            {
                if (statEntity != null && statEntity.Status != null)
                {
                    ad = statEntity.Status.attackDamage;
                    ap = statEntity.Status.abilityPower;
                    armor = statEntity.Status.armor;
                    bonusHp = Math.Max(0f, statEntity.Status.GetBonusHealth());
                    crit = statEntity.Status.critChance;
                }
            }
            catch
            {
            }

            float mult = sv.GetScalingMultiplier(level);
            float addedPerLvl = sv.GetAddedScalingMultiplierPerLevel();
            float combined = mult * extraMultiplier;

            ScalingVector vec = new ScalingVector();
            vec.HasData = true;
            vec.EffectiveLevel = level;
            vec.BaseCoeff = sv.baseValue;
            vec.LvlCoeff = sv.lvlFactor;
            vec.AdCoeff = sv.adFactor;
            vec.ApCoeff = sv.apFactor;
            vec.ArmorCoeff = sv.armorFactor;
            vec.AddedHpCoeff = sv.addedHpFactor;
            vec.CritPctCoeff = sv.critPercentageFactor;
            vec.LevelingMode = (int)sv.leveling;
            vec.AddedMultPerLevel = addedPerLvl;
            vec.ScalingMultiplier = mult;
            vec.ExtraMultiplier = extraMultiplier;

            vec.Base = sv.baseValue * combined;
            vec.Level = sv.lvlFactor * level * combined;
            vec.AttackDamage = sv.adFactor * ad * combined;
            vec.AbilityPower = sv.apFactor * ap * combined;
            vec.Armor = sv.armorFactor * armor * combined;
            vec.BonusHealth = sv.addedHpFactor * bonusHp * combined;
            vec.CritChance = sv.critPercentageFactor * crit * 100f * combined;

            float sumUnscaled = sv.baseValue
                + sv.lvlFactor * level
                + sv.adFactor * ad
                + sv.apFactor * ap
                + sv.armorFactor * armor
                + sv.addedHpFactor * bonusHp
                + sv.critPercentageFactor * crit * 100f;
            vec.ScaledTotal = sumUnscaled * combined;
            return vec;
        }

        public static ScalingVector FromMaxHealthRatioScaling(
            ScalingValue sv,
            Entity statEntity,
            int level)
        {
            if (ScalingValue.levelOverride.HasValue)
            {
                level = ScalingValue.levelOverride.Value;
            }
            level = Math.Max(1, level);

            float maxHp = 0f;
            try
            {
                if (statEntity != null && statEntity.Status != null)
                {
                    maxHp = Math.Max(0f, statEntity.Status.maxHealth);
                }
            }
            catch
            {
            }
            if (float.IsNaN(maxHp) || float.IsInfinity(maxHp)) maxHp = 0f;

            float mult = sv.GetScalingMultiplier(level);
            float addedPerLvl = sv.GetAddedScalingMultiplierPerLevel();

            ScalingVector vec = new ScalingVector();
            vec.HasData = true;
            vec.EffectiveLevel = level;
            vec.MaxHpCoeff = sv.baseValue;
            vec.LevelingMode = (int)sv.leveling;
            vec.AddedMultPerLevel = addedPerLvl;
            vec.ScalingMultiplier = mult;
            vec.ExtraMultiplier = 1f;
            vec.MaxHealth = sv.baseValue * maxHp * mult;
            vec.ScaledTotal = vec.MaxHealth;
            return vec;
        }

        public static ScalingVector FromFlatMaxHealthRatio(float hpRatio, Entity statEntity)
        {
            if (float.IsNaN(hpRatio) || float.IsInfinity(hpRatio) || hpRatio < 0f) hpRatio = 0f;
            float maxHp = 0f;
            try
            {
                if (statEntity != null && statEntity.Status != null)
                {
                    maxHp = Math.Max(0f, statEntity.Status.maxHealth);
                }
            }
            catch
            {
            }
            if (float.IsNaN(maxHp) || float.IsInfinity(maxHp)) maxHp = 0f;

            ScalingVector vec = new ScalingVector();
            vec.HasData = true;
            vec.EffectiveLevel = 1;
            vec.MaxHpCoeff = hpRatio;
            vec.LevelingMode = 0;
            vec.AddedMultPerLevel = 0f;
            vec.ScalingMultiplier = 1f;
            vec.ExtraMultiplier = 1f;
            vec.MaxHealth = hpRatio * maxHp;
            vec.ScaledTotal = vec.MaxHealth;
            return vec;
        }

        public ScalingVector WithAdjustedFactor(float factor)
        {
            if (!HasData || float.IsNaN(factor) || float.IsInfinity(factor) || factor < 0f)
            {
                return this;
            }
            ScalingVector copy = this;
            copy.ExtraMultiplier *= factor;
            copy.Base *= factor;
            copy.Level *= factor;
            copy.AttackDamage *= factor;
            copy.AbilityPower *= factor;
            copy.Armor *= factor;
            copy.BonusHealth *= factor;
            copy.MaxHealth *= factor;
            copy.CritChance *= factor;
            copy.ScaledTotal *= factor;
            return copy;
        }

        public float EvaluatePreviousLevel()
        {
            if (!HasData || EffectiveLevel <= 1)
            {
                return ScaledTotal;
            }
            int prev = EffectiveLevel - 1;
            float prevMult = LevelingMode == 0 ? 1f : 1f + AddedMultPerLevel * Math.Max(0, prev - 1);
            float curCombined = ScalingMultiplier * ExtraMultiplier;
            if (Math.Abs(curCombined) <= 0.000001f)
            {
                return ScaledTotal;
            }
            float baseSumWithoutLevel = (Base + AttackDamage + AbilityPower + Armor + BonusHealth + MaxHealth + CritChance) / curCombined;
            float prevSum = baseSumWithoutLevel + LvlCoeff * prev;
            return prevSum * prevMult * ExtraMultiplier;
        }
    }

    public struct ProcessorStep
    {
        public string SourceKey;
        public string SourceName;
        public string TechnicalName;
        public TracePhase Stage;
        public float RawFactor;
        public float FlatDelta;
        public float AmpFactor;
        public float RedFactor;
        public float ShieldMultFactor;
        public float BeforeAmount;
        public float AfterAmount;
        public int GemInstanceId;
        public string GemTypeName;
        public bool IsGlobal;
    }

    public enum ProcCadenceBucket
    {
        Direct = 0,
        RatioChain = 1,
        CastUncappedProc = 2,
        IcdCappedProc = 3,
        BasicAttackProc = 4,
        GlobalPeriodicOrBurn = 5,
    }

    public sealed class SourceIdentity
    {
        public string PlayerKey;
        public string PlayerName;
        public string SkillKey;
        public string SkillName;
        public int SkillConfigIndex;
        public int SkillLevel;
        public int SkillSlot;
        public string SecondaryKey;
        public string SecondaryName;
        public string TechnicalName;
        public int GemQuality;
        public int GemInstanceId;

        public string RootSkillKey;
        public string RootSkillName;
        public int RootSkillConfigIndex;
        public int RootSkillSlot;

        public bool IsAmountDerived;
        public bool IsReactionProc;
        public ProcCadenceBucket ProcBucket;

        private string _cachedRowKey;
        private string _cachedRootRowKey;

        public SourceIdentity()
        {
            PlayerKey = "environment";
            PlayerName = "Environment";
            SkillKey = "unknown";
            SkillName = "Unknown";
            SkillSlot = SkillSlotIds.Unknown;
            SecondaryKey = "direct";
            SecondaryName = string.Empty;
            TechnicalName = string.Empty;
            RootSkillKey = "unknown";
            RootSkillName = "Unknown";
            RootSkillSlot = SkillSlotIds.Unknown;
            ProcBucket = ProcCadenceBucket.Direct;
        }

        public string RowKey
        {
            get
            {
                if (_cachedRowKey == null)
                {
                    _cachedRowKey = PlayerKey + "\u001f" + SkillKey + "\u001f" + SecondaryKey;
                }
                return _cachedRowKey;
            }
        }

        public string RootRowKey
        {
            get
            {
                if (_cachedRootRowKey == null)
                {
                    _cachedRootRowKey = PlayerKey + "\u001f" + RootSkillKey;
                }
                return _cachedRootRowKey;
            }
        }

        public string DisplayName(bool includePlayer, bool showTechnical)
        {
            string source = IdentityResolver.LocalizeSkillKey(SkillKey, SkillConfigIndex, SkillName);
            string secondary = IdentityResolver.LocalizeSecondaryKey(SecondaryKey, SecondaryName);
            if (!string.IsNullOrEmpty(secondary) && !IdentityResolver.SameDisplayName(source, secondary))
            {
                source += " / " + secondary;
            }
            if (showTechnical && !string.IsNullOrEmpty(TechnicalName))
            {
                source += " [" + TechnicalName + "]";
            }
            if (includePlayer && !string.IsNullOrEmpty(PlayerName))
            {
                source = PlayerName + " > " + source;
            }
            return source;
        }
    }

    public sealed class TelemetryDamageEvent
    {
        public float GameTime;
        public SourceIdentity Source;
        public string VictimPlayerKey;
        public string VictimPlayerName;
        public string DamageType;
        public string Element;
        public DamageAttribute Attributes;
        public float EntryOriginalAmount;
        public float EntryFlat;
        public float EntryAmp;
        public float EntryRed;
        public float PreDefenseDamage;
        public float PostArmorDamage;
        public float EffectiveDamage;
        public float HealthDamage;
        public float ShieldDamage;
        public float OverkillDamage;
        public float ArmorPrevented;
        public float ImmunityPrevented;
        public float VictimHpAfter;
        public bool WasImmune;
        public bool IsZeroed;
        public bool IsFriendly;
        public bool IsEnvironment;
        public bool IsProp;
        public bool IsSelfDamage;
        public bool VictimIsPlayer;
        public bool VictimIsBoss;
        public string VictimName;
        public ScalingVector Scaling;
        public List<ProcessorStep> Steps;

        public TelemetryDamageEvent()
        {
            Steps = new List<ProcessorStep>();
            Reset();
        }

        public void Reset()
        {
            GameTime = 0f;
            Source = null;
            VictimPlayerKey = string.Empty;
            VictimPlayerName = string.Empty;
            VictimName = string.Empty;
            DamageType = "Default";
            Element = "None";
            Attributes = DamageAttribute.None;
            EntryOriginalAmount = 0f;
            EntryFlat = 0f;
            EntryAmp = 1f;
            EntryRed = 1f;
            PreDefenseDamage = 0f;
            PostArmorDamage = 0f;
            EffectiveDamage = 0f;
            HealthDamage = 0f;
            ShieldDamage = 0f;
            OverkillDamage = 0f;
            ArmorPrevented = 0f;
            ImmunityPrevented = 0f;
            VictimHpAfter = 0f;
            WasImmune = false;
            IsZeroed = false;
            IsFriendly = false;
            IsEnvironment = false;
            IsProp = false;
            IsSelfDamage = false;
            VictimIsPlayer = false;
            VictimIsBoss = false;
            Scaling = default(ScalingVector);
            Steps.Clear();
        }

        public bool IsCrit
        {
            get { return (Attributes & DamageAttribute.IsCrit) == DamageAttribute.IsCrit; }
        }

        public bool IsDamageOverTime
        {
            get { return (Attributes & DamageAttribute.DamageOverTime) == DamageAttribute.DamageOverTime; }
        }

        public bool IsAreaOfEffect
        {
            get { return (Attributes & DamageAttribute.AreaOfEffect) == DamageAttribute.AreaOfEffect; }
        }

        public bool IsNoTracking
        {
            get { return (Attributes & DamageAttribute.NoTracking) == DamageAttribute.NoTracking; }
        }
    }

    public sealed class TelemetryHealEvent
    {
        public float GameTime;
        public SourceIdentity Source;
        public string TargetPlayerKey;
        public string TargetPlayerName;
        public bool HealerIsPlayer;
        public bool TargetIsPlayer;
        public bool IsSelfHeal;
        public bool IsCrit;
        public float EffectiveAmount;
        public float OverhealAmount;

        public TelemetryHealEvent()
        {
            TargetPlayerKey = string.Empty;
            TargetPlayerName = string.Empty;
        }
    }

    public sealed class TelemetryShieldEvent
    {
        public float GameTime;
        public SourceIdentity Source;
        public string TargetPlayerKey;
        public string TargetPlayerName;
        public bool CasterIsPlayer;
        public bool TargetIsPlayer;
        public float GrantedAmount;

        public TelemetryShieldEvent()
        {
            TargetPlayerKey = string.Empty;
            TargetPlayerName = string.Empty;
        }
    }
}
