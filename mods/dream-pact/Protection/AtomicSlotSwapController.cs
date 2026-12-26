using System;
using System.Collections.Generic;
using UnityEngine;
using ShapeOfDreamsDreamPact.Core;

namespace ShapeOfDreamsDreamPact.Protection
{
    /// <summary>
    /// Pure client-safe LShift+Drag Swap Memory + Attached Essences controller.
    /// Uses ONLY native HeroSkill.CmdSwapSlotSkill / CmdSwapSlotGem via a serialized ACK queue
    /// (works on 100% unmodded vanilla hosts without dropping overflow Corrupted Chaos gems).
    /// </summary>
    internal sealed class AtomicSlotSwapController : IDisposable
    {
        private readonly Func<ModConfig> _getConfig;
        private readonly Action<string> _setStatus;
        private readonly SlotSwapStateMachine _fsm = new SlotSwapStateMachine();

        private HeroSkill _boundSkill;

        public bool IsSwapping
        {
            get { return _fsm.IsActive; }
        }

        public AtomicSlotSwapController(Func<ModConfig> getConfig, Action<string> setStatus)
        {
            _getConfig = getConfig;
            _setStatus = setStatus;
        }

        public void Dispose()
        {
            UnbindEvents();
            _fsm.AbortExternal();
        }

        public bool TryStartShiftSwap(HeroSkillLocation slotA, HeroSkillLocation slotB)
        {
            ModConfig cfg = _getConfig();
            if (cfg == null || !cfg.Data.ShiftDragSwapEnabled) return false;
            if (slotA == slotB) return false;
            if (!SlotSwapStateMachine.IsSwappableMemorySlot((PactSkillSlot)(int)slotA)
                || !SlotSwapStateMachine.IsSwappableMemorySlot((PactSkillSlot)(int)slotB))
            {
                return false;
            }

            Hero hero = DewPlayer.local != null ? DewPlayer.local.hero : null;
            if (hero == null || hero.Skill == null) return false;

            HeroSkill hs = hero.Skill;
            BindEvents(hs);

            uint[] gemsA = ReadSlotGemIds(hs, slotA);
            uint[] gemsB = ReadSlotGemIds(hs, slotB);

            SlotSwapStep first = _fsm.BeginSwap(
                (PactSkillSlot)(int)slotA,
                (PactSkillSlot)(int)slotB,
                gemsA,
                gemsB,
                Time.unscaledTime);

            if (first == null) return false;

            DispatchStep(hs, first);
            return true;
        }

        public void Update()
        {
            if (!_fsm.IsActive) return;

            ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;
            Hero hero = DewPlayer.local != null ? DewPlayer.local.hero : null;
            if (hero == null || hero.Skill == null || (zm != null && zm.isInAnyTransition))
            {
                _fsm.AbortExternal();
                return;
            }

            if (_fsm.CheckTimeout(Time.unscaledTime))
            {
                if (_setStatus != null)
                {
                    _setStatus(Loc.T("记忆与精粹联动交换超时中止（无物品丢失）。", "Linked Memory+Essence swap timed out safely (no items lost)."));
                }
            }
        }

        private void BindEvents(HeroSkill hs)
        {
            if (ReferenceEquals(_boundSkill, hs)) return;
            UnbindEvents();
            _boundSkill = hs;
            if (_boundSkill != null)
            {
                _boundSkill.ClientHeroEvent_OnSkillSwap += OnSkillSwapAck;
                _boundSkill.ClientHeroEvent_OnGemSwap += OnGemSwapAck;
            }
        }

        private void UnbindEvents()
        {
            if (_boundSkill != null)
            {
                try
                {
                    _boundSkill.ClientHeroEvent_OnSkillSwap -= OnSkillSwapAck;
                    _boundSkill.ClientHeroEvent_OnGemSwap -= OnGemSwapAck;
                }
                catch
                {
                }
                _boundSkill = null;
            }
        }

        private void OnSkillSwapAck(HeroSkillLocation a, HeroSkillLocation b)
        {
            if (!_fsm.IsActive || _boundSkill == null) return;
            SlotSwapStep next = _fsm.OnSkillSwapAck((PactSkillSlot)(int)a, (PactSkillSlot)(int)b, Time.unscaledTime);
            HandleStepContinuation(next);
        }

        private void OnGemSwapAck(GemLocation a, GemLocation b)
        {
            if (!_fsm.IsActive || _boundSkill == null) return;
            SlotSwapStep next = _fsm.OnGemSwapAck(
                (PactSkillSlot)(int)a.skill, a.index,
                (PactSkillSlot)(int)b.skill, b.index,
                Time.unscaledTime);
            HandleStepContinuation(next);
        }

        private void HandleStepContinuation(SlotSwapStep next)
        {
            if (next != null && _boundSkill != null)
            {
                DispatchStep(_boundSkill, next);
                return;
            }

            if (!_fsm.IsActive && _setStatus != null)
            {
                if (_fsm.LastOutcome == SlotSwapOutcome.CompletedWithOverflowKept)
                {
                    _setStatus(string.Format(
                        Loc.T("已完成记忆+精粹交换（溢出槽保留：{0}）。", "Swapped Memory+Essences (overflow safely kept: {0})."),
                        _fsm.OverflowSummary));
                }
                else if (_fsm.LastOutcome == SlotSwapOutcome.Completed)
                {
                    _setStatus(Loc.T("已完成记忆与挂载精粹联动交换。", "Swapped Memory and attached Essences together."));
                }
            }
        }

        private static void DispatchStep(HeroSkill hs, SlotSwapStep step)
        {
            try
            {
                if (step.Kind == SlotSwapStepKind.SwapSkill)
                {
                    hs.CmdSwapSlotSkill((HeroSkillLocation)(int)step.FromSkill, (HeroSkillLocation)(int)step.ToSkill);
                }
                else
                {
                    GemLocation from = new GemLocation { skill = (HeroSkillLocation)(int)step.FromSkill, index = step.FromGemIndex };
                    GemLocation to = new GemLocation { skill = (HeroSkillLocation)(int)step.ToSkill, index = step.ToGemIndex };
                    hs.CmdSwapSlotGem(from, to);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DreamPact] Shift-swap step failed: " + ex.Message);
            }
        }

        private static uint[] ReadSlotGemIds(HeroSkill hs, HeroSkillLocation loc)
        {
            int max = Math.Max(0, hs.GetMaxGemCount(loc));
            uint[] ids = new uint[max];
            for (int i = 0; i < max; i++)
            {
                GemLocation gLoc = new GemLocation { skill = loc, index = i };
                Gem g = hs.GetGem(gLoc);
                ids[i] = g != null ? g.netId : 0;
            }
            return ids;
        }
    }
}
