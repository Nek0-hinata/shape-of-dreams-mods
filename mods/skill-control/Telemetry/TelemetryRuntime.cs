using System;
using System.Collections.Generic;
using System.Reflection;
using Mirror;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    internal sealed class ScalingCapture
    {
        public Actor Owner;
        public ScalingVector Scaling;
        public bool Consumed;
        public bool RequireEmptyChain;
        public int EntryFrameDepth;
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
        public Gem MatchedBypassGem;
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
            MatchedBypassGem = null;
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

        private static readonly FieldInfo SoulKillerDmgFactorField = typeof(Ai_L_SoulKiller_Soul).GetField(
            "dmgFactor",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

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

        [ThreadStatic]
        private static int _nativeShieldEventDepth;

        [ThreadStatic]
        private static int _loadoutSwapDepth;

        [ThreadStatic]
        private static Hero _deferredSwapHero;

        private static readonly Dictionary<long, ElementalApplicatorEntry> _elementalApplicators =
            new Dictionary<long, ElementalApplicatorEntry>();

        private static CombatLedger _ledger;
        private static Func<ModConfig> _config;

        public static bool InNativeShieldEvent
        {
            get { return _nativeShieldEventDepth > 0; }
        }

        public static bool IsInLoadoutSwap
        {
            get { return _loadoutSwapDepth > 0; }
        }

        public static void EnterNativeShieldEvent()
        {
            _nativeShieldEventDepth++;
        }

        public static void ExitNativeShieldEvent()
        {
            if (_nativeShieldEventDepth > 0) _nativeShieldEventDepth--;
        }

        public static void BeginLoadoutSwap()
        {
            _loadoutSwapDepth++;
        }

        public static void MarkDeferredLoadoutChange(Hero hero)
        {
            if (hero != null) _deferredSwapHero = hero;
        }

        public static void EndLoadoutSwap(Hero swapHero)
        {
            if (_loadoutSwapDepth > 0) _loadoutSwapDepth--;
            if (_loadoutSwapDepth > 0) return;

            Hero target = swapHero != null ? swapHero : _deferredSwapHero;
            _deferredSwapHero = null;
            if (target != null && _ledger != null)
            {
                _ledger.NotifyLoadoutChanged(target);
            }
        }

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
            _nativeShieldEventDepth = 0;
            _loadoutSwapDepth = 0;
            _deferredSwapHero = null;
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
            _nativeShieldEventDepth = 0;
            _loadoutSwapDepth = 0;
            _deferredSwapHero = null;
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

            uint netId;
            try { netId = victim.persistentNetId; } catch { return; }
            if (netId == 0) return;

            float now = Time.time;
            long mapKey = ((long)netId << 8) | ((uint)type & 0xFFu);
            string newPlayerKey = IdentityResolver.PlayerKey(player);

            // Mirror Actor::ApplyElemental IL: existing ElementalStatusEffect only transfers parentActor
            // when newAmp > existing.ampAmount. Never let a lower/equal-amp co-op teammate overwrite ownership.
            try
            {
                if (victim.Status != null)
                {
                    Type seType = ResolveElementalStatusType(type);
                    StatusEffect existingStatus;
                    if (seType != null && victim.Status.TryGetStatusEffect(seType, out existingStatus))
                    {
                        ElementalStatusEffect existingElm = existingStatus as ElementalStatusEffect;
                        if (existingElm != null)
                        {
                            Entity srcEntity = ResolveNonSummonSourceEntity(actor);
                            float newAmp = (srcEntity != null && srcEntity.Status != null)
                                ? srcEntity.Status.GetElementalAmp(type)
                                : 0f;
                            if (newAmp <= existingElm.ampAmount)
                            {
                                ElementalApplicatorEntry prev;
                                if (_elementalApplicators.TryGetValue(mapKey, out prev))
                                {
                                    if (!string.Equals(prev.PlayerKey, newPlayerKey, StringComparison.Ordinal))
                                    {
                                        prev.GameTime = now;
                                        _elementalApplicators[mapKey] = prev;
                                        return;
                                    }
                                }
                                else
                                {
                                    DewPlayer existingOwner = IdentityResolver.ResolvePlayer(existingElm);
                                    if (existingOwner != null
                                        && !string.Equals(IdentityResolver.PlayerKey(existingOwner), newPlayerKey, StringComparison.Ordinal))
                                    {
                                        return;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
            }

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

            if (_elementalApplicators.Count >= MaxElementalApplicators)
            {
                PruneElementalApplicators(now);
            }

            ElementalApplicatorEntry entry = new ElementalApplicatorEntry();
            entry.PlayerKey = newPlayerKey;
            entry.RootSkillKey = rootKey;
            entry.RootSkillName = rootName;
            entry.RootSkillConfigIndex = rootConfigIndex;
            entry.RootSkillSlot = rootSlot;
            entry.GameTime = now;
            _elementalApplicators[mapKey] = entry;
        }

        public static void RefreshElementalApplicatorExpiry(ElementalStatusEffect status)
        {
            if (GetEnabledConfig() == null || !NetworkServer.active || status == null || _elementalApplicators.Count == 0) return;
            Entity victim;
            try { victim = status.victim; } catch { return; }
            if (victim == null) return;

            int elemCode = ResolveElementalCode(status);
            if (elemCode < 0) return;

            uint netId;
            try { netId = victim.persistentNetId; } catch { return; }
            if (netId == 0) return;

            long mapKey = ((long)netId << 8) | ((uint)elemCode & 0xFFu);
            ElementalApplicatorEntry entry;
            if (_elementalApplicators.TryGetValue(mapKey, out entry))
            {
                entry.GameTime = Time.time;
                _elementalApplicators[mapKey] = entry;
            }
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

            int elemCode = ResolveElementalCode(status);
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

        private static int ResolveElementalCode(StatusEffect status)
        {
            if (status == null) return -1;
            string name = status.GetType().Name;
            if (name == "Se_Elm_Fire") return (int)ElementalType.Fire;
            if (name == "Se_Elm_Cold") return (int)ElementalType.Cold;
            if (name == "Se_Elm_Light") return (int)ElementalType.Light;
            if (name == "Se_Elm_Dark") return (int)ElementalType.Dark;
            return -1;
        }

        private static Type ResolveElementalStatusType(ElementalType type)
        {
            if (type == ElementalType.Fire) return typeof(Se_Elm_Fire);
            if (type == ElementalType.Cold) return typeof(Se_Elm_Cold);
            if (type == ElementalType.Light) return typeof(Se_Elm_Light);
            if (type == ElementalType.Dark) return typeof(Se_Elm_Dark);
            return null;
        }

        private static Entity ResolveNonSummonSourceEntity(Actor actor)
        {
            if (actor == null) return null;
            Entity ent = actor as Entity;
            if (ent == null) ent = actor.firstEntity;
            while (ent is Summon)
            {
                Entity parent = ent.FindFirstAncestorOfType<Entity>();
                if (parent == null) break;
                ent = parent;
            }
            return ent;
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
            ring[idx].Amount = SanitizeNonNegative(originalAmount);
            ring[idx].Used = false;
        }

        public static bool ConsumeAmountOrigin(Actor actor, float originalAmount)
        {
            OriginMarkEntry[] ring = _originRing;
            if (ring == null) return false;
            int frame = Time.frameCount;
            float amt = SanitizeNonNegative(originalAmount);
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

        public static void TransferCreatedScaling(Actor oldActor, Actor newActor, float originalAmount)
        {
            if (oldActor == null || newActor == null || ReferenceEquals(oldActor, newActor)) return;
            int frame = Time.frameCount;
            if (_scalingRing != null)
            {
                for (int offset = 1; offset <= ScalingRingSize; offset++)
                {
                    int idx = (_scalingRingCursor - offset + ScalingRingSize) % ScalingRingSize;
                    if (!_scalingRing[idx].Used
                        && _scalingRing[idx].Frame == frame
                        && ReferenceEquals(_scalingRing[idx].Actor, oldActor))
                    {
                        _scalingRing[idx].Actor = newActor;
                        break;
                    }
                }
            }
            if (_originRing != null)
            {
                float amt = SanitizeNonNegative(originalAmount);
                for (int offset = 1; offset <= OriginRingSize; offset++)
                {
                    int idx = (_originRingCursor - offset + OriginRingSize) % OriginRingSize;
                    if (!_originRing[idx].Used
                        && _originRing[idx].Frame == frame
                        && ReferenceEquals(_originRing[idx].Actor, oldActor)
                        && Math.Abs(_originRing[idx].Amount - amt) <= Math.Max(0.01f, amt * 0.01f))
                    {
                        _originRing[idx].Actor = newActor;
                        break;
                    }
                }
            }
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
            RecordGemBypassScaling(gem, sv, statEntity, level, extraMultiplier, expectedAmount, persistentMultiHit, false);
        }

        public static void RecordGemBypassScaling(
            Gem gem,
            ScalingValue sv,
            Entity statEntity,
            int level,
            float extraMultiplier,
            float expectedAmount,
            bool persistentMultiHit,
            bool useMaxHealthScaling)
        {
            ModConfig cfg = GetEnabledConfig();
            if (cfg == null || !NetworkServer.active || gem == null) return;
            ScalingVector vec = useMaxHealthScaling
                ? ScalingVector.FromMaxHealthRatioScaling(sv, statEntity, level)
                : ScalingVector.FromScalingValue(sv, statEntity, level, extraMultiplier);
            if (_gemBypassRing == null) _gemBypassRing = new GemBypassRingEntry[GemBypassRingSize];
            int idx = _gemBypassCursor;
            _gemBypassCursor = (idx + 1) % GemBypassRingSize;
            _gemBypassRing[idx].Gem = gem;
            _gemBypassRing[idx].Frame = Time.frameCount;
            _gemBypassRing[idx].GameTime = Time.time;
            _gemBypassRing[idx].ExpectedAmount = SanitizeNonNegative(expectedAmount);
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
            return BeginScalingCapture(owner, sv, statEntity, level, extraMultiplier, false);
        }

        public static ScalingCapture BeginScalingCapture(
            Actor owner,
            ScalingValue sv,
            Entity statEntity,
            int level,
            float extraMultiplier,
            bool requireEmptyChain)
        {
            ModConfig cfg = GetEnabledConfig();
            if (cfg == null || !cfg.TrackFormulaBreakdown || !NetworkServer.active || owner == null) return null;
            ScalingCapture cap = new ScalingCapture();
            cap.Owner = owner;
            cap.Scaling = ScalingVector.FromScalingValue(sv, statEntity, level, extraMultiplier);
            cap.Consumed = false;
            cap.RequireEmptyChain = requireEmptyChain;
            cap.EntryFrameDepth = Frames.Count;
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

            bool hasChainActors = IdentityResolver.HasChainActors(chain);

            DamageTraceFrame frame = AcquireFrame();
            frame.Dealer = dealer;
            frame.Victim = victim;
            frame.Phase = TracePhase.Entry;
            frame.EntryData = damage;
            frame.PostProcessData = damage;
            frame.Chain = chain;
            frame.EntryOriginalAmount = SanitizeNonNegative(damage.originalAmount);
            frame.EntryFlat = IsFinite(damage.flatModifier) ? damage.flatModifier : 0f;
            frame.EntryAmp = (IsFinite(damage.amplificationMultiplier) && damage.amplificationMultiplier >= 0f) ? damage.amplificationMultiplier : 1f;
            frame.EntryRed = (IsFinite(damage.reductionMultiplier) && damage.reductionMultiplier >= 0f) ? damage.reductionMultiplier : 1f;
            frame.HasAmountOrigin = ConsumeAmountOrigin(dealer, damage.originalAmount)
                || (hasChainActors && IdentityResolver.HasModifyFlags(damage));

            Gem matchedBypassGem;
            ScalingVector resolvedScaling = ResolveEntryScaling(
                dealer,
                chain,
                damage,
                frame.HasAmountOrigin,
                hasChainActors,
                cfg.TrackFormulaBreakdown,
                out matchedBypassGem);
            frame.MatchedBypassGem = matchedBypassGem;
            if (cfg.TrackFormulaBreakdown)
            {
                frame.Scaling = resolvedScaling;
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
            float sm0 = data.damageToShieldMultiplier;
            float amt0 = data.currentAmount;
            ElementalType? elem0 = data.elemental;
            DamageAttribute attr0 = data.attributes;
            bool imm0 = data.isBlockedByImmunity;

            processor(ref data, from, to);

            float orig1 = data.originalAmount;
            float flat1 = data.flatModifier;
            float amp1 = data.amplificationMultiplier;
            float red1 = data.reductionMultiplier;
            float sm1 = data.damageToShieldMultiplier;
            float amt1 = data.currentAmount;
            ElementalType? elem1 = data.elemental;
            DamageAttribute attr1 = data.attributes;
            bool imm1 = data.isBlockedByImmunity;

            bool changed = Math.Abs(orig1 - orig0) > 0.0001f
                || Math.Abs(flat1 - flat0) > 0.0001f
                || Math.Abs(amp1 - amp0) > 0.0001f
                || Math.Abs(red1 - red0) > 0.0001f
                || Math.Abs(sm1 - sm0) > 0.0001f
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
            Type fallbackDeclaringType = processor.Method != null ? processor.Method.DeclaringType : null;
            IdentityResolver.ResolveProcessorSource(
                processor.Target,
                fallbackDeclaringType,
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
            step.ShieldMultFactor = (sm0 > 0.0001f && sm1 > sm0 + 0.0001f && IsFinite(sm1 / sm0)) ? (sm1 / sm0) : 0f;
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

            float preDefense = SanitizeNonNegative(data.currentAmount);
            float finalAmt = SanitizeNonNegative(finalDamage.amount);
            float rawDiscarded = finalDamage.discardedAmount;
            float postArmor;
            if (!IsFinite(rawDiscarded) || rawDiscarded < 0f)
            {
                // Exact armor == -100f yields 100f / 0f = +Infinity -> discardedAmount = +Infinity.
                // Clamp safely so non-finite values never poison run/epoch accumulators.
                postArmor = Math.Max(preDefense, finalAmt);
            }
            else
            {
                float sum = finalAmt + rawDiscarded;
                postArmor = IsFinite(sum) ? Math.Max(0f, sum) : Math.Max(preDefense, finalAmt);
            }

            bool isNoTracking = (data.attributes & DamageAttribute.NoTracking) == DamageAttribute.NoTracking;
            frame.PreDefenseDamage = preDefense;
            frame.PostArmorDamage = postArmor;
            // Se_Curse_Fragility injects 9,999,999 NoTracking execute without IgnoreArmor; never report ~3M fake armor mitigation.
            frame.ArmorPrevented = isNoTracking ? 0f : Math.Max(0f, preDefense - postArmor);
            frame.DefenseCaptured = true;
            frame.BlockedByImmunity = PredictImmunity(data, victim);
        }

        public static void CompleteDamage(EventInfoDamage info)
        {
            if (GetEnabledConfig() == null || !NetworkServer.active) return;

            DamageTraceFrame frame = FindFrame(info.actor, info.victim);
            float effective = SanitizeNonNegative(info.damage.amount);
            float shield = Math.Min(effective, SanitizeNonNegative(info.negatedAmountByShield));
            float health = Math.Max(0f, effective - shield);
            bool shieldOnly = (info.damage.attributes & DamageAttribute.DamageShieldOnly) == DamageAttribute.DamageShieldOnly;
            float rawOverkill = shieldOnly ? 0f : info.damage.discardedAmount;
            float overkill = SanitizeNonNegative(rawOverkill);
            float rawPreDefense = frame != null && frame.DefenseCaptured ? SanitizeNonNegative(frame.PreDefenseDamage) : SanitizeNonNegative(effective + overkill);
            float rawPostArmor = frame != null && frame.DefenseCaptured ? SanitizeNonNegative(frame.PostArmorDamage) : SanitizeNonNegative(effective + overkill);
            // When damageToShieldMultiplier > 1f (Ai_C_DarkSpear, Se_Star_D_ShieldDamageAmp), Actor::DealDamage
            // sets finalDamage.amount = remainingHp + negatedByShield, which can exceed pre-shield PostArmorDamage.
            float postArmor = Math.Max(rawPostArmor, effective);

            DamageAttribute attrs = info.damage.attributes;
            if (frame != null
                && (attrs & DamageAttribute.IsCrit) == DamageAttribute.IsCrit
                && (frame.EntryData.attributes & DamageAttribute.IsCrit) != DamageAttribute.IsCrit)
            {
                // Processor-added IsCrit (Se_Elm_Light/Dark, Gem_E_Umbra, Gem_U_EternalFlame, etc.)
                // is visual floating-text styling only with no crit multiplier; do not inflate CritRate.
                attrs &= ~DamageAttribute.IsCrit;
            }

            TelemetryDamageEvent ev = AcquireEvent();
            try
            {
                ev.GameTime = Time.time;
                ev.Source = IdentityResolver.Resolve(
                    info.actor,
                    info.chain,
                    frame != null && frame.HasAmountOrigin,
                    info.victim,
                    frame != null ? frame.MatchedBypassGem : null);
                ev.DamageType = DamageTypeName(info.damage.type);
                ev.Element = ElementName(info.damage.elemental);
                ev.Attributes = attrs;
                ev.EntryOriginalAmount = frame == null ? rawPreDefense : SanitizeNonNegative(frame.EntryOriginalAmount);
                ev.EntryFlat = frame == null ? 0f : (IsFinite(frame.EntryFlat) ? frame.EntryFlat : 0f);
                ev.EntryAmp = frame == null ? 1f : ((IsFinite(frame.EntryAmp) && frame.EntryAmp >= 0f) ? frame.EntryAmp : 1f);
                ev.EntryRed = frame == null ? 1f : ((IsFinite(frame.EntryRed) && frame.EntryRed >= 0f) ? frame.EntryRed : 1f);
                ev.PreDefenseDamage = rawPreDefense;
                ev.PostArmorDamage = postArmor;
                ev.EffectiveDamage = effective;
                ev.HealthDamage = health;
                ev.ShieldDamage = shield;
                ev.OverkillDamage = overkill;
                ev.ArmorPrevented = ev.IsNoTracking ? 0f : SanitizeNonNegative(frame == null ? 0f : frame.ArmorPrevented);
                try
                {
                    if (info.victim != null && info.victim.Status != null)
                    {
                        ev.VictimHpAfter = SanitizeNonNegative(info.victim.Status.currentHealth);
                    }
                }
                catch { }
                if (frame != null)
                {
                    ev.Scaling = frame.Scaling;
                    CopyAndRealizeSteps(frame.Steps, ev.Steps, rawPostArmor, effective);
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

        private static void CopyAndRealizeSteps(List<ProcessorStep> src, List<ProcessorStep> dst, float rawPostArmor, float effective)
        {
            if (src == null || src.Count == 0) return;

            bool hasShieldBonus = effective > rawPostArmor + 0.001f && rawPostArmor > 0.001f;
            double totalLogWeight = 0.0;
            int shieldStepCount = 0;
            if (hasShieldBonus)
            {
                for (int i = 0; i < src.Count; i++)
                {
                    float sm = src[i].ShieldMultFactor;
                    if (sm > 1.0001f && IsFinite(sm))
                    {
                        totalLogWeight += Math.Log(sm);
                        shieldStepCount++;
                    }
                }
            }

            double realizedLog = (hasShieldBonus && shieldStepCount > 0) ? Math.Log(effective / rawPostArmor) : 0.0;
            for (int i = 0; i < src.Count; i++)
            {
                ProcessorStep step = src[i];
                if (step.ShieldMultFactor > 0f)
                {
                    if (hasShieldBonus && shieldStepCount > 0 && step.ShieldMultFactor > 1.0001f && IsFinite(step.ShieldMultFactor))
                    {
                        double frac = totalLogWeight > 0.000001 ? (Math.Log(step.ShieldMultFactor) / totalLogWeight) : (1.0 / shieldStepCount);
                        double realized = Math.Exp(realizedLog * frac);
                        step.ShieldMultFactor = (!double.IsNaN(realized) && !double.IsInfinity(realized) && realized > 1.0001)
                            ? (float)realized
                            : 0f;
                    }
                    else
                    {
                        step.ShieldMultFactor = 0f;
                    }
                }
                dst.Add(step);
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
            ev.EffectiveAmount = SanitizeNonNegative(info.amount);
            ev.OverhealAmount = SanitizeNonNegative(info.discardedAmount);
            _ledger.RecordHeal(ev);
        }

        public static void CompleteShield(EventInfoShield info)
        {
            if (GetEnabledConfig() == null || !NetworkServer.active) return;
            DewPlayer casterPlayer = IdentityResolver.ResolvePlayer(info.statusEffect);
            DewPlayer targetPlayer = (info.target is Hero) ? IdentityResolver.AsHumanPlayer(info.target.owner) : null;
            if (casterPlayer == null && targetPlayer == null) return;

            float granted = SanitizeNonNegative(info.finalAmount);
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

        public static void CompleteDirectShield(StatusEffect statusEffect, Entity target, float grantedDelta)
        {
            if (GetEnabledConfig() == null || !NetworkServer.active || statusEffect == null || target == null) return;
            float granted = SanitizeNonNegative(grantedDelta);
            if (granted <= 0.001f) return;

            DewPlayer casterPlayer = IdentityResolver.ResolvePlayer(statusEffect);
            DewPlayer targetPlayer = (target is Hero) ? IdentityResolver.AsHumanPlayer(target.owner) : null;
            if (casterPlayer == null && targetPlayer == null) return;

            TelemetryShieldEvent ev = new TelemetryShieldEvent();
            ev.GameTime = Time.time;
            ev.Source = IdentityResolver.Resolve(statusEffect, default(ReactionChain), false, target);
            ev.CasterIsPlayer = casterPlayer != null;
            ev.TargetIsPlayer = targetPlayer != null;
            ev.TargetPlayerKey = targetPlayer == null ? string.Empty : IdentityResolver.PlayerKey(targetPlayer);
            ev.TargetPlayerName = targetPlayer == null ? string.Empty : IdentityResolver.SafePlayerName(targetPlayer);
            ev.GrantedAmount = granted;
            _ledger.RecordShield(ev);
        }

        private static void RecordImmune(DamageTraceFrame frame)
        {
            float prevented = SanitizeNonNegative(frame.DefenseCaptured ? frame.PostArmorDamage : frame.EntryOriginalAmount);
            DamageData post = frame.DefenseCaptured ? frame.PostProcessData : frame.EntryData;
            TelemetryDamageEvent ev = AcquireEvent();
            try
            {
                ev.GameTime = Time.time;
                ev.Source = IdentityResolver.Resolve(frame.Dealer, frame.Chain, frame.HasAmountOrigin, frame.Victim, frame.MatchedBypassGem);
                ev.DamageType = DamageTypeName(post.source);
                ev.Element = ElementName(post.elemental);
                ev.Attributes = post.attributes;
                ev.EntryOriginalAmount = SanitizeNonNegative(frame.EntryOriginalAmount);
                ev.EntryFlat = IsFinite(frame.EntryFlat) ? frame.EntryFlat : 0f;
                ev.EntryAmp = (IsFinite(frame.EntryAmp) && frame.EntryAmp >= 0f) ? frame.EntryAmp : 1f;
                ev.EntryRed = (IsFinite(frame.EntryRed) && frame.EntryRed >= 0f) ? frame.EntryRed : 1f;
                ev.PreDefenseDamage = SanitizeNonNegative(frame.DefenseCaptured ? frame.PreDefenseDamage : prevented);
                ev.PostArmorDamage = SanitizeNonNegative(frame.DefenseCaptured ? frame.PostArmorDamage : prevented);
                ev.ArmorPrevented = ev.IsNoTracking ? 0f : SanitizeNonNegative(frame.ArmorPrevented);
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
                ev.Source = IdentityResolver.Resolve(frame.Dealer, frame.Chain, frame.HasAmountOrigin, frame.Victim, frame.MatchedBypassGem);
                ev.DamageType = DamageTypeName(post.source);
                ev.Element = ElementName(post.elemental);
                ev.Attributes = post.attributes;
                ev.EntryOriginalAmount = SanitizeNonNegative(frame.EntryOriginalAmount);
                ev.EntryFlat = IsFinite(frame.EntryFlat) ? frame.EntryFlat : 0f;
                ev.EntryAmp = (IsFinite(frame.EntryAmp) && frame.EntryAmp >= 0f) ? frame.EntryAmp : 1f;
                ev.EntryRed = (IsFinite(frame.EntryRed) && frame.EntryRed >= 0f) ? frame.EntryRed : 1f;
                ev.PreDefenseDamage = SanitizeNonNegative(frame.PreDefenseDamage);
                ev.PostArmorDamage = SanitizeNonNegative(frame.PostArmorDamage);
                ev.ArmorPrevented = ev.IsNoTracking ? 0f : SanitizeNonNegative(frame.ArmorPrevented);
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

        private static ScalingVector ResolveEntryScaling(
            Actor dealer,
            ReactionChain chain,
            DamageData damage,
            bool hasAmountOrigin,
            bool hasChainActors,
            bool trackFormula,
            out Gem matchedBypassGem)
        {
            matchedBypassGem = null;
            ScalingVector result = default(ScalingVector);
            float entryOriginalAmount = SanitizeNonNegative(damage.originalAmount);
            bool useTotalEntryAmountWithFlat = false;
            int curFrame = Time.frameCount;

            // 1. Gem_R_Frost dispatches via info.actor with empty chain + Cold element immediately after Gem.GetValue(damageRatio).
            // Match it BEFORE ScalingCaptures/_scalingRing so Frost is never misattributed as host Skill direct damage!
            if (!hasAmountOrigin && !hasChainActors && _gemBypassRing != null
                && damage.elemental.HasValue && damage.elemental.Value == ElementalType.Cold)
            {
                Entity dealerEntity = dealer as Entity;
                if (dealerEntity == null && dealer != null)
                {
                    try { dealerEntity = dealer.firstEntity; } catch { }
                }
                for (int offset = 1; offset <= GemBypassRingSize; offset++)
                {
                    int idx = (_gemBypassCursor - offset + GemBypassRingSize) % GemBypassRingSize;
                    GemBypassRingEntry entry = _gemBypassRing[idx];
                    if (entry.Used || entry.PersistentMultiHit || entry.Frame != curFrame) continue;
                    Gem_R_Frost frost = entry.Gem as Gem_R_Frost;
                    if (frost == null || !entry.Scaling.HasData) continue;
                    if (dealerEntity != null && frost.owner != null && !ReferenceEquals(frost.owner, dealerEntity)) continue;
                    if (entry.ExpectedAmount > 0.01f
                        && Math.Abs(entryOriginalAmount - entry.ExpectedAmount) <= Math.Max(0.5f, entry.ExpectedAmount * 0.02f))
                    {
                        _gemBypassRing[idx].Used = true;
                        matchedBypassGem = frost;
                        result = entry.Scaling;
                        break;
                    }
                }
            }

            // 2. ScalingCaptures (reentrancy-guarded: skip when HasAmountOrigin, already consumed, nested DealDamage,
            //    or chain does not belong to this capture's owner — prevents Gem_E_Pain from stealing host ScalingVector).
            if (!result.HasData && trackFormula && !hasAmountOrigin)
            {
                Stack<ScalingCapture> caps = ScalingCaptures;
                if (caps.Count > 0)
                {
                    ScalingCapture top = caps.Peek();
                    if (top != null
                        && !top.Consumed
                        && top.Scaling.HasData
                        && Frames.Count <= top.EntryFrameDepth
                        && ReferenceEquals(top.Owner, dealer))
                    {
                        bool chainOk = top.RequireEmptyChain
                            ? !hasChainActors
                            : (!hasChainActors || IdentityResolver.ChainMatchesInstance(dealer, chain));
                        if (chainOk)
                        {
                            top.Consumed = true;
                            result = top.Scaling;

                            Ai_D_BurningFist_Attack bf = dealer as Ai_D_BurningFist_Attack;
                            if (bf != null)
                            {
                                result = MergeBurningFistBonusScaling(result, bf);
                                useTotalEntryAmountWithFlat = true;
                            }
                        }
                    }
                }
            }

            // 3. _scalingRing (from AbilityInstance/SkillTrigger/Summon CreateDamage + DamageData.SetActor transfers).
            if (!result.HasData && trackFormula && !hasAmountOrigin && dealer != null && _scalingRing != null)
            {
                for (int offset = 1; offset <= ScalingRingSize; offset++)
                {
                    int idx = (_scalingRingCursor - offset + ScalingRingSize) % ScalingRingSize;
                    if (!_scalingRing[idx].Used
                        && _scalingRing[idx].Frame == curFrame
                        && ReferenceEquals(_scalingRing[idx].Actor, dealer)
                        && _scalingRing[idx].Scaling.HasData)
                    {
                        _scalingRing[idx].Used = true;
                        result = _scalingRing[idx].Scaling;
                        break;
                    }
                }
            }

            // 4. Remaining _gemBypassRing entries (Gem_C_Responsibility multi-hit & Gem_E_Twilight chain match).
            if (!result.HasData && _gemBypassRing != null)
            {
                float now = Time.time;
                Gem chainGem = hasChainActors ? IdentityResolver.FindLatestGemFromChain(chain) : null;
                for (int offset = 1; offset <= GemBypassRingSize; offset++)
                {
                    int idx = (_gemBypassCursor - offset + GemBypassRingSize) % GemBypassRingSize;
                    GemBypassRingEntry entry = _gemBypassRing[idx];
                    if (entry.Used || entry.Gem == null || !entry.Scaling.HasData) continue;
                    if (entry.Gem is Gem_R_Frost) continue;

                    bool match = false;
                    if (entry.PersistentMultiHit)
                    {
                        // Gem_C_Responsibility yields WaitForSeconds across hits; dealer IS the gem.
                        if (ReferenceEquals(entry.Gem, dealer) && (now - entry.GameTime) <= 2.5f)
                        {
                            match = true;
                        }
                    }
                    else if (entry.Frame == curFrame)
                    {
                        if (ReferenceEquals(entry.Gem, dealer) || ReferenceEquals(entry.Gem, chainGem))
                        {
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

            // 5. Raw-float Actor.*Damage(float) scaling bypasses (verified against Dew.Contents.dll IL).
            if (!result.HasData && trackFormula && !hasAmountOrigin && dealer != null)
            {
                result = TryResolveRawFloatBypassScaling(dealer);
            }

            float targetAmount = useTotalEntryAmountWithFlat
                ? (entryOriginalAmount + SanitizeNonNegative(damage.flatModifier))
                : entryOriginalAmount;
            if (result.HasData && result.ScaledTotal > 0.0001f && targetAmount >= 0f)
            {
                if (Math.Abs(targetAmount - result.ScaledTotal) > 0.001f)
                {
                    result = result.WithAdjustedFactor(targetAmount / result.ScaledTotal);
                }
            }
            return result;
        }

        private static ScalingVector MergeBurningFistBonusScaling(ScalingVector basicVec, Ai_D_BurningFist_Attack bf)
        {
            try
            {
                ScalingVector bonus = ScalingVector.FromScalingValue(bf.adBonusDmg, bf.statEntity, bf.effectiveLevel, 1f);
                if (!bonus.HasData || bonus.ScaledTotal <= 0.0001f) return basicVec;

                float basicAdCoeff = basicVec.AdCoeff * basicVec.ExtraMultiplier;
                float combinedAdCoeff = basicAdCoeff + bonus.AdCoeff;

                ScalingVector merged = bonus;
                merged.ExtraMultiplier = 1f;
                merged.AdCoeff = combinedAdCoeff;
                if (bonus.LevelingMode != 0 && bonus.AddedMultPerLevel > 0f && combinedAdCoeff > 0.0001f)
                {
                    // Exact linear combination when adBonusDmg is AD-scaled: (s_basic + c_ad*(1+a*k)) = (s_basic+c_ad)*(1 + a_eff*k).
                    if (Math.Abs(bonus.BaseCoeff) < 1e-5f && Math.Abs(bonus.ApCoeff) < 1e-5f
                        && Math.Abs(bonus.ArmorCoeff) < 1e-5f && Math.Abs(bonus.AddedHpCoeff) < 1e-5f
                        && Math.Abs(bonus.LvlCoeff) < 1e-5f && Math.Abs(bonus.CritPctCoeff) < 1e-5f)
                    {
                        merged.AddedMultPerLevel = (bonus.AdCoeff * bonus.AddedMultPerLevel) / combinedAdCoeff;
                        merged.ScalingMultiplier = 1f + merged.AddedMultPerLevel * Math.Max(0, merged.EffectiveLevel - 1);
                    }
                }
                merged.AttackDamage = basicVec.AttackDamage + bonus.AttackDamage;
                merged.ScaledTotal = basicVec.ScaledTotal + bonus.ScaledTotal;
                return merged;
            }
            catch
            {
                return basicVec;
            }
        }

        private static ScalingVector TryResolveRawFloatBypassScaling(Actor dealer)
        {
            try
            {
                Ai_D_QuartetOfDeath_Explosion qod = dealer as Ai_D_QuartetOfDeath_Explosion;
                if (qod != null)
                {
                    return ScalingVector.FromScalingValue(qod.amountPerStack, qod.statEntity, qod.effectiveLevel, Math.Max(1, qod.currentStack));
                }

                Ai_E_Permafrost pf = dealer as Ai_E_Permafrost;
                if (pf != null)
                {
                    return ScalingVector.FromScalingValue(pf.dmgFactor, pf.statEntity, pf.effectiveLevel, 1f);
                }

                Ai_E_StygianRush_Rush rush = dealer as Ai_E_StygianRush_Rush;
                if (rush != null)
                {
                    Ai_E_StygianRush rushSrc = rush.parentActor as Ai_E_StygianRush;
                    if (rushSrc == null)
                    {
                        try { rushSrc = DewResources.GetByType<Ai_E_StygianRush>(ResourceLoadSettings.Light); } catch { }
                    }
                    if (rushSrc != null)
                    {
                        float t = Mathf.Clamp01(rush.NetworkchargeAmount);
                        ScalingValue blended = LerpScalingValue(rushSrc.minDamage, rushSrc.maxDamage, t);
                        return ScalingVector.FromScalingValue(blended, rush.statEntity, rush.effectiveLevel, 1f);
                    }
                }

                Ai_L_SoulKiller_Soul soul = dealer as Ai_L_SoulKiller_Soul;
                if (soul != null && SoulKillerDmgFactorField != null)
                {
                    object val = SoulKillerDmgFactorField.GetValue(soul);
                    if (val is ScalingValue)
                    {
                        return ScalingVector.FromScalingValue((ScalingValue)val, soul.statEntity, soul.effectiveLevel, 1f);
                    }
                }

                Se_M_Charge charge = dealer as Se_M_Charge;
                if (charge != null)
                {
                    Entity caster = charge.info.caster != null ? charge.info.caster : charge.statEntity;
                    return ScalingVector.FromFlatMaxHealthRatio(charge.knockbackDamageHpRatio, caster);
                }

                Ai_Star_Cetus_F_BA_LightningEcho_Lightning echo = dealer as Ai_Star_Cetus_F_BA_LightningEcho_Lightning;
                if (echo != null)
                {
                    DamageInstance parentDmg = echo.parentActor as DamageInstance;
                    if (parentDmg != null)
                    {
                        return ScalingVector.FromScalingValue(parentDmg.dmgFactor, parentDmg.statEntity, parentDmg.effectiveLevel, 1f);
                    }
                    Ai_R_BackOff_Damage prefab = null;
                    try { prefab = DewResources.GetByType<Ai_R_BackOff_Damage>(ResourceLoadSettings.Light); } catch { }
                    if (prefab != null)
                    {
                        return ScalingVector.FromScalingValue(prefab.dmgFactor, echo.statEntity, echo.effectiveLevel, 1f);
                    }
                }

                Ai_Gem_U_GlacialCore_Projectile gcProj = dealer as Ai_Gem_U_GlacialCore_Projectile;
                if (gcProj != null)
                {
                    Gem_U_GlacialCore gc = gcProj.gem as Gem_U_GlacialCore;
                    if (gc == null) gc = IdentityResolver.FindActor<Gem_U_GlacialCore>(gcProj);
                    if (gc != null)
                    {
                        Entity statEnt = gc.owner != null ? (Entity)gc.owner : gcProj.statEntity;
                        return ScalingVector.FromScalingValue(gc.healToDamageRatio, statEnt, gc.effectiveLevel, 1f);
                    }
                }
            }
            catch
            {
            }
            return default(ScalingVector);
        }

        private static ScalingValue LerpScalingValue(ScalingValue a, ScalingValue b, float t)
        {
            ScalingValue s = new ScalingValue();
            s.baseValue = Mathf.Lerp(a.baseValue, b.baseValue, t);
            s.adFactor = Mathf.Lerp(a.adFactor, b.adFactor, t);
            s.apFactor = Mathf.Lerp(a.apFactor, b.apFactor, t);
            s.lvlFactor = Mathf.Lerp(a.lvlFactor, b.lvlFactor, t);
            s.armorFactor = Mathf.Lerp(a.armorFactor, b.armorFactor, t);
            s.addedHpFactor = Mathf.Lerp(a.addedHpFactor, b.addedHpFactor, t);
            s.critPercentageFactor = Mathf.Lerp(a.critPercentageFactor, b.critPercentageFactor, t);
            s.leveling = b.leveling;
            return s;
        }

        private static bool IsFinite(float v)
        {
            return !float.IsNaN(v) && !float.IsInfinity(v);
        }

        private static float SanitizeNonNegative(float v)
        {
            return (!float.IsNaN(v) && !float.IsInfinity(v) && v > 0f) ? v : 0f;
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
