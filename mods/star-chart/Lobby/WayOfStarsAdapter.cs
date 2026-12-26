using System;
using System.Collections;
using System.Collections.Generic;

namespace ShapeOfDreamsStarChart.Lobby
{
    internal sealed class TravelerWayOfStarsRow
    {
        public string HeroKey = string.Empty;
        public bool IsUnlocked;
        public int MasteryLevel;
        public long CurrentMasteryPoints;
        public long NextLevelMasteryPoints;
        public int CompletedLimboDepth;
        public int MaxLimboDepth;
        public int UnlockedStarSlots;
        public int MaxStarSlots;
        public int NextSlotRequiredLevel;
        public int NextSlotRequiredStardust;
        public int StoryNodesUnlocked;
        public int StoryNodesTotal;
        public int StoryNodesClaimable;
        public bool PolarisNodeUnlocked;
    }

    /// <summary>
    /// Strictly read-only v1.4 Way of Stars &amp; Traveler Mastery adapter over DewProfile.storyNodes,
    /// TravelerStoryPresenter, TravelerStoryNodeDef, and DewProfileStats.
    /// Never mutates DewProfile.storyNodes or Cross-Save sync fields.
    /// </summary>
    internal static class WayOfStarsAdapter
    {
        private static readonly StarType[] Categories =
        {
            StarType.Destruction, StarType.Life, StarType.Imagination, StarType.Flexible
        };

