using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    public sealed class ModConfig
    {
        public int ConfigVersion;

        public string LanguageOverride = "auto";
        public string ExperienceTier = ExperienceTiers.Standard;
        public string TooltipDetailLevel = ExperienceTiers.Standard;
        public bool ExpandAdvancedSettings;

        public bool EnableSkillControl;
        public bool AutoCastServerOnly = true;
        public bool ForceMassCleanseToSelf = true;
        public bool PreferSelfForCleanse = true;
        public bool PreferLowestHealthAlly = true;
        public bool ShowRewriteNotifications;
        public float HybridAllyHealThreshold = 0.70f;
        public string FriendlySkillKeywords = "MassCleanse,Cleanse,MassProtection,Protection,Heal,Shield,Sanctuary,Baptism";
        public string SelfSkillKeywords = "MassCleanse,Cleanse";
        public string NeverRewriteKeywords = "Damage,Strike,Aftershock,StaticDischarge,Tranquility_Damage,VileStrike,Atk";

        public bool EnableCombatInsight = true;
        public bool ShowUpgradeImpactPreview = true;
        public bool ShowChaosRewardPreview = true;
        public bool ShowDragSwapPreview = true;
        public bool ShowBuildSynergyPreview = true;
        public bool ShowGroundGemAdvice = true;
        public bool ShowFloorDropAdvice = true;
        public bool ShowBuildDiagnostics = true;
        public bool ShowTooltipCostRoi = true;
        public bool ShowTooltipHoldDetailsHint = true;
        public bool TrackProcessorContributions = true;
        public bool TrackFormulaBreakdown = true;
        public bool IncludeNoTrackingDamage;
        public bool IncludeFriendlyDamage;
        public bool IncludeEnvironmentDamage;
        public bool IncludePropDamage;
        public bool ShowTechnicalSourceNames;
        public bool IncludePlayerName = true;

        public bool ShowPinnedPanel = true;
        public string PinnedScope = ScopeKeys.Room;
        public string HudMode = HudModes.Standard;
        public string HudBarColorMode = HudBarColorModes.Causal;
        public bool HudLocked;
        public bool HudLockedClickThrough = true;
        public bool HudOutOfCombatFade;
        public float HudOutOfCombatOpacity = 0.35f;
        public bool PinTopUpgradeOnMiniHud = true;
        public bool ConfirmF6Reset = true;
        public bool HasHudPosition;
        public float HudPositionX;
        public float HudPositionY;
        public bool ShowTooltipRankBadge = true;
        public int AdvisorGemQualityStep = 50;
        public string AdvisorSortMode = AdvisorSortModes.BuildDps;
        public string AttributionSortMode = AttributionSortModes.Counterfactual;
        public string DetailScope = ScopeKeys.Run;

        public float PanelWidth = 440f;
        public float PanelTop = 260f;
        public float PanelRight = 12f;
        public float PanelOpacity = 0.90f;
        public float PanelTitleFontSize = 15f;
        public float PanelFontSize = 13f;
        public float PanelSubFontSize = 11f;
        public float PanelRowHeight = 54f;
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

        private const string OldDefaultFriendlyKeywords =
            "MassCleanse,Cleanse,Purify,MassProtection,Protection,Purgatory_Heal,Heal,Shield,Sanctuary,HarmlessWhispers,RepulsiveShield,Baptism,OrbOfLight";
        private const string OldDefaultSelfKeywords = "MassCleanse,Cleanse,Purify";

        public void SetAllHintsEnabled(bool enabled)
        {
            ShowUpgradeImpactPreview = enabled;
            ShowTooltipRankBadge = enabled;
            ShowChaosRewardPreview = enabled;
            ShowDragSwapPreview = enabled;
            ShowGroundGemAdvice = enabled;
            ShowFloorDropAdvice = enabled;
            ShowBuildSynergyPreview = enabled;
            ShowBuildDiagnostics = enabled;
            ShowTooltipCostRoi = enabled;
            ShowTooltipHoldDetailsHint = enabled;
        }

        public void ApplyExperienceTier(string tier)
        {
            string target = ExperienceTiers.IsValid(tier) ? tier : ExperienceTiers.Standard;
            ExperienceTier = target;
            TooltipDetailLevel = target;

            if (target == ExperienceTiers.Lite)
            {
                HudMode = HudModes.Minimal;
                HudOutOfCombatFade = true;
                PinTopUpgradeOnMiniHud = true;
                ShowUpgradeImpactPreview = true;
                ShowTooltipRankBadge = true;
                ShowChaosRewardPreview = true;
                ShowDragSwapPreview = true;
                ShowGroundGemAdvice = true;
                ShowFloorDropAdvice = true;
                ShowBuildSynergyPreview = false;
                ShowBuildDiagnostics = false;
                ShowTooltipCostRoi = true;
                ShowTooltipHoldDetailsHint = true;
                ShowTechnicalSourceNames = false;
                ExpandAdvancedSettings = false;
            }
            else if (target == ExperienceTiers.Expert)
            {
                HudMode = HudModes.Standard;
                HudOutOfCombatFade = false;
                PinTopUpgradeOnMiniHud = true;
                ShowUpgradeImpactPreview = true;
                ShowTooltipRankBadge = true;
                ShowChaosRewardPreview = true;
                ShowDragSwapPreview = true;
                ShowGroundGemAdvice = true;
                ShowFloorDropAdvice = true;
                ShowBuildSynergyPreview = true;
                ShowBuildDiagnostics = true;
                ShowTooltipCostRoi = true;
                ShowTooltipHoldDetailsHint = true;
                ExpandAdvancedSettings = true;
            }
            else
            {
                HudMode = HudModes.Standard;
                HudOutOfCombatFade = false;
                PinTopUpgradeOnMiniHud = true;
                ShowUpgradeImpactPreview = true;
                ShowTooltipRankBadge = true;
                ShowChaosRewardPreview = true;
                ShowDragSwapPreview = true;
                ShowGroundGemAdvice = true;
                ShowFloorDropAdvice = true;
                ShowBuildSynergyPreview = true;
                ShowBuildDiagnostics = true;
                ShowTooltipCostRoi = true;
                ShowTooltipHoldDetailsHint = true;
                ShowTechnicalSourceNames = false;
                ExpandAdvancedSettings = false;
            }
        }

        public void Normalize()
        {
            if (ConfigVersion < 7)
            {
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
            if (ConfigVersion < 9)
            {
                HybridAllyHealThreshold = 0.70f;
                HudLockedClickThrough = true;
                HudOutOfCombatFade = false;
                HudOutOfCombatOpacity = 0.35f;
                PinTopUpgradeOnMiniHud = true;
                ConfirmF6Reset = true;
                if (string.Equals(FriendlySkillKeywords, OldDefaultFriendlyKeywords, System.StringComparison.Ordinal))
                {
                    FriendlySkillKeywords = "MassCleanse,Cleanse,MassProtection,Protection,Heal,Shield,Sanctuary,Baptism";
                }
                if (string.Equals(SelfSkillKeywords, OldDefaultSelfKeywords, System.StringComparison.Ordinal))
                {
                    SelfSkillKeywords = "MassCleanse,Cleanse";
                }
                ConfigVersion = 9;
            }
            if (ConfigVersion < 10)
            {
                if (!ExperienceTiers.IsValid(ExperienceTier)) ExperienceTier = ExperienceTiers.Standard;
                if (!ExperienceTiers.IsValid(TooltipDetailLevel)) TooltipDetailLevel = ExperienceTier;
                ConfigVersion = 10;
            }
            if (ConfigVersion < 11)
            {
                ShowChaosRewardPreview = true;
                ShowDragSwapPreview = true;
                ShowFloorDropAdvice = true;
                ShowTooltipCostRoi = true;
                ShowTooltipHoldDetailsHint = true;
                ConfigVersion = 11;
            }
            if (ConfigVersion < 12)
            {
                // Fresh installs default EnableSkillControl=false (Zero-[MOD] Cross-Play safe);
                // existing saved configs preserve their explicit EnableSkillControl preference.
                ConfigVersion = 12;
            }

            if (string.IsNullOrWhiteSpace(LanguageOverride)
                || (!string.Equals(LanguageOverride, "auto", System.StringComparison.OrdinalIgnoreCase)
                    && !Loc.IsSupportedCode(LanguageOverride)))
            {
                LanguageOverride = "auto";
            }

            HybridAllyHealThreshold = Mathf.Clamp(HybridAllyHealThreshold, 0.10f, 0.95f);
            HudOutOfCombatOpacity = Mathf.Clamp(HudOutOfCombatOpacity, 0.10f, 0.90f);

            PanelWidth = Mathf.Clamp(PanelWidth, 340f, 900f);
            PanelTop = Mathf.Clamp(PanelTop, 0f, 1200f);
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

            if (!ExperienceTiers.IsValid(ExperienceTier)) ExperienceTier = ExperienceTiers.Standard;
            if (!ExperienceTiers.IsValid(TooltipDetailLevel)) TooltipDetailLevel = ExperienceTiers.Standard;
            if (!ScopeKeys.IsValid(PinnedScope)) PinnedScope = ScopeKeys.Room;
            if (!ScopeKeys.IsValid(DetailScope)) DetailScope = ScopeKeys.Run;
            if (!HudModes.IsValid(HudMode)) HudMode = HudModes.Standard;
            if (!HudBarColorModes.IsValid(HudBarColorMode)) HudBarColorMode = HudBarColorModes.Causal;
            if (!AdvisorSortModes.IsValid(AdvisorSortMode)) AdvisorSortMode = AdvisorSortModes.BuildDps;
            if (!AttributionSortModes.IsValid(AttributionSortMode)) AttributionSortMode = AttributionSortModes.Counterfactual;
            AdvisorGemQualityStep = AdvisorGemQualityStep <= 75 ? 50 : 100;
        }
    }

    public static class ExperienceTiers
    {
        public const string Lite = "Lite";
        public const string Standard = "Standard";
        public const string Expert = "Expert";

        public static bool IsValid(string v)
        {
            return v == Lite || v == Standard || v == Expert;
        }

        public static int Rank(string v)
        {
            if (v == Lite) return 0;
            if (v == Expert) return 2;
            return 1;
        }

        public static string Next(string v)
        {
            if (v == Lite) return Standard;
            if (v == Standard) return Expert;
            return Lite;
        }

        public static string Label(string v)
        {
            if (v == Lite) return Loc.T("L1 入门精简", "L1 Lite");
            if (v == Expert) return Loc.T("L3 硬核全量", "L3 Expert");
            return Loc.T("L2 标准进阶", "L2 Standard");
        }

        public static string ShortLabel(string v)
        {
            if (v == Lite) return Loc.T("L1 精简", "L1 Lite");
            if (v == Expert) return Loc.T("L3 硬核", "L3 Expert");
            return Loc.T("L2 标准", "L2 Std");
        }

        public static string Description(string v)
        {
            if (v == Lite)
            {
                return Loc.T(
                    "悬浮窗仅显示 1 行直接结论 + 极简 HUD（脱战自动淡化）；按住“显示详情”可临时展开明细。",
                    "1-line tooltip verdict + Minimal HUD (fades out of combat); hold Show Details to peek at changes.");
            }
            if (v == Expert)
            {
                return Loc.T(
                    "悬浮窗默认全量展开因果拆解、样本与公式注记，并展开全部高级遥测与调试选项。",
                    "Always-expanded tooltips with causal breakdown, samples & notes, plus all advanced controls.");
            }
            return Loc.T(
                "悬浮窗显示结论、性价比与核心变化 + 标准 HUD；按住“显示详情”展开完整因果拆解（推荐）。",
                "Verdict, ROI & core changes + Standard HUD; hold Show Details for full breakdown (Recommended).");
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
