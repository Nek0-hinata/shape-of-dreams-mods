using System;
using Mirror;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Procedural zero-AssetBundle UI host with dual canvases:
    /// - Low-order HUD canvas (below Pause Menu / native tooltips)
    /// - High-order Workbench modal canvas (31000)
    /// </summary>
    internal sealed class ModUi : IDisposable
    {
        private const float ClockRefreshInterval = 0.25f;
        private const int HudBaseSortingOrder = 10;
        private const int HudPreviewSortingOrder = 31005;
        private const int WindowSortingOrder = 31000;

        private readonly ShapeOfDreamsSkillControl _mod;
        private Canvas _hudCanvas;
        private Canvas _windowCanvas;
        private PinnedCombatHud _hud;
        private CombatInsightWindow _window;
        private PauseMenuIntegration _pauseMenu;
        private BackHandler _backHandler;

        private string _lastLanguage;
        private long _lastRenderedRevision = -1;
        private float _nextClockRefresh;
        private bool _cursorCaptured;
        private bool _cursorVisibleBefore;
        private CursorLockMode _cursorLockBefore;
        private bool _disposed;

        public bool IsCapturingHotkey
        {
            get { return _window != null && _window.IsCapturingHotkey; }
        }

        public ModUi(ShapeOfDreamsSkillControl mod)
        {
            _mod = mod;
            _lastLanguage = Loc.CurrentLanguage();
        }

        public bool Initialize()
        {
            try
            {
                _hudCanvas = UiFactory.CreateCanvas(_mod.transform, "ShapeOfDreamsSkillControl.HudCanvas", HudBaseSortingOrder);
                _windowCanvas = UiFactory.CreateCanvas(_mod.transform, "ShapeOfDreamsSkillControl.WindowCanvas", WindowSortingOrder);
                RectTransform hudCanvasRect = _hudCanvas.GetComponent<RectTransform>();
                RectTransform winCanvasRect = _windowCanvas.GetComponent<RectTransform>();

                _hud = new PinnedCombatHud(
                    _mod,
                    _hudCanvas.transform,
                    hudCanvasRect,
                    delegate { _window.ShowDamagePage(); },
                    delegate(string slotRowKey, string playerKey) { _window.ShowSlotDetail(slotRowKey, playerKey); });
                _window = new CombatInsightWindow(_mod, _windowCanvas.transform, winCanvasRect);
                _window.VisibilityChanged = OnWindowVisibilityChanged;
                _pauseMenu = new PauseMenuIntegration(delegate { _window.ShowDamagePage(); });
                _pauseMenu.Initialize();
                _mod.SetStatus(Loc.T("已加载程序化战斗界面（零资源包依赖）。", "Procedural combat UI ready (zero AssetBundle)."));
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError("[ShapeOfDreamsSkillControl] Procedural UI init failed: " + ex);
                Dispose();
                return false;
            }
        }

        public void ToggleWindow()
        {
            if (_window != null) _window.Toggle();
        }

        public void NotifyConfigChanged()
        {
            if (_disposed) return;
            if (_hud != null)
            {
                _hud.MarkLayoutDirty();
                _hud.RefreshButtons();
            }
            if (_window != null) _window.MarkVisualDirty();
        }

        public void NotifyStatusChanged()
        {
            if (!_disposed && _window != null && _window.IsVisible)
            {
                _window.UpdateStatusText();
            }
        }

        public void ForceLocalizationRefresh()
        {
            if (_disposed || _hudCanvas == null || _windowCanvas == null || _hud == null || _window == null) return;
            _lastLanguage = Loc.CurrentLanguage();
            UiIconCache.Clear();
            // Clear stale pre-switch status banner (e.g. previous-language reset notice).
            _mod.SetStatus(string.Empty);
            UiFactory.RefreshFonts(_hudCanvas.gameObject);
            UiFactory.RefreshFonts(_windowCanvas.gameObject);
            _hud.RefreshLocalization();
            _window.RefreshLocalization();
            if (_pauseMenu != null) _pauseMenu.RefreshLocalization();
            _lastRenderedRevision = -1;
        }

        public void Update()
        {
            Update(false);
        }

        public void Update(bool anyInCombat)
        {
            if (_disposed || _hudCanvas == null || _windowCanvas == null || _hud == null || _window == null) return;

            string lang = Loc.CurrentLanguage();
            if (!string.Equals(lang, _lastLanguage, StringComparison.OrdinalIgnoreCase))
            {
                ForceLocalizationRefresh();
            }

            if (_pauseMenu != null) _pauseMenu.Update();

            if (_window.IsVisible)
            {
                _window.PollHotkeyCapture();
                _window.ApplyVisualSettingsIfNeeded();
            }

            bool inGame = (NetworkClient.active || NetworkServer.active) && GameManager.softInstance != null;
            bool previewHud = _window.IsVisible && _window.IsLiveHudPreviewActive && _mod.Config.ShowPinnedPanel;
            bool showHud = previewHud || (inGame && _mod.Config.EnableCombatInsight && _mod.Config.ShowPinnedPanel && !_window.IsVisible);

            int desiredHudOrder = previewHud ? HudPreviewSortingOrder : HudBaseSortingOrder;
            if (_hudCanvas.sortingOrder != desiredHudOrder)
            {
                _hudCanvas.sortingOrder = desiredHudOrder;
            }

            _hud.SetVisible(showHud);
            if (showHud)
            {
                _hud.ApplyLayoutIfNeeded();
                _hud.UpdateFade(anyInCombat, previewHud);
            }

            long rev = _mod.Combat.Revision;
            bool revChanged = rev != _lastRenderedRevision;
            bool timeDue = Time.unscaledTime >= _nextClockRefresh;
            if (!revChanged && !timeDue) return;

            bool isPaused = Time.timeScale <= 0.001f;
            if (!revChanged && isPaused && !previewHud)
            {
                _nextClockRefresh = Time.unscaledTime + ClockRefreshInterval;
                return;
            }

            _lastRenderedRevision = rev;
            _nextClockRefresh = Time.unscaledTime + ClockRefreshInterval;
            if (showHud) _hud.RefreshData(revChanged);
            if (_window.IsVisible) _window.RefreshDynamicData(revChanged);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_window != null && _window.IsVisible) _window.SetVisible(false);
            if (_pauseMenu != null) { _pauseMenu.Dispose(); _pauseMenu = null; }
            if (_backHandler != null) { _backHandler.Remove(); _backHandler = null; }
            if (_hudCanvas != null) { UObject.Destroy(_hudCanvas.gameObject); _hudCanvas = null; }
            if (_windowCanvas != null) { UObject.Destroy(_windowCanvas.gameObject); _windowCanvas = null; }
            _hud = null;
            _window = null;
            UiIconCache.Clear();
            UiFactory.DisposeSprites();
        }

        private void OnWindowVisibilityChanged(bool visible)
        {
            if (visible)
            {
                if (!_cursorCaptured)
                {
                    _cursorVisibleBefore = Cursor.visible;
                    _cursorLockBefore = Cursor.lockState;
                    _cursorCaptured = true;
                }
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
                GlobalUIManager mgr = GlobalUIManager.softInstance;
                if (_backHandler == null && mgr != null)
                {
                    _backHandler = mgr.AddBackHandler(_mod, int.MaxValue - 2, delegate
                    {
                        if (_window == null) return false;
                        if (_window.IsCapturingHotkey)
                        {
                            _window.CancelHotkeyCapture();
                            return true;
                        }
                        if (_window.LastHotkeyCancelFrame == Time.frameCount)
                        {
                            return true;
                        }
                        if (_window.ClosePopupIfOpen())
                        {
                            return true;
                        }
                        _window.SetVisible(false);
                        return true;
                    });
                }
                return;
            }

            if (_backHandler != null) { _backHandler.Remove(); _backHandler = null; }
            if (_pauseMenu != null) _pauseMenu.NotifyWindowClosed();

            if (_cursorCaptured)
            {
                _cursorCaptured = false;
                bool otherMenuShowing = IsAnotherGameMenuShowing();
                if (otherMenuShowing)
                {
                    Cursor.visible = true;
                    Cursor.lockState = CursorLockMode.None;
                }
                else
                {
                    Cursor.visible = _cursorVisibleBefore;
                    Cursor.lockState = _cursorLockBefore;
                }
            }
        }

        private static bool IsAnotherGameMenuShowing()
        {
            try
            {
                GlobalUIManager mgr = GlobalUIManager.softInstance;
                if (mgr != null && mgr.currentMenuView != null && mgr.currentMenuView.IsShowing())
                {
                    return true;
                }
            }
            catch
            {
            }
            return false;
        }
    }
}
