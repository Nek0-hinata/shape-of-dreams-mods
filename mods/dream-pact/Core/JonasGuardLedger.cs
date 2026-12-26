using System;
using System.Collections.Generic;

namespace ShapeOfDreamsDreamPact.Core
{
    public enum JonasHitDecision
    {
        AllowDamage = 0,
        BlockSilent = 1,
        BlockAndWarnChat = 2
    }

    /// <summary>
    /// Pure-C# Jonas Shopkeeper Anti-Grief state machine.
    /// Protects against accidental Bismuth/Nachia/AoE hits via 3s grace shield while preserving
    /// intentional solo/consensual Darkest Urge achievement unlocks.
    /// </summary>
    public sealed class JonasGuardLedger
    {
        public const double WarnCooldownSeconds = 6.0;

        private sealed class JonasState
        {
            public double GraceUntil;
            public bool GraceActivated;
            public bool UnlockedByVote;
            public double LastWarnAt = -100.0;
        }

        private readonly Dictionary<uint, JonasState> _states = new Dictionary<uint, JonasState>();
        private bool _roomUnlocked;

        public void Clear()
        {
            _states.Clear();
            _roomUnlocked = false;
        }

        public void UnlockMerchantByVote(uint jonasNetId)
        {
            if (jonasNetId == 0) return;
            JonasState st = GetOrCreate(jonasNetId);
            st.UnlockedByVote = true;
        }

        public void UnlockAllForRoom()
        {
            _roomUnlocked = true;
            foreach (KeyValuePair<uint, JonasState> kv in _states)
            {
                kv.Value.UnlockedByVote = true;
            }
        }

        public JonasHitDecision EvaluateHit(
            uint jonasNetId,
            bool attackerIsHost,
            JonasGuardMode mode,
            float graceShieldSeconds,
            double nowSeconds)
        {
            if (jonasNetId == 0 || mode == JonasGuardMode.Off || _roomUnlocked)
            {
                return JonasHitDecision.AllowDamage;
            }

            JonasState st = GetOrCreate(jonasNetId);
            if (st.UnlockedByVote)
            {
                return JonasHitDecision.AllowDamage;
            }

            if (mode == JonasGuardMode.StrictInvulnerable)
            {
                return ShouldWarn(st, nowSeconds) ? JonasHitDecision.BlockAndWarnChat : JonasHitDecision.BlockSilent;
            }

            if (mode == JonasGuardMode.ChatVoteUnlock)
            {
                return ShouldWarn(st, nowSeconds) ? JonasHitDecision.BlockAndWarnChat : JonasHitDecision.BlockSilent;
            }

            // WarnAndGrace mode:
            // First hit activates a 3s grace shield blocking stray AoE / Bismuth / summon hits and warns chat.
            // After grace expires, intentional follow-up attacks by Host (or sustained deliberate attacks) pass through.
            if (!st.GraceActivated)
            {
                st.GraceActivated = true;
                float sec = graceShieldSeconds < 1.0f ? 1.0f : graceShieldSeconds;
                st.GraceUntil = nowSeconds + sec;
                st.LastWarnAt = nowSeconds;
                return JonasHitDecision.BlockAndWarnChat;
            }

            if (nowSeconds < st.GraceUntil)
            {
                return JonasHitDecision.BlockSilent;
            }

            // Grace expired: deliberate attack allowed (host or sustained follow-up)
            return JonasHitDecision.AllowDamage;
        }

        private JonasState GetOrCreate(uint netId)
        {
            JonasState st;
            if (!_states.TryGetValue(netId, out st))
            {
                st = new JonasState();
                _states[netId] = st;
            }
            return st;
        }

        private static bool ShouldWarn(JonasState st, double nowSeconds)
        {
            if (nowSeconds - st.LastWarnAt >= WarnCooldownSeconds)
            {
                st.LastWarnAt = nowSeconds;
                return true;
            }
            return false;
        }
    }
}
