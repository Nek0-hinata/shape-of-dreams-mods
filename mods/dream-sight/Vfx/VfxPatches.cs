using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Mirror;
using UnityEngine;
using ShapeOfDreamsDreamSight.Core;

namespace ShapeOfDreamsDreamSight.Vfx
{
    internal static class VfxContextHelper
    {
        public static DewPlayer ResolveViewer()
        {
            CameraManager cam = ManagerBase<CameraManager>.softInstance;
            if (cam != null)
            {
                Entity focused = cam.focusedEntity;
                if (focused != null && focused.owner != null && focused.owner.isHumanPlayer)
                {
                    return focused.owner;
                }
            }
            return DewPlayer.local;
        }

        public static Entity ResolveViewerEntity()
        {
            CameraManager cam = ManagerBase<CameraManager>.softInstance;
            if (cam != null && cam.focusedEntity != null)
            {
                return cam.focusedEntity;
            }
            DewPlayer local = DewPlayer.local;
            return local != null ? local.hero : null;
        }

        public static bool HasDarkUrgeCurse(Entity entity)
        {
            if (entity == null || entity.Status == null || entity.Status.statusEffects == null) return false;
            for (int i = 0; i < entity.Status.statusEffects.Count; i++)
            {
                StatusEffect se = entity.Status.statusEffects[i];
                if (se != null && string.Equals(se.GetType().Name, "Se_Curse_DarkUrge", StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        public static int CountFilledSlots(VariantDef def)
        {
            int count = 0;
            if (def.id0 != 0) count++;
            if (def.id1 != 0) count++;
            if (def.id2 != 0) count++;
            if (def.id3 != 0) count++;
            return count;
        }

        public static VariantDef RemoveVariantId(VariantDef def, int idToRemove)
        {
            if (idToRemove == 0 || !def.Contains(idToRemove)) return def;
            VariantDef rebuilt = default(VariantDef);
            if (def.id0 != 0 && def.id0 != idToRemove) rebuilt = rebuilt.Add(def.id0);
            if (def.id1 != 0 && def.id1 != idToRemove) rebuilt = rebuilt.Add(def.id1);
            if (def.id2 != 0 && def.id2 != idToRemove) rebuilt = rebuilt.Add(def.id2);
            if (def.id3 != 0 && def.id3 != idToRemove) rebuilt = rebuilt.Add(def.id3);
            if (def.id4 != 0 && def.id4 != idToRemove) rebuilt = rebuilt.Add(def.id4);
            if (def.id5 != 0 && def.id5 != idToRemove) rebuilt = rebuilt.Add(def.id5);
            return rebuilt;
        }
    }

    /// <summary>
    /// Isolated Harmony Group 1a: Routes spawned AbilityInstance and Pickup_BaseExpOrb prefabs
    /// into DreamSight's 5-channel variant pipeline, honoring 4-slot limits and superseding vanilla's
    /// vOtherPlayersTonedDown when configured.
    /// </summary>
    [HarmonyPatch(typeof(DewResources), "GetSuggestedVarDef")]
    internal static class SuggestedVarDefPatch
    {
        private static void Postfix(Actor parentActor, Type childType, ref VariantDef __result)
        {
            ShapeOfDreamsDreamSight mod = ShapeOfDreamsDreamSight.Instance;
            if (mod == null || mod.Config == null || mod.VfxVariants == null) return;
            DreamSightConfig cfg = mod.Config;
            VfxVariantManager mgr = mod.VfxVariants;
            if (!cfg.EnableVfxClarity || cfg.CompatCrisisPerfOnly || !mgr.IsReady) return;
            if (childType == null) return;

            bool isExpOrb = typeof(Pickup_BaseExpOrb).IsAssignableFrom(childType);
            bool isAbility = typeof(AbilityInstance).IsAssignableFrom(childType);
            if (!isExpOrb && !isAbility) return;

            VfxClassificationInput input = new VfxClassificationInput();
            input.IsAbilityInstance = isAbility;
            input.IsExpOrbPickup = isExpOrb;
            input.ImplementsTonedDownDisable = typeof(IOtherPlayersTonedDownDisable).IsAssignableFrom(childType);

            if (isAbility && parentActor != null)
            {
                Entity source = parentActor.firstEntity;
                if (source != null)
                {
                    DewPlayer owner = source.owner;
                    DewPlayer viewer = VfxContextHelper.ResolveViewer();
                    input.HasHumanOwner = (owner != null && owner.isHumanPlayer);
                    input.OwnerIsViewer = input.HasHumanOwner && viewer != null && owner == viewer;
                    if (input.HasHumanOwner && !input.OwnerIsViewer)
                    {
                        input.ViewerHasDarkUrgeFriendlyFire = VfxContextHelper.HasDarkUrgeCurse(VfxContextHelper.ResolveViewerEntity());
                        input.OwnerHasDarkUrgeFriendlyFire = VfxContextHelper.HasDarkUrgeCurse(source);
                    }
                }
            }

            int filled = VfxContextHelper.CountFilledSlots(__result);
            bool hasVanillaAlly = DewResources.vOtherPlayersTonedDown != 0 && __result.Contains(DewResources.vOtherPlayersTonedDown);
            VfxChannelDecision decision = VfxChannelPolicy.Evaluate(input, cfg, filled, hasVanillaAlly);

            if (decision.Channel == VfxChannel.Protected) return;

            if (decision.ShouldStripVanillaOtherPlayerVariant && hasVanillaAlly)
            {
                __result = VfxContextHelper.RemoveVariantId(__result, DewResources.vOtherPlayersTonedDown);
            }

            if (decision.UseRuntimeFallback)
            {
                mgr.Fallback.MarkTypeOverflow(childType);
                return;
            }

            if (!decision.NeedsVariantSlot) return;

            int varId = 0;
            if (decision.Channel == VfxChannel.Self) varId = mgr.VarSelf;
            else if (decision.Channel == VfxChannel.Ally) varId = mgr.VarAlly;
            else if (decision.Channel == VfxChannel.Enemy) varId = mgr.VarEnemyBoost;
            else if (decision.Channel == VfxChannel.NeutralPickup) varId = mgr.VarExpOrb;

            if (varId > 0 && !__result.Contains(varId) && VfxContextHelper.CountFilledSlots(__result) < VfxChannelPolicy.MaxExecutableVariantSlots)
            {
                __result = __result.Add(varId);
            }
        }
    }

    /// <summary>
    /// Isolated Harmony Group 1b: Isolates Ally vs Self FxPlayNew clones inside DewEffect._netPool
    /// even when vanilla's ReduceOtherPlayerEffectsStrength is turned off (prevents same-hero co-op pool collision).
    /// </summary>
    [HarmonyPatch]
    internal static class DewEffectNetPoolIsolationPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(DewEffect), "IsTonedDownForOtherPlayer");
        }

        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        private static void Postfix(object[] __args, ref bool __result)
        {
            if (__result) return;
            ShapeOfDreamsDreamSight mod = ShapeOfDreamsDreamSight.Instance;
            if (mod == null || mod.Config == null || !mod.Config.EnableVfxClarity || mod.Config.CompatCrisisPerfOnly) return;
            if (__args == null || __args.Length == 0) return;

            // Find NetworkIdentity or Actor or Entity in parameters defensively
            Entity ent = null;
            for (int i = 0; i < __args.Length; i++)
            {
                object arg = __args[i];
                if (arg == null) continue;
                Entity directEnt = arg as Entity;
                if (directEnt != null) { ent = directEnt; break; }
                Actor act = arg as Actor;
                if (act != null) { ent = act.firstEntity; break; }
                NetworkIdentity nid = arg as NetworkIdentity;
                if (nid != null)
                {
                    Actor nidActor = nid.GetComponent<Actor>();
                    if (nidActor != null) { ent = nidActor.firstEntity; break; }
                }
            }

            if (ent == null || ent.owner == null || !ent.owner.isHumanPlayer) return;
            DewPlayer viewer = VfxContextHelper.ResolveViewer();
            if (viewer == null || ent.owner == viewer) return;

            // Only force pool separation if Ally visual policy differs from Self
            DreamSightConfig cfg = mod.Config;
            bool differs = Mathf.Abs(cfg.AllyVfxOpacity - cfg.SelfVfxOpacity) > 0.02f ||
                           Mathf.Abs(cfg.AllyHdrSuppression - cfg.SelfHdrSuppression) > 0.02f ||
                           cfg.FriendlyAoETintScope == FriendlyTintScope.AllAllySkillVfx;
            if (differs)
            {
                __result = true;
            }
        }
    }

