using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;

namespace ShapeOfDreamsSkillControl
{
    internal static class IdentityResolver
    {
        private static readonly Dictionary<Type, Func<object, Actor>[]> ActorGetterCache =
            new Dictionary<Type, Func<object, Actor>[]>();

        private static readonly FieldInfo ReactionActorsField = typeof(ReactionChain).GetField(
            "_actors",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static readonly FieldInfo DamageModifyFlagsField = typeof(DamageData).GetField(
            "_modifyFlags",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static readonly FieldInfo ActorFlagsListField =
            DamageModifyFlagsField == null
                ? null
                : DamageModifyFlagsField.FieldType.GetField(
                    "_flags",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static readonly Func<ReactionChain, List<Actor>> GetReactionActorsFast = BuildReactionActorsGetter();
        private static readonly Func<DamageData, object> GetModifyFlagsFast = BuildModifyFlagsGetter();
        private static readonly Func<object, IList> GetFlagsListFast = BuildFlagsListGetter();

        public static bool HasModifyFlags(DamageData data)
        {
            if (DamageModifyFlagsField == null || ActorFlagsListField == null)
            {
                return false;
            }
            try
            {
                object boxedFlags = GetModifyFlagsFast != null
                    ? GetModifyFlagsFast(data)
                    : DamageModifyFlagsField.GetValue(data);
                if (boxedFlags == null)
                {
                    return false;
                }
                IList list = GetFlagsListFast != null
                    ? GetFlagsListFast(boxedFlags)
                    : (ActorFlagsListField.GetValue(boxedFlags) as IList);
                return list != null && list.Count > 0;
            }
            catch
            {
                return false;
            }
        }

        internal static bool HasChainActors(ReactionChain chain)
        {
            List<Actor> actors = GetChainActors(chain);
            return actors != null && actors.Count > 0;
        }

        public static SourceIdentity Resolve(Actor actor, ReactionChain chain, bool isAmountDerived)
        {
            SourceIdentity result = new SourceIdentity();
            result.IsAmountDerived = isAmountDerived;
            if (actor == null)
            {
                result.PlayerName = Loc.T("环境", "Environment");
                result.SkillName = Loc.T("未知来源", "Unknown source");
                result.RootSkillName = result.SkillName;
                return result;
            }

            DewPlayer player = ResolvePlayer(actor);
            if (player != null)
            {
                result.PlayerKey = PlayerKey(player);
                result.PlayerName = SafePlayerName(player);
            }
            else
            {
                result.PlayerName = Loc.T("环境", "Environment");
            }

            SkillTrigger skill = FindActor<SkillTrigger>(actor);
            Gem gem = FindActor<Gem>(actor);
            AbilityInstance ability = FindActor<AbilityInstance>(actor);
            StatusEffect status = FindActor<StatusEffect>(actor);

            if (gem == null && ability != null)
            {
                try { gem = ability.gem; } catch { }
            }
            if (skill == null && gem != null)
            {
                try { skill = gem.skill; } catch { }
            }

            bool isBasicAttack = IsBasicAttackActor(actor);
            if (skill != null)
            {
                result.SkillKey = TypeKey(skill.GetType());
                result.SkillConfigIndex = SafeSkillConfigIndex(skill);
                result.SkillName = LocalizeSkill(skill, result.SkillConfigIndex);
                result.SkillLevel = SafeSkillLevel(skill);
                result.SkillSlot = SafeSkillSlot(skill);
            }
            else if (isBasicAttack)
            {
                result.SkillKey = "builtin:basic_attack";
                result.SkillName = Loc.T("普通攻击", "Basic attack");
                result.SkillSlot = SkillSlotIds.BasicAttack;
            }
            else
            {
                result.SkillKey = TypeKey(actor.GetType());
                result.SkillName = ReadableActorName(actor);
            }

            if (gem != null)
            {
                result.SecondaryKey = TypeKey(gem.GetType());
                result.SecondaryName = LocalizeGem(gem);
                result.GemQuality = SafeGemQuality(gem);
                result.GemInstanceId = SafeInstanceId(gem);
            }
            else if (status != null && status != skill)
            {
                result.SecondaryKey = TypeKey(status.GetType());
                result.SecondaryName = LocalizeStatus(status);
            }
            else if (ability != null && ability != skill && !isBasicAttack)
            {
                string readable = TryLocalizedActorName(ability);
                if (!string.IsNullOrEmpty(readable)
                    && !string.Equals(readable, result.SkillName, StringComparison.OrdinalIgnoreCase))
                {
                    result.SecondaryKey = TypeKey(ability.GetType());
                    result.SecondaryName = readable;
                }
                result.SkillLevel = Math.Max(result.SkillLevel, SafeAbilityLevel(ability));
            }
            else if (actor != skill && !isBasicAttack)
            {
                string readable = TryLocalizedActorName(actor);
                if (!string.IsNullOrEmpty(readable)
                    && !string.Equals(readable, result.SkillName, StringComparison.OrdinalIgnoreCase))
                {
                    result.SecondaryKey = TypeKey(actor.GetType());
                    result.SecondaryName = readable;
                }
            }

            result.TechnicalName = actor.GetType().Name;
            if (ability != null && actor != ability)
            {
                result.TechnicalName += " > " + ability.GetType().Name;
            }
            if (string.IsNullOrEmpty(result.SkillName) || result.SkillName == "Unknown")
            {
                result.SkillName = CleanTypeName(actor.GetType().Name);
            }

            SkillTrigger rootSkill = FindRootSkillFromChain(chain);
            bool hasChainActors = HasChainActors(chain);
            if (rootSkill == null)
            {
                rootSkill = skill;
            }
            if (rootSkill != null)
            {
                result.RootSkillKey = TypeKey(rootSkill.GetType());
                result.RootSkillConfigIndex = SafeSkillConfigIndex(rootSkill);
                result.RootSkillName = LocalizeSkill(rootSkill, result.RootSkillConfigIndex);
                result.RootSkillSlot = SafeSkillSlot(rootSkill);
                result.RootSkillInstanceId = SafeInstanceId(rootSkill);
            }
            else if (isBasicAttack)
            {
                result.RootSkillKey = "builtin:basic_attack";
                result.RootSkillName = Loc.T("普通攻击", "Basic attack");
                result.RootSkillSlot = SkillSlotIds.BasicAttack;
            }
            else
            {
                result.RootSkillKey = result.SkillKey;
                result.RootSkillConfigIndex = result.SkillConfigIndex;
                result.RootSkillName = result.SkillName;
                result.RootSkillSlot = result.SkillSlot;
            }

            // Skill-owned StatusEffects / DoTs (with no gem origin and no external chain) are direct skill damage!
            bool isGemSource = gem != null;
            bool isSkillOwnedStatus = status != null
                && !isGemSource
                && !hasChainActors
                && skill != null
                && FindActor<SkillTrigger>(status) == skill;

            result.IsReactionProc = isGemSource || hasChainActors || (status != null && !isSkillOwnedStatus);
            return result;
        }

        public static void ResolveProcessorSource(
            object processorTarget,
            out string sourceKey,
            out string sourceName,
            out string techName,
            out int gemInstanceId,
            out string gemTypeName)
        {
            gemInstanceId = 0;
            gemTypeName = string.Empty;

            Actor sourceActor = FindActorInObject(processorTarget);
            Type targetType = processorTarget == null ? null : processorTarget.GetType();
            techName = targetType == null ? "UnknownProcessor" : targetType.Name;

            if (sourceActor == null)
            {
                sourceKey = "proc:" + TypeKey(targetType);
                sourceName = CleanTypeName(techName);
                return;
            }

            Gem gem = sourceActor as Gem;
            if (gem != null)
            {
                gemInstanceId = SafeInstanceId(gem);
                gemTypeName = gem.GetType().Name;
                int slot = SkillSlotIds.Unknown;
                try
                {
                    if (gem.skill != null)
                    {
                        slot = (int)gem.skill.skillType;
                    }
                }
                catch
                {
                }
                sourceKey = "gem:" + TypeKey(gem.GetType()) + "@slot:" + slot;
                sourceName = LocalizeGem(gem);
                return;
            }

            SkillTrigger skill = sourceActor as SkillTrigger;
            if (skill != null)
            {
                sourceKey = "skill:" + TypeKey(skill.GetType());
                sourceName = LocalizeSkill(skill, SafeSkillConfigIndex(skill));
                return;
            }

            StarEffect star = sourceActor as StarEffect;
            if (star != null)
            {
                sourceKey = "star:" + TypeKey(star.GetType());
                sourceName = LocalizeStar(star);
                return;
            }

            StatusEffect status = sourceActor as StatusEffect;
            if (status != null)
            {
                sourceKey = "status:" + TypeKey(status.GetType());
                sourceName = LocalizeStatus(status);
                return;
            }

            sourceKey = "actor:" + TypeKey(sourceActor.GetType());
            sourceName = ReadableActorName(sourceActor);
        }

        internal static string LocalizeModifierSourceKey(string sourceKey, string fallback)
        {
            if (string.IsNullOrEmpty(sourceKey))
            {
                return CleanDisplayName(fallback);
            }
            if (sourceKey.StartsWith("gem:", StringComparison.Ordinal))
            {
                string raw = sourceKey.Substring(4);
                int at = raw.IndexOf('@');
                if (at >= 0) raw = raw.Substring(0, at);
                string loc = LocalizeSecondaryKey(raw, string.Empty);
                if (!string.IsNullOrEmpty(loc)) return loc;
            }
            else if (sourceKey.StartsWith("skill:", StringComparison.Ordinal))
            {
                return LocalizeSkillKey(sourceKey.Substring(6), 0, fallback);
            }
            else if (sourceKey.StartsWith("star:", StringComparison.Ordinal))
            {
                string id = ExtractIdentifier(sourceKey.Substring(5));
                try
                {
                    Type t = Dew.GetTypeFromShortName(id);
                    if (t != null)
                    {
                        string v = DewLocalization.GetStarName(t);
                        if (!string.IsNullOrEmpty(v) && !LooksTechnical(v)) return v;
                    }
                }
                catch
                {
                }
            }
            else if (sourceKey.StartsWith("status:", StringComparison.Ordinal))
            {
                string id = ExtractIdentifier(sourceKey.Substring(7));
                string elm = LocalizeElementStatusName(id);
                if (!string.IsNullOrEmpty(elm)) return elm;
                try
                {
                    Type t = Dew.GetTypeFromShortName(id);
                    if (t != null)
                    {
                        string v = DewLocalization.GetStarName(t);
                        if (!string.IsNullOrEmpty(v) && !LooksTechnical(v)) return v;
                    }
                }
                catch
                {
                }
            }
            return CleanDisplayName(fallback);
        }

        internal static string LocalizeSupportSource(
            string skillKey,
            int configIndex,
            string secondaryKey,
            bool isTaken,
            string fallback)
        {
            if (isTaken)
            {
                return Loc.T("承伤与护盾吸收", "Damage taken & absorbed");
            }
            if (!string.IsNullOrEmpty(skillKey))
            {
                string source = LocalizeSkillKey(skillKey, configIndex, fallback);
                string secondary = LocalizeSecondaryKey(secondaryKey, string.Empty);
                if (!string.IsNullOrEmpty(secondary) && !SameDisplayName(source, secondary))
                {
                    source += " / " + secondary;
                }
                return source;
            }
            return CleanDisplayName(fallback);
        }

        public static DewPlayer AsHumanPlayer(DewPlayer player)
        {
            if (player == null) return null;
            try { return player.isHumanPlayer ? player : null; }
            catch { return null; }
        }

        public static DewPlayer ResolvePlayer(Actor actor)
        {
            if (actor == null) return null;
            try
            {
                Entity entity = actor as Entity;
                if (entity == null) entity = actor.firstEntity;
                if (entity != null) return AsHumanPlayer(entity.owner);
            }
            catch
            {
            }
            return null;
        }

        public static string PlayerKey(DewPlayer player)
        {
            if (player == null) return "environment";
            try
            {
                string sid = player.steamId.ToString();
                if (!string.IsNullOrEmpty(sid) && sid != "0") return "steam:" + sid;
            }
            catch { }
            try
            {
                if (!string.IsNullOrEmpty(player.guid)) return "guid:" + player.guid;
            }
            catch { }
            return "name:" + SafePlayerName(player);
        }

        public static string SafePlayerName(DewPlayer player)
        {
            if (player == null) return Loc.T("环境", "Environment");
            try
            {
                if (!string.IsNullOrEmpty(player.playerName)) return player.playerName;
            }
            catch { }
            return Loc.T("玩家", "Player");
        }

        internal static string LocalizeSkillKey(string skillKey, int configIndex, string fallback)
        {
            if (skillKey == "builtin:basic_attack")
            {
                return Loc.T("普通攻击", "Basic attack");
            }
            string identifier = ExtractIdentifier(skillKey);
            string elm = LocalizeElementStatusName(identifier);
            if (!string.IsNullOrEmpty(elm)) return elm;

            try
            {
                string value = DewLocalization.GetSkillName(identifier, configIndex);
                if (!LooksTechnical(value)) return value;
            }
            catch { }
            try
            {
                if (identifier.Length > 3)
                {
                    string locKey = DewLocalization.GetSkillKey(identifier);
                    string value = DewLocalization.GetSkillName(locKey, configIndex);
                    if (!LooksTechnical(value)) return value;
                }
            }
            catch { }
            return CleanDisplayName(fallback);
        }

        internal static string LocalizeSecondaryKey(string secondaryKey, string fallback)
        {
            if (string.IsNullOrEmpty(secondaryKey) || secondaryKey == "direct")
            {
                return string.Empty;
            }
            string identifier = ExtractIdentifier(secondaryKey);
            string elm = LocalizeElementStatusName(identifier);
            if (!string.IsNullOrEmpty(elm)) return elm;

            try
            {
                string value = DewLocalization.GetGemName(identifier);
                if (!LooksTechnical(value)) return value;
            }
            catch { }
            try
            {
                if (identifier.Length > 4)
                {
                    string locKey = DewLocalization.GetGemKey(identifier);
                    string value = DewLocalization.GetGemName(locKey);
                    if (!LooksTechnical(value)) return value;
                }
            }
            catch { }
            return string.IsNullOrEmpty(fallback) ? string.Empty : CleanDisplayName(fallback);
        }

        internal static bool SameDisplayName(string first, string second)
        {
            return string.Equals(
                ComparableName(CleanDisplayName(first)),
                ComparableName(CleanDisplayName(second)),
                StringComparison.OrdinalIgnoreCase);
        }

        private static string LocalizeElementStatusName(string name)
        {
            if (name == "Se_Elm_Fire") return Loc.T("燃烧", "Burn");
            if (name == "Se_Elm_Cold") return Loc.T("冰霜", "Cold");
            if (name == "Se_Elm_Light") return Loc.T("光明", "Light");
            if (name == "Se_Elm_Dark") return Loc.T("黑暗", "Dark");
            return null;
        }

        private static List<Actor> GetChainActors(ReactionChain chain)
        {
            if (ReactionActorsField == null) return null;
            try
            {
                return GetReactionActorsFast != null
                    ? GetReactionActorsFast(chain)
                    : (ReactionActorsField.GetValue(chain) as List<Actor>);
            }
            catch
            {
                return null;
            }
        }

        private static SkillTrigger FindRootSkillFromChain(ReactionChain chain)
        {
            List<Actor> actors = GetChainActors(chain);
            if (actors == null || actors.Count == 0) return null;
            try
            {
                for (int i = 0; i < actors.Count; i++)
                {
                    Actor a = actors[i];
                    if (a == null) continue;
                    SkillTrigger st = FindActor<SkillTrigger>(a);
                    if (st != null) return st;
                    Gem g = FindActor<Gem>(a);
                    if (g != null && g.skill != null) return g.skill;
                    AbilityInstance ai = FindActor<AbilityInstance>(a);
                    if (ai != null && ai.gem != null && ai.gem.skill != null) return ai.gem.skill;
                }
            }
            catch
            {
            }
            return null;
        }

        private static bool IsBasicAttackActor(Actor actor)
        {
            if (actor == null) return false;
            if (actor is AttackTrigger || actor is Entity) return true;
            string name = actor.GetType().Name;
            return name.StartsWith("Atk_", StringComparison.Ordinal)
                || name.EndsWith("_Atk", StringComparison.Ordinal)
                || name.EndsWith("Attack", StringComparison.Ordinal);
        }

        private static T FindActor<T>(Actor actor) where T : Actor
        {
            if (actor == null) return null;
            T direct = actor as T;
            if (direct != null) return direct;
            try { return actor.FindFirstAncestorOfType<T>(); }
            catch { return null; }
        }

        private static Actor FindActorInObject(object value)
        {
            Actor direct = value as Actor;
            if (direct != null) return direct;
            if (value == null) return null;

            Type type = value.GetType();
            Func<object, Actor>[] getters;
            if (!ActorGetterCache.TryGetValue(type, out getters))
            {
                List<Func<object, Actor>> compiled = new List<Func<object, Actor>>();
                FieldInfo[] all = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                for (int i = 0; i < all.Length && compiled.Count < 12; i++)
                {
                    if (typeof(Actor).IsAssignableFrom(all[i].FieldType))
                    {
                        compiled.Add(BuildActorFieldGetter(type, all[i]));
                    }
                }
                getters = compiled.ToArray();
                ActorGetterCache[type] = getters;
            }

            for (int i = 0; i < getters.Length; i++)
            {
                try
                {
                    Actor found = getters[i](value);
                    if (found != null) return found;
                }
                catch
                {
                }
            }
            return null;
        }

        private static Func<ReactionChain, List<Actor>> BuildReactionActorsGetter()
        {
            if (ReactionActorsField == null) return null;
            try
            {
                ParameterExpression p = Expression.Parameter(typeof(ReactionChain), "c");
                Expression f = Expression.Field(p, ReactionActorsField);
                return Expression.Lambda<Func<ReactionChain, List<Actor>>>(f, p).Compile();
            }
            catch
            {
                return null;
            }
        }

        private static Func<DamageData, object> BuildModifyFlagsGetter()
        {
            if (DamageModifyFlagsField == null) return null;
            try
            {
                ParameterExpression p = Expression.Parameter(typeof(DamageData), "d");
                Expression f = Expression.Convert(Expression.Field(p, DamageModifyFlagsField), typeof(object));
                return Expression.Lambda<Func<DamageData, object>>(f, p).Compile();
            }
            catch
            {
                return null;
            }
        }

        private static Func<object, IList> BuildFlagsListGetter()
        {
            if (ActorFlagsListField == null || DamageModifyFlagsField == null) return null;
            try
            {
                ParameterExpression p = Expression.Parameter(typeof(object), "f");
                Expression cast = Expression.Convert(p, DamageModifyFlagsField.FieldType);
                Expression list = Expression.Convert(Expression.Field(cast, ActorFlagsListField), typeof(IList));
                return Expression.Lambda<Func<object, IList>>(list, p).Compile();
            }
            catch
            {
                return null;
            }
        }

        private static Func<object, Actor> BuildActorFieldGetter(Type ownerType, FieldInfo field)
        {
            try
            {
                ParameterExpression p = Expression.Parameter(typeof(object), "o");
                Expression cast = Expression.Convert(p, ownerType);
                Expression val = Expression.Convert(Expression.Field(cast, field), typeof(Actor));
                return Expression.Lambda<Func<object, Actor>>(val, p).Compile();
            }
            catch
            {
                FieldInfo captured = field;
                return delegate(object obj) { return captured.GetValue(obj) as Actor; };
            }
        }

        internal static string LocalizeSkill(SkillTrigger skill, int configIndex)
        {
            try
            {
                string value = DewLocalization.GetSkillName(skill, configIndex);
                if (!LooksTechnical(value)) return value;
            }
            catch { }
            return ReadableActorName(skill);
        }

        internal static string LocalizeGem(Gem gem)
        {
            try
            {
                string value = DewLocalization.GetGemName(gem);
                if (!LooksTechnical(value)) return value;
            }
            catch { }
            return ReadableActorName(gem);
        }

        private static string LocalizeStar(StarEffect star)
        {
            try
            {
                string value = DewLocalization.GetStarName(star.GetType());
                if (!string.IsNullOrEmpty(value) && !LooksTechnical(value)) return value;
            }
            catch { }
            return ReadableActorName(star);
        }

        private static string LocalizeStatus(StatusEffect status)
        {
            string elm = LocalizeElementStatusName(status.GetType().Name);
            if (!string.IsNullOrEmpty(elm)) return elm;
            try
            {
                string value = DewLocalization.GetStarName(status.GetType());
                if (!string.IsNullOrEmpty(value) && !LooksTechnical(value)) return value;
            }
            catch { }
            return ReadableActorName(status);
        }

        private static string ReadableActorName(Actor actor)
        {
            if (actor == null) return Loc.T("未知来源", "Unknown source");
            try
            {
                string value = actor.GetActorReadableName();
                if (!string.IsNullOrEmpty(value) && !LooksTechnical(value)) return value;
            }
            catch { }
            return CleanTypeName(actor.GetType().Name);
        }

        private static string TryLocalizedActorName(Actor actor)
        {
            if (actor == null) return null;
            try
            {
                string value = actor.GetActorReadableName();
                if (!string.IsNullOrEmpty(value)
                    && !LooksTechnical(value)
                    && !string.Equals(value, actor.GetType().Name, StringComparison.Ordinal))
                {
                    return value;
                }
            }
            catch { }
            return null;
        }

        private static int SafeSkillLevel(SkillTrigger skill)
        {
            try { return skill.effectiveLevel; }
            catch
            {
                try { return skill.level; } catch { return 0; }
            }
        }

        private static int SafeSkillConfigIndex(SkillTrigger skill)
        {
            try { return skill.currentConfigIndex; } catch { return 0; }
        }

        private static int SafeSkillSlot(SkillTrigger skill)
        {
            try { return (int)skill.skillType; } catch { return SkillSlotIds.Unknown; }
        }

        private static int SafeAbilityLevel(AbilityInstance ability)
        {
            try { return ability.effectiveLevel; } catch { return 0; }
        }

        private static int SafeGemQuality(Gem gem)
        {
            try { return gem.quality; } catch { return 0; }
        }

        private static int SafeInstanceId(UnityEngine.Object obj)
        {
            try { return obj == null ? 0 : obj.GetInstanceID(); } catch { return 0; }
        }

        private static string TypeKey(Type type)
        {
            return type == null ? "unknown" : (type.FullName ?? type.Name);
        }

        internal static string CleanDisplayName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return Loc.T("未知来源", "Unknown source");
            return LooksTechnical(value) ? CleanTypeName(value) : value.Trim();
        }

        private static bool LooksTechnical(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return true;
            string t = value.Trim();
            return t.StartsWith("skills.", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("gems.", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("stars.", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("status.", StringComparison.OrdinalIgnoreCase)
                || t.EndsWith(".name", StringComparison.OrdinalIgnoreCase)
                || t.IndexOf("[!", StringComparison.Ordinal) >= 0
                || t.IndexOf("Ai_", StringComparison.Ordinal) >= 0
                || t.IndexOf("AiSe_", StringComparison.Ordinal) >= 0
                || t.IndexOf("Se_", StringComparison.Ordinal) >= 0
                || t.IndexOf("Gem_", StringComparison.Ordinal) >= 0
                || t.IndexOf("Skill_", StringComparison.Ordinal) >= 0
                || t.StartsWith("Atk_", StringComparison.Ordinal)
                || t.StartsWith("Mon_", StringComparison.Ordinal)
                || t.StartsWith("St_", StringComparison.Ordinal);
        }

        private static string CleanTypeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return Loc.T("未知来源", "Unknown source");
            string id = ExtractIdentifier(value.Trim()).Replace(' ', '_');
            bool monsterAtk = id.StartsWith("Mon_", StringComparison.Ordinal) && EndsWithAttack(id);
            bool basicAtk = id.StartsWith("Atk_", StringComparison.Ordinal) || EndsWithAttack(id);

            string[] prefixes = { "AiSe_", "Ai_", "Se_Star_", "Se_Gem_", "Se_", "Gem_", "Skill_", "St_", "Ability_", "Proj_", "Mon_", "Atk_" };
            for (int i = 0; i < prefixes.Length; i++)
            {
                if (id.StartsWith(prefixes[i], StringComparison.Ordinal))
                {
                    id = id.Substring(prefixes[i].Length);
                    break;
                }
            }
            if (monsterAtk) return Loc.T("怪物攻击", "Monster attack");
            if (basicAtk) return Loc.T("普通攻击", "Basic attack");
            if (id.IndexOf("Elm_Fire", StringComparison.OrdinalIgnoreCase) >= 0) return Loc.T("燃烧", "Burn");
            if (id.IndexOf("Elm_Cold", StringComparison.OrdinalIgnoreCase) >= 0) return Loc.T("冰霜", "Cold");
            if (id.IndexOf("Elm_Light", StringComparison.OrdinalIgnoreCase) >= 0) return Loc.T("光明", "Light");
            if (id.IndexOf("Elm_Dark", StringComparison.OrdinalIgnoreCase) >= 0) return Loc.T("黑暗", "Dark");

            id = StripSlotPrefix(id);
            string readable = Humanize(id);
            return string.IsNullOrWhiteSpace(readable) ? Loc.T("其他伤害", "Other damage") : readable;
        }

        private static string ExtractIdentifier(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            int n = value.IndexOf(".name", StringComparison.OrdinalIgnoreCase);
            if (n >= 0) value = value.Substring(0, n);
            int v = value.IndexOf("[!", StringComparison.Ordinal);
            if (v >= 0) value = value.Substring(0, v);
            int d = value.LastIndexOf('.');
            if (d >= 0 && d + 1 < value.Length) value = value.Substring(d + 1);
            return value.Trim();
        }

        private static bool EndsWithAttack(string value)
        {
            return value.EndsWith("Atk", StringComparison.OrdinalIgnoreCase)
                || value.EndsWith("Attack", StringComparison.OrdinalIgnoreCase);
        }

        private static string StripSlotPrefix(string value)
        {
            if (value.Length > 2 && value[1] == '_'
                && (value[0] == 'Q' || value[0] == 'W' || value[0] == 'E'
                    || value[0] == 'R' || value[0] == 'D' || value[0] == 'M'
                    || value[0] == 'C' || value[0] == 'L' || value[0] == 'U'))
            {
                return value.Substring(2);
            }
            return value;
        }

        private static string Humanize(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            StringBuilder sb = new StringBuilder(value.Length + 8);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '_')
                {
                    if (sb.Length > 0 && sb[sb.Length - 1] != ' ') sb.Append(' ');
                    continue;
                }
                if (i > 0 && char.IsUpper(c) && char.IsLower(value[i - 1])
                    && sb.Length > 0 && sb[sb.Length - 1] != ' ')
                {
                    sb.Append(' ');
                }
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        private static string ComparableName(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            StringBuilder sb = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (char.IsLetterOrDigit(c) || c > 127) sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
