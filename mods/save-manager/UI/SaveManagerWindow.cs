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
        private const float DesignWidth = 1480f;
        private const float DesignHeight = 860f;

        private readonly ShapeOfDreamsSaveManager _owner;
        private readonly List<LocalizedBinding> _bindings = new List<LocalizedBinding>();
        private readonly SavesBrowserView _savesView;
        private readonly AutoSaveSettingsView _autoSaveView;
        private readonly ToolsHealthView _toolsView;

        private GameObject _root;
        private RectTransform _windowRect;
        private ModalDialogHost _modalHost;

        private UiBadge _contextBadge;
        private UiBadge _modeBadge;
        private UiButton _modeToggleBtn;
        private UiButton[] _tabButtons;
        private GameObject[] _tabPanels;
        private Image _autoSaveDirtyDot;

        private Image _statusDot;
        private TMP_Text _statusText;

        private BackHandler _windowBackHandler;
        private bool _cursorCaptured;
        private bool _prevCursorVisible;
        private CursorLockMode _prevCursorLock;

        private int _activeTab;
        private Vector2 _lastCanvasSize;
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
            _savesView = new SavesBrowserView(owner, this, _bindings);
            _autoSaveView = new AutoSaveSettingsView(owner, this, _bindings);
            _toolsView = new ToolsHealthView(owner, this, _bindings);
        }

        internal bool IsVisible
        {
            get { return _root != null && _root.activeInHierarchy; }
        }

        internal bool IsDialogOpen
        {
            get { return _modalHost != null && _modalHost.IsOpen; }
        }

        internal bool IsInputFocused
        {
            get { return IsVisible && UiPrimitives.IsAnyInputFocused(); }
        }

        internal GameObject RootGameObject
        {
            get { return _root; }
        }

        internal int ActiveTab
        {
            get { return _activeTab; }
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

        internal void SetAutoSaveDirtyIndicator(bool dirty)
        {
            if (_autoSaveDirtyDot != null && _autoSaveDirtyDot.gameObject.activeSelf != dirty)
            {
                _autoSaveDirtyDot.gameObject.SetActive(dirty);
            }
        }

        internal void RefreshLocalization()
        {
            _lastLanguage = I18n.CurrentLanguage;
            for (int i = 0; i < _bindings.Count; i++)
            {
                LocalizedBinding b = _bindings[i];
                if (b.Target != null) b.Target.text = I18n.T(b.Key);
            }
            _autoSaveView.RefreshLocalization();
            if (_modalHost != null) _modalHost.RefreshLocalization();
            _needsRefresh = true;
        }

        internal void Open()
        {
            if (DewGUI.canvasTransform == null)
            {
                _owner.SetStatus(I18n.FromKey("err.ui_unavailable"));
                return;
            }

            try
            {
                bool wasVisible = IsVisible;
                UiTheme.EnsureInitialized();

                if (!_cursorCaptured)
                {
                    _prevCursorVisible = Cursor.visible;
                    _prevCursorLock = Cursor.lockState;
                    _cursorCaptured = true;
                    Cursor.visible = true;
                    Cursor.lockState = CursorLockMode.None;
                }

                if (_root != null && _root.transform.parent != DewGUI.canvasTransform)
                {
                    DestroyWindow();
                }

                if (_root == null)
                {
                    BuildWindow();
                }
                else
                {
                    _root.SetActive(true);
                }

                _root.transform.SetAsLastSibling();
                UpdateResponsiveScale(true);

                _autoSaveView.LoadSettingsIntoControls();
                RefreshLocalization();

                // Always open on the Saves tab when transitioning from closed -> open.
                ShowTab(wasVisible ? _activeTab : 0);

                GlobalUIManager mgr = GlobalUIManager.softInstance;
                if (mgr != null)
                {
                    if (_windowBackHandler != null) _windowBackHandler.Remove();
                    _windowBackHandler = mgr.AddBackHandler(_owner, int.MaxValue - 1, delegate
                    {
                        RequestClose();
                        return true;
                    });
                }

                _needsRefresh = true;
                RefreshIfNeeded();
            }
            catch (Exception ex)
            {
                Close();
                DestroyWindow();
                Debug.LogWarning("[Dreamtrace] Could not open UI: " + ex);
                _owner.SetStatus(I18n.FromKey("err.ui_unavailable"));
            }
        }

        internal void RequestClose()
        {
            if (_autoSaveView.IsDirty)
            {
                ShowConfirmation(
                    I18n.FromKey("dialog.unapplied.title"),
                    I18n.FromKey("dialog.unapplied.body"),
                    I18n.FromKey("dialog.unapplied.confirm"),
                    true,
                    Close);
                return;
            }
            Close();
        }

        internal void Close()
        {
            if (_owner.WipeRecovery != null && _owner.WipeRecovery.IsPreviewMode)
            {
                _owner.WipeRecovery.StopSettingsPreview();
            }
            if (_modalHost != null) _modalHost.Close();
            if (_windowBackHandler != null)
            {
                _windowBackHandler.Remove();
                _windowBackHandler = null;
            }
            if (_root != null)
            {
                _root.SetActive(false);
            }
            _autoSaveView.ClearDirty();
            if (_cursorCaptured)
            {
                Cursor.visible = _prevCursorVisible;
                Cursor.lockState = _prevCursorLock;
                _cursorCaptured = false;
            }
            if (_owner.Menus != null) _owner.Menus.NotifyWindowClosed();
        }

        internal void ShowTab(int index)
        {
            if (index < 0 || index >= 3) index = 0;
            _activeTab = index;

            for (int i = 0; i < 3; i++)
            {
                if (_tabPanels != null && _tabPanels[i] != null)
                {
                    _tabPanels[i].SetActive(i == index);
                }
                if (_tabButtons != null && _tabButtons[i] != null)
                {
                    _tabButtons[i].SetSelected(i == index);
                }
            }

            if (index == 1)
            {
                _autoSaveView.ResetScrollToTop();
            }

            _needsRefresh = true;
            RefreshIfNeeded();
        }

        internal void Tick()
        {
            if (!IsVisible) return;

            UpdateResponsiveScale(false);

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
                _autoSaveView.UpdateStatusText();
            }

            RefreshIfNeeded();
        }

        internal void ShowConfirmation(
            LocalizedText title,
            LocalizedText body,
            LocalizedText confirmLabel,
            bool isDanger,
            Action onConfirm)
        {
            if (_modalHost != null)
            {
                _modalHost.ShowConfirmation(title, body, confirmLabel, isDanger, onConfirm);
            }
        }

        internal void ShowInputDialog(
            LocalizedText title,
            string placeholderKey,
            string initialValue,
            LocalizedText confirmLabel,
            Action<string> onConfirm)
        {
            if (_modalHost != null)
            {
                _modalHost.ShowInputDialog(title, placeholderKey, initialValue, confirmLabel, onConfirm);
            }
        }

        internal void ShowRenameDialog(string currentName, string currentTag, Action<string, string> onConfirm)
        {
            if (_modalHost != null)
            {
                _modalHost.ShowRenameDialog(currentName, currentTag, onConfirm);
            }
        }

        internal void ShowCreateSaveDialog(Action<string, string> onConfirm)
        {
            if (_modalHost != null)
            {
                _modalHost.ShowCreateSaveDialog(onConfirm);
            }
        }

        public void Dispose()
        {
            Close();
            DestroyWindow();
            UiTheme.Dispose();
        }

        private void DestroyWindow()
        {
            if (_modalHost != null)
            {
                _modalHost.Close();
                _modalHost = null;
            }
            _bindings.Clear();
            _savesView.ClearReferences();
            _autoSaveView.ClearReferences();
            _toolsView.ClearReferences();
            _tabButtons = null;
            _tabPanels = null;
            _contextBadge = null;
            _modeBadge = null;
            _modeToggleBtn = null;
            _autoSaveDirtyDot = null;
            _statusDot = null;
            _statusText = null;
            _windowRect = null;
            _lastCanvasSize = Vector2.zero;
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
                _root = null;
            }
        }

        private void BuildWindow()
        {
            // Fullscreen darkened scrim blocking click-through to game UI
            Image scrim = UiPrimitives.CreatePanel(DewGUI.canvasTransform, "DreamtraceWindowRoot", UiTheme.Scrim, null, true);
            UiPrimitives.Stretch(scrim.rectTransform, 0f);
            _root = scrim.gameObject;

            // Main dark-glass window panel
            Image shell = UiPrimitives.CreatePanel(_root.transform, "WindowShell", UiTheme.WindowBg, UiTheme.Rounded12, true);
            _windowRect = shell.rectTransform;
            _windowRect.anchorMin = new Vector2(0.5f, 0.5f);
            _windowRect.anchorMax = new Vector2(0.5f, 0.5f);
            _windowRect.pivot = new Vector2(0.5f, 0.5f);
            _windowRect.sizeDelta = new Vector2(DesignWidth, DesignHeight);
            _windowRect.anchoredPosition = Vector2.zero;

            // Clip inner chrome cleanly to window bounds
            shell.gameObject.AddComponent<RectMask2D>();

            // Subtle cosmic cyan top sheen
            Image topGlow = UiPrimitives.CreatePanel(shell.transform, "TopGlow", UiTheme.TopGlowColor, UiTheme.TopGlow, false);
            RectTransform glowRt = topGlow.rectTransform;
            glowRt.anchorMin = new Vector2(0f, 1f);
            glowRt.anchorMax = new Vector2(1f, 1f);
            glowRt.pivot = new Vector2(0.5f, 1f);
            glowRt.offsetMin = new Vector2(0f, -120f);
            glowRt.offsetMax = Vector2.zero;
            LayoutElement glowLe = topGlow.gameObject.AddComponent<LayoutElement>();
            glowLe.ignoreLayout = true;

            // Vertical layout: Header (62px) | Divider | Body (flex) | Divider | Footer (36px)
            VerticalLayoutGroup mainCol = shell.gameObject.AddComponent<VerticalLayoutGroup>();
            mainCol.padding = new RectOffset(0, 0, 0, 0);
            mainCol.spacing = 0f;
            mainCol.childAlignment = TextAnchor.UpperLeft;
            mainCol.childControlWidth = true;
            mainCol.childControlHeight = true;
            mainCol.childForceExpandWidth = true;
            mainCol.childForceExpandHeight = false;

            BuildHeaderChrome(shell.transform);
            UiPrimitives.CreateDivider(shell.transform, "HeaderBottomDiv", 1f);
            BuildBodyHost(shell.transform);
            UiPrimitives.CreateDivider(shell.transform, "FooterTopDiv", 1f);
            BuildFooterChrome(shell.transform);

            // Outer frame border & top cyan highlight line rendered on top
            UiPrimitives.AddBorderOverlay(shell.transform, UiTheme.Border12, UiTheme.FrameBorder);
            Image topHighlight = UiPrimitives.CreatePanel(shell.transform, "TopHighlight", UiTheme.TopHighlight, null, false);
            RectTransform hiRt = topHighlight.rectTransform;
            hiRt.anchorMin = new Vector2(0f, 1f);
            hiRt.anchorMax = new Vector2(1f, 1f);
            hiRt.pivot = new Vector2(0.5f, 1f);
            hiRt.offsetMin = new Vector2(16f, -2f);
            hiRt.offsetMax = new Vector2(-16f, 0f);
            LayoutElement hiLe = topHighlight.gameObject.AddComponent<LayoutElement>();
            hiLe.ignoreLayout = true;

            _modalHost = new ModalDialogHost(_owner, _root.transform);
        }

        private void BuildHeaderChrome(Transform parent)
        {
            Image headerBg = UiPrimitives.CreatePanel(parent, "HeaderChrome", UiTheme.HeaderBg, null, true);
            UiPrimitives.SetLayout(headerBg.gameObject, -1f, -1f, 1f, 62f, 62f, 0f);

            UiDragHandle drag = headerBg.gameObject.AddComponent<UiDragHandle>();
            drag.Target = _windowRect;
            drag.Bounds = DewGUI.canvasTransform as RectTransform;

            HorizontalLayoutGroup row = headerBg.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(22, 18, 10, 10);
            row.spacing = 12f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;

            // Left: Procedural 4-point Dreamtrace emblem + Title + v2.1 badge + Context Pill
            Image emblem = UiPrimitives.CreatePanel(headerBg.transform, "Emblem", UiTheme.AccentCyan, UiTheme.IconStarDiamond, false);
            emblem.preserveAspect = true;
            UiPrimitives.SetLayout(emblem.gameObject, 22f, 22f, 0f, 22f, 22f, 0f);

            TextMeshProUGUI title = UiPrimitives.CreateText(
                headerBg.transform, "Title", "", UiTheme.HeadingBoldFont, 24f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
            title.overflowMode = TextOverflowModes.Overflow;
            UiPrimitives.BindLocalized(_bindings, title, "ui.title");

            UiBadge verBadge = UiPrimitives.CreateBadge(headerBg.transform, "VersionBadge", 11.5f, 8, 3);
            verBadge.Set(
                "v2.1",
                UiTheme.WithAlpha(UiTheme.AccentCyan, 0.14f),
                UiTheme.WithAlpha(UiTheme.AccentCyan, 0.40f),
                UiTheme.AccentCyan);

            _contextBadge = UiPrimitives.CreateBadge(headerBg.transform, "ContextBadge", 12.5f, 10, 4);
            _modeBadge = UiPrimitives.CreateBadge(headerBg.transform, "ModeBadge", 12f, 10, 4);
            _modeToggleBtn = UiPrimitives.CreateFittedButton(
                headerBg.transform, "Btn_ModeToggle", null, null, UiButtonStyle.Secondary, 32f, 12.5f, 12, delegate
                {
                    _owner.SetActiveRecoveryEnabled(!_owner.IsActiveRecoveryEnabled);
                });

            // Flexible spacer pushing tabs & close button to the right
            GameObject spacer = new GameObject("Spacer", typeof(RectTransform));
            spacer.transform.SetParent(headerBg.transform, false);
            UiPrimitives.SetLayout(spacer, 16f, -1f, 1f, 1f, 1f, 0f);

            // Integrated Segmented Tab Bar
            Image tabWell = UiPrimitives.CreatePanel(headerBg.transform, "TabBar", UiTheme.WellBg, UiTheme.Rounded8, false);
            UiPrimitives.AddBorderOverlay(tabWell.transform, UiTheme.Border8, UiTheme.WellBorder);
            HorizontalLayoutGroup tabRow = tabWell.gameObject.AddComponent<HorizontalLayoutGroup>();
            tabRow.padding = new RectOffset(4, 4, 4, 4);
            tabRow.spacing = 4f;
            tabRow.childAlignment = TextAnchor.MiddleCenter;
            tabRow.childControlWidth = true;
            tabRow.childControlHeight = true;
            tabRow.childForceExpandWidth = false;
            tabRow.childForceExpandHeight = false;
            UiPrimitives.SetLayout(tabWell.gameObject, -1f, -1f, 0f, 42f, 42f, 0f);

            string[] tabKeys = new string[] { "ui.tab.saves", "ui.tab.autosave", "ui.tab.tools" };
            string[] tabNames = new string[] { "Tab_Saves", "Tab_AutoSave", "Tab_Tools" };
            _tabButtons = new UiButton[tabKeys.Length];
            for (int i = 0; i < tabKeys.Length; i++)
            {
                int idx = i;
                UiButton tab = UiPrimitives.CreateFittedButton(
                    tabWell.transform, tabNames[i], _bindings, tabKeys[i], UiButtonStyle.Tab, 34f, 14.5f, 16, delegate
                    {
                        ShowTab(idx);
                    });
                _tabButtons[i] = tab;
            }

            // Amber unsaved indicator dot inside Tab_AutoSave
            _autoSaveDirtyDot = UiPrimitives.CreateDot(_tabButtons[1].Root.transform, "DirtyDot", 8f, UiTheme.AccentAmber);
            _autoSaveDirtyDot.gameObject.SetActive(false);

            // Compact Close Button
            UiPrimitives.CreateFittedButton(
                headerBg.transform, "Btn_Close", _bindings, "ui.close", UiButtonStyle.Ghost, 38f, 14f, 14, RequestClose);
        }

        private void BuildBodyHost(Transform parent)
        {
            GameObject host = new GameObject("TabHost", typeof(RectTransform));
            host.transform.SetParent(parent, false);
            UiPrimitives.SetLayout(host, -1f, -1f, 1f, -1f, -1f, 1f);

            _tabPanels = new GameObject[3];
            _tabPanels[0] = CreateTabPanel(host.transform, "SavesTab");
            _tabPanels[1] = CreateTabPanel(host.transform, "AutoSaveTab");
            _tabPanels[2] = CreateTabPanel(host.transform, "ToolsTab");

            _savesView.Build(_tabPanels[0].transform);
            _autoSaveView.Build(_tabPanels[1].transform);
            _toolsView.Build(_tabPanels[2].transform);
        }

        private void BuildFooterChrome(Transform parent)
        {
            Image footerBg = UiPrimitives.CreatePanel(parent, "FooterChrome", UiTheme.FooterBg, null, false);
            UiPrimitives.SetLayout(footerBg.gameObject, -1f, -1f, 1f, 36f, 36f, 0f);

            HorizontalLayoutGroup row = footerBg.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(20, 20, 6, 6);
            row.spacing = 10f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;

            _statusDot = UiPrimitives.CreateDot(footerBg.transform, "StatusDot", 8f, UiTheme.AccentEmerald);

            _statusText = UiPrimitives.CreateText(
                footerBg.transform, "StatusText", "", UiTheme.BodyFont, 13.5f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.SetLayout(_statusText.gameObject, 120f, -1f, 1f, 22f, 22f, 0f);

            TextMeshProUGUI hotkeys = UiPrimitives.CreateText(
                footerBg.transform, "HotkeyHints", "", UiTheme.BodyFont, 12.5f, UiTheme.TextMuted, TextAlignmentOptions.MidlineRight, false);
            hotkeys.overflowMode = TextOverflowModes.Overflow;
            UiPrimitives.BindLocalized(_bindings, hotkeys, "ui.footer.hotkeys");
        }

        private static GameObject CreateTabPanel(Transform parent, string name)
        {
            GameObject panel = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup));
            panel.transform.SetParent(parent, false);
            UiPrimitives.Stretch(panel.transform as RectTransform, 20f, 20f, 14f, 14f);

            VerticalLayoutGroup layout = panel.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 12f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return panel;
        }

        private void UpdateResponsiveScale(bool force)
        {
            if (_windowRect == null) return;
            RectTransform canvas = DewGUI.canvasTransform as RectTransform;
            if (canvas == null) return;
            Vector2 size = canvas.rect.size;
            if (size.x <= 0f || size.y <= 0f) return;

            if (!force &&
                Mathf.Abs(size.x - _lastCanvasSize.x) < 0.5f &&
                Mathf.Abs(size.y - _lastCanvasSize.y) < 0.5f)
            {
                return;
            }
            _lastCanvasSize = size;

            float scale = Mathf.Clamp(
                Mathf.Min((size.x * 0.78f) / DesignWidth, (size.y * 0.76f) / DesignHeight),
                0.45f,
                2.2f);
            _windowRect.localScale = Vector3.one * scale;
            if (_modalHost != null) _modalHost.SetScale(scale);
        }

        private void RefreshIfNeeded()
        {
            if (!_needsRefresh || !IsVisible) return;
            _needsRefresh = false;

            _lastStoreVersion = _owner.Store.Version;
            _lastRecoveryVersion = _owner.Recovery.StateVersion;
            _lastStatusVersion = _owner.StatusVersion;
            _lastContextCode = ComputeContextCode();

            UpdateHeaderContextBadge();
            UpdateStatusBar();

            if (_activeTab == 0) _savesView.Refresh();
            else if (_activeTab == 1) _autoSaveView.Refresh();
            else _toolsView.Refresh();
        }

        private void UpdateHeaderContextBadge()
        {
            if (_contextBadge == null) return;
            if (SessionRecoveryService.IsActiveRunHost())
            {
                int node = ZoneManager.softInstance == null ? 1 : Math.Max(1, ZoneManager.softInstance.currentNodeIndex + 1);
                _contextBadge.Set(
                    I18n.F("ui.context.in_run", node),
                    UiTheme.WithAlpha(UiTheme.AccentEmerald, 0.16f),
                    UiTheme.WithAlpha(UiTheme.AccentEmerald, 0.50f),
                    UiTheme.AccentEmerald);
            }
            else if (SessionRecoveryService.IsLobbyHost())
            {
                _contextBadge.Set(
                    I18n.T("ui.context.lobby"),
                    UiTheme.WithAlpha(UiTheme.AccentCyan, 0.16f),
                    UiTheme.WithAlpha(UiTheme.AccentCyan, 0.50f),
                    UiTheme.AccentCyan);
            }
            else if (SessionRecoveryService.IsTitleScreen())
            {
                _contextBadge.Set(
                    I18n.T("ui.context.title"),
                    UiTheme.WithAlpha(UiTheme.AccentSlate, 0.18f),
                    UiTheme.WithAlpha(UiTheme.AccentSlate, 0.50f),
                    UiTheme.TextSecondary);
            }
            else
            {
                _contextBadge.Set(
                    I18n.T("ui.context.client"),
                    UiTheme.WithAlpha(UiTheme.AccentAmber, 0.16f),
                    UiTheme.WithAlpha(UiTheme.AccentAmber, 0.50f),
                    UiTheme.AccentAmber);
            }

            bool activeMode = _owner.IsActiveRecoveryEnabled;
            if (_modeBadge != null)
            {
                Color modeCol = activeMode ? UiTheme.AccentAmber : UiTheme.AccentEmerald;
                _modeBadge.Set(
                    I18n.T(activeMode ? "ui.mode.active_badge" : "ui.mode.passive_badge"),
                    UiTheme.WithAlpha(modeCol, 0.16f),
                    UiTheme.WithAlpha(modeCol, 0.55f),
                    modeCol);
            }
            if (_modeToggleBtn != null)
            {
                _modeToggleBtn.SetLabel(I18n.T(activeMode ? "ui.mode.switch_passive_btn" : "ui.mode.enable_active_btn"));
                _modeToggleBtn.SetInteractable(!_owner.Recovery.IsBusy);
            }
        }

        private void UpdateStatusBar()
        {
            if (_statusText == null) return;
            string status = _owner.CurrentStatus;
            _statusText.text = status;

            if (_statusDot != null)
            {
                if (_owner.Recovery.IsBusy) _statusDot.color = UiTheme.AccentAmber;
                else _statusDot.color = UiTheme.AccentEmerald;
            }
        }

        private static int ComputeContextCode()
        {
            if (SessionRecoveryService.IsTitleScreen()) return 0;
            if (SessionRecoveryService.IsLobbyHost()) return 1;
            if (SessionRecoveryService.IsActiveRunHost())
            {
                int node = ZoneManager.softInstance == null ? 0 : ZoneManager.softInstance.currentNodeIndex;
                return 100 + node;
            }
            return 3;
        }
    }
}
