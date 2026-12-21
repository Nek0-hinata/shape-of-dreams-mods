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
    /// Runtime cache of native Shape of Dreams Sprite icons and rarity colors.
    /// Zero AssetBundle dependency; falls back cleanly to monogram glyphs if missing.
    /// </summary>
    internal static class UiIconCache
    {
        private static readonly Dictionary<string, UiIconInfo> Cache = new Dictionary<string, UiIconInfo>();

        public static void Clear()
        {
            Cache.Clear();
        }

        public static UiIconInfo ResolveSkill(string skillKey, int configIndex, Hero liveHero)
        {
            string key = string.IsNullOrEmpty(skillKey) ? "unknown" : skillKey;
            string cacheKey = "sk:" + key + ":" + configIndex;
            UiIconInfo cached;
            if (Cache.TryGetValue(cacheKey, out cached) && cached.Icon != null)
            {
                return cached;
            }

            UiIconInfo info = new UiIconInfo();
            info.RarityColor = UiTheme.Accent;
            info.FallbackGlyph = BuildGlyph(key);

            try
            {
                if (key == "builtin:basic_attack")
                {
                    info.RarityColor = UiTheme.Physical;
                    info.FallbackGlyph = "A";
                    if (liveHero != null && liveHero.Ability != null && liveHero.Ability.attackAbility != null)
                    {
                        AbilityTrigger atk = liveHero.Ability.attackAbility;
                        if (atk.configs != null && atk.configs.Length > 0 && atk.configs[0] != null && atk.configs[0].triggerIcon != null)
                        {
                            info.Icon = atk.configs[0].triggerIcon;
                        }
                    }
                    Cache[cacheKey] = info;
                    return info;
                }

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
                                Cache[cacheKey] = info;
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
                    Cache[cacheKey] = info;
                    return info;
                }

                Gem gemPrefab = prefab as Gem;
                if (gemPrefab != null)
                {
                    info.Icon = gemPrefab.icon;
                    info.RarityColor = SafeRarityColor(gemPrefab.rarity);
                    Cache[cacheKey] = info;
                    return info;
                }

                StatusEffect sePrefab = prefab as StatusEffect;
                if (sePrefab != null)
                {
                    info.Icon = sePrefab.icon;
                    info.RarityColor = key.StartsWith("Se_Elm_", StringComparison.Ordinal) ? UiTheme.CausalProc : UiTheme.Accent;
                    Cache[cacheKey] = info;
                    return info;
                }
            }
            catch
            {
            }

            Cache[cacheKey] = info;
            return info;
        }

        public static UiIconInfo ResolveGem(string gemTypeName, Hero liveHero)
        {
            string key = string.IsNullOrEmpty(gemTypeName) ? "unknown" : gemTypeName;
            string cacheKey = "gm:" + key;
            UiIconInfo cached;
            if (Cache.TryGetValue(cacheKey, out cached) && cached.Icon != null)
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
                            Cache[cacheKey] = info;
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

            Cache[cacheKey] = info;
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
                string typeName = sourceKey.Substring(4);
                int at = typeName.IndexOf('@');
                if (at >= 0) typeName = typeName.Substring(0, at);
                return ResolveGem(typeName, liveHero);
            }
            if (sourceKey.StartsWith("skill:", StringComparison.Ordinal))
            {
                return ResolveSkill(sourceKey.Substring(6), 0, liveHero);
            }
            if (sourceKey.StartsWith("status:", StringComparison.Ordinal))
            {
                string typeName = sourceKey.Substring(7);
                UiIconInfo info = ResolveSkill(typeName, 0, liveHero);
                if (info.Icon == null) info.FallbackGlyph = "S";
                return info;
            }
            if (sourceKey.StartsWith("star:", StringComparison.Ordinal))
            {
                UiIconInfo info = new UiIconInfo();
                info.RarityColor = UiTheme.Gold;
                info.FallbackGlyph = "★";
                return info;
            }
            string raw = sourceKey;
            int colon = raw.IndexOf(':');
            if (colon >= 0) raw = raw.Substring(colon + 1);
            return ResolveSkill(raw, 0, liveHero);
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
            if (key.StartsWith("Se_Elm_", StringComparison.Ordinal)) return "●";
            return key.Substring(0, 1).ToUpperInvariant();
        }
    }
}
