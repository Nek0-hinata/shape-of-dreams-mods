using System;
using System.Reflection;
using HarmonyLib;
using Mirror;
using UnityEngine;
using UnityEngine.EventSystems;
using ShapeOfDreamsDreamPact.AntiCheat;
using ShapeOfDreamsDreamPact.Core;

namespace ShapeOfDreamsDreamPact.Protection
{
    // === Group G3: Protection.HostAntiYoink ===

    [HarmonyPatch(typeof(HeroSkill), "UnequipSkill")]
    internal static class YoinkUnequipSkillPatch
    {
        private static void Postfix(HeroSkill __instance, SkillTrigger __result)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.AntiYoink == null || __instance == null || __result == null) return;
            Hero hero = __instance.entity as Hero;
            if (hero != null) mod.AntiYoink.OnItemDroppedOrPurchased(__result, hero.owner);
        }
    }

    [HarmonyPatch(typeof(HeroSkill), "UnequipGem")]
    internal static class YoinkUnequipGemPatch
    {
        private static void Postfix(HeroSkill __instance, Gem __result)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.AntiYoink == null || __instance == null || __result == null) return;
            Hero hero = __instance.entity as Hero;
            if (hero != null) mod.AntiYoink.OnItemDroppedOrPurchased(__result, hero.owner);
        }
    }

    [HarmonyPatch(typeof(HeroSkill), "StopHoldInHand")]
    internal static class YoinkStopHoldPatch
    {
        private static void Prefix(HeroSkill __instance, out IItem __state)
        {
            __state = __instance != null ? __instance.holdingObject : null;
        }

        private static void Postfix(HeroSkill __instance, IItem __state)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.AntiYoink == null || __instance == null || __state == null) return;
            Hero hero = __instance.entity as Hero;
            if (hero != null) mod.AntiYoink.OnItemDroppedOrPurchased(__state, hero.owner);
        }
    }

    [HarmonyPatch]
    internal static class YoinkPingSharePatch
    {
        private static MethodBase TargetMethod()
        {
            return RpcResolver.Find(typeof(PingManager), "UserCode_CmdSendPing",
                new Type[] { typeof(PingManager.Ping), typeof(NetworkConnectionToClient) });
        }

        private static void Postfix(PingManager.Ping __0, NetworkConnectionToClient __1)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.AntiYoink == null || __1 == null) return;
            mod.AntiYoink.OnOwnerPingItem(__0, RpcResolver.ResolvePlayer(__1));
        }
    }

    [HarmonyPatch]
    internal static class YoinkGroundDismantleGracePatch
    {
        private static MethodBase TargetMethod()
        {
            return RpcResolver.Find(typeof(EntityControl), "UserCode_CmdInteract",
                new Type[] { typeof(IInteractable), typeof(bool), typeof(bool) });
        }

        private static bool Prefix(EntityControl __instance, IInteractable __0, bool __1)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.AntiYoink == null || __instance == null) return true;
            Hero hero = __instance.entity as Hero;
            DewPlayer p = hero != null ? hero.owner : null;
            if (p != null && mod.AntiYoink.ShouldBlockGroundDismantle(__0, p, __1))
            {
                return false;
            }
            return true;
        }
    }

    // === Group G4: Protection.ClientGear (100% Pure Client Safe!) ===

    [HarmonyPatch(typeof(ControlManager), "FrameUpdate")]
    internal static class ClientLockConstraintPatch
    {
        private static void Postfix(ControlManager __instance)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.EquipmentLock != null)
            {
                mod.EquipmentLock.SyncControlConstraints(__instance);
            }
        }
    }

    [HarmonyPatch(typeof(EditSkillManager), "DoClickOnSkillButton")]
    internal static class ClientLockReplaceSkillPatch
    {
        private static bool Prefix(EditSkillManager __instance, HeroSkillLocation skillType)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.EquipmentLock == null || __instance == null) return true;
            if (__instance.mode == EditSkillManager.ModeType.EquipSkill)
            {
                if (mod.EquipmentLock.ShouldBlockActionOnSkill(skillType, PactLockAction.Replace))
                {
                    return false;
                }
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(HeroSkill), "CmdUnequipSkill")]
    internal static class ClientLockUnequipSkillPatch
    {
        private static bool Prefix(HeroSkill __instance, HeroSkillLocation type)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.EquipmentLock == null || __instance == null) return true;
            if (DewPlayer.local != null && ReferenceEquals(__instance.entity, DewPlayer.local.hero))
            {
                if (mod.EquipmentLock.ShouldBlockActionOnSkill(type, PactLockAction.Drop)) return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(HeroSkill), "CmdUnequipGem")]
    internal static class ClientLockUnequipGemPatch
    {
        private static bool Prefix(HeroSkill __instance, GemLocation loc)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.EquipmentLock == null || __instance == null) return true;
            if (DewPlayer.local != null && ReferenceEquals(__instance.entity, DewPlayer.local.hero))
            {
                if (mod.EquipmentLock.ShouldBlockActionOnGem(loc, PactLockAction.Drop)) return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(PropEnt_Merchant_Base), "CmdSell")]
    internal static class ClientLockMerchantSellPatch
    {
        private static bool Prefix(NetworkBehaviour target)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.EquipmentLock == null) return true;
            return !mod.EquipmentLock.ShouldBlockSell(target);
        }
    }

    [HarmonyPatch(typeof(EditSkillShrine), "CmdActivateEditSkillAction")]
    internal static class ClientLockDestructiveShrinePatch
    {
        private static bool Prefix(EditSkillShrine __instance, HeroSkillLocation? skillLoc, GemLocation? gemLoc)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.EquipmentLock == null) return true;
            if (!EquipmentLockService.IsDestructiveEditShrine(__instance)) return true;

            if (skillLoc.HasValue && mod.EquipmentLock.ShouldBlockActionOnSkill(skillLoc.Value, PactLockAction.DestructiveShrine))
            {
                return false;
            }
            if (gemLoc.HasValue && mod.EquipmentLock.ShouldBlockActionOnGem(gemLoc.Value, PactLockAction.DestructiveShrine))
            {
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(HeroSkill), "CmdSwapSlotSkill")]
    internal static class ClientShiftSwapSkillPatch
    {
        private static bool Prefix(HeroSkill __instance, HeroSkillLocation a, HeroSkillLocation b)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.SlotSwap == null || __instance == null) return true;
            if (mod.SlotSwap.IsSwapping) return true;
            if (DewPlayer.local == null || !ReferenceEquals(__instance.entity, DewPlayer.local.hero)) return true;

            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (!shiftHeld) return true;

            // Intercept vanilla single-skill swap and run serialized Memory + Attached Essences swap
            if (mod.SlotSwap.TryStartShiftSwap(a, b))
            {
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch]
    internal static class ClientSkillSlotPointerPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(UI_InGame_SkillButton_EditSkill), "OnPointerClick");
        }

        private static bool Prefix(UI_InGame_SkillButton_EditSkill __instance, PointerEventData __0)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.EquipmentLock == null || mod.Config == null || __instance == null || __0 == null) return true;
            if (!mod.Config.Data.EquipmentLockEnabled) return true;
            if (__0.button != PointerEventData.InputButton.Right) return true;

            bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            if (mod.Config.Data.LockUsesAltRightClick && !altHeld) return true;

            mod.EquipmentLock.ToggleSkillLock(__instance.skillType);
            return false;
        }
    }

    [HarmonyPatch]
    internal static class ClientGemSlotPointerPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(UI_InGame_GemSlot_EditSkill), "OnPointerClick");
        }

        private static bool Prefix(UI_InGame_GemSlot_EditSkill __instance, PointerEventData __0)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod == null || mod.EquipmentLock == null || mod.Config == null || __instance == null || __0 == null) return true;
            if (!mod.Config.Data.EquipmentLockEnabled) return true;
            if (__0.button != PointerEventData.InputButton.Right) return true;

            bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            if (mod.Config.Data.LockUsesAltRightClick && !altHeld) return true;

            mod.EquipmentLock.ToggleGemLock(__instance.location);
            return false;
        }
    }

    [HarmonyPatch]
    internal static class ClientSkillHoverPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(UI_InGame_SkillButton_EditSkill), "OnPointerEnter");
        }

        private static void Postfix(UI_InGame_SkillButton_EditSkill __instance)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.QuickDismantle != null && __instance != null)
            {
                mod.QuickDismantle.SetHoverSkill(__instance.skillType);
            }
        }
    }

    [HarmonyPatch]
    internal static class ClientSkillExitPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(UI_InGame_SkillButton_EditSkill), "OnPointerExit");
        }

        private static void Postfix()
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.QuickDismantle != null) mod.QuickDismantle.ClearHover();
        }
    }

    [HarmonyPatch]
    internal static class ClientGemHoverPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(UI_InGame_GemSlot), "OnPointerEnter");
        }

        private static void Postfix(UI_InGame_GemSlot __instance)
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.QuickDismantle != null && __instance != null)
            {
                mod.QuickDismantle.SetHoverGem(__instance.thisSlotLocation);
            }
        }
    }

    [HarmonyPatch]
    internal static class ClientGemExitPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(UI_InGame_GemSlot), "OnPointerExit");
        }

        private static void Postfix()
        {
            ShapeOfDreamsDreamPact mod = ShapeOfDreamsDreamPact.Instance;
            if (mod != null && mod.QuickDismantle != null) mod.QuickDismantle.ClearHover();
        }
    }
}
