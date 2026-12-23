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
        public DamageData PostProcessData;
        public ReactionChain Chain;
        public bool HasAmountOrigin;
        public float EntryOriginalAmount;
        public float EntryFlat;
        public float EntryAmp;
        public float EntryRed;
        public float PreDefenseDamage;
        public float PostArmorDamage;
        public float ArmorPrevented;
        public bool DefenseCaptured;
        public bool BlockedByImmunity;
        public bool Resolved;
        public ScalingVector Scaling;
        public readonly List<ProcessorStep> Steps = new List<ProcessorStep>();

        public void Reset()
        {
            Dealer = null;
            Victim = null;
            Phase = TracePhase.Entry;
            EntryData = default(DamageData);
            PostProcessData = default(DamageData);
            Chain = default(ReactionChain);
            HasAmountOrigin = false;
            EntryOriginalAmount = 0f;
            EntryFlat = 0f;
            EntryAmp = 1f;
            EntryRed = 1f;
            PreDefenseDamage = 0f;
            PostArmorDamage = 0f;
            ArmorPrevented = 0f;
            DefenseCaptured = false;
            BlockedByImmunity = false;
            Resolved = false;
            Scaling = default(ScalingVector);
            Steps.Clear();
        }
    }

    internal static class TelemetryRuntime
    {
        private struct ScalingRingEntry
        {
            public Actor Actor;
            public int Frame;
            public ScalingVector Scaling;
            public bool Used;
        }

        private struct OriginMarkEntry
        {
            public Actor Actor;
            public int Frame;
            public float Amount;
            public bool Used;
        }

        private struct ElementalApplicatorEntry
        {
            public string PlayerKey;
            public string RootSkillKey;
            public string RootSkillName;
            public int RootSkillConfigIndex;
            public int RootSkillSlot;
            public float GameTime;
        }

        private struct GemBypassRingEntry
        {
            public Gem Gem;
            public int Frame;
            public float GameTime;
            public float ExpectedAmount;
            public bool PersistentMultiHit;
            public bool Used;
            public ScalingVector Scaling;
        }

        private const int ScalingRingSize = 16;
        private const int OriginRingSize = 12;
        private const int GemBypassRingSize = 8;
        private const int MaxPooledFrames = 16;
        private const int MaxPooledEvents = 8;
        private const float ElementalApplicatorExpirySeconds = 15f;
        private const int MaxElementalApplicators = 256;

        [ThreadStatic]
        private static Stack<DamageTraceFrame> _frames;

        [ThreadStatic]
        private static Stack<DamageTraceFrame> _framePool;

        [ThreadStatic]
        private static Stack<TelemetryDamageEvent> _eventPool;

        [ThreadStatic]
        private static Stack<ScalingCapture> _scalingCaptures;

        [ThreadStatic]
        private static ScalingRingEntry[] _scalingRing;

        [ThreadStatic]
        private static int _scalingRingCursor;

        [ThreadStatic]
        private static OriginMarkEntry[] _originRing;

        [ThreadStatic]
        private static int _originRingCursor;

        [ThreadStatic]
        private static GemBypassRingEntry[] _gemBypassRing;

        [ThreadStatic]
        private static int _gemBypassCursor;

        private static readonly Dictionary<long, ElementalApplicatorEntry> _elementalApplicators =
            new Dictionary<long, ElementalApplicatorEntry>();

        private static CombatLedger _ledger;
        private static Func<ModConfig> _config;

        public static void Initialize(CombatLedger ledger, Func<ModConfig> config)
        {
            _ledger = ledger;
            _config = config;
            _frames = null;
            _framePool = null;
            _eventPool = null;
            _scalingCaptures = null;
            _scalingRing = null;
            _scalingRingCursor = 0;
            _originRing = null;
            _originRingCursor = 0;
            _gemBypassRing = null;
            _gemBypassCursor = 0;
            _elementalApplicators.Clear();
            IdentityResolver.ClearCaches();
        }

        public static void Shutdown()
        {
            _ledger = null;
            _config = null;
            _frames = null;
            _framePool = null;
            _eventPool = null;
            _scalingCaptures = null;
            _scalingRing = null;
            _originRing = null;
            _gemBypassRing = null;
            _elementalApplicators.Clear();
            IdentityResolver.ClearCaches();
        }

        public static void ClearTransientCaches()
        {
            _elementalApplicators.Clear();
        }

        public static void RecordElementalApplication(Actor actor, ElementalType type, Entity victim, int appliedStacks)
        {
            if (GetEnabledConfig() == null || !NetworkServer.active || actor == null || victim == null) return;
            if (actor is ElementalStatusEffect) return;

            DewPlayer player = IdentityResolver.ResolvePlayer(actor);
            if (player == null) return;

            SkillTrigger skill = IdentityResolver.FindActor<SkillTrigger>(actor);
            if (skill == null)
            {
                AbilityInstance ai = IdentityResolver.FindActor<AbilityInstance>(actor);
                if (ai != null)
                {
                    try { if (ai.gem != null) skill = ai.gem.skill; } catch { }
                }
            }
            if (skill == null)
            {
                Gem gem = IdentityResolver.FindActor<Gem>(actor);
                if (gem != null)
                {
                    try { skill = gem.skill; } catch { }
                }
            }

            string rootKey;
            string rootName;
            int rootConfigIndex = 0;
            int rootSlot;
            if (skill != null)
            {
                rootKey = skill.GetType().FullName ?? skill.GetType().Name;
                try { rootConfigIndex = skill.currentConfigIndex; } catch { rootConfigIndex = 0; }
                rootName = IdentityResolver.LocalizeSkill(skill, rootConfigIndex);
                try { rootSlot = (int)skill.skillType; } catch { rootSlot = SkillSlotIds.Unknown; }
            }
            else if (IdentityResolver.IsBasicAttackActor(actor))
            {
                rootKey = "builtin:basic_attack";
                rootName = Loc.T("普通攻击", "Basic attack");
                rootSlot = SkillSlotIds.BasicAttack;
            }
            else
            {
                return;
            }

            if (rootSlot == SkillSlotIds.Unknown) return;

            uint netId;
            try { netId = victim.persistentNetId; } catch { return; }
            if (netId == 0) return;

            float now = Time.time;
            if (_elementalApplicators.Count >= MaxElementalApplicators)
            {
                PruneElementalApplicators(now);
            }

            long mapKey = ((long)netId << 8) | ((uint)type & 0xFFu);
            ElementalApplicatorEntry entry = new ElementalApplicatorEntry();
            entry.PlayerKey = IdentityResolver.PlayerKey(player);
            entry.RootSkillKey = rootKey;
            entry.RootSkillName = rootName;
            entry.RootSkillConfigIndex = rootConfigIndex;
            entry.RootSkillSlot = rootSlot;
            entry.GameTime = now;
            _elementalApplicators[mapKey] = entry;
        }

        internal static bool TryGetElementalApplicator(
            Entity victim,
            StatusEffect status,
            out string playerKey,
            out string rootSkillKey,
            out string rootSkillName,
            out int rootSkillConfigIndex,
            out int rootSkillSlot)
        {
            playerKey = null;
            rootSkillKey = null;
            rootSkillName = null;
            rootSkillConfigIndex = 0;
            rootSkillSlot = SkillSlotIds.Unknown;
            if (victim == null || status == null || _elementalApplicators.Count == 0) return false;

            int elemCode = -1;
            string name = status.GetType().Name;
            if (name == "Se_Elm_Fire") elemCode = (int)ElementalType.Fire;
            else if (name == "Se_Elm_Cold") elemCode = (int)ElementalType.Cold;
            else if (name == "Se_Elm_Light") elemCode = (int)ElementalType.Light;
            else if (name == "Se_Elm_Dark") elemCode = (int)ElementalType.Dark;
            if (elemCode < 0) return false;

            uint netId;
            try { netId = victim.persistentNetId; } catch { return false; }
            if (netId == 0) return false;

            long mapKey = ((long)netId << 8) | ((uint)elemCode & 0xFFu);
            ElementalApplicatorEntry entry;
            if (!_elementalApplicators.TryGetValue(mapKey, out entry)) return false;
            if (Time.time - entry.GameTime > ElementalApplicatorExpirySeconds)
            {
                _elementalApplicators.Remove(mapKey);
                return false;
            }

            playerKey = entry.PlayerKey;
            rootSkillKey = entry.RootSkillKey;
            rootSkillName = entry.RootSkillName;
            rootSkillConfigIndex = entry.RootSkillConfigIndex;
            rootSkillSlot = entry.RootSkillSlot;
            return true;
        }

        private static void PruneElementalApplicators(float now)
        {
            List<long> expired = new List<long>();
            foreach (KeyValuePair<long, ElementalApplicatorEntry> kv in _elementalApplicators)
            {
                if (now - kv.Value.GameTime > ElementalApplicatorExpirySeconds)
                {
                    expired.Add(kv.Key);
                }
            }
            for (int i = 0; i < expired.Count; i++)
            {
                _elementalApplicators.Remove(expired[i]);
            }
            if (_elementalApplicators.Count >= MaxElementalApplicators)
            {
                _elementalApplicators.Clear();
            }
        }

        public static void RecordHeroDowned(EventInfoKill info)
        {
            if (GetEnabledConfig() == null || !NetworkServer.active) return;
            Hero victimHero = info.victim as Hero;
            if (victimHero == null) return;
            DewPlayer victimPlayer = IdentityResolver.AsHumanPlayer(victimHero.owner);
            if (victimPlayer == null) return;

            string killerName = string.Empty;
            if (info.actor != null)
            {
                SourceIdentity src = IdentityResolver.Resolve(info.actor, default(ReactionChain), false, victimHero);
                killerName = src.DisplayName(false, false);
            }
            _ledger.RecordHeroDowned(
                IdentityResolver.PlayerKey(victimPlayer),
                IdentityResolver.SafePlayerName(victimPlayer),
                killerName,
                Time.time);
        }

        public static void MarkAmountOrigin(Actor actor, float originalAmount)
        {
            if (GetEnabledConfig() == null || !NetworkServer.active) return;
            OriginMarkEntry[] ring = OriginRing;
            int idx = _originRingCursor;
            _originRingCursor = (idx + 1) % OriginRingSize;
            ring[idx].Actor = actor;
            ring[idx].Frame = Time.frameCount;
            ring[idx].Amount = Math.Max(0f, originalAmount);
            ring[idx].Used = false;
        }

        public static bool ConsumeAmountOrigin(Actor actor, float originalAmount)
        {
            OriginMarkEntry[] ring = _originRing;
            if (ring == null) return false;
            int frame = Time.frameCount;
            float amt = Math.Max(0f, originalAmount);
            for (int offset = 1; offset <= OriginRingSize; offset++)
            {
                int idx = (_originRingCursor - offset + OriginRingSize) % OriginRingSize;
                if (ring[idx].Used || ring[idx].Frame != frame) continue;
                if (ring[idx].Actor != null && !ReferenceEquals(ring[idx].Actor, actor)) continue;
                if (Math.Abs(ring[idx].Amount - amt) <= Math.Max(0.01f, amt * 0.01f))
                {
                    ring[idx].Used = true;
                    return true;
                }
            }
            return false;
        }

        public static void RecordCreatedScaling(Actor actor, ScalingValue sv, Entity statEntity, int level)
        {
            ModConfig cfg = GetEnabledConfig();
            if (cfg == null || !cfg.TrackFormulaBreakdown || !NetworkServer.active || actor == null) return;
            ScalingVector vec = ScalingVector.FromScalingValue(sv, statEntity, level, 1f);
            ScalingRingEntry[] ring = ScalingRing;
            int frame = Time.frameCount;
            int idx = _scalingRingCursor;
            _scalingRingCursor = (idx + 1) % ScalingRingSize;
            ring[idx].Actor = actor;
            ring[idx].Frame = frame;
            ring[idx].Scaling = vec;
            ring[idx].Used = false;
        }

        public static void RecordGemBypassScaling(
            Gem gem,
            ScalingValue sv,
            Entity statEntity,
            int level,
            float extraMultiplier,
            float expectedAmount,
            bool persistentMultiHit)
        {
            ModConfig cfg = GetEnabledConfig();
            if (cfg == null || !cfg.TrackFormulaBreakdown || !NetworkServer.active || gem == null) return;
            ScalingVector vec = ScalingVector.FromScalingValue(sv, statEntity, level, extraMultiplier);
            if (_gemBypassRing == null) _gemBypassRing = new GemBypassRingEntry[GemBypassRingSize];
            int idx = _gemBypassCursor;
            _gemBypassCursor = (idx + 1) % GemBypassRingSize;
            _gemBypassRing[idx].Gem = gem;
            _gemBypassRing[idx].Frame = Time.frameCount;
            _gemBypassRing[idx].GameTime = Time.time;
            _gemBypassRing[idx].ExpectedAmount = expectedAmount;
            _gemBypassRing[idx].PersistentMultiHit = persistentMultiHit;
            _gemBypassRing[idx].Used = false;
            _gemBypassRing[idx].Scaling = vec;
        }

        public static void RecordCastComplete(AbilityTrigger trigger, int configIndex)
        {
            if (GetEnabledConfig() == null || !NetworkServer.active || _ledger == null || trigger == null) return;
            SkillTrigger st = trigger as SkillTrigger;
            if (st == null || st.owner == null) return;
            try
            {
                _ledger.RecordCastComplete(st.owner, (int)st.skillType);
            }
            catch
            {
            }
        }

        public static ScalingCapture BeginScalingCapture(Actor owner, ScalingValue sv, Entity statEntity, int level, float extraMultiplier)
        {
            ModConfig cfg = GetEnabledConfig();
            if (cfg == null || !cfg.TrackFormulaBreakdown || !NetworkServer.active || owner == null) return null;
            ScalingCapture cap = new ScalingCapture();
            cap.Owner = owner;
            cap.Scaling = ScalingVector.FromScalingValue(sv, statEntity, level, extraMultiplier);
            ScalingCaptures.Push(cap);
            return cap;
        }

        public static void EndScalingCapture(ScalingCapture cap)
        {
            if (cap == null) return;
            Stack<ScalingCapture> stack = ScalingCaptures;
            if (stack.Count > 0 && ReferenceEquals(stack.Peek(), cap)) stack.Pop();
            else if (stack.Contains(cap)) RemoveFromStack(stack, cap);
        }

        public static DamageTraceFrame BeginDeal(Actor dealer, DamageData damage, Entity victim, ReactionChain chain)
        {
            ModConfig cfg = GetEnabledConfig();
            if (cfg == null || !NetworkServer.active || victim == null) return null;
            if (EntityCheck.IsNullInactiveDeadOrKnockedOut(victim)) return null;

            DamageTraceFrame frame = AcquireFrame();
            frame.Dealer = dealer;
            frame.Victim = victim;
            frame.Phase = TracePhase.Entry;
            frame.EntryData = damage;
            frame.PostProcessData = damage;
            frame.Chain = chain;
            frame.EntryOriginalAmount = Math.Max(0f, damage.originalAmount);
            frame.EntryFlat = damage.flatModifier;
            frame.EntryAmp = damage.amplificationMultiplier;
            frame.EntryRed = damage.reductionMultiplier;
            frame.HasAmountOrigin = ConsumeAmountOrigin(dealer, damage.originalAmount)
                || (IdentityResolver.HasChainActors(chain) && IdentityResolver.HasModifyFlags(damage));

            if (cfg.TrackFormulaBreakdown)
            {
                frame.Scaling = ResolveEntryScaling(dealer, chain, damage.originalAmount);
            }

            Frames.Push(frame);
            return frame;
        }

        public static TracePhase EnterPhase(TracePhase phase)
        {
            DamageTraceFrame frame = CurrentFrame;
            if (frame == null || frame.Resolved) return TracePhase.Entry;
            TracePhase previous = frame.Phase;
            frame.Phase = phase;
            return previous;
        }

        public static void ExitPhase(TracePhase previous)
        {
            DamageTraceFrame frame = CurrentFrame;
            if (frame != null && !frame.Resolved) frame.Phase = previous;
        }

        public static void InvokeTracked(
            DataProcessor<DamageData, Actor, Entity> processor,
            ref DamageData data,
            Actor from,
            Entity to)
        {
            if (processor == null) return;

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
            if (!changed) return;

            string sourceKey;
            string sourceName;
            string techName;
            int gemInstanceId;
            string gemTypeName;
            bool isGlobal;
            IdentityResolver.ResolveProcessorSource(
                processor.Target,
                from,
                out sourceKey,
                out sourceName,
                out techName,
                out gemInstanceId,
                out gemTypeName,
                out isGlobal);

            ProcessorStep step = new ProcessorStep();
            step.SourceKey = sourceKey;
            step.SourceName = sourceName;
            step.TechnicalName = techName;
            step.Stage = frame.Phase == TracePhase.Incoming ? TracePhase.Incoming : TracePhase.Outgoing;
            // P1-18: when orig0 <= 0.00001f, processor did not zero originalAmount; preserve neutral 1f.
            step.RawFactor = orig0 > 0.00001f ? (orig1 / orig0) : 1f;
            step.FlatDelta = flat1 - flat0;
            step.AmpFactor = amp0 > 0.00001f ? (amp1 / amp0) : 1f;
            step.RedFactor = red0 > 0.00001f ? (red1 / red0) : 1f;
            step.BeforeAmount = amt0;
            step.AfterAmount = amt1;
            step.GemInstanceId = gemInstanceId;
            step.GemTypeName = gemTypeName;
            step.IsGlobal = isGlobal;
            frame.Steps.Add(step);
        }

        public static void CaptureDefense(DamageData data, FinalDamageData finalDamage, Entity victim)
        {
            DamageTraceFrame frame = CurrentFrame;
            if (frame == null || frame.Resolved || !ReferenceEquals(frame.Victim, victim)) return;
            frame.Phase = TracePhase.Defense;
            frame.PostProcessData = data;
            frame.PreDefenseDamage = Math.Max(0f, data.currentAmount);
            frame.PostArmorDamage = Math.Max(0f, finalDamage.amount + finalDamage.discardedAmount);
            frame.ArmorPrevented = Math.Max(0f, frame.PreDefenseDamage - frame.PostArmorDamage);
            frame.DefenseCaptured = true;
            frame.BlockedByImmunity = PredictImmunity(data, victim);
        }

        public static void CompleteDamage(EventInfoDamage info)
        {
            if (GetEnabledConfig() == null || !NetworkServer.active) return;

            DamageTraceFrame frame = FindFrame(info.actor, info.victim);
            float effective = Math.Max(0f, info.damage.amount);
            float shield = Math.Min(effective, Math.Max(0f, info.negatedAmountByShield));
            float health = Math.Max(0f, effective - shield);
            bool shieldOnly = (info.damage.attributes & DamageAttribute.DamageShieldOnly) == DamageAttribute.DamageShieldOnly;
            float overkill = shieldOnly ? 0f : Math.Max(0f, info.damage.discardedAmount);
            float preDefense = frame != null && frame.DefenseCaptured ? frame.PreDefenseDamage : effective + overkill;
            float postArmor = frame != null && frame.DefenseCaptured ? frame.PostArmorDamage : effective + overkill;

            TelemetryDamageEvent ev = AcquireEvent();
            try
            {
                ev.GameTime = Time.time;
                ev.Source = IdentityResolver.Resolve(
                    info.actor,
                    info.chain,
                    frame != null && frame.HasAmountOrigin,
                    info.victim);
                ev.DamageType = DamageTypeName(info.damage.type);
                ev.Element = ElementName(info.damage.elemental);
                ev.Attributes = info.damage.attributes;
                ev.EntryOriginalAmount = frame == null ? preDefense : frame.EntryOriginalAmount;
                ev.EntryFlat = frame == null ? 0f : frame.EntryFlat;
                ev.EntryAmp = frame == null ? 1f : frame.EntryAmp;
                ev.EntryRed = frame == null ? 1f : frame.EntryRed;
                ev.PreDefenseDamage = preDefense;
                ev.PostArmorDamage = postArmor;
                ev.EffectiveDamage = effective;
                ev.HealthDamage = health;
                ev.ShieldDamage = shield;
                ev.OverkillDamage = overkill;
                ev.ArmorPrevented = frame == null ? 0f : frame.ArmorPrevented;
                try
                {
                    if (info.victim != null && info.victim.Status != null)
                    {
                        ev.VictimHpAfter = Math.Max(0f, info.victim.Status.currentHealth);
                    }
                }
                catch { }
                if (frame != null)
                {
                    ev.Scaling = frame.Scaling;
                    ev.Steps.AddRange(frame.Steps);
                    frame.Resolved = true;
                }
                PopulateClassification(ev, info.actor, info.victim);
                _ledger.RecordDamage(ev);
            }
            finally
            {
                ReleaseEvent(ev);
            }
        }

        public static void EndDeal(DamageTraceFrame frame, bool completed)
        {
            if (frame == null) return;

            if (completed && !frame.Resolved && frame.DefenseCaptured)
            {
                if (frame.BlockedByImmunity)
                {
                    RecordImmune(frame);
                }
                else if (frame.Steps.Count > 0 && frame.PostArmorDamage <= 0.0001f)
                {
                    RecordZeroed(frame);
                }
            }

            Stack<DamageTraceFrame> stack = Frames;
            if (stack.Count > 0 && ReferenceEquals(stack.Peek(), frame)) stack.Pop();
            else if (stack.Contains(frame)) RemoveFromStack(stack, frame);

            ReleaseFrame(frame);
        }

        public static void CompleteHeal(EventInfoHeal info)
        {
            if (GetEnabledConfig() == null || !NetworkServer.active) return;
            DewPlayer healerPlayer = IdentityResolver.ResolvePlayer(info.actor);
            DewPlayer targetPlayer = (info.target is Hero) ? IdentityResolver.AsHumanPlayer(info.target.owner) : null;
            if (healerPlayer == null && targetPlayer == null) return;

            TelemetryHealEvent ev = new TelemetryHealEvent();
            ev.GameTime = Time.time;
            ev.Source = IdentityResolver.Resolve(info.actor, info.chain, false, info.target);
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
            if (GetEnabledConfig() == null || !NetworkServer.active) return;
            DewPlayer casterPlayer = IdentityResolver.ResolvePlayer(info.statusEffect);
            DewPlayer targetPlayer = (info.target is Hero) ? IdentityResolver.AsHumanPlayer(info.target.owner) : null;
            if (casterPlayer == null && targetPlayer == null) return;

            float granted = Math.Max(0f, info.finalAmount);
            if (granted <= 0f) return;

            TelemetryShieldEvent ev = new TelemetryShieldEvent();
            ev.GameTime = Time.time;
            ev.Source = IdentityResolver.Resolve(info.statusEffect, info.chain, false, info.target);
            ev.CasterIsPlayer = casterPlayer != null;
            ev.TargetIsPlayer = targetPlayer != null;
            ev.TargetPlayerKey = targetPlayer == null ? string.Empty : IdentityResolver.PlayerKey(targetPlayer);
            ev.TargetPlayerName = targetPlayer == null ? string.Empty : IdentityResolver.SafePlayerName(targetPlayer);
            ev.GrantedAmount = granted;
            _ledger.RecordShield(ev);
        }

        private static void RecordImmune(DamageTraceFrame frame)
        {
            float prevented = frame.DefenseCaptured ? frame.PostArmorDamage : frame.EntryOriginalAmount;
            DamageData post = frame.DefenseCaptured ? frame.PostProcessData : frame.EntryData;
            TelemetryDamageEvent ev = AcquireEvent();
            try
            {
                ev.GameTime = Time.time;
                ev.Source = IdentityResolver.Resolve(frame.Dealer, frame.Chain, frame.HasAmountOrigin, frame.Victim);
                ev.DamageType = DamageTypeName(post.source);
                ev.Element = ElementName(post.elemental);
                ev.Attributes = post.attributes;
                ev.EntryOriginalAmount = frame.EntryOriginalAmount;
                ev.EntryFlat = frame.EntryFlat;
                ev.EntryAmp = frame.EntryAmp;
                ev.EntryRed = frame.EntryRed;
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
            finally
            {
                ReleaseEvent(ev);
            }
        }

        private static void RecordZeroed(DamageTraceFrame frame)
        {
            DamageData post = frame.DefenseCaptured ? frame.PostProcessData : frame.EntryData;
            TelemetryDamageEvent ev = AcquireEvent();
            try
            {
                ev.GameTime = Time.time;
                ev.Source = IdentityResolver.Resolve(frame.Dealer, frame.Chain, frame.HasAmountOrigin, frame.Victim);
                ev.DamageType = DamageTypeName(post.source);
                ev.Element = ElementName(post.elemental);
                ev.Attributes = post.attributes;
                ev.EntryOriginalAmount = frame.EntryOriginalAmount;
                ev.EntryFlat = frame.EntryFlat;
                ev.EntryAmp = frame.EntryAmp;
                ev.EntryRed = frame.EntryRed;
                ev.PreDefenseDamage = frame.PreDefenseDamage;
                ev.PostArmorDamage = frame.PostArmorDamage;
                ev.ArmorPrevented = frame.ArmorPrevented;
                ev.IsZeroed = true;
                ev.Scaling = frame.Scaling;
                ev.Steps.AddRange(frame.Steps);
                PopulateClassification(ev, frame.Dealer, frame.Victim);
                frame.Resolved = true;
                _ledger.RecordDamage(ev);
            }
            finally
            {
                ReleaseEvent(ev);
            }
        }

        private static ScalingVector ResolveEntryScaling(Actor dealer, ReactionChain chain, float entryOriginalAmount)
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

            if (!result.HasData && dealer != null && _scalingRing != null)
            {
                int frame = Time.frameCount;
                for (int offset = 1; offset <= ScalingRingSize; offset++)
                {
                    int idx = (_scalingRingCursor - offset + ScalingRingSize) % ScalingRingSize;
                    if (!_scalingRing[idx].Used
                        && _scalingRing[idx].Frame == frame
                        && ReferenceEquals(_scalingRing[idx].Actor, dealer)
                        && _scalingRing[idx].Scaling.HasData)
                    {
                        _scalingRing[idx].Used = true;
                        result = _scalingRing[idx].Scaling;
                        break;
                    }
                }
            }

            if (!result.HasData && _gemBypassRing != null)
            {
                int frame = Time.frameCount;
                float now = Time.time;
                Gem chainGem = IdentityResolver.HasChainActors(chain) ? IdentityResolver.FindLatestGemFromChain(chain) : null;
                for (int offset = 1; offset <= GemBypassRingSize; offset++)
                {
                    int idx = (_gemBypassCursor - offset + GemBypassRingSize) % GemBypassRingSize;
                    GemBypassRingEntry entry = _gemBypassRing[idx];
                    if (entry.Used || entry.Gem == null || !entry.Scaling.HasData) continue;

                    bool match = false;
                    if (entry.PersistentMultiHit)
                    {
                        // Gem_C_Responsibility yields WaitForSeconds across hits; dealer IS the gem.
                        if (ReferenceEquals(entry.Gem, dealer) && (now - entry.GameTime) <= 2.5f)
                        {
                            match = true;
                        }
                    }
                    else if (entry.Frame == frame)
                    {
                        if (ReferenceEquals(entry.Gem, dealer) || ReferenceEquals(entry.Gem, chainGem))
                        {
                            match = true;
                        }
                        else if (entry.ExpectedAmount > 0.01f
                            && Math.Abs(entryOriginalAmount - entry.ExpectedAmount) <= Math.Max(0.5f, entry.ExpectedAmount * 0.02f))
                        {
                            // Gem_R_Frost dispatches via info.actor with empty chain right after Gem.GetValue(damageRatio).
                            match = true;
                        }
                    }

                    if (match)
                    {
                        if (!entry.PersistentMultiHit) _gemBypassRing[idx].Used = true;
                        result = entry.Scaling;
                        break;
                    }
                }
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

            try
            {
                ev.VictimIsBoss = victim != null && EntityCheck.IsAnyBoss(victim);
                if (ev.VictimIsBoss)
                {
                    ev.VictimName = IdentityResolver.LocalizeEntityName(victim);
                }
            }
            catch
            {
            }

            DewPlayer victimPlayer = (victim is Hero) ? IdentityResolver.AsHumanPlayer(victim.owner) : null;
            if (victimPlayer != null)
            {
                ev.VictimIsPlayer = true;
                ev.VictimPlayerKey = IdentityResolver.PlayerKey(victimPlayer);
                ev.VictimPlayerName = IdentityResolver.SafePlayerName(victimPlayer);
                ev.IsSelfDamage = dealerPlayer != null
                    && string.Equals(ev.Source.PlayerKey, ev.VictimPlayerKey, StringComparison.Ordinal);
            }

            try
            {
                Entity sourceEntity = actor as Entity;
                if (sourceEntity == null && actor != null) sourceEntity = actor.firstEntity;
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

        private static string DamageTypeName(DamageData.SourceType type)
        {
            if (type == DamageData.SourceType.Physical) return "Physical";
            if (type == DamageData.SourceType.Magic) return "Magic";
            if (type == DamageData.SourceType.Pure) return "Pure";
            if (type == DamageData.SourceType.Default) return "Default";
            return type.ToString();
        }

        private static string ElementName(ElementalType? elem)
        {
            if (!elem.HasValue) return "None";
            ElementalType v = elem.Value;
            if (v == ElementalType.Fire) return "Fire";
            if (v == ElementalType.Cold) return "Cold";
            if (v == ElementalType.Light) return "Light";
            if (v == ElementalType.Dark) return "Dark";
            return v.ToString();
        }

        private static DamageTraceFrame AcquireFrame()
        {
            Stack<DamageTraceFrame> pool = _framePool;
            if (pool != null && pool.Count > 0)
            {
                DamageTraceFrame f = pool.Pop();
                f.Reset();
                return f;
            }
            return new DamageTraceFrame();
        }

        private static void ReleaseFrame(DamageTraceFrame frame)
        {
            if (frame == null) return;
            frame.Reset();
            if (_framePool == null) _framePool = new Stack<DamageTraceFrame>(MaxPooledFrames);
            if (_framePool.Count < MaxPooledFrames) _framePool.Push(frame);
        }

        private static TelemetryDamageEvent AcquireEvent()
        {
            Stack<TelemetryDamageEvent> pool = _eventPool;
            if (pool != null && pool.Count > 0)
            {
                TelemetryDamageEvent ev = pool.Pop();
                ev.Reset();
                return ev;
            }
            return new TelemetryDamageEvent();
        }

        private static void ReleaseEvent(TelemetryDamageEvent ev)
        {
            if (ev == null) return;
            ev.Reset();
            if (_eventPool == null) _eventPool = new Stack<TelemetryDamageEvent>(MaxPooledEvents);
            if (_eventPool.Count < MaxPooledEvents) _eventPool.Push(ev);
        }

        private static DamageTraceFrame FindFrame(Actor actor, Entity victim)
        {
            Stack<DamageTraceFrame> stack = Frames;
            if (stack.Count == 0) return null;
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
                if (ReferenceEquals(item, target)) break;
                temp.Push(item);
            }
            while (temp.Count > 0) stack.Push(temp.Pop());
        }

        private static ModConfig GetEnabledConfig()
        {
            if (_ledger == null || _config == null) return null;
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

        private static ScalingRingEntry[] ScalingRing
        {
            get
            {
                if (_scalingRing == null) _scalingRing = new ScalingRingEntry[ScalingRingSize];
                return _scalingRing;
            }
        }

        private static OriginMarkEntry[] OriginRing
        {
            get
            {
                if (_originRing == null) _originRing = new OriginMarkEntry[OriginRingSize];
                return _originRing;
            }
        }

        private static DamageTraceFrame CurrentFrame
        {
            get { return Frames.Count == 0 ? null : Frames.Peek(); }
        }
    }
}
