using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Dream-Prism nocturnal palette tuned to harmonize with Shape of Dreams' native UI.
    /// </summary>
    internal static class UiTheme
    {
        public static readonly Color Surface = new Color(0.042f, 0.058f, 0.084f, 0.94f);
        public static readonly Color SurfaceRaised = new Color(0.095f, 0.130f, 0.175f, 1f);
        public static readonly Color SurfaceCard = new Color(0.062f, 0.084f, 0.118f, 0.94f);
        public static readonly Color SurfaceCardAlt = new Color(0.076f, 0.102f, 0.140f, 0.94f);
        public static readonly Color SurfaceHover = new Color(0.145f, 0.205f, 0.265f, 1f);
        public static readonly Color SurfaceSelected = new Color(0.11f, 0.40f, 0.48f, 1f);
        public static readonly Color Border = new Color(0.34f, 0.54f, 0.66f, 0.48f);
        public static readonly Color Divider = new Color(0.55f, 0.78f, 0.90f, 0.14f);
        public static readonly Color Text = new Color(0.95f, 0.97f, 0.99f, 1f);
        public static readonly Color TextMuted = new Color(0.62f, 0.71f, 0.78f, 1f);
        public static readonly Color Accent = new Color(0.28f, 0.82f, 0.88f, 1f);
        public static readonly Color Gold = new Color(1f, 0.84f, 0.36f, 1f);

        // Causal decomposition palette
        public static readonly Color CausalDirect = new Color(0.28f, 0.78f, 1f, 1f);
        public static readonly Color CausalChain = new Color(0.78f, 0.49f, 1f, 1f);
        public static readonly Color CausalProc = new Color(1f, 0.66f, 0.28f, 1f);

        // Damage type palette
        public static readonly Color Physical = new Color(1f, 0.58f, 0.22f, 1f);
        public static readonly Color Magic = new Color(0.25f, 0.72f, 1f, 1f);
        public static readonly Color Pure = new Color(0.92f, 0.94f, 0.98f, 1f);
        public static readonly Color Other = new Color(0.52f, 0.60f, 0.66f, 1f);

        // Support & delta palette
        public static readonly Color Heal = new Color(0.42f, 0.91f, 0.55f, 1f);
        public static readonly Color Shield = new Color(0.44f, 0.80f, 1f, 1f);
        public static readonly Color Positive = new Color(0.44f, 0.92f, 0.56f, 1f);
        public static readonly Color Negative = new Color(1f, 0.48f, 0.45f, 1f);
        public static readonly Color WarningBg = new Color(0.28f, 0.13f, 0.13f, 0.94f);
        public static readonly Color SelfDamageBg = new Color(0.22f, 0.14f, 0.09f, 0.94f);
        public static readonly Color BarTrack = new Color(1f, 1f, 1f, 0.08f);
        public static readonly Color IconBackdrop = new Color(0.03f, 0.04f, 0.06f, 0.92f);

        // Scaling breakdown palette
        public static readonly Color ScaleBase = new Color(0.60f, 0.68f, 0.76f, 1f);
        public static readonly Color ScaleLevel = new Color(0.48f, 0.86f, 0.66f, 1f);
        public static readonly Color ScaleAd = new Color(1f, 0.58f, 0.22f, 1f);
        public static readonly Color ScaleAp = new Color(0.28f, 0.76f, 1f, 1f);
        public static readonly Color ScaleArmor = new Color(0.95f, 0.80f, 0.36f, 1f);
        public static readonly Color ScaleHp = new Color(0.92f, 0.44f, 0.52f, 1f);
        public static readonly Color ScaleCrit = new Color(0.84f, 0.52f, 1f, 1f);
    }

    internal sealed class UiHeadingMarker : MonoBehaviour
    {
    }

    internal sealed class UiNonCjkFontMarker : MonoBehaviour
    {
    }

    internal sealed class UiFontSizeTag : MonoBehaviour
    {
        public float BaseSize;
        public float BaseMin;
        public float BaseMax;
        public bool WasAutoSized;
    }

    /// <summary>
    /// Zero-AssetBundle procedural uGUI factory with Dream-Prism sprites, native icon badges,
    /// safe ColorBlock buttons, explicit heading markers, and locale-aware TMP font fallbacks.
    /// </summary>
    internal static class UiFactory
    {
        private static Sprite _roundedSprite;
        private static Texture2D _roundedTex;
        private static Sprite _cardSprite;
        private static Texture2D _cardTex;
        private static Sprite _topAccentSprite;
        private static Texture2D _topAccentTex;
        private static Sprite _checkSprite;
        private static Texture2D _checkTex;
        private static TMP_FontAsset _cachedBodyFont;
        private static TMP_FontAsset _cachedHeadingFont;
        private static PropertyInfo _copyBufferProp;
        private static bool _copyBufferSearched;
        private static MethodInfo _forgetFallbackMethod;
        private static bool _forgetFallbackSearched;

        public static void DisposeSprites()
        {
            if (_roundedSprite != null) { UObject.Destroy(_roundedSprite); _roundedSprite = null; }
            if (_roundedTex != null) { UObject.Destroy(_roundedTex); _roundedTex = null; }
            if (_cardSprite != null) { UObject.Destroy(_cardSprite); _cardSprite = null; }
            if (_cardTex != null) { UObject.Destroy(_cardTex); _cardTex = null; }
            if (_topAccentSprite != null) { UObject.Destroy(_topAccentSprite); _topAccentSprite = null; }
            if (_topAccentTex != null) { UObject.Destroy(_topAccentTex); _topAccentTex = null; }
            if (_checkSprite != null) { UObject.Destroy(_checkSprite); _checkSprite = null; }
            if (_checkTex != null) { UObject.Destroy(_checkTex); _checkTex = null; }
        }

        public static Sprite RoundedSprite
        {
            get
            {
                if (_roundedSprite == null) EnsureSprites();
                return _roundedSprite;
            }
        }

        public static Sprite CardSprite
        {
            get
            {
                if (_cardSprite == null) EnsureSprites();
                return _cardSprite;
            }
        }

        public static Sprite TopAccentSprite
        {
            get
            {
                if (_topAccentSprite == null) EnsureSprites();
                return _topAccentSprite;
            }
        }

        public static Sprite CheckSprite
        {
            get
            {
                if (_checkSprite == null) EnsureSprites();
                return _checkSprite;
            }
        }

        private static void EnsureSprites()
        {
            const int size = 32;
            const float radius = 6f;
            _roundedTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            _roundedTex.wrapMode = TextureWrapMode.Clamp;
            _roundedTex.filterMode = FilterMode.Bilinear;
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Math.Max(0f, Math.Max(radius - x - 0.5f, x + 0.5f - (size - radius)));
                    float dy = Math.Max(0f, Math.Max(radius - y - 0.5f, y + 0.5f - (size - radius)));
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(radius - dist + 0.5f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            _roundedTex.SetPixels(pixels);
            _roundedTex.Apply(false, true);
            _roundedSprite = Sprite.Create(_roundedTex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(8, 8, 8, 8));

            const int csz = 24;
            const float cr = 4f;
            _cardTex = new Texture2D(csz, csz, TextureFormat.RGBA32, false);
            _cardTex.wrapMode = TextureWrapMode.Clamp;
            _cardTex.filterMode = FilterMode.Bilinear;
            Color[] cpix = new Color[csz * csz];
            for (int y = 0; y < csz; y++)
            {
                float lum = (y == csz - 1) ? 1.25f : ((y == csz - 2) ? 1.08f : 1f);
                for (int x = 0; x < csz; x++)
                {
                    float dx = Math.Max(0f, Math.Max(cr - x - 0.5f, x + 0.5f - (csz - cr)));
                    float dy = Math.Max(0f, Math.Max(cr - y - 0.5f, y + 0.5f - (csz - cr)));
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(cr - dist + 0.5f);
                    cpix[y * csz + x] = new Color(Math.Min(1f, lum), Math.Min(1f, lum), Math.Min(1f, lum), alpha);
                }
            }
            _cardTex.SetPixels(cpix);
            _cardTex.Apply(false, true);
            _cardSprite = Sprite.Create(_cardTex, new Rect(0, 0, csz, csz), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(6, 6, 6, 6));

            const int gw = 128;
            _topAccentTex = new Texture2D(gw, 2, TextureFormat.RGBA32, false);
            _topAccentTex.wrapMode = TextureWrapMode.Clamp;
            _topAccentTex.filterMode = FilterMode.Bilinear;
            Color[] gp = new Color[gw * 2];
            for (int x = 0; x < gw; x++)
            {
                float t = (float)x / (gw - 1);
                float env = Mathf.Sin(t * Mathf.PI);
                Color c = t < 0.65f
                    ? Color.Lerp(UiTheme.Accent, UiTheme.CausalDirect, t / 0.65f)
                    : Color.Lerp(UiTheme.CausalDirect, UiTheme.Gold, (t - 0.65f) / 0.35f);
                c.a = Mathf.Clamp01(env * 0.95f);
                gp[x] = c;
                gp[gw + x] = c;
            }
            _topAccentTex.SetPixels(gp);
            _topAccentTex.Apply(false, true);
            _topAccentSprite = Sprite.Create(_topAccentTex, new Rect(0, 0, gw, 2), new Vector2(0.5f, 0.5f), 100f);

            const int cs = 24;
            _checkTex = new Texture2D(cs, cs, TextureFormat.RGBA32, false);
            _checkTex.wrapMode = TextureWrapMode.Clamp;
            _checkTex.filterMode = FilterMode.Bilinear;
            Color[] cp = new Color[cs * cs];
            for (int i = 0; i < cp.Length; i++) cp[i] = new Color(1f, 1f, 1f, 0f);
            Vector2 p0 = new Vector2(4.5f, 12f);
            Vector2 p1 = new Vector2(9.5f, 6.5f);
            Vector2 p2 = new Vector2(19.5f, 17.5f);
            for (int y = 0; y < cs; y++)
            {
                for (int x = 0; x < cs; x++)
                {
                    Vector2 pt = new Vector2(x + 0.5f, y + 0.5f);
                    float d = Math.Min(DistToSegment(pt, p0, p1), DistToSegment(pt, p1, p2));
                    float a = Mathf.Clamp01(1.9f - d);
                    if (a > 0f) cp[y * cs + x] = new Color(1f, 1f, 1f, a);
                }
            }
            _checkTex.SetPixels(cp);
            _checkTex.Apply(false, true);
            _checkSprite = Sprite.Create(_checkTex, new Rect(0, 0, cs, cs), new Vector2(0.5f, 0.5f), 100f);
        }

        private static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq <= 0.0001f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            return Vector2.Distance(p, a + ab * t);
        }

        public static void RefreshFonts(GameObject root)
        {
            _cachedBodyFont = null;
            _cachedHeadingFont = null;
            ResolveFonts();
            string lang = Loc.CurrentLanguage();
            ApplyLocaleFontFallback(lang);
            if (root == null || _cachedBodyFont == null) return;

            // Polish & Turkish lack full diacritic coverage in the game's display heading font.
            bool headingUsesBody = string.Equals(lang, "pl-PL", StringComparison.OrdinalIgnoreCase)
                || string.Equals(lang, "tr-TR", StringComparison.OrdinalIgnoreCase);

            TextMeshProUGUI[] texts = root.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i].GetComponent<UiNonCjkFontMarker>() != null)
                {
                    TMP_FontAsset nonCjk = ResolveNonCjkFont(texts[i].text);
                    if (nonCjk != null)
                    {
                        texts[i].font = nonCjk;
                        texts[i].SetAllDirty();
                    }
                    continue;
                }
                bool isHeading = texts[i].GetComponent<UiHeadingMarker>() != null;
                TMP_FontAsset target = (isHeading && !headingUsesBody) ? _cachedHeadingFont : _cachedBodyFont;
                if (target != null)
                {
                    texts[i].font = target;
                    texts[i].SetAllDirty();
                }
            }
        }

        public static bool ContainsCjkOrHangul(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if ((c >= '\u3040' && c <= '\u30FF')
                    || (c >= '\u3400' && c <= '\u4DBF')
                    || (c >= '\u4E00' && c <= '\u9FFF')
                    || (c >= '\uF900' && c <= '\uFAFF')
                    || (c >= '\u1100' && c <= '\u11FF')
                    || (c >= '\u3130' && c <= '\u318F')
                    || (c >= '\uAC00' && c <= '\uD7AF'))
                {
                    return true;
                }
            }
            return false;
        }

        public static void ApplyNonCjkFont(TextMeshProUGUI tmp)
        {
            if (tmp == null) return;
            if (tmp.GetComponent<UiNonCjkFontMarker>() == null)
            {
                tmp.gameObject.AddComponent<UiNonCjkFontMarker>();
            }
            ResolveFonts();
            TMP_FontAsset chosen = ResolveNonCjkFont(tmp.text);
            if (chosen != null)
            {
                tmp.font = chosen;
                tmp.SetAllDirty();
            }
        }

        private static TMP_FontAsset ResolveNonCjkFont(string text)
        {
            if (_cachedBodyFont == null) ResolveFonts();
            if (string.IsNullOrEmpty(text)) return _cachedBodyFont;

            if (_cachedBodyFont != null && FontHasAllCharsDirect(_cachedBodyFont, text, false))
            {
                return _cachedBodyFont;
            }

            try
            {
                GlobalUIManager mgr = GlobalUIManager.softInstance;
                if (mgr != null)
                {
                    TMP_FontAsset found = FindNonCjkFontInTable(
                        mgr.fontBody != null ? mgr.fontBody.fallbackFontAssetTable : null,
                        text);
                    if (found != null) return found;
                    found = FindNonCjkFontInTable(
                        mgr.fontHeading != null ? mgr.fontHeading.fallbackFontAssetTable : null,
                        text);
                    if (found != null) return found;
                }
                TMP_FontAsset settingsFound = FindNonCjkFontInTable(TMP_Settings.fallbackFontAssets, text);
                if (settingsFound != null) return settingsFound;
            }
            catch
            {
            }

            return _cachedBodyFont;
        }

        private static TMP_FontAsset FindNonCjkFontInTable(List<TMP_FontAsset> table, string text)
        {
            if (table == null || table.Count == 0) return null;
            // Pass 1: Prefer EBGaramond (matches game serif style with full Latin Extended + Cyrillic coverage).
            for (int i = 0; i < table.Count; i++)
            {
                TMP_FontAsset cand = table[i];
                if (cand == null || IsCjkFontAsset(cand)) continue;
                if (cand.name != null && cand.name.IndexOf("EBGaramond", StringComparison.OrdinalIgnoreCase) >= 0
                    && FontHasAllCharsDirect(cand, text, true))
                {
                    return cand;
                }
            }
            // Pass 2: Any other non-CJK fallback font that natively supports every character in text.
            for (int i = 0; i < table.Count; i++)
            {
                TMP_FontAsset cand = table[i];
                if (cand == null || IsCjkFontAsset(cand)) continue;
                if (FontHasAllCharsDirect(cand, text, true))
                {
                    return cand;
                }
            }
            return null;
        }

        private static bool IsCjkFontAsset(TMP_FontAsset font)
        {
            if (font == null || string.IsNullOrEmpty(font.name)) return false;
            string n = font.name;
            if (n.IndexOf("simfang", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("cjk", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("nanum", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("malgun", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("batang", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("meiryo", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("yugothic", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("pingfang", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("fangsong", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("chinese", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("japanese", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("korean", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
            return n.IndexOf("SC", StringComparison.Ordinal) >= 0
                || n.IndexOf("TC", StringComparison.Ordinal) >= 0
                || n.IndexOf("JP", StringComparison.Ordinal) >= 0
                || n.IndexOf("KR", StringComparison.Ordinal) >= 0;
        }

        private static bool FontHasAllCharsDirect(TMP_FontAsset font, string text, bool tryAdd)
        {
            if (font == null || string.IsNullOrEmpty(text)) return false;
            try
            {
                Dictionary<uint, TMP_Character> lookup = font.characterLookupTable;
                for (int i = 0; i < text.Length; i++)
                {
                    char c = text[i];
                    if (char.IsWhiteSpace(c)) continue;
                    TMP_Character ch;
                    if (lookup != null && lookup.TryGetValue((uint)c, out ch))
                    {
                        if (ch == null || !ReferenceEquals(ch.textAsset, font)) return false;
                        continue;
                    }
                    if (!font.HasCharacter(c, false, tryAdd)) return false;
                    lookup = font.characterLookupTable;
                    if (lookup != null && lookup.TryGetValue((uint)c, out ch))
                    {
                        if (ch == null || !ReferenceEquals(ch.textAsset, font)) return false;
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void ApplyLocaleFontFallback(string lang)
        {
            try
            {
                GlobalUIManager mgr = GlobalUIManager.softInstance;
                if (mgr == null) return;
                bool changed = false;
                changed |= ReorderFallbackTable(mgr.fontBody, lang, false);
                changed |= ReorderFallbackTable(mgr.fontHeading, lang, true);
                if (changed)
                {
                    if (!_forgetFallbackSearched)
                    {
                        _forgetFallbackSearched = true;
                        _forgetFallbackMethod = typeof(GlobalUIManager).GetMethod(
                            "ForgetCachedFallbackCharacters",
                            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    }
                    if (_forgetFallbackMethod != null)
                    {
                        _forgetFallbackMethod.Invoke(mgr, null);
                    }
                }
            }
            catch
            {
            }
        }

        private static bool ReorderFallbackTable(TMP_FontAsset font, string lang, bool isHeading)
        {
            if (font == null || font.fallbackFontAssetTable == null || font.fallbackFontAssetTable.Count < 2) return false;
            List<TMP_FontAsset> table = new List<TMP_FontAsset>(font.fallbackFontAssetTable);
            bool modified = false;

            // Mirror GlobalUIManager.EnforceFontFallbackOrder for mod LanguageOverride:
            // JP vs SC ordering for Japanese / Chinese, simfang for zh-CN, EBGaramond for ru-RU, fontBody for pl-PL/tr-TR headings.
            int jpIdx = FindFontIndex(table, "JP");
            int scIdx = FindFontIndex(table, "SC");
            bool isJa = string.Equals(lang, "ja-JP", StringComparison.OrdinalIgnoreCase);
            if (jpIdx >= 0 && scIdx >= 0 && ((isJa && jpIdx > scIdx) || (!isJa && scIdx > jpIdx)))
            {
                TMP_FontAsset tmp = table[jpIdx];
                table[jpIdx] = table[scIdx];
                table[scIdx] = tmp;
                modified = true;
            }

            modified |= PrioritizeFallback(table, "simfang", string.Equals(lang, "zh-CN", StringComparison.OrdinalIgnoreCase));
            modified |= PrioritizeFallback(table, "EBGaramond", string.Equals(lang, "ru-RU", StringComparison.OrdinalIgnoreCase));
            if (isHeading)
            {
                bool needsBody = string.Equals(lang, "pl-PL", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(lang, "tr-TR", StringComparison.OrdinalIgnoreCase);
                modified |= PrioritizeFallback(table, "fontBody", needsBody);
            }

            if (modified)
            {
                font.fallbackFontAssetTable = table;
            }
            return modified;
        }

        private static int FindFontIndex(List<TMP_FontAsset> table, string substr)
        {
            for (int i = 0; i < table.Count; i++)
            {
                if (table[i] != null && table[i].name != null
                    && table[i].name.IndexOf(substr, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return i;
                }
            }
            return -1;
        }

        private static bool PrioritizeFallback(List<TMP_FontAsset> table, string substr, bool moveFront)
        {
            int idx = FindFontIndex(table, substr);
            if (idx < 0) return false;
            if (moveFront && idx > 0)
            {
                TMP_FontAsset item = table[idx];
                table.RemoveAt(idx);
                table.Insert(0, item);
                return true;
            }
            if (!moveFront && idx == 0)
            {
                TMP_FontAsset item = table[0];
                table.RemoveAt(0);
                table.Add(item);
                return true;
            }
            return false;
        }

        private static void ResolveFonts()
        {
            if (_cachedBodyFont != null) return;
            try
            {
                GlobalUIManager mgr = GlobalUIManager.softInstance;
                if (mgr != null)
                {
                    _cachedBodyFont = mgr.fontBody;
                    _cachedHeadingFont = mgr.fontHeading;
                }
            }
            catch
            {
            }
            if (_cachedBodyFont == null) _cachedBodyFont = TMP_Settings.defaultFontAsset;
            if (_cachedHeadingFont == null) _cachedHeadingFont = _cachedBodyFont;
        }

        public static void ApplyFontScale(GameObject root, float detailFontSize)
        {
            if (root == null) return;
            float scale = Mathf.Clamp(detailFontSize / 14f, 0.78f, 1.50f);
            TextMeshProUGUI[] texts = root.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                TextMeshProUGUI tmp = texts[i];
                if (tmp == null) continue;
                UiFontSizeTag tag = tmp.GetComponent<UiFontSizeTag>();
                if (tag == null)
                {
                    tag = tmp.gameObject.AddComponent<UiFontSizeTag>();
                    tag.BaseSize = tmp.fontSize;
                    tag.WasAutoSized = tmp.enableAutoSizing;
                    tag.BaseMin = tmp.fontSizeMin;
                    tag.BaseMax = tmp.fontSizeMax;
                }
                if (tag.WasAutoSized)
                {
                    float nMin = Mathf.Clamp(tag.BaseMin * scale, 7.5f, 24f);
                    float nMax = Mathf.Clamp(tag.BaseMax * scale, 9f, 30f);
                    if (Math.Abs(tmp.fontSizeMin - nMin) > 0.05f) tmp.fontSizeMin = nMin;
                    if (Math.Abs(tmp.fontSizeMax - nMax) > 0.05f) tmp.fontSizeMax = nMax;
                }
                else
                {
                    float nSize = Mathf.Clamp(tag.BaseSize * scale, 8.5f, 32f);
                    if (Math.Abs(tmp.fontSize - nSize) > 0.05f) tmp.fontSize = nSize;
                }
            }
        }

        public static bool CopyToClipboard(string text)
        {
            if (text == null) text = string.Empty;
            try
            {
                if (!_copyBufferSearched)
                {
                    _copyBufferSearched = true;
                    Type guiUtil = Type.GetType("UnityEngine.GUIUtility, UnityEngine.IMGUIModule", false);
                    if (guiUtil == null)
                    {
                        Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                        for (int i = 0; i < asms.Length; i++)
                        {
                            guiUtil = asms[i].GetType("UnityEngine.GUIUtility", false);
                            if (guiUtil != null) break;
                        }
                    }
                    if (guiUtil != null)
                    {
                        _copyBufferProp = guiUtil.GetProperty("systemCopyBuffer", BindingFlags.Public | BindingFlags.Static);
                    }
                }
                if (_copyBufferProp != null)
                {
                    _copyBufferProp.SetValue(null, text, null);
                    return true;
                }
            }
            catch
            {
            }
            return false;
        }

        public static string ShortKeyName(KeyCode key)
        {
            if (key == KeyCode.None) return "-";
            if (key == KeyCode.BackQuote) return "`";
            if (key == KeyCode.Minus) return "-";
            if (key == KeyCode.Equals) return "=";
            if (key == KeyCode.LeftBracket) return "[";
            if (key == KeyCode.RightBracket) return "]";
            if (key == KeyCode.Backslash) return "\\";
            if (key == KeyCode.Semicolon) return ";";
            if (key == KeyCode.Quote) return "'";
            if (key == KeyCode.Comma) return ",";
            if (key == KeyCode.Period) return ".";
            if (key == KeyCode.Slash) return "/";
            if (key == KeyCode.Space) return "Spc";
            if (key == KeyCode.Return) return "Ent";
            if (key == KeyCode.Tab) return "Tab";
            if (key == KeyCode.Insert) return "Ins";
            if (key == KeyCode.Delete) return "Del";
            if (key == KeyCode.PageUp) return "PgU";
            if (key == KeyCode.PageDown) return "PgD";
            string s = key.ToString();
            if (s.StartsWith("Alpha", StringComparison.Ordinal) && s.Length == 6) return s.Substring(5);
            if (s.StartsWith("Keypad", StringComparison.Ordinal)) return "N" + s.Substring(6);
            if (s.StartsWith("Mouse", StringComparison.Ordinal)) return "M" + s.Substring(5);
            return s.Length > 5 ? s.Substring(0, 5) : s;
        }

        public static Canvas CreateCanvas(Transform parent, string name, int sortingOrder)
        {
            GameObject go = new GameObject(
                name,
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            Canvas c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = sortingOrder;
            CanvasScaler cs = go.GetComponent<CanvasScaler>();
            cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            cs.referenceResolution = new Vector2(1920f, 1080f);
            cs.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            cs.matchWidthOrHeight = 0.5f;
            return c;
        }

        public static GameObject Rect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        public static GameObject Panel(string name, Transform parent, Color color, bool rounded, bool raycast)
        {
            GameObject go = Rect(name, parent);
            Image img = go.AddComponent<Image>();
            if (rounded)
            {
                img.sprite = RoundedSprite;
                img.type = Image.Type.Sliced;
            }
            img.color = color;
            img.raycastTarget = raycast;
            return go;
        }

        public static GameObject Card(string name, Transform parent, Color color, bool raycast)
        {
            GameObject go = Rect(name, parent);
            Image img = go.AddComponent<Image>();
            img.sprite = CardSprite;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = raycast;
            return go;
        }

        public static GameObject TopAccentBar(Transform parent, float height)
        {
            GameObject go = Rect("TopAccent", parent);
            Image img = go.AddComponent<Image>();
            img.sprite = TopAccentSprite;
            img.color = Color.white;
            img.raycastTarget = false;
            SetLayout(go, -1f, height, 1f, 0f);
            return go;
        }

        public static GameObject IconBadge(
            Transform parent,
            float size,
            out Image borderImg,
            out Image iconImg,
            out TextMeshProUGUI fallbackTxt)
        {
            GameObject frame = Card("IconBadge", parent, UiTheme.Accent, false);
            SetLayout(frame, size, size, 0f, 0f);
            borderImg = frame.GetComponent<Image>();

            GameObject inner = Panel("Inner", frame.transform, UiTheme.IconBackdrop, false, false);
            Stretch(inner.GetComponent<RectTransform>(), 2f, 2f);

            GameObject ig = Rect("Icon", inner.transform);
            iconImg = ig.AddComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            Stretch(iconImg.rectTransform, 0f, 0f);
            ig.SetActive(false);

            fallbackTxt = Text("Glyph", inner.transform, "?", Math.Max(10f, size * 0.44f), TextAlignmentOptions.Center, UiTheme.Text, true, false);
            Stretch(fallbackTxt.rectTransform, 0f, 0f);
            return frame;
        }

        public static void ApplyIcon(Image borderImg, Image iconImg, TextMeshProUGUI fallbackTxt, UiIconInfo info)
        {
            if (borderImg != null)
            {
                Color b = info.RarityColor;
                b.a = 0.90f;
                borderImg.color = b;
            }
            if (info.Icon != null)
            {
                if (iconImg != null)
                {
                    iconImg.sprite = info.Icon;
                    iconImg.color = Color.white;
                    iconImg.gameObject.SetActive(true);
                }
                if (fallbackTxt != null) fallbackTxt.gameObject.SetActive(false);
            }
            else
            {
                if (iconImg != null) iconImg.gameObject.SetActive(false);
                if (fallbackTxt != null)
                {
                    fallbackTxt.text = string.IsNullOrEmpty(info.FallbackGlyph) ? "?" : info.FallbackGlyph;
                    fallbackTxt.color = info.RarityColor;
                    fallbackTxt.gameObject.SetActive(true);
                }
            }
        }

        public static GameObject KpiTile(Transform parent, string label, out TextMeshProUGUI labelText, out TextMeshProUGUI valueText, out TextMeshProUGUI subText)
        {
            GameObject tile = Card("Kpi_" + label, parent, UiTheme.SurfaceCardAlt, false);
            VerticalLayoutGroup vl = tile.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 1f;
            vl.padding = new RectOffset(10, 10, 6, 6);
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            SetLayout(tile, -1f, -1f, 1f, 1f);

            labelText = Text("Label", tile.transform, label, 11f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
            labelText.enableAutoSizing = true;
            labelText.fontSizeMin = 8.5f;
            labelText.fontSizeMax = 11f;
            SetLayout(labelText.gameObject, -1f, 17f, 1f, 0f);

            valueText = Text("Value", tile.transform, "0", 19f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, true, false);
            valueText.enableAutoSizing = true;
            valueText.fontSizeMin = 12f;
            valueText.fontSizeMax = 19f;
            SetLayout(valueText.gameObject, -1f, 24f, 1f, 0f);

            subText = Text("Sub", tile.transform, string.Empty, 11f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
            subText.enableAutoSizing = true;
            subText.fontSizeMin = 8.5f;
            subText.fontSizeMax = 11f;
            SetLayout(subText.gameObject, -1f, 17f, 1f, 0f);
            return tile;
        }

        public static GameObject Horizontal(string name, Transform parent, float spacing, RectOffset padding, TextAnchor align)
        {
            GameObject go = Rect(name, parent);
            HorizontalLayoutGroup hl = go.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = spacing;
            hl.padding = padding ?? new RectOffset();
            hl.childAlignment = align;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;
            return go;
        }

        public static GameObject Vertical(string name, Transform parent, float spacing, RectOffset padding, TextAnchor align)
        {
            GameObject go = Rect(name, parent);
            VerticalLayoutGroup vl = go.AddComponent<VerticalLayoutGroup>();
            vl.spacing = spacing;
            vl.padding = padding ?? new RectOffset();
            vl.childAlignment = align;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            return go;
        }

        public static LayoutElement SetLayout(GameObject go, float prefW, float prefH, float flexW, float flexH)
        {
            LayoutElement le = go.GetComponent<LayoutElement>();
            if (le == null) le = go.AddComponent<LayoutElement>();
            le.preferredWidth = prefW;
            le.preferredHeight = prefH;
            le.flexibleWidth = flexW;
            le.flexibleHeight = flexH;
            return le;
        }

        public static TextMeshProUGUI Text(
            string name,
            Transform parent,
            string content,
            float fontSize,
            TextAlignmentOptions align,
            Color color,
            bool isHeading,
            bool wrap)
        {
            ResolveFonts();
            GameObject go = Rect(name, parent);
            if (isHeading) go.AddComponent<UiHeadingMarker>();
            string lang = Loc.CurrentLanguage();
            bool headingUsesBody = string.Equals(lang, "pl-PL", StringComparison.OrdinalIgnoreCase)
                || string.Equals(lang, "tr-TR", StringComparison.OrdinalIgnoreCase);

            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.font = (isHeading && !headingUsesBody) ? _cachedHeadingFont : _cachedBodyFont;
            tmp.text = content ?? string.Empty;
            tmp.fontSize = fontSize;
            tmp.alignment = align;
            tmp.color = color;
            tmp.richText = true;
            tmp.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            tmp.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            return tmp;
        }

        public static Button Button(
            string name,
            Transform parent,
            string label,
            float fontSize,
            float width,
            float height,
            Action onClick)
        {
            GameObject go = Panel(name, parent, Color.white, true, true);
            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            ColorBlock cb = btn.colors;
            cb.normalColor = UiTheme.SurfaceRaised;
            cb.highlightedColor = UiTheme.SurfaceHover;
            cb.pressedColor = UiTheme.SurfaceSelected;
            cb.selectedColor = UiTheme.SurfaceRaised;
            cb.fadeDuration = 0.04f;
            btn.colors = cb;
            if (width >= 0f || height >= 0f)
            {
                SetLayout(go, width, height, width < 0f ? 1f : 0f, 0f);
            }
            TextMeshProUGUI txt = Text("Label", go.transform, label, fontSize, TextAlignmentOptions.Center, UiTheme.Text, false, false);
            txt.enableAutoSizing = true;
            txt.fontSizeMin = Math.Max(7.5f, fontSize - 3.5f);
            txt.fontSizeMax = fontSize;
            Stretch(txt.rectTransform, 4f, 2f);
            if (onClick != null)
            {
                btn.onClick.AddListener(delegate { onClick(); });
            }
            return btn;
        }

        public static void SetButtonText(Button btn, string text)
        {
            if (btn == null) return;
            TextMeshProUGUI t = btn.GetComponentInChildren<TextMeshProUGUI>(true);
            if (t != null) t.text = text ?? string.Empty;
        }

        public static void SetButtonSelected(Button btn, bool selected)
        {
            if (btn == null) return;
            Color c = selected ? UiTheme.SurfaceSelected : UiTheme.SurfaceRaised;
            ColorBlock cb = btn.colors;
            cb.normalColor = c;
            cb.highlightedColor = selected ? UiTheme.SurfaceSelected : UiTheme.SurfaceHover;
            cb.selectedColor = c;
            btn.colors = cb;
            Graphic g = btn.targetGraphic;
            if (g != null) g.color = Color.white;
        }

        public static Toggle ToggleRow(Transform parent, string label, float fontSize, Func<bool> getter, Action<bool> setter, out TextMeshProUGUI labelText)
        {
            GameObject row = Horizontal("Toggle_" + label, parent, 8f, new RectOffset(4, 4, 2, 2), TextAnchor.MiddleLeft);
            SetLayout(row, -1f, 28f, 1f, 0f);

            GameObject box = Panel("Box", row.transform, UiTheme.SurfaceRaised, true, true);
            SetLayout(box, 20f, 20f, 0f, 0f);
            Outline outline = box.AddComponent<Outline>();
            outline.effectColor = UiTheme.Border;
            outline.effectDistance = new Vector2(1f, -1f);

            GameObject checkGo = Rect("Check", box.transform);
            Image checkImg = checkGo.AddComponent<Image>();
            checkImg.sprite = CheckSprite;
            checkImg.color = UiTheme.Accent;
            checkImg.raycastTarget = false;
            Stretch(checkImg.rectTransform, 2f, 2f);

            Toggle toggle = row.AddComponent<Toggle>();
            toggle.targetGraphic = box.GetComponent<Image>();
            toggle.graphic = checkImg;
            toggle.isOn = getter();
            toggle.onValueChanged.AddListener(delegate(bool v) { setter(v); });

            labelText = Text("Label", row.transform, label, fontSize, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            labelText.enableAutoSizing = true;
            labelText.fontSizeMin = Math.Max(9f, fontSize - 2.5f);
            labelText.fontSizeMax = fontSize;
            SetLayout(labelText.gameObject, -1f, -1f, 1f, 0f);
            return toggle;
        }

        public static Slider SliderRow(
            Transform parent,
            string label,
            float min,
            float max,
            bool whole,
            string format,
            float fontSize,
            Func<float> getter,
            Action<float> setter,
            out TextMeshProUGUI labelText,
            out TextMeshProUGUI valueText)
        {
            GameObject row = Horizontal("Slider_" + label, parent, 8f, new RectOffset(4, 4, 2, 2), TextAnchor.MiddleLeft);
            SetLayout(row, -1f, 28f, 1f, 0f);

            // Responsive label width so slider track remains usable even at 780px window width.
            labelText = Text("Label", row.transform, label, fontSize, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            labelText.enableAutoSizing = true;
            labelText.fontSizeMin = Math.Max(9f, fontSize - 2.5f);
            labelText.fontSizeMax = fontSize;
            LayoutElement lblLe = SetLayout(labelText.gameObject, 150f, -1f, 0.45f, 0f);
            lblLe.minWidth = 105f;

            GameObject sliderGo = Rect("Slider", row.transform);
            LayoutElement sldLe = SetLayout(sliderGo, 110f, 20f, 0.55f, 0f);
            sldLe.minWidth = 80f;

            GameObject bg = Panel("Background", sliderGo.transform, UiTheme.BarTrack, true, false);
            RectTransform bgRt = bg.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.3f);
            bgRt.anchorMax = new Vector2(1f, 0.7f);
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;

            GameObject fillArea = Rect("FillArea", sliderGo.transform);
            RectTransform faRt = fillArea.GetComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0f, 0.3f);
            faRt.anchorMax = new Vector2(1f, 0.7f);
            faRt.offsetMin = Vector2.zero;
            faRt.offsetMax = Vector2.zero;

            GameObject fill = Panel("Fill", fillArea.transform, UiTheme.Accent, true, false);
            Stretch(fill.GetComponent<RectTransform>(), 0f, 0f);

            GameObject handleArea = Rect("HandleArea", sliderGo.transform);
            Stretch(handleArea.GetComponent<RectTransform>(), 0f, 0f);
            GameObject handle = Panel("Handle", handleArea.transform, UiTheme.Text, true, true);
            handle.GetComponent<RectTransform>().sizeDelta = new Vector2(14f, 18f);

            Slider slider = sliderGo.AddComponent<Slider>();
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = whole;
            slider.fillRect = fill.GetComponent<RectTransform>();
            slider.handleRect = handle.GetComponent<RectTransform>();
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.value = getter();

            TextMeshProUGUI capturedVal = Text("Value", row.transform, getter().ToString(format), fontSize, TextAlignmentOptions.MidlineRight, UiTheme.Accent, false, false);
            SetLayout(capturedVal.gameObject, 52f, -1f, 0f, 0f);
            valueText = capturedVal;

            slider.onValueChanged.AddListener(delegate(float v)
            {
                setter(v);
                capturedVal.text = v.ToString(format);
            });
            return slider;
        }

        public static TMP_InputField InputRow(Transform parent, string label, float fontSize, Func<string> getter, Action<string> setter, out TextMeshProUGUI labelText)
        {
            GameObject row = Vertical("Input_" + label, parent, 2f, new RectOffset(4, 4, 2, 2), TextAnchor.UpperLeft);
            SetLayout(row, -1f, 50f, 1f, 0f);
            labelText = Text("Label", row.transform, label, fontSize - 1f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
            SetLayout(labelText.gameObject, -1f, 18f, 1f, 0f);

            GameObject box = Panel("Box", row.transform, UiTheme.SurfaceRaised, true, true);
            SetLayout(box, -1f, 28f, 1f, 0f);
            Outline boxOutline = box.AddComponent<Outline>();
            boxOutline.effectColor = UiTheme.Border;
            boxOutline.effectDistance = new Vector2(1f, -1f);

            GameObject textArea = Rect("TextArea", box.transform);
            textArea.AddComponent<RectMask2D>();
            Stretch(textArea.GetComponent<RectTransform>(), 8f, 2f);
            TextMeshProUGUI txt = Text("Text", textArea.transform, getter(), fontSize - 1f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            Stretch(txt.rectTransform, 0f, 0f);

            TMP_InputField input = box.AddComponent<TMP_InputField>();
            input.textViewport = textArea.GetComponent<RectTransform>();
            input.textComponent = txt;
            input.text = getter() ?? string.Empty;
            input.onValueChanged.AddListener(delegate(string v) { setter(v); });
            return input;
        }

        public static ScrollRect ScrollView(Transform parent, string name, out GameObject root, out Transform content)
        {
            root = Rect(name, parent);
            GameObject viewport = Rect("Viewport", root.transform);
            viewport.AddComponent<RectMask2D>();
            Image vpImg = viewport.AddComponent<Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0f);
            vpImg.raycastTarget = true;
            Stretch(viewport.GetComponent<RectTransform>(), 0f, 0f);

            GameObject contentGo = Vertical("Content", viewport.transform, 4f, new RectOffset(2, 6, 2, 2), TextAnchor.UpperLeft);
            RectTransform crt = contentGo.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0f, 1f);
            crt.anchorMax = new Vector2(1f, 1f);
            crt.pivot = new Vector2(0.5f, 1f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;
            ContentSizeFitter csf = contentGo.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            content = contentGo.transform;

            ScrollRect sr = root.AddComponent<ScrollRect>();
            sr.viewport = viewport.GetComponent<RectTransform>();
            sr.content = crt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 32f;
            return sr;
        }

        public static ScrollRect HorizontalScrollStrip(Transform parent, string name, float spacing, out GameObject root, out Transform content)
        {
            root = Rect(name, parent);
            GameObject viewport = Rect("Viewport", root.transform);
            viewport.AddComponent<RectMask2D>();
            Image vpImg = viewport.AddComponent<Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0f);
            vpImg.raycastTarget = true;
            Stretch(viewport.GetComponent<RectTransform>(), 0f, 0f);

            GameObject contentGo = Horizontal("Content", viewport.transform, spacing, new RectOffset(0, 4, 0, 0), TextAnchor.MiddleLeft);
            RectTransform crt = contentGo.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0f, 0f);
            crt.anchorMax = new Vector2(0f, 1f);
            crt.pivot = new Vector2(0f, 0.5f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;
            ContentSizeFitter csf = contentGo.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
            content = contentGo.transform;

            ScrollRect sr = root.AddComponent<ScrollRect>();
            sr.viewport = viewport.GetComponent<RectTransform>();
            sr.content = crt;
            sr.horizontal = true;
            sr.vertical = false;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 28f;
            return sr;
        }

        public static void ResetScrollTop(ScrollRect sr)
        {
            if (sr != null) sr.verticalNormalizedPosition = 1f;
        }

        public static void ClearChildrenImmediateSafe(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                child.gameObject.SetActive(false);
                child.SetParent(null, false);
                UObject.Destroy(child.gameObject);
            }
        }

        public static GameObject Divider(Transform parent, float height)
        {
            GameObject go = Panel("Divider", parent, UiTheme.Divider, false, false);
            SetLayout(go, -1f, height, 1f, 0f);
            return go;
        }

        public static GameObject SegmentBar(Transform parent, float height, out RectTransform[] segments, Color[] colors)
        {
            GameObject track = Panel("Bar", parent, UiTheme.BarTrack, false, false);
            SetLayout(track, -1f, height, 1f, 0f);
            segments = new RectTransform[colors.Length];
            for (int i = 0; i < colors.Length; i++)
            {
                GameObject seg = Panel("Seg" + i, track.transform, colors[i], false, false);
                segments[i] = seg.GetComponent<RectTransform>();
                seg.SetActive(false);
            }
            return track;
        }

        public static void SetSegment(RectTransform rt, float from, float to)
        {
            from = Mathf.Clamp01(from);
            to = Mathf.Clamp(to, from, 1f);
            rt.anchorMin = new Vector2(from, 0f);
            rt.anchorMax = new Vector2(to, 1f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.gameObject.SetActive(to - from > 0.0005f);
        }

        public static void Stretch(RectTransform rt, float padX, float padY)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        public static string FormatAmount(float value)
        {
            float abs = Math.Abs(value);
            if (abs >= 1000000000f) return (value / 1000000000f).ToString("0.00") + "b";
            if (abs >= 1000000f) return (value / 1000000f).ToString("0.00") + "m";
            if (abs >= 1000f) return (value / 1000f).ToString("0.0") + "k";
            return value.ToString("0");
        }

        public static string FormatSigned(float value)
        {
            return (value >= 0f ? "+" : string.Empty) + FormatAmount(value);
        }

        public static string FormatPercent(float ratio)
        {
            return (ratio * 100f).ToString("0.#") + "%";
        }

        public static string FormatMultiplier(float m)
        {
            return "×" + m.ToString("0.##");
        }

        public static string Trim(string value, int maxChars)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxChars) return value ?? string.Empty;
            return value.Substring(0, Math.Max(0, maxChars - 2)) + "..";
        }
    }

    internal sealed class RuntimeWindowDragHandle : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public RectTransform Target;
        public RectTransform Bounds;
        public bool DragEnabled = true;
        public Action<Vector2> OnPositionChanged;
        public bool IsDragging { get; private set; }
        private Vector2 _offset;

        private void OnDisable()
        {
            IsDragging = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!DragEnabled || Target == null || Bounds == null) return;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Bounds, eventData.position, eventData.pressEventCamera, out local)) return;
            IsDragging = true;
            _offset = Target.anchoredPosition - local;
            Target.SetAsLastSibling();
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!IsDragging || !DragEnabled || Target == null || Bounds == null) return;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Bounds, eventData.position, eventData.pressEventCamera, out local)) return;
            Target.anchoredPosition = Clamp(local + _offset);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!IsDragging) return;
            IsDragging = false;
            if (DragEnabled && Target != null)
            {
                Target.anchoredPosition = Clamp(Target.anchoredPosition);
                if (OnPositionChanged != null) OnPositionChanged(Target.anchoredPosition);
            }
        }

        public void ClampToBounds()
        {
            if (Target == null || Bounds == null || IsDragging) return;
            Target.anchoredPosition = Clamp(Target.anchoredPosition);
        }

        private Vector2 Clamp(Vector2 desired)
        {
            Vector2 bSize = Bounds.rect.size;
            Vector2 tSize = new Vector2(Target.rect.width * Target.localScale.x, Target.rect.height * Target.localScale.y);
            float minX = Bounds.rect.xMin - (Target.anchorMin.x * bSize.x - bSize.x * 0.5f) + tSize.x * Target.pivot.x + 6f;
            float maxX = Bounds.rect.xMax - (Target.anchorMax.x * bSize.x - bSize.x * 0.5f) - tSize.x * (1f - Target.pivot.x) - 6f;
            float minY = Bounds.rect.yMin - (Target.anchorMin.y * bSize.y - bSize.y * 0.5f) + tSize.y * Target.pivot.y + 6f;
            float maxY = Bounds.rect.yMax - (Target.anchorMax.y * bSize.y - bSize.y * 0.5f) - tSize.y * (1f - Target.pivot.y) - 6f;

            if (Target.anchorMin.x == 0.5f && Target.anchorMax.x == 0.5f)
            {
                float hw = tSize.x * 0.5f;
                float mx = Mathf.Max(0f, bSize.x * 0.5f - hw - 8f);
                desired.x = Mathf.Clamp(desired.x, -mx, mx);
            }
            else if (minX <= maxX)
            {
                desired.x = Mathf.Clamp(desired.x, minX, maxX);
            }
            else
            {
                // Target wider than bounds: pin right/leading edge inside screen instead of disabling clamp.
                desired.x = maxX;
            }

            if (Target.anchorMin.y == 0.5f && Target.anchorMax.y == 0.5f)
            {
                float hh = tSize.y * 0.5f;
                float my = Mathf.Max(0f, bSize.y * 0.5f - hh - 8f);
                desired.y = Mathf.Clamp(desired.y, -my, my);
            }
            else if (minY <= maxY)
            {
                desired.y = Mathf.Clamp(desired.y, minY, maxY);
            }
            else
            {
                // Target taller than bounds (e.g. ultrawide + many rows): pin top header on-screen.
                desired.y = maxY;
            }
            return desired;
        }
    }

    internal sealed class RuntimeWindowResizeHandle : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public RectTransform Target;
        public RectTransform Bounds;
        public RuntimeWindowDragHandle DragHandle;
        public Vector2 MinSize = new Vector2(780f, 540f);
        public Vector2 MaxSize = new Vector2(1600f, 1200f);
        public Action<Vector2> OnSizeChanged;
        public bool IsResizing { get; private set; }

        private Vector2 _startLocal;
        private Vector2 _startSize;

        private void OnDisable()
        {
            IsResizing = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (Target == null || Bounds == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Bounds, eventData.position, eventData.pressEventCamera, out _startLocal)) return;
            IsResizing = true;
            _startSize = Target.sizeDelta;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!IsResizing || Target == null || Bounds == null) return;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Bounds, eventData.position, eventData.pressEventCamera, out local)) return;
            Vector2 delta = local - _startLocal;
            float maxW = Mathf.Min(MaxSize.x, Mathf.Max(MinSize.x, Bounds.rect.width - 36f));
            float maxH = Mathf.Min(MaxSize.y, Mathf.Max(MinSize.y, Bounds.rect.height - 36f));
            // Target pivot is (0.5, 0.5): dragging bottom-right grows by 2x delta from center or 1x with position shift.
            float w = Mathf.Clamp(_startSize.x + delta.x * 2f, MinSize.x, maxW);
            float h = Mathf.Clamp(_startSize.y - delta.y * 2f, MinSize.y, maxH);
            Target.sizeDelta = new Vector2(w, h);
            if (DragHandle != null) DragHandle.ClampToBounds();
            if (OnSizeChanged != null) OnSizeChanged(Target.sizeDelta);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!IsResizing) return;
            IsResizing = false;
            if (Target != null && OnSizeChanged != null) OnSizeChanged(Target.sizeDelta);
        }
    }
}
