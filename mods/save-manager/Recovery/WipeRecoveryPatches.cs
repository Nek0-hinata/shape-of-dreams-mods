using HarmonyLib;

namespace ShapeOfDreamsSaveManager.Recovery
{
    [HarmonyPatch(typeof(GameManager), "CheckGameOver")]
    internal static class WipeGameOverGuardPatch
    {
        private static bool Prefix(GameManager __instance)
        {
            WipeRecoveryService service = WipeRecoveryService.ActiveInstance;
            if (service != null)
            {
                return service.OnCheckGameOverPrefix(__instance);
            }
            return true;
        }
    }
}
