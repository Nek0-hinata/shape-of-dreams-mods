using System;
using System.Collections.Generic;

namespace ShapeOfDreamsSkillControl
{
    public sealed class ScopeSummary
    {
        public string Scope;
        public float EffectiveDamage;
        public float BossDamage;
        public float BossCombatSeconds;
        public float HealthDamage;
        public float ShieldDamage;
        public float OverkillDamage;
        public float AttemptedDamage;
        public float ArmorPrevented;
        public float ImmunityPrevented;

        public float EffectiveHealing;
        public float Overhealing;
        public float SelfHealing;
        public float AllyHealing;
        public float ShieldGranted;
        public float ShieldAbsorbed;
        public float DamageTaken;

        public int Attempts;
        public int Hits;
        public int Crits;
        public float ActiveCombatSeconds;
        // TODO-v2-wire-strip: still serialized by Network/CombatSyncProtocol.cs
        public float ScopeSeconds;
        public float WindowDps;

        public float ActiveDps
        {
            get { return EffectiveDamage / Math.Max(1f, ActiveCombatSeconds); }
        }

        public float CritRate
        {
            get { return Hits <= 0 ? 0f : (float)Crits / Hits; }
        }

        public float BossTtkSeconds
        {
            get { return BossCombatSeconds; }
        }

        public float ShieldEfficiency
        {
            get { return ShieldGranted > 0.001f ? ShieldAbsorbed / ShieldGranted : 0f; }
        }

        public ScopeSummary Clone()
        {
            ScopeSummary c = new ScopeSummary();
            c.CopyFrom(this);
            return c;
        }

        public void CopyFrom(ScopeSummary s)
        {
            if (s == null) return;
            Scope = s.Scope;
            EffectiveDamage = s.EffectiveDamage;
            BossDamage = s.BossDamage;
            BossCombatSeconds = s.BossCombatSeconds;
            HealthDamage = s.HealthDamage;
            ShieldDamage = s.ShieldDamage;
            OverkillDamage = s.OverkillDamage;
            AttemptedDamage = s.AttemptedDamage;
            ArmorPrevented = s.ArmorPrevented;
            ImmunityPrevented = s.ImmunityPrevented;
            EffectiveHealing = s.EffectiveHealing;
            Overhealing = s.Overhealing;
            SelfHealing = s.SelfHealing;
            AllyHealing = s.AllyHealing;
            ShieldGranted = s.ShieldGranted;
            ShieldAbsorbed = s.ShieldAbsorbed;
            DamageTaken = s.DamageTaken;
            Attempts = s.Attempts;
            Hits = s.Hits;
            Crits = s.Crits;
            ActiveCombatSeconds = s.ActiveCombatSeconds;
            ScopeSeconds = s.ScopeSeconds;
            WindowDps = s.WindowDps;
        }
    }

    public sealed class DamageSourceRow
    {
        public string Key;
        public string PlayerKey;
        public string PlayerName;
        public string SkillKey;
        public string SkillName;
        public string SecondaryKey;
        public string SecondaryName;
        public string TechnicalName;
        public int SkillLevel;
        public int SkillConfigIndex;
        public int SkillSlot;
        public int GemQuality;

        public float EffectiveDamage;
        public float HealthDamage;
        public float ShieldDamage;
        public float OverkillDamage;
        public float AttemptedDamage;
        public float ArmorPrevented;
        public float ImmunityPrevented;

        public float PhysicalDamage;
        public float MagicDamage;
        public float PureDamage;
        public float OtherDamage;
        public float FireDamage;
        public float ColdDamage;
        public float LightDamage;
        public float DarkDamage;

        public float FormulaBase;
        public float FormulaLevel;
        public float FormulaAd;
        public float FormulaAp;
        public float FormulaArmor;
        public float FormulaBonusHp;
        public float FormulaCrit;
        // TODO-v2-wire-strip: still serialized by Network/CombatSyncProtocol.cs
        public float FormulaResidual;
        public float FormulaTotal;
        // TODO-v2-wire-strip: still serialized by Network/CombatSyncProtocol.cs
        public float FormulaPreviousLevelTotal;
        public float DirectLevelGain;
        public int FormulaSamples;
        // TODO-v2-wire-strip: still serialized by Network/CombatSyncProtocol.cs
        public int FormulaMinLevel;
        // TODO-v2-wire-strip: still serialized by Network/CombatSyncProtocol.cs
        public int FormulaMaxLevel;

