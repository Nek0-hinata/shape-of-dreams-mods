using System;
using System.Collections.Generic;
using DewInternal;
using ShapeOfDreamsStarChart.Core;

namespace ShapeOfDreamsStarChart.Lobby
{
    /// <summary>
    /// Bridges native DewLocalization (13 official game languages) into StarChart's pure-C#
    /// BuildCardFormatter and UI labels.
    /// </summary>
    internal sealed class GameLocalizationBridge : IBuildNameResolver
    {
        public static readonly GameLocalizationBridge Shared = new GameLocalizationBridge();

        public string GetHeroName(string heroKey)
        {
            if (string.IsNullOrEmpty(heroKey)) return string.Empty;
            try
            {
                string val;
                if (DewLocalization.TryGetUIValue(heroKey + "_Name", out val) && !string.IsNullOrEmpty(val))
                {
                    return val;
                }
            }
            catch
            {
            }
            return StripPrefix(heroKey, "Hero_");
        }

        public string GetSkillName(string skillKey)
        {
            if (string.IsNullOrEmpty(skillKey)) return string.Empty;
            try
            {
                string key = DewLocalization.GetSkillKey(skillKey);
                string val = DewLocalization.GetSkillName(key, 0);
                if (!string.IsNullOrEmpty(val) && !val.StartsWith("!", StringComparison.Ordinal))
                {
                    return val;
                }
            }
            catch
            {
            }
            return StripPrefix(skillKey, "St_");
        }

        public string GetGemName(string gemKey)
        {
            if (string.IsNullOrEmpty(gemKey)) return string.Empty;
            try
            {
                string key = DewLocalization.GetGemKey(gemKey);
                string val = DewLocalization.GetGemName(key);
                if (!string.IsNullOrEmpty(val) && !val.StartsWith("!", StringComparison.Ordinal))
                {
                    return val;
                }
            }
            catch
            {
            }
            return StripPrefix(gemKey, "Gem_");
        }

        public string GetStarName(string starKey)
        {
            if (string.IsNullOrEmpty(starKey)) return string.Empty;
            try
            {
                string val = DewLocalization.GetStarName(starKey);
                if (!string.IsNullOrEmpty(val) && !val.StartsWith("!", StringComparison.Ordinal))
                {
                    return val;
                }
            }
            catch
            {
            }
            return StripPrefix(starKey, "Se_Star_");
        }

        public string GetStarDescription(string starKey, int level, float strength)
        {
            if (string.IsNullOrEmpty(starKey)) return string.Empty;
            try
            {
                List<LocaleNode> nodes = DewLocalization.GetStarDescription(starKey);
                if (nodes != null && nodes.Count > 0)
                {
                    DewLocalization.DescriptionSettings settings = new DewLocalization.DescriptionSettings();
                    settings.currentLevel = level;
                    settings.starStrength = strength;
                    return DewLocalization.ConvertDescriptionNodesToText(nodes, settings);
                }
            }
            catch
            {
            }
            return string.Empty;
        }

        public string GetLucidDreamName(string lucidKey)
        {
            if (string.IsNullOrEmpty(lucidKey)) return string.Empty;
            try
            {
                string val;
                if (DewLocalization.TryGetUIValue(lucidKey + "_Name", out val) && !string.IsNullOrEmpty(val))
                {
                    return val;
                }
                if (DewLocalization.TryGetUIValue(lucidKey, out val) && !string.IsNullOrEmpty(val))
                {
                    return val;
                }
            }
            catch
            {
            }
            return StripPrefix(lucidKey, "LucidDream_");
        }

        public string GetDifficultyName(string difficultyKey)
        {
            if (string.IsNullOrEmpty(difficultyKey)) return string.Empty;
            try
            {
                string val;
                if (DewLocalization.TryGetUIValue("Difficulty_" + difficultyKey + "_Name", out val) && !string.IsNullOrEmpty(val))
                {
                    return val;
                }
                if (DewLocalization.TryGetUIValue(difficultyKey + "_Name", out val) && !string.IsNullOrEmpty(val))
                {
                    return val;
                }
            }
            catch
            {
            }
            return difficultyKey;
        }

