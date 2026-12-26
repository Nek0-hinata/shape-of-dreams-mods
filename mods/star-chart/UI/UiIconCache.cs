using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShapeOfDreamsStarChart.UI
{
    internal struct CachedIconInfo
    {
        public Sprite Sprite;
        public Color Tint;
        public string Glyph;
    }

    /// <summary>
    /// Runtime cache of native Shape of Dreams icons (Heroes, Skills, Gems, Stars, Lucid Dreams)
    /// loaded lightly via DewResources with scene-unload validation. Zero AssetBundles.
    /// </summary>
    internal static class UiIconCache
    {
        private struct Entry
        {
            public CachedIconInfo Info;
            public bool HadSprite;
        }

        private static readonly Dictionary<string, Entry> Cache =
            new Dictionary<string, Entry>(StringComparer.Ordinal);

        public static void Clear()
        {
            Cache.Clear();
        }

        public static CachedIconInfo ResolveHero(string heroKey)
        {
            string k = "h:" + (heroKey ?? string.Empty);
            CachedIconInfo cached;
            if (TryGet(k, out cached)) return cached;

            CachedIconInfo info = new CachedIconInfo();
            info.Tint = UiTheme.AccentGold;
            info.Glyph = "★";
            try
            {
                Hero h = DewResources.GetByShortTypeName<Hero>(heroKey, ResourceLoadSettings.Light);
                if (h != null)
                {
                    info.Sprite = h.icon;
                    info.Tint = h.mainColor;
                }
            }
            catch
            {
            }
            Store(k, info);
            return info;
        }

        public static CachedIconInfo ResolveSkill(string skillKey)
        {
            string k = "s:" + (skillKey ?? string.Empty);
            CachedIconInfo cached;
            if (TryGet(k, out cached)) return cached;

            CachedIconInfo info = new CachedIconInfo();
            info.Tint = UiTheme.AccentCyan;
            info.Glyph = "◈";
            try
            {
                SkillTrigger st = DewResources.GetByShortTypeName<SkillTrigger>(skillKey, ResourceLoadSettings.Light);
                if (st != null)
                {
                    if (st.configs != null && st.configs.Length > 0 && st.configs[0] != null)
                    {
                        info.Sprite = st.configs[0].triggerIcon;
                    }
                    info.Tint = SafeRarityColor(st.rarity);
                }
            }
            catch
            {
            }
            Store(k, info);
            return info;
        }

        public static CachedIconInfo ResolveGem(string gemKey)
        {
            string k = "g:" + (gemKey ?? string.Empty);
            CachedIconInfo cached;
            if (TryGet(k, out cached)) return cached;

            CachedIconInfo info = new CachedIconInfo();
            info.Tint = UiTheme.AccentGold;
            info.Glyph = "◆";
            try
            {
                Gem g = DewResources.GetByShortTypeName<Gem>(gemKey, ResourceLoadSettings.Light);
                if (g != null)
                {
                    info.Sprite = g.icon;
                    info.Tint = SafeRarityColor(g.rarity);
                }
            }
            catch
            {
            }
            Store(k, info);
            return info;
        }

        public static CachedIconInfo ResolveStar(string starKey)
        {
            string k = "st:" + (starKey ?? string.Empty);
            CachedIconInfo cached;
            if (TryGet(k, out cached)) return cached;

            CachedIconInfo info = new CachedIconInfo();
            info.Tint = UiTheme.AccentViolet;
            info.Glyph = "✦";
            try
            {
                StarEffect se = DewResources.GetByShortTypeName<StarEffect>(starKey, ResourceLoadSettings.Light);
                if (se != null)
                {
                    info.Sprite = se.starIcon != null ? se.starIcon : se.icon;
                    info.Tint = Color.Lerp(Dew.GetStarCategoryColor(se.type), Color.white, 0.35f);
                }
            }
            catch
            {
            }
            Store(k, info);
            return info;
        }

        public static CachedIconInfo ResolveLucidDream(string lucidKey)
        {
            string k = "ld:" + (lucidKey ?? string.Empty);
            CachedIconInfo cached;
            if (TryGet(k, out cached)) return cached;

            CachedIconInfo info = new CachedIconInfo();
            info.Tint = UiTheme.AccentViolet;
            info.Glyph = "☾";
            try
            {
                LucidDream ld = DewResources.GetByShortTypeName<LucidDream>(lucidKey, ResourceLoadSettings.Light);
                if (ld != null)
                {
                    info.Sprite = ld.icon;
                    info.Tint = ld.color;
                }
            }
            catch
            {
            }
            Store(k, info);
            return info;
        }

        private static bool TryGet(string key, out CachedIconInfo info)
        {
            Entry e;
            if (Cache.TryGetValue(key, out e))
            {
                if (!e.HadSprite || e.Info.Sprite != null)
                {
                    info = e.Info;
                    return true;
                }
                Cache.Remove(key);
            }
            info = default(CachedIconInfo);
            return false;
        }

        private static void Store(string key, CachedIconInfo info)
        {
            Entry e;
            e.Info = info;
            e.HadSprite = info.Sprite != null;
            Cache[key] = e;
        }

        private static Color SafeRarityColor(Rarity rarity)
        {
            try
            {
                return Dew.GetRarityColor(rarity);
            }
            catch
            {
                return UiTheme.TextPrimary;
            }
        }
    }
}
