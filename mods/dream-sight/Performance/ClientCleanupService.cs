using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Mirror;
using UnityEngine;
using ShapeOfDreamsDreamSight.Core;
using ShapeOfDreamsDreamSight.Vfx;

namespace ShapeOfDreamsDreamSight.Performance
{
    /// <summary>
    /// Strictly client-side visual garbage cleanup accelerator:
    /// - Adjusts EffectAutoDestroy stuck-VFX timeout (vanilla ~90s -> configurable 10..25s) via writable field
    ///   OR safe 1Hz private _entries sweeper when Timeout is a compile-time constant.
    /// - Flushes inactive DewEffect pools on room change & when _poolRoot exceeds soft cap out-of-combat.
    /// - Optionally stops lingering non-boss corpse visual particle emitters (Potato mode only).
    /// NEVER mutates server Actor lifecycle, Actor.CustomDestroyRoutine, or NetworkServer.
    /// </summary>
    internal sealed class ClientCleanupService : IDisposable
    {
        private const float SweepIntervalSeconds = 1.0f;
        private const float IdlePoolFlushIntervalSeconds = 15.0f;
        private const float DeadCorpseEmitterCutoffSeconds = 3.5f;

        private static readonly FieldInfo TimeoutField = AccessTools.Field(typeof(EffectAutoDestroy), "Timeout");
        private static readonly FieldInfo EntriesField = AccessTools.Field(typeof(EffectAutoDestroy), "_entries");
        private static readonly MethodInfo DestroyEntryMethod = AccessTools.Method(typeof(EffectAutoDestroy), "DestroyEntry");

        private readonly Func<DreamSightConfig> _configProvider;
        private readonly VfxVariantManager _variants;
        private readonly Dictionary<int, float> _deadMonsterSeenAt = new Dictionary<int, float>();
        private readonly HashSet<int> _trimmedDeadMonsters = new HashSet<int>();

        private bool _timeoutFieldWritable;
        private bool _savedOriginalTimeout;
        private float _originalTimeout = 90f;
        private float _lastAppliedTimeout = -1f;
        private float _nextSweepTime;
        private float _nextPoolCheckTime;

        private FieldInfo _entryTimeField;
        private FieldInfo _entryGameObjectField;
        private bool _entryFieldsResolved;

        private long _sweptStuckVfxCount;
        private long _poolFlushCount;
        private long _trimmedCorpseEmitterCount;
        private bool _disposed;

        public long SweptStuckVfxCount { get { return _sweptStuckVfxCount; } }
        public long PoolFlushCount { get { return _poolFlushCount; } }
        public long TrimmedCorpseEmitterCount { get { return _trimmedCorpseEmitterCount; } }

        public ClientCleanupService(Func<DreamSightConfig> configProvider, VfxVariantManager variants)
        {
            _configProvider = configProvider;
            _variants = variants;
        }

        public void Initialize()
        {
            _timeoutFieldWritable = TimeoutField != null && !TimeoutField.IsLiteral && !TimeoutField.IsInitOnly;
            if (_timeoutFieldWritable)
            {
                try
                {
                    object orig = TimeoutField.GetValue(null);
                    if (orig is float)
                    {
                        _originalTimeout = (float)orig;
                        _savedOriginalTimeout = true;
                    }
                }
                catch
                {
                    _timeoutFieldWritable = false;
                }
            }
            ApplyTimeoutConfig();
        }

        public void ApplyTimeoutConfig()
        {
            DreamSightConfig cfg = _configProvider != null ? _configProvider() : null;
            float desired = (cfg != null && cfg.EnableClientVfxCleanup) ? cfg.StuckVfxTimeoutSeconds : _originalTimeout;
            if (!_timeoutFieldWritable) return;
            if (Mathf.Abs(desired - _lastAppliedTimeout) < 0.05f) return;

            try
            {
                TimeoutField.SetValue(null, desired);
                _lastAppliedTimeout = desired;
            }
            catch
            {
                _timeoutFieldWritable = false;
            }
        }

        public void Update(bool inCombat)
        {
            if (_disposed) return;

            DreamSightConfig cfg = _configProvider != null ? _configProvider() : null;
            if (cfg == null || !cfg.EnableClientVfxCleanup) return;

            ApplyTimeoutConfig();

            float now = Time.unscaledTime;
            if (now >= _nextSweepTime)
            {
                _nextSweepTime = now + SweepIntervalSeconds;
                if (!_timeoutFieldWritable)
                {
                    SweepStuckAutoDestroyEntries(cfg.StuckVfxTimeoutSeconds);
                }
                if (cfg.TrimDeadMonsterVisualEmitters)
                {
                    TrimDeadNonBossVisualEmitters(now);
                }
            }

            if (!inCombat && now >= _nextPoolCheckTime)
            {
                _nextPoolCheckTime = now + IdlePoolFlushIntervalSeconds;
                if (_variants != null && _variants.GetPoolChildCount() > cfg.PoolSoftCap)
                {
                    _variants.FlushInactiveDewPools();
                    _poolFlushCount++;
                }
            }
        }

