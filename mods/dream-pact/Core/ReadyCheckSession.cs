using System;
using System.Collections.Generic;

namespace ShapeOfDreamsDreamPact.Core
{
    public enum ReadyVoteChoice
    {
        Pending = 0,
        Ready = 1,
        Wait = 2
    }

    public enum ReadyCheckKind
    {
        None = 0,
        BossFight = 1,
        JonasUnlock = 2
    }

    public enum ReadyCheckPhase
    {
        Idle = 0,
        Active = 1,
        Passed = 2,
        PausedByWait = 3,
        TimedOutProceed = 4,
        TimedOutCancel = 5
    }

    public sealed class ReadyParticipant
    {
        public string Guid = string.Empty;
        public string Name = string.Empty;
        public ReadyVoteChoice Choice = ReadyVoteChoice.Pending;
    }

    /// <summary>
    /// Pure-C# zero-client-mod chat vote session for Boss Pre-Fight Ready Checks and !jonas unlock votes.
    /// Parses localized chat keywords across all 13 official languages.
    /// </summary>
    public sealed class ReadyCheckSession
    {
        private static readonly HashSet<string> ReadyTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "1", "r", "y", "yes", "ok", "go", "ready", "rdy",
            "准备", "就绪", "好", "开", "可以", "走",
            "準備", "開",
            "準備完了", "おk", "いく",
            "준비", "고", "ㅇㅋ",
            "готов", "да",
            "bereit", "ja",
            "pret", "prêt", "oui",
            "listo", "si", "sí",
            "pronto",
            "gotowy", "tak",
            "hazir", "hazır", "evet"
        };

