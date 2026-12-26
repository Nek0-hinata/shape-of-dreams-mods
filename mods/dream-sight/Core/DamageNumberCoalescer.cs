using System;
using System.Collections.Generic;

namespace ShapeOfDreamsDreamSight.Core
{
    public enum DamageBucketKind
    {
        NormalDamage = 0,
        CritDamage = 1,
        DotDamage = 2,
        Heal = 3,
        SelfTaken = 4
    }

    public enum NumberDecision
    {
        PassThroughImmediate = 0,
        BufferedForCoalesce = 1,
        SuppressedByCap = 2
    }

    public struct IncomingNumberEvent
    {
        public int VictimId;
        public DamageBucketKind Kind;
        public float Amount;
        public float VictimMaxHealth;
        public bool IsBossVictim;
        public bool IsCrit;
        public bool IsSelfTaken;
        public bool IsSelfHeal;
        public float TimeSeconds;
        public object Payload;
    }

    public struct CoalescedFlushEvent
    {
        public int VictimId;
        public DamageBucketKind Kind;
        public float TotalAmount;
        public int HitCount;
        public object LastPayload;
    }

    /// <summary>
    /// Pure-C# rolling micro-hit coalescer and active-slot throttler for DewDamageNumberRenderer.
    /// Never delays or suppresses damage taken by the local player.
    /// </summary>
    public sealed class DamageNumberCoalescer
    {
        private struct BucketKey : IEquatable<BucketKey>
        {
            public int VictimId;
            public DamageBucketKind Kind;

            public BucketKey(int victimId, DamageBucketKind kind)
            {
                VictimId = victimId;
                Kind = kind;
            }

            public bool Equals(BucketKey other)
            {
                return VictimId == other.VictimId && Kind == other.Kind;
            }

            public override bool Equals(object obj)
            {
                return obj is BucketKey && Equals((BucketKey)obj);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return (VictimId * 397) ^ (int)Kind;
                }
            }
        }

        private sealed class PendingBucket
        {
            public BucketKey Key;
            public float TotalAmount;
            public int HitCount;
            public float FlushAtTime;
            public object LastPayload;
        }

        public const int MaxBatchHits = 24;

        private readonly Dictionary<BucketKey, PendingBucket> _buckets = new Dictionary<BucketKey, PendingBucket>();
        private readonly List<BucketKey> _removeScratch = new List<BucketKey>();
        private float _rollingPeakAmount = 100f;
        private long _totalReceived;
        private long _totalCoalesced;
        private long _totalSuppressed;

        public long TotalReceived { get { return _totalReceived; } }
        public long TotalCoalesced { get { return _totalCoalesced; } }
        public long TotalSuppressed { get { return _totalSuppressed; } }
        public int PendingBucketCount { get { return _buckets.Count; } }

        public void Clear()
        {
            _buckets.Clear();
            _rollingPeakAmount = 100f;
        }

