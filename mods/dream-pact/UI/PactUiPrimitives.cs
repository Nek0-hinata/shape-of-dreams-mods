using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamPact.UI
{
    internal static class PactTheme
    {
        public static readonly Color Surface = new Color(0.042f, 0.058f, 0.084f, 0.95f);
        public static readonly Color SurfaceCard = new Color(0.068f, 0.092f, 0.130f, 0.94f);
        public static readonly Color SurfaceRaised = new Color(0.100f, 0.138f, 0.190f, 1f);
        public static readonly Color SurfaceSelected = new Color(0.12f, 0.44f, 0.54f, 1f);
        public static readonly Color Border = new Color(0.36f, 0.58f, 0.72f, 0.50f);
        public static readonly Color Divider = new Color(0.55f, 0.78f, 0.90f, 0.16f);
        public static readonly Color Text = new Color(0.95f, 0.97f, 0.99f, 1f);
        public static readonly Color TextMuted = new Color(0.64f, 0.73f, 0.80f, 1f);
        public static readonly Color Accent = new Color(0.28f, 0.84f, 0.90f, 1f);
        public static readonly Color Gold = new Color(1f, 0.84f, 0.36f, 1f);
        public static readonly Color Emerald = new Color(0.32f, 0.90f, 0.56f, 1f);
        public static readonly Color Sky = new Color(0.38f, 0.76f, 1f, 1f);
        public static readonly Color Amber = new Color(1f, 0.74f, 0.26f, 1f);
        public static readonly Color Crimson = new Color(1f, 0.36f, 0.38f, 1f);
        public static readonly Color CrimsonBg = new Color(0.34f, 0.09f, 0.11f, 0.95f);
        public static readonly Color HpBar = new Color(0.30f, 0.84f, 0.48f, 1f);
        public static readonly Color ShieldBar = new Color(0.42f, 0.78f, 1f, 1f);
        public static readonly Color BarTrack = new Color(1f, 1f, 1f, 0.10f);
    }

    internal sealed class PactDragHandle : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public RectTransform Target;
        public Func<bool> CanDrag;
        public Action<Vector2> OnDragCompleted;
        private Vector2 _dragOffset;

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (Target == null || (CanDrag != null && !CanDrag())) return;
            RectTransform parent = Target.parent as RectTransform;
            if (parent == null) return;
            Vector2 localPoint;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position, eventData.pressEventCamera, out localPoint))
            {
                _dragOffset = Target.anchoredPosition - localPoint;
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (Target == null || (CanDrag != null && !CanDrag())) return;
            RectTransform parent = Target.parent as RectTransform;
            if (parent == null) return;
            Vector2 localPoint;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position, eventData.pressEventCamera, out localPoint))
            {
                Target.anchoredPosition = localPoint + _dragOffset;
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (Target != null && OnDragCompleted != null)
            {
                OnDragCompleted(Target.anchoredPosition);
            }
        }
    }

    /// <summary>
    /// Zero-AssetBundle procedural SDF sprite & uGUI primitive factory for DreamPact.
    /// Every generated Texture2D and Sprite is marked HideFlags.DontSave and destroyed on Dispose().
    /// </summary>
    internal static class PactUiPrimitives
    {
        private static Texture2D _roundedTex;
        private static Sprite _roundedSprite;
        private static Texture2D _padlockTex;
        private static Sprite _padlockSprite;
        private static Texture2D _dotTex;
        private static Sprite _dotSprite;
        private static TMP_FontAsset _cachedFont;
        private static PropertyInfo _copyBufferProp;
        private static bool _copyBufferLookedUp;

        public static Sprite RoundedSprite
        {
            get
            {
                if (_roundedSprite == null) EnsureSprites();
                return _roundedSprite;
            }
        }

        public static Sprite PadlockSprite
        {
            get
            {
                if (_padlockSprite == null) EnsureSprites();
                return _padlockSprite;
            }
        }

        public static Sprite DotSprite
        {
            get
            {
                if (_dotSprite == null) EnsureSprites();
                return _dotSprite;
            }
        }

        public static void Dispose()
        {
            DestroySafe(ref _roundedSprite);
            DestroySafe(ref _roundedTex);
            DestroySafe(ref _padlockSprite);
            DestroySafe(ref _padlockTex);
            DestroySafe(ref _dotSprite);
            DestroySafe(ref _dotTex);
            _cachedFont = null;
        }

        public static TMP_FontAsset GetNativeFont()
        {
            if (_cachedFont != null) return _cachedFont;
            try
            {
                TMP_Text[] existing = UObject.FindObjectsOfType<TMP_Text>(true);
                for (int i = 0; i < existing.Length; i++)
                {
                    if (existing[i] != null && existing[i].font != null)
                    {
                        _cachedFont = existing[i].font;
                        return _cachedFont;
                    }
                }
            }
            catch
            {
            }
            return TMP_Settings.defaultFontAsset;
        }

        public static Transform GetOverlayRootParent()
        {
            try
            {
                if (DewGUI.canvasTransform != null) return DewGUI.canvasTransform;
            }
            catch
            {
            }
            Canvas[] canvases = UObject.FindObjectsOfType<Canvas>(true);
            for (int i = 0; i < canvases.Length; i++)
            {
                if (canvases[i] != null && canvases[i].transform.parent == null) return canvases[i].transform;
            }
            return null;
        }

        public static Canvas CreateOverlayCanvas(string name, int sortingOrder)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            UObject.DontDestroyOnLoad(go);
            Canvas c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = sortingOrder;

            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            return c;
        }

        public static Image CreatePanel(Transform parent, string name, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            Image img = go.GetComponent<Image>();
            img.sprite = RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = color;
            return img;
        }

        public static TextMeshProUGUI CreateText(Transform parent, string name, string text, float size, Color color, TextAlignmentOptions align)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            TMP_FontAsset font = GetNativeFont();
            if (font != null) tmp.font = font;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.text = text ?? string.Empty;
            tmp.raycastTarget = false;
            return tmp;
        }

        public static Button CreateButton(Transform parent, string name, string label, Color bgColor, float fontSize, Action onClick, out TextMeshProUGUI labelText)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            Image img = go.GetComponent<Image>();
            img.sprite = RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = bgColor;

            Button btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.16f, 1.16f, 1.16f, 1f);
            cb.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            cb.selectedColor = Color.white;
            btn.colors = cb;

            if (onClick != null)
            {
                btn.onClick.AddListener(delegate { onClick(); });
            }

            labelText = CreateText(go.transform, "Label", label, fontSize, PactTheme.Text, TextAlignmentOptions.Center);
            RectTransform tr = labelText.rectTransform;
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(8f, 2f);
            tr.offsetMax = new Vector2(-8f, -2f);
            return btn;
        }

        public static void Stretch(RectTransform rt, float left, float bottom, float right, float top)
        {
            if (rt == null) return;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        public static bool CopyToClipboard(string text)
        {
            if (!_copyBufferLookedUp)
            {
                _copyBufferLookedUp = true;
                Type guiUtil = Type.GetType("UnityEngine.GUIUtility, UnityEngine.IMGUIModule")
                    ?? Type.GetType("UnityEngine.GUIUtility, UnityEngine");
                if (guiUtil != null)
                {
                    _copyBufferProp = guiUtil.GetProperty("systemCopyBuffer", BindingFlags.Static | BindingFlags.Public);
                }
            }
            if (_copyBufferProp == null) return false;
            try
            {
                _copyBufferProp.SetValue(null, text ?? string.Empty, null);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void EnsureSprites()
        {
            // 1. 32x32 SDF rounded rect (9-slice border 8px)
            const int rSize = 32;
            const float radius = 6f;
            _roundedTex = new Texture2D(rSize, rSize, TextureFormat.RGBA32, false);
            _roundedTex.hideFlags = HideFlags.DontSave;
            _roundedTex.wrapMode = TextureWrapMode.Clamp;
            _roundedTex.filterMode = FilterMode.Bilinear;
            Color[] rPixels = new Color[rSize * rSize];
            for (int y = 0; y < rSize; y++)
            {
                for (int x = 0; x < rSize; x++)
                {
                    float dx = Math.Max(0f, Math.Max(radius - x - 0.5f, x + 0.5f - (rSize - radius)));
                    float dy = Math.Max(0f, Math.Max(radius - y - 0.5f, y + 0.5f - (rSize - radius)));
                    float d = (float)Math.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(radius - d + 0.5f);
                    rPixels[y * rSize + x] = new Color(1f, 1f, 1f, a);
                }
            }
            _roundedTex.SetPixels(rPixels);
            _roundedTex.Apply(false, false);
            _roundedSprite = Sprite.Create(_roundedTex, new Rect(0f, 0f, rSize, rSize), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(8f, 8f, 8f, 8f));
            _roundedSprite.hideFlags = HideFlags.DontSave;

            // 2. 24x24 procedural SDF Gold Padlock icon (body + shackle + keyhole)
            const int pSize = 24;
            _padlockTex = new Texture2D(pSize, pSize, TextureFormat.RGBA32, false);
            _padlockTex.hideFlags = HideFlags.DontSave;
            _padlockTex.wrapMode = TextureWrapMode.Clamp;
            _padlockTex.filterMode = FilterMode.Bilinear;
            Color[] pPixels = new Color[pSize * pSize];
            for (int y = 0; y < pSize; y++)
            {
                for (int x = 0; x < pSize; x++)
                {
                    float nx = (x + 0.5f) / pSize;
                    float ny = (y + 0.5f) / pSize;

                    // Lock body: x in [0.20, 0.80], y in [0.12, 0.58]
                    bool inBody = nx >= 0.20f && nx <= 0.80f && ny >= 0.12f && ny <= 0.58f;
                    // Keyhole cutout inside body
                    float khDx = nx - 0.50f;
                    float khDy = ny - 0.36f;
                    bool inKeyhole = (khDx * khDx + khDy * khDy < 0.0045f)
                        || (Math.Abs(khDx) < 0.04f && ny >= 0.22f && ny <= 0.36f);

                    // Shackle arch: centered at (0.50, 0.58), outer r=0.23, inner r=0.13
                    float sx = nx - 0.50f;
                    float sy = ny - 0.58f;
                    float sr = (float)Math.Sqrt(sx * sx + sy * sy);
                    bool inShackle = ny >= 0.56f && sr <= 0.23f && sr >= 0.13f;

                    float alpha = 0f;
                    if ((inBody && !inKeyhole) || inShackle) alpha = 1f;
                    pPixels[y * pSize + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            _padlockTex.SetPixels(pPixels);
            _padlockTex.Apply(false, false);
            _padlockSprite = Sprite.Create(_padlockTex, new Rect(0f, 0f, pSize, pSize), new Vector2(0.5f, 0.5f), 100f);
            _padlockSprite.hideFlags = HideFlags.DontSave;

            // 3. 16x16 SDF Circle dot
            const int dSize = 16;
            _dotTex = new Texture2D(dSize, dSize, TextureFormat.RGBA32, false);
            _dotTex.hideFlags = HideFlags.DontSave;
            _dotTex.wrapMode = TextureWrapMode.Clamp;
            Color[] dPixels = new Color[dSize * dSize];
            for (int y = 0; y < dSize; y++)
            {
                for (int x = 0; x < dSize; x++)
                {
                    float dx = x + 0.5f - dSize * 0.5f;
                    float dy = y + 0.5f - dSize * 0.5f;
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(dSize * 0.45f - dist + 0.5f);
                    dPixels[y * dSize + x] = new Color(1f, 1f, 1f, a);
                }
            }
            _dotTex.SetPixels(dPixels);
            _dotTex.Apply(false, false);
            _dotSprite = Sprite.Create(_dotTex, new Rect(0f, 0f, dSize, dSize), new Vector2(0.5f, 0.5f), 100f);
            _dotSprite.hideFlags = HideFlags.DontSave;
        }

        private static void DestroySafe<T>(ref T obj) where T : UObject
        {
            if (obj != null)
            {
                UObject.Destroy(obj);
                obj = null;
            }
        }
    }
}
