using System;
using HarmonyLib;

namespace ShapeOfDreamsSkillControl
{
    [HarmonyPatch(typeof(Se_Star_Bismuth_D_SkillHasteAndAutoCast), "ActiveLogicUpdate")]
    internal static class BismuthAutoCastPatch
    {
        private static void Prefix(Se_Star_Bismuth_D_SkillHasteAndAutoCast __instance, out bool __state)
        {
            __state = false;
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (mod == null)
            {
                return;
            }
            Entity owner = null;
            try
            {
                owner = __instance.hero;
            }
            catch
            {
            }
            __state = mod.AutoCast.EnterScope("Bismuth", owner);
        }

        private static Exception Finalizer(Exception __exception, bool __state)
        {
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (__state && mod != null)
            {
                mod.AutoCast.ExitScope();
            }
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Gem_L_Paranoia), "ActiveLogicUpdate")]
    internal static class ParanoiaAutoCastPatch
    {
        private static void Prefix(Gem_L_Paranoia __instance, out bool __state)
        {
            __state = false;
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (mod == null)
            {
                return;
            }
            Entity owner = null;
            try
            {
                owner = __instance.owner;
            }
            catch
            {
            }
            __state = mod.AutoCast.EnterScope("Paranoia", owner);
        }

        private static Exception Finalizer(Exception __exception, bool __state)
        {
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (__state && mod != null)
            {
                mod.AutoCast.ExitScope();
            }
            return __exception;
        }
    }

    [HarmonyPatch(typeof(EntityControl), "Cast", new[]
    {
        typeof(AbilityTrigger),
        typeof(int),
        typeof(CastInfo),
        typeof(bool),
        typeof(bool),
        typeof(bool),
    })]
    internal static class AutoCastQueuePatch
    {
        private static void Prefix(AbilityTrigger trigger, int configIndex, ref CastInfo info)
        {
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (mod != null)
            {
                mod.AutoCast.RewriteQueuedCast(trigger, configIndex, ref info);
            }
        }
    }

    [HarmonyPatch(typeof(Ai_E_MassCleanse), "OnCreate")]
    internal static class MassCleanseInstancePatch
    {
        private static void Prefix(Ai_E_MassCleanse __instance)
        {
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (mod != null)
            {
                mod.AutoCast.ApplyPendingInstanceTarget(__instance);
            }
        }
    }
}