    /// <summary>
    /// Isolated Harmony Group 1c: Tier-2 runtime MPB fallback when a type overflowed the 4-slot VariantDef cap.
    /// </summary>
    [HarmonyPatch(typeof(Actor), "OnStartClient")]
    internal static class ActorRuntimeFallbackPatch
    {
        private static void Postfix(Actor __instance)
        {
            if (__instance == null) return;
            ShapeOfDreamsDreamSight mod = ShapeOfDreamsDreamSight.Instance;
            if (mod == null || mod.Config == null || mod.VfxVariants == null) return;
            if (!mod.Config.EnableVfxClarity || mod.Config.CompatCrisisPerfOnly) return;

            Type t = __instance.GetType();
            if (!mod.VfxVariants.Fallback.IsMarkedOverflow(t)) return;

            VfxClassificationInput input = new VfxClassificationInput();
            input.IsAbilityInstance = (__instance is AbilityInstance);
            input.IsExpOrbPickup = (__instance is Pickup_BaseExpOrb);
            input.ImplementsTonedDownDisable = (__instance is IOtherPlayersTonedDownDisable);

            IOtherPlayersTonedDownLimit limit = __instance as IOtherPlayersTonedDownLimit;
            if (limit != null)
            {
                input.HasAuthoredOtherPlayerLimit = true;
                input.AuthoredOtherPlayerFloorAlpha = VfxChannelPolicy.MapVanillaReductionFloor((int)limit.maxReduction);
            }

            Entity src = __instance.firstEntity;
            if (src != null && src.owner != null && src.owner.isHumanPlayer)
            {
                DewPlayer viewer = VfxContextHelper.ResolveViewer();
                input.HasHumanOwner = true;
                input.OwnerIsViewer = (viewer != null && src.owner == viewer);
                if (!input.OwnerIsViewer)
                {
                    input.ViewerHasDarkUrgeFriendlyFire = VfxContextHelper.HasDarkUrgeCurse(VfxContextHelper.ResolveViewerEntity());
                    input.OwnerHasDarkUrgeFriendlyFire = VfxContextHelper.HasDarkUrgeCurse(src);
                }
            }

            VfxChannelDecision dec = VfxChannelPolicy.Evaluate(input, mod.Config, 0, false);
            mod.VfxVariants.Fallback.ApplyToInstance(__instance.gameObject, dec);
        }
    }

