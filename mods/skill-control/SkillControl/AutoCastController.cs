using System;
using System.Collections.Generic;
using System.Reflection;
using Mirror;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    internal sealed class AutoCastController
    {
        private struct ScopeFrame
        {
            public string Source;
            public Entity Owner;
        }

        private sealed class PendingForcedTarget
        {
            public Entity Owner;
            public AbilityTrigger Trigger;
            public Entity ForcedTarget;
            public string InstanceType;
            public string Source;
            public float ExpiresAt;
        }

        // Verified in Dew.Core.dll: AbilityTrigger._isCastByOwnerInput is internal bool, set by ActionCast.Tick before OnCastStart.
        private static readonly FieldInfo IsCastByOwnerInputField =
            typeof(AbilityTrigger).GetField("_isCastByOwnerInput", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        [ThreadStatic]
        private static List<ScopeFrame> _scopeStack;

        private readonly Func<ModConfig> _config;
        private readonly Action<string> _setStatus;
        private readonly List<PendingForcedTarget> _pendingTargets = new List<PendingForcedTarget>();

        public int AutoCastsSeen { get; private set; }
        public int TargetsRewritten { get; private set; }
        public string LastRewrite { get; private set; }

        public AutoCastController(Func<ModConfig> config, Action<string> setStatus)
        {
            _config = config;
            _setStatus = setStatus;
        }

        public void Update()
        {
            float now = Time.unscaledTime;
            for (int i = _pendingTargets.Count - 1; i >= 0; i--)
            {
                PendingForcedTarget p = _pendingTargets[i];
                if (p.ExpiresAt < now || p.Owner == null || EntityCheck.IsNullInactiveDeadOrKnockedOut(p.Owner))
                {
                    _pendingTargets.RemoveAt(i);
                }
            }
        }

        public bool EnterScope(string source, Entity owner)
        {
            ModConfig config = _config();
            if (!config.EnableSkillControl || !CanRewriteOnThisPeer(config)) return false;
            if (_scopeStack == null) _scopeStack = new List<ScopeFrame>(4);
            ScopeFrame frame = new ScopeFrame();
            frame.Source = source;
            frame.Owner = owner;
            _scopeStack.Add(frame);
            return true;
        }

        public void ExitScope()
        {
            if (_scopeStack != null && _scopeStack.Count > 0)
            {
                _scopeStack.RemoveAt(_scopeStack.Count - 1);
            }
        }

        public void RewriteQueuedCast(AbilityTrigger trigger, int configIndex, ref CastInfo info)
        {
            RewriteQueuedCast(trigger, configIndex, ref info, false);
        }

        public void RewriteQueuedCast(AbilityTrigger trigger, int configIndex, ref CastInfo info, bool isOwnerInput)
        {
            ModConfig config = _config();
            if (trigger == null) return;

            // Never touch manual casts; also purge any stale pending MassCleanse target for this owner/trigger!
            if (isOwnerInput)
            {
                Entity manualOwner = info.caster;
                if (manualOwner == null)
                {
                    try { manualOwner = trigger.owner; } catch { }
                }
                ClearPendingForTrigger(manualOwner, trigger);
                return;
            }

            if (!config.EnableSkillControl
                || _scopeStack == null
                || _scopeStack.Count <= 0
                || !CanRewriteOnThisPeer(config))
            {
                return;
            }

            ScopeFrame currentScope = _scopeStack[_scopeStack.Count - 1];
            Entity owner = info.caster ?? currentScope.Owner;
            if (owner == null)
            {
                try { owner = trigger.owner; } catch { }
            }
            if (owner == null) return;

            TriggerConfig tc = GetTriggerConfig(trigger, configIndex);
            // Self-centered CastMethodType.None skills ignore target/point/angle; never count fake rewrites.
            if (tc != null && tc.castMethod.type == CastMethodType.None) return;

            AutoCastsSeen++;
            string techLabel = BuildTechnicalLabel(trigger, configIndex);
            if (MatchesAny(techLabel, config.NeverRewriteKeywords)) return;

            bool isMassCleanse = techLabel.IndexOf("MassCleanse", StringComparison.OrdinalIgnoreCase) >= 0;
            bool forceSelf = config.ForceMassCleanseToSelf && isMassCleanse;

            bool hasValidator = tc != null && tc.targetValidator != null;
            EntityRelation rel = hasValidator ? tc.targetValidator.targets : (EntityRelation)0;
            bool allowsSelf = (rel & EntityRelation.Self) != 0;
            bool allowsAlly = (rel & EntityRelation.Ally) != 0;
            bool allowsFriendly = allowsSelf || allowsAlly;
            bool allowsEnemy = (rel & EntityRelation.Enemy) != 0;
            bool isDirectional = tc != null
                && (tc.castMethod.type == CastMethodType.Arrow || tc.castMethod.type == CastMethodType.Cone);

            // Never hijack strictly enemy-only skills (e.g., Chomp, BeamOfLight, Purgatory, OrbOfLight, RepulsiveShield)
            // unless explicitly forced by ForceMassCleanseToSelf.
            if (!forceSelf && hasValidator && allowsEnemy && !allowsFriendly)
            {
                return;
            }

            bool nativelyFriendly = IsNativelyFriendly(trigger, configIndex);
            bool keywordFriendly = MatchesAny(techLabel, config.FriendlySkillKeywords);
            bool isHybrid = !forceSelf
                && hasValidator
                && allowsEnemy
                && allowsFriendly
                && (HasSupportTag(trigger) || keywordFriendly);

            if (!forceSelf && !nativelyFriendly && !isHybrid && !(keywordFriendly && !allowsEnemy))
            {
                return;
            }

            Entity replacement = null;
            if (forceSelf)
            {
                replacement = owner;
            }
            else if (isHybrid)
            {
                // Enhancement #7 + A3: For true hybrid skills (damage enemies + heal/shield allies),
                // redirect to an injured ally/self ONLY when below HybridAllyHealThreshold; otherwise hit enemies normally!
                bool selfCleanse = config.PreferSelfForCleanse && MatchesAny(techLabel, config.SelfSkillKeywords);
                if (selfCleanse && !isDirectional && IsUsefulCandidate(trigger, configIndex, owner, owner))
                {
                    if (HasCleansableNegativeEffect(owner))
                    {
                        replacement = owner;
                    }
                    else
                    {
                        Entity afflictedAlly = ChooseAfflictedAlly(trigger, configIndex, owner);
                        if (afflictedAlly != null) replacement = afflictedAlly;
                    }
                }
                if (replacement == null)
                {
                    Entity injured = ChooseFriendlyTarget(trigger, configIndex, owner, config, !isDirectional, true);
                    if (injured == null || injured.normalizedHealth >= config.HybridAllyHealThreshold)
                    {
                        return;
                    }
                    replacement = injured;
                }
            }
            else
            {
                // Pure friendly skill.
                if (config.PreferSelfForCleanse && MatchesAny(techLabel, config.SelfSkillKeywords))
                {
                    if (!isDirectional && IsUsefulCandidate(trigger, configIndex, owner, owner))
                    {
                        // A3: If owner has a cleansable negative effect, cleanse self first;
                        // if owner is clean and a teammate is CC'd/debuffed, yield to rescue the teammate!
                        if (HasCleansableNegativeEffect(owner))
                        {
                            replacement = owner;
                        }
                        else
                        {
                            Entity afflictedAlly = ChooseAfflictedAlly(trigger, configIndex, owner);
                            replacement = afflictedAlly != null ? afflictedAlly : owner;
                        }
                    }
                }
                if (replacement == null)
                {
                    replacement = ChooseFriendlyTarget(trigger, configIndex, owner, config, !isDirectional, false);
                }
            }

            // Never violate targetValidator by unconditionally forcing replacement = owner when no valid target exists!
            if (replacement == null) return;
            if (!forceSelf && isDirectional && replacement == owner) return;

            Entity oldTarget = info.target;
            Vector3 desiredPoint = replacement.position;
            float desiredAngle = info.angle;
            bool hasDesiredAngle = false;

            // A3: Predictive leading for moving allies on Arrow/Cone/Point casts using native GetPredictedCastInfoToTarget!
            if (replacement != owner && tc != null
                && (tc.castMethod.type == CastMethodType.Arrow
                    || tc.castMethod.type == CastMethodType.Cone
                    || tc.castMethod.type == CastMethodType.Point))
            {
                try
                {
                    CastInfo pred = trigger.GetPredictedCastInfoToTarget(replacement);
                    if (!float.IsNaN(pred.point.x) && !float.IsNaN(pred.point.z) && !float.IsNaN(pred.angle)
                        && Vector3.Distance(pred.point, replacement.position) <= 18f)
                    {
                        desiredPoint = pred.point;
                        desiredAngle = pred.angle;
                        hasDesiredAngle = true;
                    }
                }
                catch
                {
                }
            }

            bool pointChanged = Vector3.Distance(info.point, desiredPoint) > 0.05f;
            if (oldTarget == replacement && !pointChanged) return;

            info.caster = owner;
            info.target = replacement;
            info.point = desiredPoint;
            if (replacement != owner)
            {
                if (hasDesiredAngle)
                {
                    info.angle = desiredAngle;
                }
                else
                {
                    Vector3 delta = desiredPoint - owner.position;
                    if (delta.sqrMagnitude > 0.0004f)
                    {
                        info.angle = CastInfo.GetAngle(delta);
                    }
                }
            }

            if (forceSelf || isMassCleanse)
            {
                RememberForcedInstance(trigger, configIndex, owner, replacement, currentScope.Source);
            }
            ReportRewrite(currentScope.Source, oldTarget, replacement, techLabel);
        }

        public void ApplyPendingInstanceTarget(AbilityInstance instance)
        {
            ModConfig config = _config();
            if (instance == null || !config.EnableSkillControl || !CanRewriteOnThisPeer(config)) return;

            CastInfo info = instance.info;
            Entity caster = info.caster;
            if (caster == null)
            {
                try { caster = instance.statEntity; } catch { }
            }
            if (caster == null) return;

            AbilityTrigger firstTrigger = null;
            try { firstTrigger = instance.firstTrigger; } catch { }

            // Guard P1-15: NEVER hijack a player's manual cast with a stale pending auto-cast entry!
            if (IsTriggerCastByOwnerInput(firstTrigger))
            {
                ClearPendingForTrigger(caster, firstTrigger);
                return;
            }

            string instanceType = instance.GetType().Name;
            float now = Time.unscaledTime;
            for (int i = _pendingTargets.Count - 1; i >= 0; i--)
            {
                PendingForcedTarget pending = _pendingTargets[i];
                if (pending.ExpiresAt < now || pending.Owner == null)
                {
                    _pendingTargets.RemoveAt(i);
                    continue;
                }
                if (pending.Owner != caster || !TypeMatches(instanceType, pending.InstanceType)) continue;
                if (pending.Trigger != null && firstTrigger != null && !ReferenceEquals(pending.Trigger, firstTrigger)) continue;

                _pendingTargets.RemoveAt(i);
                Entity target = pending.ForcedTarget != null && !EntityCheck.IsNullInactiveDeadOrKnockedOut(pending.ForcedTarget)
                    ? pending.ForcedTarget
                    : caster;
                Entity oldTarget = info.target;
                info.caster = caster;
                info.target = target;
                info.point = target.position;
                if (target != caster)
                {
                    Vector3 delta = target.position - caster.position;
                    if (delta.sqrMagnitude > 0.0004f)
                    {
                        info.angle = CastInfo.GetAngle(delta);
                    }
                }
                instance.info = info;
                ReportRewrite(pending.Source, oldTarget, target, pending.InstanceType + " / " + pending.Source);
                return;
            }
        }

        public void ResetCounters()
        {
            AutoCastsSeen = 0;
            TargetsRewritten = 0;
            LastRewrite = string.Empty;
            _pendingTargets.Clear();
        }

        private static bool IsNativelyFriendly(AbilityTrigger trigger, int configIndex)
        {
            try
            {
                TriggerConfig tc = GetTriggerConfig(trigger, configIndex);
                if (tc == null) return false;
                if (tc.castMethod.type == CastMethodType.None) return false;
                if (tc.targetValidator == null) return false;

                EntityRelation rel = tc.targetValidator.targets;
                bool allowsFriendly = (rel & (EntityRelation.Self | EntityRelation.Ally)) != 0;
                bool allowsEnemy = (rel & EntityRelation.Enemy) != 0;
                if (allowsEnemy && !allowsFriendly) return false;
                return allowsFriendly && !allowsEnemy;
            }
            catch
            {
                return false;
            }
        }

        private static bool HasSupportTag(AbilityTrigger trigger)
        {
            SkillTrigger st = trigger as SkillTrigger;
            if (st == null) return false;
            try
            {
                int tags = (int)st.tags;
                return (tags & ((int)DescriptionTags.Heal | (int)DescriptionTags.Shield)) != 0;
            }
            catch
            {
                return false;
            }
        }

        private static TriggerConfig GetTriggerConfig(AbilityTrigger trigger, int configIndex)
        {
            try
            {
                if (trigger == null || trigger.configs == null || configIndex < 0 || configIndex >= trigger.configs.Length)
                {
                    return null;
                }
                return trigger.configs[configIndex];
            }
            catch
            {
                return null;
            }
        }

        private static bool IsTriggerCastByOwnerInput(AbilityTrigger trigger)
        {
            if (trigger == null || IsCastByOwnerInputField == null) return false;
            try
            {
                object val = IsCastByOwnerInputField.GetValue(trigger);
                return val is bool && (bool)val;
            }
            catch
            {
                return false;
            }
        }

        private void ClearPendingForTrigger(Entity owner, AbilityTrigger trigger)
        {
            if (owner == null && trigger == null) return;
            for (int i = _pendingTargets.Count - 1; i >= 0; i--)
            {
                PendingForcedTarget p = _pendingTargets[i];
                bool ownerMatch = owner != null && p.Owner == owner;
                bool triggerMatch = trigger != null && p.Trigger != null && ReferenceEquals(p.Trigger, trigger);
                if (triggerMatch || (ownerMatch && (trigger == null || p.Trigger == null)))
                {
                    _pendingTargets.RemoveAt(i);
                }
            }
        }

        private void RememberForcedInstance(AbilityTrigger trigger, int configIndex, Entity owner, Entity forcedTarget, string scopeSource)
        {
            try
            {
                TriggerConfig triggerConfig = GetTriggerConfig(trigger, configIndex);
                if (triggerConfig == null || triggerConfig.spawnedInstance == null) return;
                string instanceType = triggerConfig.spawnedInstance.GetType().Name;
                if (instanceType.IndexOf("MassCleanse", StringComparison.OrdinalIgnoreCase) < 0) return;

                ClearPendingForTrigger(owner, trigger);
                _pendingTargets.Add(new PendingForcedTarget
                {
                    Owner = owner,
                    Trigger = trigger,
                    ForcedTarget = forcedTarget,
                    InstanceType = instanceType,
                    Source = string.IsNullOrEmpty(scopeSource) ? "AutoCast" : scopeSource,
                    ExpiresAt = Time.unscaledTime + 3f,
                });
            }
            catch
            {
            }
        }

        private static Entity ChooseFriendlyTarget(
            AbilityTrigger trigger,
            int configIndex,
            Entity owner,
            ModConfig config,
            bool allowSelfCandidate,
            bool alwaysPreferLowestHp)
        {
            List<Entity> heroes = new List<Entity>();
            if (allowSelfCandidate)
            {
                AddCandidate(heroes, owner);
            }
            try
            {
                if (DewPlayer.gamePlayers != null)
                {
                    for (int i = 0; i < DewPlayer.gamePlayers.Count; i++)
                    {
                        DewPlayer player = DewPlayer.gamePlayers[i];
                        if (player == null) continue;
                        Entity ent = player.hero ?? player.controllingEntity;
                        if (!allowSelfCandidate && ent == owner) continue;
                        AddCandidate(heroes, ent);
                    }
                }
            }
            catch { }

            bool preferLowHp = alwaysPreferLowestHp || config.PreferLowestHealthAlly;
            Entity bestHero = PickBestCandidate(trigger, configIndex, owner, heroes, preferLowHp);
            if (bestHero != null) return bestHero;

            // Secondary fallback: allied Summons (e.g., Nachia summons) when targetValidator accepts them.
            List<Entity> summons = new List<Entity>();
            try
            {
                ActorManager am = ActorManager.instance;
                if (am != null && am.allEntities != null)
                {
                    foreach (Entity e in am.allEntities)
                    {
                        if (e == null || e == owner || !(e is Summon)) continue;
                        if (owner.GetRelation(e) != EntityRelation.Ally) continue;
                        AddCandidate(summons, e);
                    }
                }
            }
            catch { }

            return PickBestCandidate(trigger, configIndex, owner, summons, preferLowHp);
        }

        private static Entity ChooseAfflictedAlly(AbilityTrigger trigger, int configIndex, Entity owner)
        {
            List<Entity> allies = new List<Entity>();
            try
            {
                if (DewPlayer.gamePlayers != null)
                {
                    for (int i = 0; i < DewPlayer.gamePlayers.Count; i++)
                    {
                        DewPlayer player = DewPlayer.gamePlayers[i];
                        if (player == null) continue;
                        Entity ent = player.hero ?? player.controllingEntity;
                        if (ent == null || ent == owner) continue;
                        if (!IsUsefulCandidate(trigger, configIndex, owner, ent)) continue;
                        AddCandidate(allies, ent);
                    }
                }
            }
            catch { }

            if (allies.Count == 0) return null;

            bool[] hasDebuff = new bool[allies.Count];
            bool[] hasHardCc = new bool[allies.Count];
            float[] allyHp = new float[allies.Count];
            for (int i = 0; i < allies.Count; i++)
            {
                hasDebuff[i] = HasCleansableNegativeEffect(allies[i]);
                hasHardCc[i] = HasHardCrowdControl(allies[i]);
                allyHp[i] = allies[i].normalizedHealth;
            }

            int pick = AutoCastTargetingRules.SelectCleanseCandidateIndex(false, hasDebuff, hasHardCc, allyHp);
            return (pick >= 0 && pick < allies.Count) ? allies[pick] : null;
        }

        /// <summary>
        /// A3: IL-verified cleanse predicate matching Ai_E_MassCleanse::OnCreate.
        /// </summary>
        internal static bool HasCleansableNegativeEffect(Entity entity)
        {
            if (entity == null || entity.Status == null) return false;
            try
            {
                EntityStatus st = entity.Status;
                if (st.hasStun || st.hasRoot || st.hasSilence || st.hasSlow || st.hasBlind || st.hasCripple || st.hasArmorReduction)
                {
                    return true;
                }
                if (st.statusEffects != null)
                {
                    for (int i = 0; i < st.statusEffects.Count; i++)
                    {
                        StatusEffect se = st.statusEffects[i];
                        if (se == null || ActorCheck.IsNullOrInactive(se)) continue;
                        if (se is CurseStatusEffect || se.isCleansable || se is ElementalStatusEffect) return true;
                        Se_GenericEffectContainer container = se as Se_GenericEffectContainer;
                        if (container != null && container.effect != null && ((uint)container.effect.mask & 1179897u) != 0u)
                        {
                            return true;
                        }
                        if (string.Equals(se.GetType().Name, "Se_MirageSkin_Delusion_Delusional", StringComparison.Ordinal))
                        {
                            return true;
                        }
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static bool HasHardCrowdControl(Entity entity)
        {
            if (entity == null || entity.Status == null) return false;
            try
            {
                EntityStatus st = entity.Status;
                return st.hasStun || st.hasRoot || st.hasSilence;
            }
            catch
            {
                return false;
            }
        }

        private static float GetNormalizedShield(Entity entity)
        {
            if (entity == null || entity.Status == null) return 0f;
            try
            {
                float maxHp = entity.Status.maxHealth;
                if (maxHp <= 0.01f) return 0f;
                return Math.Max(0f, entity.Status.currentShield / maxHp);
            }
            catch
            {
                return 0f;
            }
        }

        private static Entity PickBestCandidate(
            AbilityTrigger trigger,
            int configIndex,
            Entity owner,
            List<Entity> candidates,
            bool preferLowestHealth)
        {
            Entity best = null;
            float bestHp = float.MaxValue;
            float bestShield = float.MaxValue;
            float bestDist = float.MaxValue;

            for (int i = 0; i < candidates.Count; i++)
            {
                Entity candidate = candidates[i];
                if (!IsUsefulCandidate(trigger, configIndex, owner, candidate)) continue;

                float hp = candidate.normalizedHealth;
                float shieldRatio = GetNormalizedShield(candidate);
                float dist = Vector3.Distance(owner.position, candidate.position);

                if (best == null || AutoCastTargetingRules.CompareFriendlyCandidates(
                    hp, shieldRatio, dist, bestHp, bestShield, bestDist, preferLowestHealth) < 0)
                {
                    best = candidate;
                    bestHp = hp;
                    bestShield = shieldRatio;
                    bestDist = dist;
                }
            }
            return best;
        }

        private static bool IsUsefulCandidate(AbilityTrigger trigger, int configIndex, Entity owner, Entity candidate)
        {
            if (owner == null || EntityCheck.IsNullInactiveDeadOrKnockedOut(candidate)) return false;

            EntityRelation relation = owner.GetRelation(candidate);
            if (relation != EntityRelation.Self && relation != EntityRelation.Ally) return false;

            try
            {
                TriggerConfig tc = GetTriggerConfig(trigger, configIndex);
                if (tc != null && tc.targetValidator != null && !tc.targetValidator.Evaluate(owner, candidate))
                {
                    return false;
                }
                if (candidate != owner)
                {
                    return trigger.IsTargetInRange(candidate);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void AddCandidate(List<Entity> candidates, Entity candidate)
        {
            if (candidate == null || candidates.Contains(candidate)) return;
            candidates.Add(candidate);
        }

        private static string BuildTechnicalLabel(AbilityTrigger trigger, int configIndex)
        {
            List<string> parts = new List<string>();
            parts.Add(trigger.GetType().Name);
            SkillTrigger skill = trigger as SkillTrigger;
            if (skill != null)
            {
                try { parts.Add(skill.skillType.ToString()); } catch { }
            }
            try
            {
                TriggerConfig config = GetTriggerConfig(trigger, configIndex);
                if (config != null)
                {
                    if (config.spawnedInstance != null) parts.Add(config.spawnedInstance.GetType().Name);
                    if (config.appliedStatusEffect != null) parts.Add(config.appliedStatusEffect.GetType().Name);
                }
            }
            catch { }
            return string.Join(" / ", parts.ToArray());
        }

        private void ReportRewrite(string scopeSource, Entity oldTarget, Entity replacement, string label)
        {
            TargetsRewritten++;
            LastRewrite = string.Format(
                "{0}: {1} -> {2} ({3})",
                string.IsNullOrEmpty(scopeSource) ? "AutoCast" : scopeSource,
                EntityName(oldTarget),
                EntityName(replacement),
                label);
            _setStatus(LastRewrite);
            if (_config().ShowRewriteNotifications) Debug.Log("[ShapeOfDreamsSkillControl] " + LastRewrite);
        }

        private static string EntityName(Entity entity)
        {
            if (entity == null) return "none";
            try { return entity.GetActorReadableName(); }
            catch { return entity.GetType().Name; }
        }

        private static bool MatchesAny(string label, string csv)
        {
            if (string.IsNullOrEmpty(label) || string.IsNullOrEmpty(csv)) return false;
            string[] values = csv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < values.Length; i++)
            {
                string value = values[i].Trim();
                if (value.Length > 0 && label.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        private static bool TypeMatches(string actual, string expected)
        {
            return string.Equals(actual, expected, StringComparison.Ordinal)
                || (actual.IndexOf("MassCleanse", StringComparison.OrdinalIgnoreCase) >= 0
                    && expected.IndexOf("MassCleanse", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public void ClearTransientState()
        {
            _pendingTargets.Clear();
            if (_scopeStack != null) _scopeStack.Clear();
        }

        private static bool CanRewriteOnThisPeer(ModConfig config)
        {
            if (ShapeOfDreamsSkillControl.IsHostingCrossPlayLobby()) return false;
            if (!config.AutoCastServerOnly) return true;
            try { return NetworkServer.active || !NetworkClient.active; }
            catch { return true; }
        }
    }

    /// <summary>
    /// A3: Pure-C# friendly targeting rules (cleanse-yield and full-HP shield/distance tie-breaker), unit-testable without Unity.
    /// </summary>
    public static class AutoCastTargetingRules
    {
        /// <summary>
        /// Returns -1 if owner should cleanse self (or no afflicted ally exists), or the index [0..N-1] of the highest-priority
        /// afflicted ally to rescue (prioritizing Hard CC first, then lowest normalized HP).
        /// </summary>
        public static int SelectCleanseCandidateIndex(bool selfHasDebuff, bool[] allyHasDebuff, bool[] allyHasHardCc, float[] allyHp)
        {
            if (selfHasDebuff || allyHasDebuff == null || allyHasDebuff.Length == 0) return -1;

            int bestIdx = -1;
            bool bestHardCc = false;
            float bestHp = float.MaxValue;

            for (int i = 0; i < allyHasDebuff.Length; i++)
            {
                if (!allyHasDebuff[i]) continue;
                bool hardCc = allyHasHardCc != null && i < allyHasHardCc.Length && allyHasHardCc[i];
                float hp = (allyHp != null && i < allyHp.Length) ? allyHp[i] : 1f;

                if (bestIdx < 0
                    || (hardCc && !bestHardCc)
                    || (hardCc == bestHardCc && hp < bestHp - 0.005f))
                {
                    bestIdx = i;
                    bestHardCc = hardCc;
                    bestHp = hp;
                }
            }
            return bestIdx;
        }

        /// <summary>
        /// Compares candidate A vs B (&lt; 0 means A is preferred).
        /// When preferLowestHealth is true: lowest HP first; on tie within 1%, lower shield ratio wins; then closer distance.
        /// </summary>
        public static int CompareFriendlyCandidates(
            float hpA,
            float shieldRatioA,
            float distA,
            float hpB,
            float shieldRatioB,
            float distB,
            bool preferLowestHealth)
        {
            if (preferLowestHealth)
            {
                if (Math.Abs(hpA - hpB) > 0.01f) return hpA < hpB ? -1 : 1;
                if (Math.Abs(shieldRatioA - shieldRatioB) > 0.01f) return shieldRatioA < shieldRatioB ? -1 : 1;
                if (Math.Abs(distA - distB) > 0.05f) return distA < distB ? -1 : 1;
                return 0;
            }
            if (Math.Abs(distA - distB) > 0.05f) return distA < distB ? -1 : 1;
            if (Math.Abs(hpA - hpB) > 0.01f) return hpA < hpB ? -1 : 1;
            return shieldRatioA < shieldRatioB ? -1 : (shieldRatioA > shieldRatioB ? 1 : 0);
        }
    }
}
