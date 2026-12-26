using System;
using System.Reflection;
using HarmonyLib;
using Mirror;
using ShapeOfDreamsDreamPact.AntiCheat;

namespace ShapeOfDreamsDreamPact.Escort
{
    // === Group G5: Escort.HostTactical ===

    [HarmonyPatch(typeof(Actor), "DealDamage", new Type[] { typeof(DamageData), typeof(Entity), typeof(ReactionChain) })]
    internal static class EscortJonasGuardDamagePatch
    {
        private static bool Prefix(Actor __instance, Entity __1)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.JonasGuard == null) return true;
            return mod.JonasGuard.OnBeforeDealDamage(__instance, __1);
        }
    }

    [HarmonyPatch(typeof(PropEnt_Merchant_Base), "OnInteract")]
    internal static class EscortMerchantInteractTrackPatch
    {
        private static void Postfix(PropEnt_Merchant_Base __instance, Entity entity)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.RiftReadiness == null || entity == null) return;
            mod.RiftReadiness.RecordMerchantActivity(__instance, entity.owner);
        }
    }

    [HarmonyPatch]
    internal static class EscortMerchantPurchaseTrackPatch
    {
        private static MethodBase TargetMethod()
        {
            return RpcResolver.Find(typeof(PropEnt_Merchant_Base), "UserCode_CmdPurchase",
                new Type[] { typeof(int), typeof(NetworkConnectionToClient) });
        }

        private static void Postfix(PropEnt_Merchant_Base __instance, NetworkConnectionToClient __1)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.RiftReadiness == null || __1 == null) return;
            mod.RiftReadiness.RecordMerchantActivity(__instance, RpcResolver.ResolvePlayer(__1));
        }
    }

    [HarmonyPatch]
    internal static class EscortMerchantRefreshTrackPatch
    {
        private static MethodBase TargetMethod()
        {
            return RpcResolver.Find(typeof(PropEnt_Merchant_Base), "UserCode_CmdRefresh",
                new Type[] { typeof(NetworkConnectionToClient) });
        }

        private static void Postfix(PropEnt_Merchant_Base __instance, NetworkConnectionToClient __0)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.RiftReadiness == null || __0 == null) return;
            mod.RiftReadiness.RecordMerchantActivity(__instance, RpcResolver.ResolvePlayer(__0));
        }
    }

    // === Group G6: UI.OverlaysAndLobby ===

    [HarmonyPatch(typeof(DewNetworkStartSettings), MethodType.Constructor)]
    internal static class LobbyStartSettingsCtorPatch
    {
        private static void Postfix(DewNetworkStartSettings __instance)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.LobbyQol != null) mod.LobbyQol.ApplyToStartSettings(__instance);
        }
    }

    [HarmonyPatch]
    internal static class LobbyEosMaxPlayersPatch
    {
        private static MethodBase TargetMethod()
        {
            Type eosType = AccessTools.TypeByName("LobbyServiceEOS");
            return eosType != null ? AccessTools.Method(eosType, "GetInitialAttr_maxPlayers") : null;
        }

        private static void Postfix(ref int __result)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.LobbyQol == null || mod.Config == null || mod.Config.Data.PureClientCrossPlayMode) return;
            __result = mod.LobbyQol.GetConfiguredMaxPlayers();
        }
    }

    [HarmonyPatch]
    internal static class LobbyCreateViewAwakePatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(UI_Title_CreateLobbyView), "Awake");
        }

        private static void Postfix(UI_Title_CreateLobbyView __instance)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.LobbyQol != null) mod.LobbyQol.AttachCreateLobbyUi(__instance);
        }
    }

    [HarmonyPatch]
    internal static class LobbyCreateViewShowPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(UI_Title_CreateLobbyView), "OnShow");
        }

        private static void Postfix(UI_Title_CreateLobbyView __instance)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.LobbyQol != null) mod.LobbyQol.OnCreateLobbyShown(__instance);
        }
    }

    [HarmonyPatch(typeof(GameSettingsManager), "Lobby_UpdateGameStartTimestamp")]
    internal static class LobbyTimestampHostFixPatch
    {
        private static void Postfix(GameSettingsManager __instance)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.LobbyQol != null) mod.LobbyQol.FixHostStartTimestamp(__instance);
        }
    }

    [HarmonyPatch]
    internal static class LobbyFindItemSetupPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(UI_Title_FindLobby_LobbyItem), "Setup");
        }

        private static void Postfix(UI_Title_FindLobby_LobbyItem __instance)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.LobbyQol != null) mod.LobbyQol.PolishFindLobbyItem(__instance);
        }
    }

    [HarmonyPatch]
    internal static class MenuEscStartPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(UI_Common_MenuView), "Start");
        }

        private static void Postfix(UI_Common_MenuView __instance)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.MenuIntegration != null) mod.MenuIntegration.AttachEscMenu(__instance);
        }
    }

    [HarmonyPatch]
    internal static class MenuTitleStartPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(UI_Title_TitleView), "Start");
        }

        private static void Postfix(UI_Title_TitleView __instance)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.MenuIntegration != null) mod.MenuIntegration.AttachTitleMenu(__instance);
        }
    }

    [HarmonyPatch]
    internal static class LockOverlayGemGroupPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(UI_InGame_SkillButton_GemGroup), "LogicUpdate");
        }

        private static void Postfix(UI_InGame_SkillButton_GemGroup __instance)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.LockOverlay != null) mod.LockOverlay.SyncGemGroup(__instance);
        }
    }
}