    /// <summary>
    /// Isolated Harmony Group 1d: Visual-only safety pass on PickupInstance.OnCreate for XP orbs
    /// (covers pooled/reused orbs in case a prefab bypassed variant substitution).
    /// Created materials are tracked via VfxVariantManager so zero GPU materials leak.
    /// </summary>
    [HarmonyPatch(typeof(PickupInstance), "OnCreate")]
    internal static class ExpOrbVisualSafetyPatch
    {
        private static void Postfix(PickupInstance __instance)
        {
            if (__instance == null) return;
            if (!(__instance is Pickup_BaseExpOrb)) return;

            ShapeOfDreamsDreamSight mod = ShapeOfDreamsDreamSight.Instance;
            if (mod == null || mod.Config == null || mod.VfxVariants == null) return;
            if (!mod.Config.EnableVfxClarity || mod.Config.CompatCrisisPerfOnly || !mod.Config.DeescalateExpOrbs) return;
            if (__instance.gameObject.name.IndexOf(VfxShaderProcessor.VariantMarker, StringComparison.Ordinal) >= 0) return;

            GameObject visualRoot = __instance.mainEffect != null ? __instance.mainEffect : null;
            if (visualRoot == null) return;
            if (visualRoot.name.IndexOf(VfxShaderProcessor.VariantMarker, StringComparison.Ordinal) >= 0) return;

            visualRoot.name = visualRoot.name + VfxShaderProcessor.VariantMarker;
            List<Material> created = new List<Material>();
            VfxShaderProcessor.ApplyExpOrbVisualPass(
                visualRoot,
                mod.Config.ExpOrbVisualScale,
                mod.Config.ExpOrbOpacity,
                mod.Config.ExpOrbTint,
                created);
            mod.VfxVariants.TrackFallbackMaterials(created);
        }
    }

    /// <summary>
    /// Isolated Harmony Group 1e: Per-channel Camera Shake comfort scaling via EffectOwnerContext.
    /// </summary>
    [HarmonyPatch(typeof(FxCameraShake), "Play")]
    internal static class FxCameraShakeComfortPatch
    {
        private static readonly FieldInfo ContextField = AccessTools.Field(typeof(FxCameraShake), "_context");

