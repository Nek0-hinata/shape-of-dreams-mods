using System;

namespace ShapeOfDreamsDreamSight.Core
{
    public enum PerfPressureTier
    {
        T0Normal = 0,
        T1Trim = 1,
        T2Aggressive = 2,
        T3Emergency = 3
    }

    public struct PerfBudgetSnapshot
    {
        public PerfPressureTier Tier;
        public float Pressure01;
        public float EmaFps;
        public float InstantFps;
        public float NonEnemyMaxParticlesRatio;
        public int NonEnemyPointLightCap;
        public int NonEnemyBurstFxPerFrameCap;
        public float DamageNumberCapRatio;
        public bool SuppressNonEnemyGibs;
        public bool SuppressAllyMeshTrails;
        public bool SuppressAllNonEnemyMeshTrails;
        public bool SuppressExtraElementalEmitters;
    }

    /// <summary>
    /// Pure-C# unscaled-dt EMA monitor with asymmetric hysteresis (fast attack, smooth recovery).
    /// Permanently exempts Enemy danger telegraphs and Protected VFX at every tier.
    /// </summary>
    public sealed class AdaptivePerfBudgeter
    {
        private const float AttackAlpha = 0.08f;
        private const float RecoveryAlpha = 0.025f;
        private const float WarmupSecondsAfterTransition = 1.5f;
        private const float MinHoldSecondsBeforeStepDown = 2.5f;
        private const float HysteresisFpsHeadroom = 6.0f;

        private float _emaDt;
        private float _instantDt;
        private bool _initialized;
        private PerfPressureTier _tier;
        private float _lastEscalationTime;
        private float _warmupUntilTime;
        private int _frameCounter;
        private int _nonEnemyBurstCountThisFrame;

        public AdaptivePerfBudgeter()
        {
            Reset(0f, 60);
        }

        public PerfPressureTier CurrentTier
        {
            get { return _tier; }
        }

        public float EmaFps
        {
            get { return _emaDt > 0.0001f ? (1f / _emaDt) : 60f; }
        }

        public float InstantFps
        {
            get { return _instantDt > 0.0001f ? (1f / _instantDt) : 60f; }
        }

        public void Reset(float unscaledTime, int targetFps)
        {
            int safeTarget = targetFps < 30 ? 60 : targetFps;
            _emaDt = 1f / safeTarget;
            _instantDt = _emaDt;
            _initialized = false;
            _tier = PerfPressureTier.T0Normal;
            _lastEscalationTime = unscaledTime;
            _warmupUntilTime = unscaledTime + WarmupSecondsAfterTransition;
            _nonEnemyBurstCountThisFrame = 0;
        }

        public void NotifyRoomTransition(float unscaledTime)
        {
            _warmupUntilTime = unscaledTime + WarmupSecondsAfterTransition;
            _nonEnemyBurstCountThisFrame = 0;
        }

        public PerfBudgetSnapshot SampleFrame(
            float unscaledDeltaTime,
            float unscaledTime,
            bool isPausedOrInTransition,
            DreamSightConfig config)
        {
            _frameCounter++;
            _nonEnemyBurstCountThisFrame = 0;

            int targetFps = config == null ? 60 : config.TargetFps;
            if (targetFps < 30) targetFps = 30;
            bool enabled = config != null && config.EnableAdaptivePerfBudgeter;

            float dt = unscaledDeltaTime;
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0.001f) dt = 0.001f;
            if (dt > 0.25f) dt = 0.25f;
            _instantDt = dt;

            if (!enabled)
            {
                _tier = PerfPressureTier.T0Normal;
                return BuildSnapshot(config);
            }

            if (isPausedOrInTransition || unscaledTime < _warmupUntilTime)
            {
                return BuildSnapshot(config);
            }

            if (!_initialized)
            {
                _emaDt = dt;
                _initialized = true;
            }
            else
            {
                float alpha = dt > _emaDt ? AttackAlpha : RecoveryAlpha;
                _emaDt = _emaDt + alpha * (dt - _emaDt);
            }

            float fps = EmaFps;
            PerfPressureTier desired = EvaluateDesiredTier(fps, targetFps, _tier);

            if (desired > _tier)
            {
                _tier = desired;
                _lastEscalationTime = unscaledTime;
            }
            else if (desired < _tier)
            {
                if (unscaledTime - _lastEscalationTime >= MinHoldSecondsBeforeStepDown)
                {
                    // Step down one tier at a time to prevent oscillation.
                    _tier = (PerfPressureTier)((int)_tier - 1);
                    _lastEscalationTime = unscaledTime;
                }
            }

            return BuildSnapshot(config);
        }

        public bool AllowOneShotBurst(VfxChannel channel, bool isTelegraph, DreamSightConfig config)
        {
            // Hard invariant: NEVER suppress Enemy, Protected, or any Telegraph!
            if (isTelegraph || channel == VfxChannel.Enemy || channel == VfxChannel.Protected)
            {
                return true;
            }

            PerfBudgetSnapshot snap = BuildSnapshot(config);
            if (snap.NonEnemyBurstFxPerFrameCap <= 0) return true;
            if (_nonEnemyBurstCountThisFrame >= snap.NonEnemyBurstFxPerFrameCap)
            {
                return false;
            }
            _nonEnemyBurstCountThisFrame++;
            return true;
        }

