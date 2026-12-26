using System;
using System.Collections.Generic;

namespace ShapeOfDreamsDreamPact.Core
{
    public enum AntiCheatPolicy
    {
        MonitorAndAlert = 0,
        ChatBroadcast = 1,
        SanitizeAndClamp = 2,
        AutoKick = 3
    }

    public enum EvidenceTier
    {
        Tier1Deterministic = 1,
        Tier2CausalMismatch = 2,
        Tier3HeuristicAdvisory = 3
    }

    public enum IntegrityLevel
    {
        Verified = 0,
        ModdedContext = 1,
        Advisory = 2,
        Tampered = 3
    }

    public enum AntiYoinkMode
    {
        TimedLock = 0,
        PrivateUntilPing = 1
    }

    public enum JonasGuardMode
    {
        Off = 0,
        WarnAndGrace = 1,
        ChatVoteUnlock = 2,
        StrictInvulnerable = 3
    }

    public enum RiftReadinessMode
    {
        Off = 0,
        Advisory = 1,
        SoftGate = 2
    }

    public enum PactStarCategory
    {
        Destruction = 0,
        Life = 1,
        Imagination = 2,
        Flexible = 3
    }

    public enum PactSkillSlot
    {
        Q = 0,
        W = 1,
        E = 2,
        R = 3,
        Identity = 4,
        Movement = 5
    }

    public enum PactLockAction
    {
        Drop = 0,
        Dismantle = 1,
        Replace = 2,
        Sell = 3,
        DestructiveShrine = 4
    }

    public enum PactActionVerdict
    {
        None = 0,
        AlertOnly = 1,
        BroadcastChat = 2,
        SanitizeBlock = 3,
        KickPlayer = 4
    }

    public sealed class AnomalyRecord
    {
        public string RuleId = string.Empty;
        public EvidenceTier Tier = EvidenceTier.Tier3HeuristicAdvisory;
        public string PlayerGuid = string.Empty;
        public string PlayerName = string.Empty;
        public string SummaryZh = string.Empty;
        public string SummaryEn = string.Empty;
        public string Detail = string.Empty;
        public double TimestampSeconds;
        public int Count = 1;
        public bool WasSanitized;
        public bool WasBroadcast;

        public string DedupKey()
        {
            return (PlayerGuid ?? string.Empty) + "|" + (RuleId ?? string.Empty);
        }
    }

    public sealed class StarEntrySnapshot
    {
        public string Name = string.Empty;
        public int Level;
        public PactStarCategory ListCategory;
        public PactStarCategory PrefabCategory;
        public int MaxLevel = 1;
        public int RequiredMasteryLevel;
        public bool IsIncludedInGame = true;
        public bool MatchesHero = true;
        public bool IsIncompatible;
    }

    public sealed class LoadoutAuditInput
    {
        public string PlayerGuid = string.Empty;
        public string PlayerName = string.Empty;
        public string HeroTypeName = string.Empty;
        public bool IsHeroIncludedInGame = true;
        public bool IsHeroExcludedFromPool;
        public int HeroMasteryLevel;
        public bool HasProfileStats;
        public double JoinedElapsedSeconds;
        public int MaxDestructionSlots = 4;
        public int MaxLifeSlots = 4;
        public int MaxImaginationSlots = 4;
        public int MaxFlexibleSlots = 4;
        public int SkillQIndex;
        public int SkillRIndex;
        public int SkillTraitIndex;
        public int SkillMovementIndex;
        public int AvailableQCount = 1;
        public int AvailableRCount = 1;
        public int AvailableTraitCount = 1;
        public int AvailableMovementCount = 1;
        public string SelectedDejavuItem = string.Empty;
        public bool AllowDejavu = true;
        public bool IsDejavuBanned;
        public bool IsDejavuIncludedInGame = true;
        public List<StarEntrySnapshot> Stars = new List<StarEntrySnapshot>();
    }

    public sealed class GemSocketSnapshot
    {
        public uint NetId;
        public PactSkillSlot SkillSlot;
        public int GemIndex;
        public string GemTypeName = string.Empty;
        public int Quality = 100;
    }

    public sealed class SkillSlotSnapshot
    {
        public uint NetId;
        public PactSkillSlot Slot;
        public string SkillTypeName = string.Empty;
        public int Level = 1;
        public int MaxGemCount;
    }

    public sealed class EquipmentAuditInput
    {
        public string PlayerGuid = string.Empty;
        public string PlayerName = string.Empty;
        public int ZoneIndex;
        public int LoopIndex;
        public int ClearedCombatRooms;
        public bool IsContinueSave;
        public int[] AuthorizedMaxGemCounts = new int[] { 3, 3, 3, 3, 0, 0 };
        public bool HasServerSlotTracking;
        public List<SkillSlotSnapshot> Skills = new List<SkillSlotSnapshot>();
        public List<GemSocketSnapshot> Gems = new List<GemSocketSnapshot>();
    }