        private static bool Prefix(FxCameraShake __instance, out float __state)
        {
            __state = -1f;
            if (__instance == null) return true;
            ShapeOfDreamsDreamSight mod = ShapeOfDreamsDreamSight.Instance;
            if (mod == null || mod.Config == null || !mod.Config.EnableVfxClarity) return true;

            float scale = ResolveShakeScale(__instance, mod.Config);
            if (scale >= 0.999f) return true;
            if (scale <= 0.005f) return false;

            __state = __instance.amplitude;
            __instance.amplitude = __state * scale;
            return true;
        }

        private static void Postfix(FxCameraShake __instance, float __state)
        {
            if (__instance != null && __state >= 0f)
            {
                __instance.amplitude = __state;
            }
        }

        private static float ResolveShakeScale(FxCameraShake shake, DreamSightConfig cfg)
        {
            EffectOwnerContext ctx = EffectOwnerContext.None;
            try
            {
                if (ContextField != null)
                {
                    object val = ContextField.GetValue(shake);
                    if (val is EffectOwnerContext) ctx = (EffectOwnerContext)val;
                }
            }
            catch
            {
            }

            if (ctx == EffectOwnerContext.Self) return cfg.SelfCameraShakeScale;
            if (ctx == EffectOwnerContext.OtherPlayers) return cfg.AllyCameraShakeScale;
            if (ctx == EffectOwnerContext.Boss || ctx == EffectOwnerContext.Others) return cfg.EnemyCameraShakeScale;
            return cfg.SelfCameraShakeScale;
        }
    }

    /// <summary>
    /// Isolated Harmony Group 1f: Per-channel Screen Flash / Post-Processing Volume comfort scaling.
    /// Uses cached reflection on Volume.weight so DreamSight has zero compile-time URP DLL dependency.
    /// </summary>
    [HarmonyPatch(typeof(FxVolume), "UpdateVolume")]
    internal static class FxVolumeComfortPatch
    {
        private static readonly FieldInfo ContextField = AccessTools.Field(typeof(FxVolume), "_context");
        private static readonly FieldInfo VolumeField = AccessTools.Field(typeof(FxVolume), "_volume");
        private static FieldInfo _volumeWeightField;
        private static PropertyInfo _volumeWeightProp;
        private static bool _weightMemberResolved;

        private static void Postfix(FxVolume __instance)
        {
            if (__instance == null) return;
            ShapeOfDreamsDreamSight mod = ShapeOfDreamsDreamSight.Instance;
            if (mod == null || mod.Config == null || !mod.Config.EnableVfxClarity) return;

            float scale = ResolveFlashScale(__instance, mod.Config);
            if (scale >= 0.999f) return;

            try
            {
                object vol = VolumeField != null ? VolumeField.GetValue(__instance) : null;
                if (vol == null) return;
                EnsureWeightMember(vol.GetType());

                if (_volumeWeightField != null)
                {
                    float w = (float)_volumeWeightField.GetValue(vol);
                    _volumeWeightField.SetValue(vol, Mathf.Clamp01(w * scale));
                }
                else if (_volumeWeightProp != null && _volumeWeightProp.CanRead && _volumeWeightProp.CanWrite)
                {
                    float w = (float)_volumeWeightProp.GetValue(vol, null);
                    _volumeWeightProp.SetValue(vol, Mathf.Clamp01(w * scale), null);
                }
            }
            catch
            {
            }
        }

        private static void EnsureWeightMember(Type volType)
        {
            if (_weightMemberResolved || volType == null) return;
            _weightMemberResolved = true;
            _volumeWeightField = AccessTools.Field(volType, "weight");
            if (_volumeWeightField == null)
            {
                _volumeWeightProp = AccessTools.Property(volType, "weight");
            }
        }

        private static float ResolveFlashScale(FxVolume fx, DreamSightConfig cfg)
        {
            EffectOwnerContext ctx = EffectOwnerContext.None;
            try
            {
                if (ContextField != null)
                {
                    object val = ContextField.GetValue(fx);
                    if (val is EffectOwnerContext) ctx = (EffectOwnerContext)val;
                }
            }
            catch
            {
            }

            if (ctx == EffectOwnerContext.Self) return cfg.SelfScreenFlashScale;
            if (ctx == EffectOwnerContext.OtherPlayers) return cfg.AllyScreenFlashScale;
            if (ctx == EffectOwnerContext.Boss || ctx == EffectOwnerContext.Others) return cfg.EnemyScreenFlashScale;
            return cfg.SelfScreenFlashScale;
        }
    }
}
