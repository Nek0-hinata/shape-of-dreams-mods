using System;
using System.Reflection;
using HarmonyLib;
using Mirror;
using UnityEngine;
using ShapeOfDreamsDreamSight.Core;
using ShapeOfDreamsDreamSight.Vfx;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamSight.Performance
{
    /// <summary>
    /// Isolated Harmony Group 2a: Per-frame non-enemy burst rate limiting and adaptive
    /// ParticleSystem.main.maxParticles capping on DewEffect.Play_Imp.
    /// Permanently exempts Enemy effects, Protected effects, and all Telegraphs!
    /// </summary>
    [HarmonyPatch]
    internal static class DewEffectPerfBudgetPatch
    {
        private struct PlayBudgetState
        {
            public GameObject Effect;
            public VfxChannel Channel;
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(DewEffect), "Play_Imp");
        }

        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        private static bool Prefix(object[] __args, out PlayBudgetState __state)
        {
            __state = default(PlayBudgetState);
            ShapeOfDreamsDreamSight mod = ShapeOfDreamsDreamSight.Instance;
            if (mod == null || mod.Config == null || mod.Perf == null || !mod.Config.EnableAdaptivePerfBudgeter) return true;
            if (__args == null || __args.Length == 0) return true;

            GameObject effectGo = null;
            NetworkIdentity parentNid = null;
            for (int i = 0; i < __args.Length; i++)
            {
                if (effectGo == null) effectGo = __args[i] as GameObject;
                if (parentNid == null) parentNid = __args[i] as NetworkIdentity;
            }
            if (effectGo == null) return true;

            // Hard safety exemption for Telegraphs and IOtherPlayersTonedDownDisable
            if (IsTelegraphOrProtected(effectGo)) return true;

            VfxChannel channel = ClassifyFromParent(parentNid);
            if (channel == VfxChannel.Enemy || channel == VfxChannel.Protected) return true;

            if (!mod.Perf.CheckOneShotBurstBudget(channel, false))
            {
                return false;
            }

            __state.Effect = effectGo;
            __state.Channel = channel;
            return true;
        }

        private static void Postfix(PlayBudgetState __state)
        {
            if (__state.Effect == null) return;
            ShapeOfDreamsDreamSight mod = ShapeOfDreamsDreamSight.Instance;
            if (mod == null || mod.Perf == null) return;
            mod.Perf.ApplyParticleBudget(__state.Effect, __state.Channel, false);
        }

        private static bool IsTelegraphOrProtected(GameObject go)
        {
            if (go.GetComponent<IOtherPlayersTonedDownDisable>() != null) return true;
            if (go.GetComponentInChildren<FxCastTelegraph>(true) != null) return true;
            if (go.GetComponentInChildren<ArcTelegraphController>(true) != null) return true;
            if (go.GetComponentInChildren<BoxTelegraphController>(true) != null) return true;
            return false;
        }

        private static VfxChannel ClassifyFromParent(NetworkIdentity parentNid)
        {
            if (parentNid == null) return VfxChannel.Protected;
            Actor actor = parentNid.GetComponent<Actor>();
            if (actor == null) return VfxChannel.Protected;
            if (actor is IOtherPlayersTonedDownDisable) return VfxChannel.Protected;

            Entity ent = actor.firstEntity;
            if (ent == null) return VfxChannel.Protected;
            if (ent.owner == null || !ent.owner.isHumanPlayer) return VfxChannel.Enemy;

            DewPlayer viewer = VfxContextHelper.ResolveViewer();
            if (viewer != null && ent.owner == viewer) return VfxChannel.Self;

            if (VfxContextHelper.HasDarkUrgeCurse(VfxContextHelper.ResolveViewerEntity()) ||
                VfxContextHelper.HasDarkUrgeCurse(ent))
            {
                return VfxChannel.Protected;
            }
            return VfxChannel.Ally;
        }
    }

    /// <summary>
    /// Isolated Harmony Group 2b: Caps secondary non-enemy FxPointLight dynamic URP lights under FPS budget.
    /// </summary>
    [HarmonyPatch(typeof(FxPointLight), "OnInit")]
    internal static class FxPointLightBudgetPatch
    {
        private static void Postfix(FxPointLight __instance)
        {
            if (__instance == null) return;
            ShapeOfDreamsDreamSight mod = ShapeOfDreamsDreamSight.Instance;
            if (mod == null || mod.Config == null || mod.Perf == null) return;

            // Only budget player-owned lights; never dim enemy/boss or environment scene lights
            Actor parentActor = __instance.GetComponentInParent<Actor>();
            if (parentActor == null || parentActor is IOtherPlayersTonedDownDisable) return;
            Entity ent = parentActor.firstEntity;
            if (ent == null || ent.owner == null || !ent.owner.isHumanPlayer) return;

            if (!mod.Perf.TryAcquireNonEnemyPointLightSlot(__instance))
            {
                __instance.intensityMultiplier = 0f;
                __instance.rangeMultiplier = 0f;
                Light l = __instance.GetComponent<Light>();
                if (l != null)
                {
                    l.intensity = 0f;
                    l.range = 0f;
                }
            }
        }
    }

    /// <summary>
    /// Isolated Harmony Group 2c: Trims decorative FxMeshTrail under FPS pressure or Potato preset.
    /// </summary>
    [HarmonyPatch(typeof(FxMeshTrail), "ValueSetter")]
    internal static class FxMeshTrailPerfPatch
    {
        private static readonly FieldInfo TargetField = AccessTools.Field(typeof(FxMeshTrail), "_target");

        private static bool Prefix(FxMeshTrail __instance)
        {
            if (__instance == null) return true;
            ShapeOfDreamsDreamSight mod = ShapeOfDreamsDreamSight.Instance;
            if (mod == null || mod.Perf == null) return true;

            PerfBudgetSnapshot snap = mod.Perf.CurrentSnapshot;
            if (!snap.SuppressAllyMeshTrails && !snap.SuppressAllNonEnemyMeshTrails) return true;

            Entity target = null;
            try
            {
                if (TargetField != null) target = TargetField.GetValue(__instance) as Entity;
            }
            catch { }

            if (target == null || target.owner == null || !target.owner.isHumanPlayer) return true;
            DewPlayer viewer = VfxContextHelper.ResolveViewer();
            bool isSelf = viewer != null && target.owner == viewer;

            if (snap.SuppressAllNonEnemyMeshTrails) return false;
            if (!isSelf && snap.SuppressAllyMeshTrails) return false;
            return true;
        }
    }

    /// <summary>
    /// Isolated Harmony Group 2d: Suppresses decorative FxGibs bursts under T2/T3 FPS pressure or Potato preset.
    /// </summary>
    [HarmonyPatch(typeof(FxGibs), "Play")]
    internal static class FxGibsPerfPatch
    {
        private static bool Prefix()
        {
            ShapeOfDreamsDreamSight mod = ShapeOfDreamsDreamSight.Instance;
            if (mod == null || mod.Perf == null) return true;
            return !mod.Perf.CurrentSnapshot.SuppressNonEnemyGibs;
        }
    }

    /// <summary>
    /// Isolated Harmony Group 2e: Stops secondary stackScaledEmissions[1..] on ElementalStatusEffect
    /// under FPS pressure or Potato preset (keeps emitter [0] so elemental status stays visually clear).
    /// </summary>
    [HarmonyPatch(typeof(ElementalStatusEffect), "Awake")]
    internal static class ElementalStatusEffectPerfPatch
    {
        private static void Postfix(ElementalStatusEffect __instance)
        {
            if (__instance == null || __instance.stackScaledEmissions == null) return;
            if (__instance.stackScaledEmissions.Length <= 1) return;

            ShapeOfDreamsDreamSight mod = ShapeOfDreamsDreamSight.Instance;
            if (mod == null || mod.Perf == null) return;
            if (!mod.Perf.CurrentSnapshot.SuppressExtraElementalEmitters) return;

            ParticleSystem[] ems = __instance.stackScaledEmissions;
            for (int i = 1; i < ems.Length; i++)
            {
                if (ems[i] != null) ems[i].Stop(true);
            }
        }
    }

    /// <summary>
    /// Isolated Harmony Group 2f: Reflection-only, opt-in, reversible Potato scene optimizers
    /// for non-important VolumetricFog volumes and Terrain grass/detail density (zero third-party DLL refs!).
    /// </summary>
    internal static class PotatoSceneOptimizer
    {
        private static Type _volumetricFogType;
        private static bool _volumetricFogSearched;
        private static Type _terrainType;
        private static PropertyInfo _terrainDetailDensityProp;
        private static bool _terrainSearched;

        private static UObject[] FindObjectsOfRuntimeType(Type runtimeType)
        {
            if (runtimeType == null) return null;
            try
            {
                MethodInfo mByType = typeof(UObject).GetMethod("FindObjectsByType", new Type[] { typeof(Type), typeof(FindObjectsSortMode) });
                if (mByType != null)
                {
                    return mByType.Invoke(null, new object[] { runtimeType, FindObjectsSortMode.None }) as UObject[];
                }
                MethodInfo mOfType = typeof(UObject).GetMethod("FindObjectsOfType", new Type[] { typeof(Type) });
                if (mOfType != null)
                {
                    return mOfType.Invoke(null, new object[] { runtimeType }) as UObject[];
                }
            }
            catch
            {
            }
            return null;
        }

        public static void ApplyFogPolicy(DreamSightConfig cfg)
        {
            if (cfg == null || !cfg.DisableNonImportantVolumetricFog) return;
            Type fogType = ResolveVolumetricFogType();
            if (fogType == null) return;

            try
            {
                UObject[] fogs = FindObjectsOfRuntimeType(fogType);
                if (fogs == null) return;
                for (int i = 0; i < fogs.Length; i++)
                {
                    Component comp = fogs[i] as Component;
                    if (comp == null || comp.gameObject == null) continue;
                    // Strictly preserve gameplay-critical fog volumes!
                    if (comp.GetComponent<IImportantFogVolume>() != null ||
                        comp.GetComponentInParent<IImportantFogVolume>() != null)
                    {
                        continue;
                    }
                    Behaviour b = comp as Behaviour;
                    if (b != null) b.enabled = false;
                }
            }
            catch
            {
            }
        }

        public static void ApplyTerrainFoliagePolicy(DreamSightConfig cfg)
        {
            if (cfg == null || !cfg.TrimTerrainFoliage) return;
            ResolveTerrainReflection();
            if (_terrainType == null || _terrainDetailDensityProp == null) return;

            try
            {
                UObject[] terrains = FindObjectsOfRuntimeType(_terrainType);
                if (terrains == null) return;
                for (int i = 0; i < terrains.Length; i++)
                {
                    if (terrains[i] == null) continue;
                    _terrainDetailDensityProp.SetValue(terrains[i], 0f, null);
                }
            }
            catch
            {
            }
        }

        public static void RestoreVanillaSceneQuality()
        {
            try
            {
                MethodInfo fog = AccessTools.Method(typeof(DewSave), "UpdateFogQuality");
                if (fog != null) fog.Invoke(null, null);
                MethodInfo terr = AccessTools.Method(typeof(DewSave), "UpdateTerrainAndVegetationQuality");
                if (terr != null) terr.Invoke(null, null);
            }
            catch
            {
            }
        }

        private static Type ResolveVolumetricFogType()
        {
            if (_volumetricFogSearched) return _volumetricFogType;
            _volumetricFogSearched = true;
            _volumetricFogType = AccessTools.TypeByName("VolumetricFogAndMist2.VolumetricFog");
            return _volumetricFogType;
        }

        private static void ResolveTerrainReflection()
        {
            if (_terrainSearched) return;
            _terrainSearched = true;
            _terrainType = AccessTools.TypeByName("UnityEngine.Terrain");
            if (_terrainType != null)
            {
                _terrainDetailDensityProp = _terrainType.GetProperty("detailObjectDensity", BindingFlags.Instance | BindingFlags.Public);
            }
        }
    }

    [HarmonyPatch]
    internal static class DewSaveFogQualityPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(DewSave), "UpdateFogQuality");
        }

        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        private static void Postfix()
        {
            ShapeOfDreamsDreamSight mod = ShapeOfDreamsDreamSight.Instance;
            if (mod != null && mod.Config != null)
            {
                PotatoSceneOptimizer.ApplyFogPolicy(mod.Config);
            }
        }
    }

    [HarmonyPatch]
    internal static class DewSaveTerrainQualityPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(DewSave), "UpdateTerrainAndVegetationQuality");
        }

        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        private static void Postfix()
        {
            ShapeOfDreamsDreamSight mod = ShapeOfDreamsDreamSight.Instance;
            if (mod != null && mod.Config != null)
            {
                PotatoSceneOptimizer.ApplyTerrainFoliagePolicy(mod.Config);
            }
        }
    }
}
