using System;

namespace ShapeOfDreamsDreamSight.Core
{
    public enum OspState
    {
        Armed = 0,
        BelowThreshold = 1,
        ActiveGrace = 2,
        SpentThisRoom = 3,
        BlockedByCurse = 4,
        UnknownUntilRift = 5
    }

    public struct OspSampleInput
    {
        public float UnscaledTime;
        public float GameTime;
        public float NormalizedHealth;
        public bool IsAlive;

        // Authoritative Host/Solo fields read from Se_HeroOneShotProtection (when available)
        public bool HasAuthoritativeServerState;
        public float ActiveHpRatio;
        public float ProtectionDuration;
        public bool ServerCanBeProtected;
        public float ServerProtectionExpirationTime;
        public int ServerDisableProtectionCounter;

        // Client-observable status signals (available on both Host & Cross-Play Clients)
        public bool HasBlockingCurse;
        public string BlockingCurseName;
        public bool HasProtectedOrInvulnEffect;
        public bool HasDeathInterruptLifeline;
        public bool IsOblivionSilenced;
    }

    public struct OspSnapshot
    {
        public OspState State;
        public float ActiveHpRatio;
        public float ProtectionDurationSeconds;
        public float GraceRemainingSeconds;
        public float HpDeficitToArmRatio;
        public string BlockingCurseName;
        public bool HasDeathInterruptLifeline;
        public bool LifelineSuppressedByOblivion;
        public bool JustTriggeredGrace;
        public bool JustBecameBlocked;
    }

    /// <summary>
    /// Dual-Source One-Shot Protection state machine matching Shape of Dreams v1.1-v1.4.2 rules:
    /// - >= 80% HP arms OSP; heavy hit clamps HP at ~15% for 0.70s once per room, recharges on Rift.
    /// - Host/Solo reads Se_HeroOneShotProtection directly; non-host Clients use deterministic
    ///   0.30s HP ring-buffer + room-reset + Fragility/FragmentedBeing curse detection.
    /// </summary>
    public sealed class OspStateTracker
    {
        private struct HpSample
        {
            public float Time;
            public float Ratio;
        }

        private const int RingSize = 12;
        private const float DefaultActiveHpRatio = 0.80f;
        private const float DefaultProtectionDuration = 0.70f;
        private const float TriggerLookbackSeconds = 0.28f;
        private const float FloorBandMin = 0.12f;
        private const float FloorBandMax = 0.185f;
        private const float MinSingleBurstDrop = 0.55f;

        private readonly HpSample[] _ring = new HpSample[RingSize];
        private int _ringHead;
        private int _ringCount;

        private bool _clientChargeKnown = true;
        private bool _clientChargeAvailable = true;
        private float _clientGraceUntil = -1f;
        private OspState _lastState = OspState.Armed;

        public void ResetForNewRoom(bool joinedMidRoomUnknown)
        {
            _ringHead = 0;
            _ringCount = 0;
            _clientGraceUntil = -1f;
            _clientChargeKnown = !joinedMidRoomUnknown;
            _clientChargeAvailable = !joinedMidRoomUnknown;
            _lastState = joinedMidRoomUnknown ? OspState.UnknownUntilRift : OspState.Armed;
        }

        public void NotifyHeroRevived()
        {
            _ringHead = 0;
            _ringCount = 0;
            _clientGraceUntil = -1f;
            _clientChargeKnown = true;
            _clientChargeAvailable = true;
        }

