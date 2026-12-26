using System;
using System.Collections.Generic;
using UnityEngine;
using ShapeOfDreamsDreamSight.Core;

namespace ShapeOfDreamsDreamSight.Performance
{
    /// <summary>
    /// Drives the pure-C# AdaptivePerfBudgeter each frame, tracks live non-enemy point lights
    /// & culled bursts, caches original ParticleSystem.main.maxParticles baselines so they
    /// restore cleanly when FPS recovers, and optionally bridges GraphicsManager.perfPressureStrengthOverride.
    /// </summary>
    internal sealed class RuntimePerfController : IDisposable
    {
        private sealed class TrackedParticleSystem
        {
            public WeakReference Ref;
            public int OriginalMaxParticles;
            public bool IsTrimmed;
        }

        private readonly Func<DreamSightConfig> _configProvider;
        private readonly AdaptivePerfBudgeter _budgeter = new AdaptivePerfBudgeter();
        private readonly Dictionary<int, TrackedParticleSystem> _trackedParticleSystems = new Dictionary<int, TrackedParticleSystem>();
        private readonly List<int> _deadPsScratch = new List<int>();
        private readonly List<WeakReference> _activeNonEnemyLights = new List<WeakReference>();

        private PerfBudgetSnapshot _currentSnapshot;
        private PerfPressureTier _lastTier = PerfPressureTier.T0Normal;
        private bool _bridgedGraphicsManager;
        private long _culledBurstFxCount;
        private long _trimmedLightCount;
        private long _trimmedParticleSystemsCount;
        private float _nextLightPruneTime;
        private bool _disposed;

        public AdaptivePerfBudgeter Budgeter { get { return _budgeter; } }
        public PerfBudgetSnapshot CurrentSnapshot { get { return _currentSnapshot; } }
        public long CulledBurstFxCount { get { return _culledBurstFxCount; } }
        public long TrimmedLightCount { get { return _trimmedLightCount; } }
        public long TrimmedParticleSystemsCount { get { return _trimmedParticleSystemsCount; } }
        public int ActiveNonEnemyLightCount { get { return _activeNonEnemyLights.Count; } }

        public RuntimePerfController(Func<DreamSightConfig> configProvider)
        {
            _configProvider = configProvider;
            _currentSnapshot = _budgeter.BuildSnapshot(null);
        }

        public void Initialize()
        {
            DreamSightConfig cfg = _configProvider != null ? _configProvider() : null;
            _budgeter.Reset(Time.unscaledTime, cfg == null ? 60 : cfg.TargetFps);
            _currentSnapshot = _budgeter.BuildSnapshot(cfg);
            _lastTier = _currentSnapshot.Tier;
        }

        public void Update()
        {
            if (_disposed) return;

            DreamSightConfig cfg = _configProvider != null ? _configProvider() : null;
            bool pausedOrTransition = IsPausedOrTransitioning();
            _currentSnapshot = _budgeter.SampleFrame(Time.unscaledDeltaTime, Time.unscaledTime, pausedOrTransition, cfg);

            // Restore all live pooled ParticleSystems back to original maxParticles when recovering to T0!
            if (_lastTier != PerfPressureTier.T0Normal && _currentSnapshot.Tier == PerfPressureTier.T0Normal)
            {
                RestoreAllTrimmedParticleSystems(false);
            }
            _lastTier = _currentSnapshot.Tier;

            SyncGraphicsManagerBridge(cfg);

            if (Time.unscaledTime >= _nextLightPruneTime)
            {
                _nextLightPruneTime = Time.unscaledTime + 0.5f;
                PruneDeadLights();
            }
        }

        public void NotifyRoomLoaded()
        {
            _budgeter.NotifyRoomTransition(Time.unscaledTime);
            // Restore live pooled ParticleSystems before clearing cache so pooled clones keep original ceilings
            RestoreAllTrimmedParticleSystems(true);
            _activeNonEnemyLights.Clear();
        }

        public bool CheckOneShotBurstBudget(VfxChannel channel, bool isTelegraph)
        {
            DreamSightConfig cfg = _configProvider != null ? _configProvider() : null;
            bool allowed = _budgeter.AllowOneShotBurst(channel, isTelegraph, cfg);
            if (!allowed) _culledBurstFxCount++;
            return allowed;
        }

        public void ApplyParticleBudget(GameObject effectRoot, VfxChannel channel, bool isTelegraph)
        {
            if (effectRoot == null) return;
            if (isTelegraph || channel == VfxChannel.Enemy || channel == VfxChannel.Protected) return;

            DreamSightConfig cfg = _configProvider != null ? _configProvider() : null;
            bool restoreToOriginal = _currentSnapshot.NonEnemyMaxParticlesRatio >= 0.999f;

            ParticleSystem[] systems = effectRoot.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < systems.Length; i++)
            {
                ParticleSystem ps = systems[i];
                if (ps == null) continue;
                int id = ps.GetInstanceID();

                TrackedParticleSystem entry;
                if (!_trackedParticleSystems.TryGetValue(id, out entry))
                {
                    if (restoreToOriginal) continue;
                    if (_trackedParticleSystems.Count > 2048) PruneDeadParticleSystems();
                    entry = new TrackedParticleSystem();
                    entry.Ref = new WeakReference(ps);
                    entry.OriginalMaxParticles = ps.main.maxParticles;
                    entry.IsTrimmed = false;
                    _trackedParticleSystems[id] = entry;
                }

                int next = restoreToOriginal
                    ? entry.OriginalMaxParticles
                    : _budgeter.ComputeEffectiveMaxParticles(entry.OriginalMaxParticles, channel, isTelegraph, cfg);

                ParticleSystem.MainModule main = ps.main;
                if (main.maxParticles != next)
                {
                    main.maxParticles = next;
                    if (!restoreToOriginal) _trimmedParticleSystemsCount++;
                }
                entry.IsTrimmed = !restoreToOriginal && (next != entry.OriginalMaxParticles);
            }
        }

