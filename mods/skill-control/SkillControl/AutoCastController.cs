using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    internal sealed class AutoCastController
    {
        private sealed class PendingForcedTarget
        {
            public Entity Owner;
            public Entity ForcedTarget;
            public string InstanceType;
            public string Source;
            public float ExpiresAt;
        }

        [ThreadStatic]
        private static int _scopeDepth;

        [ThreadStatic]
        private static string _scopeSource;

        [ThreadStatic]
        private static Entity _scopeOwner;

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
                if (_pendingTargets[i].ExpiresAt < now || _pendingTargets[i].Owner == null)
                {
                    _pendingTargets.RemoveAt(i);
                }
            }
        }

        public bool EnterScope(string source, Entity owner)
        {
            ModConfig config = _config();
            if (!config.EnableSkillControl || !CanRewriteOnThisPeer(config)) return false;
            _scopeDepth++;
            _scopeSource = source;
            _scopeOwner = owner;
            return true;
        }

        public void ExitScope()
        {
            if (_scopeDepth > 0) _scopeDepth--;
            if (_scopeDepth == 0)
            {
                _scopeSource = null;
                _scopeOwner = null;
            }
        }

        public void RewriteQueuedCast(AbilityTrigger trigger, int configIndex, ref CastInfo info)
        {
            ModConfig config = _config();
            if (!config.EnableSkillControl || _scopeDepth <= 0 || trigger == null || !CanRewriteOnThisPeer(config)) return;

            Entity owner = info.caster ?? _scopeOwner;
            if (owner == null)
            {
                try { owner = trigger.owner; } catch { }
            }
            if (owner == null) return;

            AutoCastsSeen++;
            string techLabel = BuildTechnicalLabel(trigger, configIndex);
            if (MatchesAny(techLabel, config.NeverRewriteKeywords)) return;

            bool forceSelf = config.ForceMassCleanseToSelf
                && techLabel.IndexOf("MassCleanse", StringComparison.OrdinalIgnoreCase) >= 0;
            bool friendly = forceSelf
                || IsNativelyFriendly(trigger, configIndex)
                || MatchesAny(techLabel, config.FriendlySkillKeywords);
            if (!friendly) return;

            Entity replacement;
            if (forceSelf || (config.PreferSelfForCleanse && MatchesAny(techLabel, config.SelfSkillKeywords)))
            {
                replacement = owner;
            }
            else
            {
                replacement = ChooseFriendlyTarget(trigger, configIndex, owner, config);
            }
            if (replacement == null) replacement = owner;

            Entity oldTarget = info.target;
            bool pointChanged = Vector3.Distance(info.point, replacement.position) > 0.05f;
            if (oldTarget == replacement && !pointChanged) return;

            info.caster = owner;
            info.target = replacement;
            info.point = replacement.position;
            info.angle = CastInfo.GetAngle(replacement.position - owner.position);
            if (forceSelf || techLabel.IndexOf("MassCleanse", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                RememberForcedInstance(trigger, configIndex, owner, replacement);
            }
            ReportRewrite(oldTarget, replacement, techLabel);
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

            string instanceType = instance.GetType().Name;
            float now = Time.unscaledTime;
            for (int i = _pendingTargets.Count - 1; i >= 0; i--)
            {
                PendingForcedTarget pending = _pendingTargets[i];
                if (pending.ExpiresAt < now)
                {
                    _pendingTargets.RemoveAt(i);
                    continue;
                }
                if (pending.Owner != caster || !TypeMatches(instanceType, pending.InstanceType)) continue;

                _pendingTargets.RemoveAt(i);
                Entity target = pending.ForcedTarget != null && !EntityCheck.IsNullInactiveDeadOrKnockedOut(pending.ForcedTarget)
                    ? pending.ForcedTarget
                    : caster;
                Entity oldTarget = info.target;
                info.caster = caster;
                info.target = target;
                info.point = target.position;
                info.angle = target == caster ? 0f : CastInfo.GetAngle(target.position - caster.position);
                instance.info = info;
                ReportRewrite(oldTarget, target, pending.InstanceType + " / " + pending.Source);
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
                if (trigger.configs != null && configIndex >= 0 && configIndex < trigger.configs.Length)
                {
                    TriggerConfig tc = trigger.configs[configIndex];
                    if (tc != null && tc.targetValidator != null)
                    {
                        EntityRelation rel = tc.targetValidator.targets;
                        bool allowsFriendly = (rel & (EntityRelation.Self | EntityRelation.Ally)) != 0;
                        bool allowsEnemy = (rel & EntityRelation.Enemy) != 0;
                        if (allowsFriendly && !allowsEnemy) return true;
                    }
                }
                SkillTrigger st = trigger as SkillTrigger;
                if (st != null)
                {
                    int tags = (int)st.tags;
                    bool isSupport = (tags & ((int)DescriptionTags.Heal | (int)DescriptionTags.Shield)) != 0;
                    bool isAttack = (tags & (int)DescriptionTags.Attack) != 0;
                    if (isSupport && !isAttack) return true;
                }
            }
            catch
            {
            }
            return false;
        }

        private void RememberForcedInstance(AbilityTrigger trigger, int configIndex, Entity owner, Entity forcedTarget)
        {
            try
            {
                if (trigger.configs == null || configIndex < 0 || configIndex >= trigger.configs.Length) return;
                TriggerConfig triggerConfig = trigger.configs[configIndex];
                if (triggerConfig == null || triggerConfig.spawnedInstance == null) return;
                string instanceType = triggerConfig.spawnedInstance.GetType().Name;
                if (instanceType.IndexOf("MassCleanse", StringComparison.OrdinalIgnoreCase) < 0) return;

                _pendingTargets.Add(new PendingForcedTarget
                {
                    Owner = owner,
                    ForcedTarget = forcedTarget,
                    InstanceType = instanceType,
                    Source = string.IsNullOrEmpty(_scopeSource) ? "AutoCast" : _scopeSource,
                    ExpiresAt = Time.unscaledTime + 6f,
                });
            }
            catch
            {
            }
        }

        private static Entity ChooseFriendlyTarget(AbilityTrigger trigger, int configIndex, Entity owner, ModConfig config)
        {
            List<Entity> candidates = new List<Entity>();
            AddCandidate(candidates, owner);
            try
            {
                if (DewPlayer.gamePlayers != null)
                {
                    for (int i = 0; i < DewPlayer.gamePlayers.Count; i++)
                    {
                        DewPlayer player = DewPlayer.gamePlayers[i];
                        if (player == null) continue;
                        AddCandidate(candidates, player.hero ?? player.controllingEntity);
                    }
                }
            }
            catch { }

            Entity best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < candidates.Count; i++)
            {
                Entity candidate = candidates[i];
                if (!IsUsefulCandidate(trigger, configIndex, owner, candidate)) continue;
                float score = config.PreferLowestHealthAlly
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
                if (trigger.configs != null && configIndex >= 0 && configIndex < trigger.configs.Length)
                {
                    TriggerConfig tc = trigger.configs[configIndex];
                    if (tc != null && tc.targetValidator != null && !tc.targetValidator.Evaluate(owner, candidate))
                    {
                        return false;
                    }
                }
                return trigger.IsTargetInRange(candidate);
            }
            catch
            {
                return true;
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
                if (trigger.configs != null && configIndex >= 0 && configIndex < trigger.configs.Length)
                {
                    TriggerConfig config = trigger.configs[configIndex];
                    if (config != null)
                    {
                        if (config.spawnedInstance != null) parts.Add(config.spawnedInstance.GetType().Name);
                        if (config.appliedStatusEffect != null) parts.Add(config.appliedStatusEffect.GetType().Name);
                    }
                }
            }
            catch { }
            return string.Join(" / ", parts.ToArray());
        }

        private void ReportRewrite(Entity oldTarget, Entity replacement, string label)
        {
            TargetsRewritten++;
            LastRewrite = string.Format(
                "{0}: {1} -> {2} ({3})",
                string.IsNullOrEmpty(_scopeSource) ? "AutoCast" : _scopeSource,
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
