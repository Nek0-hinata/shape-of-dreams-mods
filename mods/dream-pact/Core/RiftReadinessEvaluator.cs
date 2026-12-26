using System;
using System.Collections.Generic;

namespace ShapeOfDreamsDreamPact.Core
{
    public sealed class PlayerReadinessItem
    {
        public string PlayerName = string.Empty;
        public bool HasUnspentDustAtWell;
        public int DreamDust;
        public bool HasUnclaimedChaosOrChoice;
        public bool IsShoppingAtMerchant;
    }

    public sealed class RoomReadinessSnapshot
    {
        public int UnpickedHighRarityDrops;
        public readonly List<PlayerReadinessItem> Players = new List<PlayerReadinessItem>();
    }

    public sealed class RiftReadinessDecision
    {
        public bool ShouldInterruptTravel;
        public bool ShouldBroadcastNotice;
        public bool IsSoftGateOverrideActive;
        public string SummaryZh = string.Empty;
        public string SummaryEn = string.Empty;
    }

    /// <summary>
    /// Pure-C# Rift Readiness evaluator + 8s Soft-Gate double-click override FSM.
    /// Zero softlock risk: a second Rift click within overrideSeconds ALWAYS proceeds.
    /// </summary>
    public sealed class RiftReadinessEvaluator
    {
        private double _overrideArmedUntil;
        private double _lastNoticeAt = -100.0;
        private int _lastTargetNode = -999;

        public void Reset()
        {
            _overrideArmedUntil = 0.0;
            _lastNoticeAt = -100.0;
            _lastTargetNode = -999;
        }

        public RiftReadinessDecision Evaluate(
            RoomReadinessSnapshot snapshot,
            RiftReadinessMode mode,
            int targetNodeIndex,
            float softGateOverrideSeconds,
            double nowSeconds)
        {
            RiftReadinessDecision d = new RiftReadinessDecision();
            if (snapshot == null || mode == RiftReadinessMode.Off)
            {
                return d;
            }

            List<string> partsZh = new List<string>();
            List<string> partsEn = new List<string>();

            for (int i = 0; i < snapshot.Players.Count; i++)
            {
                PlayerReadinessItem p = snapshot.Players[i];
                if (p == null) continue;
                List<string> flagsZh = new List<string>();
                List<string> flagsEn = new List<string>();
                if (p.HasUnspentDustAtWell)
                {
                    flagsZh.Add(p.DreamDust.ToString() + "梦尘未用井");
                    flagsEn.Add(p.DreamDust.ToString() + " Dust + Well");
                }
                if (p.HasUnclaimedChaosOrChoice)
                {
                    flagsZh.Add("未领混沌/祭坛");
                    flagsEn.Add("Unclaimed Chaos/Shrine");
                }
                if (p.IsShoppingAtMerchant)
                {
                    flagsZh.Add("正在逛商店");
                    flagsEn.Add("In Shop");
                }
                if (flagsZh.Count > 0)
                {
                    partsZh.Add(p.PlayerName + "(" + string.Join("/", flagsZh.ToArray()) + ")");
                    partsEn.Add(p.PlayerName + " (" + string.Join(", ", flagsEn.ToArray()) + ")");
                }
            }

            if (snapshot.UnpickedHighRarityDrops > 0)
            {
                partsZh.Add("地面" + snapshot.UnpickedHighRarityDrops.ToString() + "件传说/独特物品");
                partsEn.Add(snapshot.UnpickedHighRarityDrops.ToString() + " Legendary/Unique ground drop(s)");
            }

            if (partsZh.Count == 0)
            {
                _overrideArmedUntil = 0.0;
                return d;
            }

            d.SummaryZh = string.Join("，", partsZh.ToArray());
            d.SummaryEn = string.Join(" | ", partsEn.ToArray());

            if (mode == RiftReadinessMode.Advisory)
            {
                if (nowSeconds - _lastNoticeAt >= 4.0)
                {
                    _lastNoticeAt = nowSeconds;
                    d.ShouldBroadcastNotice = true;
                }
                d.ShouldInterruptTravel = false;
                return d;
            }

            // SoftGate mode: 1st click interrupts & arms override window; 2nd click within window proceeds
            if (nowSeconds <= _overrideArmedUntil && targetNodeIndex == _lastTargetNode)
            {
                _overrideArmedUntil = 0.0;
                d.ShouldInterruptTravel = false;
                d.ShouldBroadcastNotice = false;
                d.IsSoftGateOverrideActive = true;
                return d;
            }

            float window = softGateOverrideSeconds < 3.0f ? 3.0f : softGateOverrideSeconds;
            _overrideArmedUntil = nowSeconds + window;
            _lastTargetNode = targetNodeIndex;
            _lastNoticeAt = nowSeconds;
            d.ShouldInterruptTravel = true;
            d.ShouldBroadcastNotice = true;
            return d;
        }
    }
}
