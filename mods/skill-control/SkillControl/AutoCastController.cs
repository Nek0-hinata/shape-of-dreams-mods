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
                // Enhancement #7: For true hybrid skills (damage enemies + heal/shield allies),
                // redirect to an injured ally/self ONLY when below HybridAllyHealThreshold; otherwise hit enemies normally!
                bool selfCleanse = config.PreferSelfForCleanse && MatchesAny(techLabel, config.SelfSkillKeywords);
                if (selfCleanse && !isDirectional && IsUsefulCandidate(trigger, configIndex, owner, owner))
                {
                    replacement = owner;
                }
                else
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
                        replacement = owner;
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
            bool pointChanged = Vector3.Distance(info.point, replacement.position) > 0.05f;
            if (oldTarget == replacement && !pointChanged) return;

            info.caster = owner;
            info.target = replacement;
            info.point = replacement.position;
            if (replacement != owner)
            {
                Vector3 delta = replacement.position - owner.position;
                if (delta.sqrMagnitude > 0.0004f)
                {
                    info.angle = CastInfo.GetAngle(delta);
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

        private static Entity PickBestCandidate(
            AbilityTrigger trigger,
            int configIndex,
            Entity owner,
            List<Entity> candidates,
            bool preferLowestHealth)
        {
            Entity best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < candidates.Count; i++)
            {
                Entity candidate = candidates[i];
                if (!IsUsefulCandidate(trigger, configIndex, owner, candidate)) continue;
                float score = preferLowestHealth
                    ? candidate.normalizedHealth
                    : Vector3.Distance(owner.position, candidate.position);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = candidate;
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

        private static bool CanRewriteOnThisPeer(ModConfig config)
        {
            if (!config.AutoCastServerOnly) return true;
            try { return NetworkServer.active || !NetworkClient.active; }
            catch { return true; }
        }
    }
}