        public int Attempts;
        public int Hits;
        public int Crits;
        // TODO-v2-wire-strip: still serialized by Network/CombatSyncProtocol.cs
        public int DotHits;
        // TODO-v2-wire-strip: still serialized by Network/CombatSyncProtocol.cs
        public int AoeHits;
        // TODO-v2-wire-strip: still serialized by Network/CombatSyncProtocol.cs
        public int ImmuneHits;
        public float MaxHit;
        // TODO-v2-wire-strip: still serialized by Network/CombatSyncProtocol.cs
        public float LastHit;

        public float AverageHit
        {
            get { return Hits <= 0 ? 0f : EffectiveDamage / Hits; }
        }

        public float CritRate
        {
            get { return Hits <= 0 ? 0f : (float)Crits / Hits; }
        }

        public DamageSourceRow Clone()
        {
            return (DamageSourceRow)MemberwiseClone();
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

        public void Add(TelemetryDamageEvent e)
        {
            SourceIdentity s = e.Source;
            Key = s.RowKey;
            PlayerKey = s.PlayerKey;
            PlayerName = s.PlayerName;
            SkillKey = s.SkillKey;
            SkillName = s.SkillName;
            SecondaryKey = s.SecondaryKey;
            SecondaryName = s.SecondaryName;
            TechnicalName = s.TechnicalName;
            SkillLevel = Math.Max(SkillLevel, s.SkillLevel);
            SkillConfigIndex = s.SkillConfigIndex;
            SkillSlot = s.SkillSlot;
            GemQuality = Math.Max(GemQuality, s.GemQuality);

            Attempts++;
            EffectiveDamage += e.EffectiveDamage;
            HealthDamage += e.HealthDamage;
            ShieldDamage += e.ShieldDamage;
            OverkillDamage += e.OverkillDamage;
            AttemptedDamage += e.PreDefenseDamage;
            ArmorPrevented += e.ArmorPrevented;
            ImmunityPrevented += e.ImmunityPrevented;
            if (e.EffectiveDamage > 0f)
            {
                Hits++;
                LastHit = e.EffectiveDamage;
                if (e.EffectiveDamage > MaxHit) MaxHit = e.EffectiveDamage;
                if (e.IsCrit) Crits++;
                if (e.IsDamageOverTime) DotHits++;
                if (e.IsAreaOfEffect) AoeHits++;
            }
            if (e.WasImmune) ImmuneHits++;

            if (e.DamageType == "Physical") PhysicalDamage += e.EffectiveDamage;
            else if (e.DamageType == "Magic") MagicDamage += e.EffectiveDamage;
            else if (e.DamageType == "Pure") PureDamage += e.EffectiveDamage;
            else OtherDamage += e.EffectiveDamage;

            if (e.Element == "Fire") FireDamage += e.EffectiveDamage;
            else if (e.Element == "Cold") ColdDamage += e.EffectiveDamage;
            else if (e.Element == "Light") LightDamage += e.EffectiveDamage;
            else if (e.Element == "Dark") DarkDamage += e.EffectiveDamage;

            if (e.Scaling.HasData)
            {
                FormulaBase += e.Scaling.Base;
                FormulaLevel += e.Scaling.Level;
                FormulaAd += e.Scaling.AttackDamage;
                FormulaAp += e.Scaling.AbilityPower;
                FormulaArmor += e.Scaling.Armor;
                FormulaBonusHp += e.Scaling.BonusHealth;
                FormulaCrit += e.Scaling.CritChance;
                float known = e.Scaling.Base + e.Scaling.Level + e.Scaling.AttackDamage
                    + e.Scaling.AbilityPower + e.Scaling.Armor + e.Scaling.BonusHealth + e.Scaling.CritChance;
                FormulaResidual += (e.Scaling.ScaledTotal - known);
                FormulaTotal += e.Scaling.ScaledTotal;
                float prev = e.Scaling.EvaluatePreviousLevel();
                FormulaPreviousLevelTotal += prev;
                DirectLevelGain += (e.Scaling.ScaledTotal - prev);
                FormulaSamples++;
                if (FormulaMinLevel <= 0 || e.Scaling.EffectiveLevel < FormulaMinLevel) FormulaMinLevel = e.Scaling.EffectiveLevel;
                if (e.Scaling.EffectiveLevel > FormulaMaxLevel) FormulaMaxLevel = e.Scaling.EffectiveLevel;
            }
        }

        public void Merge(DamageSourceRow d)
        {
            if (d == null) return;
            Key = d.Key;
            PlayerKey = d.PlayerKey;
            PlayerName = d.PlayerName;
            SkillKey = d.SkillKey;
            SkillName = d.SkillName;
            SecondaryKey = d.SecondaryKey;
            SecondaryName = d.SecondaryName;
            TechnicalName = d.TechnicalName;
            SkillLevel = Math.Max(SkillLevel, d.SkillLevel);
            SkillConfigIndex = d.SkillConfigIndex;
            SkillSlot = d.SkillSlot != SkillSlotIds.Unknown ? d.SkillSlot : SkillSlot;
            GemQuality = Math.Max(GemQuality, d.GemQuality);

            EffectiveDamage += d.EffectiveDamage;
            HealthDamage += d.HealthDamage;
            ShieldDamage += d.ShieldDamage;
            OverkillDamage += d.OverkillDamage;
            AttemptedDamage += d.AttemptedDamage;
            ArmorPrevented += d.ArmorPrevented;
            ImmunityPrevented += d.ImmunityPrevented;
            PhysicalDamage += d.PhysicalDamage;
            MagicDamage += d.MagicDamage;
            PureDamage += d.PureDamage;
            OtherDamage += d.OtherDamage;
            FireDamage += d.FireDamage;
            ColdDamage += d.ColdDamage;
            LightDamage += d.LightDamage;
            DarkDamage += d.DarkDamage;

            FormulaBase += d.FormulaBase;
            FormulaLevel += d.FormulaLevel;
            FormulaAd += d.FormulaAd;
            FormulaAp += d.FormulaAp;
            FormulaArmor += d.FormulaArmor;
            FormulaBonusHp += d.FormulaBonusHp;
            FormulaCrit += d.FormulaCrit;
            FormulaResidual += d.FormulaResidual;
            FormulaTotal += d.FormulaTotal;
            FormulaPreviousLevelTotal += d.FormulaPreviousLevelTotal;
            DirectLevelGain += d.DirectLevelGain;
            FormulaSamples += d.FormulaSamples;
            if (d.FormulaMinLevel > 0 && (FormulaMinLevel <= 0 || d.FormulaMinLevel < FormulaMinLevel)) FormulaMinLevel = d.FormulaMinLevel;
            if (d.FormulaMaxLevel > FormulaMaxLevel) FormulaMaxLevel = d.FormulaMaxLevel;

            Attempts += d.Attempts;
            Hits += d.Hits;
            Crits += d.Crits;
            DotHits += d.DotHits;
            AoeHits += d.AoeHits;
            ImmuneHits += d.ImmuneHits;
            if (d.MaxHit > MaxHit) MaxHit = d.MaxHit;
            LastHit = d.LastHit;
        }
    }

