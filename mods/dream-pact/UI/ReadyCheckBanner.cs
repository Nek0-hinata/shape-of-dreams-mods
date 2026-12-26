using System;
using System.Globalization;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsDreamPact.Core;
using ShapeOfDreamsDreamPact.Escort;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamPact.UI
{
    /// <summary>
    /// Compact non-blocking Boss Ready Check / !jonas Vote banner for modded peers.
    /// Zero AssetBundles; unmodded teammates still participate seamlessly via native chat (1/0).
    /// </summary>
    internal sealed class ReadyCheckBanner : IDisposable
    {
        private readonly BossReadyCheckService _bossReady;
        private Canvas _canvas;
        private GameObject _panel;
        private TextMeshProUGUI _titleText;
        private TextMeshProUGUI _countText;
        private TextMeshProUGUI _readyBtnText;
        private TextMeshProUGUI _waitBtnText;
        private TextMeshProUGUI _forceBtnText;
        private Button _forceButton;
        private Image _progressFill;

        public ReadyCheckBanner(BossReadyCheckService bossReady)
        {
            _bossReady = bossReady;
        }

        public void Initialize()
        {
            _canvas = PactUiPrimitives.CreateOverlayCanvas("DreamPact_ReadyBannerCanvas", 30920);

            Image bg = PactUiPrimitives.CreatePanel(_canvas.transform, "ReadyBanner", PactTheme.Surface);
            _panel = bg.gameObject;
            RectTransform rt = bg.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -64f);
            rt.sizeDelta = new Vector2(470f, 88f);

            _titleText = PactUiPrimitives.CreateText(_panel.transform, "Title", "", 17f, PactTheme.Gold, TextAlignmentOptions.MidlineLeft);
            _titleText.rectTransform.anchorMin = new Vector2(0f, 0.55f);
            _titleText.rectTransform.anchorMax = new Vector2(0.72f, 0.94f);
            _titleText.rectTransform.offsetMin = new Vector2(14f, 0f);
            _titleText.rectTransform.offsetMax = new Vector2(0f, 0f);

            _countText = PactUiPrimitives.CreateText(_panel.transform, "Count", "", 15f, PactTheme.Accent, TextAlignmentOptions.MidlineRight);
            _countText.rectTransform.anchorMin = new Vector2(0.72f, 0.55f);
            _countText.rectTransform.anchorMax = new Vector2(1f, 0.94f);
            _countText.rectTransform.offsetMin = Vector2.zero;
            _countText.rectTransform.offsetMax = new Vector2(-14f, 0f);

            Image track = PactUiPrimitives.CreatePanel(_panel.transform, "Track", PactTheme.BarTrack);
            track.rectTransform.anchorMin = new Vector2(0f, 0.45f);
            track.rectTransform.anchorMax = new Vector2(1f, 0.53f);
            track.rectTransform.offsetMin = new Vector2(14f, 0f);
            track.rectTransform.offsetMax = new Vector2(-14f, 0f);

            _progressFill = PactUiPrimitives.CreatePanel(track.transform, "Fill", PactTheme.Accent);
            _progressFill.rectTransform.anchorMin = Vector2.zero;
            _progressFill.rectTransform.anchorMax = Vector2.one;
            _progressFill.rectTransform.offsetMin = Vector2.zero;
            _progressFill.rectTransform.offsetMax = Vector2.zero;

            Button readyBtn = PactUiPrimitives.CreateButton(_panel.transform, "ReadyBtn", Loc.T("准备就绪 (1)", "Ready (1)"),
                new Color(0.14f, 0.46f, 0.28f, 1f), 14f, delegate { _bossReady.SubmitLocalVote(ReadyVoteChoice.Ready); }, out _readyBtnText);
            RectTransform rRt = readyBtn.GetComponent<RectTransform>();
            rRt.anchorMin = new Vector2(0f, 0.08f);
            rRt.anchorMax = new Vector2(0.35f, 0.40f);
            rRt.offsetMin = new Vector2(14f, 0f);
            rRt.offsetMax = new Vector2(-4f, 0f);

            Button waitBtn = PactUiPrimitives.CreateButton(_panel.transform, "WaitBtn", Loc.T("稍等一下 (0)", "Wait (0)"),
                new Color(0.46f, 0.22f, 0.14f, 1f), 14f, delegate { _bossReady.SubmitLocalVote(ReadyVoteChoice.Wait); }, out _waitBtnText);
            RectTransform wRt = waitBtn.GetComponent<RectTransform>();
            wRt.anchorMin = new Vector2(0.35f, 0.08f);
            wRt.anchorMax = new Vector2(0.68f, 0.40f);
            wRt.offsetMin = new Vector2(4f, 0f);
            wRt.offsetMax = new Vector2(-4f, 0f);

            _forceButton = PactUiPrimitives.CreateButton(_panel.transform, "ForceBtn", Loc.T("房主立即出发", "Force Go"),
                PactTheme.SurfaceRaised, 13f, delegate { _bossReady.HostForceProceed(); }, out _forceBtnText);
            RectTransform fRt = _forceButton.GetComponent<RectTransform>();
            fRt.anchorMin = new Vector2(0.68f, 0.08f);
            fRt.anchorMax = new Vector2(1f, 0.40f);
            fRt.offsetMin = new Vector2(4f, 0f);
            fRt.offsetMax = new Vector2(-14f, 0f);

            _panel.SetActive(false);
        }

        public void Update()
        {
            if (_panel == null || _bossReady == null) return;
            ReadyCheckSession s = _bossReady.Session;
            bool active = s != null && s.IsActive;
            if (_panel.activeSelf != active)
            {
                _panel.SetActive(active);
            }
            if (!active) return;

            _titleText.text = string.Format(
                Loc.T("准备确认：{0}", "Ready Check: {0}"),
                s.Label);
            _countText.text = string.Format(
                CultureInfo.InvariantCulture,
                "{0}/{1}  ({2:0}s)",
                s.ReadyCount,
                s.RequiredVotes,
                Math.Ceiling(s.RemainingSeconds));

            float frac = s.TotalSeconds > 0.01 ? Mathf.Clamp01((float)(s.RemainingSeconds / s.TotalSeconds)) : 0f;
            _progressFill.rectTransform.anchorMax = new Vector2(frac, 1f);

            if (_forceButton != null)
            {
                _forceButton.gameObject.SetActive(NetworkServer.active);
            }
        }

        public void RefreshLocalization()
        {
            if (_readyBtnText != null) _readyBtnText.text = Loc.T("准备就绪 (1)", "Ready (1)");
            if (_waitBtnText != null) _waitBtnText.text = Loc.T("稍等一下 (0)", "Wait (0)");
            if (_forceBtnText != null) _forceBtnText.text = Loc.T("房主立即出发", "Force Go");
        }

        public void Dispose()
        {
            if (_canvas != null)
            {
                UObject.Destroy(_canvas.gameObject);
                _canvas = null;
            }
            _panel = null;
        }
    }
}