    public struct PureBaseStats
    {
        public float AttackDamage;
        public float AbilityPower;
        public float MaxHealth;
        public float MaxMana;
        public float HealthRegen;
        public float ManaRegen;
        public float CritAmp;
        public float CritChance;
        public float Tenacity;
        public float AbilityHaste;
        public float FireEffectAmp;
        public float ColdEffectAmp;
        public float LightEffectAmp;
        public float DarkEffectAmp;
        public float Armor;
    }

    public struct PureBonusStats
    {
        public float AttackDamageFlat;
        public float AttackDamagePercentage;
        public float AbilityPowerFlat;
        public float AbilityPowerPercentage;
        public float MaxHealthFlat;
        public float MaxHealthPercentage;
        public float MaxManaFlat;
        public float MaxManaPercentage;
        public float HealthRegenFlat;
        public float HealthRegenPercentage;
        public float ManaRegenFlat;
        public float ManaRegenPercentage;
        public float AttackSpeedPercentage;
        public float CritAmpFlat;
        public float CritAmpPercentage;
        public float CritChanceFlat;
        public float CritChancePercentage;
        public float TenacityFlat;
        public float TenacityPercentage;
        public float AbilityHasteFlat;
        public float AbilityHastePercentage;
        public float MovementSpeedPercentage;
        public float FireEffectAmpFlat;
        public float ColdEffectAmpFlat;
        public float LightEffectAmpFlat;
        public float DarkEffectAmpFlat;
        public float ArmorFlat;
        public float ArmorPercentage;
    }

    public struct PureFinalStats
    {
        public float AttackDamage;
        public float AbilityPower;
        public float MaxHealth;
        public float MaxHealthWithoutBonus;
        public float MaxMana;
        public float HealthRegen;
        public float ManaRegen;
        public float AttackSpeedMultiplier;
        public float CritAmp;
        public float CritChance;
        public float Tenacity;
        public float AbilityHaste;
        public float MovementSpeedMultiplier;
        public float FireEffectAmp;
        public float ColdEffectAmp;
        public float LightEffectAmp;
        public float DarkEffectAmp;
        public float Armor;
    }

    public sealed class StatProcessorFlags
    {
        public bool HasVesperApToAd;
        public float VesperRatio;
        public bool HasYubarAdToAp;
        public float YubarRatio;
        public bool HasKillingFlow;
        public float KillingFlowRatio;
        public bool HasAnnihilationStance;
        public float AnnihilationAtkSpdPct;
        public bool HasSupersymmetry;
        public bool HasCetusBonusHp;
        public float CetusAmp;
        public bool HasRoot;
        public float TotalSpeed;
        public float TotalSlow;
        public float TotalHaste;
        public float TotalCripple;
        public float TotalArmorFromStatusEffects;
    }

    public sealed class StatAuditInput
    {
        public string PlayerGuid = string.Empty;
        public string PlayerName = string.Empty;
        public int HeroLevel = 1;
        public int ZoneIndex;
        public int LoopIndex;
        public int ClearedCombatRooms;
        public float ElapsedGameTime;
        public bool IsContinueSave;
        public bool HasPrefabBaseline;
        public PureBaseStats PrefabBase;
        public PureBonusStats PrefabScaling;
        public PureBaseStats LiveBase;
        public PureBonusStats LiveScaling;
        public PureBonusStats LiveBonus;
        public PureFinalStats LiveFinal;
        public StatProcessorFlags Processors = new StatProcessorFlags();
        public int Gold;
        public int DreamDust;
        public int PlatinumCoin;
        public bool HasInfiniteUnattributedInvuln;
        public string InvulnSourceId = string.Empty;
    }

    public sealed class HostModCompatibilityProfile
    {
        public bool IsLobbyDeclaredModded;
        public bool RelaxGemSlotLimits;
        public bool RelaxDuplicateEssences;
        public bool RelaxLimboDejavu;
        public bool RelaxHeroAndStarPool;
        public bool HasUnknownGameplayMods;
        public List<string> DetectedGameplayModIds = new List<string>();
        public List<string> DetectedCustomDataModKeys = new List<string>();

        public bool ShouldDowngradeStatEnforcement()
        {
            return HasUnknownGameplayMods || RelaxHeroAndStarPool;
        }
    }

    public sealed class PlayerAuditState
    {
        public string PlayerGuid = string.Empty;
        public string PlayerName = string.Empty;
        public string HeroTypeName = string.Empty;
        public bool IsHost;
        public bool IsLocal;
        public IntegrityLevel Integrity = IntegrityLevel.Verified;
        public int Tier1Strikes;
        public int Tier2Count;
        public int Tier3Count;
        public int ConsecutiveFinalStatMismatches;
        public int ConsecutiveZeroDamageHits;
        public int ConsecutivePositionWarps;
        public PureFinalStats LastExpectedStats;
        public PureFinalStats LastActualStats;
        public readonly List<AnomalyRecord> Anomalies = new List<AnomalyRecord>();
    }
}
