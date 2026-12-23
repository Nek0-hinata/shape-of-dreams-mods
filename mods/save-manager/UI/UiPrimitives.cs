using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ShapeOfDreamsSaveManager.Core;

namespace ShapeOfDreamsSaveManager.UI
{
    internal sealed class LocalizedBinding
    {
        internal TMP_Text Target;
        internal string Key;
    }

    internal enum UiButtonStyle
    {
        Primary = 0,
        Secondary = 1,
        Ghost = 2,
        Danger = 3,
        Tab = 4,
        Chip = 5,
        Card = 6
    }

    internal sealed class UiButtonStyler : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        internal Image Fill;
        internal Image Border;
        internal TMP_Text Label;
        internal UiButtonStyle Style;
        internal bool Interactable = true;
        internal bool Selected;

        private bool _hovered;
        private bool _pressed;

        internal void ApplyVisuals()
        {
            Color fill;
            Color border;
            Color text;

            if (!Interactable)
            {
                fill = UiTheme.DisabledFill;
                border = UiTheme.DisabledBorder;
                text = UiTheme.DisabledText;
            }
            else
            {
                ResolveColors(out fill, out border, out text);
            }

            if (Fill != null) Fill.color = fill;
            if (Border != null) Border.color = border;
            if (Label != null) Label.color = text;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hovered = true;
            ApplyVisuals();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hovered = false;
            _pressed = false;
            ApplyVisuals();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!Interactable) return;
            _pressed = true;
            ApplyVisuals();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _pressed = false;
            ApplyVisuals();
        }

        private void OnDisable()
        {
            _hovered = false;
            _pressed = false;
            ApplyVisuals();
        }

        private void ResolveColors(out Color fill, out Color border, out Color text)
        {
            switch (Style)
            {
                case UiButtonStyle.Primary:
                    fill = _pressed ? UiTheme.PrimaryPress : (_hovered ? UiTheme.PrimaryHover : UiTheme.PrimaryFill);
                    border = UiTheme.PrimaryBorder;
                    text = UiTheme.PrimaryText;
                    return;

                case UiButtonStyle.Danger:
                    fill = _pressed ? UiTheme.DangerPress : (_hovered ? UiTheme.DangerHover : UiTheme.DangerFill);
                    border = UiTheme.DangerBorder;
                    text = UiTheme.DangerText;
                    return;

                case UiButtonStyle.Ghost:
                    fill = _pressed ? UiTheme.GhostPress : (_hovered ? UiTheme.GhostHover : UiTheme.GhostFill);
                    border = (_hovered || _pressed) ? UiTheme.GhostHoverBorder : UiTheme.GhostBorder;
                    text = (_hovered || _pressed) ? UiTheme.TextPrimary : UiTheme.GhostText;
                    return;

                case UiButtonStyle.Tab:
                    if (Selected)
                    {
                        fill = UiTheme.TabActiveFill;
                        border = UiTheme.TabActiveBorder;
                        text = UiTheme.TabActiveText;
                    }
                    else
                    {
                        fill = _hovered ? UiTheme.TabIdleHover : UiTheme.TabIdleFill;
                        border = _hovered ? UiTheme.SecondaryBorder : UiTheme.TabIdleBorder;
                        text = _hovered ? UiTheme.TextPrimary : UiTheme.TabIdleText;
                    }
                    return;

                case UiButtonStyle.Chip:
                    if (Selected)
                    {
                        fill = UiTheme.ChipActiveFill;
                        border = UiTheme.ChipActiveBorder;
                        text = UiTheme.ChipActiveText;
                    }
                    else
                    {
                        fill = _hovered ? UiTheme.ChipIdleHover : UiTheme.ChipIdleFill;
                        border = _hovered ? UiTheme.SecondaryBorder : UiTheme.ChipIdleBorder;
                        text = _hovered ? UiTheme.TextPrimary : UiTheme.ChipIdleText;
                    }
                    return;

                case UiButtonStyle.Card:
                    if (Selected)
                    {
                        fill = UiTheme.CardSelected;
                        border = UiTheme.CardSelectedBorder;
                    }
                    else
                    {
                        fill = _hovered ? UiTheme.CardHover : UiTheme.CardBg;
                        border = _hovered ? UiTheme.SecondaryBorder : UiTheme.CardBorder;
                    }
                    text = UiTheme.TextPrimary;
                    return;

                default:
                    fill = _pressed ? UiTheme.SecondaryPress : (_hovered ? UiTheme.SecondaryHover : UiTheme.SecondaryFill);
                    border = _hovered ? UiTheme.FocusBorder : UiTheme.SecondaryBorder;
                    text = UiTheme.SecondaryText;
                    return;
            }
        }
    }

    internal sealed class UiButton
    {
        internal GameObject Root;
        internal RectTransform Rect;
        internal Button Button;
        internal Image Fill;
        internal Image Border;
        internal TMP_Text Label;
        internal UiButtonStyler Styler;
        internal LayoutElement Layout;

        internal void SetInteractable(bool interactable)
        {
            if (Button != null) Button.interactable = interactable;
            if (Styler != null)
            {
                Styler.Interactable = interactable;
                Styler.ApplyVisuals();
            }
        }

        internal void SetSelected(bool selected)
        {
            if (Styler != null)
            {
                Styler.Selected = selected;
                Styler.ApplyVisuals();
            }
        }

        internal void SetStyle(UiButtonStyle style)
        {
            if (Styler != null)
            {
                Styler.Style = style;
                Styler.ApplyVisuals();
            }
        }

        internal void SetLabel(string text)
        {
            if (Label != null) Label.text = text ?? "";
        }

        internal void SetVisible(bool visible)
        {
            if (Root != null && Root.activeSelf != visible) Root.SetActive(visible);
        }
    }

    internal sealed class UiSwitch
    {
        internal GameObject Root;
        internal Button Button;
        internal Image Track;
        internal Image Border;
        internal RectTransform Knob;
        internal TMP_Text StateLabel;
        internal Action<bool> OnChanged;

        private bool _checked;

        internal bool IsChecked
        {
            get { return _checked; }
        }

        internal void SetChecked(bool value, bool notify)
        {
            _checked = value;
            ApplyVisuals();
            if (notify && OnChanged != null) OnChanged(_checked);
        }

        internal void RefreshLocalization()
        {
            if (StateLabel != null)
            {
                StateLabel.text = I18n.T(_checked ? "ui.label.on" : "ui.label.off");
            }
        }

        internal void Toggle()
        {
            UiTheme.PlayTick();
            SetChecked(!_checked, true);
        }

        private void ApplyVisuals()
        {
            if (Track != null) Track.color = _checked ? UiTheme.SwitchTrackOn : UiTheme.SwitchTrackOff;
            if (Border != null) Border.color = _checked ? UiTheme.AccentCyan : UiTheme.SecondaryBorder;
            if (Knob != null)
            {
                Knob.anchorMin = new Vector2(_checked ? 1f : 0f, 0.5f);
                Knob.anchorMax = new Vector2(_checked ? 1f : 0f, 0.5f);
                Knob.pivot = new Vector2(_checked ? 1f : 0f, 0.5f);
                Knob.anchoredPosition = new Vector2(_checked ? -3f : 3f, 0f);
            }
            if (StateLabel != null)
            {
                StateLabel.text = I18n.T(_checked ? "ui.label.on" : "ui.label.off");
                StateLabel.color = _checked ? UiTheme.AccentCyan : UiTheme.TextMuted;
            }
        }
    }

    internal sealed class UiInputFocusWatcher : MonoBehaviour, ISelectHandler, IDeselectHandler
    {
        internal Image Border;
        internal Color NormalBorder;
        internal Color FocusBorder;

        public void OnSelect(BaseEventData eventData)
        {
            if (Border != null) Border.color = FocusBorder;
        }

        public void OnDeselect(BaseEventData eventData)
        {
            if (Border != null) Border.color = NormalBorder;
        }
    }

    internal sealed class UiInputField
    {
        internal GameObject Root;
        internal RectTransform Rect;
        internal TMP_InputField Input;
        internal TMP_Text Placeholder;
        internal Image Border;
        internal UiButton ClearButton;
        internal LayoutElement Layout;

        internal string Text
        {
            get { return Input == null ? "" : (Input.text ?? ""); }
            set
            {
                if (Input != null) Input.text = value ?? "";
                UpdateClearVisibility();
            }
        }

        internal void SetTextWithoutNotify(string value)
        {
            if (Input != null) Input.SetTextWithoutNotify(value ?? "");
            UpdateClearVisibility();
        }

        internal void Focus()
        {
            if (Input != null)
            {
                Input.Select();
                Input.ActivateInputField();
            }
        }

        internal void UpdateClearVisibility()
        {
            if (ClearButton != null)
            {
                ClearButton.SetVisible(!string.IsNullOrEmpty(Text));
            }
        }
    }

    internal sealed class UiStepper
    {
        internal GameObject Root;
        internal UiInputField InputField;
        internal UiButton MinusButton;
        internal UiButton PlusButton;
        internal int MinValue;
        internal int MaxValue;
        internal int Step;
        internal Action OnChanged;

        private bool _suppress;

        internal bool TryGetValue(out int value)
        {
            return int.TryParse(InputField == null ? "" : InputField.Text.Trim(), out value);
        }

        internal void SetValueWithoutNotify(int value)
        {
            _suppress = true;
            try
            {
                int clamped = Mathf.Clamp(value, MinValue, MaxValue);
                if (InputField != null) InputField.SetTextWithoutNotify(clamped.ToString());
                UpdateButtons(clamped);
            }
            finally
            {
                _suppress = false;
            }
        }

        internal void Adjust(int delta)
        {
            int cur;
            if (!TryGetValue(out cur)) cur = MinValue;
            int next = Mathf.Clamp(cur + delta, MinValue, MaxValue);
            if (InputField != null) InputField.SetTextWithoutNotify(next.ToString());
            UpdateButtons(next);
            if (!_suppress && OnChanged != null) OnChanged();
        }

        internal void HandleInputChanged()
        {
            if (_suppress) return;
            int val;
            if (TryGetValue(out val))
            {
                UpdateButtons(val);
            }
            if (OnChanged != null) OnChanged();
        }

        private void UpdateButtons(int current)
        {
            if (MinusButton != null) MinusButton.SetInteractable(current > MinValue);
            if (PlusButton != null) PlusButton.SetInteractable(current < MaxValue);
        }
    }

    internal sealed class UiScrollView
    {
        internal GameObject Root;
        internal ScrollRect Scroll;
        internal RectTransform Content;
        internal VerticalLayoutGroup ContentLayout;
    }

    internal sealed class UiBadge
    {
        internal GameObject Root;
        internal Image Background;
        internal Image Border;
        internal Image Icon;
        internal TMP_Text Label;

        internal void Set(string text, Color bg, Color border, Color fg)
        {
            SetWithIcon(null, text, bg, border, fg);
        }

        internal void SetWithIcon(Sprite iconSprite, string text, Color bg, Color border, Color fg)
        {
            if (Icon != null)
            {
                bool showIcon = iconSprite != null;
                Icon.gameObject.SetActive(showIcon);
                if (showIcon)
                {
                    Icon.sprite = iconSprite;
                    Icon.color = fg;
                }
            }
            if (Label != null)
            {
                bool showText = !string.IsNullOrEmpty(text);
                Label.gameObject.SetActive(showText);
                Label.text = text ?? "";
                Label.color = fg;
            }
            if (Background != null) Background.color = bg;
            if (Border != null) Border.color = border;
        }

        internal void SetVisible(bool visible)
        {
            if (Root != null && Root.activeSelf != visible) Root.SetActive(visible);
        }
    }

    internal sealed class UiHeroAvatar
    {
        internal GameObject Root;
        internal Image FrameBg;
        internal Image FrameBorder;
        internal Image Portrait;
        internal TMP_Text Monogram;

        internal void SetHero(string heroType, string localizedHeroName)
        {
            HeroVisual v = UiTheme.GetHeroVisual(heroType, localizedHeroName);
            if (FrameBorder != null) FrameBorder.color = UiTheme.WithAlpha(v.AccentColor, 0.75f);
            if (FrameBg != null) FrameBg.color = UiTheme.WithAlpha(v.AccentColor, 0.16f);

            if (v.Icon != null)
            {
                if (Portrait != null)
                {
                    Portrait.sprite = v.Icon;
                    Portrait.color = Color.white;
                    Portrait.gameObject.SetActive(true);
                }
                if (Monogram != null) Monogram.gameObject.SetActive(false);
            }
            else
            {
                if (Portrait != null) Portrait.gameObject.SetActive(false);
                if (Monogram != null)
                {
                    Monogram.text = v.Monogram;
                    Monogram.color = v.AccentColor;
                    Monogram.gameObject.SetActive(true);
                }
            }
        }
    }

    internal sealed class UiDragHandle : MonoBehaviour, IBeginDragHandler, IDragHandler
    {
        internal RectTransform Target;
        internal RectTransform Bounds;

        private Vector2 _startLocal;
        private Vector2 _startAnchored;

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (Target == null || Bounds == null) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Bounds, eventData.position, eventData.pressEventCamera, out _startLocal);
            _startAnchored = Target.anchoredPosition;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (Target == null || Bounds == null) return;
            Vector2 currentLocal;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Bounds, eventData.position, eventData.pressEventCamera, out currentLocal))
            {
                return;
            }
            Vector2 next = _startAnchored + (currentLocal - _startLocal);
            float maxX = Mathf.Max(120f, Bounds.rect.width * 0.42f);
            float maxY = Mathf.Max(80f, Bounds.rect.height * 0.42f);
            next.x = Mathf.Clamp(next.x, -maxX, maxX);
            next.y = Mathf.Clamp(next.y, -maxY, maxY);
            Target.anchoredPosition = next;
        }
    }

    internal static class UiPrimitives
    {
        internal static void Stretch(RectTransform rect, float padLeft, float padRight, float padTop, float padBottom)
        {
            if (rect == null) return;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(padLeft, padBottom);
            rect.offsetMax = new Vector2(-padRight, -padTop);
            rect.localScale = Vector3.one;
        }

        internal static void Stretch(RectTransform rect, float pad)
        {
            Stretch(rect, pad, pad, pad, pad);
        }

        internal static LayoutElement SetLayout(GameObject go, float minW, float prefW, float flexW, float minH, float prefH, float flexH)
        {
            LayoutElement le = go.GetComponent<LayoutElement>();
            if (le == null) le = go.AddComponent<LayoutElement>();
            if (minW >= 0f) le.minWidth = minW;
            if (prefW >= 0f) le.preferredWidth = prefW;
            if (flexW >= 0f) le.flexibleWidth = flexW;
            if (minH >= 0f) le.minHeight = minH;
            if (prefH >= 0f) le.preferredHeight = prefH;
            if (flexH >= 0f) le.flexibleHeight = flexH;
            return le;
        }

        internal static RectTransform CreateRect(Transform parent, string name)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.localScale = Vector3.one;
            return rt;
        }

        internal static Image CreatePanel(Transform parent, string name, Color color, Sprite sprite, bool raycast)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        internal static Image AddBorderOverlay(Transform parent, Sprite borderSprite, Color color)
        {
            Image border = CreatePanel(parent, "Border", color, borderSprite, false);
            Stretch(border.rectTransform, 0f);
            LayoutElement le = border.gameObject.AddComponent<LayoutElement>();
            le.ignoreLayout = true;
            return border;
        }

        internal static VerticalLayoutGroup CreateCard(Transform parent, string name, Color bg, Color borderColor, Sprite bgSprite, Sprite borderSprite, int padH, int padV, float spacing)
        {
            Image bgImg = CreatePanel(parent, name, bg, bgSprite, true);
            AddBorderOverlay(bgImg.transform, borderSprite, borderColor);
            VerticalLayoutGroup col = bgImg.gameObject.AddComponent<VerticalLayoutGroup>();
            col.padding = new RectOffset(padH, padH, padV, padV);
            col.spacing = spacing;
            col.childAlignment = TextAnchor.UpperLeft;
            col.childControlWidth = true;
            col.childControlHeight = true;
            col.childForceExpandWidth = true;
            col.childForceExpandHeight = false;
            return col;
        }

        internal static Image CreateDivider(Transform parent, string name, float thickness)
        {
            Image img = CreatePanel(parent, name, UiTheme.Divider, null, false);
            SetLayout(img.gameObject, -1f, -1f, 1f, thickness, thickness, 0f);
            return img;
        }

        internal static HorizontalLayoutGroup CreateRow(Transform parent, string name, float height, float spacing, TextAnchor align)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup));
            go.transform.SetParent(parent, false);
            HorizontalLayoutGroup row = go.GetComponent<HorizontalLayoutGroup>();
            row.spacing = spacing;
            row.childAlignment = align;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;
            if (height > 0f) SetLayout(go, -1f, -1f, 1f, height, height, 0f);
            else SetLayout(go, -1f, -1f, 1f, -1f, -1f, -1f);
            return row;
        }

        internal static VerticalLayoutGroup CreateColumn(Transform parent, string name, float spacing)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup));
            go.transform.SetParent(parent, false);
            VerticalLayoutGroup col = go.GetComponent<VerticalLayoutGroup>();
            col.spacing = spacing;
            col.childAlignment = TextAnchor.UpperLeft;
            col.childControlWidth = true;
            col.childControlHeight = true;
            col.childForceExpandWidth = true;
            col.childForceExpandHeight = false;
            return col;
        }

        internal static TextMeshProUGUI CreateText(
            Transform parent,
            string name,
            string text,
            TMP_FontAsset font,
            float fontSize,
            Color color,
            TextAlignmentOptions alignment,
            bool wrap)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.font = font != null ? font : UiTheme.BodyFont;
            tmp.fontSize = fontSize;
            tmp.enableAutoSizing = false;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.margin = Vector4.zero;
            tmp.richText = false;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            tmp.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            tmp.text = text ?? "";
            return tmp;
        }

        internal static void BindLocalized(List<LocalizedBinding> bindings, TMP_Text text, string key)
        {
            if (bindings == null || text == null || string.IsNullOrEmpty(key)) return;
            LocalizedBinding b = new LocalizedBinding();
            b.Target = text;
            b.Key = key;
            bindings.Add(b);
            text.text = I18n.T(key);
        }

        internal static UiButton CreateButton(
            Transform parent,
            string name,
            List<LocalizedBinding> bindings,
            string locKey,
            UiButtonStyle style,
            float width,
            float height,
            float fontSize,
            Action onClick)
        {
            bool isPill = style == UiButtonStyle.Chip;
            Sprite bgSprite = isPill ? UiTheme.Pill : UiTheme.Rounded8;
            Sprite borderSprite = isPill ? UiTheme.PillBorder : UiTheme.Border8;

            Image bg = CreatePanel(parent, name, UiTheme.SecondaryFill, bgSprite, true);
            Image border = AddBorderOverlay(bg.transform, borderSprite, UiTheme.SecondaryBorder);

            Button btn = bg.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.targetGraphic = bg;

            TextMeshProUGUI label = CreateText(
                bg.transform,
                "Label",
                string.IsNullOrEmpty(locKey) ? "" : I18n.T(locKey),
                style == UiButtonStyle.Primary || style == UiButtonStyle.Tab ? UiTheme.HeadingFont : UiTheme.BodyFont,
                fontSize,
                UiTheme.TextPrimary,
                TextAlignmentOptions.Center,
                false);
            if (style == UiButtonStyle.Primary || style == UiButtonStyle.Tab)
            {
                label.fontStyle = FontStyles.Bold;
            }
            Stretch(label.rectTransform, 12f, 12f, 3f, 3f);

            if (!string.IsNullOrEmpty(locKey) && bindings != null)
            {
                BindLocalized(bindings, label, locKey);
            }

            UiButtonStyler styler = bg.gameObject.AddComponent<UiButtonStyler>();
            styler.Fill = bg;
            styler.Border = border;
            styler.Label = label;
            styler.Style = style;
            styler.Interactable = true;
            styler.ApplyVisuals();

            LayoutElement le = SetLayout(
                bg.gameObject,
                width > 0f ? width : 0f,
                width > 0f ? width : 0f,
                width > 0f ? 0f : 1f,
                height > 0f ? height : -1f,
                height > 0f ? height : -1f,
                0f);

            btn.onClick.AddListener(delegate
            {
                UiTheme.PlayTick();
                if (onClick != null) onClick();
            });

            UiButton result = new UiButton();
            result.Root = bg.gameObject;
            result.Rect = bg.rectTransform;
            result.Button = btn;
            result.Fill = bg;
            result.Border = border;
            result.Label = label;
            result.Styler = styler;
            result.Layout = le;
            return result;
        }

        internal static UiButton CreateFittedButton(
            Transform parent,
            string name,
            List<LocalizedBinding> bindings,
            string locKey,
            UiButtonStyle style,
            float height,
            float fontSize,
            int padH,
            Action onClick)
        {
            bool isPill = style == UiButtonStyle.Chip;
            Sprite bgSprite = isPill ? UiTheme.Pill : UiTheme.Rounded8;
            Sprite borderSprite = isPill ? UiTheme.PillBorder : UiTheme.Border8;

            Image bg = CreatePanel(parent, name, UiTheme.SecondaryFill, bgSprite, true);
            Image border = AddBorderOverlay(bg.transform, borderSprite, UiTheme.SecondaryBorder);

            HorizontalLayoutGroup hl = bg.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.padding = new RectOffset(padH, padH, 3, 3);
            hl.spacing = 6f;
            hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;

            Button btn = bg.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.targetGraphic = bg;

            TextMeshProUGUI label = CreateText(
                bg.transform,
                "Label",
                string.IsNullOrEmpty(locKey) ? "" : I18n.T(locKey),
                style == UiButtonStyle.Primary || style == UiButtonStyle.Tab ? UiTheme.HeadingFont : UiTheme.BodyFont,
                fontSize,
                UiTheme.TextPrimary,
                TextAlignmentOptions.Center,
                false);
            label.overflowMode = TextOverflowModes.Overflow;
            if (style == UiButtonStyle.Primary || style == UiButtonStyle.Tab)
            {
                label.fontStyle = FontStyles.Bold;
            }

            if (!string.IsNullOrEmpty(locKey) && bindings != null)
            {
                BindLocalized(bindings, label, locKey);
            }

            UiButtonStyler styler = bg.gameObject.AddComponent<UiButtonStyler>();
            styler.Fill = bg;
            styler.Border = border;
            styler.Label = label;
            styler.Style = style;
            styler.Interactable = true;
            styler.ApplyVisuals();

            LayoutElement le = SetLayout(bg.gameObject, -1f, -1f, 0f, height, height, 0f);

            btn.onClick.AddListener(delegate
            {
                UiTheme.PlayTick();
                if (onClick != null) onClick();
            });

            UiButton result = new UiButton();
            result.Root = bg.gameObject;
            result.Rect = bg.rectTransform;
            result.Button = btn;
            result.Fill = bg;
            result.Border = border;
            result.Label = label;
            result.Styler = styler;
            result.Layout = le;
            return result;
        }

        internal static UiSwitch CreateSwitch(Transform parent, string name, Action<bool> onChanged)
        {
            HorizontalLayoutGroup row = CreateRow(parent, name, 32f, 10f, TextAnchor.MiddleRight);
            SetLayout(row.gameObject, 112f, 112f, 0f, 32f, 32f, 0f);

            TextMeshProUGUI stateLabel = CreateText(row.transform, "State", I18n.T("ui.label.off"), UiTheme.BodyFont, 13.5f, UiTheme.TextMuted, TextAlignmentOptions.MidlineRight, false);
            SetLayout(stateLabel.gameObject, 44f, 44f, 0f, 24f, 24f, 0f);

            Image track = CreatePanel(row.transform, "Track", UiTheme.SwitchTrackOff, UiTheme.Pill, true);
            SetLayout(track.gameObject, 52f, 52f, 0f, 26f, 26f, 0f);
            Image border = AddBorderOverlay(track.transform, UiTheme.PillBorder, UiTheme.SecondaryBorder);

            Image knob = CreatePanel(track.transform, "Knob", UiTheme.SwitchKnob, UiTheme.Circle, false);
            knob.rectTransform.sizeDelta = new Vector2(20f, 20f);

            Button btn = row.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.targetGraphic = track;

            UiSwitch sw = new UiSwitch();
            sw.Root = row.gameObject;
            sw.Button = btn;
            sw.Track = track;
            sw.Border = border;
            sw.Knob = knob.rectTransform;
            sw.StateLabel = stateLabel;
            sw.OnChanged = onChanged;
            sw.SetChecked(false, false);

            btn.onClick.AddListener(delegate { sw.Toggle(); });
            return sw;
        }

        internal static UiInputField CreateInputField(
            Transform parent,
            string name,
            List<LocalizedBinding> bindings,
            string placeholderKey,
            float width,
            float height,
            bool integerOnly,
            int maxLen,
            bool withClearButton,
            TextAlignmentOptions textAlign)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            go.SetActive(false);
            go.transform.SetParent(parent, false);

            Image bg = go.GetComponent<Image>();
            bg.sprite = UiTheme.Rounded8;
            bg.type = Image.Type.Sliced;
            bg.color = UiTheme.WellBg;
            bg.raycastTarget = true;

            Image border = AddBorderOverlay(go.transform, UiTheme.Border8, UiTheme.WellBorder);

            RectTransform viewport = CreateRect(go.transform, "Viewport");
            Stretch(viewport, 12f, withClearButton ? 34f : 12f, 4f, 4f);
            viewport.gameObject.AddComponent<RectMask2D>();

            TextMeshProUGUI placeholder = CreateText(
                viewport,
                "Placeholder",
                string.IsNullOrEmpty(placeholderKey) ? "" : I18n.T(placeholderKey),
                UiTheme.BodyFont,
                14.5f,
                UiTheme.TextMuted,
                textAlign,
                false);
            Stretch(placeholder.rectTransform, 0f);

            TextMeshProUGUI textComp = CreateText(
                viewport,
                "Text",
                "",
                UiTheme.BodyFont,
                14.5f,
                UiTheme.TextPrimary,
                textAlign,
                false);
            textComp.overflowMode = TextOverflowModes.Overflow;
            Stretch(textComp.rectTransform, 0f);

            TMP_InputField input = go.GetComponent<TMP_InputField>();
            input.targetGraphic = bg;
            input.transition = Selectable.Transition.None;
            input.textViewport = viewport;
            input.textComponent = textComp;
            input.placeholder = placeholder;
            input.fontAsset = UiTheme.BodyFont;
            input.pointSize = 14.5f;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.contentType = integerOnly ? TMP_InputField.ContentType.IntegerNumber : TMP_InputField.ContentType.Standard;
            input.characterLimit = maxLen;
            input.customCaretColor = true;
            input.caretColor = UiTheme.AccentCyan;
            input.caretWidth = 2;
            input.selectionColor = UiTheme.WithAlpha(UiTheme.AccentCyan, 0.28f);
            input.restoreOriginalTextOnEscape = false;

            UiInputFocusWatcher watcher = go.AddComponent<UiInputFocusWatcher>();
            watcher.Border = border;
            watcher.NormalBorder = UiTheme.WellBorder;
            watcher.FocusBorder = UiTheme.FocusBorder;

            if (!string.IsNullOrEmpty(placeholderKey) && bindings != null)
            {
                BindLocalized(bindings, placeholder, placeholderKey);
            }

            LayoutElement le = SetLayout(
                go,
                width > 0f ? width : 80f,
                width > 0f ? width : -1f,
                width > 0f ? 0f : 1f,
                height,
                height,
                0f);

            UiInputField wrapper = new UiInputField();
            wrapper.Root = go;
            wrapper.Rect = go.GetComponent<RectTransform>();
            wrapper.Input = input;
            wrapper.Placeholder = placeholder;
            wrapper.Border = border;
            wrapper.Layout = le;

            if (withClearButton)
            {
                UiButton clearBtn = CreateButton(go.transform, "ClearBtn", null, null, UiButtonStyle.Ghost, 24f, 24f, 12f, delegate
                {
                    wrapper.Text = "";
                    wrapper.Focus();
                });
                clearBtn.SetLabel("");
                Image crossIcon = CreatePanel(clearBtn.Root.transform, "CrossIcon", UiTheme.TextSecondary, UiTheme.IconCross, false);
                crossIcon.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                crossIcon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                crossIcon.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                crossIcon.rectTransform.sizeDelta = new Vector2(12f, 12f);
                crossIcon.rectTransform.anchoredPosition = Vector2.zero;
                clearBtn.Rect.anchorMin = new Vector2(1f, 0.5f);
                clearBtn.Rect.anchorMax = new Vector2(1f, 0.5f);
                clearBtn.Rect.pivot = new Vector2(1f, 0.5f);
                clearBtn.Rect.anchoredPosition = new Vector2(-6f, 0f);
                clearBtn.Rect.sizeDelta = new Vector2(24f, 24f);
                clearBtn.Layout.ignoreLayout = true;
                clearBtn.SetVisible(false);
                wrapper.ClearButton = clearBtn;
                input.onValueChanged.AddListener(delegate { wrapper.UpdateClearVisibility(); });
            }

            go.SetActive(true);
            return wrapper;
        }

        internal static UiStepper CreateStepper(Transform parent, string name, int minVal, int maxVal, int step, int maxDigits, Action onChanged)
        {
            HorizontalLayoutGroup row = CreateRow(parent, name, 36f, 6f, TextAnchor.MiddleRight);
            SetLayout(row.gameObject, 150f, 150f, 0f, 36f, 36f, 0f);

            UiStepper stepper = new UiStepper();
            stepper.Root = row.gameObject;
            stepper.MinValue = minVal;
            stepper.MaxValue = maxVal;
            stepper.Step = Math.Max(1, step);
            stepper.OnChanged = onChanged;

            stepper.MinusButton = CreateButton(row.transform, "Minus", null, null, UiButtonStyle.Secondary, 34f, 34f, 16f, delegate
            {
                stepper.Adjust(-stepper.Step);
            });
            stepper.MinusButton.SetLabel("−");

            stepper.InputField = CreateInputField(row.transform, "Value", null, null, 70f, 34f, true, maxDigits, false, TextAlignmentOptions.Center);
            stepper.InputField.Input.onValueChanged.AddListener(delegate { stepper.HandleInputChanged(); });

            stepper.PlusButton = CreateButton(row.transform, "Plus", null, null, UiButtonStyle.Secondary, 34f, 34f, 16f, delegate
            {
                stepper.Adjust(stepper.Step);
            });
            stepper.PlusButton.SetLabel("+");

            return stepper;
        }

        internal static UiScrollView CreateScrollView(Transform parent, string name, float spacing, int padLeft, int padRight, int padTop, int padBottom)
        {
            GameObject root = new GameObject(name, typeof(RectTransform), typeof(ScrollRect));
            root.transform.SetParent(parent, false);
            SetLayout(root, -1f, -1f, 1f, -1f, -1f, 1f);

            // Viewport with invisible raycast target so scroll wheel works anywhere inside
            Image vpImg = CreatePanel(root.transform, "Viewport", Color.clear, null, true);
            Stretch(vpImg.rectTransform, 0f, 10f, 0f, 0f);
            vpImg.gameObject.AddComponent<RectMask2D>();

            GameObject contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(vpImg.transform, false);
            RectTransform contentRect = contentGo.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.offsetMin = Vector2.zero;
            contentRect.offsetMax = Vector2.zero;

            VerticalLayoutGroup layout = contentGo.GetComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = new RectOffset(padLeft, padRight, padTop, padBottom);
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            ContentSizeFitter fitter = contentGo.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Thin modern scrollbar
            Image trackImg = CreatePanel(root.transform, "Scrollbar", UiTheme.ScrollTrack, UiTheme.Pill, true);
            RectTransform trackRect = trackImg.rectTransform;
            trackRect.anchorMin = new Vector2(1f, 0f);
            trackRect.anchorMax = new Vector2(1f, 1f);
            trackRect.pivot = new Vector2(1f, 0.5f);
            trackRect.sizeDelta = new Vector2(6f, -8f);
            trackRect.anchoredPosition = new Vector2(-1f, 0f);

            RectTransform slidingArea = CreateRect(trackRect, "SlidingArea");
            Stretch(slidingArea, 0f);

            Image handleImg = CreatePanel(slidingArea, "Handle", UiTheme.ScrollHandle, UiTheme.Pill, true);
            Stretch(handleImg.rectTransform, 0f);

            Scrollbar sb = trackImg.gameObject.AddComponent<Scrollbar>();
            sb.direction = Scrollbar.Direction.BottomToTop;
            sb.handleRect = handleImg.rectTransform;
            sb.targetGraphic = handleImg;
            ColorBlock cb = sb.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.25f, 1.35f, 1.5f, 1f);
            cb.pressedColor = UiTheme.AccentCyan;
            cb.colorMultiplier = 1f;
            sb.colors = cb;

            ScrollRect sr = root.GetComponent<ScrollRect>();
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.inertia = true;
            sr.decelerationRate = 0.135f;
            sr.scrollSensitivity = 36f;
            sr.viewport = vpImg.rectTransform;
            sr.content = contentRect;
            sr.verticalScrollbar = sb;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;
            sr.verticalScrollbarSpacing = 4f;

            UiScrollView view = new UiScrollView();
            view.Root = root;
            view.Scroll = sr;
            view.Content = contentRect;
            view.ContentLayout = layout;
            return view;
        }

        internal static UiBadge CreateBadge(Transform parent, string name, float fontSize, int padH, int padV)
        {
            Image bg = CreatePanel(parent, name, UiTheme.ChipIdleFill, UiTheme.Pill, false);
            Image border = AddBorderOverlay(bg.transform, UiTheme.PillBorder, UiTheme.ChipIdleBorder);

            HorizontalLayoutGroup hl = bg.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.padding = new RectOffset(padH, padH, padV, padV);
            hl.spacing = 4f;
            hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;

            SetLayout(bg.gameObject, -1f, -1f, 0f, -1f, -1f, 0f);

            float iconSize = Mathf.Max(10f, Mathf.Round(fontSize));
            Image icon = CreatePanel(bg.transform, "Icon", UiTheme.TextPrimary, null, false);
            icon.preserveAspect = true;
            SetLayout(icon.gameObject, iconSize, iconSize, 0f, iconSize, iconSize, 0f);
            icon.gameObject.SetActive(false);

            TextMeshProUGUI label = CreateText(bg.transform, "Text", "", UiTheme.BodyFont, fontSize, UiTheme.TextPrimary, TextAlignmentOptions.Center, false);
            label.fontStyle = FontStyles.Bold;
            label.overflowMode = TextOverflowModes.Overflow;

            UiBadge badge = new UiBadge();
            badge.Root = bg.gameObject;
            badge.Background = bg;
            badge.Border = border;
            badge.Icon = icon;
            badge.Label = label;
            return badge;
        }

        internal static UiHeroAvatar CreateHeroAvatar(Transform parent, string name, float size)
        {
            Image bg = CreatePanel(parent, name, UiTheme.WellBg, UiTheme.Rounded8, false);
            SetLayout(bg.gameObject, size, size, 0f, size, size, 0f);
            bg.gameObject.AddComponent<RectMask2D>();

            Image portrait = CreatePanel(bg.transform, "Portrait", Color.white, null, false);
            Stretch(portrait.rectTransform, 2f);
            portrait.preserveAspect = true;
            portrait.gameObject.SetActive(false);

            TextMeshProUGUI monogram = CreateText(bg.transform, "Monogram", "?", UiTheme.HeadingBoldFont, Mathf.Round(size * 0.44f), UiTheme.AccentCyan, TextAlignmentOptions.Center, false);
            Stretch(monogram.rectTransform, 0f);

            Image border = AddBorderOverlay(bg.transform, UiTheme.Border8, UiTheme.CardBorder);

            UiHeroAvatar avatar = new UiHeroAvatar();
            avatar.Root = bg.gameObject;
            avatar.FrameBg = bg;
            avatar.FrameBorder = border;
            avatar.Portrait = portrait;
            avatar.Monogram = monogram;
            return avatar;
        }

        internal static Image CreateDot(Transform parent, string name, float size, Color color)
        {
            Image dot = CreatePanel(parent, name, color, UiTheme.Circle, false);
            SetLayout(dot.gameObject, size, size, 0f, size, size, 0f);
            return dot;
        }

        internal static bool IsAnyInputFocused()
        {
            EventSystem es = EventSystem.current;
            if (es == null || es.currentSelectedGameObject == null) return false;
            TMP_InputField tmpInput = es.currentSelectedGameObject.GetComponent<TMP_InputField>();
            if (tmpInput != null && tmpInput.isFocused) return true;
            InputField legacyInput = es.currentSelectedGameObject.GetComponent<InputField>();
            return legacyInput != null && legacyInput.isFocused;
        }

        internal static void StripLocalizationComponents(GameObject root)
        {
            if (root == null) return;
            DewLocalizedText[] list = root.GetComponentsInChildren<DewLocalizedText>(true);
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] != null) UnityEngine.Object.Destroy(list[i]);
            }
        }

        internal static void SetAllTexts(GameObject root, string value)
        {
            if (root == null) return;
            TMP_Text[] texts = root.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] != null) texts[i].text = value ?? "";
            }
        }
    }
}
