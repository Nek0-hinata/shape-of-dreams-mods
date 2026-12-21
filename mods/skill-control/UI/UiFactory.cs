using System;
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

    /// <summary>
    /// Zero-AssetBundle procedural uGUI factory with Dream-Prism sprites, native icon badges,
    /// and safe ColorBlock buttons (Image.color stays Color.white so colors never square).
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
            // 1. General rounded 9-slice (6px radius)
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

            // 2. Crisp card sprite (4px radius with subtle top-edge sheen)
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

            // 3. Top accent prism gradient (128x2: transparent -> cyan -> soft gold -> transparent)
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

            // 4. Crisp checkmark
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
            if (root == null || _cachedBodyFont == null) return;
            TextMeshProUGUI[] texts = root.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                string n = texts[i].name;
                bool isHeading = n.IndexOf("Title", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Header", StringComparison.OrdinalIgnoreCase) >= 0;
                texts[i].font = isHeading ? _cachedHeadingFont : _cachedBodyFont;
            }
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
            SetLayout(labelText.gameObject, -1f, 15f, 1f, 0f);
            valueText = Text("Value", tile.transform, "0", 19f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, true, false);
            SetLayout(valueText.gameObject, -1f, 24f, 1f, 0f);
            subText = Text("Sub", tile.transform, string.Empty, 11f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
            SetLayout(subText.gameObject, -1f, 15f, 1f, 0f);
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
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.font = isHeading ? _cachedHeadingFont : _cachedBodyFont;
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
            // Keep Image.color = Color.white so ColorBlock owns tint without squaring.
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
            txt.fontSizeMin = Math.Max(8.5f, fontSize - 3.5f);
            txt.fontSizeMax = fontSize;
            Stretch(txt.rectTransform, 6f, 2f);
            if (onClick != null)
            {
                btn.onClick.AddListener(delegate { onClick(); });
            }
            return btn;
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
            GameObject row = Horizontal("Slider_" + label, parent, 10f, new RectOffset(4, 4, 2, 2), TextAnchor.MiddleLeft);
            SetLayout(row, -1f, 28f, 1f, 0f);

            labelText = Text("Label", row.transform, label, fontSize, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            SetLayout(labelText.gameObject, 210f, -1f, 0f, 0f);

            GameObject sliderGo = Rect("Slider", row.transform);
            SetLayout(sliderGo, -1f, 20f, 1f, 0f);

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
            SetLayout(capturedVal.gameObject, 58f, -1f, 0f, 0f);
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

        public static GameObject ScrollView(Transform parent, string name, out Transform content)
        {
            GameObject root = Rect(name, parent);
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
            return root;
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
        private Vector2 _offset;

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!DragEnabled || Target == null || Bounds == null) return;
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Bounds, eventData.position, eventData.pressEventCamera, out local);
            _offset = Target.anchoredPosition - local;
            Target.SetAsLastSibling();
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!DragEnabled || Target == null || Bounds == null) return;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Bounds, eventData.position, eventData.pressEventCamera, out local)) return;
            Target.anchoredPosition = Clamp(local + _offset);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (DragEnabled && Target != null && OnPositionChanged != null) OnPositionChanged(Target.anchoredPosition);
        }

        public void ClampToBounds()
        {
            if (Target == null || Bounds == null) return;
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
            return desired;
        }
    }
}