        private static readonly HashSet<string> WaitTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "0", "n", "no", "w", "wait", "stop", "hold", "brb",
            "等", "稍等", "等等", "别", "先别", "暂停",
            "別", "暫停",
            "待って", "まって",
            "잠깐", "기다려",
            "стой", "подожди", "нет",
            "warte", "nein",
            "attends", "non",
            "espera",
            "aspetta",
            "czekaj", "nie",
            "bekle", "hayir", "hayır"
        };

        private readonly List<ReadyParticipant> _participants = new List<ReadyParticipant>();
        private bool _requireUnanimous = true;
        private bool _proceedOnTimeout;

        public string SessionId { get; private set; }
        public ReadyCheckKind Kind { get; private set; }
        public ReadyCheckPhase Phase { get; private set; }
        public string Label { get; private set; }
        public double TotalSeconds { get; private set; }
        public double RemainingSeconds { get; private set; }
        public string LastWaitVoterName { get; private set; }

        public bool IsActive
        {
            get { return Phase == ReadyCheckPhase.Active; }
        }

        public int ReadyCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < _participants.Count; i++)
                {
                    if (_participants[i].Choice == ReadyVoteChoice.Ready) c++;
                }
                return c;
            }
        }

        public int TotalParticipants
        {
            get { return _participants.Count; }
        }

        public int RequiredVotes
        {
            get
            {
                if (_participants.Count <= 0) return 0;
                return _requireUnanimous ? _participants.Count : ((_participants.Count / 2) + 1);
            }
        }

        public List<ReadyParticipant> GetParticipantsSnapshot()
        {
            List<ReadyParticipant> copy = new List<ReadyParticipant>(_participants.Count);
            for (int i = 0; i < _participants.Count; i++)
            {
                ReadyParticipant p = new ReadyParticipant();
                p.Guid = _participants[i].Guid;
                p.Name = _participants[i].Name;
                p.Choice = _participants[i].Choice;
                copy.Add(p);
            }
            return copy;
        }

        public void Reset()
        {
            _participants.Clear();
            SessionId = string.Empty;
            Kind = ReadyCheckKind.None;
            Phase = ReadyCheckPhase.Idle;
            Label = string.Empty;
            TotalSeconds = 0.0;
            RemainingSeconds = 0.0;
            LastWaitVoterName = string.Empty;
        }

        public void Start(
            string sessionId,
            ReadyCheckKind kind,
            string label,
            IList<ReadyParticipant> participants,
            double durationSeconds,
            bool requireUnanimous,
            bool proceedOnTimeout,
            string initiatorGuidAutoReady)
        {
            Reset();
            SessionId = sessionId ?? string.Empty;
            Kind = kind;
            Label = label ?? string.Empty;
            TotalSeconds = durationSeconds < 5.0 ? 5.0 : durationSeconds;
            RemainingSeconds = TotalSeconds;
            _requireUnanimous = requireUnanimous;
            _proceedOnTimeout = proceedOnTimeout;

            if (participants != null)
            {
                for (int i = 0; i < participants.Count; i++)
                {
                    ReadyParticipant src = participants[i];
                    if (src == null || string.IsNullOrEmpty(src.Guid)) continue;
                    ReadyParticipant p = new ReadyParticipant();
                    p.Guid = src.Guid;
                    p.Name = string.IsNullOrEmpty(src.Name) ? src.Guid : src.Name;
                    p.Choice = (!string.IsNullOrEmpty(initiatorGuidAutoReady)
                        && string.Equals(src.Guid, initiatorGuidAutoReady, StringComparison.Ordinal))
                        ? ReadyVoteChoice.Ready
                        : ReadyVoteChoice.Pending;
                    _participants.Add(p);
                }
            }

            Phase = ReadyCheckPhase.Active;
            EvaluateResolution();
        }

        public static ReadyVoteChoice ParseChatChoice(string message)
        {
            if (string.IsNullOrEmpty(message)) return ReadyVoteChoice.Pending;
            string trimmed = message.Trim();
            if (trimmed.Length == 0 || trimmed.Length > 24) return ReadyVoteChoice.Pending;

            if (ReadyTokens.Contains(trimmed)) return ReadyVoteChoice.Ready;
            if (WaitTokens.Contains(trimmed)) return ReadyVoteChoice.Wait;

            // Check first whitespace-delimited token for phrases like "1 go" or "0 wait"
            int sp = trimmed.IndexOf(' ');
            if (sp > 0)
            {
                string first = trimmed.Substring(0, sp);
                if (ReadyTokens.Contains(first)) return ReadyVoteChoice.Ready;
                if (WaitTokens.Contains(first)) return ReadyVoteChoice.Wait;
            }
            return ReadyVoteChoice.Pending;
        }

        public static bool IsJonasVoteCommand(string message)
        {
            if (string.IsNullOrEmpty(message)) return false;
            string t = message.Trim();
            return string.Equals(t, "!jonas", StringComparison.OrdinalIgnoreCase)
                || string.Equals(t, "/jonas", StringComparison.OrdinalIgnoreCase);
        }

        public bool CastVote(string playerGuid, ReadyVoteChoice choice)
        {
            if (Phase != ReadyCheckPhase.Active || choice == ReadyVoteChoice.Pending || string.IsNullOrEmpty(playerGuid))
            {
                return false;
            }

            ReadyParticipant found = null;
            for (int i = 0; i < _participants.Count; i++)
            {
                if (string.Equals(_participants[i].Guid, playerGuid, StringComparison.Ordinal))
                {
                    found = _participants[i];
                    break;
                }
            }
            if (found == null || found.Choice == choice) return false;

            found.Choice = choice;
            if (choice == ReadyVoteChoice.Wait && _requireUnanimous)
            {
                LastWaitVoterName = found.Name;
                Phase = ReadyCheckPhase.PausedByWait;
                return true;
            }

            EvaluateResolution();
            return true;
        }

        public void RemoveParticipant(string playerGuid)
        {
            if (Phase != ReadyCheckPhase.Active || string.IsNullOrEmpty(playerGuid)) return;
            for (int i = _participants.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_participants[i].Guid, playerGuid, StringComparison.Ordinal))
                {
                    _participants.RemoveAt(i);
                }
            }
            EvaluateResolution();
        }

        public void ForcePass()
        {
            if (Phase == ReadyCheckPhase.Active)
            {
                Phase = ReadyCheckPhase.Passed;
            }
        }

        public void Tick(double dtSeconds)
        {
            if (Phase != ReadyCheckPhase.Active) return;
            if (dtSeconds > 0.0)
            {
                RemainingSeconds -= dtSeconds;
            }
            if (RemainingSeconds <= 0.0)
            {
                RemainingSeconds = 0.0;
                Phase = _proceedOnTimeout ? ReadyCheckPhase.TimedOutProceed : ReadyCheckPhase.TimedOutCancel;
            }
        }

        private void EvaluateResolution()
        {
            if (Phase != ReadyCheckPhase.Active) return;
            if (_participants.Count == 0)
            {
                Phase = ReadyCheckPhase.Passed;
                return;
            }
            int ready = ReadyCount;
            if (ready >= RequiredVotes)
            {
                Phase = ReadyCheckPhase.Passed;
                return;
            }
            if (!_requireUnanimous)
            {
                int waits = 0;
                for (int i = 0; i < _participants.Count; i++)
                {
                    if (_participants[i].Choice == ReadyVoteChoice.Wait) waits++;
                }
                if (waits > _participants.Count - RequiredVotes)
                {
                    Phase = ReadyCheckPhase.PausedByWait;
                }
            }
        }
    }
}
