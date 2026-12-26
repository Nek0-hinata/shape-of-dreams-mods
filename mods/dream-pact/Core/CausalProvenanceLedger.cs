using System;
using System.Collections.Generic;
using System.Globalization;

namespace ShapeOfDreamsDreamPact.Core
{
    /// <summary>
    /// Ref-counted server causal transaction ledger for zero-FP quality/level/economy/slot/RPC auditing.
    /// Ensures Maw of Doom +3 jumps, Virtue 360%, Umbra 11,350%, MergeGem, Corrupted Chaos +1 slot,
    /// Continue restores, and Bismuth/Paranoia/Fleche high cast rates NEVER trigger false positives.
    /// </summary>
    public sealed class CausalProvenanceLedger
    {
        private readonly Dictionary<string, int> _scopeDepths = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int[]> _authorizedSlots = new Dictionary<string, int[]>(StringComparer.Ordinal);
        private readonly Dictionary<string, Queue<double>> _rejectedCastTimestamps = new Dictionary<string, Queue<double>>(StringComparer.Ordinal);

        private double _globalSuppressionUntil;

        public void Reset()
        {
            _scopeDepths.Clear();
            _authorizedSlots.Clear();
            _rejectedCastTimestamps.Clear();
            _globalSuppressionUntil = 0.0;
        }

        public void SuppressUntil(double untilSeconds)
        {
            if (untilSeconds > _globalSuppressionUntil)
            {
                _globalSuppressionUntil = untilSeconds;
            }
        }

        public bool IsGloballySuppressed(double nowSeconds)
        {
            return nowSeconds < _globalSuppressionUntil;
        }

        public void EnterScope(string scopeName)
        {
            if (string.IsNullOrEmpty(scopeName)) return;
            int depth;
            _scopeDepths.TryGetValue(scopeName, out depth);
            _scopeDepths[scopeName] = depth + 1;
        }

        public void ExitScope(string scopeName)
        {
            if (string.IsNullOrEmpty(scopeName)) return;
            int depth;
            if (!_scopeDepths.TryGetValue(scopeName, out depth)) return;
            depth--;
            if (depth <= 0) _scopeDepths.Remove(scopeName);
            else _scopeDepths[scopeName] = depth;
        }

        public bool HasAnyActiveScope()
        {
            return _scopeDepths.Count > 0;
        }

        public bool IsInScope(string scopeName)
        {
            int depth;
            return !string.IsNullOrEmpty(scopeName) && _scopeDepths.TryGetValue(scopeName, out depth) && depth > 0;
        }

        public void InitializePlayerSlots(string playerGuid, int[] initialCounts)
        {
            if (string.IsNullOrEmpty(playerGuid)) return;
            int[] arr = new int[] { 3, 3, 3, 3, 0, 0 };
            if (initialCounts != null)
            {
                for (int i = 0; i < 6 && i < initialCounts.Length; i++)
                {
                    int cap = i == (int)PactSkillSlot.Movement ? 0 : SlotAndEssenceValidator.VanillaCorruptedChaosMaxSlots;
                    int val = initialCounts[i];
                    if (val < 0) val = 0;
                    if (val > cap) val = cap;
                    arr[i] = val;
                }
            }
            _authorizedSlots[playerGuid] = arr;
        }

        public void GrantCorruptedChaosSlot(string playerGuid, PactSkillSlot slot)
        {
            if (string.IsNullOrEmpty(playerGuid)) return;
            if (slot == PactSkillSlot.Movement) return;
            int[] arr = GetOrCreateAuthorizedSlots(playerGuid);
            int idx = (int)slot;
            if (idx >= 0 && idx < 6 && arr[idx] < SlotAndEssenceValidator.VanillaCorruptedChaosMaxSlots)
            {
                arr[idx]++;
            }
        }

