using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Mirror;

namespace ShapeOfDreamsDreamPact.AntiCheat
{
    // === Group G1: AntiCheat.Observe (Always active, 100% read-only / causal scope tracking) ===

    [HarmonyPatch(typeof(GameManager), "OnStart")]
    internal static class AcRunStartedPatch
    {
        private static void Postfix()
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.AntiCheat != null) mod.AntiCheat.NotifyRunStarted();
        }
    }

    [HarmonyPatch(typeof(Hero), "OnLateStartServer")]
    internal static class AcHeroSpawnPatch
    {
        private static void Postfix(Hero __instance)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.AntiCheat != null) mod.AntiCheat.OnHeroSpawnedServer(__instance);
        }
    }

    [HarmonyPatch(typeof(DewPersistence), "ApplyGameData")]
    internal static class AcApplyGameDataScopePatch
    {
        private static void Prefix()
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.AntiCheat != null)
            {
                mod.AntiCheat.BeginCausalScope("ApplyGameData");
                mod.AntiCheat.SuppressCausalForSeconds(6.0);
            }
        }

        private static Exception Finalizer(Exception __exception)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.AntiCheat != null) mod.AntiCheat.EndCausalScope("ApplyGameData");
            return __exception;
        }
    }

    [HarmonyPatch]
    internal static class AcCausalServerScopePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            MethodInfo merge = AccessTools.Method(typeof(HeroSkill), "MergeGem");
            if (merge != null) yield return merge;

            MethodInfo earnGold = AccessTools.Method(typeof(DewPlayer), "EarnGold");
            if (earnGold != null) yield return earnGold;

            MethodInfo earnDust = AccessTools.Method(typeof(DewPlayer), "EarnDreamDust");
            if (earnDust != null) yield return earnDust;

            MethodInfo editSkill = AccessTools.Method(typeof(EditSkillShrine), "OnActivateEditSkill",
                new Type[] { typeof(DewPlayer), typeof(HeroSkillLocation), typeof(SkillTrigger) });
            if (editSkill != null) yield return editSkill;

            MethodInfo editGem = AccessTools.Method(typeof(EditSkillShrine), "OnActivateEditSkill",
                new Type[] { typeof(DewPlayer), typeof(GemLocation), typeof(Gem) });
            if (editGem != null) yield return editGem;
        }

        private static void Prefix()
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.AntiCheat != null) mod.AntiCheat.BeginCausalScope("ServerOp");
        }

        private static Exception Finalizer(Exception __exception)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.AntiCheat != null) mod.AntiCheat.EndCausalScope("ServerOp");
            return __exception;
        }
    }

    [HarmonyPatch]
    internal static class AcCorruptedChaosSlotPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(Se_Shrine_Chaos_StatBonus), "AddEssenceSlotBonus",
                new Type[] { typeof(HeroSkillLocation) });
        }

        private static void Postfix(Se_Shrine_Chaos_StatBonus __instance, HeroSkillLocation __0)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.AntiCheat == null || __instance == null) return;
            Hero hero = __instance.victim as Hero;
            if (hero != null) mod.AntiCheat.OnCorruptedChaosSlotGranted(hero, __0);
        }
    }

    [HarmonyPatch(typeof(Gem), "OnQualityChange")]
    internal static class AcGemQualityObservePatch
    {
        private static void Postfix(Gem __instance, int oldQuality, int newQuality)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.AntiCheat != null)
            {
                mod.AntiCheat.OnGemQualityChangedServer(__instance, oldQuality, newQuality);
            }
        }
    }

    [HarmonyPatch(typeof(SkillTrigger), "OnLevelChange")]
    internal static class AcSkillLevelObservePatch
    {
        private static void Postfix(SkillTrigger __instance, int oldLevel, int newLevel)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.AntiCheat != null)
            {
                mod.AntiCheat.OnSkillLevelChangedServer(__instance, oldLevel, newLevel);
            }
        }
    }

    // === Group G2: AntiCheat.HostRpc (Signature-resolved Mirror UserCode_* validation on Host) ===

    [HarmonyPatch]
    internal static class AcLoadoutRpcPatch
    {
        private static MethodBase TargetMethod()
        {
            return RpcResolver.Find(typeof(DewPlayer), "UserCode_CmdSetHeroLoadoutData", new Type[] { typeof(HeroLoadoutData) });
        }

        private static bool Prefix(DewPlayer __instance, HeroLoadoutData __0)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.AntiCheat == null) return true;
            return mod.AntiCheat.ValidateIncomingLoadoutRpc(__instance, __0);
        }
    }

    [HarmonyPatch]
    internal static class AcDejavuRpcPatch
    {
        private static MethodBase TargetMethod()
        {
            return RpcResolver.Find(typeof(DewPlayer), "UserCode_CmdSetDejavuItem", new Type[] { typeof(string) });
        }

        private static bool Prefix(DewPlayer __instance, ref string __0)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.AntiCheat == null) return true;
            return mod.AntiCheat.ValidateIncomingDejavuRpc(__instance, ref __0);
        }
    }

    [HarmonyPatch]
    internal static class AcGiveCurrencyRpcPatch
    {
        private static MethodBase TargetMethod()
        {
            return RpcResolver.Find(typeof(DewPlayer), "UserCode_CmdGiveCurrency",
                new Type[] { typeof(int), typeof(int), typeof(DewPlayer) });
        }

        private static bool Prefix(DewPlayer __instance, int __0, int __1, DewPlayer __2)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.AntiCheat == null) return true;
            return mod.AntiCheat.ValidateIncomingGiveCurrencyRpc(__instance, __0, __1, __2);
        }
    }

    [HarmonyPatch]
    internal static class AcEquipGemRpcPatch
    {
        private static MethodBase TargetMethod()
        {
            return RpcResolver.Find(typeof(HeroSkill), "UserCode_CmdEquipGem_Internal",
                new Type[] { typeof(GemLocation), typeof(Gem) });
        }

        private static bool Prefix(HeroSkill __instance, GemLocation __0, Gem __1)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.AntiCheat == null) return true;
            return mod.AntiCheat.ValidateIncomingEquipGemRpc(__instance, __0, __1);
        }
    }

    [HarmonyPatch]
    internal static class AcCastRpcPatch
    {
        private static MethodBase TargetMethod()
        {
            return RpcResolver.Find(typeof(EntityControl), "UserCode_CmdCast",
                new Type[] { typeof(AbilityTrigger), typeof(int), typeof(CastInfo), typeof(bool), typeof(bool) });
        }

        private static bool Prefix(EntityControl __instance, AbilityTrigger __0, int __1, bool __4)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.AntiCheat == null) return true;
            return mod.AntiCheat.ValidateIncomingCastRpc(__instance, __0, __1, __4);
        }
    }

    [HarmonyPatch]
    internal static class AcConsoleServerRpcPatch
    {
        private static MethodBase TargetMethod()
        {
            return RpcResolver.Find(typeof(ConsoleManager), "UserCode_ExecuteServerCommand",
                new Type[] { typeof(char[]), typeof(Entity), typeof(UnityEngine.Vector3), typeof(NetworkConnectionToClient) });
        }

        private static bool Prefix(NetworkConnectionToClient __3)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.AntiCheat == null) return true;
            return mod.AntiCheat.ValidateIncomingServerConsoleRpc(__3);
        }
    }

    internal static class RpcResolver
    {
        public static MethodInfo Find(Type declaringType, string namePrefix, Type[] expectedParams)
        {
            if (declaringType == null || string.IsNullOrEmpty(namePrefix)) return null;
            MethodInfo[] methods = declaringType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo m = methods[i];
                if (!m.Name.StartsWith(namePrefix, StringComparison.Ordinal)) continue;
                ParameterInfo[] ps = m.GetParameters();
                if (expectedParams != null)
                {
                    if (ps.Length != expectedParams.Length) continue;
                    bool match = true;
                    for (int j = 0; j < ps.Length; j++)
                    {
                        if (ps[j].ParameterType != expectedParams[j])
                        {
                            match = false;
                            break;
                        }
                    }
                    if (!match) continue;
                }
                return m;
            }
            return null;
        }

        public static DewPlayer ResolvePlayer(NetworkConnectionToClient conn)
        {
            if (conn == null) return null;
            List<DewPlayer> list = DewPlayer.allHumanPlayers;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    DewPlayer p = list[i];
                    if (p != null && ReferenceEquals(p.connectionToClient, conn)) return p;
                }
            }
            list = DewPlayer.gamePlayers;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    DewPlayer p = list[i];
                    if (p != null && ReferenceEquals(p.connectionToClient, conn)) return p;
                }
            }
            return null;
        }
    }
}
