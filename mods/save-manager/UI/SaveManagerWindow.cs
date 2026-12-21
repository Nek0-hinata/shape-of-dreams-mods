using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsSaveManager.Core;
using ShapeOfDreamsSaveManager.Recovery;

namespace ShapeOfDreamsSaveManager.UI
{
    internal sealed class SaveManagerWindow : IDisposable
    {
        private const float DesignWidth = 1400f;
        private const float DesignHeight = 880f;

        private readonly ShapeOfDreamsSaveManager _owner;
        private readonly List<LocalizedBinding> _bindings = new List<LocalizedBinding>();
        private readonly SavesTabView _savesTab;
        private readonly SettingsToolsView _settingsTools;

        private UI_Window _window;
        private GameObject[] _tabPanels;
        private UI_Toggle[] _tabButtons;
        private Button _applyBtn;
        private TMP_Text _statusText;
        private int _activeTab;
        private bool _syncing;

        private UI_Window _dialog;
        private BackHandler _dialogBackHandler;
        private BackHandler _windowBackHandler;
        private Action _refreshDialogText;
        private bool _cursorCaptured;
        private bool _prevCursorVisible;
        private CursorLockMode _prevCursorLock;

        private int _lastStoreVersion = -1;
        private int _lastRecoveryVersion = -1;
        private int _lastStatusVersion = -1;
        private int _lastContextCode = -1;
        private string _lastLanguage = "";
        private bool _needsRefresh = true;
        private float _nextCountdownTick;

        internal SaveManagerWindow(ShapeOfDreamsSaveManager owner)
        {
            _owner = owner;
            _savesTab = new SavesTabView(owner, this, _bindings);
            _settingsTools = new SettingsToolsView(owner, this, _bindings);
        }

        internal bool IsVisible
        {
            get { return _window != null && _window.gameObject.activeInHierarchy; }
        }

        internal bool IsDialogOpen
        {
            get { return _dialog != null && _dialog.gameObject.activeInHierarchy; }
        }

        internal void Toggle()
        {
            if (IsVisible) RequestClose();
            else Open();
        }

        internal void MarkDirty()
        {
            _needsRefresh = true;
        }

        internal void SetApplyInteractable(bool interactable)
        {
            if (_applyBtn != null) _applyBtn.interactable = interactable;
        }

        internal void RefreshLocalization()
        {
            _lastLanguage = I18n.CurrentLanguage;
            for (int i = 0; i < _bindings.Count; i++)
            {
                LocalizedBinding b = _bindings[i];
                if (b.Target != null) b.Target.text = I18n.T(b.Key);
            }
            _savesTab.RefreshLocalization();
            _settingsTools.RefreshLocalization();
            if (_refreshDialogText != null) _refreshDialogText();
            _needsRefresh = true;
        }

        internal void Open()
        {
            if (!NativeUiHelpers.AreWidgetsReady())
            {
                _owner.SetStatus(I18n.FromKey("err.ui_unavailable"));
                return;
            }

            try
            {
                if (!_cursorCaptured)
                {
                    _prevCursorVisible = Cursor.visible;
                    _prevCursorLock = Cursor.lockState;
                    _cursorCaptured = true;
                    Cursor.visible = true;
                    Cursor.lockState = CursorLockMode.None;
                }

                if (_window != null && _window.transform.parent != DewGUI.canvasTransform)
                {
                    DestroyWindow();
                }

                if (_window == null) BuildWindow();
                else _window.gameObject.SetActive(true);

                _window.transform.SetAsLastSibling();
                _window.enableBackdrop = true;
                NativeUiHelpers.FitWindow(_window, DesignWidth, DesignHeight);

                _settingsTools.LoadSettingsIntoControls();
                RefreshLocalization();
                ShowTab(_activeTab);

                GlobalUIManager mgr = GlobalUIManager.instance;
                if (mgr != null)
                {
                    if (_windowBackHandler != null) _windowBackHandler.Remove();
                    _windowBackHandler = mgr.AddBackHandler(_owner, int.MaxValue - 1, delegate
                    {
                        RequestClose();
                        return true;
                    });
                    mgr.SetFocusOnFirstFocusable(_window.gameObject);
                }

                _needsRefresh = true;
                RefreshIfNeeded();
            }
            catch (Exception ex)
            {
                Close();
                DestroyWindow();
                Debug.LogWarning("[Dreamtrace] Could not open native UI: " + ex);
                _owner.SetStatus(I18n.FromKey("err.ui_unavailable"));
            }
        }

        internal void RequestClose()
        {
            if (_settingsTools.IsDirty)
            {
                ShowConfirmation(
                    I18n.FromKey("dialog.unapplied.title"),
                    I18n.FromKey("dialog.unapplied.body"),
                    I18n.FromKey("dialog.unapplied.confirm"),
                    Close);
                return;
            }
            Close();
        }

