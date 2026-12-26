using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ShapeOfDreamsDreamPact.Core
{
    /// <summary>
    /// Pure-C# Anti-Cheat Policy Grader, Host Mod Compatibility Analyzer, Strike Tracker,
    /// Broadcast Deduplicator & Forensic Report Formatter (AC-M01..AC-M03).
    /// Guarantees Tier 3 NEVER triggers Sanitize/Kick and Tier 2 NEVER triggers silent Auto-Kick.
    /// </summary>
    public sealed class AntiCheatPolicyEngine
    {
        public const double BroadcastCooldownPerPlayerSeconds = 10.0;

        private static readonly HashSet<string> SafeQolModIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "com.yemengqi.shapeofdreams.dreampact",
            "com.yemengqi.shapeofdreams.skillcontrol",
            "com.yemengqi.shapeofdreams.savemanager",
            "com.yemengqi.shapeofdreams.dreamsight",
            "com.yemengqi.shapeofdreams.starchart",
            "com.benji.serversidebugfixes"
        };

        private static readonly string[] KnownModCustomDataPrefixes = new string[]
        {
            "DewGemSlotCount::",
            "ControlledMerge::",
            "DewLucidDreamExpansion::",
            "DewMoreChaosChoices::",
            "MoreGemSlots::",
            "DewLimboConfinedAbolish::"
        };

        private readonly Dictionary<string, PlayerAuditState> _players = new Dictionary<string, PlayerAuditState>(StringComparer.Ordinal);
        private readonly Dictionary<string, double> _lastBroadcastByPlayer = new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly HashSet<string> _broadcastedDedupKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _countedTier1StrikeKeys = new HashSet<string>(StringComparer.Ordinal);

        public HostModCompatibilityProfile Compat { get; private set; }
        public bool IsStealthModdedLobby { get; private set; }
        public string StealthModEvidence { get; private set; }

        public AntiCheatPolicyEngine()
        {
            Compat = new HostModCompatibilityProfile();
            StealthModEvidence = string.Empty;
        }

        public void Reset()
        {
            _players.Clear();
            _lastBroadcastByPlayer.Clear();
            _broadcastedDedupKeys.Clear();
            _countedTier1StrikeKeys.Clear();
            IsStealthModdedLobby = false;
            StealthModEvidence = string.Empty;
        }

        public HostModCompatibilityProfile BuildHostCompatibility(
            bool isLobbyDeclaredModded,
            IList<string> activeGameplayModIds,
            IList<string> customDataKeys,
            bool isCheatConsoleEnabled)
        {
            HostModCompatibilityProfile profile = new HostModCompatibilityProfile();
            profile.IsLobbyDeclaredModded = isLobbyDeclaredModded;

            if (activeGameplayModIds != null)
            {
                for (int i = 0; i < activeGameplayModIds.Count; i++)
                {
                    string id = activeGameplayModIds[i];
                    if (string.IsNullOrEmpty(id)) continue;
                    if (SafeQolModIds.Contains(id)) continue;
                    if (id.IndexOf("ServerSideBugFixes", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    profile.DetectedGameplayModIds.Add(id);

                    if (id.IndexOf("GemSlotCount", StringComparison.OrdinalIgnoreCase) >= 0
                        || id.IndexOf("MoreGemSlots", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        profile.RelaxGemSlotLimits = true;
                    }
                    else if (id.IndexOf("ControlledMerge", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        profile.RelaxDuplicateEssences = true;
                    }
                    else if (id.IndexOf("LimboConfinedAbolish", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        profile.RelaxLimboDejavu = true;
                    }
                    else if (id.IndexOf("Hero", StringComparison.OrdinalIgnoreCase) >= 0
                        || id.IndexOf("IdentityChange", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        profile.RelaxHeroAndStarPool = true;
                    }
                    else
                    {
                        profile.HasUnknownGameplayMods = true;
                    }
                }
            }

            if (customDataKeys != null)
            {
                for (int i = 0; i < customDataKeys.Count; i++)
                {
                    string key = customDataKeys[i];
                    if (string.IsNullOrEmpty(key)) continue;
                    for (int p = 0; p < KnownModCustomDataPrefixes.Length; p++)
                    {
                        if (key.StartsWith(KnownModCustomDataPrefixes[p], StringComparison.OrdinalIgnoreCase))
                        {
                            profile.DetectedCustomDataModKeys.Add(key);
                            if (isLobbyDeclaredModded)
                            {
                                if (key.StartsWith("DewGemSlotCount::", StringComparison.OrdinalIgnoreCase)
                                    || key.StartsWith("MoreGemSlots::", StringComparison.OrdinalIgnoreCase))
                                {
                                    profile.RelaxGemSlotLimits = true;
                                }
                                else if (key.StartsWith("ControlledMerge::", StringComparison.OrdinalIgnoreCase))
                                {
                                    profile.RelaxDuplicateEssences = true;
                                }
                            }
                            break;
                        }
                    }
                }
            }

            Compat = profile;

            // AC-M01: Stealth-modded lobby check (un-badged vanilla lobby carrying gameplay mod keys or cheat console)
            if (!isLobbyDeclaredModded && (profile.DetectedCustomDataModKeys.Count > 0 || isCheatConsoleEnabled))
            {
                IsStealthModdedLobby = true;
                List<string> ev = new List<string>();
                if (isCheatConsoleEnabled) ev.Add("ConsoleManager.isCheatEnabled=true");
                for (int i = 0; i < profile.DetectedCustomDataModKeys.Count && i < 3; i++)
                {
                    ev.Add(profile.DetectedCustomDataModKeys[i]);
                }
                StealthModEvidence = string.Join(", ", ev.ToArray());
            }
            else
            {
                IsStealthModdedLobby = false;
                StealthModEvidence = string.Empty;
            }

            return profile;
        }

        public PlayerAuditState GetOrCreatePlayer(string playerGuid, string playerName, string heroTypeName, bool isHost, bool isLocal)
        {
            if (string.IsNullOrEmpty(playerGuid)) playerGuid = "unknown";
            PlayerAuditState st;
            if (!_players.TryGetValue(playerGuid, out st))
            {
                st = new PlayerAuditState();
                st.PlayerGuid = playerGuid;
                _players[playerGuid] = st;
            }
            if (!string.IsNullOrEmpty(playerName)) st.PlayerName = playerName;
            if (!string.IsNullOrEmpty(heroTypeName)) st.HeroTypeName = heroTypeName;
            st.IsHost = isHost;
            st.IsLocal = isLocal;
            RecomputeIntegrity(st);
            return st;
        }

        public IList<PlayerAuditState> GetAllPlayersSnapshot()
        {
            List<PlayerAuditState> list = new List<PlayerAuditState>(_players.Values);
            return list;
        }

        public PactActionVerdict RecordAndDecide(
            AnomalyRecord anomaly,
            PactConfigData config,
            bool isHostServer,
            double nowSeconds,
            out bool shouldBroadcastNow)
        {
            shouldBroadcastNow = false;
            if (anomaly == null || config == null || !config.AntiCheatEnabled)
            {
                return PactActionVerdict.None;
            }

            string key = string.IsNullOrEmpty(anomaly.PlayerGuid) ? "unknown" : anomaly.PlayerGuid;
            PlayerAuditState state;
            if (!_players.TryGetValue(key, out state))
            {
                state = GetOrCreatePlayer(key, anomaly.PlayerName, null, false, false);
            }
            else if (!string.IsNullOrEmpty(anomaly.PlayerName))
            {
                state.PlayerName = anomaly.PlayerName;
            }
            MergeAnomaly(state, anomaly);

            string dedupKey = anomaly.DedupKey();
            if (anomaly.Tier == EvidenceTier.Tier1Deterministic)
            {
                if (_countedTier1StrikeKeys.Add(dedupKey))
                {
                    state.Tier1Strikes++;
                }
                if (!Compat.IsLobbyDeclaredModded && !isHostServer && config.DetectStealthModdedLobbies)
                {
                    IsStealthModdedLobby = true;
                    if (string.IsNullOrEmpty(StealthModEvidence))
                    {
                        StealthModEvidence = anomaly.RuleId + ":" + anomaly.Detail;
                    }
                }
            }
            else if (anomaly.Tier == EvidenceTier.Tier2CausalMismatch)
            {
                state.Tier2Count++;
            }
            else
            {
                state.Tier3Count++;
            }

            RecomputeIntegrity(state);

            // Guest always runs in Read-Only Audit Mode
            if (!isHostServer || config.PureClientCrossPlayMode)
            {
                return PactActionVerdict.AlertOnly;
            }

            // Never auto-kick or sanitize local host against themselves
            if (state.IsHost || state.IsLocal)
            {
                return PactActionVerdict.AlertOnly;
            }

            // Tier 3 heuristic advisories are STRICTLY Monitor-Only
            if (anomaly.Tier == EvidenceTier.Tier3HeuristicAdvisory)
            {
                return PactActionVerdict.AlertOnly;
            }

            AntiCheatPolicy effectivePolicy = config.HostAntiCheatPolicy;
            // AC-M03: Unknown third-party gameplay mod on host downgrades stat/slot enforcement to Monitor-Only
            if (Compat != null && Compat.ShouldDowngradeStatEnforcement()
                && IsStatOrSlotRule(anomaly.RuleId)
                && effectivePolicy > AntiCheatPolicy.ChatBroadcast)
            {
                effectivePolicy = AntiCheatPolicy.MonitorAndAlert;
            }

            if (effectivePolicy == AntiCheatPolicy.MonitorAndAlert)
            {
                return PactActionVerdict.AlertOnly;
            }

            // Deduplicated & rate-limited broadcast check
            shouldBroadcastNow = TryConsumeBroadcastSlot(state.PlayerGuid, dedupKey, nowSeconds);
            if (shouldBroadcastNow) anomaly.WasBroadcast = true;

            if (effectivePolicy == AntiCheatPolicy.ChatBroadcast)
            {
                return shouldBroadcastNow ? PactActionVerdict.BroadcastChat : PactActionVerdict.AlertOnly;
            }

            // Tier 2 is NEVER eligible for silent Auto-Kick
            if (anomaly.Tier == EvidenceTier.Tier2CausalMismatch)
            {
                return PactActionVerdict.SanitizeBlock;
            }

            // Tier 1 Deterministic with SanitizeAndClamp or AutoKick
            if (effectivePolicy == AntiCheatPolicy.AutoKick
                && state.Tier1Strikes >= Math.Max(1, config.AutoKickTier1Strikes))
            {
                anomaly.WasSanitized = true;
                return PactActionVerdict.KickPlayer;
            }

            anomaly.WasSanitized = true;
            return PactActionVerdict.SanitizeBlock;
        }

        public string BuildForensicReport(string playerGuid, bool preferChinese)
        {
            PlayerAuditState st;
            if (string.IsNullOrEmpty(playerGuid) || !_players.TryGetValue(playerGuid, out st))
            {
                return preferChinese ? "[DreamPact] 未找到玩家审计记录。" : "[DreamPact] No audit record found.";
            }

            StringBuilder sb = new StringBuilder();
            sb.Append("[DreamPact Forensic Report] ");
            sb.Append(st.PlayerName);
            sb.Append(" (").Append(st.HeroTypeName).Append(") | Integrity=").Append(st.Integrity);
            sb.Append(" | T1=").Append(st.Tier1Strikes).Append(" T2=").Append(st.Tier2Count).Append(" T3=").Append(st.Tier3Count);
            if (IsStealthModdedLobby)
            {
                sb.Append(" | STEALTH_MOD=").Append(StealthModEvidence);
            }
            sb.AppendLine();
            for (int i = 0; i < st.Anomalies.Count; i++)
            {
                AnomalyRecord a = st.Anomalies[i];
                sb.Append("  - [").Append(a.RuleId).Append("/").Append(a.Tier).Append("] ");
                sb.Append(preferChinese ? a.SummaryZh : a.SummaryEn);
                if (!string.IsNullOrEmpty(a.Detail))
                {
                    sb.Append(" (").Append(a.Detail).Append(")");
                }
                if (a.Count > 1)
                {
                    sb.Append(" x").Append(a.Count);
                }
                sb.AppendLine();
            }
            return sb.ToString().TrimEnd();
        }

        private void RecomputeIntegrity(PlayerAuditState st)
        {
            if (st.Tier1Strikes > 0 || (st.IsHost && IsStealthModdedLobby))
            {
                st.Integrity = IntegrityLevel.Tampered;
            }
            else if (st.Tier2Count > 0 || st.Tier3Count > 0)
            {
                st.Integrity = IntegrityLevel.Advisory;
            }
            else if (Compat != null && Compat.IsLobbyDeclaredModded)
            {
                st.Integrity = IntegrityLevel.ModdedContext;
            }
            else
            {
                st.Integrity = IntegrityLevel.Verified;
            }
        }

        private static void MergeAnomaly(PlayerAuditState state, AnomalyRecord incoming)
        {
            for (int i = 0; i < state.Anomalies.Count; i++)
            {
                AnomalyRecord existing = state.Anomalies[i];
                if (string.Equals(existing.RuleId, incoming.RuleId, StringComparison.Ordinal)
                    && string.Equals(existing.Detail, incoming.Detail, StringComparison.Ordinal))
                {
                    existing.Count++;
                    existing.TimestampSeconds = incoming.TimestampSeconds;
                    return;
                }
            }
            if (state.Anomalies.Count >= 64)
            {
                state.Anomalies.RemoveAt(0);
            }
            state.Anomalies.Add(incoming);
        }

        private bool TryConsumeBroadcastSlot(string playerGuid, string dedupKey, double nowSeconds)
        {
            if (_broadcastedDedupKeys.Contains(dedupKey)) return false;
            double lastAt;
            if (_lastBroadcastByPlayer.TryGetValue(playerGuid, out lastAt)
                && (nowSeconds - lastAt) < BroadcastCooldownPerPlayerSeconds)
            {
                return false;
            }
            _broadcastedDedupKeys.Add(dedupKey);
            _lastBroadcastByPlayer[playerGuid] = nowSeconds;
            return true;
        }

        private static bool IsStatOrSlotRule(string ruleId)
        {
            if (string.IsNullOrEmpty(ruleId)) return false;
            return ruleId.StartsWith("AC-S", StringComparison.Ordinal)
                || ruleId == "AC-E01"
                || ruleId == "AC-E02"
                || ruleId == "AC-E03";
        }
    }
}
