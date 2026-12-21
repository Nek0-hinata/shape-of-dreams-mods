using System;
using System.Collections.Generic;

namespace ShapeOfDreamsSaveManager
{
    // Acknowledgements belong to one operation, phase, version and connection set.
    internal sealed class RestoreBarrier
    {
        internal const string Version = "1.4.4";
        internal readonly string Token = Guid.NewGuid().ToString("N");
        private readonly HashSet<int> expected;
        private readonly HashSet<int> received = new HashSet<int>();
        internal string Phase { get; private set; }
        internal RestoreBarrier(IEnumerable<int> connections) { expected = new HashSet<int>(connections); }
        internal void BeginPhase(string phase)
        {
            bool allowed = Phase == null ? phase == "prepared" : Complete &&
                ((Phase == "prepared" && phase == "cleared") || (Phase == "cleared" && phase == "verified"));
            if (!allowed) throw new InvalidOperationException("Recovery phases must finish in order.");
            Phase = phase;
            received.Clear();
        }
        internal bool Acknowledge(string token, string version, int connection, string phase)
        {
            if (token != Token || version != Version || phase != Phase || !expected.Contains(connection)) return false;
            return received.Add(connection);
        }
        internal bool Complete { get { return received.Count == expected.Count; } }
        internal bool HasConnection(int connection) { return expected.Contains(connection); }
        internal bool MatchesRoster(IEnumerable<int> connections) { return expected.SetEquals(connections); }
    }
}

