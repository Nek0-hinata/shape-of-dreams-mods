using System;
using Mirror;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Procedural zero-AssetBundle UI host. Never calls AssetBundle.LoadFromFile.
    /// </summary>
    internal sealed class ModUi : IDisposable
    {
        private const float ClockRefreshInterval = 0.25f;

        private readonly ShapeOfDreamsSkillControl _mod;
        private Canvas _canvas;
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
                _canvas = UiFactory.CreateCanvas(_mod.transform, "ShapeOfDreamsSkillControl.Canvas", 31000);
                RectTransform canvasRect = _canvas.GetComponent<RectTransform>();
                _hud = new PinnedCombatHud(_mod, _canvas.transform, canvasRect, delegate { _window.ShowDamagePage(); });
                _window = new CombatInsightWindow(_mod, _canvas.transform, canvasRect);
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

        public void ForceLocalizationRefresh()
        {
            if (_disposed || _canvas == null || _hud == null || _window == null) return;
            _lastLanguage = Loc.CurrentLanguage();
            UiIconCache.Clear();
            UiFactory.RefreshFonts(_canvas.gameObject);
            _hud.RefreshLocalization();
            _window.RefreshLocalization();
            if (_pauseMenu != null) _pauseMenu.RefreshLocalization();
            _lastRenderedRevision = -1;
        }

        public void Update()
        {
            if (_disposed || _canvas == null || _hud == null || _window == null) return;

            string lang = Loc.CurrentLanguage();
            if (!string.Equals(lang, _lastLanguage, StringComparison.OrdinalIgnoreCase))
            {
                ForceLocalizationRefresh();
            }

            if (_pauseMenu != null) _pauseMenu.Update();

            bool inGame = (NetworkClient.active || NetworkServer.active) && GameManager.softInstance != null;
            bool showHud = inGame && _mod.Config.EnableCombatInsight && _mod.Config.ShowPinnedPanel && !_window.IsVisible;
            _hud.SetVisible(showHud);
            if (showHud) _hud.ApplyLayout();
            if (_window.IsVisible) _window.ApplyVisualSettings();

            long rev = _mod.Combat.Revision;
            bool revChanged = rev != _lastRenderedRevision;
            bool timeDue = Time.unscaledTime >= _nextClockRefresh;
            if (!revChanged && !timeDue) return;

            _lastRenderedRevision = rev;
            _nextClockRefresh = Time.unscaledTime + ClockRefreshInterval;
            if (showHud) _hud.RefreshData();
            if (_window.IsVisible) _window.RefreshDynamicData();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_window != null && _window.IsVisible) _window.SetVisible(false);
            if (_pauseMenu != null) { _pauseMenu.Dispose(); _pauseMenu = null; }
            if (_backHandler != null) { _backHandler.Remove(); _backHandler = null; }
            if (_canvas != null) { UObject.Destroy(_canvas.gameObject); _canvas = null; }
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
                        _window.SetVisible(false);
                        return true;
                    });
                }
                return;
            }

            if (_backHandler != null) { _backHandler.Remove(); _backHandler = null; }
            if (_cursorCaptured)
            {
                Cursor.visible = _cursorVisibleBefore;
                Cursor.lockState = _cursorLockBefore;
                _cursorCaptured = false;
            }
            if (_pauseMenu != null) _pauseMenu.NotifyWindowClosed();
        }
    }
}
