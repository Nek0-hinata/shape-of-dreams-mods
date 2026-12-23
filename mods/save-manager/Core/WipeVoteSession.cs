using System;
using System.Collections.Generic;
using System.Globalization;

namespace ShapeOfDreamsSaveManager.Core
{
    public enum WipeRecoveryMode
    {
        Off = 0,
        Vote = 1,
        AutoRollback = 2
    }

    public enum WipeSavePreference
    {
        LatestAny = 0,
        PreferStageEntry = 1
    }

    public enum WipeVoteChoice
    {
        Pending = 0,
        Continue = 1,
        GiveUp = 2
    }

    public enum WipeSessionPhase
    {
        Inactive = 0,
        Voting = 1,
        AutoCountdown = 2,
        Passing = 3,
        Failed = 4
    }

    public sealed class WipeVoteParticipant
    {
        public string Guid = "";
        public string Name = "";
        public string HeroType = "";
        public WipeVoteChoice Choice = WipeVoteChoice.Pending;

        public WipeVoteParticipant Clone()
        {
            WipeVoteParticipant copy = new WipeVoteParticipant();
            copy.Guid = Guid ?? "";
            copy.Name = Name ?? "";
            copy.HeroType = HeroType ?? "";
            copy.Choice = Choice;
            return copy;
        }
    }

    public sealed class WipeVoteSession
    {
        public const int MinCountdownSeconds = 5;
        public const int MaxCountdownSeconds = 30;
        public const int DefaultCountdownSeconds = 10;
        public const int MinAutoDelaySeconds = 0;
        public const int MaxAutoDelaySeconds = 10;
        public const int DefaultAutoDelaySeconds = 3;
        public const int MinThresholdPercent = 0;
        public const int MaxThresholdPercent = 100;
        public const int DefaultThresholdPercent = 50;

        private static readonly HashSet<string> ContinueTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "1",
            "r",
            "y",
            "yes",
            "retry",
            "continue",
            "\u91cd\u6765",
            "\u7ee7\u7eed",
            "\u518d\u6765",
            "\u590d\u6d3b",
            "+1"
        };

