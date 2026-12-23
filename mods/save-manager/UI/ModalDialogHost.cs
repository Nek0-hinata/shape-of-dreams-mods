using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsSaveManager.Core;

namespace ShapeOfDreamsSaveManager.UI
{
    internal sealed class ModalDialogHost
    {
        private readonly ShapeOfDreamsSaveManager _owner;
        private readonly Transform _parentRoot;

        private GameObject _overlay;
        private RectTransform _dialogPanel;
        private BackHandler _backHandler;
        private Action _refreshLocalization;
        private float _scale = 1f;

        internal ModalDialogHost(ShapeOfDreamsSaveManager owner, Transform parentRoot)
        {
            _owner = owner;
            _parentRoot = parentRoot;
        }

        internal bool IsOpen
        {
            get { return _overlay != null && _overlay.activeInHierarchy; }
        }

        internal void SetScale(float scale)
        {
            _scale = scale;
            if (_dialogPanel != null)
            {
                _dialogPanel.localScale = Vector3.one * _scale;
            }
        }

        internal void RefreshLocalization()
        {
            if (_refreshLocalization != null) _refreshLocalization();
        }

        internal void ShowConfirmation(
            LocalizedText title,
            LocalizedText body,
            LocalizedText confirmLabel,
            bool isDanger,
            Action onConfirm)
        {
            Close();
            try
            {
                VerticalLayoutGroup card = CreateModalShell("DreamtraceConfirmModal", 560f, isDanger ? UiTheme.AccentRose : UiTheme.AccentCyan);

                TextMeshProUGUI titleText = UiPrimitives.CreateText(
                    card.transform, "Title", title.Value, UiTheme.HeadingBoldFont, 21f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
                UiPrimitives.SetLayout(titleText.gameObject, -1f, -1f, 1f, 30f, 30f, 0f);

                UiPrimitives.CreateDivider(card.transform, "Div", 1f);

                TextMeshProUGUI bodyText = UiPrimitives.CreateText(
                    card.transform, "Body", body.Value, UiTheme.BodyFont, 15f, UiTheme.TextSecondary, TextAlignmentOptions.TopLeft, true);
                bodyText.lineSpacing = 4f;
                UiPrimitives.SetLayout(bodyText.gameObject, -1f, -1f, 1f, 56f, -1f, 0f);

                HorizontalLayoutGroup buttons = UiPrimitives.CreateRow(card.transform, "Buttons", 42f, 12f, TextAnchor.MiddleRight);
                UiPrimitives.SetLayout(buttons.gameObject, -1f, -1f, 1f, 44f, 44f, 0f);

                GameObject spacer = new GameObject("Spacer", typeof(RectTransform));
                spacer.transform.SetParent(buttons.transform, false);
                UiPrimitives.SetLayout(spacer, 0f, -1f, 1f, 1f, 1f, 0f);

                UiButton cancelBtn = UiPrimitives.CreateFittedButton(
                    buttons.transform, "Btn_ModalCancel", null, null, UiButtonStyle.Secondary, 40f, 14.5f, 20, Close);
                cancelBtn.SetLabel(I18n.T("ui.cancel"));

                UiButton confirmBtn = UiPrimitives.CreateFittedButton(
                    buttons.transform, "Btn_ModalConfirm", null, null, isDanger ? UiButtonStyle.Danger : UiButtonStyle.Primary, 40f, 14.5f, 22, delegate
                    {
                        Close();
                        if (onConfirm != null) onConfirm();
                    });
                confirmBtn.SetLabel(confirmLabel.Value);

                _refreshLocalization = delegate
                {
                    if (titleText != null) titleText.text = title.Value;
                    if (bodyText != null) bodyText.text = body.Value;
                    cancelBtn.SetLabel(I18n.T("ui.cancel"));
                    confirmBtn.SetLabel(confirmLabel.Value);
                };

                RegisterBackHandler();
            }
            catch
            {
                Close();
            }
        }

        internal void ShowInputDialog(
            LocalizedText title,
            string placeholderKey,
            string initialValue,
            LocalizedText confirmLabel,
            Action<string> onConfirm)
        {
            Close();
            try
            {
                VerticalLayoutGroup card = CreateModalShell("DreamtraceInputModal", 600f, UiTheme.AccentCyan);

                TextMeshProUGUI titleText = UiPrimitives.CreateText(
                    card.transform, "Title", title.Value, UiTheme.HeadingBoldFont, 21f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
                UiPrimitives.SetLayout(titleText.gameObject, -1f, -1f, 1f, 30f, 30f, 0f);

                UiPrimitives.CreateDivider(card.transform, "Div", 1f);

                UiInputField input = UiPrimitives.CreateInputField(
                    card.transform, "ModalInput", null, placeholderKey, 0f, 44f, false, 260, true, TextAlignmentOptions.MidlineLeft);
                input.SetTextWithoutNotify(initialValue ?? "");

                Action submit = delegate
                {
                    string val = input.Text;
                    Close();
                    if (onConfirm != null) onConfirm(val);
                };
                input.Input.onSubmit.AddListener(delegate { submit(); });

                HorizontalLayoutGroup buttons = UiPrimitives.CreateRow(card.transform, "Buttons", 42f, 12f, TextAnchor.MiddleRight);
                GameObject spacer = new GameObject("Spacer", typeof(RectTransform));
                spacer.transform.SetParent(buttons.transform, false);
                UiPrimitives.SetLayout(spacer, 0f, -1f, 1f, 1f, 1f, 0f);

                UiButton cancelBtn = UiPrimitives.CreateFittedButton(
                    buttons.transform, "Btn_ModalCancel", null, null, UiButtonStyle.Secondary, 40f, 14.5f, 20, Close);
                cancelBtn.SetLabel(I18n.T("ui.cancel"));

                UiButton confirmBtn = UiPrimitives.CreateFittedButton(
                    buttons.transform, "Btn_ModalConfirm", null, null, UiButtonStyle.Primary, 40f, 14.5f, 22, submit);
                confirmBtn.SetLabel(confirmLabel.Value);

                _refreshLocalization = delegate
                {
                    if (titleText != null) titleText.text = title.Value;
                    if (input.Placeholder != null) input.Placeholder.text = I18n.T(placeholderKey);
                    cancelBtn.SetLabel(I18n.T("ui.cancel"));
                    confirmBtn.SetLabel(confirmLabel.Value);
                };

                RegisterBackHandler();
                input.Focus();
            }
            catch
            {
                Close();
            }
        }

        internal void ShowRenameDialog(string currentName, string currentTag, Action<string, string> onConfirm)
        {
            Close();
            try
            {
                VerticalLayoutGroup card = CreateModalShell("DreamtraceRenameModal", 560f, UiTheme.AccentCyan);

                TextMeshProUGUI titleText = UiPrimitives.CreateText(
                    card.transform, "Title", I18n.T("dialog.rename.title"), UiTheme.HeadingBoldFont, 21f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
                UiPrimitives.SetLayout(titleText.gameObject, -1f, -1f, 1f, 30f, 30f, 0f);

                UiPrimitives.CreateDivider(card.transform, "Div", 1f);

                TextMeshProUGUI nameLbl = UiPrimitives.CreateText(
                    card.transform, "NameLbl", I18n.T("dialog.create.name_label"), UiTheme.BodyFont, 13.5f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, false);
                UiPrimitives.SetLayout(nameLbl.gameObject, -1f, -1f, 1f, 20f, 20f, 0f);

                UiInputField nameInput = UiPrimitives.CreateInputField(
                    card.transform, "NameInput", null, "ui.placeholder.name", 0f, 42f, false, 64, true, TextAlignmentOptions.MidlineLeft);
                nameInput.SetTextWithoutNotify(currentName ?? "");

                TextMeshProUGUI tagLbl = UiPrimitives.CreateText(
                    card.transform, "TagLbl", I18n.T("dialog.rename.tag_label"), UiTheme.BodyFont, 13.5f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, false);
                UiPrimitives.SetLayout(tagLbl.gameObject, -1f, -1f, 1f, 20f, 20f, 0f);

                UiInputField tagInput = UiPrimitives.CreateInputField(
                    card.transform, "TagInput", null, "ui.placeholder.tag", 0f, 42f, false, 24, true, TextAlignmentOptions.MidlineLeft);
                tagInput.SetTextWithoutNotify(currentTag ?? "");

                Action submit = delegate
                {
                    string n = nameInput.Text;
                    string t = tagInput.Text;
                    Close();
                    if (onConfirm != null) onConfirm(n, t);
                };
                nameInput.Input.onSubmit.AddListener(delegate { submit(); });
                tagInput.Input.onSubmit.AddListener(delegate { submit(); });

                HorizontalLayoutGroup buttons = UiPrimitives.CreateRow(card.transform, "Buttons", 42f, 12f, TextAnchor.MiddleRight);
                GameObject spacer = new GameObject("Spacer", typeof(RectTransform));
                spacer.transform.SetParent(buttons.transform, false);
                UiPrimitives.SetLayout(spacer, 0f, -1f, 1f, 1f, 1f, 0f);

                UiButton cancelBtn = UiPrimitives.CreateFittedButton(
                    buttons.transform, "Btn_ModalCancel", null, null, UiButtonStyle.Secondary, 40f, 14.5f, 20, Close);
                cancelBtn.SetLabel(I18n.T("ui.cancel"));

                UiButton confirmBtn = UiPrimitives.CreateFittedButton(
                    buttons.transform, "Btn_ModalConfirm", null, null, UiButtonStyle.Primary, 40f, 14.5f, 22, submit);
                confirmBtn.SetLabel(I18n.T("dialog.rename.confirm"));

                _refreshLocalization = delegate
                {
                    titleText.text = I18n.T("dialog.rename.title");
                    nameLbl.text = I18n.T("dialog.create.name_label");
                    tagLbl.text = I18n.T("dialog.rename.tag_label");
                    nameInput.Placeholder.text = I18n.T("ui.placeholder.name");
                    tagInput.Placeholder.text = I18n.T("ui.placeholder.tag");
                    cancelBtn.SetLabel(I18n.T("ui.cancel"));
                    confirmBtn.SetLabel(I18n.T("dialog.rename.confirm"));
                };

                RegisterBackHandler();
                nameInput.Focus();
            }
            catch
            {
                Close();
            }
        }

        internal void ShowCreateSaveDialog(Action<string, string> onConfirm)
        {
            Close();
            try
            {
                VerticalLayoutGroup card = CreateModalShell("DreamtraceCreateSaveModal", 580f, UiTheme.AccentCyan);

                TextMeshProUGUI titleText = UiPrimitives.CreateText(
                    card.transform, "Title", I18n.T("dialog.create.title"), UiTheme.HeadingBoldFont, 21f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
                UiPrimitives.SetLayout(titleText.gameObject, -1f, -1f, 1f, 30f, 30f, 0f);

                UiPrimitives.CreateDivider(card.transform, "Div", 1f);

                TextMeshProUGUI nameLbl = UiPrimitives.CreateText(
                    card.transform, "NameLbl", I18n.T("dialog.create.name_label"), UiTheme.BodyFont, 13.5f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, false);
                UiPrimitives.SetLayout(nameLbl.gameObject, -1f, -1f, 1f, 20f, 20f, 0f);

                UiInputField nameInput = UiPrimitives.CreateInputField(
                    card.transform, "NameInput", null, "ui.placeholder.name", 0f, 42f, false, 64, true, TextAlignmentOptions.MidlineLeft);

                TextMeshProUGUI tagLbl = UiPrimitives.CreateText(
                    card.transform, "TagLbl", I18n.T("dialog.create.tag_label"), UiTheme.BodyFont, 13.5f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, false);
                UiPrimitives.SetLayout(tagLbl.gameObject, -1f, -1f, 1f, 20f, 20f, 0f);

                UiInputField tagInput = UiPrimitives.CreateInputField(
                    card.transform, "TagInput", null, "ui.placeholder.tag", 0f, 42f, false, 24, true, TextAlignmentOptions.MidlineLeft);
                tagInput.SetTextWithoutNotify("Manual");

                HorizontalLayoutGroup presetsRow = UiPrimitives.CreateRow(card.transform, "TagPresets", 32f, 8f, TextAnchor.MiddleLeft);
                TextMeshProUGUI presetsLbl = UiPrimitives.CreateText(
                    presetsRow.transform, "PresetsLbl", I18n.T("dialog.create.presets"), UiTheme.BodyFont, 12.5f, UiTheme.TextMuted, TextAlignmentOptions.MidlineLeft, false);
                UiPrimitives.SetLayout(presetsLbl.gameObject, 66f, 66f, 0f, 24f, 24f, 0f);

                string[] presetValues = new string[] { "Manual", "Boss", "Build", "Co-op" };
                UiButton[] presetBtns = new UiButton[presetValues.Length];
                for (int i = 0; i < presetValues.Length; i++)
                {
                    string pv = presetValues[i];
                    int idx = i;
                    UiButton chip = UiPrimitives.CreateFittedButton(
                        presetsRow.transform, "TagPreset_" + pv, null, null, UiButtonStyle.Chip, 28f, 12.5f, 12, delegate
                        {
                            tagInput.Text = pv;
                            for (int j = 0; j < presetBtns.Length; j++)
                            {
                                if (presetBtns[j] != null) presetBtns[j].SetSelected(j == idx);
                            }
                        });
                    chip.SetLabel(I18n.TagDisplay(pv));
                    chip.SetSelected(i == 0);
                    presetBtns[i] = chip;
                }

                Action submit = delegate
                {
                    string n = nameInput.Text;
                    string t = tagInput.Text;
                    Close();
                    if (onConfirm != null) onConfirm(n, t);
                };
                nameInput.Input.onSubmit.AddListener(delegate { submit(); });
                tagInput.Input.onSubmit.AddListener(delegate { submit(); });

                HorizontalLayoutGroup buttons = UiPrimitives.CreateRow(card.transform, "Buttons", 42f, 12f, TextAnchor.MiddleRight);
                GameObject spacer = new GameObject("Spacer", typeof(RectTransform));
                spacer.transform.SetParent(buttons.transform, false);
                UiPrimitives.SetLayout(spacer, 0f, -1f, 1f, 1f, 1f, 0f);

                UiButton cancelBtn = UiPrimitives.CreateFittedButton(
                    buttons.transform, "Btn_ModalCancel", null, null, UiButtonStyle.Secondary, 40f, 14.5f, 20, Close);
                cancelBtn.SetLabel(I18n.T("ui.cancel"));

                UiButton confirmBtn = UiPrimitives.CreateFittedButton(
                    buttons.transform, "Btn_ModalConfirm", null, null, UiButtonStyle.Primary, 40f, 14.5f, 22, submit);
                confirmBtn.SetLabel(I18n.T("dialog.create.confirm"));

                _refreshLocalization = delegate
                {
                    titleText.text = I18n.T("dialog.create.title");
                    nameLbl.text = I18n.T("dialog.create.name_label");
                    tagLbl.text = I18n.T("dialog.create.tag_label");
                    presetsLbl.text = I18n.T("dialog.create.presets");
                    nameInput.Placeholder.text = I18n.T("ui.placeholder.name");
                    tagInput.Placeholder.text = I18n.T("ui.placeholder.tag");
                    for (int j = 0; j < presetValues.Length; j++)
                    {
                        if (presetBtns[j] != null) presetBtns[j].SetLabel(I18n.TagDisplay(presetValues[j]));
                    }
                    cancelBtn.SetLabel(I18n.T("ui.cancel"));
                    confirmBtn.SetLabel(I18n.T("dialog.create.confirm"));
                };

                RegisterBackHandler();
                nameInput.Focus();
            }
            catch
            {
                Close();
            }
        }

        internal void Close()
        {
            _refreshLocalization = null;
            if (_backHandler != null)
            {
                _backHandler.Remove();
                _backHandler = null;
            }
            if (_overlay != null)
            {
                UnityEngine.Object.Destroy(_overlay);
                _overlay = null;
                _dialogPanel = null;
            }
        }

        private VerticalLayoutGroup CreateModalShell(string name, float width, Color topAccent)
        {
            Image scrim = UiPrimitives.CreatePanel(_parentRoot, name, UiTheme.Hex(0x03060E, 0.72f), null, true);
            UiPrimitives.Stretch(scrim.rectTransform, 0f);
            scrim.transform.SetAsLastSibling();
            _overlay = scrim.gameObject;

            VerticalLayoutGroup card = UiPrimitives.CreateCard(
                scrim.transform,
                "ModalCard",
                UiTheme.WindowBg,
                UiTheme.FrameBorder,
                UiTheme.Rounded12,
                UiTheme.Border12,
                26,
                22,
                14f);
            RectTransform cardRect = card.GetComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(0.5f, 0.5f);
            cardRect.anchorMax = new Vector2(0.5f, 0.5f);
            cardRect.pivot = new Vector2(0.5f, 0.5f);
            cardRect.sizeDelta = new Vector2(width, 0f);
            cardRect.anchoredPosition = Vector2.zero;
            cardRect.localScale = Vector3.one * _scale;

            ContentSizeFitter fitter = card.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Subtle top accent line
            Image topLine = UiPrimitives.CreatePanel(card.transform, "TopAccent", UiTheme.WithAlpha(topAccent, 0.70f), null, false);
            RectTransform lineRect = topLine.rectTransform;
            lineRect.anchorMin = new Vector2(0f, 1f);
            lineRect.anchorMax = new Vector2(1f, 1f);
            lineRect.pivot = new Vector2(0.5f, 1f);
            lineRect.offsetMin = new Vector2(12f, -2f);
            lineRect.offsetMax = new Vector2(-12f, 0f);
            LayoutElement lineLe = topLine.gameObject.AddComponent<LayoutElement>();
            lineLe.ignoreLayout = true;

            _dialogPanel = cardRect;
            return card;
        }

        private void RegisterBackHandler()
        {
            GlobalUIManager mgr = GlobalUIManager.softInstance;
            if (mgr != null)
            {
                _backHandler = mgr.AddBackHandler(_owner, int.MaxValue, delegate
                {
                    Close();
                    return true;
                });
            }
        }
    }
}
