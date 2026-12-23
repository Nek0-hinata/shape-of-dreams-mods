using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using ShapeOfDreamsSaveManager.Core;

namespace ShapeOfDreamsSaveManager.UI
{
    internal sealed class HeroVisual
    {
        internal Sprite Icon;
        internal Color AccentColor;
        internal string Monogram;
    }

    internal static class UiTheme
    {
        // Surfaces & borders (Dark Cosmic Slate / Indigo + Starlight Cyan)
        internal static readonly Color Scrim = Hex(0x050812, 0.72f);
        internal static readonly Color WindowBg = Hex(0x0B101D, 0.96f);
        internal static readonly Color HeaderBg = Hex(0x0F172A, 0.98f);
        internal static readonly Color FooterBg = Hex(0x090D19, 0.98f);
        internal static readonly Color FrameBorder = Hex(0x2A3E63, 1.0f);
        internal static readonly Color TopHighlight = Hex(0x4CC9F0, 0.45f);
        internal static readonly Color TopGlowColor = Hex(0x4CC9F0, 0.08f);

        internal static readonly Color CardBg = Hex(0x11192B, 1.0f);
        internal static readonly Color CardHover = Hex(0x17233B, 1.0f);
        internal static readonly Color CardSelected = Hex(0x1A2B49, 1.0f);
        internal static readonly Color CardBorder = Hex(0x1F3050, 1.0f);
        internal static readonly Color CardSelectedBorder = Hex(0x4CC9F0, 0.95f);

        internal static readonly Color WellBg = Hex(0x080C17, 1.0f);
        internal static readonly Color WellBorder = Hex(0x22314F, 1.0f);
        internal static readonly Color FocusBorder = Hex(0x56CCF2, 1.0f);
        internal static readonly Color Divider = Hex(0x1E2E4D, 0.9f);

        // Button palettes
        internal static readonly Color PrimaryFill = Hex(0x1F6FEB, 1.0f);
        internal static readonly Color PrimaryHover = Hex(0x2F81F7, 1.0f);
        internal static readonly Color PrimaryPress = Hex(0x195CC6, 1.0f);
        internal static readonly Color PrimaryBorder = Hex(0x58A6FF, 0.85f);
        internal static readonly Color PrimaryText = Hex(0xF4F8FF, 1.0f);

        internal static readonly Color SecondaryFill = Hex(0x19243A, 1.0f);
        internal static readonly Color SecondaryHover = Hex(0x233352, 1.0f);
        internal static readonly Color SecondaryPress = Hex(0x131C2E, 1.0f);
        internal static readonly Color SecondaryBorder = Hex(0x30466D, 1.0f);
        internal static readonly Color SecondaryText = Hex(0xDCE6F7, 1.0f);

        internal static readonly Color GhostFill = Hex(0x11192B, 0.0f);
        internal static readonly Color GhostHover = Hex(0x1B2945, 0.90f);
        internal static readonly Color GhostPress = Hex(0x142038, 1.0f);
        internal static readonly Color GhostBorder = Hex(0x2A3E63, 0.0f);
        internal static readonly Color GhostHoverBorder = Hex(0x354F7D, 0.85f);
        internal static readonly Color GhostText = Hex(0xC2D1E8, 1.0f);

        internal static readonly Color DangerFill = Hex(0x471A26, 1.0f);
        internal static readonly Color DangerHover = Hex(0x632334, 1.0f);
        internal static readonly Color DangerPress = Hex(0x38131D, 1.0f);
        internal static readonly Color DangerBorder = Hex(0xB83B5E, 0.95f);
        internal static readonly Color DangerText = Hex(0xFFD6DF, 1.0f);