        public OspSnapshot Update(OspSampleInput input)
        {
            float threshold = input.ActiveHpRatio > 0.05f ? input.ActiveHpRatio : DefaultActiveHpRatio;
            float duration = input.ProtectionDuration > 0.05f ? input.ProtectionDuration : DefaultProtectionDuration;

            OspSnapshot snap = new OspSnapshot();
            snap.ActiveHpRatio = threshold;
            snap.ProtectionDurationSeconds = duration;
            snap.BlockingCurseName = input.BlockingCurseName ?? string.Empty;
            snap.HasDeathInterruptLifeline = input.HasDeathInterruptLifeline;
            snap.LifelineSuppressedByOblivion = input.HasDeathInterruptLifeline && input.IsOblivionSilenced;

            if (!input.IsAlive)
            {
                snap.State = OspState.SpentThisRoom;
                _lastState = snap.State;
                return snap;
            }

            if (input.HasAuthoritativeServerState)
            {
                if (input.ServerDisableProtectionCounter > 0 || input.HasBlockingCurse)
                {
                    snap.State = OspState.BlockedByCurse;
                }
                else if (input.GameTime < input.ServerProtectionExpirationTime)
                {
                    snap.State = OspState.ActiveGrace;
                    snap.GraceRemainingSeconds = Math.Max(0f, input.ServerProtectionExpirationTime - input.GameTime);
                }
                else if (!input.ServerCanBeProtected)
                {
                    snap.State = OspState.SpentThisRoom;
                }
                else if (input.NormalizedHealth >= threshold)
                {
                    snap.State = OspState.Armed;
                }
                else
                {
                    snap.State = OspState.BelowThreshold;
                    snap.HpDeficitToArmRatio = Math.Max(0f, threshold - input.NormalizedHealth);
                }
            }
            else
            {
                snap = EvaluateClientState(input, snap, threshold, duration);
            }

            snap.JustTriggeredGrace = (snap.State == OspState.ActiveGrace && _lastState != OspState.ActiveGrace);
            snap.JustBecameBlocked = (snap.State == OspState.BlockedByCurse && _lastState != OspState.BlockedByCurse);
            _lastState = snap.State;
            return snap;
        }

        private OspSnapshot EvaluateClientState(OspSampleInput input, OspSnapshot snap, float threshold, float duration)
        {
            float maxRecentHp = GetMaxHpWithin(input.UnscaledTime, TriggerLookbackSeconds);
            PushSample(input.UnscaledTime, input.NormalizedHealth);

            if (input.HasBlockingCurse)
            {
                snap.State = OspState.BlockedByCurse;
                return snap;
            }

            // Detect client-side OSP trigger: hero was >= threshold within 0.28s and dropped sharply onto the 15% floor
            if (_clientChargeKnown && _clientChargeAvailable && _clientGraceUntil < input.UnscaledTime)
            {
                bool wasAboveThreshold = maxRecentHp >= threshold - 0.005f;
                bool landedOnOspFloor = input.NormalizedHealth >= FloorBandMin && input.NormalizedHealth <= FloorBandMax;
                bool sharpDrop = (maxRecentHp - input.NormalizedHealth) >= MinSingleBurstDrop;
                if (wasAboveThreshold && landedOnOspFloor && (sharpDrop || input.HasProtectedOrInvulnEffect))
                {
                    _clientChargeAvailable = false;
                    _clientGraceUntil = input.UnscaledTime + duration;
                }
            }

            if (input.UnscaledTime < _clientGraceUntil)
            {
                snap.State = OspState.ActiveGrace;
                snap.GraceRemainingSeconds = Math.Max(0f, _clientGraceUntil - input.UnscaledTime);
                return snap;
            }

            if (!_clientChargeKnown)
            {
                snap.State = OspState.UnknownUntilRift;
                return snap;
            }

            if (!_clientChargeAvailable)
            {
                snap.State = OspState.SpentThisRoom;
                return snap;
            }

            if (input.NormalizedHealth >= threshold)
            {
                snap.State = OspState.Armed;
            }
            else
            {
                snap.State = OspState.BelowThreshold;
                snap.HpDeficitToArmRatio = Math.Max(0f, threshold - input.NormalizedHealth);
            }

            return snap;
        }

        private void PushSample(float time, float ratio)
        {
            _ring[_ringHead].Time = time;
            _ring[_ringHead].Ratio = ratio;
            _ringHead = (_ringHead + 1) % RingSize;
            if (_ringCount < RingSize) _ringCount++;
        }

        private float GetMaxHpWithin(float now, float lookbackSeconds)
        {
            float best = 0f;
            for (int i = 0; i < _ringCount; i++)
            {
                HpSample s = _ring[i];
                if (now - s.Time <= lookbackSeconds && s.Ratio > best)
                {
                    best = s.Ratio;
                }
            }
            return best;
        }
    }
}
