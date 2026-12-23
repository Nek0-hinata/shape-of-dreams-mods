using System;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Dual-clock tracker using unpaused game time (Time.time).
    /// - ActiveCombatSeconds advances while combat is active (or within CombatTailSeconds after last hit) and not paused.
    /// - ScopeSeconds tracks total unpaused elapsed time.
    /// - 30-second ring buffer provides fractional rolling window DPS and sparkline timeline buckets.
    /// </summary>
    public sealed class CombatClock
    {
        public const float CombatTailSeconds = 1.5f;
        private const int BucketCount = 30;

        private readonly float[] _buckets = new float[BucketCount];
        private readonly int[] _bucketSeconds = new int[BucketCount];

        private float _lastTickTime = -1f;
        private float _lastEventTime = -1000f;
        private float _activeCombatSeconds;
        private float _scopeSeconds;

        public float ActiveCombatSeconds
        {
            get { return _activeCombatSeconds; }
        }

        public float ScopeSeconds
        {
            get { return _scopeSeconds; }
        }

        public void Reset(float now)
        {
            _lastTickTime = now;
            _lastEventTime = -1000f;
            _activeCombatSeconds = 0f;
            _scopeSeconds = 0f;
            for (int i = 0; i < BucketCount; i++)
            {
                _buckets[i] = 0f;
                _bucketSeconds[i] = int.MinValue;
            }
        }

        public void ClearTail()
        {
            _lastEventTime = -1000f;
        }

        public void Restore(float now, float activeCombatSeconds, float scopeSeconds)
        {
            Reset(now);
            _activeCombatSeconds = Math.Max(0f, activeCombatSeconds);
            _scopeSeconds = Math.Max(0f, scopeSeconds);
        }

        public void Tick(float now, bool inCombat)
        {
            Tick(now, inCombat, false);
        }

        public void Tick(float now, bool inCombat, bool paused)
        {
            if (float.IsNaN(now) || float.IsInfinity(now))
            {
                return;
            }
            if (_lastTickTime < 0f || now < _lastTickTime)
            {
                _lastTickTime = now;
                return;
            }
            float dt = now - _lastTickTime;
            _lastTickTime = now;
            if (paused || dt <= 0f)
            {
                return;
            }
            if (dt > 1f)
            {
                dt = 1f;
            }

            _scopeSeconds += dt;
            if (inCombat || (now - _lastEventTime) <= CombatTailSeconds)
            {
                _activeCombatSeconds += dt;
            }
        }

        public void RecordDamageAt(float now, float amount)
        {
            if (float.IsNaN(now) || float.IsInfinity(now) || amount <= 0f)
            {
                return;
            }
            if (_lastTickTime < 0f || now < _lastTickTime)
            {
                _lastTickTime = now;
            }
            _lastEventTime = now;

            int sec = (int)Math.Floor(now);
            int idx = ModPositive(sec, BucketCount);
            if (_bucketSeconds[idx] != sec)
            {
                _bucketSeconds[idx] = sec;
                _buckets[idx] = 0f;
            }
            _buckets[idx] += amount;
        }

        public float GetWindowDps(float now, int windowSeconds)
        {
            if (windowSeconds < 1) windowSeconds = 1;
            if (windowSeconds > BucketCount) windowSeconds = BucketCount;
            if (float.IsNaN(now) || float.IsInfinity(now)) return 0f;

            int currentSec = (int)Math.Floor(now);
            float frac = now - currentSec;
            if (frac < 0f) frac = 0f;
            if (frac > 1f) frac = 1f;

            float sum = 0f;
            for (int offset = 0; offset < windowSeconds; offset++)
            {
                int targetSec = currentSec - offset;
                int idx = ModPositive(targetSec, BucketCount);
                if (_bucketSeconds[idx] == targetSec)
                {
                    sum += _buckets[idx];
                }
            }
            float effectiveWindow = (windowSeconds - 1f) + frac;
            if (effectiveWindow < 0.25f) effectiveWindow = 0.25f;
            return sum / effectiveWindow;
        }

        public void CopyRecentBuckets(float now, float[] dest)
        {
            if (dest == null || dest.Length == 0) return;
            int n = dest.Length;
            if (float.IsNaN(now) || float.IsInfinity(now))
            {
                for (int i = 0; i < n; i++) dest[i] = 0f;
                return;
            }
            int currentSec = (int)Math.Floor(now);
            for (int i = 0; i < n; i++)
            {
                int offset = (n - 1) - i;
                if (offset >= BucketCount)
                {
                    dest[i] = 0f;
                    continue;
                }
                int targetSec = currentSec - offset;
                int idx = ModPositive(targetSec, BucketCount);
                dest[i] = _bucketSeconds[idx] == targetSec ? _buckets[idx] : 0f;
            }
        }

        private static int ModPositive(int value, int modulus)
        {
            int r = value % modulus;
            return r < 0 ? r + modulus : r;
        }
    }
}
