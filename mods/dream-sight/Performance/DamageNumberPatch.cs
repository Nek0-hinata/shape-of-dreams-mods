using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ShapeOfDreamsDreamSight.Core;
using ShapeOfDreamsDreamSight.Vfx;

namespace ShapeOfDreamsDreamSight.Performance
{
    /// <summary>
    /// Runtime bridge between DewDamageNumberRenderer (Dew.UI.dll) and pure-C# DamageNumberCoalescer.
    /// Buffers rapid micro-hits, enforces active-slot caps under FPS pressure, preserves Crits and
    /// local damage taken, and applies reversible font scaling.
    /// </summary>
    internal sealed class DamageNumberRuntimeService : IDisposable
    {
        private static readonly FieldInfo ActiveCountField = AccessTools.Field(typeof(DewDamageNumberRenderer), "_activeCount");
        private static readonly FieldInfo BaseFontSizeField = AccessTools.Field(typeof(DewDamageNumberRenderer), "_baseFontSize");
        private static readonly FieldInfo CritFontSizeField = AccessTools.Field(typeof(DewDamageNumberRenderer), "_critFontSize");
        private static readonly MethodInfo HandleDamageMethod = AccessTools.Method(typeof(DewDamageNumberRenderer), "HandleDamage");
        private static readonly MethodInfo HandleHealMethod = AccessTools.Method(typeof(DewDamageNumberRenderer), "HandleHeal");

        [ThreadStatic]
        private static bool _bypassCoalescer;

        private readonly Func<DreamSightConfig> _configProvider;
        private readonly RuntimePerfController _perf;
        private readonly DamageNumberCoalescer _coalescer = new DamageNumberCoalescer();
        private readonly List<CoalescedFlushEvent> _flushScratch = new List<CoalescedFlushEvent>();
        private readonly Dictionary<int, float> _origBaseFontSizes = new Dictionary<int, float>();
        private readonly Dictionary<int, float> _origCritFontSizes = new Dictionary<int, float>();
        private readonly List<WeakReference> _scaledRenderers = new List<WeakReference>();

        private DewDamageNumberRenderer _lastRenderer;
        private bool _disposed;

        public static bool IsBypassing { get { return _bypassCoalescer; } }
        public DamageNumberCoalescer Coalescer { get { return _coalescer; } }

        public DamageNumberRuntimeService(Func<DreamSightConfig> configProvider, RuntimePerfController perf)
        {
            _configProvider = configProvider;
            _perf = perf;
        }

        public bool OnIncomingDamage(DewDamageNumberRenderer renderer, EventInfoDamage info)
        {
            if (_disposed || _bypassCoalescer || renderer == null) return true;
            _lastRenderer = renderer;
            ApplyScaleIfNeeded(renderer);

            DreamSightConfig cfg = _configProvider != null ? _configProvider() : null;
            if (cfg == null || !cfg.EnableDamageNumberOptimizer) return true;

            Entity viewerEnt = VfxContextHelper.ResolveViewerEntity();
            Entity victim = info.victim;
            bool isSelfTaken = viewerEnt != null && ReferenceEquals(victim, viewerEnt);
            bool isCrit = info.damage.HasAttr(DamageAttribute.IsCrit);
            bool isDot = info.damage.HasAttr(DamageAttribute.DamageOverTime);

            IncomingNumberEvent evt = new IncomingNumberEvent();
            evt.VictimId = victim != null ? victim.GetInstanceID() : 0;
            evt.Kind = isSelfTaken ? DamageBucketKind.SelfTaken : (isCrit ? DamageBucketKind.CritDamage : (isDot ? DamageBucketKind.DotDamage : DamageBucketKind.NormalDamage));
            evt.Amount = info.damage.amount;
            evt.VictimMaxHealth = victim != null ? victim.maxHealth : 0f;
            evt.IsBossVictim = victim is BossMonster;
            evt.IsCrit = isCrit;
            evt.IsSelfTaken = isSelfTaken;
            evt.TimeSeconds = Time.unscaledTime;
            evt.Payload = info;

            int activeSlots = ReadActiveSlotCount(renderer);
            float capRatio = _perf != null ? _perf.CurrentSnapshot.DamageNumberCapRatio : 1f;

            CoalescedFlushEvent? immediateFlush;
            NumberDecision decision = _coalescer.Submit(evt, activeSlots, capRatio, cfg, out immediateFlush);
            if (immediateFlush.HasValue)
            {
                DispatchFlushedDamage(renderer, immediateFlush.Value);
            }

            return decision == NumberDecision.PassThroughImmediate;
        }