        private static readonly HashSet<string> GiveUpTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "0",
            "n",
            "no",
            "giveup",
            "quit",
            "\u653e\u5f03",
            "\u7b97\u4e86",
            "\u7ed3\u7b97"
        };

        private readonly List<WipeVoteParticipant> _participants = new List<WipeVoteParticipant>();

        public WipeSessionPhase Phase { get; private set; }
        public float TotalSeconds { get; private set; }
        public float RemainingSeconds { get; private set; }
        public int LastWholeSecond { get; private set; }
        public int ThresholdPercent { get; private set; }
        public int RequiredVotes { get; private set; }
        public int ContinueCount { get; private set; }
        public int GiveUpCount { get; private set; }
        public int PendingCount { get; private set; }

        public int ParticipantCount
        {
            get { return _participants.Count; }
        }

        public bool IsActive
        {
            get { return Phase == WipeSessionPhase.Voting || Phase == WipeSessionPhase.AutoCountdown; }
        }

        public int DisplaySeconds
        {
            get
            {
                if (RemainingSeconds <= 0f) return 0;
                return (int)Math.Ceiling(RemainingSeconds);
            }
        }

        public static int ClampCountdownSeconds(int seconds)
        {
            if (seconds < MinCountdownSeconds) return MinCountdownSeconds;
            if (seconds > MaxCountdownSeconds) return MaxCountdownSeconds;
            return seconds;
        }

        public static int ClampAutoDelaySeconds(int seconds)
        {
            if (seconds < MinAutoDelaySeconds) return MinAutoDelaySeconds;
            if (seconds > MaxAutoDelaySeconds) return MaxAutoDelaySeconds;
            return seconds;
        }

        public static int ClampThresholdPercent(int percent)
        {
            if (percent < MinThresholdPercent) return MinThresholdPercent;
            if (percent > MaxThresholdPercent) return MaxThresholdPercent;
            return percent;
        }

        public static int ComputeRequiredVotes(int participantCount, int thresholdPercent)
        {
            int count = participantCount < 1 ? 1 : participantCount;
            int pct = ClampThresholdPercent(thresholdPercent);
            if (pct <= 0) return 1;
            int required = (int)Math.Ceiling(count * pct / 100.0);
            if (required < 1) required = 1;
            if (required > count) required = count;
            return required;
        }

        public void StartVote(IList<WipeVoteParticipant> participants, int countdownSeconds, int thresholdPercent)
        {
            Reset();
            PopulateParticipants(participants, true);

            int clampedSeconds = ClampCountdownSeconds(countdownSeconds);
            ThresholdPercent = ClampThresholdPercent(thresholdPercent);
            RequiredVotes = ComputeRequiredVotes(_participants.Count, ThresholdPercent);
            TotalSeconds = clampedSeconds;
            RemainingSeconds = clampedSeconds;
            LastWholeSecond = clampedSeconds;
            Phase = WipeSessionPhase.Voting;
            Recount();
        }

        public void StartAutoRollback(IList<WipeVoteParticipant> participants, int autoDelaySeconds)
        {
            Reset();
            PopulateParticipants(participants, true);

            int clampedDelay = ClampAutoDelaySeconds(autoDelaySeconds);
            ThresholdPercent = 0;
            RequiredVotes = 1;
            TotalSeconds = clampedDelay;
            RemainingSeconds = clampedDelay;
            LastWholeSecond = clampedDelay;
            Recount();

            if (clampedDelay <= 0)
            {
                Phase = WipeSessionPhase.Passing;
            }
            else
            {
                Phase = WipeSessionPhase.AutoCountdown;
            }
        }

        public void SyncFromRemote(
            WipeSessionPhase phase,
            float totalSeconds,
            float remainingSeconds,
            int requiredVotes,
            int thresholdPercent,
            IList<WipeVoteParticipant> participants)
        {
            Reset();
            PopulateParticipants(participants, false);

            ThresholdPercent = ClampThresholdPercent(thresholdPercent);
            TotalSeconds = totalSeconds < 0f ? 0f : totalSeconds;
            RemainingSeconds = remainingSeconds < 0f ? 0f : remainingSeconds;
            if (TotalSeconds > 0f && RemainingSeconds > TotalSeconds)
            {
                RemainingSeconds = TotalSeconds;
            }
            LastWholeSecond = DisplaySeconds;
            RequiredVotes = requiredVotes < 1
                ? ComputeRequiredVotes(_participants.Count, ThresholdPercent)
                : requiredVotes;
            Phase = phase;
            Recount();
        }

        public void Reset()
        {
            _participants.Clear();
            Phase = WipeSessionPhase.Inactive;
            TotalSeconds = 0f;
            RemainingSeconds = 0f;
            LastWholeSecond = 0;
            ThresholdPercent = DefaultThresholdPercent;
            RequiredVotes = 1;
            ContinueCount = 0;
            GiveUpCount = 0;
            PendingCount = 0;
        }

        public bool CastVote(string playerGuid, WipeVoteChoice choice)
        {
            if (Phase != WipeSessionPhase.Voting) return false;
            if (string.IsNullOrEmpty(playerGuid)) return false;
            if (choice != WipeVoteChoice.Continue && choice != WipeVoteChoice.GiveUp) return false;

            WipeVoteParticipant target = null;
            for (int i = 0; i < _participants.Count; i++)
            {
                if (string.Equals(_participants[i].Guid, playerGuid, StringComparison.Ordinal))
                {
                    target = _participants[i];
                    break;
                }
            }

            if (target == null) return false;
            if (target.Choice == choice) return false;

            target.Choice = choice;
            Recount();

            if (ContinueCount >= RequiredVotes)
            {
                Phase = WipeSessionPhase.Passing;
            }
            else if (ContinueCount + PendingCount < RequiredVotes)
            {
                Phase = WipeSessionPhase.Failed;
            }

            return true;
        }

        public bool Advance(float deltaSeconds)
        {
            if (!IsActive || deltaSeconds <= 0f) return false;

            RemainingSeconds -= deltaSeconds;
            if (RemainingSeconds <= 0f)
            {
                RemainingSeconds = 0f;
                LastWholeSecond = 0;
                if (Phase == WipeSessionPhase.Voting)
                {
                    Phase = WipeSessionPhase.Failed;
                }
                else if (Phase == WipeSessionPhase.AutoCountdown)
                {
                    Phase = WipeSessionPhase.Passing;
                }
                return false;
            }

            int currentWhole = DisplaySeconds;
            if (currentWhole < LastWholeSecond)
            {
                LastWholeSecond = currentWhole;
                return true;
            }

            return false;
        }

        public void ForcePass()
        {
            if (IsActive)
            {
                Phase = WipeSessionPhase.Passing;
            }
        }

        public void ForceFail()
        {
            if (IsActive)
            {
                Phase = WipeSessionPhase.Failed;
            }
        }

        public List<WipeVoteParticipant> GetParticipantsSnapshot()
        {
            List<WipeVoteParticipant> copy = new List<WipeVoteParticipant>(_participants.Count);
            for (int i = 0; i < _participants.Count; i++)
            {
                copy.Add(_participants[i].Clone());
            }
            return copy;
        }

        public WipeVoteParticipant FindParticipant(string playerGuid)
        {
            if (string.IsNullOrEmpty(playerGuid)) return null;
            for (int i = 0; i < _participants.Count; i++)
            {
                if (string.Equals(_participants[i].Guid, playerGuid, StringComparison.Ordinal))
                {
                    return _participants[i].Clone();
                }
            }
            return null;
        }

        public static bool TryParseChatVote(string raw, out WipeVoteChoice choice)
        {
            choice = WipeVoteChoice.Pending;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string cleaned = StripNoParseTags(raw).Trim();
            if (cleaned.Length == 0) return false;

            // Strip simple trailing exclamation/period punctuation without accepting multi-word sentences.
            int end = cleaned.Length;
            while (end > 0)
            {
                char c = cleaned[end - 1];
                if (c == '!' || c == '\uff01' || c == '.' || c == '\u3002')
                {
                    end--;
                }
                else
                {
                    break;
                }
            }
            if (end <= 0) return false;
            cleaned = cleaned.Substring(0, end).Trim();
            if (cleaned.Length == 0 || cleaned.Length > 16) return false;

            if (ContinueTokens.Contains(cleaned))
            {
                choice = WipeVoteChoice.Continue;
                return true;
            }
            if (GiveUpTokens.Contains(cleaned))
            {
                choice = WipeVoteChoice.GiveUp;
                return true;
            }
            return false;
        }

        public static SlotRecord SelectTargetSlot(
            IList<SlotRecord> slots,
            string currentRunId,
            string currentProfileGuid,
            WipeSavePreference pref)
        {
            if (slots == null || slots.Count == 0) return null;
            if (string.IsNullOrEmpty(currentRunId) || string.IsNullOrEmpty(currentProfileGuid)) return null;

            SlotRecord bestStage = null;
            SlotRecord bestAny = null;

            for (int i = 0; i < slots.Count; i++)
            {
                SlotRecord slot = slots[i];
                if (!IsRestorableCandidate(slot, currentRunId, currentProfileGuid)) continue;

                if (bestAny == null || CompareSlotRecency(slot, bestAny) > 0)
                {
                    bestAny = slot;
                }
                if (slot.Kind == SlotKind.StageEntry &&
                    (bestStage == null || CompareSlotRecency(slot, bestStage) > 0))
                {
                    bestStage = slot;
                }
            }

            if (pref == WipeSavePreference.PreferStageEntry && bestStage != null)
            {
                return bestStage;
            }
            return bestAny;
        }

        private static bool IsRestorableCandidate(SlotRecord slot, string currentRunId, string currentProfileGuid)
        {
            if (slot == null) return false;
            if (slot.IsBackup || slot.Kind == SlotKind.Backup) return false;
            if (string.IsNullOrEmpty(slot.Id) || string.IsNullOrEmpty(slot.FileName)) return false;
            if (!string.Equals(slot.RunId, currentRunId, StringComparison.Ordinal)) return false;
            if (!string.Equals(slot.ProfileGuid, currentProfileGuid, StringComparison.Ordinal)) return false;

            if (slot.Kind == SlotKind.StageEntry)
            {
                return slot.NodeIndex >= 0;
            }
            return slot.HasCurrentRoomData;
        }

        private static int CompareSlotRecency(SlotRecord a, SlotRecord b)
        {
            DateTimeOffset ta;
            DateTimeOffset tb;
            bool okA = DateTimeOffset.TryParse(
                a.CreatedUtc ?? "",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out ta);
            bool okB = DateTimeOffset.TryParse(
                b.CreatedUtc ?? "",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out tb);

            if (okA && okB)
            {
                int cmp = ta.ToUniversalTime().CompareTo(tb.ToUniversalTime());
                if (cmp != 0) return cmp;
            }
            return string.CompareOrdinal(a.CreatedUtc ?? "", b.CreatedUtc ?? "");
        }

        private static string StripNoParseTags(string raw)
        {
            string s = raw;
            if (s.IndexOf("<noparse>", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                s = ReplaceOrdinalIgnoreCase(s, "<noparse>", "");
            }
            if (s.IndexOf("</noparse>", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                s = ReplaceOrdinalIgnoreCase(s, "</noparse>", "");
            }
            return s;
        }

        private static string ReplaceOrdinalIgnoreCase(string source, string token, string replacement)
        {
            int idx = source.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return source;
            System.Text.StringBuilder sb = new System.Text.StringBuilder(source.Length);
            int pos = 0;
            while (idx >= 0)
            {
                sb.Append(source, pos, idx - pos);
                if (!string.IsNullOrEmpty(replacement)) sb.Append(replacement);
                pos = idx + token.Length;
                idx = source.IndexOf(token, pos, StringComparison.OrdinalIgnoreCase);
            }
            sb.Append(source, pos, source.Length - pos);
            return sb.ToString();
        }

        private void PopulateParticipants(IList<WipeVoteParticipant> participants, bool resetChoices)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            if (participants != null)
            {
                for (int i = 0; i < participants.Count; i++)
                {
                    WipeVoteParticipant p = participants[i];
                    if (p == null || string.IsNullOrEmpty(p.Guid)) continue;
                    if (!seen.Add(p.Guid)) continue;
                    WipeVoteParticipant clone = p.Clone();
                    if (resetChoices) clone.Choice = WipeVoteChoice.Pending;
                    _participants.Add(clone);
                }
            }
        }

        private void Recount()
        {
            int cont = 0;
            int giveUp = 0;
            int pending = 0;
            for (int i = 0; i < _participants.Count; i++)
            {
                switch (_participants[i].Choice)
                {
                    case WipeVoteChoice.Continue:
                        cont++;
                        break;
                    case WipeVoteChoice.GiveUp:
                        giveUp++;
                        break;
                    default:
                        pending++;
                        break;
                }
            }
            ContinueCount = cont;
            GiveUpCount = giveUp;
            PendingCount = pending;
        }
    }
}
