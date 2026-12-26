using System;
using Mirror;
using UnityEngine;
using ShapeOfDreamsDreamSight.Core;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamSight.UI
{
    /// <summary>
    /// Multi-canvas zero-AssetBundle UI coordinator for DreamSight:
    /// - OverlayCanvas (sortingOrder = 15, non-raycast): Crisis HUD + OSP Ring + Offscreen Pillar Pointers + Mini FPS Pill
    /// - CursorCanvas (sortingOrder = 30950, non-raycast): High-contrast procedural SDF Combat Cursor Halo
    /// - WindowCanvas (sortingOrder = 31000, interactive): 4-Tab DreamSight Workbench with GlobalUIManager.AddBackHandler Esc stacking
    /// </summary>
    internal sealed class DreamSightUi : IDisposable
    {
        private const int OverlaySortingOrder = 15;
        private const int CursorSortingOrder = 30950;
        private const int WindowSortingOrder = 31000;

        private readonly ShapeOfDreamsDreamSight _mod;
        private Canvas _overlayCanvas;
        private Canvas _cursorCanvas;
        private Canvas _windowCanvas;

        private CrisisHudOverlay _crisisHud;
        private OffscreenThreatOverlay _offscreenOverlay;
        private CombatCursorOverlay _cursorOverlay;
        private DreamSightWindow _window;
        private MenuIntegration _menuIntegration;
        private BackHandler _backHandler;

        private string _lastLanguage;
        private bool _cursorCaptured;
        private bool _prevCursorVisible;
        private CursorLockMode _prevCursorLock;
        private bool _disposed;

        public bool IsWindowVisible
        {
            get { return _window != null && _window.IsVisible; }
        }

        public DreamSightUi(ShapeOfDreamsDreamSight mod)
        {
            _mod = mod;
            _lastLanguage = Loc.CurrentLanguage();
        }

        public bool Initialize()
        {
            try
            {
                _overlayCanvas = UiPrimitives.CreateOverlayCanvas(_mod.transform, "DreamSight.OverlayCanvas", OverlaySortingOrder, false);
                _cursorCanvas = UiPrimitives.CreateOverlayCanvas(_mod.transform, "DreamSight.CursorCanvas", CursorSortingOrder, false);
                _windowCanvas = UiPrimitives.CreateOverlayCanvas(_mod.transform, "DreamSight.WindowCanvas", WindowSortingOrder, true);

                RectTransform overlayRect = _overlayCanvas.GetComponent<RectTransform>();
                RectTransform cursorRect = _cursorCanvas.GetComponent<RectTransform>();

                _crisisHud = new CrisisHudOverlay(_overlayCanvas.transform);
                _offscreenOverlay = new OffscreenThreatOverlay(_overlayCanvas.transform, overlayRect);
                _cursorOverlay = new CombatCursorOverlay(_cursorCanvas.transform, cursorRect);
                _window = new DreamSightWindow(_mod, _windowCanvas.transform);
                _window.VisibilityChanged = OnWindowVisibilityChanged;

                _menuIntegration = new MenuIntegration(delegate
                {
                    if (_window != null) _window.Show();
                });
                _menuIntegration.Initialize();
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError("[ShapeOfDreamsDreamSight] UI initialization failed: " + ex);
                Dispose();
                return false;
            }
        }

        public void ToggleWindow()
        {
            if (_window != null) _window.Toggle();
        }

        public void ShowToast(string message, float durationSeconds)
        {
            if (_crisisHud != null) _crisisHud.ShowToast(message, durationSeconds);
        }

        public void NotifyStatusChanged()
        {
            if (_window != null && _window.IsVisible)
            {
                _window.UpdateStatusText();
            }
        }

        public void ForceLocalizationRefresh()
        {
            if (_disposed) return;
            _lastLanguage = Loc.CurrentLanguage();
            if (_overlayCanvas != null) UiPrimitives.RefreshFonts(_overlayCanvas.gameObject);
            if (_windowCanvas != null) UiPrimitives.RefreshFonts(_windowCanvas.gameObject);
            if (_window != null) _window.RefreshLocalization();
            if (_menuIntegration != null) _menuIntegration.RefreshLocalization();
        }

        public void Update()
        {
            if (_disposed) return;

            string lang = Loc.CurrentLanguage();
            if (!string.Equals(lang, _lastLanguage, StringComparison.OrdinalIgnoreCase))
            {
                ForceLocalizationRefresh();
            }

            if (_menuIntegration != null) _menuIntegration.Update();

            bool inGame = (NetworkClient.active || NetworkServer.active) && NetworkedManagerBase<GameManager>.softInstance != null;
            bool livePreview = _window != null && _window.IsLiveHudPreviewActive;

            if (_crisisHud != null)
            {
                _crisisHud.Refresh(_mod.Config, _mod.CrisisMonitor, _mod.Perf, _mod.DamageNumbers, inGame, livePreview);
            }
            if (_offscreenOverlay != null)
            {
                _offscreenOverlay.Refresh(_mod.Config, _mod.CrisisMonitor, inGame);
            }
            if (_window != null && _window.IsVisible)
            {
                _window.UpdateLiveDiagnostics();
            }
        }

        public void LateUpdate()
        {
            if (_disposed) return;
            if (_cursorOverlay != null)
            {
                _cursorOverlay.LateUpdate(_mod.Config, _mod.CrisisMonitor, IsWindowVisible);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            RemoveBackHandler();
            RestoreCursorIfCaptured();

            if (_menuIntegration != null) { _menuIntegration.Dispose(); _menuIntegration = null; }
            if (_window != null) { _window.Dispose(); _window = null; }
            if (_cursorOverlay != null) { _cursorOverlay.Dispose(); _cursorOverlay = null; }
            if (_offscreenOverlay != null) { _offscreenOverlay.Dispose(); _offscreenOverlay = null; }
            if (_crisisHud != null) { _crisisHud.Dispose(); _crisisHud = null; }

            if (_windowCanvas != null) { UObject.Destroy(_windowCanvas.gameObject); _windowCanvas = null; }
            if (_cursorCanvas != null) { UObject.Destroy(_cursorCanvas.gameObject); _cursorCanvas = null; }
            if (_overlayCanvas != null) { UObject.Destroy(_overlayCanvas.gameObject); _overlayCanvas = null; }

            UiPrimitives.DisposeSprites();
        }

        private void OnWindowVisibilityChanged(bool visible)
        {
            if (visible)
            {
                CaptureCursorForModal();
                InstallBackHandler();
            }
            else
            {
                RemoveBackHandler();
                RestoreCursorIfCaptured();
                if (_menuIntegration != null) _menuIntegration.NotifyWindowClosed();
            }
        }

        private void CaptureCursorForModal()
        {
            if (!_cursorCaptured)
            {
                _prevCursorVisible = Cursor.visible;
                _prevCursorLock = Cursor.lockState;
                _cursorCaptured = true;
            }
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }

        private void RestoreCursorIfCaptured()
        {
            if (!_cursorCaptured) return;
            _cursorCaptured = false;
            Cursor.visible = _prevCursorVisible;
            Cursor.lockState = _prevCursorLock;
        }

        private void InstallBackHandler()
        {
            RemoveBackHandler();
            try
            {
                GlobalUIManager gui = ManagerBase<GlobalUIManager>.softInstance;
                if (gui != null)
                {
                    _backHandler = gui.AddBackHandler(_mod, 3200, delegate
                    {
                        if (_window != null && _window.IsVisible)
                        {
                            _window.Hide();
                            return true;
                        }
                        return false;
                    });
                }
            }
            catch
            {
            }
        }

        private void RemoveBackHandler()
        {
            if (_backHandler == null) return;
            try
            {
                GlobalUIManager gui = ManagerBase<GlobalUIManager>.softInstance;
                if (gui != null) gui.RemoveBackHandler(_backHandler);
            }
            catch { }
            _backHandler = null;
        }
    }
}
