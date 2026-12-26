using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ShapeOfDreamsStarChart.UI
{
    /// <summary>
    /// Zero-AssetBundle procedural SDF 9-slice UI primitives and 13-language TMP font helpers.
    /// All generated Texture2D/Sprite assets use HideFlags.DontSave and are cleanly released in Dispose().
    /// </summary>
    internal static class UiPrimitives
    {
        private static readonly List<UnityEngine.Object> OwnedAssets = new List<UnityEngine.Object>();
        private static Sprite _roundedFill;
        private static Sprite _roundedBorder;
        private static TMP_FontAsset _bodyFont;
        private static TMP_FontAsset _headingFont;
        private static string _lastFallbackLang = string.Empty;

        public static Sprite RoundedFill
        {
            get
            {
                if (_roundedFill == null) _roundedFill = CreateRoundedSprite(32, 8f, 0f, false);
                return _roundedFill;
            }
        }

        public static Sprite RoundedBorder
        {
            get
            {
                if (_roundedBorder == null) _roundedBorder = CreateRoundedSprite(32, 8f, 1.6f, true);
                return _roundedBorder;
            }
        }

        public static void DisposeOwnedAssets()
        {
            for (int i = OwnedAssets.Count - 1; i >= 0; i--)
            {
                if (OwnedAssets[i] != null)
                {
                    try { UnityEngine.Object.Destroy(OwnedAssets[i]); } catch { }
                }
            }
            OwnedAssets.Clear();
            _roundedFill = null;
            _roundedBorder = null;
            _bodyFont = null;
            _headingFont = null;
            _lastFallbackLang = string.Empty;
        }

        public static TMP_FontAsset ResolveBodyFont()
        {
            if (_bodyFont == null)
            {
                GlobalUIManager mgr = GlobalUIManager.softInstance;
                if (mgr != null)
                {
                    _bodyFont = mgr.fontBody;
                    _headingFont = mgr.fontHeading;
                }
                if (_bodyFont == null) _bodyFont = TMP_Settings.defaultFontAsset;
                if (_headingFont == null) _headingFont = _bodyFont;
            }
            EnsureFontFallbackOrder();
            return _bodyFont;
        }

        public static TMP_FontAsset ResolveHeadingFont()
        {
            ResolveBodyFont();
            return _headingFont != null ? _headingFont : _bodyFont;
        }

        public static void EnsureFontFallbackOrder()
        {
            string lang = Loc.CurrentLanguage();
            if (string.Equals(lang, _lastFallbackLang, StringComparison.Ordinal)) return;
            _lastFallbackLang = lang;

            try
            {
                if (_bodyFont == null || _bodyFont.fallbackFontAssetTable == null) return;
                List<TMP_FontAsset> table = _bodyFont.fallbackFontAssetTable;
                if (table.Count < 2) return;

                string preferHint = null;
                if (lang == "ja-JP") preferHint = "JP";
                else if (lang == "ko-KR") preferHint = "KR";
                else if (lang == "zh-TW") preferHint = "TC";
                else if (lang == "zh-CN") preferHint = "SC";
                else if (lang == "ru-RU" || lang == "pl-PL" || lang == "tr-TR") preferHint = "Latin";

                if (string.IsNullOrEmpty(preferHint)) return;
                for (int i = 1; i < table.Count; i++)
                {
                    TMP_FontAsset fa = table[i];
                    if (fa != null && fa.name != null && fa.name.IndexOf(preferHint, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        table.RemoveAt(i);
                        table.Insert(0, fa);
                        break;
                    }
                }
            }
            catch
            {
            }
        }

        public static RectTransform CreateRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            RectTransform rt = (RectTransform)go.transform;
            if (parent != null) rt.SetParent(parent, false);
            return rt;
        }

        public static void StretchFill(RectTransform rt, float left, float top, float right, float bottom)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        public static Image CreatePanel(string name, Transform parent, Color fillColor, Color borderColor, bool raycast)
        {
            RectTransform rt = CreateRect(name, parent);
            Image bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = RoundedFill;
            bg.type = Image.Type.Sliced;
            bg.color = fillColor;
            bg.raycastTarget = raycast;

            if (borderColor.a > 0.005f)
            {
                RectTransform borderRt = CreateRect("Border", rt);
                StretchFill(borderRt, 0f, 0f, 0f, 0f);
                Image borderImg = borderRt.gameObject.AddComponent<Image>();
                borderImg.sprite = RoundedBorder;
                borderImg.type = Image.Type.Sliced;
                borderImg.color = borderColor;
                borderImg.raycastTarget = false;
            }
            return bg;
        }

        public static TextMeshProUGUI CreateText(
            string name,
            Transform parent,
            string text,
            float fontSize,
            Color color,
            TextAlignmentOptions alignment,
            bool heading)
        {
            RectTransform rt = CreateRect(name, parent);
            TextMeshProUGUI tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.font = heading ? ResolveHeadingFont() : ResolveBodyFont();
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.enableWordWrapping = true;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            tmp.text = text ?? string.Empty;
            return tmp;
        }

        public static Button CreateButton(
            string name,
            Transform parent,
            string label,
            float fontSize,
            Color fillColor,
            Color hoverColor,
            Color borderColor,
            Action onClick)
        {
            Image bg = CreatePanel(name, parent, fillColor, borderColor, true);
            Button btn = bg.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = Color.Lerp(Color.white, hoverColor, 0.35f);
            cb.pressedColor = new Color(0.82f, 0.86f, 0.94f, 1f);
            cb.disabledColor = new Color(0.55f, 0.55f, 0.60f, 0.65f);
            btn.colors = cb;

            TextMeshProUGUI txt = CreateText("Label", bg.transform, label, fontSize, UiTheme.TextPrimary, TextAlignmentOptions.Center, false);
            txt.enableWordWrapping = false;
            StretchFill(txt.rectTransform, 6f, 2f, 6f, 2f);

            if (onClick != null)
            {
                Action captured = onClick;
                btn.onClick.AddListener(delegate
                {
                    try
                    {
                        if (GlobalUIManager.softInstance != null) GlobalUIManager.softInstance.PlayTickSFX();
                    }
                    catch
                    {
                    }
                    captured();
                });
            }
            return btn;
        }

        public static void SetButtonLabel(Button btn, string label)
        {
            if (btn == null) return;
            TMP_Text tmp = btn.GetComponentInChildren<TMP_Text>(true);
            if (tmp != null) tmp.text = label ?? string.Empty;
        }

        public static void SetButtonFill(Button btn, Color fill)
        {
            if (btn == null) return;
            Image img = btn.GetComponent<Image>();
            if (img != null) img.color = fill;
        }

        public static TMP_InputField CreateInputField(
            string name,
            Transform parent,
            string placeholderText,
            float fontSize,
            bool multiLine,
            UnityAction<string> onValueChanged)
        {
            Image bg = CreatePanel(name, parent, UiTheme.InputBg, UiTheme.BorderSubtle, true);
            TMP_InputField input = bg.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = bg;
            input.lineType = multiLine ? TMP_InputField.LineType.MultiLineNewline : TMP_InputField.LineType.SingleLine;
            input.caretColor = UiTheme.AccentGold;
            input.selectionColor = new Color(0.28f, 0.52f, 0.88f, 0.45f);

            RectTransform viewport = CreateRect("TextArea", bg.transform);
            StretchFill(viewport, 8f, 4f, 8f, 4f);
            viewport.gameObject.AddComponent<RectMask2D>();
            input.textViewport = viewport;

            TextMeshProUGUI placeholder = CreateText(
                "Placeholder",
                viewport,
                placeholderText,
                fontSize,
                UiTheme.TextMuted,
                multiLine ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.MidlineLeft,
                false);
            placeholder.enableWordWrapping = multiLine;
            StretchFill(placeholder.rectTransform, 0f, 0f, 0f, 0f);
            input.placeholder = placeholder;

            TextMeshProUGUI textComp = CreateText(
                "Text",
                viewport,
                string.Empty,
                fontSize,
                UiTheme.TextPrimary,
                multiLine ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.MidlineLeft,
                false);
            textComp.enableWordWrapping = multiLine;
            StretchFill(textComp.rectTransform, 0f, 0f, 0f, 0f);
            input.textComponent = textComp;
            input.fontAsset = ResolveBodyFont();
            input.pointSize = fontSize;

            if (onValueChanged != null)
            {
                input.onValueChanged.AddListener(onValueChanged);
            }
            return input;
        }

        public static ScrollRect CreateVerticalScrollView(string name, Transform parent, float spacing, out RectTransform content)
        {
            RectTransform root = CreateRect(name, parent);
            ScrollRect scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36f;

            RectTransform viewport = CreateRect("Viewport", root);
            StretchFill(viewport, 0f, 0f, 0f, 0f);
            viewport.gameObject.AddComponent<RectMask2D>();
            Image vpImg = viewport.gameObject.AddComponent<Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0.001f);
            vpImg.raycastTarget = true;
            scroll.viewport = viewport;

            content = CreateRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;

            VerticalLayoutGroup vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = spacing;
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter csf = content.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content;
            return scroll;
        }

        public static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                if (child != null) UnityEngine.Object.Destroy(child.gameObject);
            }
        }

        public static void StripLocalizationComponents(GameObject root)
        {
            if (root == null) return;
            DewLocalizedText[] locs = root.GetComponentsInChildren<DewLocalizedText>(true);
            for (int i = 0; i < locs.Length; i++)
            {
                if (locs[i] == null) continue;
                locs[i].enabled = false;
                try { UnityEngine.Object.DestroyImmediate(locs[i]); }
                catch { UnityEngine.Object.Destroy(locs[i]); }
            }
        }

        public static bool IsTypingInInputField()
        {
            EventSystem es = EventSystem.current;
            if (es == null || es.currentSelectedGameObject == null) return false;
            GameObject sel = es.currentSelectedGameObject;
            TMP_InputField tmp = sel.GetComponent<TMP_InputField>();
            if (tmp != null && tmp.isFocused) return true;
            InputField legacy = sel.GetComponent<InputField>();
            return legacy != null && legacy.isFocused;
        }

        public static string ShortKeyName(KeyCode key)
        {
            if (key == KeyCode.None) return "-";
            return key.ToString();
        }

        private static Sprite CreateRoundedSprite(int size, float radius, float borderThickness, bool outlineOnly)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            float half = (size - 1) * 0.5f;
            float inner = half - radius;
            Color32[] pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(Mathf.Abs(x - half) - inner, 0f);
                    float dy = Mathf.Max(Mathf.Abs(y - half) - inner, 0f);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - radius;

                    float alpha;
                    if (outlineOnly)
                    {
                        float outerA = Mathf.Clamp01(0.5f - dist);
                        float innerA = Mathf.Clamp01(0.5f - (dist + borderThickness));
                        alpha = Mathf.Clamp01(outerA - innerA);
                    }
                    else
                    {
                        alpha = Mathf.Clamp01(0.5f - dist);
                    }

                    byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            OwnedAssets.Add(tex);

            int b = Mathf.CeilToInt(radius) + 1;
            Sprite sp = Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(b, b, b, b));
            sp.hideFlags = HideFlags.DontSave;
            OwnedAssets.Add(sp);
            return sp;
        }
    }
}
