using System;
using System.Collections.Generic;
using UnityEngine;
using ShapeOfDreamsStarChart.Core;

namespace ShapeOfDreamsStarChart
{
    internal sealed class ModConfig
    {
        public KeyCode ToggleHubKey = KeyCode.F4;
        public string LanguageOverride = "auto";
        public BuildCardFormat DefaultCardFormat = BuildCardFormat.Plain;

        public bool IncludeCosmeticsOnExport = false;
        public bool IncludeCosmeticsOnImport = false;
        public bool ShowPostRunCopyPill = true;
        public bool ShowLobbyLauncher = true;
        public bool ShowHeroDetailButton = true;
        public bool ShowDiscoveryToasts = true;
        public bool OverlayVisible = true;
        public bool OverlayHideInBossCombat = false;

        public int MaxPinnedGoals = 5;
        public List<string> PinnedGoalIds = new List<string>
        {
            "secret:cetus_snow",
            "secret:polaris_starless",
            "compendium:all"
        };

        public string ActiveChecklistCode = string.Empty;

        public void Normalize()
        {
            if (ToggleHubKey == KeyCode.None) ToggleHubKey = KeyCode.F4;
            if (string.IsNullOrWhiteSpace(LanguageOverride)) LanguageOverride = "auto";
            if (MaxPinnedGoals < 1) MaxPinnedGoals = 1;
            if (MaxPinnedGoals > 5) MaxPinnedGoals = 5;
            if (PinnedGoalIds == null) PinnedGoalIds = new List<string>();
            if (ActiveChecklistCode == null) ActiveChecklistCode = string.Empty;
        }
    }
}