        internal static readonly Color TabActiveFill = Hex(0x1B3156, 1.0f);
        internal static readonly Color TabActiveBorder = Hex(0x4CC9F0, 0.90f);
        internal static readonly Color TabActiveText = Hex(0xF4F8FF, 1.0f);
        internal static readonly Color TabIdleFill = Hex(0x111A2D, 0.70f);
        internal static readonly Color TabIdleHover = Hex(0x182540, 0.95f);
        internal static readonly Color TabIdleBorder = Hex(0x223352, 0.75f);
        internal static readonly Color TabIdleText = Hex(0x9FB0CC, 1.0f);

        internal static readonly Color ChipActiveFill = Hex(0x1A3459, 1.0f);
        internal static readonly Color ChipActiveBorder = Hex(0x4CC9F0, 0.90f);
        internal static readonly Color ChipActiveText = Hex(0xEEF6FF, 1.0f);
        internal static readonly Color ChipIdleFill = Hex(0x10182A, 0.95f);
        internal static readonly Color ChipIdleHover = Hex(0x17243D, 1.0f);
        internal static readonly Color ChipIdleBorder = Hex(0x233454, 1.0f);
        internal static readonly Color ChipIdleText = Hex(0x9FB0CC, 1.0f);

        internal static readonly Color DisabledFill = Hex(0x111725, 0.85f);
        internal static readonly Color DisabledBorder = Hex(0x1D283E, 0.70f);
        internal static readonly Color DisabledText = Hex(0x52627E, 1.0f);

        // Semantic Accents
        internal static readonly Color AccentCyan = Hex(0x4CC9F0, 1.0f);
        internal static readonly Color AccentViolet = Hex(0xA78BFA, 1.0f);
        internal static readonly Color AccentAmber = Hex(0xF59E0B, 1.0f);
        internal static readonly Color AccentGold = Hex(0xFBBF24, 1.0f);
        internal static readonly Color AccentEmerald = Hex(0x34D399, 1.0f);
        internal static readonly Color AccentRose = Hex(0xFB7185, 1.0f);
        internal static readonly Color AccentSlate = Hex(0x647696, 1.0f);

        // Party stat accents
        internal static readonly Color StatGold = Hex(0xF2C94C, 1.0f);
        internal static readonly Color StatDust = Hex(0x56CCF2, 1.0f);
        internal static readonly Color StatPlat = Hex(0xC5D1EB, 1.0f);
        internal static readonly Color StatSkill = Hex(0xA78BFA, 1.0f);
        internal static readonly Color StatEssence = Hex(0x6EE7B7, 1.0f);

        // Typography
        internal static readonly Color TextPrimary = Hex(0xEEF3FC, 1.0f);
        internal static readonly Color TextSecondary = Hex(0x9FB0CC, 1.0f);
        internal static readonly Color TextMuted = Hex(0x647696, 1.0f);

        // Switch & scrollbar
        internal static readonly Color SwitchTrackOff = Hex(0x1A253D, 1.0f);
        internal static readonly Color SwitchTrackOn = Hex(0x1F6FEB, 1.0f);
        internal static readonly Color SwitchKnob = Hex(0xF4F8FF, 1.0f);
        internal static readonly Color ScrollTrack = Hex(0x0D1424, 0.65f);
        internal static readonly Color ScrollHandle = Hex(0x2D4369, 0.90f);
        internal static readonly Color ScrollHandleHover = Hex(0x4CC9F0, 0.95f);

        // Procedural sprite cache
        private static readonly List<Texture2D> _textures = new List<Texture2D>();
        private static readonly List<Sprite> _sprites = new List<Sprite>();
        private static readonly Dictionary<string, HeroVisual> _heroCache = new Dictionary<string, HeroVisual>(StringComparer.Ordinal);

