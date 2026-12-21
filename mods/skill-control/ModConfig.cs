using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    public sealed class ModConfig
    {
        public int ConfigVersion;

        public string LanguageOverride = "auto";

        public bool EnableSkillControl = true;
        public bool AutoCastServerOnly = true;
        public bool ForceMassCleanseToSelf = true;
        public bool PreferSelfForCleanse = true;
        public bool PreferLowestHealthAlly = true;
        public bool ShowRewriteNotifications;
        public string FriendlySkillKeywords = "MassCleanse,Cleanse,Purify,MassProtection,Protection,Purgatory_Heal,Heal,Shield,Sanctuary,HarmlessWhispers,RepulsiveShield,Baptism,OrbOfLight";
        public string SelfSkillKeywords = "MassCleanse,Cleanse,Purify";
        public string NeverRewriteKeywords = "Damage,Strike,Aftershock,StaticDischarge,Tranquility_Damage,VileStrike,Atk";

        public bool EnableCombatInsight = true;
        public bool ShowUpgradeImpactPreview = true;
        public bool ShowBuildSynergyPreview = true;
        public bool ShowGroundGemAdvice = true;
        public bool ShowBuildDiagnostics = true;
        public bool TrackProcessorContributions = true;
        public bool TrackFormulaBreakdown = true;
        public bool IncludeNoTrackingDamage;
        public bool IncludeFriendlyDamage;
        public bool IncludeEnvironmentDamage;
        public bool IncludePropDamage;
        public bool IncludeTrainingTargets = true;
        public bool ShowTechnicalSourceNames;
        public bool IncludePlayerName = true;

        public bool ShowPinnedPanel = true;
        public string PinnedScope = ScopeKeys.Room;
        public string PinnedDisplayMode = PinnedViewModes.CausalSlots;
        public string HudMode = HudModes.Standard;
        public string HudBarColorMode = HudBarColorModes.Causal;
        public bool HudLocked;
        public bool HasHudPosition;
        public float HudPositionX;
        public float HudPositionY;
        public bool ShowTooltipRankBadge = true;
        public int AdvisorGemQualityStep = 100;
        public string AdvisorSortMode = AdvisorSortModes.BuildDps;
        public string AttributionSortMode = AttributionSortModes.Counterfactual;
        public string DetailScope = ScopeKeys.Run;

        public float PanelWidth = 440f;
        public float PanelHeight = 440f;
        public float PanelTop = 260f;
        public float PanelBottom = 24f;
        public float PanelRight = 12f;
        public float PanelOpacity = 0.90f;
        public float PanelTitleFontSize = 15f;
        public float PanelFontSize = 13f;
        public float PanelSubFontSize = 11f;
        public float PanelRowHeight = 48f;
        public int PanelRows = 6;
        public int SourceMaxCharacters = 34;

        public float DetailWindowFontSize = 14f;
        public float DetailWindowWidth = 1180f;
        public float DetailWindowHeight = 760f;
        public bool HasDetailWindowPosition;
        public float DetailWindowPositionX;
        public float DetailWindowPositionY;
        public int DetailRows = 45;

        public float MultiplayerSyncInterval = 1.5f;

        public KeyCode ToggleWindowKey = KeyCode.F7;
        public KeyCode ResetStatsKey = KeyCode.F6;

        public void Normalize()
        {
            if (ConfigVersion < 7)
            {
                if (!PinnedViewModes.IsValid(PinnedDisplayMode)) PinnedDisplayMode = PinnedViewModes.CausalSlots;
                if (!HudModes.IsValid(HudMode)) HudMode = HudModes.Standard;
                if (!HudBarColorModes.IsValid(HudBarColorMode)) HudBarColorMode = HudBarColorModes.Causal;
                if (DetailWindowWidth < 1100f) DetailWindowWidth = 1140f;
                if (DetailWindowHeight < 720f) DetailWindowHeight = 740f;
                ConfigVersion = 7;
            }
            if (ConfigVersion < 8)
            {
                if (string.IsNullOrWhiteSpace(LanguageOverride)) LanguageOverride = "auto";
                if (!AdvisorSortModes.IsValid(AdvisorSortMode)) AdvisorSortMode = AdvisorSortModes.BuildDps;
                ShowGroundGemAdvice = true;
                ShowBuildDiagnostics = true;
                if (DetailWindowWidth < 1140f) DetailWindowWidth = 1180f;
                if (DetailWindowHeight < 740f) DetailWindowHeight = 760f;
                ConfigVersion = 8;
            }

            if (string.IsNullOrWhiteSpace(LanguageOverride)
                || (!string.Equals(LanguageOverride, "auto", System.StringComparison.OrdinalIgnoreCase)
                    && !Loc.IsSupportedCode(LanguageOverride)))
            {
                LanguageOverride = "auto";
            }

            PanelWidth = Mathf.Clamp(PanelWidth, 340f, 900f);
            PanelHeight = Mathf.Clamp(PanelHeight, 200f, 1200f);
            PanelTop = Mathf.Clamp(PanelTop, 0f, 1200f);
            PanelBottom = Mathf.Clamp(PanelBottom, 0f, 600f);
            PanelRight = Mathf.Clamp(PanelRight, 0f, 600f);
            PanelOpacity = Mathf.Clamp(PanelOpacity, 0.25f, 0.98f);
            PanelTitleFontSize = Mathf.Clamp(PanelTitleFontSize, 11f, 30f);
            PanelFontSize = Mathf.Clamp(PanelFontSize, 10f, 26f);
            PanelSubFontSize = Mathf.Clamp(PanelSubFontSize, 9f, 22f);
            PanelRowHeight = Mathf.Clamp(PanelRowHeight, 36f, 88f);
            PanelRows = Mathf.Clamp(PanelRows, 3, 18);
            SourceMaxCharacters = Mathf.Clamp(SourceMaxCharacters, 18, 100);
            DetailWindowFontSize = Mathf.Clamp(DetailWindowFontSize, 11f, 24f);
            DetailWindowWidth = Mathf.Clamp(DetailWindowWidth, 780f, 1600f);
            DetailWindowHeight = Mathf.Clamp(DetailWindowHeight, 540f, 1200f);
            DetailRows = Mathf.Clamp(DetailRows, 10, 120);
            MultiplayerSyncInterval = Mathf.Clamp(MultiplayerSyncInterval, 1f, 5f);

            if (!ScopeKeys.IsValid(PinnedScope)) PinnedScope = ScopeKeys.Room;
            if (!ScopeKeys.IsValid(DetailScope)) DetailScope = ScopeKeys.Run;
            if (!PinnedViewModes.IsValid(PinnedDisplayMode)) PinnedDisplayMode = PinnedViewModes.CausalSlots;
            if (!HudModes.IsValid(HudMode)) HudMode = HudModes.Standard;
            if (!HudBarColorModes.IsValid(HudBarColorMode)) HudBarColorMode = HudBarColorModes.Causal;
            if (!AdvisorSortModes.IsValid(AdvisorSortMode)) AdvisorSortMode = AdvisorSortModes.BuildDps;
            if (!AttributionSortModes.IsValid(AttributionSortMode)) AttributionSortMode = AttributionSortModes.Counterfactual;
            AdvisorGemQualityStep = AdvisorGemQualityStep <= 75 ? 50 : 100;
        }
    }

    public static class AdvisorSortModes
    {
        public const string BuildDps = "BuildDps";
        public const string DustRoi = "DustRoi";

        public static bool IsValid(string v)
        {
            return v == BuildDps || v == DustRoi;
        }
    }

    public static class HudModes
    {
        public const string Minimal = "Minimal";
        public const string Standard = "Standard";
        public const string Support = "Support";

        public static bool IsValid(string v)
        {
            return v == Minimal || v == Standard || v == Support;
        }

        public static string Next(string v)
        {
            if (v == Standard) return Minimal;
            if (v == Minimal) return Support;
            return Standard;
        }

        public static string Label(string v)
        {
            if (v == Minimal) return Loc.T("极简", "Mini");
            if (v == Support) return Loc.T("支援", "Sup");
            return Loc.T("标准", "Std");
        }
    }

    public static class HudBarColorModes
    {
        public const string Causal = "Causal";
        public const string DamageType = "DamageType";

        public static bool IsValid(string v)
        {
            return v == Causal || v == DamageType;
        }

        public static string Label(string v)
        {
            if (v == DamageType) return Loc.T("伤害类型", "Dmg Type");
            return Loc.T("因果构成", "Causal");
        }
    }

    public static class PinnedViewModes
    {
        public const string CausalSlots = "CausalSlots";
        public const string DirectSources = "DirectSources";
        public const string Players = "Players";
        public const string Support = "Support";

        public static bool IsValid(string v)
        {
            return v == CausalSlots || v == DirectSources || v == Players || v == Support;
        }

        public static string FromIndex(int i)
        {
            if (i == 1) return DirectSources;
            if (i == 2) return Players;
            if (i == 3) return Support;
            return CausalSlots;
        }

        public static int ToIndex(string v)
        {
            if (v == DirectSources) return 1;
            if (v == Players) return 2;
            if (v == Support) return 3;
            return 0;
        }

        public static string Label(string v)
        {
            if (v == DirectSources) return Loc.T("直接来源", "Direct");
            if (v == Players) return Loc.T("玩家排行", "Players");
            if (v == Support) return Loc.T("治疗护盾", "Support");
            return Loc.T("槽位归因", "Slots");
        }
    }

    public static class AttributionSortModes
    {
        public const string Counterfactual = "Counterfactual";
        public const string Shapley = "Shapley";

        public static bool IsValid(string v)
        {
            return v == Counterfactual || v == Shapley;
        }
    }

    public static class ScopeKeys
    {
        public const string Run = "Run";
        public const string Map = "Map";
        public const string Room = "Room";

        public static bool IsValid(string value)
        {
            return value == Run || value == Map || value == Room;
        }

        public static byte ToCode(string value)
        {
            if (value == Map) return 1;
            if (value == Room) return 2;
            return 0;
        }

        public static string FromCode(byte value)
        {
            if (value == 1) return Map;
            if (value == 2) return Room;
            return Run;
        }

        public static int ToIndex(string value)
        {
            if (value == Map) return 1;
            if (value == Room) return 2;
            return 0;
        }

        public static string FromIndex(int index)
        {
            if (index == 1) return Map;
            if (index == 2) return Room;
            return Run;
        }
    }
}