        public int[] GetOrCreateAuthorizedSlots(string playerGuid)
        {
            int[] arr;
            if (string.IsNullOrEmpty(playerGuid) || !_authorizedSlots.TryGetValue(playerGuid, out arr))
            {
                arr = new int[] { 3, 3, 3, 3, 0, 0 };
                if (!string.IsNullOrEmpty(playerGuid))
                {
                    _authorizedSlots[playerGuid] = arr;
                }
            }
            return arr;
        }

        public AnomalyRecord AuditQualityDelta(
            string playerGuid,
            string playerName,
            string gemTypeName,
            int oldQuality,
            int newQuality,
            double nowSeconds)
        {
            if (newQuality <= oldQuality || IsGloballySuppressed(nowSeconds) || HasAnyActiveScope())
            {
                return null;
            }
            int delta = newQuality - oldQuality;
            if (delta < 25) return null;

            AnomalyRecord r = new AnomalyRecord();
            r.RuleId = "AC-S04";
            r.Tier = EvidenceTier.Tier2CausalMismatch;
            r.PlayerGuid = playerGuid ?? string.Empty;
            r.PlayerName = playerName ?? string.Empty;
            r.SummaryZh = "精粹品质在无服务端升级来源时异常跳升";
            r.SummaryEn = "Essence quality jumped outside any server upgrade/merge transaction";
            r.Detail = string.Format(CultureInfo.InvariantCulture, "{0}: {1}% -> {2}% (+{3}%)", gemTypeName, oldQuality, newQuality, delta);
            r.TimestampSeconds = nowSeconds;
            return r;
        }

        public AnomalyRecord AuditSkillLevelDelta(
            string playerGuid,
            string playerName,
            string skillTypeName,
            int oldLevel,
            int newLevel,
            double nowSeconds)
        {
            if (newLevel <= oldLevel || IsGloballySuppressed(nowSeconds) || HasAnyActiveScope())
            {
                return null;
            }
            int delta = newLevel - oldLevel;
            if (delta < 2) return null;

            AnomalyRecord r = new AnomalyRecord();
            r.RuleId = "AC-S04";
            r.Tier = EvidenceTier.Tier2CausalMismatch;
            r.PlayerGuid = playerGuid ?? string.Empty;
            r.PlayerName = playerName ?? string.Empty;
            r.SummaryZh = "记忆等级在无服务端升级来源时异常跳升";
            r.SummaryEn = "Memory level jumped outside any server upgrade/Maw transaction";
            r.Detail = string.Format(CultureInfo.InvariantCulture, "{0}: Lv.{1} -> Lv.{2} (+{3})", skillTypeName, oldLevel, newLevel, delta);
            r.TimestampSeconds = nowSeconds;
            return r;
        }

        public AnomalyRecord AuditCurrencyJump(
            string playerGuid,
            string playerName,
            string currencyLabel,
            int oldAmount,
            int newAmount,
            double nowSeconds)
        {
            if (newAmount <= oldAmount || IsGloballySuppressed(nowSeconds) || HasAnyActiveScope())
            {
                return null;
            }
            int delta = newAmount - oldAmount;
            int threshold = currencyLabel == "Platinum" ? 5 : 2500;
            if (delta < threshold) return null;

            AnomalyRecord r = new AnomalyRecord();
            r.RuleId = "AC-E04";
            r.Tier = EvidenceTier.Tier2CausalMismatch;
            r.PlayerGuid = playerGuid ?? string.Empty;
            r.PlayerName = playerName ?? string.Empty;
            r.SummaryZh = "货币在无服务端入账来源时异常激增";
            r.SummaryEn = "Currency increased outside server earn/trade transaction";
            r.Detail = string.Format(CultureInfo.InvariantCulture, "{0}: {1} -> {2} (+{3})", currencyLabel, oldAmount, newAmount, delta);
            r.TimestampSeconds = nowSeconds;
            return r;
        }