        public NumberDecision Submit(
            IncomingNumberEvent evt,
            int activeRendererSlots,
            float pressureCapRatio,
            DreamSightConfig config,
            out CoalescedFlushEvent? immediateFlush)
        {
            immediateFlush = null;
            _totalReceived++;

            if (config == null || !config.EnableDamageNumberOptimizer)
            {
                return NumberDecision.PassThroughImmediate;
            }

            // Hard invariant: damage taken by local player NEVER gets delayed or suppressed!
            if (evt.IsSelfTaken || evt.Kind == DamageBucketKind.SelfTaken)
            {
                return NumberDecision.PassThroughImmediate;
            }

            // Self heals always stay crisp and visible.
            if (evt.IsSelfHeal && evt.Kind == DamageBucketKind.Heal)
            {
                return NumberDecision.PassThroughImmediate;
            }

            if (evt.Amount > _rollingPeakAmount)
            {
                _rollingPeakAmount = evt.Amount;
            }
            else
            {
                _rollingPeakAmount = _rollingPeakAmount * 0.995f + evt.Amount * 0.005f;
            }

            int effectiveCap = (int)Math.Round(config.MaxActiveDamageNumbers * Math.Max(0.25f, Math.Min(1f, pressureCapRatio)));
            if (effectiveCap < 8) effectiveCap = 8;

            bool highPressure = pressureCapRatio < 0.75f;
            bool shouldCoalesceThisKind =
                evt.Kind == DamageBucketKind.NormalDamage ||
                evt.Kind == DamageBucketKind.DotDamage ||
                evt.Kind == DamageBucketKind.Heal ||
                (evt.Kind == DamageBucketKind.CritDamage && config.CoalesceCritsInHighPressure && highPressure);

            // Crits pass through immediately unless explicitly coalesced under high pressure.
            if (!shouldCoalesceThisKind)
            {
                return NumberDecision.PassThroughImmediate;
            }

            // Active-slot budget guard: drop tiny non-crit non-boss micro-hits when renderer is saturated.
            if (activeRendererSlots >= effectiveCap && !evt.IsCrit && !evt.IsBossVictim)
            {
                float hpFloor = evt.VictimMaxHealth > 0f ? evt.VictimMaxHealth * 0.015f : 0f;
                float peakFloor = _rollingPeakAmount * 0.05f;
                float dropThreshold = Math.Max(hpFloor, peakFloor);
                if (evt.Amount < dropThreshold)
                {
                    _totalSuppressed++;
                    return NumberDecision.SuppressedByCap;
                }
            }

            float windowSec = config.DamageNumberCoalesceMs / 1000f;
            if (windowSec <= 0.001f)
            {
                return NumberDecision.PassThroughImmediate;
            }

            BucketKey key = new BucketKey(evt.VictimId, evt.Kind);
            PendingBucket bucket;
            if (!_buckets.TryGetValue(key, out bucket))
            {
                bucket = new PendingBucket();
                bucket.Key = key;
                bucket.TotalAmount = evt.Amount;
                bucket.HitCount = 1;
                bucket.FlushAtTime = evt.TimeSeconds + windowSec;
                bucket.LastPayload = evt.Payload;
                _buckets[key] = bucket;
                return NumberDecision.BufferedForCoalesce;
            }

            bucket.TotalAmount += evt.Amount;
            bucket.HitCount++;
            bucket.LastPayload = evt.Payload;
            _totalCoalesced++;

            if (bucket.HitCount >= MaxBatchHits)
            {
                _buckets.Remove(key);
                CoalescedFlushEvent flushed = new CoalescedFlushEvent();
                flushed.VictimId = bucket.Key.VictimId;
                flushed.Kind = bucket.Key.Kind;
                flushed.TotalAmount = bucket.TotalAmount;
                flushed.HitCount = bucket.HitCount;
                flushed.LastPayload = bucket.LastPayload;
                immediateFlush = flushed;
            }

            return NumberDecision.BufferedForCoalesce;
        }

        public void FlushDue(float currentTimeSeconds, List<CoalescedFlushEvent> output)
        {
            if (output == null || _buckets.Count == 0) return;
            _removeScratch.Clear();

            foreach (KeyValuePair<BucketKey, PendingBucket> kv in _buckets)
            {
                PendingBucket b = kv.Value;
                if (currentTimeSeconds >= b.FlushAtTime)
                {
                    _removeScratch.Add(kv.Key);
                    CoalescedFlushEvent e = new CoalescedFlushEvent();
                    e.VictimId = b.Key.VictimId;
                    e.Kind = b.Key.Kind;
                    e.TotalAmount = b.TotalAmount;
                    e.HitCount = b.HitCount;
                    e.LastPayload = b.LastPayload;
                    output.Add(e);
                }
            }

            for (int i = 0; i < _removeScratch.Count; i++)
            {
                _buckets.Remove(_removeScratch[i]);
            }
        }

        public void FlushVictim(int victimId, List<CoalescedFlushEvent> output)
        {
            if (output == null || _buckets.Count == 0) return;
            _removeScratch.Clear();

            foreach (KeyValuePair<BucketKey, PendingBucket> kv in _buckets)
            {
                if (kv.Key.VictimId == victimId)
                {
                    _removeScratch.Add(kv.Key);
                    PendingBucket b = kv.Value;
                    CoalescedFlushEvent e = new CoalescedFlushEvent();
                    e.VictimId = b.Key.VictimId;
                    e.Kind = b.Key.Kind;
                    e.TotalAmount = b.TotalAmount;
                    e.HitCount = b.HitCount;
                    e.LastPayload = b.LastPayload;
                    output.Add(e);
                }
            }

            for (int i = 0; i < _removeScratch.Count; i++)
            {
                _buckets.Remove(_removeScratch[i]);
            }
        }
    }
}