        private static bool _spritesReady;
        internal static Sprite Rounded6 { get; private set; }
        internal static Sprite Rounded8 { get; private set; }
        internal static Sprite Rounded12 { get; private set; }
        internal static Sprite Border6 { get; private set; }
        internal static Sprite Border8 { get; private set; }
        internal static Sprite Border12 { get; private set; }
        internal static Sprite Pill { get; private set; }
        internal static Sprite PillBorder { get; private set; }
        internal static Sprite Circle { get; private set; }
        internal static Sprite TopGlow { get; private set; }
        internal static Sprite RadialVignette { get; private set; }
        internal static Sprite IconStarDiamond { get; private set; }
        internal static Sprite IconChevronDown { get; private set; }
        internal static Sprite IconChevronRight { get; private set; }
        internal static Sprite IconStar { get; private set; }
        internal static Sprite IconCross { get; private set; }
        internal static Sprite IconAudioOn { get; private set; }
        internal static Sprite IconAudioOff { get; private set; }
        internal static Sprite IconCheck { get; private set; }
        internal static Sprite IconPlay { get; private set; }

        private static TMP_FontAsset _bodyFont;
        private static TMP_FontAsset _headingFont;
        private static TMP_FontAsset _headingBoldFont;
        private static TMP_FontAsset _headingLightFont;

        internal static TMP_FontAsset BodyFont
        {
            get
            {
                EnsureFonts();
                return _bodyFont;
            }
        }

        internal static TMP_FontAsset HeadingFont
        {
            get
            {
                EnsureFonts();
                return _headingFont;
            }
        }

        internal static TMP_FontAsset HeadingBoldFont
        {
            get
            {
                EnsureFonts();
                return _headingBoldFont;
            }
        }

        internal static TMP_FontAsset HeadingLightFont
        {
            get
            {
                EnsureFonts();
                return _headingLightFont;
            }
        }

        internal static void EnsureInitialized()
        {
            EnsureFonts();
            EnsureSprites();
        }

        internal static Color Hex(int rgb, float alpha)
        {
            float r = ((rgb >> 16) & 0xFF) / 255f;
            float g = ((rgb >> 8) & 0xFF) / 255f;
            float b = (rgb & 0xFF) / 255f;
            return new Color(r, g, b, alpha);
        }

        internal static Color WithAlpha(Color c, float alpha)
        {
            return new Color(c.r, c.g, c.b, alpha);
        }

        internal static Color KindAccent(SlotKind kind)
        {
            switch (kind)
            {
                case SlotKind.StageEntry: return AccentViolet;
                case SlotKind.Backup: return AccentAmber;
                default: return AccentCyan;
            }
        }

        internal static Color KindBadgeBg(SlotKind kind)
        {
            return WithAlpha(KindAccent(kind), 0.16f);
        }

        internal static Color KindBadgeBorder(SlotKind kind)
        {
            return WithAlpha(KindAccent(kind), 0.45f);
        }

        internal static void PlayTick()
        {
            try
            {
                GlobalUIManager mgr = GlobalUIManager.softInstance;
                if (mgr != null) mgr.PlayTickSFX();
            }
            catch
            {
            }
        }

        internal static HeroVisual GetHeroVisual(string heroType, string localizedHeroName)
        {
            string key = string.IsNullOrEmpty(heroType) ? "__unknown__" : heroType;
            HeroVisual cached;
            if (_heroCache.TryGetValue(key, out cached))
            {
                if (string.IsNullOrEmpty(cached.Monogram))
                {
                    cached.Monogram = ExtractMonogram(localizedHeroName, heroType);
                }
                return cached;
            }

            HeroVisual visual = new HeroVisual();
            visual.AccentColor = AccentCyan;
            visual.Monogram = ExtractMonogram(localizedHeroName, heroType);

            if (!string.IsNullOrEmpty(heroType))
            {
                try
                {
                    Hero hero = DewResources.GetByShortTypeName<Hero>(heroType, ResourceLoadSettings.Light);
                    if (hero != null)
                    {
                        visual.Icon = hero.icon;
                        Color c = hero.mainColor;
                        if (c.a > 0.1f)
                        {
                            float lum = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
                            if (lum < 0.35f)
                            {
                                c = Color.Lerp(c, Color.white, 0.35f);
                            }
                            visual.AccentColor = new Color(c.r, c.g, c.b, 1f);
                        }
                    }
                }
                catch
                {
                }
            }

            _heroCache[key] = visual;
            return visual;
        }

