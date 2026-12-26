using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsStarChart.Core;
using ShapeOfDreamsStarChart.Run;

namespace ShapeOfDreamsStarChart.UI
{
    internal enum StarChartTab
    {
        Presets = 0,
        ImportExport = 1,
        InRun = 2,
        Unlocks = 3,
        Career = 4,
        Settings = 5
    }

    internal interface IStarChartTabView
    {
        RectTransform Root { get; }
        void OnShow();
        void Refresh();
        void RefreshLocalization();
        bool IsCapturingHotkey { get; }
    }

    /// <summary>
    /// Main 6-tab zero-AssetBundle StarChart Hub window (F4).
    /// Uses GlobalUIManager.AddBackHandler(3200) for clean Esc handling and never clones native View.
    /// </summary>
    internal sealed class StarChartWindow : IDisposable
    {
        private readonly ShapeOfDreamsStarChart _mod;
        private readonly Dictionary<StarChartTab, IStarChartTabView> _tabs = new Dictionary<StarChartTab, IStarChartTabView>();
        private readonly Dictionary<StarChartTab, Button> _tabButtons = new Dictionary<StarChartTab, Button>();

        private GameObject _canvasObj;
        private GameObject _modalRoot;
        private TextMeshProUGUI _titleText;
        private TextMeshProUGUI _badgeText;
        private TextMeshProUGUI _statusText;
        private Button _closeBtn;

        private PresetsTabView _presetsTab;
        private ImportExportTabView _importExportTab;
        private InRunBuildTabView _inRunTab;
        private UnlocksAndStarsTabView _unlocksTab;
        private CareerTabView _careerTab;
        private SettingsTabView _settingsTab;

        private StarChartTab _activeTab = StarChartTab.Presets;
        private BackHandler _backHandler;
        private bool _isOpen;
        private bool _inputLocked;
        private bool _dirty;
        private int _lastStatusVer = -1;
        private bool _disposed;

        public bool IsOpen { get { return _isOpen; } }

        public bool IsCapturingHotkey
        {
            get { return _settingsTab != null && _settingsTab.IsCapturingHotkey; }
        }

        public StarChartWindow(ShapeOfDreamsStarChart mod)
        {
            _mod = mod;
        }

