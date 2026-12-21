using HarmonyLib;

namespace ShapeOfDreamsSaveManager.Capture
{
    [HarmonyPatch(typeof(GameManager), "SaveContinueData")]
    internal static class StageEntryCheckpointPatch
    {
        private static void Prefix(out string __state)
        {
            __state = DewSave.profileContinue == null ? null : DewSave.profileContinue.continueData;
        }

        private static void Postfix(GameManager __instance, LoadNodeSettings __0, string __state)
        {
            ShapeOfDreamsSaveManager mod = ShapeOfDreamsSaveManager.Instance;
            if (mod != null && mod.Capture != null)
            {
                mod.Capture.OnNativeSaveContinuePostfix(__instance, __0, __state);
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