        public void NotifyRoomLoaded()
        {
            _deadMonsterSeenAt.Clear();
            _trimmedDeadMonsters.Clear();

            DreamSightConfig cfg = _configProvider != null ? _configProvider() : null;
            if (cfg != null && cfg.EnableClientVfxCleanup && _variants != null)
            {
                _variants.FlushInactiveDewPools();
                _poolFlushCount++;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_timeoutFieldWritable && _savedOriginalTimeout && TimeoutField != null)
            {
                try { TimeoutField.SetValue(null, _originalTimeout); }
                catch { }
            }

            _deadMonsterSeenAt.Clear();
            _trimmedDeadMonsters.Clear();
        }

        private void SweepStuckAutoDestroyEntries(float timeoutSeconds)
        {
            if (EntriesField == null || DestroyEntryMethod == null) return;
            try
            {
                IList entries = EntriesField.GetValue(null) as IList;
                if (entries == null || entries.Count == 0) return;

                if (!_entryFieldsResolved)
                {
                    ResolveEntryFields(entries[0]);
                }
                if (_entryTimeField == null) return;

                float now = Time.time;
                for (int i = entries.Count - 1; i >= 0; i--)
                {
                    object entry = entries[i];
                    if (entry == null) continue;
                    object rawTime = _entryTimeField.GetValue(entry);
                    if (!(rawTime is float)) continue;
                    float startTime = (float)rawTime;
                    if (now - startTime < timeoutSeconds) continue;

                    // Safety: never touch anything carrying a NetworkIdentity or telegraph component
                    if (_entryGameObjectField != null)
                    {
                        GameObject go = _entryGameObjectField.GetValue(entry) as GameObject;
                        if (go != null)
                        {
                            if (go.GetComponent<NetworkIdentity>() != null) continue;
                            if (go.GetComponentInChildren<FxCastTelegraph>(true) != null) continue;
                        }
                    }

                    ParameterInfo[] ps = DestroyEntryMethod.GetParameters();
                    if (ps.Length == 1 && ps[0].ParameterType == typeof(int))
                    {
                        DestroyEntryMethod.Invoke(null, new object[] { i });
                        _sweptStuckVfxCount++;
                    }
                }
            }
            catch
            {
            }
        }

        private void ResolveEntryFields(object sampleEntry)
        {
            _entryFieldsResolved = true;
            if (sampleEntry == null) return;
            FieldInfo[] fields = sampleEntry.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo f = fields[i];
                if (_entryTimeField == null && f.FieldType == typeof(float) &&
                    (f.Name.IndexOf("time", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     f.Name.IndexOf("start", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    _entryTimeField = f;
                }
                if (_entryGameObjectField == null && f.FieldType == typeof(GameObject))
                {
                    _entryGameObjectField = f;
                }
            }
        }

        private void TrimDeadNonBossVisualEmitters(float now)
        {
            ActorManager mgr = NetworkedManagerBase<ActorManager>.softInstance;
            if (mgr == null || mgr.allEntities == null) return;

            foreach (Entity e in mgr.allEntities)
            {
                if (e == null || !e.isDead) continue;
                if (e is BossMonster || e is Hero) continue;
                Monster mon = e as Monster;
                if (mon == null) continue;

                int id = mon.GetInstanceID();
                if (_trimmedDeadMonsters.Contains(id)) continue;

                float firstSeen;
                if (!_deadMonsterSeenAt.TryGetValue(id, out firstSeen))
                {
                    _deadMonsterSeenAt[id] = now;
                    continue;
                }

                if (now - firstSeen < DeadCorpseEmitterCutoffSeconds) continue;
                _trimmedDeadMonsters.Add(id);

                if (mon.Visual != null && mon.Visual.gameObject != null)
                {
                    ParticleSystem[] psList = mon.Visual.GetComponentsInChildren<ParticleSystem>(false);
                    for (int p = 0; p < psList.Length; p++)
                    {
                        if (psList[p] != null && psList[p].isPlaying)
                        {
                            psList[p].Stop(true);
                            _trimmedCorpseEmitterCount++;
                        }
                    }
                }
            }
        }
    }
}