        internal static void Dispose()
        {
            for (int i = 0; i < _sprites.Count; i++)
            {
                if (_sprites[i] != null) UnityEngine.Object.Destroy(_sprites[i]);
            }
            _sprites.Clear();

            for (int i = 0; i < _textures.Count; i++)
            {
                if (_textures[i] != null) UnityEngine.Object.Destroy(_textures[i]);
            }
            _textures.Clear();

            _heroCache.Clear();
            Rounded6 = null;
            Rounded8 = null;
            Rounded12 = null;
            Border6 = null;
            Border8 = null;
            Border12 = null;
            Pill = null;
            PillBorder = null;
            Circle = null;
            TopGlow = null;
            RadialVignette = null;
            IconStarDiamond = null;
            IconChevronDown = null;
            IconChevronRight = null;
            IconStar = null;
            IconCross = null;
            IconAudioOn = null;
            IconAudioOff = null;
            IconCheck = null;
            IconPlay = null;
            _spritesReady = false;
            _bodyFont = null;
            _headingFont = null;
            _headingBoldFont = null;
            _headingLightFont = null;
        }

        private static void EnsureFonts()
        {
            if (_bodyFont != null && _headingBoldFont != null) return;

            GlobalUIManager mgr = GlobalUIManager.softInstance;
            if (mgr != null)
            {
                if (_bodyFont == null) _bodyFont = mgr.fontBody;
                if (_headingFont == null) _headingFont = mgr.fontHeading;
                if (_headingBoldFont == null) _headingBoldFont = mgr.fontHeadingBold;
                if (_headingLightFont == null) _headingLightFont = mgr.fontHeadingLight;
            }

            if (_bodyFont == null && DewGUI.widgetTextBody != null)
            {
                _bodyFont = DewGUI.widgetTextBody.font;
            }
            if (_bodyFont == null)
            {
                _bodyFont = TMP_Settings.defaultFontAsset;
            }
            if (_headingFont == null) _headingFont = _bodyFont;
            if (_headingBoldFont == null) _headingBoldFont = _headingFont;
            if (_headingLightFont == null) _headingLightFont = _bodyFont;
        }

        private static void EnsureSprites()
        {
            if (_spritesReady && Rounded8 != null) return;
            _spritesReady = true;

            Rounded6 = CreateRoundedSprite(32, 6f, 0f, 8f);
            Rounded8 = CreateRoundedSprite(32, 8f, 0f, 10f);
            Rounded12 = CreateRoundedSprite(48, 12f, 0f, 14f);
            Border6 = CreateRoundedSprite(32, 6f, 1.5f, 8f);
            Border8 = CreateRoundedSprite(32, 8f, 1.5f, 10f);
            Border12 = CreateRoundedSprite(48, 12f, 1.75f, 14f);
            Pill = CreateRoundedSprite(32, 15f, 0f, 15f);
            PillBorder = CreateRoundedSprite(32, 15f, 1.5f, 15f);
            Circle = CreateCircleSprite(32, 14.5f);
            TopGlow = CreateVerticalGradientSprite(4, 32);
            RadialVignette = CreateRadialVignetteSprite(128);
            IconStarDiamond = CreateStarDiamondSprite(48);
            IconChevronDown = CreateChevronSprite(28, false);
            IconChevronRight = CreateChevronSprite(28, true);
            IconStar = CreateFivePointStarSprite(32);
            IconCross = CreateCrossSprite(24);
            IconAudioOn = CreateSpeakerSprite(32, false);
            IconAudioOff = CreateSpeakerSprite(32, true);
            IconCheck = CreateCheckSprite(28);
            IconPlay = CreatePlaySprite(28);
        }

        private static Sprite CreateRoundedSprite(int size, float radius, float strokeWidth, float border)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            float inset = 0.5f;
            float bx = half - radius - inset;
            float by = half - radius - inset;

