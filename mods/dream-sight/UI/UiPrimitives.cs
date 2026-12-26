using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamSight.UI
{
    internal sealed class UiHeadingTag : MonoBehaviour { }

    /// <summary>
    /// Zero-AssetBundle procedural SDF sprite generator, locale-aware TMP font binder,
    /// and lightweight uGUI control builders for DreamSight.
    /// Every Texture2D/Sprite is tagged HideFlags.DontSave and destroyed cleanly on DisposeSprites().
    /// </summary>
    internal static class UiPrimitives
    {
        private static Texture2D _roundedTex;
        private static Sprite _roundedSprite;
        private static Texture2D _topGlowTex;
        private static Sprite _topGlowSprite;
        private static Texture2D _circleTex;
        private static Sprite _circleSprite;
        private static Texture2D _ringTex;
        private static Sprite _ringSprite;
        private static Texture2D _cursorHaloTex;
        private static Sprite _cursorHaloSprite;
        private static Texture2D _cursorCrossTex;
        private static Sprite _cursorCrossSprite;
        private static Texture2D _chevronTex;
        private static Sprite _chevronSprite;

        private static TMP_FontAsset _cachedBodyFont;
        private static TMP_FontAsset _cachedHeadingFont;
        private static MethodInfo _forgetFallbackMethod;
        private static bool _forgetFallbackSearched;

        public static Sprite RoundedSprite { get { EnsureSprites(); return _roundedSprite; } }
        public static Sprite TopGlowSprite { get { EnsureSprites(); return _topGlowSprite; } }
        public static Sprite CircleSprite { get { EnsureSprites(); return _circleSprite; } }
        public static Sprite RingSprite { get { EnsureSprites(); return _ringSprite; } }
        public static Sprite CursorHaloSprite { get { EnsureSprites(); return _cursorHaloSprite; } }
        public static Sprite CursorCrossSprite { get { EnsureSprites(); return _cursorCrossSprite; } }
        public static Sprite ChevronSprite { get { EnsureSprites(); return _chevronSprite; } }

        public static void DisposeSprites()
        {
            DestroyObj(ref _roundedSprite);
            DestroyObj(ref _roundedTex);
            DestroyObj(ref _topGlowSprite);
            DestroyObj(ref _topGlowTex);
            DestroyObj(ref _circleSprite);
            DestroyObj(ref _circleTex);
            DestroyObj(ref _ringSprite);
            DestroyObj(ref _ringTex);
            DestroyObj(ref _cursorHaloSprite);
            DestroyObj(ref _cursorHaloTex);
            DestroyObj(ref _cursorCrossSprite);
            DestroyObj(ref _cursorCrossTex);
            DestroyObj(ref _chevronSprite);
            DestroyObj(ref _chevronTex);
        }

        private static void DestroyObj<T>(ref T obj) where T : UObject
        {
            if (obj != null)
            {
                try { UObject.Destroy(obj); }
                catch { }
                obj = null;
            }
        }

        private static void EnsureSprites()
        {
            if (_roundedSprite != null) return;

            _roundedTex = CreateRoundedRectTexture(32, 6f);
            _roundedSprite = CreateSprite(_roundedTex, new Vector4(8f, 8f, 8f, 8f));

            _topGlowTex = CreateTopGlowTexture(128);
            _topGlowSprite = CreateSprite(_topGlowTex, Vector4.zero);

            _circleTex = CreateCircleTexture(64, false, 0f);
            _circleSprite = CreateSprite(_circleTex, Vector4.zero);

            _ringTex = CreateCircleTexture(64, true, 0.14f);
            _ringSprite = CreateSprite(_ringTex, Vector4.zero);

            _cursorHaloTex = CreateOutlinedHaloTexture(64);
            _cursorHaloSprite = CreateSprite(_cursorHaloTex, Vector4.zero);

            _cursorCrossTex = CreateOutlinedCrosshairTexture(64);
            _cursorCrossSprite = CreateSprite(_cursorCrossTex, Vector4.zero);

            _chevronTex = CreateChevronTexture(48);
            _chevronSprite = CreateSprite(_chevronTex, Vector4.zero);
        }

        private static Sprite CreateSprite(Texture2D tex, Vector4 border)
        {
            Sprite s = border == Vector4.zero
                ? Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f)
                : Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            s.hideFlags = HideFlags.DontSave;
            return s;
        }

        private static Texture2D CreateRoundedRectTexture(int size, float radius)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Math.Max(0f, Math.Max(radius - x - 0.5f, x + 0.5f - (size - radius)));
                    float dy = Math.Max(0f, Math.Max(radius - y - 0.5f, y + 0.5f - (size - radius)));
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(radius - dist + 0.5f);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateTopGlowTexture(int width)
        {
            Texture2D tex = new Texture2D(width, 2, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color[] px = new Color[width * 2];
            for (int x = 0; x < width; x++)
            {
                float t = (float)x / (width - 1);
                float env = Mathf.Sin(t * Mathf.PI);
                Color c = t < 0.6f
                    ? Color.Lerp(UiTheme.AccentCyan, UiTheme.AccentEmerald, t / 0.6f)
                    : Color.Lerp(UiTheme.AccentEmerald, UiTheme.AccentGold, (t - 0.6f) / 0.4f);
                c.a = Mathf.Clamp01(env * 0.95f);
                px[x] = c;
                px[width + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateCircleTexture(int size, bool hollow, float thicknessRatio)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color[] px = new Color[size * size];
            float half = size * 0.5f;
            float outerR = half - 1.5f;
            float innerR = outerR * (1f - thicknessRatio);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) - half;
                    float dy = (y + 0.5f) - half;
                    float r = (float)Math.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(outerR - r + 0.65f);
                    if (hollow)
                    {
                        float innerA = Mathf.Clamp01(r - innerR + 0.65f);
                        a = Math.Min(a, innerA);
                    }
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateOutlinedHaloTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color[] px = new Color[size * size];
            float half = size * 0.5f;
            float ringR = half * 0.68f;
            float coreHalfW = 2.0f;
            float shadowHalfW = 3.6f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) - half;
                    float dy = (y + 0.5f) - half;
                    float r = (float)Math.Sqrt(dx * dx + dy * dy);
                    float dRing = Math.Abs(r - ringR);
                    float coreA = Mathf.Clamp01(coreHalfW - dRing + 0.7f);
                    float shadowA = Mathf.Clamp01(shadowHalfW - dRing + 0.7f);

                    // Crisp center dot with dark rim for pinpoint cursor tracking
                    float dotCore = Mathf.Clamp01(2.2f - r + 0.6f);
                    float dotShadow = Mathf.Clamp01(3.8f - r + 0.6f);

                    float white = Math.Max(coreA, dotCore);
                    float dark = Math.Max(shadowA, dotShadow);
                    if (dark <= 0.001f)
                    {
                        px[y * size + x] = new Color(0f, 0f, 0f, 0f);
                    }
                    else
                    {
                        float lum = white / Math.Max(0.001f, dark);
                        px[y * size + x] = new Color(lum, lum, lum, dark);
                    }
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateOutlinedCrosshairTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color[] px = new Color[size * size];
            float half = size * 0.5f;
            float innerGap = 7f;
            float outerLen = half - 4f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Math.Abs((x + 0.5f) - half);
                    float dy = Math.Abs((y + 0.5f) - half);
                    float r = (float)Math.Sqrt(dx * dx + dy * dy);

                    bool inHoriz = dx >= innerGap && dx <= outerLen;
                    bool inVert = dy >= innerGap && dy <= outerLen;
                    float armDist = 999f;
                    if (inHoriz) armDist = Math.Min(armDist, dy);
                    if (inVert) armDist = Math.Min(armDist, dx);

                    float coreA = Mathf.Clamp01(1.6f - armDist + 0.6f);
                    float shadowA = Mathf.Clamp01(3.1f - armDist + 0.6f);

                    float dotCore = Mathf.Clamp01(2.1f - r + 0.6f);
                    float dotShadow = Mathf.Clamp01(3.5f - r + 0.6f);

                    float white = Math.Max(coreA, dotCore);
                    float dark = Math.Max(shadowA, dotShadow);
                    if (dark <= 0.001f)
                    {
                        px[y * size + x] = new Color(0f, 0f, 0f, 0f);
                    }
                    else
                    {
                        float lum = white / Math.Max(0.001f, dark);
                        px[y * size + x] = new Color(lum, lum, lum, dark);
                    }
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateChevronTexture(int size)
        {
            // Right-pointing high-contrast chevron arrow (rotated by AngleDegrees at runtime)
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color[] px = new Color[size * size];

            Vector2 tip = new Vector2(size * 0.84f, size * 0.50f);
            Vector2 top = new Vector2(size * 0.24f, size * 0.84f);
            Vector2 bot = new Vector2(size * 0.24f, size * 0.16f);
            Vector2 notch = new Vector2(size * 0.42f, size * 0.50f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    bool inside = PointInTriangle(p, tip, top, notch) || PointInTriangle(p, tip, notch, bot);
                    float edgeDist = Math.Min(
                        Math.Min(DistToSegment(p, tip, top), DistToSegment(p, tip, bot)),
                        Math.Min(DistToSegment(p, top, notch), DistToSegment(p, bot, notch)));

                    if (inside)
                    {
                        float borderShade = edgeDist < 1.8f ? 0.35f : 1.0f;
                        px[y * size + x] = new Color(borderShade, borderShade, borderShade, 1f);
                    }
                    else
                    {
                        float outlineA = Mathf.Clamp01(1.8f - edgeDist);
                        px[y * size + x] = new Color(0.06f, 0.08f, 0.12f, outlineA);
                    }
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = CrossSign(p, a, b);
            float d2 = CrossSign(p, b, c);
            float d3 = CrossSign(p, c, a);
            bool hasNeg = (d1 < 0f) || (d2 < 0f) || (d3 < 0f);
            bool hasPos = (d1 > 0f) || (d2 > 0f) || (d3 > 0f);
            return !(hasNeg && hasPos);
        }

        private static float CrossSign(Vector2 p1, Vector2 p2, Vector2 p3)
        {
            return (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
        }

        private static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq <= 0.0001f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            return Vector2.Distance(p, a + ab * t);
        }

        public static Canvas CreateOverlayCanvas(Transform parent, string name, int sortingOrder, bool interactive)
        {
            GameObject go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            Canvas canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = sortingOrder;

            CanvasScaler scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            if (interactive)
            {
                go.AddComponent<GraphicRaycaster>();
            }
            return canvas;
        }

        public static TMP_FontAsset GetBodyFont()
        {
            if (_cachedBodyFont == null)
            {
                try
                {
                    GlobalUIManager gui = ManagerBase<GlobalUIManager>.softInstance;
                    if (gui != null) _cachedBodyFont = gui.fontBody;
                }
                catch { }
            }
            return _cachedBodyFont;
        }

        public static TMP_FontAsset GetHeadingFont()
        {
            if (_cachedHeadingFont == null)
            {
                try
                {
                    GlobalUIManager gui = ManagerBase<GlobalUIManager>.softInstance;
                    if (gui != null) _cachedHeadingFont = gui.fontHeadingBold != null ? gui.fontHeadingBold : gui.fontHeading;
                }
                catch { }
            }
            return _cachedHeadingFont != null ? _cachedHeadingFont : GetBodyFont();
        }

        public static void RefreshFonts(GameObject root)
        {
            if (root == null) return;
            _cachedBodyFont = null;
            _cachedHeadingFont = null;

            TMP_FontAsset body = GetBodyFont();
            TMP_FontAsset heading = GetHeadingFont();
            TryForgetFallbackCache();

            TMP_Text[] texts = root.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                TMP_Text t = texts[i];
                if (t == null) continue;
                bool isHeading = t.GetComponent<UiHeadingTag>() != null;
                TMP_FontAsset f = isHeading ? heading : body;
                if (f != null) t.font = f;
            }
        }

        private static void TryForgetFallbackCache()
        {
            if (!_forgetFallbackSearched)
            {
                _forgetFallbackSearched = true;
                _forgetFallbackMethod = typeof(GlobalUIManager).GetMethod(
                    "ForgetCachedFallbackCharacters",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);
            }
            if (_forgetFallbackMethod == null) return;
            try
            {
                if (_forgetFallbackMethod.IsStatic)
                {
                    _forgetFallbackMethod.Invoke(null, null);
                }
                else
                {
                    GlobalUIManager gui = ManagerBase<GlobalUIManager>.softInstance;
                    if (gui != null) _forgetFallbackMethod.Invoke(gui, null);
                }
            }
            catch { }
        }

        public static GameObject CreatePanel(Transform parent, string name, Color color)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            Image img = go.AddComponent<Image>();
            img.sprite = RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = color;
            return go;
        }

        public static TextMeshProUGUI CreateText(Transform parent, string name, string content, float fontSize, Color color, TextAlignmentOptions align, bool heading)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            if (heading) go.AddComponent<UiHeadingTag>();

            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            TMP_FontAsset font = heading ? GetHeadingFont() : GetBodyFont();
            if (font != null) tmp.font = font;
            tmp.text = content ?? string.Empty;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        public static Button CreateButton(Transform parent, string name, string label, float width, float height, Color bg, Color hover, Action onClick, out TextMeshProUGUI labelText)
        {
            GameObject go = CreatePanel(parent, name, bg);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(width, height);
            LayoutElement le = go.AddComponent<LayoutElement>();
            if (width > 0f) le.preferredWidth = width;
            if (height > 0f) le.preferredHeight = height;

            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = Color.Lerp(Color.white, UiTheme.AccentCyan, 0.25f);
            cb.pressedColor = new Color(0.80f, 0.90f, 0.96f, 1f);
            cb.selectedColor = Color.white;
            cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.65f);
            btn.colors = cb;

            labelText = CreateText(go.transform, "Label", label, 15f, UiTheme.TextPrimary, TextAlignmentOptions.Center, false);
            RectTransform lrt = labelText.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(8f, 2f);
            lrt.offsetMax = new Vector2(-8f, -2f);

            if (onClick != null)
            {
                btn.onClick.AddListener(delegate
                {
                    try
                    {
                        GlobalUIManager gui = ManagerBase<GlobalUIManager>.softInstance;
                        if (gui != null) gui.PlayTickSFX();
                    }
                    catch { }
                    onClick();
                });
            }

            return btn;
        }

        public static Slider CreateSlider(Transform parent, string name, float min, float max, float initial, Action<float> onValueChanged)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            RectTransform rrt = root.AddComponent<RectTransform>();
            rrt.sizeDelta = new Vector2(210f, 22f);
            LayoutElement le = root.AddComponent<LayoutElement>();
            le.preferredWidth = 210f;
            le.preferredHeight = 22f;

            GameObject bg = CreatePanel(root.transform, "Background", UiTheme.TrackBg);
            RectTransform bgRt = bg.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.35f);
            bgRt.anchorMax = new Vector2(1f, 0.65f);
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;

            GameObject fillArea = new GameObject("FillArea");
            fillArea.transform.SetParent(root.transform, false);
            RectTransform faRt = fillArea.AddComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0f, 0.35f);
            faRt.anchorMax = new Vector2(1f, 0.65f);
            faRt.offsetMin = Vector2.zero;
            faRt.offsetMax = Vector2.zero;

            GameObject fill = CreatePanel(fillArea.transform, "Fill", UiTheme.AccentCyan);
            RectTransform fillRt = fill.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;

            GameObject handleArea = new GameObject("HandleArea");
            handleArea.transform.SetParent(root.transform, false);
            RectTransform haRt = handleArea.AddComponent<RectTransform>();
            haRt.anchorMin = Vector2.zero;
            haRt.anchorMax = Vector2.one;
            haRt.offsetMin = new Vector2(6f, 0f);
            haRt.offsetMax = new Vector2(-6f, 0f);

            GameObject handle = new GameObject("Handle");
            handle.transform.SetParent(handleArea.transform, false);
            RectTransform hRt = handle.AddComponent<RectTransform>();
            hRt.sizeDelta = new Vector2(16f, 16f);
            Image hImg = handle.AddComponent<Image>();
            hImg.sprite = CircleSprite;
            hImg.color = UiTheme.TextPrimary;

            Slider slider = root.AddComponent<Slider>();
            slider.fillRect = fillRt;
            slider.handleRect = hRt;
            slider.targetGraphic = hImg;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = Mathf.Clamp(initial, min, max);

            if (onValueChanged != null)
            {
                slider.onValueChanged.AddListener(delegate(float v) { onValueChanged(v); });
            }

            return slider;
        }
    }
}
