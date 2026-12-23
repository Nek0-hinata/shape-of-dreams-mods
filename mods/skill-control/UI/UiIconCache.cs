using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    internal struct UiIconInfo
    {
        public Sprite Icon;
        public Color RarityColor;
        public string FallbackGlyph;
    }

    /// <summary>
    /// Runtime cache of native Shape of Dreams Sprite icons (Skills, Gems, Stars, Statuses) and rarity colors.
    /// Zero AssetBundle dependency; caches negative lookups and keys basic_attack per hero type.
    /// </summary>
    internal static class UiIconCache
    {
        private struct CachedEntry
        {
            public UiIconInfo Info;
            public bool HadSprite;
        }

        private static readonly Dictionary<string, CachedEntry> Cache =
            new Dictionary<string, CachedEntry>(StringComparer.Ordinal);

        public static void Clear()
        {
            Cache.Clear();
        }

        private static bool TryGetValid(string cacheKey, out UiIconInfo info)
        {
            CachedEntry entry;
            if (Cache.TryGetValue(cacheKey, out entry))
            {
                // If it previously resolved a Sprite, verify Unity hasn't unloaded it across scenes.
                if (!entry.HadSprite || entry.Info.Icon != null)
                {
                    info = entry.Info;
                    return true;
                }
                Cache.Remove(cacheKey);
            }
            info = default(UiIconInfo);
            return false;
        }

        private static void Store(string cacheKey, UiIconInfo info)
        {
            CachedEntry entry;
            entry.Info = info;
            entry.HadSprite = info.Icon != null;
            Cache[cacheKey] = entry;
        }

        public static UiIconInfo ResolveSkill(string skillKey, int configIndex, Hero liveHero)
        {
            string key = string.IsNullOrEmpty(skillKey) ? "unknown" : skillKey;
            if (key == "builtin:basic_attack")
            {
                string heroTag = liveHero != null ? liveHero.GetType().Name : "_none";
                string atkCacheKey = "sk:builtin:basic_attack:" + heroTag;
                UiIconInfo cachedAtk;
                if (liveHero != null && TryGetValid(atkCacheKey, out cachedAtk))
                {
                    return cachedAtk;
                }

                UiIconInfo atkInfo = new UiIconInfo();
                atkInfo.RarityColor = UiTheme.Physical;
                atkInfo.FallbackGlyph = "A";
                try
                {
                    if (liveHero != null && liveHero.Ability != null && liveHero.Ability.attackAbility != null)
                    {
                        AbilityTrigger atk = liveHero.Ability.attackAbility;
                        if (atk.configs != null && atk.configs.Length > 0 && atk.configs[0] != null && atk.configs[0].triggerIcon != null)
                        {
                            atkInfo.Icon = atk.configs[0].triggerIcon;
                        }
                    }
                }
                catch
                {
                }
                // Only cache once a liveHero is present so spawning hero resolves its real icon.
                if (liveHero != null) Store(atkCacheKey, atkInfo);
                return atkInfo;
            }

            string cacheKey = "sk:" + key + ":" + configIndex;
            UiIconInfo cached;
            if (TryGetValid(cacheKey, out cached))
            {
                return cached;
            }

            UiIconInfo info = new UiIconInfo();
            info.RarityColor = UiTheme.Accent;
            info.FallbackGlyph = BuildGlyph(key);

            try
            {
                // 1. Prefer live equipped skill trigger (always loaded in scene).
                if (liveHero != null && liveHero.Skill != null)
                {
                    SkillTrigger[] triggers =
                    {
                        liveHero.Skill.Q,
                        liveHero.Skill.W,
                        liveHero.Skill.E,
                        liveHero.Skill.R,
                        liveHero.Skill.Identity,
                        liveHero.Skill.Movement,
                    };
                    for (int i = 0; i < triggers.Length; i++)
                    {
                        SkillTrigger st = triggers[i];
                        if (st != null && string.Equals(st.GetType().Name, key, StringComparison.Ordinal))
                        {
                            ExtractSkillTrigger(st, configIndex, ref info);
                            if (info.Icon != null)
                            {
                                Store(cacheKey, info);
                                return info;
                            }
                        }
                    }
                }

                // 2. Fallback to DewResources prefab lookup.
                object prefab = NativeExpressionEvaluator.GetResourcePrefab(key);
                SkillTrigger skillPrefab = prefab as SkillTrigger;
                if (skillPrefab != null)
                {
                    ExtractSkillTrigger(skillPrefab, configIndex, ref info);
                    Store(cacheKey, info);
                    return info;
                }

                Gem gemPrefab = prefab as Gem;
                if (gemPrefab != null)
                {
                    info.Icon = gemPrefab.icon;
                    info.RarityColor = SafeRarityColor(gemPrefab.rarity);
                    Store(cacheKey, info);
                    return info;
                }

                StarEffect starPrefab = prefab as StarEffect;
                if (starPrefab != null)
                {
                    info.Icon = starPrefab.starIcon != null ? starPrefab.starIcon : starPrefab.icon;
                    info.RarityColor = UiTheme.Gold;
                    info.FallbackGlyph = "★";
                    Store(cacheKey, info);
                    return info;
                }

                StatusEffect sePrefab = prefab as StatusEffect;
                if (sePrefab != null)
                {
                    info.Icon = sePrefab.icon;
                    info.RarityColor = key.StartsWith("Se_Elm_", StringComparison.Ordinal) ? UiTheme.CausalProc : UiTheme.Accent;
                    Store(cacheKey, info);
                    return info;
                }
            }
            catch
            {
            }

            Store(cacheKey, info);
            return info;
        }

        public static UiIconInfo ResolveGem(string gemTypeName, Hero liveHero)
        {
            string key = string.IsNullOrEmpty(gemTypeName) ? "unknown" : gemTypeName;
            string cacheKey = "gm:" + key;
            UiIconInfo cached;
            if (TryGetValid(cacheKey, out cached))
            {
                return cached;
            }

            UiIconInfo info = new UiIconInfo();
            info.RarityColor = UiTheme.Gold;
            info.FallbackGlyph = "◆";

            try
            {
                if (liveHero != null && liveHero.Skill != null && liveHero.Skill.gems != null)
                {
                    foreach (KeyValuePair<GemLocation, Gem> kv in liveHero.Skill.gems)
                    {
                        Gem g = kv.Value;
                        if (g != null && string.Equals(g.GetType().Name, key, StringComparison.Ordinal))
                        {
                            info.Icon = g.icon;
                            info.RarityColor = SafeRarityColor(g.rarity);
                            Store(cacheKey, info);
                            return info;
                        }
                    }
                }

                Gem prefab = NativeExpressionEvaluator.GetResourcePrefab(key) as Gem;
                if (prefab != null)
                {
                    info.Icon = prefab.icon;
                    info.RarityColor = SafeRarityColor(prefab.rarity);
                }
            }
            catch
            {
            }

            Store(cacheKey, info);
            return info;
        }

        public static UiIconInfo ResolveStar(string starTypeName, Hero liveHero)
        {
            string key = string.IsNullOrEmpty(starTypeName) ? "unknown" : starTypeName;
            string cacheKey = "st:" + key;
            UiIconInfo cached;
            if (TryGetValid(cacheKey, out cached))
            {
                return cached;
            }

            UiIconInfo info = new UiIconInfo();
            info.RarityColor = UiTheme.Gold;
            info.FallbackGlyph = "★";

            try
            {
                if (liveHero != null && liveHero.Status != null && liveHero.Status.statusEffects != null)
                {
                    IReadOnlyList<StatusEffect> effects = liveHero.Status.statusEffects;
                    for (int i = 0; i < effects.Count; i++)
                    {
                        StarEffect se = effects[i] as StarEffect;
                        if (se != null && string.Equals(se.GetType().Name, key, StringComparison.Ordinal))
                        {
                            info.Icon = se.starIcon != null ? se.starIcon : se.icon;
                            if (info.Icon != null)
                            {
                                Store(cacheKey, info);
                                return info;
                            }
                        }
                    }
                }

                object prefab = NativeExpressionEvaluator.GetResourcePrefab(key);
                StarEffect starPrefab = prefab as StarEffect;
                if (starPrefab != null)
                {
                    info.Icon = starPrefab.starIcon != null ? starPrefab.starIcon : starPrefab.icon;
                }
                else
                {
                    StatusEffect sePrefab = prefab as StatusEffect;
                    if (sePrefab != null)
                    {
                        info.Icon = sePrefab.icon;
                    }
                }
            }
            catch
            {
            }

            Store(cacheKey, info);
            return info;
        }

        public static UiIconInfo ResolveProcessor(string sourceKey, Hero liveHero)
        {
            if (string.IsNullOrEmpty(sourceKey))
            {
                UiIconInfo empty = new UiIconInfo();
                empty.RarityColor = UiTheme.Accent;
                empty.FallbackGlyph = "★";
                return empty;
            }

            if (sourceKey.StartsWith("gem:", StringComparison.Ordinal))
            {
                string typeName = StripInstanceSuffix(sourceKey.Substring(4));
                return ResolveGem(typeName, liveHero);
            }
            if (sourceKey.StartsWith("skill:", StringComparison.Ordinal))
            {
                return ResolveSkill(StripInstanceSuffix(sourceKey.Substring(6)), 0, liveHero);
            }
            if (sourceKey.StartsWith("status:", StringComparison.Ordinal))
            {
                string typeName = StripInstanceSuffix(sourceKey.Substring(7));
                UiIconInfo info = ResolveSkill(typeName, 0, liveHero);
                if (info.Icon == null) info.FallbackGlyph = "S";
                return info;
            }
            if (sourceKey.StartsWith("star:", StringComparison.Ordinal))
            {
                string typeName = StripInstanceSuffix(sourceKey.Substring(5));
                return ResolveStar(typeName, liveHero);
            }
            string raw = sourceKey;
            int colon = raw.IndexOf(':');
            if (colon >= 0) raw = raw.Substring(colon + 1);
            return ResolveSkill(StripInstanceSuffix(raw), 0, liveHero);
        }

        public static UiIconInfo ResolveUpgrade(UpgradeRecommendation rec, Hero liveHero)
        {
            if (rec == null)
            {
                UiIconInfo empty = new UiIconInfo();
                empty.RarityColor = UiTheme.Accent;
                empty.FallbackGlyph = "?";
                return empty;
            }
            return rec.IsSkill
                ? ResolveSkill(rec.TypeKey, 0, liveHero)
                : ResolveGem(rec.TypeKey, liveHero);
        }

        public static Color SafeRarityColor(Rarity rarity)
        {
            try
            {
                Color c = Dew.GetRarityColor(rarity);
                c.a = 1f;
                return c;
            }
            catch
            {
                return UiTheme.Accent;
            }
        }

        private static string StripInstanceSuffix(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            int at = raw.IndexOf('@');
            return at >= 0 ? raw.Substring(0, at) : raw;
        }

        private static void ExtractSkillTrigger(SkillTrigger st, int configIndex, ref UiIconInfo info)
        {
            info.RarityColor = SafeRarityColor(st.rarity);
            if (st.configs == null || st.configs.Length == 0) return;
            int idx = configIndex;
            if (idx < 0 || idx >= st.configs.Length) idx = 0;
            if (st.configs[idx] != null && st.configs[idx].triggerIcon != null)
            {
                info.Icon = st.configs[idx].triggerIcon;
            }
            else if (st.configs[0] != null && st.configs[0].triggerIcon != null)
            {
                info.Icon = st.configs[0].triggerIcon;
            }
        }

        private static string BuildGlyph(string key)
        {
            if (string.IsNullOrEmpty(key)) return "?";
            if (key.StartsWith("St_Q_", StringComparison.Ordinal)) return "Q";
            if (key.StartsWith("St_W_", StringComparison.Ordinal)) return "W";
            if (key.StartsWith("St_E_", StringComparison.Ordinal)) return "E";
            if (key.StartsWith("St_R_", StringComparison.Ordinal)) return "R";
            if (key.StartsWith("St_D_", StringComparison.Ordinal)) return "D";
            if (key.StartsWith("St_M_", StringComparison.Ordinal)) return "M";
            if (key.StartsWith("Gem_", StringComparison.Ordinal)) return "◆";
            if (key.StartsWith("Se_Star_", StringComparison.Ordinal)) return "★";
            if (key.StartsWith("Se_Elm_", StringComparison.Ordinal)) return "●";
            return key.Substring(0, 1).ToUpperInvariant();
        }
    }
}