        internal void Close()
        {
            CloseDialog();
            if (_windowBackHandler != null)
            {
                _windowBackHandler.Remove();
                _windowBackHandler = null;
            }
            if (_window != null)
            {
                _window.enableBackdrop = false;
                _window.gameObject.SetActive(false);
            }
            _settingsTools.ClearDirty();
            if (_cursorCaptured)
            {
                Cursor.visible = _prevCursorVisible;
                Cursor.lockState = _prevCursorLock;
                _cursorCaptured = false;
            }
            if (_owner.Menus != null) _owner.Menus.NotifyWindowClosed();
        }

        internal void Tick()
        {
            if (!IsVisible) return;

            NativeUiHelpers.FitWindow(_window, DesignWidth, DesignHeight);
            if (_dialog != null) NativeUiHelpers.FitWindow(_dialog, 820f, 520f);

            string lang = I18n.CurrentLanguage;
            if (!string.Equals(lang, _lastLanguage, StringComparison.Ordinal))
            {
                RefreshLocalization();
            }

            int ctx = ComputeContextCode();
            if (_owner.Store.Version != _lastStoreVersion ||
                _owner.Recovery.StateVersion != _lastRecoveryVersion ||
                _owner.StatusVersion != _lastStatusVersion ||
                ctx != _lastContextCode)
            {
                _needsRefresh = true;
            }

            if (_activeTab == 1 && Time.unscaledTime >= _nextCountdownTick)
            {
                _nextCountdownTick = Time.unscaledTime + 1f;
                _settingsTools.UpdateAutoSaveStatusText();
            }

            RefreshIfNeeded();
        }

        internal void ShowConfirmation(LocalizedText title, LocalizedText body, LocalizedText confirmLabel, Action onConfirm)
        {
            CloseDialog();
            try
            {
                _dialog = UnityEngine.Object.Instantiate(DewGUI.widgetWindow, DewGUI.canvasTransform, false);
                _dialog.name = "Dreamtrace Confirm";
                _dialog.isDraggable = false;
                _dialog.enableBackdrop = true;
                DewGUI.SetWidth(_dialog, 820f);

                VerticalLayoutGroup content = DewGUI.CreateVerticalLayoutGroup(_dialog.transform, TextAnchor.UpperLeft);
                content.padding = new RectOffset(40, 40, 32, 30);
                content.spacing = 16f;
                content.childForceExpandWidth = true;

                TMP_Text titleText = NativeUiHelpers.AddText(content.transform, null, null, true, 54f);
                titleText.alignment = TextAlignmentOptions.Center;
                titleText.text = title.Value;

                TMP_Text bodyText = NativeUiHelpers.AddText(content.transform, null, null, false, 190f);
                NativeUiHelpers.ConfigureWrappedText(bodyText, 18f, 24f);
                bodyText.alignment = TextAlignmentOptions.TopLeft;
                bodyText.text = body.Value;

                HorizontalLayoutGroup buttons = NativeUiHelpers.CreateRow(content.transform, "Buttons", 58f, 18f);
                buttons.childAlignment = TextAnchor.MiddleCenter;
                Button confirmBtn = NativeUiHelpers.AddButton(buttons.transform, null, null, 240f, 54f);
                NativeUiHelpers.SetAllTexts(confirmBtn.gameObject, confirmLabel.Value);
                confirmBtn.onClick.AddListener(delegate
                {
                    CloseDialog();
                    if (onConfirm != null) onConfirm();
                });

                Button cancelBtn = NativeUiHelpers.AddButton(buttons.transform, null, null, 240f, 54f);
                NativeUiHelpers.SetAllTexts(cancelBtn.gameObject, I18n.T("ui.cancel"));
                cancelBtn.onClick.AddListener(CloseDialog);

                _refreshDialogText = delegate
                {
                    titleText.text = title.Value;
                    bodyText.text = body.Value;
                    NativeUiHelpers.SetAllTexts(confirmBtn.gameObject, confirmLabel.Value);
                    NativeUiHelpers.SetAllTexts(cancelBtn.gameObject, I18n.T("ui.cancel"));
                };

                GlobalUIManager mgr = GlobalUIManager.instance;
                if (mgr != null)
                {
                    _dialogBackHandler = mgr.AddBackHandler(_owner, int.MaxValue, delegate
                    {
                        CloseDialog();
                        return true;
                    });
                    mgr.SetFocusOnComponent(cancelBtn);
                }
                NativeUiHelpers.FitWindow(_dialog, 820f, 520f);
            }
            catch
            {
                CloseDialog();
            }
        }