        public static AnomalyRecord ValidateGiveCurrencyRpc(
            string senderGuid,
            string senderName,
            int senderGold,
            int senderDust,
            int goldAmount,
            int dustAmount,
            string targetGuid,
            double nowSeconds)
        {
            bool invalid = goldAmount < 0
                || dustAmount < 0
                || (goldAmount == 0 && dustAmount == 0)
                || goldAmount > senderGold
                || dustAmount > senderDust
                || string.IsNullOrEmpty(targetGuid)
                || string.Equals(senderGuid, targetGuid, StringComparison.Ordinal);

            if (!invalid) return null;

            AnomalyRecord r = new AnomalyRecord();
            r.RuleId = "AC-E04";
            r.Tier = EvidenceTier.Tier1Deterministic;
            r.PlayerGuid = senderGuid ?? string.Empty;
            r.PlayerName = senderName ?? string.Empty;
            r.SummaryZh = "非法货币赠送协议参数（负数/超额/自赠）";
            r.SummaryEn = "Malformed CmdGiveCurrency RPC (negative, over-balance, or self-target)";
            r.Detail = string.Format(CultureInfo.InvariantCulture, "gold={0}/{1} dust={2}/{3}", goldAmount, senderGold, dustAmount, senderDust);
            r.TimestampSeconds = nowSeconds;
            return r;
        }

        public static AnomalyRecord ValidateCastRpc(
            string senderGuid,
            string senderName,
            bool triggerOwnedBySender,
            int configIndex,
            int configCount,
            bool requestedSkipRangeCheck,
            bool triggerAllowsIgnoreRange,
            double nowSeconds)
        {
            if (!triggerOwnedBySender)
            {
                return MakeRpc("AC-E06", senderGuid, senderName, nowSeconds,
                    "尝试施放非本人所属的技能触发器",
                    "Attempted CmdCast on trigger not owned by sender",
                    "triggerOwnedBySender=false");
            }
            if (configCount > 0 && (configIndex < 0 || configIndex >= configCount))
            {
                return MakeRpc("AC-E06", senderGuid, senderName, nowSeconds,
                    "施法配置索引越界",
                    "CmdCast configIndex out of bounds",
                    string.Format(CultureInfo.InvariantCulture, "configIndex={0} count={1}", configIndex, configCount));
            }
            if (requestedSkipRangeCheck && !triggerAllowsIgnoreRange)
            {
                return MakeRpc("AC-E06", senderGuid, senderName, nowSeconds,
                    "客机伪造无视施法距离标记",
                    "Client forged skipRangeCheck=true on CmdCast",
                    "skipRangeCheck=true");
            }
            return null;
        }

        public static AnomalyRecord ValidateInteractRangeRpc(
            string senderGuid,
            string senderName,
            float horizontalDistance,
            float focusDistance,
            double nowSeconds)
        {
            float maxAllowed = Math.Max(3f, focusDistance) + 6.0f;
            if (horizontalDistance <= maxAllowed) return null;

            return MakeRpc("AC-E06", senderGuid, senderName, nowSeconds,
                "跨图远距离非法交互请求",
                "Out-of-range CmdInteract RPC (possible reach/teleport exploit)",
                string.Format(CultureInfo.InvariantCulture, "dist={0:0.#}m max={1:0.#}m", horizontalDistance, maxAllowed));
        }

        public AnomalyRecord RecordCooldownRejectedCast(string playerGuid, string playerName, double nowSeconds)
        {
            if (string.IsNullOrEmpty(playerGuid)) return null;
            Queue<double> q;
            if (!_rejectedCastTimestamps.TryGetValue(playerGuid, out q))
            {
                q = new Queue<double>();
                _rejectedCastTimestamps[playerGuid] = q;
            }
            q.Enqueue(nowSeconds);
            while (q.Count > 0 && nowSeconds - q.Peek() > 1.0)
            {
                q.Dequeue();
            }
            if (q.Count <= 30) return null;

            AnomalyRecord r = new AnomalyRecord();
            r.RuleId = "AC-E06";
            r.Tier = EvidenceTier.Tier3HeuristicAdvisory;
            r.PlayerGuid = playerGuid;
            r.PlayerName = playerName ?? string.Empty;
            r.SummaryZh = "检测到异常高频冷却拒绝施法洪泛（参考）";
            r.SummaryEn = "Sustained >30/s cooldown-rejected CmdCast flood (advisory)";
            r.Detail = "rejectedPerSec=" + q.Count.ToString(CultureInfo.InvariantCulture);
            r.TimestampSeconds = nowSeconds;
            return r;
        }

