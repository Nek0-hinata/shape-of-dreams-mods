using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsDreamSight.Core;
using ShapeOfDreamsDreamSight.Crisis;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamSight.UI
{
    /// <summary>
    /// Procedural SDF screen-edge chevron pointers for off-screen Boss Immunity Pillars,
    /// Sanctification invulnerability-tether casters, and high-danger Mirage Skin elites.
    /// </summary>
    internal sealed class OffscreenThreatOverlay : IDisposable
    {
        private sealed class PointerWidget
        {
            public GameObject Root;
            public RectTransform Rect;
            public RectTransform ArrowRect;
            public Image ArrowImage;
            public TextMeshProUGUI Label;
        }

        private const int MaxPointerPool = 10;

        private readonly RectTransform _canvasRect;
        private readonly GameObject _root;
        private readonly List<PointerWidget> _pool = new List<PointerWidget>();
        private bool _disposed;

        public OffscreenThreatOverlay(Transform canvasParent, RectTransform canvasRect)
        {
            _canvasRect = canvasRect;
            _root = new GameObject("DreamSight_OffscreenPointers");
            _root.transform.SetParent(canvasParent, false);
            RectTransform rt = _root.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            for (int i = 0; i < MaxPointerPool; i++)
            {
                _pool.Add(CreateWidget(_root.transform, i));
            }
        }

        public void Refresh(DreamSightConfig cfg, CrisisMonitorService crisis, bool inGame)
        {
            if (_disposed || _root == null) return;
            bool enabled = inGame && cfg != null && cfg.EnableCrisisHud &&
                           (cfg.ShowOffscreenPillarPointers || cfg.ShowOffscreenMiragePointers);
            if (!enabled || crisis == null || crisis.ActivePointers.Count == 0)
            {
                HideAll();
                return;
            }

            IList<OffscreenPointerResult> list = crisis.ActivePointers;
            int count = Math.Min(list.Count, Math.Min(MaxPointerPool, cfg.MaxOffscreenPointers));
            float pulse = 0.80f + 0.20f * Mathf.Sin(Time.unscaledTime * 7f);

            for (int i = 0; i < _pool.Count; i++)
            {
                PointerWidget w = _pool[i];
                if (i >= count)
                {
                    if (w.Root.activeSelf) w.Root.SetActive(false);
                    continue;
                }

                OffscreenPointerResult p = list[i];
                if (!w.Root.activeSelf) w.Root.SetActive(true);

                Vector2 localPos;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, new Vector2(p.ScreenX, p.ScreenY), null, out localPos))
                {
                    w.Rect.anchoredPosition = localPos;
                }

                w.ArrowRect.localEulerAngles = new Vector3(0f, 0f, p.AngleDegrees);
                Color c = ResolvePointerColor(p.Kind);
                if (p.Kind == ThreatPointerKind.BossImmunityPillar) c.a = pulse;
                w.ArrowImage.color = c;
                w.Label.color = c;
                w.Label.text = string.Format(CultureInfo.InvariantCulture, "{0} {1}m", p.Label, (int)Math.Round(p.DistanceMeters));
            }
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
            _pool.Clear();
        }

        private void HideAll()
        {
            for (int i = 0; i < _pool.Count; i++)
            {
                if (_pool[i].Root.activeSelf) _pool[i].Root.SetActive(false);
            }
        }

        private static Color ResolvePointerColor(ThreatPointerKind kind)
        {
            if (kind == ThreatPointerKind.BossImmunityPillar) return UiTheme.AccentGold;
            if (kind == ThreatPointerKind.SanctificationTether) return UiTheme.AccentCyan;
            return UiTheme.AccentViolet;
        }

        private static PointerWidget CreateWidget(Transform parent, int index)
        {
            GameObject go = new GameObject("OffscreenPtr_" + index);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(80f, 52f);

            GameObject arrowGo = new GameObject("Chevron");
            arrowGo.transform.SetParent(go.transform, false);
            RectTransform art = arrowGo.AddComponent<RectTransform>();
            art.anchorMin = new Vector2(0.5f, 0.5f);
            art.anchorMax = new Vector2(0.5f, 0.5f);
            art.anchoredPosition = new Vector2(0f, 8f);
            art.sizeDelta = new Vector2(34f, 34f);
            Image aImg = arrowGo.AddComponent<Image>();
            aImg.sprite = UiPrimitives.ChevronSprite;
            aImg.raycastTarget = false;

            TextMeshProUGUI lbl = UiPrimitives.CreateText(go.transform, "DistLabel", "", 12f, UiTheme.AccentGold, TextAlignmentOptions.Center, true);
            lbl.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            lbl.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            lbl.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            lbl.rectTransform.anchoredPosition = new Vector2(0f, 6f);
            lbl.rectTransform.sizeDelta = new Vector2(120f, 18f);

            go.SetActive(false);

            PointerWidget w = new PointerWidget();
            w.Root = go;
            w.Rect = rt;
            w.ArrowRect = art;
            w.ArrowImage = aImg;
            w.Label = lbl;
            return w;
        }
    }
}