        public string GetItemName(string itemKey)
        {
            if (string.IsNullOrEmpty(itemKey)) return string.Empty;
            if (itemKey.StartsWith("Gem_", StringComparison.Ordinal)) return GetGemName(itemKey);
            if (itemKey.StartsWith("St_", StringComparison.Ordinal)) return GetSkillName(itemKey);
            if (itemKey.StartsWith("Hero_", StringComparison.Ordinal)) return GetHeroName(itemKey);
            if (itemKey.StartsWith("Se_Star_", StringComparison.Ordinal)) return GetStarName(itemKey);
            if (itemKey.StartsWith("LucidDream_", StringComparison.Ordinal)) return GetLucidDreamName(itemKey);
            try
            {
                string val;
                if (DewLocalization.TryGetUIValue(itemKey + "_Name", out val) && !string.IsNullOrEmpty(val))
                {
                    return val;
                }
            }
            catch
            {
            }
            return itemKey;
        }

        public string GetAchievementName(string achKey)
        {
            if (string.IsNullOrEmpty(achKey)) return string.Empty;
            try
            {
                string val = DewLocalization.GetAchievementName(achKey);
                if (!string.IsNullOrEmpty(val) && !val.StartsWith("!", StringComparison.Ordinal)) return val;
            }
            catch
            {
            }
            return achKey;
        }

        public string GetAchievementDescription(string achKey)
        {
            if (string.IsNullOrEmpty(achKey)) return string.Empty;
            try
            {
                string val = DewLocalization.GetAchievementDescription(achKey);
                if (!string.IsNullOrEmpty(val) && !val.StartsWith("!", StringComparison.Ordinal)) return val;
            }
            catch
            {
            }
            return string.Empty;
        }

        public string GetReverieName(string reverieType)
        {
            if (string.IsNullOrEmpty(reverieType)) return string.Empty;
            try
            {
                string val;
                if (DewLocalization.TryGetUIValue("Reverie_" + reverieType + "_Name", out val) && !string.IsNullOrEmpty(val))
                {
                    return val;
                }
                if (DewLocalization.TryGetUIValue(reverieType + "_Name", out val) && !string.IsNullOrEmpty(val))
                {
                    return val;
                }
            }
            catch
            {
            }
            return reverieType;
        }

        public static BuildCardLabels CreateLocalizedCardLabels()
        {
            BuildCardLabels l = new BuildCardLabels();
            l.HeaderLobby = Loc.T("星轨大厅配装", "StarChart Lobby Preset");
            l.HeaderRun = Loc.T("星轨单局构筑", "StarChart Run Snapshot");
            l.Traveler = Loc.T("旅行者", "Traveler");
            l.Memories = Loc.T("记忆", "Memories");
            l.Constellations = Loc.T("星座", "Constellations");
            l.Destruction = Loc.T("破坏", "Destruction");
            l.Life = Loc.T("生命", "Life");
            l.Imagination = Loc.T("幻想", "Imagination");
            l.Flexible = Loc.T("灵活", "Flexible");
            l.Dejavu = Loc.T("既视感", "Deja Vu");
            l.DejavuCleared = Loc.T("（已清空）", "(Cleared)");
            l.ObliterationBans = Loc.T("湮灭禁用", "Obliteration Bans");
            l.LucidDreams = Loc.T("清醒梦", "Lucid Dreams");
            l.PlannedBuild = Loc.T("局内目标构筑", "Target In-Run Build");
            l.CoreTag = Loc.T("核心", "CORE");
            l.RunMeta = Loc.T("对局信息", "Run Info");
            l.LimboFmt = Loc.T("迷失域 {0}", "Limbo {0}");
            l.LoopFmt = Loc.T("第 {0} 周目", "Loop {0}");
            l.WorldsFmt = Loc.T("{0} 个世界", "{0} Worlds");
            l.BuildCode = Loc.T("构筑代码", "Build Code");
            l.OutcomePureWhite = Loc.T("纯白之梦", "Pure White Dream");
            l.OutcomeStarless = Loc.T("无星之径", "The Starless Path");
            l.OutcomeGameOver = Loc.T("旅途终结", "Game Over");
            l.OutcomeConceded = Loc.T("主动放弃", "Conceded");
            l.OutcomeInProgress = Loc.T("进行中", "In Progress");
            l.OutcomeUnknown = Loc.T("未知命运", "Unknown Fate");
            return l;
        }

        private static string StripPrefix(string s, string prefix)
        {
            if (s.StartsWith(prefix, StringComparison.Ordinal) && s.Length > prefix.Length)
            {
                return s.Substring(prefix.Length);
            }
            return s;
        }
    }
}
