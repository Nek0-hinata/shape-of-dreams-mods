using System;
using System.Collections.Generic;

namespace ShapeOfDreamsDreamPact.Core
{
    public enum SlotSwapStepKind
    {
        SwapSkill = 0,
        SwapGem = 1
    }

    public sealed class SlotSwapStep
    {
        public SlotSwapStepKind Kind;
        public PactSkillSlot FromSkill;
        public int FromGemIndex;
        public PactSkillSlot ToSkill;
        public int ToGemIndex;
    }

    public enum SlotSwapOutcome
    {
        Idle = 0,
        InProgress = 1,
        Completed = 2,
        CompletedWithOverflowKept = 3,
        AbortedTimeout = 4,
        AbortedExternal = 5
    }

    /// <summary>
    /// Pure-C# P2P-latency-safe serialized Memory + Attached Essences swap state machine.
    /// Dispatches CmdSwapSlotSkill first, awaits server ACK, then dispatches each occupied gem-slot swap
    /// sequentially. Safely handles unequal Corrupted Chaos slot counts (e.g. 4 <-> 3) by re-homing
    /// into an empty slot on the shorter skill if available, or leaving the overflow gem safely equipped
    /// (NEVER dropping an essence on the floor).
    /// </summary>
    public sealed class SlotSwapStateMachine
    {
        public const double SkillAckTimeoutSeconds = 1.2;
        public const double GemAckTimeoutSeconds = 1.0;

        private readonly Queue<SlotSwapStep> _queue = new Queue<SlotSwapStep>();
        private SlotSwapStep _inFlight;
        private double _stepStartedAt;
        private bool _hadOverflowKept;
        private string _overflowSummary = string.Empty;

        public bool IsActive
        {
            get { return _inFlight != null || _queue.Count > 0; }
        }

        public SlotSwapStep CurrentInFlight
        {
            get { return _inFlight; }
        }

        public SlotSwapOutcome LastOutcome { get; private set; }

        public string OverflowSummary
        {
            get { return _overflowSummary; }
        }

        public void AbortExternal()
        {
            _queue.Clear();
            _inFlight = null;
            LastOutcome = SlotSwapOutcome.AbortedExternal;
        }

        /// <summary>
        /// Plans a full Memory + attached Essences swap between active slots A and B (Q/W/E/R).
        /// gemsA / gemsB hold non-zero netIds for occupied gem indices and 0 for empty indices.
        /// Returns the first step to execute immediately, or null if invalid.
        /// </summary>
        public SlotSwapStep BeginSwap(
            PactSkillSlot slotA,
            PactSkillSlot slotB,
            uint[] gemsA,
            uint[] gemsB,
            double nowSeconds)
        {
            _queue.Clear();
            _inFlight = null;
            _hadOverflowKept = false;
            _overflowSummary = string.Empty;
            LastOutcome = SlotSwapOutcome.Idle;

            if (slotA == slotB) return null;
            if (!IsSwappableMemorySlot(slotA) || !IsSwappableMemorySlot(slotB)) return null;

            uint[] arrA = gemsA ?? new uint[0];
            uint[] arrB = gemsB ?? new uint[0];
            int maxA = arrA.Length;
            int maxB = arrB.Length;
            int shared = Math.Min(maxA, maxB);

            // Step 0: Swap the Memory SkillTriggers
            SlotSwapStep skillStep = new SlotSwapStep();
            skillStep.Kind = SlotSwapStepKind.SwapSkill;
            skillStep.FromSkill = slotA;
            skillStep.ToSkill = slotB;
            _queue.Enqueue(skillStep);

            // Track simulated post-swap occupancy for unequal Corrupted Chaos slot re-homing
            uint[] simA = new uint[maxA];
            uint[] simB = new uint[maxB];
            Array.Copy(arrA, simA, maxA);
            Array.Copy(arrB, simB, maxB);

            // Steps 1..shared: Pairwise swap all occupied indices within shared capacity
            for (int i = 0; i < shared; i++)
            {
                if (simA[i] != 0 || simB[i] != 0)
                {
                    SlotSwapStep gs = new SlotSwapStep();
                    gs.Kind = SlotSwapStepKind.SwapGem;
                    gs.FromSkill = slotA;
                    gs.FromGemIndex = i;
                    gs.ToSkill = slotB;
                    gs.ToGemIndex = i;
                    _queue.Enqueue(gs);

                    uint tmp = simA[i];
                    simA[i] = simB[i];
                    simB[i] = tmp;
                }
            }

            // Handle overflow gems if A has more slots than B (e.g. Corrupted Chaos 4 <-> 3)
            if (maxA > shared)
            {
                PlanOverflowMoves(slotA, simA, shared, maxA, slotB, simB, shared);
            }
            else if (maxB > shared)
            {
                PlanOverflowMoves(slotB, simB, shared, maxB, slotA, simA, shared);
            }

            return DequeueNext(nowSeconds);
        }