        public bool TryAcquireNonEnemyPointLightSlot(FxPointLight lightComp)
        {
            if (lightComp == null) return true;
            PruneDeadLights();

            int cap = _currentSnapshot.NonEnemyPointLightCap;
            if (cap <= 0 || _activeNonEnemyLights.Count >= cap)
            {
                _trimmedLightCount++;
                return false;
            }

            _activeNonEnemyLights.Add(new WeakReference(lightComp));
            return true;
        }

        private static readonly System.Reflection.PropertyInfo GraphicsManagerSoftInstanceProp =
            typeof(GraphicsManager).GetProperty("softInstance",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.FlattenHierarchy);

        private static GraphicsManager ResolveGraphicsManager()
        {
            try
            {
                if (GraphicsManagerSoftInstanceProp != null)
                {
                    return GraphicsManagerSoftInstanceProp.GetValue(null, null) as GraphicsManager;
                }
            }
            catch
            {
            }
            return null;
        }

        public void ResetBridgeIfNeeded()
        {
            if (!_bridgedGraphicsManager) return;
            try
            {
                GraphicsManager gm = ResolveGraphicsManager();
                if (gm != null) gm.perfPressureStrengthOverride = null;
            }
            catch
            {
            }
            _bridgedGraphicsManager = false;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ResetBridgeIfNeeded();
            RestoreAllTrimmedParticleSystems(true);
            _activeNonEnemyLights.Clear();
        }

        private void RestoreAllTrimmedParticleSystems(bool clearCache)
        {
            if (_trackedParticleSystems.Count == 0) return;
            _deadPsScratch.Clear();
            foreach (KeyValuePair<int, TrackedParticleSystem> kv in _trackedParticleSystems)
            {
                TrackedParticleSystem entry = kv.Value;
                ParticleSystem ps = entry != null && entry.Ref != null ? entry.Ref.Target as ParticleSystem : null;
                if (ps == null)
                {
                    _deadPsScratch.Add(kv.Key);
                    continue;
                }
                if (entry.IsTrimmed)
                {
                    try
                    {
                        ParticleSystem.MainModule main = ps.main;
                        main.maxParticles = entry.OriginalMaxParticles;
                    }
                    catch { }
                    entry.IsTrimmed = false;
                }
            }
            if (clearCache)
            {
                _trackedParticleSystems.Clear();
            }
            else
            {
                for (int i = 0; i < _deadPsScratch.Count; i++) _trackedParticleSystems.Remove(_deadPsScratch[i]);
            }
        }

        private void PruneDeadParticleSystems()
        {
            _deadPsScratch.Clear();
            foreach (KeyValuePair<int, TrackedParticleSystem> kv in _trackedParticleSystems)
            {
                TrackedParticleSystem entry = kv.Value;
                ParticleSystem ps = entry != null && entry.Ref != null ? entry.Ref.Target as ParticleSystem : null;
                if (ps == null) _deadPsScratch.Add(kv.Key);
            }
            for (int i = 0; i < _deadPsScratch.Count; i++) _trackedParticleSystems.Remove(_deadPsScratch[i]);
        }

        private void SyncGraphicsManagerBridge(DreamSightConfig cfg)
        {
            bool wantBridge = cfg != null && cfg.EnableAdaptivePerfBudgeter && cfg.BridgeGraphicsManagerPressure &&
                              _currentSnapshot.Tier >= PerfPressureTier.T2Aggressive;
            try
            {
                GraphicsManager gm = ResolveGraphicsManager();
                if (gm == null) return;

                if (wantBridge)
                {
                    gm.perfPressureStrengthOverride = _currentSnapshot.Pressure01;
                    _bridgedGraphicsManager = true;
                }
                else if (_bridgedGraphicsManager)
                {
                    gm.perfPressureStrengthOverride = null;
                    _bridgedGraphicsManager = false;
                }
            }
            catch
            {
            }
        }

        private void PruneDeadLights()
        {
            for (int i = _activeNonEnemyLights.Count - 1; i >= 0; i--)
            {
                FxPointLight l = _activeNonEnemyLights[i].Target as FxPointLight;
                if (l == null || !l.isActiveAndEnabled)
                {
                    _activeNonEnemyLights.RemoveAt(i);
                }
            }
        }

        private static bool IsPausedOrTransitioning()
        {
            try
            {
                ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;
                if (zm != null && zm.isInAnyTransition) return true;
                GlobalUIManager gui = ManagerBase<GlobalUIManager>.softInstance;
                if (gui != null && gui.currentMenuView != null && gui.currentMenuView.IsShowing()) return true;
                if (Time.timeScale <= 0.001f) return true;
            }
            catch
            {
            }
            return false;
        }
    }
}
