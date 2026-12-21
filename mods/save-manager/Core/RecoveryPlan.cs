using System;
using System.Collections.Generic;

namespace ShapeOfDreamsSaveManager.Core
{
    public enum RejoinDecision
    {
        Waiting = 0,
        AllReady = 1,
        TimedOutPartialReady = 2,
        TimedOutNeedsHostDecision = 3
    }

    public sealed class RejoinStatus
    {
        public RejoinDecision Decision = RejoinDecision.Waiting;
        public int ReadyCount;
        public int ExpectedCount;
        public List<string> MissingGuids = new List<string>();
    }

    // Pure-C# tracker for waiting on peers to rejoin PlayLobby after native RestartSession().
    public sealed class LobbyRejoinTracker
    {
        private readonly HashSet<string> _expected = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<string> _expectedOrder = new List<string>();
        private readonly bool _allowPartialParty;
        private readonly float _timeoutSeconds;
        private readonly float _startedAtSeconds;

        public LobbyRejoinTracker(
            IEnumerable<string> expectedGuids,
            bool allowPartialParty,
            float timeoutSeconds,
            float startedAtSeconds)
        {
            _allowPartialParty = allowPartialParty;
            _timeoutSeconds = timeoutSeconds < 0f ? 0f : timeoutSeconds;
            _startedAtSeconds = startedAtSeconds;

            if (expectedGuids != null)
            {
                foreach (string guid in expectedGuids)
                {
                    if (!string.IsNullOrEmpty(guid) && _expected.Add(guid))
                    {
                        _expectedOrder.Add(guid);
                    }
                }
            }
        }

        public int ExpectedCount
        {
            get { return _expected.Count; }
        }

        public RejoinStatus Evaluate(IEnumerable<string> readyLobbyGuids, float nowSeconds)
        {
            HashSet<string> ready = new HashSet<string>(StringComparer.Ordinal);
            if (readyLobbyGuids != null)
            {
                foreach (string guid in readyLobbyGuids)
                {
                    if (!string.IsNullOrEmpty(guid) && _expected.Contains(guid))
                    {
                        ready.Add(guid);
                    }
                }
            }

            RejoinStatus status = new RejoinStatus();
            status.ExpectedCount = _expected.Count;
            status.ReadyCount = ready.Count;

            for (int i = 0; i < _expectedOrder.Count; i++)
            {
                string id = _expectedOrder[i];
                if (!ready.Contains(id))
                {
                    status.MissingGuids.Add(id);
                }
            }

            if (_expected.Count == 0 || ready.Count == _expected.Count)
            {
                status.Decision = RejoinDecision.AllReady;
                return status;
            }

            if (nowSeconds - _startedAtSeconds >= _timeoutSeconds)
            {
                status.Decision = (_allowPartialParty && ready.Count > 0)
                    ? RejoinDecision.TimedOutPartialReady
                    : RejoinDecision.TimedOutNeedsHostDecision;
                return status;
            }

            status.Decision = RejoinDecision.Waiting;
            return status;
        }
    }
}
