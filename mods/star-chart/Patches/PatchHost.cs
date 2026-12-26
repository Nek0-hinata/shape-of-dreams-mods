using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ShapeOfDreamsStarChart.Patches
{
    /// <summary>
    /// Capability-isolated Harmony patch host.
    /// Strictly uses CreateClassProcessor(type).Patch() per group (NEVER PatchAll),
    /// degrades gracefully if a future game patch moves a Dew.UI signature, and cleanly unpatches on Dispose().
    /// All hooks are strictly read-only / pure client-side (isAlteringGameplay = false).
    /// </summary>
    internal sealed class PatchHost : IDisposable
    {
        private readonly Harmony _harmony;
        private readonly List<string> _failedGroups = new List<string>();
        private bool _disposed;

        public IList<string> FailedGroups { get { return _failedGroups; } }

        public PatchHost(string harmonyId)
        {
            _harmony = new Harmony(harmonyId);
        }

        public int InstallAll()
        {
            _failedGroups.Clear();
            InstallGroup("RunArchive", typeof(ConsumeGameResultPatch));
            InstallGroup("DiscoverySkill", typeof(DiscoverSkillPatch));
            InstallGroup("DiscoveryGem", typeof(DiscoverGemPatch));
            InstallGroup("DiscoveryArtifact", typeof(DiscoverArtifactPatch));
            InstallGroup("EscMenu", typeof(CommonMenuStartPatch));
            InstallGroup("TitleMenu", typeof(TitleMenuStartPatch));
            InstallGroup("ResultView", typeof(ResultViewOnShowPatch));
            InstallGroup("LobbyLoadout", typeof(LobbyConstellationLoadPatch));
            return _failedGroups.Count;
        }

        private void InstallGroup(string name, Type patchType)
        {
            try
            {
                _harmony.CreateClassProcessor(patchType).Patch();
            }
            catch (Exception ex)
            {
                _failedGroups.Add(name + ": " + ex.Message);
                Debug.LogWarning("[StarChart] Patch group '" + name + "' skipped: " + ex.Message);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try
            {
                _harmony.UnpatchAll(_harmony.Id);
            }
            catch
            {
            }
        }
    }

    [HarmonyPatch]
    internal static class ConsumeGameResultPatch
    {
        private static MethodBase TargetMethod()
        {
            MethodInfo[] methods = typeof(DewSave).GetMethods(BindingFlags.Public | BindingFlags.Static);
            for (int i = 0; i < methods.Length; i++)
            {
                if (string.Equals(methods[i].Name, "ConsumeGameResult", StringComparison.Ordinal))
                {
                    ParameterInfo[] p = methods[i].GetParameters();
                    if (p.Length >= 1 && p[0].ParameterType == typeof(DewGameResult))
                    {
                        return methods[i];
                    }
                }
            }
            return null;
        }

        private static void Postfix(DewGameResult result)
        {
            try
            {
                ShapeOfDreamsStarChart mod = ShapeOfDreamsStarChart.Instance;
                if (mod != null && mod.Archive != null)
                {
                    mod.Archive.ArchiveGameResult(result);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[StarChart] ArchiveGameResult error: " + ex.Message);
            }
        }
    }

    [HarmonyPatch(typeof(DewProfile), "DiscoverSkill", new[] { typeof(string) })]
    internal static class DiscoverSkillPatch
    {
        private static void Postfix(string s, bool __result)
        {
            if (!__result) return;
            try
            {
                ShapeOfDreamsStarChart mod = ShapeOfDreamsStarChart.Instance;
                if (mod != null && mod.Unlocks != null) mod.Unlocks.NotifyDiscovery("Skill", s);
            }
            catch
            {
            }
        }
    }

    [HarmonyPatch(typeof(DewProfile), "DiscoverGem", new[] { typeof(string) })]
    internal static class DiscoverGemPatch
    {
        private static void Postfix(string g, bool __result)
        {
            if (!__result) return;
            try
            {
                ShapeOfDreamsStarChart mod = ShapeOfDreamsStarChart.Instance;
                if (mod != null && mod.Unlocks != null) mod.Unlocks.NotifyDiscovery("Gem", g);
            }
            catch
            {
            }
        }
    }

    [HarmonyPatch(typeof(DewProfile), "DiscoverArtifact", new[] { typeof(string) })]
    internal static class DiscoverArtifactPatch
    {
        private static void Prefix(DewProfile __instance, string g, out bool __state)
        {
            __state = false;
            try
            {
                DewProfile.UnlockData u;
                if (__instance != null && __instance.artifacts != null && __instance.artifacts.TryGetValue(g, out u) && u != null)
                {
                    __state = u.status != UnlockStatus.Complete;
                }
            }
            catch
            {
            }
        }

        private static void Postfix(string g, bool __state)
        {
            if (!__state) return;
            try
            {
                ShapeOfDreamsStarChart mod = ShapeOfDreamsStarChart.Instance;
                if (mod != null && mod.Unlocks != null) mod.Unlocks.NotifyDiscovery("Artifact", g);
            }
            catch
            {
            }
        }
    }

    [HarmonyPatch(typeof(UI_Common_MenuView), "Start")]
    internal static class CommonMenuStartPatch
    {
        private static void Postfix(UI_Common_MenuView __instance)
        {
            try
            {
                ShapeOfDreamsStarChart mod = ShapeOfDreamsStarChart.Instance;
                if (mod != null && mod.Menus != null) mod.Menus.AttachEscMenu(__instance);
            }
            catch
            {
            }
        }
    }

    [HarmonyPatch(typeof(UI_Title_TitleView), "Start")]
    internal static class TitleMenuStartPatch
    {
        private static void Postfix(UI_Title_TitleView __instance)
        {
            try
            {
                ShapeOfDreamsStarChart mod = ShapeOfDreamsStarChart.Instance;
                if (mod != null && mod.Menus != null) mod.Menus.AttachTitleMenu(__instance);
            }
            catch
            {
            }
        }
    }

    [HarmonyPatch]
    internal static class ResultViewOnShowPatch
    {
        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(UI_InGame_ResultView), "OnShow");
        }

        private static void Postfix(UI_InGame_ResultView __instance)
        {
            try
            {
                ShapeOfDreamsStarChart mod = ShapeOfDreamsStarChart.Instance;
                if (mod != null && mod.Menus != null) mod.Menus.AttachResultCopyPill(__instance);
            }
            catch
            {
            }
        }
    }

    [HarmonyPatch]
    internal static class LobbyConstellationLoadPatch
    {
        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(UI_Lobby_Constellations), "LoadLoadout");
        }

        private static void Postfix(UI_Lobby_Constellations __instance)
        {
            try
            {
                ShapeOfDreamsStarChart mod = ShapeOfDreamsStarChart.Instance;
                if (mod != null) mod.NotifyLobbyLoadoutChanged(__instance != null ? __instance.selectedLoadoutIndex : -1);
            }
            catch
            {
            }
        }
    }
}