        public int ComputeEffectiveMaxParticles(int originalMaxParticles, VfxChannel channel, bool isTelegraph, DreamSightConfig config)
        {
            if (originalMaxParticles <= 0) return originalMaxParticles;
            if (isTelegraph || channel == VfxChannel.Enemy || channel == VfxChannel.Protected)
            {
                return originalMaxParticles;
            }

            PerfBudgetSnapshot snap = BuildSnapshot(config);
            if (snap.NonEnemyMaxParticlesRatio >= 0.999f)
            {
                return originalMaxParticles;
            }

            int scaled = (int)Math.Round(originalMaxParticles * snap.NonEnemyMaxParticlesRatio);
            int floor = originalMaxParticles < 4 ? originalMaxParticles : 4;
            return scaled < floor ? floor : scaled;
        }

        public PerfBudgetSnapshot BuildSnapshot(DreamSightConfig config)
        {
            PerfBudgetSnapshot s = new PerfBudgetSnapshot();
            s.Tier = _tier;
            s.EmaFps = EmaFps;
            s.InstantFps = InstantFps;

            int cfgLightCap = config == null ? 12 : config.MaxNonEnemyPointLights;
            bool trimGibs = config == null || config.TrimFxGibsUnderPressure;
            bool trimTrails = config == null || config.TrimFxMeshTrailsUnderPressure;
            bool trimElem = config == null || config.TrimExtraElementalEmitters;
            bool forceGibs = config != null && config.ForceDisableGibs;
            bool forceTrails = config != null && config.ForceDisableMeshTrails;
            bool forceElem = config != null && config.ForceDisableExtraElemental;

            switch (_tier)
            {
                case PerfPressureTier.T1Trim:
                    s.Pressure01 = 0.35f;
                    s.NonEnemyMaxParticlesRatio = 0.60f;
                    s.NonEnemyPointLightCap = Math.Min(cfgLightCap, 8);
                    s.NonEnemyBurstFxPerFrameCap = 0; // Unlimited at T1
                    s.DamageNumberCapRatio = 0.85f;
                    s.SuppressNonEnemyGibs = forceGibs;
                    s.SuppressAllyMeshTrails = forceTrails || trimTrails;
                    s.SuppressAllNonEnemyMeshTrails = forceTrails;
                    s.SuppressExtraElementalEmitters = forceElem || trimElem;
                    break;

                case PerfPressureTier.T2Aggressive:
                    s.Pressure01 = 0.70f;
                    s.NonEnemyMaxParticlesRatio = 0.30f;
                    s.NonEnemyPointLightCap = Math.Min(cfgLightCap, 2);
                    s.NonEnemyBurstFxPerFrameCap = 8;
                    s.DamageNumberCapRatio = 0.65f;
                    s.SuppressNonEnemyGibs = forceGibs || trimGibs;
                    s.SuppressAllyMeshTrails = forceTrails || trimTrails;
                    s.SuppressAllNonEnemyMeshTrails = forceTrails;
                    s.SuppressExtraElementalEmitters = forceElem || trimElem;
                    break;

                case PerfPressureTier.T3Emergency:
                    s.Pressure01 = 1.00f;
                    s.NonEnemyMaxParticlesRatio = 0.12f;
                    s.NonEnemyPointLightCap = 0;
                    s.NonEnemyBurstFxPerFrameCap = 4;
                    s.DamageNumberCapRatio = 0.40f;
                    s.SuppressNonEnemyGibs = forceGibs || trimGibs;
                    s.SuppressAllyMeshTrails = forceTrails || trimTrails;
                    s.SuppressAllNonEnemyMeshTrails = forceTrails || trimTrails;
                    s.SuppressExtraElementalEmitters = forceElem || trimElem;
                    break;

                default:
                    s.Pressure01 = 0.00f;
                    s.NonEnemyMaxParticlesRatio = 1.00f;
                    s.NonEnemyPointLightCap = cfgLightCap;
                    s.NonEnemyBurstFxPerFrameCap = 0;
                    s.DamageNumberCapRatio = 1.00f;
                    s.SuppressNonEnemyGibs = forceGibs;
                    s.SuppressAllyMeshTrails = forceTrails;
                    s.SuppressAllNonEnemyMeshTrails = forceTrails;
                    s.SuppressExtraElementalEmitters = forceElem;
                    break;
            }

            return s;
        }

        private static PerfPressureTier EvaluateDesiredTier(float fps, int targetFps, PerfPressureTier current)
        {
            float t1Enter = targetFps * 0.88f;
            float t2Enter = targetFps * 0.72f;
            float t3Enter = targetFps * 0.55f;

            float t1Exit = Math.Min(targetFps * 0.94f, t1Enter + HysteresisFpsHeadroom);
            float t2Exit = Math.Min(targetFps * 0.82f, t2Enter + HysteresisFpsHeadroom);
            float t3Exit = Math.Min(targetFps * 0.66f, t3Enter + HysteresisFpsHeadroom);

            if (fps < t3Enter) return PerfPressureTier.T3Emergency;
            if (fps < t2Enter) return current == PerfPressureTier.T3Emergency && fps < t3Exit ? PerfPressureTier.T3Emergency : PerfPressureTier.T2Aggressive;
            if (fps < t1Enter) return current >= PerfPressureTier.T2Aggressive && fps < t2Exit ? PerfPressureTier.T2Aggressive : PerfPressureTier.T1Trim;

            if (current == PerfPressureTier.T3Emergency && fps < t3Exit) return PerfPressureTier.T3Emergency;
            if (current >= PerfPressureTier.T2Aggressive && fps < t2Exit) return PerfPressureTier.T2Aggressive;
            if (current >= PerfPressureTier.T1Trim && fps < t1Exit) return PerfPressureTier.T1Trim;
            return PerfPressureTier.T0Normal;
        }
    }
}
