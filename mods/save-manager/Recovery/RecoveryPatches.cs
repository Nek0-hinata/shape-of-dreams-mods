using System;
using HarmonyLib;

namespace ShapeOfDreamsSaveManager.Recovery
{
    [HarmonyPatch(typeof(DewNetworkManager), "Start")]
    internal static class DewNetworkManagerStartPatch
    {
        private static void Prefix(DewNetworkManager __instance)
        {
            ShapeOfDreamsSaveManager mod = ShapeOfDreamsSaveManager.Instance;
            if (mod != null && mod.Recovery != null)
            {
                mod.Recovery.OnDewNetworkManagerStartPrefix(__instance);
            }
        }
    }

    [HarmonyPatch(typeof(DewPersistence), "ApplyGameData")]
    internal static class RecoveryApplyCompletionPatch
    {
        private static void Prefix(DewPersistence.GameData __0, ref Action __1)
        {
            ShapeOfDreamsSaveManager mod = ShapeOfDreamsSaveManager.Instance;
            if (mod != null && mod.Recovery != null)
            {
                mod.Recovery.OnApplyGameDataPrefix(__0, ref __1);
            }
        }
    }

    [HarmonyPatch(typeof(GameManager), "SaveContinueData")]
    internal static class RecoveryOfficialSaveGuard
    {
        private static bool Prefix()
        {
            ShapeOfDreamsSaveManager mod = ShapeOfDreamsSaveManager.Instance;
            return mod == null || mod.Recovery == null || !mod.Recovery.WritesPaused;
        }
    }

    [HarmonyPatch(typeof(GameManager), "SaveContinueDataMidRun")]
    internal static class RecoveryOfficialMidRunGuard
    {
        private static bool Prefix()
        {
            ShapeOfDreamsSaveManager mod = ShapeOfDreamsSaveManager.Instance;
            return mod == null || mod.Recovery == null || !mod.Recovery.WritesPaused;
        }
    }
}