    public sealed class CausalSlotRow
    {
        public string Key;
        public string PlayerKey;
        public string PlayerName;
        public string RootSkillKey;
        public string RootSkillName;
        public int RootSkillConfigIndex;
        public int RootSkillSlot;

        public float DirectDamage;
        public float RatioChainDamage;
        public float IndependentProcDamage;
        public float EffectiveHealing;
        public float ShieldGranted;
        public int Hits;
        public int DirectHits;
        public int Crits;

        public float PhysicalDamage;
        public float MagicDamage;
        public float PureDamage;
        public float OtherDamage;

        public float TotalDamage
        {
            get { return DirectDamage + RatioChainDamage + IndependentProcDamage; }
        }

        public CausalSlotRow Clone()
        {
            return (CausalSlotRow)MemberwiseClone();
        }

        public string DisplayName(bool includePlayer)
        {
            string name = IdentityResolver.LocalizeSkillKey(RootSkillKey, RootSkillConfigIndex, RootSkillName);
            string slot = RootSkillSlot != SkillSlotIds.Unknown ? ("[" + SkillSlotIds.Label(RootSkillSlot) + "] ") : string.Empty;
            string label = slot + name;
            if (includePlayer && !string.IsNullOrEmpty(PlayerName)) label = PlayerName + " > " + label;
            return label;
        }