            for (int y = 0; y < size; y++)
            {
                float py = Mathf.Abs((y + 0.5f) - half);
                for (int x = 0; x < size; x++)
                {
                    float px = Mathf.Abs((x + 0.5f) - half);
                    float qx = px - bx;
                    float qy = py - by;
                    float outside = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f));
                    float inside = Mathf.Min(Mathf.Max(qx, qy), 0f);
                    float dist = outside + inside - radius;

                    float alpha;
                    if (strokeWidth <= 0f)
                    {
                        alpha = Mathf.Clamp01(0.5f - dist);
                    }
                    else
                    {
                        float outerAlpha = Mathf.Clamp01(0.5f - dist);
                        float innerAlpha = Mathf.Clamp01(0.5f - (dist + strokeWidth));
                        alpha = Mathf.Clamp01(outerAlpha - innerAlpha);
                    }

                    byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _textures.Add(tex);

            Sprite sprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
            sprite.hideFlags = HideFlags.DontSave;
            _sprites.Add(sprite);
            return sprite;
        }

        private static Sprite CreateCircleSprite(int size, float radius)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float dy = (y + 0.5f) - half;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - radius;
                    float alpha = Mathf.Clamp01(0.5f - dist);
                    byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _textures.Add(tex);

            Sprite sprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f);
            sprite.hideFlags = HideFlags.DontSave;
            _sprites.Add(sprite);
            return sprite;
        }

        private static Sprite CreateVerticalGradientSprite(int width, int height)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color32[] pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                // y=0 is bottom, y=height-1 is top
                float t = (float)y / (float)(height - 1);
                float curved = t * t;
                byte a = (byte)Mathf.RoundToInt(curved * 255f);
                for (int x = 0; x < width; x++)
                {
                    pixels[y * width + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _textures.Add(tex);

            Sprite sprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, width, height),
                new Vector2(0.5f, 0.5f),
                100f);
            sprite.hideFlags = HideFlags.DontSave;
            _sprites.Add(sprite);
            return sprite;
        }

        private static Sprite CreateStarDiamondSprite(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            float radius = half - 2f;
            for (int y = 0; y < size; y++)
            {
                float ny = Mathf.Abs((y + 0.5f) - half) / radius;
                for (int x = 0; x < size; x++)
                {
                    float nx = Mathf.Abs((x + 0.5f) - half) / radius;
                    // Concave 4-point star (astroid/superellipse p = 0.62)
                    float metric = Mathf.Pow(nx, 0.62f) + Mathf.Pow(ny, 0.62f);
                    float distPx = (metric - 1.0f) * radius * 0.65f;
                    float alpha = Mathf.Clamp01(0.5f - distPx);
                    byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _textures.Add(tex);

            Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.DontSave;
            _sprites.Add(sprite);
            return sprite;
        }

        private static Sprite CreateChevronSprite(int size, bool pointRight)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            // Clean solid filled triangle chevron
            Vector2 p0;
            Vector2 p1;
            Vector2 p2;
            if (pointRight)
            {
                p0 = new Vector2(half - 4.5f, half + 7.5f);
                p1 = new Vector2(half - 4.5f, half - 7.5f);
                p2 = new Vector2(half + 6.5f, half);
            }
            else
            {
                p0 = new Vector2(half - 7.5f, half + 4.5f);
                p1 = new Vector2(half + 7.5f, half + 4.5f);
                p2 = new Vector2(half, half - 6.5f);
            }

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = SignedDistanceTriangle(p, p0, p1, p2);
                    float alpha = Mathf.Clamp01(0.5f - d);
                    byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _textures.Add(tex);

            Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.DontSave;
            _sprites.Add(sprite);
            return sprite;
        }

        private static Sprite CreateFivePointStarSprite(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            float outerR = half - 2f;
            float innerR = outerR * 0.44f;

            Vector2[] verts = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float angle = (90f + i * 36f) * Mathf.Deg2Rad;
                float r = (i % 2 == 0) ? outerR : innerR;
                verts[i] = new Vector2(half + Mathf.Cos(angle) * r, half + Mathf.Sin(angle) * r);
            }

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float minDist = float.MaxValue;
                    bool inside = false;
                    for (int i = 0, j = 9; i < 10; j = i++)
                    {
                        Vector2 a = verts[j];
                        Vector2 b = verts[i];
                        float segDist = DistanceToSegment(p, a, b);
                        if (segDist < minDist) minDist = segDist;
                        if (((b.y > p.y) != (a.y > p.y)) &&
                            (p.x < (a.x - b.x) * (p.y - b.y) / (a.y - b.y + 1e-6f) + b.x))
                        {
                            inside = !inside;
                        }
                    }
                    float signed = inside ? -minDist : minDist;
                    float alpha = Mathf.Clamp01(0.5f - signed);
                    byte al = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, al);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _textures.Add(tex);

            Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.DontSave;
            _sprites.Add(sprite);
            return sprite;
        }

        private static Sprite CreateCrossSprite(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color32[] pixels = new Color32[size * size];
            float pad = 5.5f;
            float strokeHalf = 1.4f;
            Vector2 a1 = new Vector2(pad, pad);
            Vector2 b1 = new Vector2(size - pad, size - pad);
            Vector2 a2 = new Vector2(pad, size - pad);
            Vector2 b2 = new Vector2(size - pad, pad);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = Mathf.Min(DistanceToSegment(p, a1, b1), DistanceToSegment(p, a2, b2)) - strokeHalf;
                    float alpha = Mathf.Clamp01(0.5f - d);
                    byte al = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, al);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _textures.Add(tex);

            Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.DontSave;
            _sprites.Add(sprite);
            return sprite;
        }

        private static Sprite CreateRadialVignetteSprite(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float dy = ((y + 0.5f) - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float dx = ((x + 0.5f) - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    // Transparent center (~0.25 radius) blending smoothly toward opaque edges
                    float t = Mathf.Clamp01((r - 0.28f) / 0.92f);
                    float smooth = t * t * (3f - 2f * t);
                    byte a = (byte)Mathf.RoundToInt(smooth * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _textures.Add(tex);

            Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.DontSave;
            _sprites.Add(sprite);
            return sprite;
        }

        private static Sprite CreateSpeakerSprite(int size, bool muted)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color32[] pixels = new Color32[size * size];
            float s = size / 32f;

            // Speaker body box + horn trapezoid
            Vector2 h0 = new Vector2(10f * s, 12.2f * s);
            Vector2 h1 = new Vector2(17.5f * s, 6.8f * s);
            Vector2 h2 = new Vector2(17.5f * s, 25.2f * s);
            Vector2 h3 = new Vector2(10f * s, 19.8f * s);

            Vector2 arcCenter = new Vector2(16.8f * s, 16f * s);
            Vector2 slashA = new Vector2(20.5f * s, 11.2f * s);
            Vector2 slashB = new Vector2(27.5f * s, 20.8f * s);
            Vector2 slashC = new Vector2(27.5f * s, 11.2f * s);
            Vector2 slashD = new Vector2(20.5f * s, 20.8f * s);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);

                    // Box [4.5..10.5] x [12.0..20.0]
                    float bx = Mathf.Abs(p.x - 7.5f * s) - 3.0f * s;
                    float by = Mathf.Abs(p.y - 16.0f * s) - 4.0f * s;
                    float boxDist = Mathf.Sqrt(Mathf.Max(bx, 0f) * Mathf.Max(bx, 0f) + Mathf.Max(by, 0f) * Mathf.Max(by, 0f)) + Mathf.Min(Mathf.Max(bx, by), 0f) - 0.8f * s;

                    // Horn (two triangles)
                    float t0 = SignedDistanceTriangle(p, h0, h1, h2);
                    float t1 = SignedDistanceTriangle(p, h0, h2, h3);
                    float d = Mathf.Min(boxDist, Mathf.Min(t0, t1));

                    if (!muted)
                    {
                        Vector2 rel = p - arcCenter;
                        float ang = Mathf.Atan2(rel.y, rel.x) * Mathf.Rad2Deg;
                        if (ang >= -46f && ang <= 46f)
                        {
                            float rad = rel.magnitude;
                            float wave1 = Mathf.Abs(rad - 5.2f * s) - 1.15f * s;
                            float wave2 = Mathf.Abs(rad - 9.4f * s) - 1.15f * s;
                            d = Mathf.Min(d, Mathf.Min(wave1, wave2));
                        }
                    }
                    else
                    {
                        float x1 = DistanceToSegment(p, slashA, slashB) - 1.3f * s;
                        float x2 = DistanceToSegment(p, slashC, slashD) - 1.3f * s;
                        d = Mathf.Min(d, Mathf.Min(x1, x2));
                    }

                    float alpha = Mathf.Clamp01(0.5f - d);
                    byte al = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, al);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _textures.Add(tex);

            Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.DontSave;
            _sprites.Add(sprite);
            return sprite;
        }

        private static Sprite CreateCheckSprite(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color32[] pixels = new Color32[size * size];
            float s = size / 28f;
            Vector2 p0 = new Vector2(6.0f * s, 14.0f * s);
            Vector2 p1 = new Vector2(11.6f * s, 8.2f * s);
            Vector2 p2 = new Vector2(22.2f * s, 19.6f * s);
            float strokeHalf = 1.85f * s;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = Mathf.Min(DistanceToSegment(p, p0, p1), DistanceToSegment(p, p1, p2)) - strokeHalf;
                    float alpha = Mathf.Clamp01(0.5f - d);
                    byte al = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, al);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _textures.Add(tex);

            Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.DontSave;
            _sprites.Add(sprite);
            return sprite;
        }

        private static Sprite CreatePlaySprite(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color32[] pixels = new Color32[size * size];
            float s = size / 28f;
            Vector2 a = new Vector2(8.2f * s, 6.2f * s);
            Vector2 b = new Vector2(8.2f * s, 21.8f * s);
            Vector2 c = new Vector2(21.6f * s, 14.0f * s);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = SignedDistanceTriangle(p, a, b, c) - 0.5f * s;
                    float alpha = Mathf.Clamp01(0.5f - d);
                    byte al = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, al);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _textures.Add(tex);

            Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.DontSave;
            _sprites.Add(sprite);
            return sprite;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float denom = Vector2.Dot(ab, ab);
            float t = denom <= 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / denom);
            Vector2 proj = a + ab * t;
            return Vector2.Distance(p, proj);
        }

        private static float SignedDistanceTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d0 = DistanceToSegment(p, a, b);
            float d1 = DistanceToSegment(p, b, c);
            float d2 = DistanceToSegment(p, c, a);
            float minD = Mathf.Min(d0, Mathf.Min(d1, d2));

            float s0 = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
            float s1 = (c.x - b.x) * (p.y - b.y) - (c.y - b.y) * (p.x - b.x);
            float s2 = (a.x - c.x) * (p.y - c.y) - (a.y - c.y) * (p.x - c.x);
            bool inside = (s0 >= 0f && s1 >= 0f && s2 >= 0f) || (s0 <= 0f && s1 <= 0f && s2 <= 0f);
            return inside ? -minD : minD;
        }

        private static string ExtractMonogram(string localizedName, string heroType)
        {
            string source = !string.IsNullOrWhiteSpace(localizedName) && localizedName != "?"
                ? localizedName.Trim()
                : (heroType ?? "").Replace("Hero_", "").Trim();
            if (string.IsNullOrEmpty(source)) return "?";
            return source.Substring(0, 1).ToUpperInvariant();
        }
    }
}