        public static bool IsAnyPolarisEndingNodeUnlocked()
        {
            List<TravelerWayOfStarsRow> rows = ReadAllTravelers();
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].PolarisNodeUnlocked) return true;
            }
            return false;
        }

        public static List<TravelerWayOfStarsRow> ReadAllTravelers()
        {
            List<TravelerWayOfStarsRow> rows = new List<TravelerWayOfStarsRow>();
            DewProfile profile = DewSave.profileMain;
            DewProfileStats stats = DewSave.profileStats;
            if (profile == null) return rows;

            int maxLimbo = SafeMaxLimboDepth();
            List<string> orderedHeroes = CollectOrderedHeroKeys();
            IDictionary storyNodesDict = ReflectionHelper.ReadMember(profile, "storyNodes") as IDictionary;
            Type presenterType = ReflectionHelper.FindType("TravelerStoryPresenter");

            for (int i = 0; i < orderedHeroes.Count; i++)
            {
                string heroKey = orderedHeroes[i];
                TravelerWayOfStarsRow row = new TravelerWayOfStarsRow();
                row.HeroKey = heroKey;
                row.MaxLimboDepth = maxLimbo;

                DewProfile.UnlockData unlockData;
                if (profile.heroes != null && profile.heroes.TryGetValue(heroKey, out unlockData) && unlockData != null)
                {
                    row.IsUnlocked = unlockData.isAvailableInGame || unlockData.status == UnlockStatus.Complete;
                }

                if (stats != null && stats.heroes != null)
                {
                    DewProfileStats.HeroData hData;
                    if (stats.heroes.TryGetValue(heroKey, out hData) && hData != null)
                    {
                        row.MasteryLevel = hData.masteryLevel;
                        row.CurrentMasteryPoints = hData.currentMasteryPoints;
                        row.CompletedLimboDepth = hData.completedLimboDepth;
                    }
                }

                try
                {
                    row.NextLevelMasteryPoints = Dew.GetRequiredMasteryPointsToLevelUp(row.MasteryLevel);
                }
                catch
                {
                    row.NextLevelMasteryPoints = 0;
                }

                PopulateStarSlotCounts(profile, heroKey, row);
                PopulateStoryNodes(presenterType, storyNodesDict, heroKey, row);
                rows.Add(row);
            }

            return rows;
        }

        private static List<string> CollectOrderedHeroKeys()
        {
            List<string> result = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                if (Dew.HeroOrder != null)
                {
                    for (int i = 0; i < Dew.HeroOrder.Count; i++)
                    {
                        string h = Dew.HeroOrder[i];
                        if (!string.IsNullOrEmpty(h) && Dew.IsHeroIncludedInGame(h) && seen.Add(h))
                        {
                            result.Add(h);
                        }
                    }
                }
            }
            catch
            {
            }

            try
            {
                if (Dew.allHeroes != null)
                {
                    for (int i = 0; i < Dew.allHeroes.Count; i++)
                    {
                        Type ht = Dew.allHeroes[i];
                        if (ht == null) continue;
                        string name = ht.Name;
                        if (Dew.IsHeroIncludedInGame(name) && seen.Add(name))
                        {
                            result.Add(name);
                        }
                    }
                }
            }
            catch
            {
            }

            return result;
        }

        private static void PopulateStarSlotCounts(DewProfile profile, string heroKey, TravelerWayOfStarsRow row)
        {
            try
            {
                Hero heroPrefab = DewResources.GetByShortTypeName<Hero>(heroKey, ResourceLoadSettings.Light);
                if (heroPrefab == null) return;

                DewProfile.HeroStarSlotUnlockData slotUnlocks = null;
                if (profile.heroUnlockedStarSlots != null)
                {
                    profile.heroUnlockedStarSlots.TryGetValue(heroKey, out slotUnlocks);
                }

                int totalUnlocked = 0;
                int totalMax = 0;
                int extraSlotsBought = 0;
                for (int c = 0; c < Categories.Length; c++)
                {
                    StarType cat = Categories[c];
                    HeroConstellationSettings settings = heroPrefab.GetConstellationSettings(cat);
                    if (settings == null) continue;
                    List<int> added = slotUnlocks != null ? slotUnlocks.Get(cat) : null;
                    int catUnlocked = settings.defaultCount + (added != null ? added.Count : 0);
                    if (catUnlocked > settings.maxCount) catUnlocked = settings.maxCount;
                    totalUnlocked += catUnlocked;
                    totalMax += settings.maxCount;
                    if (added != null) extraSlotsBought += added.Count;
                }

                row.UnlockedStarSlots = totalUnlocked;
                row.MaxStarSlots = totalMax;

                if (totalUnlocked < totalMax)
                {
                    row.NextSlotRequiredLevel = Dew.GetRequiredMasteryLevelForStarSlotUnlock(extraSlotsBought);
                    row.NextSlotRequiredStardust = Dew.GetRequiredStardustForStarSlotUnlock(extraSlotsBought);
                }
            }
            catch
            {
            }
        }

        private static void PopulateStoryNodes(Type presenterType, IDictionary storyNodesDict, string heroKey, TravelerWayOfStarsRow row)
        {
            try
            {
                IList nodeDefs = null;
                if (presenterType != null)
                {
                    object listObj;
                    if (ReflectionHelper.TryInvokeStatic(presenterType, "GetStoryDefForHero", new object[] { heroKey }, out listObj))
                    {
                        nodeDefs = listObj as IList;
                    }
                }

                if (nodeDefs == null || nodeDefs.Count == 0)
                {
                    // Fallback: infer Lv 40 Polaris milestone from Mastery when story defs aren't loaded yet
                    row.PolarisNodeUnlocked = row.MasteryLevel >= 40 && storyNodesDict != null && storyNodesDict.Count > 0;
                    return;
                }

                row.StoryNodesTotal = nodeDefs.Count;
                for (int i = 0; i < nodeDefs.Count; i++)
                {
                    object def = nodeDefs[i];
                    if (def == null) continue;
                    string nodeId = ReflectionHelper.ReadString(def, "Id");
                    bool isPolaris = ReflectionHelper.ReadBool(def, "unlocksPolarisEnding", false);

                    bool isUnlocked = false;
                    bool canUnlockNow = false;

                    if (presenterType != null)
                    {
                        object stateObj;
                        if (ReflectionHelper.TryInvokeStatic(presenterType, "GetNodeState", new object[] { def }, out stateObj) && stateObj != null)
                        {
                            string stateName = stateObj.ToString();
                            if (stateName.IndexOf("Unlocked", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                stateName.IndexOf("Complete", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                stateName.IndexOf("Claimed", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                isUnlocked = true;
                            }
                        }

                        object canObj;
                        if (!isUnlocked &&
                            ReflectionHelper.TryInvokeStatic(presenterType, "CanUnlockNow", new object[] { def }, out canObj) &&
                            canObj is bool)
                        {
                            canUnlockNow = (bool)canObj;
                        }
                    }

                    if (!isUnlocked && storyNodesDict != null && !string.IsNullOrEmpty(nodeId) && storyNodesDict.Contains(nodeId))
                    {
                        object nodeData = storyNodesDict[nodeId];
                        if (nodeData != null)
                        {
                            bool flag = ReflectionHelper.ReadBool(nodeData, "isUnlocked", false) ||
                                        ReflectionHelper.ReadBool(nodeData, "unlocked", false);
                            if (flag) isUnlocked = true;
                        }
                    }

                    if (isUnlocked)
                    {
                        row.StoryNodesUnlocked++;
                        if (isPolaris) row.PolarisNodeUnlocked = true;
                    }
                    else if (canUnlockNow)
                    {
                        row.StoryNodesClaimable++;
                    }
                }
            }
            catch
            {
            }
        }

        private static int SafeMaxLimboDepth()
        {
            try
            {
                int d = GameMod_Limbo.GetMaxDepths();
                return d > 0 ? d : 6;
            }
            catch
            {
                return 6;
            }
        }
    }
}