        public void AddDamage(TelemetryDamageEvent e)
        {
            SourceIdentity s = e.Source;
            Key = s.RootRowKey;
            PlayerKey = s.PlayerKey;
            PlayerName = s.PlayerName;
            RootSkillKey = s.RootSkillKey;
            RootSkillName = s.RootSkillName;
            RootSkillConfigIndex = s.RootSkillConfigIndex;
            RootSkillSlot = s.RootSkillSlot;

            float dmg = e.EffectiveDamage;
            if (!s.IsReactionProc)
            {
                DirectDamage += dmg;
                if (dmg > 0f) DirectHits++;
            }
            else if (s.IsAmountDerived)
            {
                RatioChainDamage += dmg;
            }
            else
            {
                IndependentProcDamage += dmg;
            }

            if (dmg > 0f)
            {
                Hits++;
                if (e.IsCrit) Crits++;
            }

            if (e.DamageType == "Physical") PhysicalDamage += dmg;
            else if (e.DamageType == "Magic") MagicDamage += dmg;
            else if (e.DamageType == "Pure") PureDamage += dmg;
            else OtherDamage += dmg;
        }

        public void AddHeal(TelemetryHealEvent e)
        {
            SourceIdentity s = e.Source;
            Key = s.RootRowKey;
            PlayerKey = s.PlayerKey;
            PlayerName = s.PlayerName;
            RootSkillKey = s.RootSkillKey;
            RootSkillName = s.RootSkillName;
            RootSkillConfigIndex = s.RootSkillConfigIndex;
            RootSkillSlot = s.RootSkillSlot;
            EffectiveHealing += e.EffectiveAmount;
        }

        public void AddShield(TelemetryShieldEvent e)
        {
            SourceIdentity s = e.Source;
            Key = s.RootRowKey;
            PlayerKey = s.PlayerKey;
            PlayerName = s.PlayerName;
            RootSkillKey = s.RootSkillKey;
            RootSkillName = s.RootSkillName;
            RootSkillConfigIndex = s.RootSkillConfigIndex;
            RootSkillSlot = s.RootSkillSlot;
            ShieldGranted += e.GrantedAmount;
        }

        public void Merge(CausalSlotRow d)
        {
            if (d == null) return;
            Key = d.Key;
            PlayerKey = d.PlayerKey;
            PlayerName = d.PlayerName;
            RootSkillKey = d.RootSkillKey;
            RootSkillName = d.RootSkillName;
            RootSkillConfigIndex = d.RootSkillConfigIndex;
            RootSkillSlot = d.RootSkillSlot != SkillSlotIds.Unknown ? d.RootSkillSlot : RootSkillSlot;
            DirectDamage += d.DirectDamage;
            RatioChainDamage += d.RatioChainDamage;
            IndependentProcDamage += d.IndependentProcDamage;
            EffectiveHealing += d.EffectiveHealing;
            ShieldGranted += d.ShieldGranted;
            Hits += d.Hits;
            DirectHits += d.DirectHits;
            Crits += d.Crits;
            PhysicalDamage += d.PhysicalDamage;
            MagicDamage += d.MagicDamage;
            PureDamage += d.PureDamage;
            OtherDamage += d.OtherDamage;
        }
    }

    public sealed class ModifierAttributionRow
    {
        public string Key;
        public string PlayerKey;
        public string PlayerName;
        public string SkillKey;
        public string SkillName;
        public string SourceKey;
        public string SourceName;
        public string TechnicalName;
        public string Stage;
        public int Count;
        public int ValidMultCount;
        public float CounterfactualDelta;
        public float ShapleyDelta;
        // TODO-v2-wire-strip: still serialized by Network/CombatSyncProtocol.cs
        public float PositiveShapley;
        // TODO-v2-wire-strip: still serialized by Network/CombatSyncProtocol.cs
        public float NegativeShapley;
        public double LogMultiplierSum;
        // TODO-v2-wire-strip: still serialized by Network/CombatSyncProtocol.cs
        public float LastMultiplier;
        // TODO-v2-wire-strip: still serialized by Network/CombatSyncProtocol.cs
        public int GemInstanceId;

