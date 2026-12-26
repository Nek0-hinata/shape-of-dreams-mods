using System;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsDreamSight.Core;
using ShapeOfDreamsDreamSight.Crisis;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamSight.UI
{
    /// <summary>
    /// High-contrast procedural SDF combat cursor overlay mounted on a top-most non-raycast Canvas (30950).
    /// Renders an outlined halo/crosshair plus a dynamic OSP / Low-HP / Delusional / CC survival status ring,
    /// automatically hiding during pause menus, cutscenes, gamepad mode, or hidden-cursor states.
    /// </summary>
    internal sealed class CombatCursorOverlay : IDisposable
    {
        private readonly RectTransform _canvasRect;
        private readonly GameObject _root;
        private readonly RectTransform _rootRect;
        private readonly Image _cursorImage;
        private readonly Image _statusRingImage;
        private CursorStyle _lastStyle = (CursorStyle)(-1);
        private bool _disposed;

        public CombatCursorOverlay(Transform canvasParent, RectTransform canvasRect)
        {
            _canvasRect = canvasRect;

            _root = new GameObject("DreamSight_CombatCursor");
            _root.transform.SetParent(canvasParent, false);
            _rootRect = _root.AddComponent<RectTransform>();
            _rootRect.anchorMin = new Vector2(0.5f, 0.5f);
            _rootRect.anchorMax = new Vector2(0.5f, 0.5f);
            _rootRect.pivot = new Vector2(0.5f, 0.5f);
            _rootRect.sizeDelta = new Vector2(36f, 36f);

            GameObject ringGo = new GameObject("StatusRing");
            ringGo.transform.SetParent(_root.transform, false);
            RectTransform ringRt = ringGo.AddComponent<RectTransform>();
            ringRt.anchorMin = Vector2.zero;
            ringRt.anchorMax = Vector2.one;
            ringRt.offsetMin = new Vector2(-7f, -7f);
            ringRt.offsetMax = new Vector2(7f, 7f);
            _statusRingImage = ringGo.AddComponent<Image>();
            _statusRingImage.sprite = UiPrimitives.RingSprite;
            _statusRingImage.raycastTarget = false;
            _statusRingImage.color = UiTheme.OspArmed;

            GameObject curGo = new GameObject("Reticle");
            curGo.transform.SetParent(_root.transform, false);
            RectTransform curRt = curGo.AddComponent<RectTransform>();
            curRt.anchorMin = Vector2.zero;
            curRt.anchorMax = Vector2.one;
            curRt.offsetMin = Vector2.zero;
            curRt.offsetMax = Vector2.zero;
            _cursorImage = curGo.AddComponent<Image>();
            _cursorImage.sprite = UiPrimitives.CursorHaloSprite;
            _cursorImage.raycastTarget = false;
            _cursorImage.color = Color.white;

            _root.SetActive(false);
        }

        public void LateUpdate(DreamSightConfig cfg, CrisisMonitorService crisis, bool isWindowOpen)
        {
            if (_disposed || _root == null) return;

            bool shouldShow = ShouldRenderCursor(cfg, isWindowOpen);
            if (_root.activeSelf != shouldShow)
            {
                _root.SetActive(shouldShow);
            }
            if (!shouldShow) return;

            // Zero-lag alignment to current hardware cursor position
            Vector2 localPos;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, Input.mousePosition, null, out localPos))
            {
                _rootRect.anchoredPosition = localPos;
            }

            float size = Mathf.Clamp(cfg.CombatCursorSize, 20f, 72f);
            if (Mathf.Abs(_rootRect.sizeDelta.x - size) > 0.5f)
            {
                _rootRect.sizeDelta = new Vector2(size, size);
            }

            if (_lastStyle != cfg.CombatCursorStyle)
            {
                _lastStyle = cfg.CombatCursorStyle;
                ApplyStyleSprite(_lastStyle);
            }

            Color baseCol = UiTheme.AccentCyan;
            if (_lastStyle == CursorStyle.MinimalDot) baseCol = Color.white;
            baseCol.a = Mathf.Clamp01(cfg.CombatCursorOpacity);
            _cursorImage.color = baseCol;

            UpdateStatusRing(cfg, crisis);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_root != null)
            {
                try { UObject.Destroy(_root); }
                catch { }
            }
        }

        private void ApplyStyleSprite(CursorStyle style)
        {
            if (_cursorImage == null) return;
            if (style == CursorStyle.TacticalCrosshair)
            {
                _cursorImage.sprite = UiPrimitives.CursorCrossSprite;
            }
            else if (style == CursorStyle.CompactRing)
            {
                _cursorImage.sprite = UiPrimitives.RingSprite;
            }
            else if (style == CursorStyle.MinimalDot)
            {
                _cursorImage.sprite = UiPrimitives.CircleSprite;
            }
            else
            {
                _cursorImage.sprite = UiPrimitives.CursorHaloSprite;
            }
        }

        private void UpdateStatusRing(DreamSightConfig cfg, CrisisMonitorService crisis)
        {
            bool showRing = cfg.CombatCursorStatusRing && crisis != null && crisis.HasTrackedHero;
            if (_statusRingImage.gameObject.activeSelf != showRing)
            {
                _statusRingImage.gameObject.SetActive(showRing);
            }
            if (!showRing) return;

            float pulse = 0.72f + 0.28f * Mathf.Sin(Time.unscaledTime * 8f);
            Color ringColor;

            if (crisis.IsDelusionalActive || crisis.IsLowHpActive || crisis.LatestOsp.State == OspState.BlockedByCurse)
            {
                ringColor = UiTheme.AccentCrimson;
                ringColor.a = Mathf.Clamp01(cfg.CombatCursorOpacity * pulse);
            }
            else if (crisis.IsHardCcOrOblivionActive)
            {
                ringColor = UiTheme.AccentViolet;
                ringColor.a = Mathf.Clamp01(cfg.CombatCursorOpacity * pulse);
            }
            else if (crisis.LatestOsp.State == OspState.ActiveGrace)
            {
                ringColor = UiTheme.OspGrace;
                ringColor.a = 1f;
            }
            else if (crisis.LatestOsp.State == OspState.SpentThisRoom)
            {
                ringColor = UiTheme.AccentAmber;
                ringColor.a = Mathf.Clamp01(cfg.CombatCursorOpacity * 0.55f);
            }
            else if (crisis.LatestOsp.State == OspState.Armed)
            {
                ringColor = UiTheme.OspArmed;
                ringColor.a = Mathf.Clamp01(cfg.CombatCursorOpacity * 0.42f);
            }
            else
            {
                ringColor = UiTheme.OspBelow;
                ringColor.a = Mathf.Clamp01(cfg.CombatCursorOpacity * 0.48f);
            }

            _statusRingImage.color = ringColor;
        }

        private static bool ShouldRenderCursor(DreamSightConfig cfg, bool isWindowOpen)
        {
            if (cfg == null || !cfg.EnableCombatCursor) return false;
            if (!Cursor.visible) return false;
            if (isWindowOpen && !cfg.ShowCombatCursorInMenus) return false;

            try
            {
                if (DewInput.currentMode == InputMode.Gamepad) return false;
                if (NetworkedManagerBase<GameManager>.softInstance == null) return false;

                CameraManager cam = ManagerBase<CameraManager>.softInstance;
                if (cam != null && cam.isPlayingCutscene) return false;

                GlobalUIManager gui = ManagerBase<GlobalUIManager>.softInstance;
                if (!cfg.ShowCombatCursorInMenus && gui != null && gui.currentMenuView != null && gui.currentMenuView.IsShowing())
                {
                    return false;
                }
            }
            catch
            {
            }

            return true;
        }
    }
}