        public bool OnIncomingHeal(DewDamageNumberRenderer renderer, EventInfoHeal info)
        {
            if (_disposed || _bypassCoalescer || renderer == null) return true;
            _lastRenderer = renderer;
            ApplyScaleIfNeeded(renderer);

            DreamSightConfig cfg = _configProvider != null ? _configProvider() : null;
            if (cfg == null || !cfg.EnableDamageNumberOptimizer) return true;

            Entity viewerEnt = VfxContextHelper.ResolveViewerEntity();
            Entity target = info.target;
            bool isSelfHeal = viewerEnt != null && ReferenceEquals(target, viewerEnt);

            IncomingNumberEvent evt = new IncomingNumberEvent();
            evt.VictimId = target != null ? target.GetInstanceID() : 0;
            evt.Kind = DamageBucketKind.Heal;
            evt.Amount = info.amount;
            evt.VictimMaxHealth = target != null ? target.maxHealth : 0f;
            evt.IsSelfHeal = isSelfHeal;
            evt.IsCrit = info.isCrit;
            evt.TimeSeconds = Time.unscaledTime;
            evt.Payload = info;

            int activeSlots = ReadActiveSlotCount(renderer);
            float capRatio = _perf != null ? _perf.CurrentSnapshot.DamageNumberCapRatio : 1f;

            CoalescedFlushEvent? immediateFlush;
            NumberDecision decision = _coalescer.Submit(evt, activeSlots, capRatio, cfg, out immediateFlush);
            if (immediateFlush.HasValue)
            {
                DispatchFlushedHeal(renderer, immediateFlush.Value);
            }

            return decision == NumberDecision.PassThroughImmediate;
        }

        public void LateUpdateFlush()
        {
            if (_disposed || _lastRenderer == null) return;
            _flushScratch.Clear();
            _coalescer.FlushDue(Time.unscaledTime, _flushScratch);
            for (int i = 0; i < _flushScratch.Count; i++)
            {
                CoalescedFlushEvent item = _flushScratch[i];
                if (item.Kind == DamageBucketKind.Heal)
                {
                    DispatchFlushedHeal(_lastRenderer, item);
                }
                else
                {
                    DispatchFlushedDamage(_lastRenderer, item);
                }
            }
        }

        public void NotifyRoomLoaded()
        {
            _coalescer.Clear();
        }

        public void RefreshFontScaleNow()
        {
            for (int i = _scaledRenderers.Count - 1; i >= 0; i--)
            {
                DewDamageNumberRenderer r = _scaledRenderers[i].Target as DewDamageNumberRenderer;
                if (r == null)
                {
                    _scaledRenderers.RemoveAt(i);
                    continue;
                }
                ApplyScaleIfNeeded(r);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _coalescer.Clear();

            // Restore original font sizes cleanly
            for (int i = 0; i < _scaledRenderers.Count; i++)
            {
                DewDamageNumberRenderer r = _scaledRenderers[i].Target as DewDamageNumberRenderer;
                if (r == null) continue;
                int id = SafeRendererId(r);
                try
                {
                    float origBase;
                    if (BaseFontSizeField != null && _origBaseFontSizes.TryGetValue(id, out origBase))
                    {
                        BaseFontSizeField.SetValue(r, origBase);
                    }
                    float origCrit;
                    if (CritFontSizeField != null && _origCritFontSizes.TryGetValue(id, out origCrit))
                    {
                        CritFontSizeField.SetValue(r, origCrit);
                    }
                }
                catch { }
            }
            _scaledRenderers.Clear();
            _origBaseFontSizes.Clear();
            _origCritFontSizes.Clear();
            _lastRenderer = null;
        }

        private static int SafeRendererId(DewDamageNumberRenderer renderer)
        {
            object raw = renderer;
            UnityEngine.Object uObj = raw as UnityEngine.Object;
            if (uObj != null) return uObj.GetInstanceID();
            return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(renderer);
        }

        private void ApplyScaleIfNeeded(DewDamageNumberRenderer renderer)
        {
            if (renderer == null || BaseFontSizeField == null || CritFontSizeField == null) return;
            DreamSightConfig cfg = _configProvider != null ? _configProvider() : null;
            float scale = cfg == null ? 1f : Mathf.Clamp(cfg.DamageNumberScale, 0.60f, 1.30f);

            int id = SafeRendererId(renderer);
            try
            {
                float origBase;
                if (!_origBaseFontSizes.TryGetValue(id, out origBase))
                {
                    origBase = (float)BaseFontSizeField.GetValue(renderer);
                    float origCrit = (float)CritFontSizeField.GetValue(renderer);
                    _origBaseFontSizes[id] = origBase;
                    _origCritFontSizes[id] = origCrit;
                    _scaledRenderers.Add(new WeakReference(renderer));
                }

                float cOrig;
                _origCritFontSizes.TryGetValue(id, out cOrig);
                BaseFontSizeField.SetValue(renderer, origBase * scale);
                CritFontSizeField.SetValue(renderer, cOrig * scale);
            }
            catch
            {
            }
        }

        private static int ReadActiveSlotCount(DewDamageNumberRenderer renderer)
        {
            if (renderer == null || ActiveCountField == null) return 0;
            try
            {
                object v = ActiveCountField.GetValue(renderer);
                return v is int ? (int)v : 0;
            }
            catch
            {
                return 0;
            }
        }

        private static void DispatchFlushedDamage(DewDamageNumberRenderer renderer, CoalescedFlushEvent evt)
        {
            if (renderer == null || HandleDamageMethod == null || !(evt.LastPayload is EventInfoDamage)) return;
            EventInfoDamage info = (EventInfoDamage)evt.LastPayload;
            if (info.victim == null) return;
            info.damage.amount = evt.TotalAmount;
            _bypassCoalescer = true;
            try
            {
                HandleDamageMethod.Invoke(renderer, new object[] { info });
            }
            catch
            {
            }
            finally
            {
                _bypassCoalescer = false;
            }
        }

        private static void DispatchFlushedHeal(DewDamageNumberRenderer renderer, CoalescedFlushEvent evt)
        {
            if (renderer == null || HandleHealMethod == null || !(evt.LastPayload is EventInfoHeal)) return;
            EventInfoHeal info = (EventInfoHeal)evt.LastPayload;
            if (info.target == null) return;
            info.amount = evt.TotalAmount;
            info.heal.amount = evt.TotalAmount;
            _bypassCoalescer = true;
            try
            {
                HandleHealMethod.Invoke(renderer, new object[] { info });
            }
            catch
            {
            }
            finally
            {
                _bypassCoalescer = false;
            }
        }
    }