        public float GeometricMeanMultiplier
        {
            get
            {
                int denom = ValidMultCount > 0 ? ValidMultCount : Count;
                if (denom <= 0) return 1f;
                double avgLog = LogMultiplierSum / denom;
                if (double.IsNaN(avgLog) || double.IsInfinity(avgLog)) return 1f;
                return (float)Math.Exp(Math.Max(-20.0, Math.Min(20.0, avgLog)));
            }
        }

        public ModifierAttributionRow Clone()
        {
            return (ModifierAttributionRow)MemberwiseClone();
        }

        public string DisplaySourceName()
        {
            string fallback = string.IsNullOrEmpty(SourceName) ? TechnicalName : SourceName;
            return IdentityResolver.LocalizeModifierSourceKey(SourceKey, fallback);
        }

        public void Add(TelemetryDamageEvent e, ProcessorStep step, StepAttribution attr)
        {
            PlayerKey = e.Source.PlayerKey;
            PlayerName = e.Source.PlayerName;
            SkillKey = e.Source.SkillKey;
            SkillName = e.Source.SkillName;
            SourceKey = step.SourceKey;
            SourceName = step.SourceName;
            TechnicalName = step.TechnicalName;
            Stage = step.Stage == TracePhase.Incoming ? "Incoming" : "Outgoing";
            GemInstanceId = step.GemInstanceId;

            Count++;
            CounterfactualDelta += attr.CounterfactualDelta;
            ShapleyDelta += attr.ShapleyDelta;
            if (attr.ShapleyDelta >= 0f) PositiveShapley += attr.ShapleyDelta;
            else NegativeShapley += attr.ShapleyDelta;

            float mult = attr.EffectiveMultiplier;
            if (mult > 0.00001f && !float.IsNaN(mult) && !float.IsInfinity(mult))
            {
                LogMultiplierSum += Math.Log(mult);
                ValidMultCount++;
            }
            LastMultiplier = mult;
        }

        public void Merge(ModifierAttributionRow d)
        {
            if (d == null) return;
            Key = d.Key;
            PlayerKey = d.PlayerKey;
            PlayerName = d.PlayerName;
            SkillKey = d.SkillKey;
            SkillName = d.SkillName;
            SourceKey = d.SourceKey;
            SourceName = d.SourceName;
            TechnicalName = d.TechnicalName;
            Stage = d.Stage;
            GemInstanceId = d.GemInstanceId;
            Count += d.Count;
            ValidMultCount += d.ValidMultCount;
            CounterfactualDelta += d.CounterfactualDelta;
            ShapleyDelta += d.ShapleyDelta;
            PositiveShapley += d.PositiveShapley;
            NegativeShapley += d.NegativeShapley;
            LogMultiplierSum += d.LogMultiplierSum;
            LastMultiplier = d.LastMultiplier;
        }
    }

    public sealed class SupportRow
    {
        public string Key;
        public string PlayerKey;
        public string PlayerName;
        public string SkillKey;
        public int SkillConfigIndex;
        public string SecondaryKey;
        public bool IsTakenRow;
        public bool IsSelfDamage;
        public string SourceName;
        public string TechnicalName;

        public float EffectiveHeal;
        public float Overheal;
        public float SelfHeal;
        public float AllyHeal;
        public float ShieldGranted;
        public float ShieldAbsorbed;
        public float DamageTaken;
        public float ArmorPrevented;
        public float ImmunityPrevented;
        // TODO-v2-wire-strip: still serialized by Network/CombatSyncProtocol.cs
        public int HealCount;
        // TODO-v2-wire-strip: still serialized by Network/CombatSyncProtocol.cs
        public int ShieldCount;
        // TODO-v2-wire-strip: still serialized by Network/CombatSyncProtocol.cs
        public int DamageTakenHits;
        public int Crits;

        public float TotalValue
        {
            get { return EffectiveHeal + ShieldGranted + ShieldAbsorbed + DamageTaken; }
        }

        public SupportRow Clone()
        {
            return (SupportRow)MemberwiseClone();
        }

