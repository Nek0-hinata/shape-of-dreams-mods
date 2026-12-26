using System;
using System.Globalization;

namespace ShapeOfDreamsDreamPact.Core
{
    public enum PactRpcKind
    {
        Unknown = 0,
        Hello = 1,
        HelloAck = 2,
        QuickDismantleRequest = 3,
        QuickDismantleResult = 4,
        ClientShopState = 5,
        AuditNotice = 6
    }

    public sealed class PactRpcEnvelope
    {
        public const int ProtocolVersion = 1;

        public int Version = ProtocolVersion;
        public PactRpcKind Kind;
        public bool FlagA;
        public int IntA;
        public int IntB;
        public uint NetId;
        public string Text = string.Empty;
    }

    /// <summary>
    /// Pure-C# wire codec for DreamPact opt-in CustomRpc packets and ChatManager DP_* tags.
    /// Zero Unity/Mirror dependencies.
    /// </summary>
    public static class PactProtocolCodec
    {
        public const string CustomRpcChannel = "DreamPact_v1";
        public const string ChatTagReadyStart = "DP_READY_START";
        public const string ChatTagReadyVote = "DP_READY_VOTE";
        public const string ChatTagReadyEnd = "DP_READY_END";
        public const string ChatTagJonasVoteStart = "DP_JONAS_START";
        public const string ChatTagJonasVoteEnd = "DP_JONAS_END";

        public static string EncodeRpc(PactRpcEnvelope env)
        {
            if (env == null) return string.Empty;
            string safeText = (env.Text ?? string.Empty).Replace("|", "/").Replace("\r", " ").Replace("\n", " ");
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}|{1}|{2}|{3}|{4}|{5}|{6}",
                env.Version,
                (int)env.Kind,
                env.FlagA ? "1" : "0",
                env.IntA,
                env.IntB,
                env.NetId,
                safeText);
        }

        public static bool TryDecodeRpc(string payload, out PactRpcEnvelope env)
        {
            env = null;
            if (string.IsNullOrEmpty(payload)) return false;
            string[] parts = payload.Split('|');
            if (parts.Length < 6) return false;

            int ver, kind, intA, intB;
            uint netId;
            if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out ver)) return false;
            if (ver != PactRpcEnvelope.ProtocolVersion) return false;
            if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out kind)) return false;
            if (!int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out intA)) return false;
            if (!int.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out intB)) return false;
            if (!uint.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out netId)) return false;

            env = new PactRpcEnvelope();
            env.Version = ver;
            env.Kind = (PactRpcKind)kind;
            env.FlagA = parts[2] == "1";
            env.IntA = intA;
            env.IntB = intB;
            env.NetId = netId;
            env.Text = parts.Length > 6 ? string.Join("|", parts, 6, parts.Length - 6) : string.Empty;
            return true;
        }

        public static string[] BuildReadyStartArgs(string sessionId, ReadyCheckKind kind, int durationSeconds, string label)
        {
            return new string[]
            {
                kind == ReadyCheckKind.JonasUnlock ? ChatTagJonasVoteStart : ChatTagReadyStart,
                sessionId ?? string.Empty,
                durationSeconds.ToString(CultureInfo.InvariantCulture),
                label ?? string.Empty
            };
        }

        public static string[] BuildReadyVoteArgs(string sessionId, string voterGuid, ReadyVoteChoice choice, int readyCount, int requiredCount)
        {
            return new string[]
            {
                ChatTagReadyVote,
                sessionId ?? string.Empty,
                voterGuid ?? string.Empty,
                ((int)choice).ToString(CultureInfo.InvariantCulture),
                readyCount.ToString(CultureInfo.InvariantCulture),
                requiredCount.ToString(CultureInfo.InvariantCulture)
            };
        }

        public static string[] BuildReadyEndArgs(string sessionId, ReadyCheckKind kind, ReadyCheckPhase finalPhase)
        {
            return new string[]
            {
                kind == ReadyCheckKind.JonasUnlock ? ChatTagJonasVoteEnd : ChatTagReadyEnd,
                sessionId ?? string.Empty,
                ((int)finalPhase).ToString(CultureInfo.InvariantCulture)
            };
        }
    }
}