    /// <summary>
    /// Isolated Harmony Group 3a: Hooks DewDamageNumberRenderer.HandleDamage cleanly via runtime MethodInfo lookup.
    /// </summary>
    [HarmonyPatch]
    internal static class DewDamageNumberHandleDamagePatch
    {
        private static MethodBase TargetMethod()
        {
            MethodInfo m = AccessTools.Method(typeof(DewDamageNumberRenderer), "HandleDamage");
            if (m == null) return null;
            ParameterInfo[] p = m.GetParameters();
            if (p.Length != 1 || p[0].ParameterType != typeof(EventInfoDamage)) return null;
            return m;
        }

        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        private static bool Prefix(DewDamageNumberRenderer __instance, object[] __args)
        {
            if (DamageNumberRuntimeService.IsBypassing || __args == null || __args.Length == 0) return true;
            if (!(__args[0] is EventInfoDamage)) return true;
            ShapeOfDreamsDreamSight mod = ShapeOfDreamsDreamSight.Instance;
            if (mod == null || mod.DamageNumbers == null) return true;
            return mod.DamageNumbers.OnIncomingDamage(__instance, (EventInfoDamage)__args[0]);
        }
    }

    /// <summary>
    /// Isolated Harmony Group 3b: Hooks DewDamageNumberRenderer.HandleHeal cleanly via runtime MethodInfo lookup.
    /// </summary>
    [HarmonyPatch]
    internal static class DewDamageNumberHandleHealPatch
    {
        private static MethodBase TargetMethod()
        {
            MethodInfo m = AccessTools.Method(typeof(DewDamageNumberRenderer), "HandleHeal");
            if (m == null) return null;
            ParameterInfo[] p = m.GetParameters();
            if (p.Length != 1 || p[0].ParameterType != typeof(EventInfoHeal)) return null;
            return m;
        }

        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        private static bool Prefix(DewDamageNumberRenderer __instance, object[] __args)
        {
            if (DamageNumberRuntimeService.IsBypassing || __args == null || __args.Length == 0) return true;
            if (!(__args[0] is EventInfoHeal)) return true;
            ShapeOfDreamsDreamSight mod = ShapeOfDreamsDreamSight.Instance;
            if (mod == null || mod.DamageNumbers == null) return true;
            return mod.DamageNumbers.OnIncomingHeal(__instance, (EventInfoHeal)__args[0]);
        }
    }
}
