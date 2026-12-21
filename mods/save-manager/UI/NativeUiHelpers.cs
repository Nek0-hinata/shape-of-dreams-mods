using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ShapeOfDreamsSaveManager.UI
{
    internal sealed class LocalizedBinding
    {
        internal TMP_Text Target;
        internal string Key;
    }

    internal static class NativeUiHelpers
    {
        internal static bool AreWidgetsReady()
        {
            return DewGUI.canvasTransform != null &&
                   DewGUI.widgetWindow != null &&
                   DewGUI.widgetButton != null &&
                   DewGUI.widgetToggleButton != null &&
                   DewGUI.widgetInputField != null &&
                   DewGUI.widgetDropdown != null &&
                   DewGUI.widgetScrollRect != null &&
                   DewGUI.widgetTextHeader != null &&
                   DewGUI.widgetTextBody != null &&
                   DewGUI.widgetTextLabel != null;
        }

        internal static void FitWindow(UI_Window window, float designWidth, float designHeight)
        {
            if (window == null) return;
            RectTransform canvas = DewGUI.canvasTransform as RectTransform;
            if (canvas == null || canvas.rect.width <= 0f || canvas.rect.height <= 0f) return;
            float scale = Mathf.Min(1f, Mathf.Min((canvas.rect.width - 40f) / designWidth, (canvas.rect.height - 40f) / designHeight));
            window.transform.localScale = Vector3.one * Mathf.Max(0.2f, scale);
        }

        internal static void Stretch(RectTransform rect, float pad)
        {
            if (rect == null) return;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(pad, pad);
            rect.offsetMax = new Vector2(-pad, -pad);
            rect.localScale = Vector3.one;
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

        internal static void ConfigureCompactText(TMP_Text text, bool header)
        {
            if (text == null) return;
            text.enableAutoSizing = true;
            text.fontSizeMin = header ? 22f : 15f;
            text.fontSizeMax = header ? 36f : 26f;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.richText = false;
        }

        internal static void ConfigureWrappedText(TMP_Text text, float minSize, float maxSize)
        {
            if (text == null) return;
            text.enableAutoSizing = true;
            text.fontSizeMin = minSize;
            text.fontSizeMax = maxSize;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Truncate;
            text.richText = false;
        }

        internal static HorizontalLayoutGroup CreateRow(Transform parent, string name, float height, float spacing)
        {
            HorizontalLayoutGroup row = DewGUI.CreateHorizontalLayoutGroup(parent, TextAnchor.MiddleLeft);
            row.name = name;
            row.spacing = spacing;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;
            if (height > 0f) DewGUI.SetHeight(row, height);
            DewGUI.SetExpandWidth(row, true);
            return row;
        }

        internal static VerticalLayoutGroup CreateColumn(Transform parent, string name, float spacing)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup));
            go.transform.SetParent(parent, false);
            VerticalLayoutGroup col = go.GetComponent<VerticalLayoutGroup>();
            DewGUI.ApplyLayoutGroupDefaultSettings(col, TextAnchor.UpperLeft);
            col.spacing = spacing;
            col.childForceExpandWidth = true;
            col.childForceExpandHeight = false;
            return col;
        }

        internal static Transform CreateScrollContent(Transform parent, string name, out ScrollRect scroll)
        {
            scroll = UnityEngine.Object.Instantiate(DewGUI.widgetScrollRect, parent, false);
            scroll.name = name;
            DewGUI.SetExpandWidth(scroll, true);
            DewGUI.SetExpandHeight(scroll, true);
            Transform content = scroll.content;
            VerticalLayoutGroup layout = content.GetComponent<VerticalLayoutGroup>();
            if (layout == null) layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            DewGUI.ApplyLayoutGroupDefaultSettings(layout, TextAnchor.UpperLeft);
            layout.spacing = 6f;
            layout.padding = new RectOffset(2, 10, 2, 8);
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            ContentSizeFitter fitter = content.GetComponent<ContentSizeFitter>();
            if (fitter == null) fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return content;
        }

        internal static TMP_Text AddText(Transform parent, List<LocalizedBinding> bindings, string locKey, bool header, float height)
        {
            TMP_Text prefab = header ? (TMP_Text)DewGUI.widgetTextHeader : DewGUI.widgetTextBody;
            TMP_Text text = UnityEngine.Object.Instantiate(prefab, parent, false);
            StripLocalizationComponents(text.gameObject);
            ConfigureCompactText(text, header);
            text.alignment = TextAlignmentOptions.MidlineLeft;
            if (height > 0f) DewGUI.SetHeight(text, height);
            if (!string.IsNullOrEmpty(locKey) && bindings != null)
            {
                LocalizedBinding b = new LocalizedBinding();
                b.Target = text;
                b.Key = locKey;
                bindings.Add(b);
            }
            return text;
        }

        internal static TMP_Text AddLabel(Transform parent, List<LocalizedBinding> bindings, string locKey, float height)
        {
            TMP_Text text = UnityEngine.Object.Instantiate(DewGUI.widgetTextLabel, parent, false);
            StripLocalizationComponents(text.gameObject);
            ConfigureCompactText(text, false);
            text.alignment = TextAlignmentOptions.MidlineLeft;
            if (height > 0f) DewGUI.SetHeight(text, height);
            if (!string.IsNullOrEmpty(locKey) && bindings != null)
            {
                LocalizedBinding b = new LocalizedBinding();
                b.Target = text;
                b.Key = locKey;
                bindings.Add(b);
            }
            return text;
        }

        internal static Button AddButton(Transform parent, List<LocalizedBinding> bindings, string locKey, float width, float height)
        {
            Button btn = UnityEngine.Object.Instantiate(DewGUI.widgetButton, parent, false);
            btn.name = locKey ?? "Button";
            btn.onClick = new Button.ButtonClickedEvent();
            StripLocalizationComponents(btn.gameObject);
            TMP_Text[] texts = btn.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                ConfigureCompactText(texts[i], false);
                if (!string.IsNullOrEmpty(locKey) && bindings != null)
                {
                    LocalizedBinding b = new LocalizedBinding();
                    b.Target = texts[i];
                    b.Key = locKey;
                    bindings.Add(b);
                }
            }
            if (width > 0f) DewGUI.SetWidth(btn, width);
            if (height > 0f) DewGUI.SetHeight(btn, height);
            return btn;
        }

        internal static UI_Toggle AddToggleButton(Transform parent, List<LocalizedBinding> bindings, string locKey, float width, float height)
        {
            UI_Toggle toggle = UnityEngine.Object.Instantiate(DewGUI.widgetToggleButton, parent, false);
            toggle.name = locKey ?? "Toggle";
            toggle.onClick = new UnityEvent();
            toggle.onIsCheckedChanged = new UnityEvent<bool>();
            StripLocalizationComponents(toggle.gameObject);
            TMP_Text[] texts = toggle.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                ConfigureCompactText(texts[i], false);
                if (!string.IsNullOrEmpty(locKey) && bindings != null)
                {
                    LocalizedBinding b = new LocalizedBinding();
                    b.Target = texts[i];
                    b.Key = locKey;
                    bindings.Add(b);
                }
            }
            if (width > 0f) DewGUI.SetWidth(toggle, width);
            if (height > 0f) DewGUI.SetHeight(toggle, height);
            return toggle;
        }

        internal static TMP_InputField AddInput(Transform parent, List<LocalizedBinding> bindings, string placeholderKey, float width, float height, bool integer, int maxLen)
        {
            TMP_InputField input = UnityEngine.Object.Instantiate(DewGUI.widgetInputField, parent, false);
            input.name = placeholderKey ?? "Input";
            input.onValueChanged = new TMP_InputField.OnChangeEvent();
            input.onEndEdit = new TMP_InputField.SubmitEvent();
            input.contentType = integer ? TMP_InputField.ContentType.IntegerNumber : TMP_InputField.ContentType.Standard;
            input.characterLimit = maxLen;
            if (width > 0f) DewGUI.SetWidth(input, width);
            if (height > 0f) DewGUI.SetHeight(input, height);
            TMP_Text placeholder = input.placeholder as TMP_Text;
            if (placeholder != null)
            {
                StripLocalizationComponents(placeholder.gameObject);
                ConfigureCompactText(placeholder, false);
                if (!string.IsNullOrEmpty(placeholderKey) && bindings != null)
                {
                    LocalizedBinding b = new LocalizedBinding();
                    b.Target = placeholder;
                    b.Key = placeholderKey;
                    bindings.Add(b);
                }
            }
            if (input.textComponent != null) ConfigureCompactText(input.textComponent, false);
            return input;
        }

        internal static TMP_Dropdown AddDropdown(Transform parent, float width, float height)
        {
            TMP_Dropdown dd = UnityEngine.Object.Instantiate(DewGUI.widgetDropdown, parent, false);
            dd.name = "FilterDropdown";
            dd.onValueChanged = new TMP_Dropdown.DropdownEvent();
            StripLocalizationComponents(dd.gameObject);
            TMP_Text[] texts = dd.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++) ConfigureCompactText(texts[i], false);
            if (width > 0f) DewGUI.SetWidth(dd, width);
            if (height > 0f) DewGUI.SetHeight(dd, height);
            return dd;
        }
    }
}