        public void Initialize()
        {
            GameObject root = new GameObject("StarChart_HubCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            UnityEngine.Object.DontDestroyOnLoad(root);
            Canvas cv = root.GetComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceOverlay;
            cv.sortingOrder = 950;
            CanvasScaler cs = root.GetComponent<CanvasScaler>();
            cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            cs.referenceResolution = new Vector2(1920f, 1080f);
            cs.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            cs.matchWidthOrHeight = 0.5f;
            _canvasObj = root;

            RectTransform modal = UiPrimitives.CreateRect("ModalRoot", root.transform);
            UiPrimitives.StretchFill(modal, 0f, 0f, 0f, 0f);
            _modalRoot = modal.gameObject;

            Image shade = modal.gameObject.AddComponent<Image>();
            shade.color = UiTheme.Backdrop;
            shade.raycastTarget = true;

            Image frame = UiPrimitives.CreatePanel("WindowFrame", modal, UiTheme.WindowBg, UiTheme.BorderGold, true);
            RectTransform winRt = frame.rectTransform;
            winRt.anchorMin = new Vector2(0.08f, 0.08f);
            winRt.anchorMax = new Vector2(0.92f, 0.92f);
            winRt.offsetMin = Vector2.zero;
            winRt.offsetMax = Vector2.zero;

            // Header bar (height 56)
            Image header = UiPrimitives.CreatePanel("Header", winRt, UiTheme.HeaderBg, UiTheme.BorderSubtle, false);
            RectTransform hRt = header.rectTransform;
            hRt.anchorMin = new Vector2(0f, 1f);
            hRt.anchorMax = new Vector2(1f, 1f);
            hRt.pivot = new Vector2(0.5f, 1f);
            hRt.anchoredPosition = Vector2.zero;
            hRt.sizeDelta = new Vector2(0f, 54f);

            _titleText = UiPrimitives.CreateText("Title", hRt, string.Empty, 22f, UiTheme.AccentGold, TextAlignmentOptions.MidlineLeft, true);
            _titleText.rectTransform.anchorMin = new Vector2(0f, 0f);
            _titleText.rectTransform.anchorMax = new Vector2(0.55f, 1f);
            _titleText.rectTransform.offsetMin = new Vector2(18f, 0f);
            _titleText.rectTransform.offsetMax = Vector2.zero;

            _badgeText = UiPrimitives.CreateText("CrossPlayBadge", hRt, string.Empty, 12.5f, UiTheme.Emerald, TextAlignmentOptions.MidlineRight, false);
            _badgeText.rectTransform.anchorMin = new Vector2(0.55f, 0f);
            _badgeText.rectTransform.anchorMax = new Vector2(1f, 1f);
            _badgeText.rectTransform.offsetMin = Vector2.zero;
            _badgeText.rectTransform.offsetMax = new Vector2(-102f, 0f);

            _closeBtn = UiPrimitives.CreateButton("CloseBtn", hRt, "✕", 16f, UiTheme.SecondaryFill, UiTheme.DangerHover, UiTheme.BorderSubtle, delegate { Close(); });
            RectTransform closeRt = (RectTransform)_closeBtn.transform;
            closeRt.anchorMin = new Vector2(1f, 0.5f);
            closeRt.anchorMax = new Vector2(1f, 0.5f);
            closeRt.pivot = new Vector2(1f, 0.5f);
            closeRt.anchoredPosition = new Vector2(-14f, 0f);
            closeRt.sizeDelta = new Vector2(72f, 34f);

            // Tab strip (height 42 below header)
            RectTransform tabBar = UiPrimitives.CreateRect("TabBar", winRt);
            tabBar.anchorMin = new Vector2(0f, 1f);
            tabBar.anchorMax = new Vector2(1f, 1f);
            tabBar.pivot = new Vector2(0.5f, 1f);
            tabBar.anchoredPosition = new Vector2(0f, -60f);
            tabBar.sizeDelta = new Vector2(-24f, 38f);
            HorizontalLayoutGroup hlg = tabBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            AddTabButton(tabBar, StarChartTab.Presets);
            AddTabButton(tabBar, StarChartTab.ImportExport);
            AddTabButton(tabBar, StarChartTab.InRun);
            AddTabButton(tabBar, StarChartTab.Unlocks);
            AddTabButton(tabBar, StarChartTab.Career);
            AddTabButton(tabBar, StarChartTab.Settings);

            // Body container
            RectTransform body = UiPrimitives.CreateRect("Body", winRt);
            UiPrimitives.StretchFill(body, 14f, 106f, 14f, 38f);

            _presetsTab = new PresetsTabView(_mod, body, OpenImportPreviewForPreset, ShowExportCode);
            _importExportTab = new ImportExportTabView(_mod, body);
            _inRunTab = new InRunBuildTabView(_mod, body, ShowExportCode);
            _unlocksTab = new UnlocksAndStarsTabView(_mod, body);
            _careerTab = new CareerTabView(_mod, body, ShowExportCode, OpenImportPreviewForPreset);
            _settingsTab = new SettingsTabView(_mod, body);

            _tabs[StarChartTab.Presets] = _presetsTab;
            _tabs[StarChartTab.ImportExport] = _importExportTab;
            _tabs[StarChartTab.InRun] = _inRunTab;
            _tabs[StarChartTab.Unlocks] = _unlocksTab;
            _tabs[StarChartTab.Career] = _careerTab;
            _tabs[StarChartTab.Settings] = _settingsTab;

            // Status footer (height 30)
            Image footer = UiPrimitives.CreatePanel("Footer", winRt, UiTheme.HeaderBg, UiTheme.BorderSubtle, false);
            RectTransform fRt = footer.rectTransform;
            fRt.anchorMin = new Vector2(0f, 0f);
            fRt.anchorMax = new Vector2(1f, 0f);
            fRt.pivot = new Vector2(0.5f, 0f);
            fRt.anchoredPosition = Vector2.zero;
            fRt.sizeDelta = new Vector2(0f, 32f);

            _statusText = UiPrimitives.CreateText("StatusText", fRt, string.Empty, 12.5f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.StretchFill(_statusText.rectTransform, 14f, 2f, 14f, 2f);

            _modalRoot.SetActive(false);
            RefreshLocalization();
            SelectTab(StarChartTab.Presets);
        }

        public void Toggle()
        {
            if (_isOpen) Close();
            else Open();
        }

        public void Open()
        {
            StarChartTab preferred = MidRunBuildInspector.IsInActiveRun()
                ? StarChartTab.InRun
                : (_mod.Lobby != null && _mod.Lobby.IsInLobby() ? StarChartTab.Presets : StarChartTab.Career);
            OpenTab(preferred);
        }

        public void OpenTab(StarChartTab tab)
        {
            if (_disposed || _modalRoot == null) return;
            if (!_isOpen)
            {
                _isOpen = true;
                _modalRoot.SetActive(true);
                RegisterBackHandler();
                TryDisablePlayingInput();
            }
            SelectTab(tab);
            MarkDirty();
        }

        public bool Close()
        {
            if (!_isOpen) return false;
            _isOpen = false;
            if (_modalRoot != null) _modalRoot.SetActive(false);
            UnregisterBackHandler();
            TryRestorePlayingInput();
            if (_mod.Menus != null) _mod.Menus.NotifyWindowClosed();
            return true;
        }

        public void OpenImportPreviewForPreset(LobbyPresetData preset)
        {
            OpenTab(StarChartTab.ImportExport);
            if (_importExportTab != null) _importExportTab.LoadPresetForPreview(preset);
        }

        public void OpenImportWithRawText(string rawText)
        {
            OpenTab(StarChartTab.ImportExport);
            if (_importExportTab != null) _importExportTab.DecodeAndPreview(rawText);
        }

        public void ShowExportCode(string code, string card)
        {
            OpenTab(StarChartTab.ImportExport);
            if (_importExportTab != null) _importExportTab.DisplayExportOutput(code, card);
        }

        public void MarkDirty()
        {
            _dirty = true;
        }

        public void RefreshLocalization()
        {
            if (_titleText != null)
            {
                _titleText.text = Loc.T("★ 星轨档案 · StarChart", "★ StarChart Hub") + "  <size=13><color=#B4C2DC>" + ShapeOfDreamsStarChart.VersionText + "</color></size>";
            }
            if (_badgeText != null)
            {
                _badgeText.text = Loc.T("纯客户端 · 跨平台安全 · 无[MOD]标签", "Pure Client · Cross-Play Safe · Zero [MOD]");
            }
            if (_closeBtn != null) UiPrimitives.SetButtonLabel(_closeBtn, Loc.T("关闭", "Close"));

            SetTabLabel(StarChartTab.Presets, Loc.T("配装预设", "Presets"));
            SetTabLabel(StarChartTab.ImportExport, Loc.T("构筑码导入/导出", "Import / Export"));
            SetTabLabel(StarChartTab.InRun, Loc.T("局内队伍与星座", "In-Run Party"));
            SetTabLabel(StarChartTab.Unlocks, Loc.T("星之路与解锁", "Unlocks & Stars"));
            SetTabLabel(StarChartTab.Career, Loc.T("生涯与历史", "Career"));
            SetTabLabel(StarChartTab.Settings, Loc.T("设置", "Settings"));

            foreach (KeyValuePair<StarChartTab, IStarChartTabView> kv in _tabs)
            {
                if (kv.Value != null) kv.Value.RefreshLocalization();
            }
            MarkDirty();
        }

        public void Tick()
        {
            if (_disposed || !_isOpen) return;

            if (_lastStatusVer != _mod.StatusVersion && _statusText != null)
            {
                _lastStatusVer = _mod.StatusVersion;
                _statusText.text = _mod.Status;
            }

            if (_settingsTab != null && _activeTab == StarChartTab.Settings)
            {
                _settingsTab.TickCapture();
            }

            if (_dirty)
            {
                _dirty = false;
                IStarChartTabView view;
                if (_tabs.TryGetValue(_activeTab, out view) && view != null)
                {
                    view.Refresh();
                }
            }
        }

        private void AddTabButton(Transform parent, StarChartTab tab)
        {
            StarChartTab captured = tab;
            Button btn = UiPrimitives.CreateButton(
                "Tab_" + tab.ToString(),
                parent,
                tab.ToString(),
                14.5f,
                UiTheme.SecondaryFill,
                UiTheme.SecondaryHover,
                UiTheme.BorderSubtle,
                delegate { SelectTab(captured); });
            _tabButtons[tab] = btn;
        }

        private void SetTabLabel(StarChartTab tab, string label)
        {
            Button btn;
            if (_tabButtons.TryGetValue(tab, out btn) && btn != null)
            {
                UiPrimitives.SetButtonLabel(btn, label);
            }
        }

        private void SelectTab(StarChartTab tab)
        {
            _activeTab = tab;
            foreach (KeyValuePair<StarChartTab, IStarChartTabView> kv in _tabs)
            {
                bool active = kv.Key == tab;
                if (kv.Value != null && kv.Value.Root != null)
                {
                    kv.Value.Root.gameObject.SetActive(active);
                }
                Button btn;
                if (_tabButtons.TryGetValue(kv.Key, out btn) && btn != null)
                {
                    UiPrimitives.SetButtonFill(btn, active ? UiTheme.PrimaryFill : UiTheme.SecondaryFill);
                }
            }

            IStarChartTabView cur;
            if (_tabs.TryGetValue(tab, out cur) && cur != null)
            {
                cur.OnShow();
            }
        }

        private bool OnBackButtonPressed()
        {
            if (_settingsTab != null)
            {
                if (_settingsTab.IsCapturingHotkey)
                {
                    _settingsTab.CancelHotkeyCapture();
                    return true;
                }
                if (_settingsTab.LastHotkeyCancelFrame == Time.frameCount)
                {
                    return true;
                }
            }
            return Close();
        }

        private void RegisterBackHandler()
        {
            GlobalUIManager gm = GlobalUIManager.softInstance;
            if (gm != null && _backHandler == null)
            {
                _backHandler = gm.AddBackHandler(_mod, 3200, OnBackButtonPressed);
            }
        }

        private void UnregisterBackHandler()
        {
            GlobalUIManager gm = GlobalUIManager.softInstance;
            if (gm != null && _backHandler != null)
            {
                gm.RemoveBackHandler(_backHandler);
            }
            _backHandler = null;
        }

        private void TryDisablePlayingInput()
        {
            if (_inputLocked) return;
            InGameUIManager ig = InGameUIManager.softInstance;
            if (ig != null && MidRunBuildInspector.IsInActiveRun())
            {
                ig.DisablePlayingInput();
                _inputLocked = true;
            }
        }

        private void TryRestorePlayingInput()
        {
            if (!_inputLocked) return;
            _inputLocked = false;
            InGameUIManager ig = InGameUIManager.softInstance;
            if (ig != null) ig.EnablePlayingInput();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Close();
            if (_canvasObj != null)
            {
                UnityEngine.Object.Destroy(_canvasObj);
                _canvasObj = null;
            }
        }
    }
}
