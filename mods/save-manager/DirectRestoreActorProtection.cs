using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace ShapeOfDreamsSaveManager
{
    // ApplyGameData creates saved actors before LoadNode cleans the previous room.
    // Change only that cleanup loop, never Actor.Destroy or normal room travel.
    [HarmonyPatch]
    internal static class DirectRestoreActorProtection
    {
        internal static bool Available;

        private static MethodBase FindRoutine(Type type)
        {
            foreach (Type nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (nested.Name.StartsWith("<<LoadNode>g__Routine|", StringComparison.Ordinal))
                    return AccessTools.Method(nested, "MoveNext");
                MethodBase found = FindRoutine(nested);
                if (found != null) return found;
            }
            return null;
        }

        private static bool Prepare() { return FindRoutine(typeof(ZoneManager)) != null; }
        private static MethodBase TargetMethod() { return FindRoutine(typeof(ZoneManager)); }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> result = new List<CodeInstruction>(instructions);
            MethodInfo getter = AccessTools.PropertyGetter(typeof(Actor), "isDestroyedOnRoomChange");
            List<CodeInstruction> matches = result.FindAll(delegate(CodeInstruction instruction) { return instruction.Calls(getter); });
            Available = matches.Count == 1;
            if (Available)
            {
                // Mutate the existing instruction to retain labels and exception blocks.
                matches[0].opcode = OpCodes.Call;
                matches[0].operand = AccessTools.Method(typeof(DirectRestoreActorProtection), "ShouldRemoveOnRoomChange");
            }
            else Debug.LogWarning("[ShapeOfDreamsSaveManager] Direct restore disabled: room cleanup pattern differs from the supported version.");
            return result;
        }

        private static bool ShouldRemoveOnRoomChange(Actor actor)
        {
            ShapeOfDreamsSaveManager manager = ShapeOfDreamsSaveManager.Instance;
            if (manager != null && manager.IsProtectedDirectRestoreActor(actor)) return false;
            return actor.isDestroyedOnRoomChange;
        }
    }

    [HarmonyPatch(typeof(ZoneManager), "LoadNode")]
    internal static class DirectRestoreCaptureActorsPatch
    {
        private static void Prefix(LoadNodeSettings __0)
        {
            if (ShapeOfDreamsSaveManager.Instance != null)
                ShapeOfDreamsSaveManager.Instance.CaptureDirectRestoreActors(__0);
        }
    }
}