        public string DisplayName(bool includePlayer)
        {
            string name = IdentityResolver.LocalizeSupportSource(SkillKey, SkillConfigIndex, SecondaryKey, IsTakenRow, IsSelfDamage, SourceName);
            if (includePlayer && !string.IsNullOrEmpty(PlayerName))
            {
                return PlayerName + " > " + name;
            }
            return name;
        }

        public void Merge(SupportRow d)
        {
            if (d == null) return;
            Key = d.Key;
            PlayerKey = d.PlayerKey;
            PlayerName = d.PlayerName;
            if (!string.IsNullOrEmpty(d.SkillKey)) SkillKey = d.SkillKey;
            SkillConfigIndex = d.SkillConfigIndex;
            if (!string.IsNullOrEmpty(d.SecondaryKey)) SecondaryKey = d.SecondaryKey;
            IsTakenRow = IsTakenRow || d.IsTakenRow;
            IsSelfDamage = IsSelfDamage || d.IsSelfDamage;
            SourceName = d.SourceName;
            TechnicalName = d.TechnicalName;
            EffectiveHeal += d.EffectiveHeal;
            Overheal += d.Overheal;
            SelfHeal += d.SelfHeal;
            AllyHeal += d.AllyHeal;
            ShieldGranted += d.ShieldGranted;
            ShieldAbsorbed += d.ShieldAbsorbed;
            DamageTaken += d.DamageTaken;
            ArmorPrevented += d.ArmorPrevented;
            ImmunityPrevented += d.ImmunityPrevented;
            HealCount += d.HealCount;
            ShieldCount += d.ShieldCount;
            DamageTakenHits += d.DamageTakenHits;
            Crits += d.Crits;
        }
    }

    public sealed class DeathRecapEvent
    {
        public float GameTime;
        public string SourceKey;
        public string SourceName;
        public float Damage;
        public bool IsSelfDamage;
        public bool IsFatal;
        public float HpAfter;

        public DeathRecapEvent Clone()
        {
            return (DeathRecapEvent)MemberwiseClone();
        }
    }

    public sealed class DeathRecapRecord
    {
        public int Id;
        public float GameTime;
        public string PlayerKey;
        public string PlayerName;
        public int ZoneIndex;
        public int RoomIndex;
        public string KillerName;
        public float TotalWindowDamage;
        public List<DeathRecapEvent> Events = new List<DeathRecapEvent>();

        public DeathRecapRecord Clone()
        {
            DeathRecapRecord copy = new DeathRecapRecord();
            copy.Id = Id;
            copy.GameTime = GameTime;
            copy.PlayerKey = PlayerKey;
            copy.PlayerName = PlayerName;
            copy.ZoneIndex = ZoneIndex;
            copy.RoomIndex = RoomIndex;
            copy.KillerName = KillerName;
            copy.TotalWindowDamage = TotalWindowDamage;
            if (Events != null)
            {
                for (int i = 0; i < Events.Count; i++)
                {
                    if (Events[i] != null) copy.Events.Add(Events[i].Clone());
                }
            }
            return copy;
        }
    }

    public sealed class ScopeSnapshot
    {
        public ScopeSummary Summary;
        public float[] TimelineBuckets;
        public List<DamageSourceRow> Damage = new List<DamageSourceRow>();
        public List<CausalSlotRow> Slots = new List<CausalSlotRow>();
        public List<ModifierAttributionRow> Modifiers = new List<ModifierAttributionRow>();
        public List<SupportRow> Support = new List<SupportRow>();
    }

    public sealed class EncounterRecord
    {
        public int Id;
        public string Label;
        public int ZoneIndex;
        public int RoomIndex;
        public bool HasBoss;
        public string BossName;
        public float BossTtkSeconds;
        public float ActiveCombatSeconds;
        public float TotalDamage;
        public float BossDamage;
        public float ActiveDps;
        public ScopeSnapshot Snapshot;
    }

    public sealed class CombatRunFile
    {
        public int SchemaVersion = 4;
        public string RunId;
        public string SavedUtc;
        public ScopeSnapshot Run;
        public List<PlayerEpochSnapshot> Epochs = new List<PlayerEpochSnapshot>();
        public List<EncounterRecord> Encounters = new List<EncounterRecord>();
        public List<DeathRecapRecord> DeathRecaps = new List<DeathRecapRecord>();
    }
}
