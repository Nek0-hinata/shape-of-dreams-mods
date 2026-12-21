using System;

namespace ShapeOfDreamsSaveManager
{
    // Observe completed transitions, not individual room/zone RPC notifications.
    // Kept independent of Unity so re-entry, duplicate events and retries can be replayed.
    internal sealed class StageAutoSaveTracker
    {
        internal sealed class Ticket
        {
            internal string RunId;
            internal int ZoneIndex;
            internal int NodeIndex;
            internal float DueAt;
            internal int Attempts;
        }

        private object session;
        private string runId;
        private object transition;
        private int zoneIndex;
        private int nodeIndex;
        private bool hasBaseline;
        internal Ticket Pending { get; private set; }

        internal void Reset()
        {
            session = null;
            runId = null;
            transition = null;
            hasBaseline = false;
            Pending = null;
        }

        internal void Observe(object currentSession, string currentRun, object currentTransition,
            int zone, int node, bool stable, bool restoring, bool advancing, bool enabled, float now)
        {
            if (currentSession == null || string.IsNullOrEmpty(currentRun)) { Reset(); return; }
            if (!ReferenceEquals(session, currentSession) || !string.Equals(runId, currentRun, StringComparison.Ordinal))
            {
                Reset();
                session = currentSession;
                runId = currentRun;
            }
            if (!stable || node < 0 || currentTransition == null)
            {
                Pending = null;
                return;
            }
            if (!enabled) Pending = null;
            if (hasBaseline && ReferenceEquals(transition, currentTransition) && zoneIndex == zone && nodeIndex == node)
                return;

            bool first = !hasBaseline;
            transition = currentTransition;
            zoneIndex = zone;
            nodeIndex = node;
            hasBaseline = true;
            Pending = null;
            if (!first && !restoring && advancing && enabled)
                Pending = new Ticket { RunId = currentRun, ZoneIndex = zone, NodeIndex = node, DueAt = now + 1.5f };
        }

        internal Ticket GetDue(float now)
        {
            return Pending != null && now >= Pending.DueAt ? Pending : null;
        }

        // Three bounded attempts; failures never count as a successful save.
        internal bool Complete(Ticket ticket, bool success, float now)
        {
            if (ticket == null || !ReferenceEquals(ticket, Pending)) return false;
            ticket.Attempts++;
            if (success || ticket.Attempts >= 3) Pending = null;
            else ticket.DueAt = now + 5f;
            return !success && Pending == null;
        }
    }
}
