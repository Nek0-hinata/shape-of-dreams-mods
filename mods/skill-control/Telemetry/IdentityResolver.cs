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
        private static readonly HashSet<string> HeroLevelProcessorGems = new HashSet<string>(StringComparer.Ordinal)
        {
            "Gem_E_Apathy",
            "Gem_E_Flexibility",
        };

        private static readonly Dictionary<Type, Func<object, Actor>[]> ActorGetterCache =
            new Dictionary<Type, Func<object, Actor>[]>();

        private static readonly Dictionary<Type, Func<object, DewStarItemOld>[]> OldStarGetterCache =
            new Dictionary<Type, Func<object, DewStarItemOld>[]>();

        private static readonly Dictionary<int, string> PlayerKeyCache =
            new Dictionary<int, string>();

        private static readonly Dictionary<string, string> LocCache =
            new Dictionary<string, string>(StringComparer.Ordinal);
        private static string _locCacheLang = string.Empty;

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
        private static readonly Func<DamageData, IList> GetModifyFlagsListFast = BuildModifyFlagsListGetter();

        public static void ClearCaches()
        {
            PlayerKeyCache.Clear();
            LocCache.Clear();
            _locCacheLang = string.Empty;
        }

        public static bool HasModifyFlags(DamageData data)
        {
            if (DamageModifyFlagsField == null || ActorFlagsListField == null)
            {
                return false;
            }
            try
            {
                if (GetModifyFlagsListFast != null)
                {
                    IList fastList = GetModifyFlagsListFast(data);
                    return fastList != null && fastList.Count > 0;
                }
                object boxedFlags = DamageModifyFlagsField.GetValue(data);
                if (boxedFlags == null)
                {
                    return false;
                }
                IList list = ActorFlagsListField.GetValue(boxedFlags) as IList;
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
            return Resolve(actor, chain, isAmountDerived, null);
        }

        public static SourceIdentity Resolve(Actor actor, ReactionChain chain, bool isAmountDerived, Entity victim)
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
            bool hasChainActors = HasChainActors(chain);

            if (gem == null && ability != null)
            {
                try { gem = ability.gem; } catch { }
            }
            // P1-19: Gem_E_Pain dispatches via info.actor.DefaultDamage(...).Dispatch(..., info.chain.New(this)),
            // so the triggering gem only appears in ReactionChain!
            if (gem == null && hasChainActors)
            {
                gem = FindLatestGemFromChain(chain);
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
            }
            else if (isBasicAttack)
            {
                result.RootSkillKey = "builtin:basic_attack";
                result.RootSkillName = Loc.T("普通攻击", "Basic attack");
                result.RootSkillSlot = SkillSlotIds.BasicAttack;
            }
            else if (status is ElementalStatusEffect && victim != null)
            {
                // P1-19: Actor.ApplyElemental parents ElementalStatusEffect to Hero; look up real applicator slot!
                string appPlayerKey;
                string appSkillKey;
                string appSkillName;
                int appConfigIndex;
                int appSlot;
                if (TelemetryRuntime.TryGetElementalApplicator(
                    victim,
                    status,
                    out appPlayerKey,
                    out appSkillKey,
                    out appSkillName,
                    out appConfigIndex,
                    out appSlot)
                    && (string.IsNullOrEmpty(appPlayerKey)
                        || string.Equals(appPlayerKey, result.PlayerKey, StringComparison.Ordinal)))
                {
                    result.RootSkillKey = appSkillKey;
                    result.RootSkillConfigIndex = appConfigIndex;
                    result.RootSkillName = appSkillName;
                    result.RootSkillSlot = appSlot;
                }
                else
                {
                    result.RootSkillKey = result.SkillKey;
                    result.RootSkillConfigIndex = result.SkillConfigIndex;
                    result.RootSkillName = result.SkillName;
                    result.RootSkillSlot = result.SkillSlot;
                }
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
            Actor dealer,
            out string sourceKey,
            out string sourceName,
            out string techName,
            out int gemInstanceId,
            out string gemTypeName,
            out bool isGlobal)
        {
            gemInstanceId = 0;
            gemTypeName = string.Empty;
            isGlobal = false;

            Actor sourceActor = FindActorInObject(processorTarget);
            Type targetType = processorTarget == null ? null : processorTarget.GetType();
            techName = targetType == null ? "UnknownProcessor" : targetType.Name;

            if (sourceActor == null)
            {
                DewStarItemOld oldStar = FindOldStarInObject(processorTarget);
                if (oldStar != null)
                {
                    Type stType = oldStar.GetType();
                    techName = stType.Name;
                    sourceKey = "star:" + TypeKey(stType);
                    sourceName = LocalizeOldStar(oldStar);
                    isGlobal = true;
                    return;
                }

                sourceKey = "proc:" + TypeKey(targetType);
                sourceName = TryLocalizeTypeName(techName);
                return;
            }

            Gem gem = sourceActor as Gem;
            if (gem != null)
            {
                gemInstanceId = SafeInstanceId(gem);
                gemTypeName = gem.GetType().Name;
                SkillTrigger boundSkill = null;
                int slot = SkillSlotIds.Unknown;
                try
                {
                    boundSkill = gem.skill;
                    if (boundSkill != null)
                    {
                        slot = (int)boundSkill.skillType;
                    }
                }
                catch
                {
                }

                bool dealerDiffers = false;
                if (dealer != null && boundSkill != null)
                {
                    SkillTrigger dealerSkill = FindActor<SkillTrigger>(dealer);
                    if (dealerSkill != boundSkill)
                    {
                        dealerDiffers = true;
                    }
                }
                isGlobal = HeroLevelProcessorGems.Contains(gemTypeName) || dealerDiffers || slot == SkillSlotIds.Unknown;
                sourceKey = isGlobal
                    ? ("gem:" + TypeKey(gem.GetType()) + "@global")
                    : ("gem:" + TypeKey(gem.GetType()) + "@slot:" + slot);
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
                isGlobal = true;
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
                string starLoc = TryLocalizeStarIdentifier(id);
                if (!string.IsNullOrEmpty(starLoc)) return starLoc;
            }
            else if (sourceKey.StartsWith("status:", StringComparison.Ordinal))
            {
                string id = ExtractIdentifier(sourceKey.Substring(7));
                string elm = LocalizeElementStatusName(id);
                if (!string.IsNullOrEmpty(elm)) return elm;
                string uiVal = TryGetUiName(id);
                if (!string.IsNullOrEmpty(uiVal)) return uiVal;
                string starLoc = TryLocalizeStarIdentifier(id);
                if (!string.IsNullOrEmpty(starLoc)) return starLoc;
            }
            else if (sourceKey.StartsWith("actor:", StringComparison.Ordinal)
                || sourceKey.StartsWith("proc:", StringComparison.Ordinal))
            {
                int colon = sourceKey.IndexOf(':');
                string id = ExtractIdentifier(sourceKey.Substring(colon + 1));
                string uiVal = TryGetUiName(id);
                if (!string.IsNullOrEmpty(uiVal)) return uiVal;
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
            return LocalizeSupportSource(skillKey, configIndex, secondaryKey, isTaken, false, fallback);
        }

        internal static string LocalizeSupportSource(
            string skillKey,
            int configIndex,
            string secondaryKey,
            bool isTaken,
            bool isSelfDamage,
            string fallback)
        {
            if (isTaken)
            {
                if (string.IsNullOrEmpty(skillKey))
                {
                    return Loc.T("承伤与护盾吸收", "Damage taken & absorbed");
                }
                string attackName = LocalizeIncomingSource(skillKey, configIndex, secondaryKey, fallback);
                if (isSelfDamage)
                {
                    // TODO-v2-loc: migrate self-damage prefix to catalog.json across all 13 languages
                    string lang = Loc.CurrentLanguage();
                    string prefix = lang == "zh-CN" ? "[自伤] " : (lang == "zh-TW" ? "[自傷] " : "[Self] ");
                    return prefix + attackName;
                }
                return attackName;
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

        private static string LocalizeIncomingSource(string skillKey, int configIndex, string secondaryKey, string fallback)
        {
            if (skillKey == "builtin:basic_attack")
            {
                return Loc.T("普通攻击", "Basic attack");
            }
            string id = ExtractIdentifier(skillKey);
            string elm = LocalizeElementStatusName(id);
            if (!string.IsNullOrEmpty(elm)) return elm;

            string uiVal = TryGetUiName(id);
            if (!string.IsNullOrEmpty(uiVal)) return uiVal;

            string sk = LocalizeSkillKey(skillKey, configIndex, string.Empty);
            if (!string.IsNullOrEmpty(sk) && sk != Loc.T("未知来源", "Unknown source"))
            {
                string sec = LocalizeSecondaryKey(secondaryKey, string.Empty);
                if (!string.IsNullOrEmpty(sec) && !SameDisplayName(sk, sec))
                {
                    sk += " / " + sec;
                }
                return sk;
            }
            return CleanDisplayName(string.IsNullOrEmpty(fallback) ? id : fallback);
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
            int id = SafeInstanceId(player);
            string cached;
            if (id != 0 && PlayerKeyCache.TryGetValue(id, out cached))
            {
                return cached;
            }

            string key = null;
            try
            {
                string sid = player.steamId.ToString();
                if (!string.IsNullOrEmpty(sid) && sid != "0") key = "steam:" + sid;
            }
            catch { }
            if (key == null)
            {
                try
                {
                    if (!string.IsNullOrEmpty(player.guid)) key = "guid:" + player.guid;
                }
                catch { }
            }
            if (key == null)
            {
                key = "name:" + SafePlayerName(player);
            }
            if (id != 0 && PlayerKeyCache.Count < 64)
            {
                PlayerKeyCache[id] = key;
            }
            return key;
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

        internal static string LocalizeEntityName(Entity entity)
        {
            if (entity == null) return Loc.T("未知来源", "Unknown source");
            string typeName = entity.GetType().Name;
            string uiVal = TryGetUiName(typeName);
            if (!string.IsNullOrEmpty(uiVal)) return uiVal;
            return CleanTypeName(typeName);
        }

        internal static string LocalizeSkillKey(string skillKey, int configIndex, string fallback)
        {
            if (skillKey == "builtin:basic_attack")
            {
                return Loc.T("普通攻击", "Basic attack");
            }
            if (string.IsNullOrEmpty(skillKey))
            {
                return CleanDisplayName(fallback);
            }
            string identifier = ExtractIdentifier(skillKey);
            string elm = LocalizeElementStatusName(identifier);
            if (!string.IsNullOrEmpty(elm)) return elm;

            EnsureLocCacheLang();
            string cacheKey = "sk:" + identifier + ":" + configIndex;
            string cached;
            if (LocCache.TryGetValue(cacheKey, out cached))
            {
                return string.IsNullOrEmpty(cached) ? CleanDisplayName(fallback) : cached;
            }

            string resolved = null;
            try
            {
                string value = DewLocalization.GetSkillName(identifier, configIndex);
                if (!LooksTechnical(value)) resolved = value;
            }
            catch { }
            if (resolved == null)
            {
                try
                {
                    if (identifier.Length > 3)
                    {
                        string locKey = DewLocalization.GetSkillKey(identifier);
                        string value = DewLocalization.GetSkillName(locKey, configIndex);
                        if (!LooksTechnical(value)) resolved = value;
                    }
                }
                catch { }
            }
            if (resolved == null)
            {
                resolved = TryGetUiName(identifier);
            }

            if (LocCache.Count < 512) LocCache[cacheKey] = resolved ?? string.Empty;
            return !string.IsNullOrEmpty(resolved) ? resolved : CleanDisplayName(fallback);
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

            EnsureLocCacheLang();
            string cacheKey = "gm:" + identifier;
            string cached;
            if (LocCache.TryGetValue(cacheKey, out cached))
            {
                if (!string.IsNullOrEmpty(cached)) return cached;
                return string.IsNullOrEmpty(fallback) ? string.Empty : CleanDisplayName(fallback);
            }

            string resolved = null;
            try
            {
                string value = DewLocalization.GetGemName(identifier);
                if (!LooksTechnical(value)) resolved = value;
            }
            catch { }
            if (resolved == null)
            {
                try
                {
                    if (identifier.Length > 4)
                    {
                        string locKey = DewLocalization.GetGemKey(identifier);
                        string value = DewLocalization.GetGemName(locKey);
                        if (!LooksTechnical(value)) resolved = value;
                    }
                }
                catch { }
            }
            if (resolved == null)
            {
                resolved = TryGetUiName(identifier);
            }

            if (LocCache.Count < 512) LocCache[cacheKey] = resolved ?? string.Empty;
            if (!string.IsNullOrEmpty(resolved)) return resolved;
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

        private static string TryGetUiName(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return null;
            EnsureLocCacheLang();
            string cacheKey = "ui:" + typeName;
            string cached;
            if (LocCache.TryGetValue(cacheKey, out cached))
            {
                return string.IsNullOrEmpty(cached) ? null : cached;
            }

            string result = null;
            try
            {
                string val;
                if (DewLocalization.TryGetUIValue(typeName + "_Name", out val)
                    && !string.IsNullOrEmpty(val)
                    && !LooksTechnical(val))
                {
                    result = val.Trim();
                }
            }
            catch { }
            if (LocCache.Count < 512) LocCache[cacheKey] = result ?? string.Empty;
            return result;
        }

        private static string TryLocalizeStarIdentifier(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            EnsureLocCacheLang();
            string cacheKey = "st:" + id;
            string cached;
            if (LocCache.TryGetValue(cacheKey, out cached))
            {
                return string.IsNullOrEmpty(cached) ? null : cached;
            }

            string result = null;
            try
            {
                Type t = Dew.GetTypeFromShortName(id);
                if (t != null)
                {
                    string v = DewLocalization.GetStarName(t);
                    if (!string.IsNullOrEmpty(v) && !LooksTechnical(v)) result = v;
                }
            }
            catch { }
            if (result == null)
            {
                try
                {
                    string v = DewLocalization.GetStarName(id);
                    if (!string.IsNullOrEmpty(v) && !LooksTechnical(v)) result = v;
                }
                catch { }
            }
            if (result == null)
            {
                result = TryGetUiName(id);
            }
            if (LocCache.Count < 512) LocCache[cacheKey] = result ?? string.Empty;
            return result;
        }

        private static string TryLocalizeTypeName(string typeName)
        {
            string uiVal = TryGetUiName(typeName);
            if (!string.IsNullOrEmpty(uiVal)) return uiVal;
            return CleanTypeName(typeName);
        }

        private static void EnsureLocCacheLang()
        {
            string lang = Loc.CurrentLanguage();
            if (!string.Equals(_locCacheLang, lang, StringComparison.Ordinal))
            {
                LocCache.Clear();
                _locCacheLang = lang;
            }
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

        private static Gem FindLatestGemFromChain(ReactionChain chain)
        {
            List<Actor> actors = GetChainActors(chain);
            if (actors == null || actors.Count == 0) return null;
            try
            {
                for (int i = actors.Count - 1; i >= 0; i--)
                {
                    Actor a = actors[i];
                    if (a == null) continue;
                    Gem g = FindActor<Gem>(a);
                    if (g != null) return g;
                    AbilityInstance ai = a as AbilityInstance;
                    if (ai != null && ai.gem != null) return ai.gem;
                }
            }
            catch
            {
            }
            return null;
        }

        internal static bool IsBasicAttackActor(Actor actor)
        {
            if (actor == null) return false;
            if (actor is AttackTrigger || actor is AttackProjectile || actor is MeleeAttackInstance) return true;
            if (FindActor<AttackTrigger>(actor) != null) return true;
            string name = actor.GetType().Name;
            return name.StartsWith("Ai_Atk_", StringComparison.Ordinal)
                || name.StartsWith("Atk_", StringComparison.Ordinal)
                || name.EndsWith("_Atk", StringComparison.Ordinal)
                || name.EndsWith("Attack", StringComparison.Ordinal);
        }

        internal static T FindActor<T>(Actor actor) where T : Actor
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
                    else if (all[i].FieldType.Name.IndexOf("DisplayClass", StringComparison.Ordinal) >= 0)
                    {
                        FieldInfo[] nested = all[i].FieldType.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        for (int j = 0; j < nested.Length && compiled.Count < 12; j++)
                        {
                            if (typeof(Actor).IsAssignableFrom(nested[j].FieldType))
                            {
                                compiled.Add(BuildNestedActorFieldGetter(type, all[i], nested[j]));
                            }
                        }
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

        private static DewStarItemOld FindOldStarInObject(object value)
        {
            DewStarItemOld direct = value as DewStarItemOld;
            if (direct != null) return direct;
            if (value == null) return null;

            Type type = value.GetType();
            Func<object, DewStarItemOld>[] getters;
            if (!OldStarGetterCache.TryGetValue(type, out getters))
            {
                List<Func<object, DewStarItemOld>> compiled = new List<Func<object, DewStarItemOld>>();
                FieldInfo[] all = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                for (int i = 0; i < all.Length && compiled.Count < 6; i++)
                {
                    if (typeof(DewStarItemOld).IsAssignableFrom(all[i].FieldType))
                    {
                        FieldInfo captured = all[i];
                        compiled.Add(delegate(object obj) { return captured.GetValue(obj) as DewStarItemOld; });
                    }
                }
                getters = compiled.ToArray();
                OldStarGetterCache[type] = getters;
            }

            for (int i = 0; i < getters.Length; i++)
            {
                try
                {
                    DewStarItemOld found = getters[i](value);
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

        private static Func<DamageData, IList> BuildModifyFlagsListGetter()
        {
            if (DamageModifyFlagsField == null || ActorFlagsListField == null) return null;
            try
            {
                ParameterExpression p = Expression.Parameter(typeof(DamageData), "d");
                Expression flags = Expression.Field(p, DamageModifyFlagsField);
                Expression list = Expression.Convert(Expression.Field(flags, ActorFlagsListField), typeof(IList));
                return Expression.Lambda<Func<DamageData, IList>>(list, p).Compile();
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

        private static Func<object, Actor> BuildNestedActorFieldGetter(Type ownerType, FieldInfo outer, FieldInfo inner)
        {
            FieldInfo capturedOuter = outer;
            FieldInfo capturedInner = inner;
            return delegate(object obj)
            {
                object mid = capturedOuter.GetValue(obj);
                return mid == null ? null : (capturedInner.GetValue(mid) as Actor);
            };
        }

        internal static string LocalizeSkill(SkillTrigger skill, int configIndex)
        {
            if (skill == null) return Loc.T("未知来源", "Unknown source");
            try
            {
                string value = DewLocalization.GetSkillName(skill, configIndex);
                if (!LooksTechnical(value)) return value;
            }
            catch { }
            return CleanTypeName(skill.GetType().Name);
        }

        internal static string LocalizeGem(Gem gem)
        {
            if (gem == null) return Loc.T("未知来源", "Unknown source");
            try
            {
                string value = DewLocalization.GetGemName(gem);
                if (!LooksTechnical(value)) return value;
            }
            catch { }
            return CleanTypeName(gem.GetType().Name);
        }

        private static string LocalizeStar(StarEffect star)
        {
            if (star == null) return Loc.T("未知来源", "Unknown source");
            try
            {
                string value = DewLocalization.GetStarName(star.GetType());
                if (!string.IsNullOrEmpty(value) && !LooksTechnical(value)) return value;
            }
            catch { }
            string uiVal = TryGetUiName(star.GetType().Name);
            if (!string.IsNullOrEmpty(uiVal)) return uiVal;
            return CleanTypeName(star.GetType().Name);
        }

        private static string LocalizeOldStar(DewStarItemOld star)
        {
            if (star == null) return Loc.T("未知来源", "Unknown source");
            string loc = TryLocalizeStarIdentifier(star.GetType().Name);
            return !string.IsNullOrEmpty(loc) ? loc : CleanTypeName(star.GetType().Name);
        }

        private static string LocalizeStatus(StatusEffect status)
        {
            if (status == null) return Loc.T("未知来源", "Unknown source");
            string typeName = status.GetType().Name;
            string elm = LocalizeElementStatusName(typeName);
            if (!string.IsNullOrEmpty(elm)) return elm;
            try
            {
                string custom = status.GetCustomTooltipName();
                if (!string.IsNullOrEmpty(custom) && !LooksTechnical(custom)) return custom;
            }
            catch { }
            string uiVal = TryGetUiName(typeName);
            if (!string.IsNullOrEmpty(uiVal)) return uiVal;
            if (status is StarEffect)
            {
                try
                {
                    string value = DewLocalization.GetStarName(status.GetType());
                    if (!string.IsNullOrEmpty(value) && !LooksTechnical(value)) return value;
                }
                catch { }
            }
            return CleanTypeName(typeName);
        }

        private static string ReadableActorName(Actor actor)
        {
            if (actor == null) return Loc.T("未知来源", "Unknown source");
            SkillTrigger st = actor as SkillTrigger;
            if (st != null) return LocalizeSkill(st, SafeSkillConfigIndex(st));
            Gem g = actor as Gem;
            if (g != null) return LocalizeGem(g);
            StarEffect star = actor as StarEffect;
            if (star != null) return LocalizeStar(star);
            StatusEffect se = actor as StatusEffect;
            if (se != null) return LocalizeStatus(se);
            Entity ent = actor as Entity;
            if (ent != null) return LocalizeEntityName(ent);

            string typeName = actor.GetType().Name;
            string uiVal = TryGetUiName(typeName);
            if (!string.IsNullOrEmpty(uiVal)) return uiVal;
            return CleanTypeName(typeName);
        }

        private static string TryLocalizedActorName(Actor actor)
        {
            if (actor == null) return null;
            StatusEffect se = actor as StatusEffect;
            if (se != null) return LocalizeStatus(se);
            Entity ent = actor as Entity;
            if (ent != null) return LocalizeEntityName(ent);
            string typeName = actor.GetType().Name;
            string uiVal = TryGetUiName(typeName);
            if (!string.IsNullOrEmpty(uiVal)) return uiVal;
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
            if (t.Length >= 3 && t[0] == '[' && (t[1] == '!' || char.IsDigit(t[1])))
            {
                return true;
            }
            return t.StartsWith("skills.", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("gems.", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("stars.", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("status.", StringComparison.OrdinalIgnoreCase)
                || t.EndsWith(".name", StringComparison.OrdinalIgnoreCase)
                || t.IndexOf("[!", StringComparison.Ordinal) >= 0
                || t.IndexOf("Ai_Atk_", StringComparison.Ordinal) >= 0
                || t.IndexOf("AiSe_", StringComparison.Ordinal) >= 0
                || t.IndexOf("Ai_", StringComparison.Ordinal) >= 0
                || t.IndexOf("Se_", StringComparison.Ordinal) >= 0
                || t.IndexOf("Gem_", StringComparison.Ordinal) >= 0
                || t.IndexOf("Skill_", StringComparison.Ordinal) >= 0
                || t.StartsWith("At_", StringComparison.Ordinal)
                || t.StartsWith("Atk_", StringComparison.Ordinal)
                || t.StartsWith("Mon_", StringComparison.Ordinal)
                || t.StartsWith("St_", StringComparison.Ordinal)
                || t.StartsWith("LucidDream_", StringComparison.Ordinal)
                || t.StartsWith("RoomMod_", StringComparison.Ordinal)
                || t.StartsWith("Hero_", StringComparison.Ordinal)
                || t.StartsWith("Summon_", StringComparison.Ordinal)
                || t.StartsWith("PropEnt_", StringComparison.Ordinal)
                || t.StartsWith("Artifact_", StringComparison.Ordinal)
                || t.StartsWith("Star_", StringComparison.Ordinal)
                || t.StartsWith("Shrine_", StringComparison.Ordinal);
        }

        private static string CleanTypeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return Loc.T("未知来源", "Unknown source");
            string trimmed = StripDebugBracketPrefix(value.Trim());
            string id = ExtractIdentifier(trimmed).Replace(' ', '_');
            bool monsterAtk = id.StartsWith("Mon_", StringComparison.Ordinal) && EndsWithAttack(id);
            bool basicAtk = !monsterAtk && (id.StartsWith("Ai_Atk_", StringComparison.Ordinal)
                || id.StartsWith("At_Atk_", StringComparison.Ordinal)
                || id.StartsWith("Atk_", StringComparison.Ordinal)
                || EndsWithAttack(id));

            string[] prefixes =
            {
                "Ai_Atk_", "At_Atk_", "AiSe_", "Ai_", "At_",
                "Se_Star_", "Se_Gem_", "Se_Curse_", "Se_",
                "Gem_", "Skill_", "St_", "Ability_", "Proj_",
                "Mon_", "Atk_", "LucidDream_", "RoomMod_",
                "Star_", "Hero_", "Summon_", "PropEnt_", "Artifact_", "Shrine_"
            };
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

        private static string StripDebugBracketPrefix(string value)
        {
            if (value.Length >= 3 && value[0] == '[' && (value[1] == '!' || char.IsDigit(value[1])))
            {
                int close = value.IndexOf(']');
                if (close > 0 && close + 1 < value.Length)
                {
                    string rest = value.Substring(close + 1).Trim();
                    while (rest.Length > 0 && (rest[0] == '~' || rest[0] == '!'))
                    {
                        rest = rest.Substring(1).Trim();
                    }
                    int ofIdx = rest.IndexOf(" of ", StringComparison.Ordinal);
                    if (ofIdx > 0) rest = rest.Substring(0, ofIdx).Trim();
                    int onIdx = rest.IndexOf(" on [", StringComparison.Ordinal);
                    if (onIdx > 0) rest = rest.Substring(0, onIdx).Trim();
                    return rest;
                }
            }
            return value;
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
