using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    internal sealed class ScalingCapture
    {
        public Actor Owner;
        public ScalingVector Scaling;
    }

    internal sealed class DamageTraceFrame
    {
        public Actor Dealer;
        public Entity Victim;
        public TracePhase Phase;
        public DamageData EntryData;
        public ReactionChain Chain;
        public bool HasAmountOrigin;
        public float EntryOriginalAmount;
        public float PreDefenseDamage;
        public float PostArmorDamage;
        public float ArmorPrevented;
        public bool DefenseCaptured;
        public bool BlockedByImmunity;
        public bool Resolved;
        public ScalingVector Scaling;
        public readonly List<ProcessorStep> Steps = new List<ProcessorStep>();
    }

    internal static class TelemetryRuntime
    {
        [ThreadStatic]
        private static Stack<DamageTraceFrame> _frames;

        [ThreadStatic]
        private static Stack<ScalingCapture> _scalingCaptures;

        [ThreadStatic]
        private static Actor _lastCreatedActor;

        [ThreadStatic]
        private static int _lastCreatedFrame;

        [ThreadStatic]
        private static ScalingVector _lastCreatedScaling;

        private static CombatLedger _ledger;
        private static Func<ModConfig> _config;
        private static long _nextEventId;

        public static void Initialize(CombatLedger ledger, Func<ModConfig> config)
        {
            _ledger = ledger;
            _config = config;
            _nextEventId = 0;
            _frames = null;
            _scalingCaptures = null;
            _lastCreatedActor = null;
            _lastCreatedFrame = -1;
            _lastCreatedScaling = default(ScalingVector);
        }

        public static void Shutdown()
        {
            _ledger = null;
            _config = null;
            _frames = null;
            _scalingCaptures = null;
            _lastCreatedActor = null;
            _lastCreatedScaling = default(ScalingVector);
        }

        public static void RecordCreatedScaling(Actor actor, ScalingValue sv, Entity statEntity, int level)
        {
            ModConfig cfg = GetEnabledConfig();
            if (cfg == null || !cfg.TrackFormulaBreakdown || !NetworkServer.active || actor == null)
            {
                return;
            }
            ScalingVector vec = ScalingVector.FromScalingValue(sv, statEntity, level, 1f);
            _lastCreatedActor = actor;
            _lastCreatedFrame = Time.frameCount;
            _lastCreatedScaling = vec;
        }

        public static ScalingCapture BeginScalingCapture(Actor owner, ScalingValue sv, Entity statEntity, int level, float extraMultiplier)
        {
            ModConfig cfg = GetEnabledConfig();
            if (cfg == null || !cfg.TrackFormulaBreakdown || !NetworkServer.active || owner == null)
            {
                return null;
            }
            ScalingCapture cap = new ScalingCapture();
            cap.Owner = owner;
            cap.Scaling = ScalingVector.FromScalingValue(sv, statEntity, level, extraMultiplier);
            ScalingCaptures.Push(cap);
            return cap;
        }

        public static void EndScalingCapture(ScalingCapture cap)
        {
            if (cap == null)
            {
                return;
            }
            Stack<ScalingCapture> stack = ScalingCaptures;
            if (stack.Count > 0 && ReferenceEquals(stack.Peek(), cap))
            {
                stack.Pop();
            }
            else if (stack.Contains(cap))
            {
                RemoveFromStack(stack, cap);
            }
        }

        public static DamageTraceFrame BeginDeal(Actor dealer, DamageData damage, Entity victim, ReactionChain chain)
        {
            ModConfig cfg = GetEnabledConfig();
            if (cfg == null || !NetworkServer.active || victim == null)
            {
                return null;
            }
            if (EntityCheck.IsNullInactiveDeadOrKnockedOut(victim))
            {
                return null;
            }

            DamageTraceFrame frame = new DamageTraceFrame();
            frame.Dealer = dealer;
            frame.Victim = victim;
            frame.Phase = TracePhase.Entry;
            frame.EntryData = damage;
            frame.Chain = chain;
            frame.HasAmountOrigin = IdentityResolver.HasModifyFlags(damage);
            frame.EntryOriginalAmount = Math.Max(0f, damage.originalAmount);

            if (cfg.TrackFormulaBreakdown)
            {
                ScalingVector sv = ResolveEntryScaling(dealer, damage.originalAmount);
                frame.Scaling = sv;
            }

            Frames.Push(frame);
            return frame;
        }

        public static TracePhase EnterPhase(TracePhase phase)
        {
            DamageTraceFrame frame = CurrentFrame;
            if (frame == null || frame.Resolved)
            {
                return TracePhase.Entry;
            }
            TracePhase previous = frame.Phase;
            frame.Phase = phase;
            return previous;
        }

        public static void ExitPhase(TracePhase previous)
        {
            DamageTraceFrame frame = CurrentFrame;
            if (frame != null && !frame.Resolved)
            {
                frame.Phase = previous;
            }
        }

        public static void InvokeTracked(
            DataProcessor<DamageData, Actor, Entity> processor,
            ref DamageData data,
            Actor from,
            Entity to)
        {
            if (processor == null)
            {
                return;
            }

            ModConfig cfg = GetEnabledConfig();
            DamageTraceFrame frame = CurrentFrame;
            if (cfg == null || !cfg.TrackProcessorContributions || !NetworkServer.active
                || frame == null || frame.Resolved)
            {
                processor(ref data, from, to);
                return;
            }

            float orig0 = data.originalAmount;
            float flat0 = data.flatModifier;
            float amp0 = data.amplificationMultiplier;
            float red0 = data.reductionMultiplier;
            float amt0 = data.currentAmount;
            ElementalType? elem0 = data.elemental;
            DamageAttribute attr0 = data.attributes;
            bool imm0 = data.isBlockedByImmunity;

            processor(ref data, from, to);

            float orig1 = data.originalAmount;
            float flat1 = data.flatModifier;
            float amp1 = data.amplificationMultiplier;
            float red1 = data.reductionMultiplier;
            float amt1 = data.currentAmount;
            ElementalType? elem1 = data.elemental;
            DamageAttribute attr1 = data.attributes;
            bool imm1 = data.isBlockedByImmunity;

            bool changed = Math.Abs(orig1 - orig0) > 0.0001f
                || Math.Abs(flat1 - flat0) > 0.0001f
                || Math.Abs(amp1 - amp0) > 0.0001f
                || Math.Abs(red1 - red0) > 0.0001f
                || Math.Abs(amt1 - amt0) > 0.0001f
                || elem1.HasValue != elem0.HasValue
                || (elem1.HasValue && elem0.HasValue && elem1.Value != elem0.Value)
                || attr1 != attr0
                || imm1 != imm0;
            if (!changed)
            {
                return;
            }

            string sourceKey;
            string sourceName;
            string techName;
            int gemInstanceId;
            string gemTypeName;
            IdentityResolver.ResolveProcessorSource(
                processor.Target,
                out sourceKey,
                out sourceName,
                out techName,
                out gemInstanceId,
                out gemTypeName);

            ProcessorStep step = new ProcessorStep();
            step.SourceKey = sourceKey;
            step.SourceName = sourceName;
            step.TechnicalName = techName;
            step.Stage = frame.Phase == TracePhase.Incoming ? TracePhase.Incoming : TracePhase.Outgoing;
            step.RawFactor = orig0 > 0.00001f ? orig1 / orig0 : (orig1 > 0.00001f ? 1f : 0f);
            step.FlatDelta = flat1 - flat0;
            step.AmpFactor = amp0 > 0.00001f ? amp1 / amp0 : 1f;
            step.RedFactor = red0 > 0.00001f ? red1 / red0 : 1f;
            step.BeforeAmount = amt0;
            step.AfterAmount = amt1;
            step.ChangedElement = elem1.HasValue != elem0.HasValue
                || (elem1.HasValue && elem0.HasValue && elem1.Value != elem0.Value);
            step.AddedCrit = (attr0 & DamageAttribute.IsCrit) == 0
                && (attr1 & DamageAttribute.IsCrit) != 0;
            step.BlockedByImmunity = !imm0 && imm1;
            step.GemInstanceId = gemInstanceId;
            step.GemTypeName = gemTypeName;
            frame.Steps.Add(step);
        }

        public static void CaptureDefense(DamageData data, FinalDamageData finalDamage, Entity victim)
        {
            DamageTraceFrame frame = CurrentFrame;
            if (frame == null || frame.Resolved || !ReferenceEquals(frame.Victim, victim))
            {
                return;
            }
            frame.Phase = TracePhase.Defense;
            frame.PreDefenseDamage = Math.Max(0f, data.currentAmount);
            frame.PostArmorDamage = Math.Max(0f, finalDamage.amount + finalDamage.discardedAmount);
            frame.ArmorPrevented = Math.Max(0f, frame.PreDefenseDamage - frame.PostArmorDamage);
            frame.DefenseCaptured = true;
            frame.BlockedByImmunity = PredictImmunity(data, victim);
        }

        public static void CompleteDamage(EventInfoDamage info)
        {
            if (GetEnabledConfig() == null || !NetworkServer.active)
            {
                return;
            }

            DamageTraceFrame frame = FindFrame(info.actor, info.victim);
            float effective = Math.Max(0f, info.damage.amount);
            float shield = Math.Min(effective, Math.Max(0f, info.negatedAmountByShield));
            float health = Math.Max(0f, effective - shield);
            float overkill = Math.Max(0f, info.damage.discardedAmount);
            float preDefense = frame != null && frame.DefenseCaptured ? frame.PreDefenseDamage : effective + overkill;
            float postArmor = frame != null && frame.DefenseCaptured ? frame.PostArmorDamage : effective + overkill;

            TelemetryDamageEvent ev = new TelemetryDamageEvent();
            ev.EventId = ++_nextEventId;
            ev.GameTime = Time.time;
            ev.Source = IdentityResolver.Resolve(
                info.actor,
                info.chain,
                frame != null && frame.HasAmountOrigin);
            ev.DamageType = info.damage.type.ToString();
            ev.Element = info.damage.elemental.HasValue ? info.damage.elemental.Value.ToString() : "None";
            ev.Attributes = info.damage.attributes;
            ev.EntryOriginalAmount = frame == null ? preDefense : frame.EntryOriginalAmount;
            ev.PreDefenseDamage = preDefense;
            ev.PostArmorDamage = postArmor;
            ev.EffectiveDamage = effective;
            ev.HealthDamage = health;
            ev.ShieldDamage = shield;
            ev.OverkillDamage = overkill;
            ev.ArmorPrevented = frame == null ? 0f : frame.ArmorPrevented;
            if (frame != null)
            {
                ev.Scaling = frame.Scaling;
                ev.Steps.AddRange(frame.Steps);
                frame.Resolved = true;
            }
            PopulateClassification(ev, info.actor, info.victim);
            _ledger.RecordDamage(ev);
        }

        public static void EndDeal(DamageTraceFrame frame, bool completed)
        {
            if (frame == null)
            {
                return;
            }

            if (completed && !frame.Resolved && frame.DefenseCaptured && frame.BlockedByImmunity)
            {
                RecordImmune(frame);
            }

            Stack<DamageTraceFrame> stack = Frames;
            if (stack.Count > 0 && ReferenceEquals(stack.Peek(), frame))
            {
                stack.Pop();
            }
            else if (stack.Contains(frame))
            {
                RemoveFromStack(stack, frame);
            }
        }

        public static void CompleteHeal(EventInfoHeal info)
        {
            if (GetEnabledConfig() == null || !NetworkServer.active)
            {
                return;
            }
            DewPlayer healerPlayer = IdentityResolver.ResolvePlayer(info.actor);
            DewPlayer targetPlayer = info.target == null ? null : IdentityResolver.AsHumanPlayer(info.target.owner);
            if (healerPlayer == null && targetPlayer == null)
            {
                return;
            }

            TelemetryHealEvent ev = new TelemetryHealEvent();
            ev.GameTime = Time.time;
            ev.Source = IdentityResolver.Resolve(info.actor, info.chain, false);
            ev.HealerIsPlayer = healerPlayer != null;
            ev.TargetIsPlayer = targetPlayer != null;
            ev.TargetPlayerKey = targetPlayer == null ? string.Empty : IdentityResolver.PlayerKey(targetPlayer);
            ev.TargetPlayerName = targetPlayer == null ? string.Empty : IdentityResolver.SafePlayerName(targetPlayer);
            ev.IsSelfHeal = healerPlayer != null && targetPlayer != null && healerPlayer == targetPlayer;
            ev.IsCrit = info.isCrit;
            ev.EffectiveAmount = Math.Max(0f, info.amount);
            ev.OverhealAmount = Math.Max(0f, info.discardedAmount);
            _ledger.RecordHeal(ev);
        }

        public static void CompleteShield(EventInfoShield info)
        {
            if (GetEnabledConfig() == null || !NetworkServer.active)
            {
                return;
            }
            DewPlayer casterPlayer = IdentityResolver.ResolvePlayer(info.statusEffect);
            DewPlayer targetPlayer = info.target == null ? null : IdentityResolver.AsHumanPlayer(info.target.owner);
            if (casterPlayer == null && targetPlayer == null)
            {
                return;
            }

            TelemetryShieldEvent ev = new TelemetryShieldEvent();
            ev.GameTime = Time.time;
            ev.Source = IdentityResolver.Resolve(info.statusEffect, info.chain, false);
            ev.CasterIsPlayer = casterPlayer != null;
            ev.TargetIsPlayer = targetPlayer != null;
            ev.TargetPlayerKey = targetPlayer == null ? string.Empty : IdentityResolver.PlayerKey(targetPlayer);
            ev.TargetPlayerName = targetPlayer == null ? string.Empty : IdentityResolver.SafePlayerName(targetPlayer);
            ev.GrantedAmount = Math.Max(0f, info.finalAmount);
            ev.DiscardedAmount = Math.Max(0f, info.discardedAmount);
            _ledger.RecordShield(ev);
        }

        private static void RecordImmune(DamageTraceFrame frame)
        {
            float prevented = frame.DefenseCaptured ? frame.PostArmorDamage : frame.EntryOriginalAmount;
            TelemetryDamageEvent ev = new TelemetryDamageEvent();
            ev.EventId = ++_nextEventId;
            ev.GameTime = Time.time;
            ev.Source = IdentityResolver.Resolve(frame.Dealer, frame.Chain, frame.HasAmountOrigin);
            ev.DamageType = frame.EntryData.source.ToString();
            ev.Element = frame.EntryData.elemental.HasValue ? frame.EntryData.elemental.Value.ToString() : "None";
            ev.Attributes = frame.EntryData.attributes;
            ev.EntryOriginalAmount = frame.EntryOriginalAmount;
            ev.PreDefenseDamage = frame.DefenseCaptured ? frame.PreDefenseDamage : prevented;
            ev.PostArmorDamage = frame.DefenseCaptured ? frame.PostArmorDamage : prevented;
            ev.ArmorPrevented = frame.ArmorPrevented;
            ev.ImmunityPrevented = prevented;
            ev.WasImmune = true;
            ev.Scaling = frame.Scaling;
            ev.Steps.AddRange(frame.Steps);
            PopulateClassification(ev, frame.Dealer, frame.Victim);
            frame.Resolved = true;
            _ledger.RecordDamage(ev);
        }

        private static ScalingVector ResolveEntryScaling(Actor dealer, float entryOriginalAmount)
        {
            ScalingVector result = default(ScalingVector);
            Stack<ScalingCapture> caps = ScalingCaptures;
            if (caps.Count > 0)
            {
                ScalingCapture top = caps.Peek();
                if (top != null && top.Scaling.HasData && ReferenceEquals(top.Owner, dealer))
                {
                    result = top.Scaling;
                }
            }

            if (!result.HasData
                && _lastCreatedScaling.HasData
                && _lastCreatedActor != null
                && ReferenceEquals(_lastCreatedActor, dealer)
                && _lastCreatedFrame == Time.frameCount)
            {
                result = _lastCreatedScaling;
            }

            if (result.HasData && result.ScaledTotal > 0.0001f && entryOriginalAmount >= 0f)
            {
                if (Math.Abs(entryOriginalAmount - result.ScaledTotal) > 0.001f)
                {
                    result = result.WithAdjustedFactor(entryOriginalAmount / result.ScaledTotal);
                }
            }
            return result;
        }

        private static void PopulateClassification(TelemetryDamageEvent ev, Actor actor, Entity victim)
        {
            DewPlayer dealerPlayer = IdentityResolver.ResolvePlayer(actor);
            ev.IsEnvironment = dealerPlayer == null;
            ev.IsProp = victim is PropEntity;
            string victimType = victim == null ? string.Empty : victim.GetType().Name;
            ev.IsTrainingTarget = victimType.IndexOf("Training", StringComparison.OrdinalIgnoreCase) >= 0
                || victimType.IndexOf("Dummy", StringComparison.OrdinalIgnoreCase) >= 0;

            DewPlayer victimPlayer = victim == null ? null : IdentityResolver.AsHumanPlayer(victim.owner);
            if (victimPlayer != null && victim is Hero)
            {
                ev.VictimIsPlayer = true;
                ev.VictimPlayerKey = IdentityResolver.PlayerKey(victimPlayer);
                ev.VictimPlayerName = IdentityResolver.SafePlayerName(victimPlayer);
            }

            try
            {
                Entity sourceEntity = actor as Entity;
                if (sourceEntity == null && actor != null)
                {
                    sourceEntity = actor.firstEntity;
                }
                if (sourceEntity != null && victim != null)
                {
                    EntityRelation relation = sourceEntity.GetRelation(victim);
                    ev.IsFriendly = relation == EntityRelation.Self || relation == EntityRelation.Ally;
                }
            }
            catch
            {
            }
        }

        private static bool PredictImmunity(DamageData damage, Entity victim)
        {
            if ((damage.attributes & DamageAttribute.IgnoreDamageImmunity) == DamageAttribute.IgnoreDamageImmunity)
            {
                return false;
            }
            try
            {
                return damage.isBlockedByImmunity
                    || (victim != null && victim.Status != null && victim.Status.hasDamageImmunity);
            }
            catch
            {
                return damage.isBlockedByImmunity;
            }
        }

        private static DamageTraceFrame FindFrame(Actor actor, Entity victim)
        {
            Stack<DamageTraceFrame> stack = Frames;
            if (stack.Count == 0)
            {
                return null;
            }
            foreach (DamageTraceFrame frame in stack)
            {
                if (!frame.Resolved && ReferenceEquals(frame.Dealer, actor) && ReferenceEquals(frame.Victim, victim))
                {
                    return frame;
                }
            }
            return null;
        }

        private static void RemoveFromStack<T>(Stack<T> stack, T target) where T : class
        {
            Stack<T> temp = new Stack<T>();
            while (stack.Count > 0)
            {
                T item = stack.Pop();
                if (ReferenceEquals(item, target))
                {
                    break;
                }
                temp.Push(item);
            }
            while (temp.Count > 0)
            {
                stack.Push(temp.Pop());
            }
        }

        private static ModConfig GetEnabledConfig()
        {
            if (_ledger == null || _config == null)
            {
                return null;
            }
            ModConfig cfg = _config();
            return cfg != null && cfg.EnableCombatInsight ? cfg : null;
        }

        private static Stack<DamageTraceFrame> Frames
        {
            get
            {
                if (_frames == null) _frames = new Stack<DamageTraceFrame>();
                return _frames;
            }
        }

        private static Stack<ScalingCapture> ScalingCaptures
        {
            get
            {
                if (_scalingCaptures == null) _scalingCaptures = new Stack<ScalingCapture>();
                return _scalingCaptures;
            }
        }

        private static DamageTraceFrame CurrentFrame
        {
            get { return Frames.Count == 0 ? null : Frames.Peek(); }
        }
    }
}