        private void PlanOverflowMoves(
            PactSkillSlot longerSlot,
            uint[] longerGems,
            int shared,
            int longerMax,
            PactSkillSlot shorterSlot,
            uint[] shorterGems,
            int shorterMax)
        {
            for (int i = shared; i < longerMax; i++)
            {
                if (longerGems[i] == 0) continue;

                // Try to re-home into an empty slot on the shorter skill
                int emptyIdx = -1;
                for (int j = 0; j < shorterMax; j++)
                {
                    if (shorterGems[j] == 0)
                    {
                        emptyIdx = j;
                        break;
                    }
                }

                if (emptyIdx >= 0)
                {
                    SlotSwapStep moveStep = new SlotSwapStep();
                    moveStep.Kind = SlotSwapStepKind.SwapGem;
                    moveStep.FromSkill = longerSlot;
                    moveStep.FromGemIndex = i;
                    moveStep.ToSkill = shorterSlot;
                    moveStep.ToGemIndex = emptyIdx;
                    _queue.Enqueue(moveStep);

                    shorterGems[emptyIdx] = longerGems[i];
                    longerGems[i] = 0;
                }
                else
                {
                    // Shorter skill is completely full — safely keep overflow gem in place (zero floor drops!)
                    _hadOverflowKept = true;
                    _overflowSummary = longerSlot.ToString() + "[" + (i + 1).ToString() + "] -> kept (" + shorterSlot.ToString() + " full)";
                }
            }
        }

        /// <summary>
        /// Confirms the in-flight skill swap ACK and returns the next step (or null if complete).
        /// </summary>
        public SlotSwapStep OnSkillSwapAck(PactSkillSlot a, PactSkillSlot b, double nowSeconds)
        {
            if (_inFlight == null || _inFlight.Kind != SlotSwapStepKind.SwapSkill) return null;
            bool matches = (_inFlight.FromSkill == a && _inFlight.ToSkill == b)
                || (_inFlight.FromSkill == b && _inFlight.ToSkill == a);
            if (!matches) return null;
            return DequeueNext(nowSeconds);
        }

        /// <summary>
        /// Confirms the in-flight gem swap ACK and returns the next step (or null if complete).
        /// </summary>
        public SlotSwapStep OnGemSwapAck(PactSkillSlot aSkill, int aIdx, PactSkillSlot bSkill, int bIdx, double nowSeconds)
        {
            if (_inFlight == null || _inFlight.Kind != SlotSwapStepKind.SwapGem) return null;
            bool forward = _inFlight.FromSkill == aSkill && _inFlight.FromGemIndex == aIdx
                && _inFlight.ToSkill == bSkill && _inFlight.ToGemIndex == bIdx;
            bool reverse = _inFlight.FromSkill == bSkill && _inFlight.FromGemIndex == bIdx
                && _inFlight.ToSkill == aSkill && _inFlight.ToGemIndex == aIdx;
            if (!forward && !reverse) return null;
            return DequeueNext(nowSeconds);
        }

        /// <summary>
        /// Checks for ACK timeout and aborts safely without leaving dangling state.
        /// </summary>
        public bool CheckTimeout(double nowSeconds)
        {
            if (_inFlight == null) return false;
            double limit = _inFlight.Kind == SlotSwapStepKind.SwapSkill ? SkillAckTimeoutSeconds : GemAckTimeoutSeconds;
            if (nowSeconds - _stepStartedAt > limit)
            {
                _queue.Clear();
                _inFlight = null;
                LastOutcome = SlotSwapOutcome.AbortedTimeout;
                return true;
            }
            return false;
        }

        private SlotSwapStep DequeueNext(double nowSeconds)
        {
            if (_queue.Count == 0)
            {
                _inFlight = null;
                LastOutcome = _hadOverflowKept ? SlotSwapOutcome.CompletedWithOverflowKept : SlotSwapOutcome.Completed;
                return null;
            }
            _inFlight = _queue.Dequeue();
            _stepStartedAt = nowSeconds;
            LastOutcome = SlotSwapOutcome.InProgress;
            return _inFlight;
        }

        public static bool IsSwappableMemorySlot(PactSkillSlot slot)
        {
            return slot == PactSkillSlot.Q
                || slot == PactSkillSlot.W
                || slot == PactSkillSlot.E
                || slot == PactSkillSlot.R;
        }
    }
}
