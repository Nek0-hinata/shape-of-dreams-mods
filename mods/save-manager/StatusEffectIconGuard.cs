using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ShapeOfDreamsSaveManager
{
    /// <summary>
    /// ApplyGameData can replay effect events while old UI items remain. Icons in
    /// current game builds belong to a pool: stale items must be released through
    /// that pool so its active lists and logic-update registrations stay valid.
    /// </summary>
    [HarmonyPatch]
    internal static class StatusEffectIconGuard
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(
                typeof(UI_InGame_StatusEffectIcons),
                "ShowStatusEffectIcon",
                new Type[] { typeof(StatusEffect) });
        }

        private static void Prefix(UI_InGame_StatusEffectIcons __instance, out int[] __state)
        {
            __state = new int[0];
            if (__instance == null || __instance.itemParent == null)
            {
                return;
            }

            try
            {
                UI_InGame_StatusEffectIcons_Item[] items =
                    __instance.itemParent.GetComponentsInChildren<UI_InGame_StatusEffectIcons_Item>(true);
                __state = new int[items.Length];
                for (int i = 0; i < items.Length; i++)
                {
                    __state[i] = items[i] == null ? 0 : items[i].GetInstanceID();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSaveManager] Could not snapshot the status-effect HUD before refresh: " + ex.Message);
            }
        }

        private static void Postfix(UI_InGame_StatusEffectIcons __instance, StatusEffect __0, int[] __state)
        {
            if (__instance == null || __0 == null || __instance.itemParent == null)
            {
                return;
            }

            try
            {
                UI_InGame_StatusEffectIcons_Item[] items =
                    __instance.itemParent.GetComponentsInChildren<UI_InGame_StatusEffectIcons_Item>(true);
                UI_InGame_StatusEffectIcons_Item created = null;

                for (int i = 0; i < items.Length; i++)
                {
                    UI_InGame_StatusEffectIcons_Item item = items[i];
                    if (item == null || ReferenceEquals(item, __instance.itemPrefab) ||
                        !ReferenceEquals(item.target, __0) || ContainsId(__state, item.GetInstanceID()))
                    {
                        continue;
                    }

                    created = item;
                }

                if (created == null)
                {
                    return;
                }

                // Keep the current binding and let the native owner release older
                // entries. Never destroy items still owned by the game's pool.
                for (int i = 0; i < items.Length; i++)
                {
                    UI_InGame_StatusEffectIcons_Item item = items[i];
                    if (item == null || ReferenceEquals(item, __instance.itemPrefab) ||
                        ReferenceEquals(item, created) || !ReferenceEquals(item.target, __0))
                    {
                        continue;
                    }

                    item.ReleaseToPool();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSaveManager] Status-effect icon de-duplication failed: " + ex.Message);
            }
        }

        internal static int RepairAll()
        {
            int removed = 0;
            UI_InGame_StatusEffectIcons[] containers =
                Resources.FindObjectsOfTypeAll<UI_InGame_StatusEffectIcons>();

            for (int i = 0; i < containers.Length; i++)
            {
                UI_InGame_StatusEffectIcons container = containers[i];
                if (container == null || container.gameObject == null ||
                    !container.gameObject.scene.IsValid() || !container.gameObject.scene.isLoaded)
                {
                    continue;
                }

                try
                {
                    removed += RepairContainer(container);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ShapeOfDreamsSaveManager] Status-effect HUD repair skipped one container: " + ex.Message);
                }
            }

            return removed;
        }

        private static int RepairContainer(UI_InGame_StatusEffectIcons container)
        {
            if (container.itemParent == null)
            {
                return 0;
            }

            UI_EntityProvider provider = container.GetComponentInParent<UI_EntityProvider>();
            Entity entity = provider == null ? null : provider.target;
            if (entity == null || entity.Status == null || entity.Status.statusEffects == null)
            {
                // During room replacement the provider is briefly empty. Waiting for
                // the next repair pass avoids deleting icons from a UI that is still
                // being rebound to its new entity.
                return 0;
            }

            IList<StatusEffect> currentEffects = entity.Status.statusEffects;
            List<StatusEffect> represented = new List<StatusEffect>();
            UI_InGame_StatusEffectIcons_Item[] items =
                container.itemParent.GetComponentsInChildren<UI_InGame_StatusEffectIcons_Item>(true);
            int removed = 0;

            for (int i = 0; i < items.Length; i++)
            {
                UI_InGame_StatusEffectIcons_Item item = items[i];
                if (item == null || ReferenceEquals(item, container.itemPrefab))
                {
                    continue;
                }

                StatusEffect effect = item.target;
                bool isCurrent = effect != null &&
                    effect.victim == entity &&
                    effect.showIcon &&
                    ContainsReference(currentEffects, effect);
                bool isDuplicate = isCurrent && ContainsReference(represented, effect);

                if (!isCurrent || isDuplicate)
                {
                    item.ReleaseToPool();
                    removed++;
                    continue;
                }

                represented.Add(effect);
            }

            return removed;
        }

        private static bool ContainsReference(IList<StatusEffect> list, StatusEffect target)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], target))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool ContainsId(int[] ids, int target)
        {
            if (ids == null)
            {
                return false;
            }

            for (int i = 0; i < ids.Length; i++)
            {
                if (ids[i] == target)
                {
                    return true;
                }
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(UI_InGame_StatusEffectIcons_Item), "LogicUpdate")]
    internal static class DestroyedStatusIconUpdateGuard
    {
        private static bool Prefix(UI_InGame_StatusEffectIcons_Item __instance)
        {
            if (__instance != null) return true;
            // Unity's destroyed-object null differs from CLR null. Older restores
            // may leave that managed reference registered for logic updates.
            if (!ReferenceEquals(__instance, null) && LogicUpdateManager.softInstance != null)
                LogicUpdateManager.Unregister(__instance);
            return false;
        }
    }
}