        internal void ShowInputDialog(LocalizedText title, string placeholderKey, string initialValue, LocalizedText confirmLabel, Action<string> onConfirm)
        {
            CloseDialog();
            try
            {
                _dialog = UnityEngine.Object.Instantiate(DewGUI.widgetWindow, DewGUI.canvasTransform, false);
                _dialog.name = "Dreamtrace Input";
                _dialog.isDraggable = false;
                _dialog.enableBackdrop = true;
                DewGUI.SetWidth(_dialog, 820f);

                VerticalLayoutGroup content = DewGUI.CreateVerticalLayoutGroup(_dialog.transform, TextAnchor.UpperLeft);
                content.padding = new RectOffset(40, 40, 32, 30);
                content.spacing = 16f;
                content.childForceExpandWidth = true;

                TMP_Text titleText = NativeUiHelpers.AddText(content.transform, null, null, true, 54f);
                titleText.alignment = TextAlignmentOptions.Center;
                titleText.text = title.Value;

                TMP_InputField input = NativeUiHelpers.AddInput(content.transform, null, null, 0f, 54f, false, 260);
                DewGUI.SetExpandWidth(input, true);
                TMP_Text ph = input.placeholder as TMP_Text;
                if (ph != null) ph.text = I18n.T(placeholderKey);
                input.text = initialValue ?? "";

                HorizontalLayoutGroup buttons = NativeUiHelpers.CreateRow(content.transform, "Buttons", 58f, 18f);
                buttons.childAlignment = TextAnchor.MiddleCenter;
                Button confirmBtn = NativeUiHelpers.AddButton(buttons.transform, null, null, 240f, 54f);
                NativeUiHelpers.SetAllTexts(confirmBtn.gameObject, confirmLabel.Value);
                confirmBtn.onClick.AddListener(delegate
                {
                    string val = input.text;
                    CloseDialog();
                    if (onConfirm != null) onConfirm(val);
                });

                Button cancelBtn = NativeUiHelpers.AddButton(buttons.transform, null, null, 240f, 54f);
                NativeUiHelpers.SetAllTexts(cancelBtn.gameObject, I18n.T("ui.cancel"));
                cancelBtn.onClick.AddListener(CloseDialog);

                _refreshDialogText = delegate
                {
                    titleText.text = title.Value;
                    if (ph != null) ph.text = I18n.T(placeholderKey);
                    NativeUiHelpers.SetAllTexts(confirmBtn.gameObject, confirmLabel.Value);
                    NativeUiHelpers.SetAllTexts(cancelBtn.gameObject, I18n.T("ui.cancel"));
                };

                GlobalUIManager mgr = GlobalUIManager.instance;
                if (mgr != null)
                {
                    _dialogBackHandler = mgr.AddBackHandler(_owner, int.MaxValue, delegate
                    {
                        CloseDialog();
                        return true;
                    });
                    mgr.SetFocusOnComponent(input);
                }
                NativeUiHelpers.FitWindow(_dialog, 820f, 400f);
            }
            catch
            {
                CloseDialog();
            }
        }

        public void Dispose()
        {
            Close();
            DestroyWindow();
        }

        private void CloseDialog()
        {
            _refreshDialogText = null;
            if (_dialogBackHandler != null)
            {
                _dialogBackHandler.Remove();
                _dialogBackHandler = null;
            }
            if (_dialog != null)
            {
                _dialog.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(_dialog.gameObject);
                _dialog = null;
            }
        }

        private void DestroyWindow()
        {
            _bindings.Clear();
            _savesTab.ClearReferences();
            _settingsTools.ClearReferences();
            _tabPanels = null;
            _tabButtons = null;
            _applyBtn = null;
            _statusText = null;
            if (_window != null)
            {
                UnityEngine.Object.Destroy(_window.gameObject);
                _window = null;
            }
        }

