using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ShapeOfDreamsDreamSight.Core;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamSight.Vfx
{
    /// <summary>
    /// Manages DreamSight's 4 DewResources variant IDs (Self, Ally, EnemyBoost, ExpOrb),
    /// debounced variant cache rebuilds, 3-layer Zero-Magenta defense (MaterialLifecycleVault +
    /// onVariantsCleared active-actor repair + DewEffect._poolRoot safe purge), and
    /// TransparentEffects co-existence detection.
    /// </summary>
    internal sealed class VfxVariantManager : IDisposable
    {
        private const float RebuildDebounceSeconds = 0.25f;

        private static readonly FieldInfo PoolRootField = AccessTools.Field(typeof(DewEffect), "_poolRoot");
        private static readonly MethodInfo FlushInactivePoolsMethod = AccessTools.Method(typeof(DewEffect), "FlushInactivePools");

        private readonly Func<DreamSightConfig> _configProvider;
        private readonly MaterialLifecycleVault _vault = new MaterialLifecycleVault();
        private readonly VfxRuntimeFallbackApplier _fallback = new VfxRuntimeFallbackApplier();
        private readonly Action _onVariantsClearedDelegate;

        private readonly List<Material> _fallbackRoomMaterials = new List<Material>();
        private bool _registered;
        private bool _rebuildPending;
        private bool _repairNextFrame;
        private float _rebuildDueTime;
        private int _rebuildCount;
        private int _purgedPoolCloneCount;
        private int _repairedActorCount;
        private bool _transparentEffectsDetected;

        public int VarSelf { get; private set; }
        public int VarAlly { get; private set; }
        public int VarEnemyBoost { get; private set; }
        public int VarExpOrb { get; private set; }

        public bool IsReady { get { return _registered && VarSelf > 0 && VarAlly > 0; } }
        public bool TransparentEffectsDetected { get { return _transparentEffectsDetected; } }
        public MaterialLifecycleVault Vault { get { return _vault; } }
        public VfxRuntimeFallbackApplier Fallback { get { return _fallback; } }
        public int RebuildCount { get { return _rebuildCount; } }
        public int PurgedPoolCloneCount { get { return _purgedPoolCloneCount; } }
        public int RepairedActorCount { get { return _repairedActorCount; } }

        public VfxVariantManager(Func<DreamSightConfig> configProvider)
        {
            _configProvider = configProvider;
            _onVariantsClearedDelegate = OnVariantsCleared;
        }

        public void Initialize()
        {
            DetectConflictingMods();
            RegisterProcessors();
        }

        public void TrackFallbackMaterials(List<Material> materials)
        {
            if (materials == null || materials.Count == 0) return;
            for (int i = 0; i < materials.Count; i++)
            {
                if (materials[i] != null) _fallbackRoomMaterials.Add(materials[i]);
            }
        }

        public void DetectConflictingMods()
        {
            _transparentEffectsDetected = false;
            try
            {
                List<LoadedModInstance> loaded = DewMod.loadedInstances;
                if (loaded == null) return;
                for (int i = 0; i < loaded.Count; i++)
                {
                    LoadedModInstance inst = loaded[i];
                    if (inst == null || inst.mod == null || inst.mod.metadata == null) continue;
                    string id = inst.mod.metadata.id ?? string.Empty;
                    string name = inst.mod.metadata.name ?? string.Empty;
                    if (id.IndexOf("TransparentEffects", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("TransparentEffects", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("Transparent Effects", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _transparentEffectsDetected = true;
                        break;
                    }
                }
            }
            catch
            {
            }
        }

        private void RegisterProcessors()
        {
            if (_registered) return;

            VarSelf = DewResources.GetNextVariantId();
            DewResources.RegisterVariantProcessor(VarSelf, ProcessSelfAsset);

            VarAlly = DewResources.GetNextVariantId();
            DewResources.RegisterVariantProcessor(VarAlly, ProcessAllyAsset);

            VarEnemyBoost = DewResources.GetNextVariantId();
            DewResources.RegisterVariantProcessor(VarEnemyBoost, ProcessEnemyAsset);

            VarExpOrb = DewResources.GetNextVariantId();
            DewResources.RegisterVariantProcessor(VarExpOrb, ProcessExpOrbAsset);

            if (DewResources.onVariantsCleared == null)
            {
                DewResources.onVariantsCleared = new SafeAction();
            }
            DewResources.onVariantsCleared.Add(_onVariantsClearedDelegate);

            _registered = true;
        }

        public void ScheduleRebuild()
        {
            _rebuildPending = true;
            _rebuildDueTime = Time.unscaledTime + RebuildDebounceSeconds;
        }

        public void RebuildNow()
        {
            _rebuildPending = false;
            if (!_registered) return;

            try
            {
                _fallback.Clear();
                DewResources.ClearAllVariants(true);
                FlushInactiveDewPools();
                PurgeInactiveDestroyedClones();
                _rebuildCount++;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsDreamSight] Variant rebuild warning: " + ex.Message);
            }
        }

        public void Tick(float unscaledTime)
        {
            if (_repairNextFrame)
            {
                _repairNextFrame = false;
                RepairLiveActorsWithNullMaterials();
                PurgeInactiveDestroyedClones();
            }

            if (_vault.Tick(unscaledTime))
            {
                // UObject.Destroy(m) takes effect at end of frame; schedule repair on the following frame
                // so any still-living persistent Actor/XP orb is guaranteed never to render magenta.
                _repairNextFrame = true;
            }

            if (_rebuildPending && unscaledTime >= _rebuildDueTime)
            {
                RebuildNow();
            }
        }

        public void NotifyRoomLoaded()
        {
            RetireFallbackRoomMaterials();
            _vault.FlushOnRoomTransition();
            _repairNextFrame = true;
        }

        public int GetPoolChildCount()
        {
            try
            {
                Transform root = PoolRootField != null ? PoolRootField.GetValue(null) as Transform : null;
                return root != null ? root.childCount : 0;
            }
            catch
            {
                return 0;
            }
        }

        public void FlushInactiveDewPools()
        {
            try
            {
                if (FlushInactivePoolsMethod != null)
                {
                    FlushInactivePoolsMethod.Invoke(null, null);
                }
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            _rebuildPending = false;
            _repairNextFrame = false;
            RetireFallbackRoomMaterials();

            if (_registered)
            {
                _registered = false;
                try
                {
                    DewResources.ClearAllVariants(true);
                    FlushInactiveDewPools();
                }
                catch
                {
                }

                try
                {
                    if (DewResources.onVariantsCleared != null)
                    {
                        DewResources.onVariantsCleared.Remove(_onVariantsClearedDelegate);
                    }
                }
                catch
                {
                }

                UnregisterSafe(VarSelf);
                UnregisterSafe(VarAlly);
                UnregisterSafe(VarEnemyBoost);
                UnregisterSafe(VarExpOrb);
                VarSelf = 0;
                VarAlly = 0;
                VarEnemyBoost = 0;
                VarExpOrb = 0;
            }

            // Destroy retired materials synchronously FIRST, then immediately repair any still-live Actors
            // and inactive pooled clones so unloading mid-run NEVER leaves missing-material magenta frames!
            _vault.FlushAll(true);
            RepairLiveActorsWithNullMaterials();
            PurgeInactiveDestroyedClones();
            _fallback.Clear();
        }

        private void RetireFallbackRoomMaterials()
        {
            if (_fallbackRoomMaterials.Count == 0) return;
            List<Material> batch = new List<Material>(_fallbackRoomMaterials);
            _fallbackRoomMaterials.Clear();
            _vault.Retire(batch);
        }

        private static void UnregisterSafe(int id)
        {
            if (id <= 0) return;
            try { DewResources.UnregisterVariantProcessor(id); }
            catch { }
        }

        private Action ProcessSelfAsset(UObject asset)
        {
            DreamSightConfig cfg = _configProvider != null ? _configProvider() : null;
            if (cfg == null || !cfg.EnableVfxClarity || cfg.CompatCrisisPerfOnly) return null;

            bool applyTint = cfg.FriendlyAoETintScope != FriendlyTintScope.Off;
            float hue01 = (cfg.FriendlyAoEHueDegrees % 360f) / 360f;
            return VfxShaderProcessor.ProcessFriendlyVariant(
                asset,
                cfg.SelfVfxOpacity,
                cfg.SelfHdrSuppression,
                false,
                applyTint,
                true, // Always keep self spell identity; tint ground telegraphs/circles only
                hue01,
                _vault);
        }

        private Action ProcessAllyAsset(UObject asset)
        {
            DreamSightConfig cfg = _configProvider != null ? _configProvider() : null;
            if (cfg == null || !cfg.EnableVfxClarity || cfg.CompatCrisisPerfOnly) return null;

            bool applyTint = cfg.FriendlyAoETintScope != FriendlyTintScope.Off;
            bool telegraphsOnly = cfg.FriendlyAoETintScope == FriendlyTintScope.GroundTelegraphsOnly;
            float hue01 = (cfg.FriendlyAoEHueDegrees % 360f) / 360f;
            return VfxShaderProcessor.ProcessFriendlyVariant(
                asset,
                cfg.AllyVfxOpacity,
                cfg.AllyHdrSuppression,
                true,
                applyTint,
                telegraphsOnly,
                hue01,
                _vault);
        }

        private Action ProcessEnemyAsset(UObject asset)
        {
            DreamSightConfig cfg = _configProvider != null ? _configProvider() : null;
            if (cfg == null || !cfg.EnableVfxClarity || cfg.CompatCrisisPerfOnly) return null;

            return VfxShaderProcessor.ProcessEnemyTelegraphVariant(
                asset,
                cfg.EnhanceEnemyTelegraphs,
                cfg.EnemyTelegraphBorderBoost,
                cfg.DangerPalette,
                cfg.AllowEnemyNonTelegraphDim,
                cfg.EnemyNonTelegraphOpacity,
                _vault);
        }

        private Action ProcessExpOrbAsset(UObject asset)
        {
            DreamSightConfig cfg = _configProvider != null ? _configProvider() : null;
            if (cfg == null || !cfg.EnableVfxClarity || cfg.CompatCrisisPerfOnly || !cfg.DeescalateExpOrbs) return null;

            return VfxShaderProcessor.ProcessExpOrbVariant(
                asset,
                cfg.ExpOrbVisualScale,
                cfg.ExpOrbOpacity,
                cfg.ExpOrbTint,
                _vault);
        }

        /// <summary>
        /// Layer 2 + Layer 3 Zero-Magenta Defense:
        /// Repairs any null sharedMaterial on live tagged Actors with DewResources.transparentMat
        /// and purges ONLY inactive pooled DewEffect clones holding destroyed materials.
        /// </summary>
        private void OnVariantsCleared()
        {
            RepairLiveActorsWithNullMaterials();
            PurgeInactiveDestroyedClones();
        }

        private void RepairLiveActorsWithNullMaterials()
        {
            try
            {
                Material safeFallback = DewResources.transparentMat;
                if (safeFallback == null) return;
                Actor[] actors = UObject.FindObjectsByType<Actor>(FindObjectsSortMode.None);
                if (actors == null) return;

                for (int a = 0; a < actors.Length; a++)
                {
                    Actor actor = actors[a];
                    if (actor == null || actor.gameObject == null) continue;
                    bool marked = actor.gameObject.name.IndexOf(VfxShaderProcessor.VariantMarker, StringComparison.Ordinal) >= 0;
                    if (!marked)
                    {
                        PickupInstance pi = actor as PickupInstance;
                        if (pi != null && pi.mainEffect != null &&
                            pi.mainEffect.name.IndexOf(VfxShaderProcessor.VariantMarker, StringComparison.Ordinal) >= 0)
                        {
                            marked = true;
                        }
                    }
                    if (!marked) continue;

                    Renderer[] renderers = actor.GetComponentsInChildren<Renderer>(true);
                    bool actorRepaired = false;
                    for (int r = 0; r < renderers.Length; r++)
                    {
                        Renderer renderer = renderers[r];
                        if (renderer == null) continue;
                        Material[] mats = renderer.sharedMaterials;
                        bool changed = false;
                        for (int m = 0; m < mats.Length; m++)
                        {
                            if (mats[m] == null)
                            {
                                mats[m] = safeFallback;
                                changed = true;
                            }
                        }
                        if (changed)
                        {
                            renderer.sharedMaterials = mats;
                            actorRepaired = true;
                        }
                    }
                    if (actorRepaired) _repairedActorCount++;
                }
            }
            catch
            {
            }
        }

        private void PurgeInactiveDestroyedClones()
        {
            try
            {
                Transform root = PoolRootField != null ? PoolRootField.GetValue(null) as Transform : null;
                if (root == null) return;

                for (int i = root.childCount - 1; i >= 0; i--)
                {
                    Transform child = root.GetChild(i);
                    if (child == null) continue;
                    GameObject clone = child.gameObject;
                    // NEVER destroy live active effects (which could include enemy telegraphs or corrupt DewEffect._pool!)
                    if (clone.activeSelf) continue;
                    if (!HasDestroyedMaterial(clone)) continue;
                    UObject.Destroy(clone);
                    _purgedPoolCloneCount++;
                }
            }
            catch
            {
            }
        }

        private static bool HasDestroyedMaterial(GameObject clone)
        {
            if (clone == null) return false;
            Renderer[] renderers = clone.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null) continue;
                Material[] mats = renderer.sharedMaterials;
                if (mats == null) continue;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null) return true;
                }
            }
            return false;
        }
    }
}
