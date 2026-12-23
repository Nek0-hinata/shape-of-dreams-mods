using System;
using HarmonyLib;

namespace ShapeOfDreamsSaveManager.Capture
{
    [HarmonyPatch(typeof(GameManager), "SaveContinueData", new Type[] { typeof(LoadNodeSettings) })]
    internal static class StageEntryCheckpointPatch
    {
        private static void Postfix(GameManager __instance, LoadNodeSettings __0)
        {
            ShapeOfDreamsSaveManager mod = ShapeOfDreamsSaveManager.Instance;
            if (mod != null && mod.Capture != null)
            {
                mod.Capture.OnNativeSaveContinuePostfix(__instance, __0);
            }
        }
    }

    [HarmonyPatch(typeof(ZoneManager), "InvokeOnRoomLoaded")]
    internal static class RoomLoadedCapturePatch
    {
        private static void Postfix()
        {
            ShapeOfDreamsSaveManager mod = ShapeOfDreamsSaveManager.Instance;
            if (mod != null && mod.Capture != null)
            {
                mod.Capture.OnRoomLoaded();
            }
        }
    }

    [HarmonyPatch(typeof(GameManager), "OnStart")]
    internal static class RunStartedCapturePatch
    {
        private static void Postfix()
        {
            ShapeOfDreamsSaveManager mod = ShapeOfDreamsSaveManager.Instance;
            if (mod != null && mod.Capture != null)
            {
                mod.Capture.OnRunStarted();
            }
        }
    }
}