        private void BuildWindow()
        {
            _window = UnityEngine.Object.Instantiate(DewGUI.widgetWindow, DewGUI.canvasTransform, false);
            _window.name = "Dreamtrace Save Manager";
            _window.isDraggable = true;
            DewGUI.SetWidth(_window, DesignWidth);

            VerticalLayoutGroup frame = DewGUI.CreateVerticalLayoutGroup(_window.transform, TextAnchor.UpperLeft);
            frame.name = "Frame";
            frame.padding = new RectOffset(30, 30, 20, 18);
            frame.spacing = 10f;
            frame.childForceExpandWidth = true;
            frame.childForceExpandHeight = false;
            DewGUI.SetWidth(frame, DesignWidth - 40f);
            DewGUI.SetHeight(frame, DesignHeight - 40f);

            HorizontalLayoutGroup titleRow = NativeUiHelpers.CreateRow(frame.transform, "TitleRow", 54f, 12f);
            TMP_Text title = NativeUiHelpers.AddText(titleRow.transform, _bindings, "ui.title", true, 0f);
            DewGUI.SetExpandWidth(title, true);
            _applyBtn = NativeUiHelpers.AddButton(titleRow.transform, _bindings, "ui.apply", 180f, 48f);
            _applyBtn.onClick.AddListener(delegate { _settingsTools.ApplySettingsFromControls(); });
            Button closeBtn = NativeUiHelpers.AddButton(titleRow.transform, _bindings, "ui.close", 130f, 48f);
            closeBtn.onClick.AddListener(RequestClose);

            HorizontalLayoutGroup tabRow = NativeUiHelpers.CreateRow(frame.transform, "Tabs", 50f, 10f);
            tabRow.gameObject.AddComponent<UI_ToggleGroup>();
            string[] tabKeys = { "ui.tab.saves", "ui.tab.autosave", "ui.tab.tools" };
            _tabButtons = new UI_Toggle[tabKeys.Length];
            for (int i = 0; i < tabKeys.Length; i++)
            {
                int idx = i;
                UI_Toggle t = NativeUiHelpers.AddToggleButton(tabRow.transform, _bindings, tabKeys[i], 0f, 48f);
                t.index = i;
                DewGUI.SetExpandWidth(t, 1f);
                t.onIsCheckedChanged.AddListener(delegate(bool selected)
                {
                    if (selected && !_syncing) ShowTab(idx);
                });
                _tabButtons[i] = t;
            }

            GameObject host = new GameObject("TabHost", typeof(RectTransform), typeof(LayoutElement));
            host.transform.SetParent(frame.transform, false);
            LayoutElement hostLayout = host.GetComponent<LayoutElement>();
            hostLayout.flexibleWidth = 1f;
            hostLayout.flexibleHeight = 1f;

            _tabPanels = new GameObject[3];
            _tabPanels[0] = CreateTabPanel(host.transform, "SavesTab");
            _tabPanels[1] = CreateTabPanel(host.transform, "AutoSaveTab");
            _tabPanels[2] = CreateTabPanel(host.transform, "ToolsTab");

            _savesTab.Build(_tabPanels[0].transform);
            _settingsTools.BuildAutoSaveTab(_tabPanels[1].transform);
            _settingsTools.BuildToolsTab(_tabPanels[2].transform);

            _statusText = NativeUiHelpers.AddText(frame.transform, null, null, false, 32f);
            NativeUiHelpers.ConfigureCompactText(_statusText, false);
            DewGUI.SetExpandWidth(_statusText, true);
        }

        private static GameObject CreateTabPanel(Transform parent, string name)
        {
            GameObject panel = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup));
            panel.transform.SetParent(parent, false);
            NativeUiHelpers.Stretch(panel.transform as RectTransform, 0f);
            VerticalLayoutGroup layout = panel.GetComponent<VerticalLayoutGroup>();
            DewGUI.ApplyLayoutGroupDefaultSettings(layout, TextAnchor.UpperLeft);
            layout.spacing = 8f;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return panel;
        }

        private void ShowTab(int index)
        {
            if (index < 0 || index >= 3) index = 0;
            _activeTab = index;
            _syncing = true;
            try
            {
                for (int i = 0; i < 3; i++)
                {
                    if (_tabPanels != null && _tabPanels[i] != null) _tabPanels[i].SetActive(i == index);
                    if (_tabButtons != null && _tabButtons[i] != null) _tabButtons[i].isChecked = (i == index);
                }
            }
            finally
            {
                _syncing = false;
            }
            _settingsTools.UpdateApplyButton();
            _needsRefresh = true;
            RefreshIfNeeded();
        }

        private void RefreshIfNeeded()
        {
            if (!_needsRefresh || !IsVisible) return;
            _needsRefresh = false;

            _lastStoreVersion = _owner.Store.Version;
            _lastRecoveryVersion = _owner.Recovery.StateVersion;
            _lastStatusVersion = _owner.StatusVersion;
            _lastContextCode = ComputeContextCode();

            if (_statusText != null) _statusText.text = _owner.CurrentStatus;
            _settingsTools.UpdateApplyButton();

            if (_activeTab == 0) _savesTab.Refresh();
            else if (_activeTab == 1) _settingsTools.RefreshAutoSaveTab();
            else _settingsTools.RefreshToolsTab();
        }

        private static int ComputeContextCode()
        {
            if (SessionRecoveryService.IsTitleScreen()) return 0;
            if (SessionRecoveryService.IsLobbyHost()) return 1;
            if (SessionRecoveryService.IsActiveRunHost()) return 2;
            return 3;
        }
    }
}