        public static AnomalyRecord ValidatePositionStep(
            PlayerAuditState state,
            float horizontalDeltaMeters,
            float dtSeconds,
            float currentMaxAgentSpeed,
            bool isDisplacingOrDashingOrTeleported,
            double nowSeconds)
        {
            if (state == null || isDisplacingOrDashingOrTeleported || dtSeconds <= 0.001f)
            {
                if (state != null) state.ConsecutivePositionWarps = 0;
                return null;
            }
            float allowed = Math.Max(5f, currentMaxAgentSpeed) * dtSeconds * 2.5f + 8.0f;
            if (horizontalDeltaMeters > allowed)
            {
                state.ConsecutivePositionWarps++;
                if (state.ConsecutivePositionWarps >= 3)
                {
                    AnomalyRecord r = new AnomalyRecord();
                    r.RuleId = "AC-E06";
                    r.Tier = EvidenceTier.Tier3HeuristicAdvisory;
                    r.PlayerGuid = state.PlayerGuid ?? string.Empty;
                    r.PlayerName = state.PlayerName ?? string.Empty;
                    r.SummaryZh = "检测到持续非位移瞬移/加速异常（参考）";
                    r.SummaryEn = "Sustained non-displacement position warp/speed anomaly (advisory)";
                    r.Detail = string.Format(CultureInfo.InvariantCulture, "delta={0:0.#}m allowed={1:0.#}m", horizontalDeltaMeters, allowed);
                    r.TimestampSeconds = nowSeconds;
                    return r;
                }
            }
            else
            {
                state.ConsecutivePositionWarps = 0;
            }
            return null;
        }

        public static AnomalyRecord RecordZeroDamageOnUnshieldedHit(
            PlayerAuditState state,
            float incomingDamage,
            float healthBefore,
            float healthAfter,
            bool hasLegitProtection,
            double nowSeconds)
        {
            if (state == null || hasLegitProtection || incomingDamage <= 1f)
            {
                if (state != null) state.ConsecutiveZeroDamageHits = 0;
                return null;
            }
            if (healthAfter >= healthBefore - 0.1f)
            {
                state.ConsecutiveZeroDamageHits++;
                if (state.ConsecutiveZeroDamageHits >= 3)
                {
                    AnomalyRecord r = new AnomalyRecord();
                    r.RuleId = "AC-E05";
                    r.Tier = EvidenceTier.Tier2CausalMismatch;
                    r.PlayerGuid = state.PlayerGuid ?? string.Empty;
                    r.PlayerName = state.PlayerName ?? string.Empty;
                    r.SummaryZh = "无护盾与无敌保护时连续受击未掉血";
                    r.SummaryEn = "Zero health loss across 3 consecutive unshielded/unprotected hits";
                    r.Detail = string.Format(CultureInfo.InvariantCulture, "dmg={0:0.#} hp={1:0.#}->{2:0.#}", incomingDamage, healthBefore, healthAfter);
                    r.TimestampSeconds = nowSeconds;
                    return r;
                }
            }
            else
            {
                state.ConsecutiveZeroDamageHits = 0;
            }
            return null;
        }

        private static AnomalyRecord MakeRpc(
            string ruleId, string guid, string name, double now, string zh, string en, string detail)
        {
            AnomalyRecord r = new AnomalyRecord();
            r.RuleId = ruleId;
            r.Tier = EvidenceTier.Tier1Deterministic;
            r.PlayerGuid = guid ?? string.Empty;
            r.PlayerName = name ?? string.Empty;
            r.SummaryZh = zh;
            r.SummaryEn = en;
            r.Detail = detail ?? string.Empty;
            r.TimestampSeconds = now;
            return r;
        }
    }
}
