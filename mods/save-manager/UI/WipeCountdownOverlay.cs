using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsSaveManager.Core;
using ShapeOfDreamsSaveManager.Recovery;

namespace ShapeOfDreamsSaveManager.UI
{
    internal sealed class WipeCountdownOverlay : IDisposable
    {
        private const float DesignWidth = 780f;
        private const float DesignHeight = 510f;
        private const float PulseDuration = 0.28f;

        private sealed class VoteCardView
        {
            internal GameObject Root;
            internal LayoutElement Layout;
            internal Image Background;
            internal Image Border;
            internal Image GlowLine;
            internal UiHeroAvatar Avatar;
            internal TMP_Text NameText;
            internal UiBadge StatusBadge;
        }

        private readonly ShapeOfDreamsSaveManager _owner;
        private readonly List<VoteCardView> _voteCards = new List<VoteCardView>();

        private GameObject _root;
        private Image _baseScrim;
        private Image _vignetteScrim;
        private RectTransform _panelRect;
        private Image _panelBorder;
        private Image _topBar;
        private Image _topGlow;
        private Image _emblemIcon;
        private TMP_Text _titleText;
        private UiBadge _previewBadge;
        private UiButton _muteBtn;
        private Image _muteIcon;
        private UiButton _previewCloseBtn;

        private Image _arenaBg;
        private Image _arenaBorder;
        private Image _digitHalo;
        private TMP_Text _subLabel;
        private TMP_Text _digitText;
        private RectTransform _digitRect;
        private RectTransform _progressFillRect;
        private Image _progressFillImg;
        private Image _progressShineImg;
        private Image _targetDotLeft;
        private Image _targetDotRight;
        private TMP_Text _targetText;

        private GameObject _voteSection;
        private TMP_Text _partyHeading;
        private TMP_Text _voteProgressText;
        private Transform _cardsRow;

        private GameObject _infoNoticeBox;
        private Image _infoNoticeBorder;
        private TMP_Text _infoNoticeText;

        private GameObject _voteActionsRow;
        private UiButton _continueBtn;
        private Image _continueIcon;
        private UiButton _giveUpBtn;

        private GameObject _autoActionsRow;
        private UiButton _rollbackNowBtn;
        private UiButton _cancelAutoBtn;

        private TMP_Text _footerHintText;
        private UiButton _hostForceBtn;

        private BackHandler _backHandler;
        private bool _cursorCaptured;
        private bool _prevCursorVisible;
        private CursorLockMode _prevCursorLock;

        private Vector2 _lastCanvasSize;
        private string _lastLanguage = "";
        private int _lastRenderedStateVersion = -1;
        private int _lastTickSequence = -1;
        private float _pulseElapsed = 1f;
        private bool _wasActive;
        private bool _disposed;

        internal WipeCountdownOverlay(ShapeOfDreamsSaveManager owner)
        {
            _owner = owner;
        }

        internal bool IsVisible
        {
            get { return _root != null && _root.activeInHierarchy; }
        }

        internal GameObject RootGameObject
        {
            get { return _root; }
        }

        internal void RefreshLocalization()
        {
            _lastLanguage = I18n.CurrentLanguage;
            _lastRenderedStateVersion = -1;
            if (IsVisible && _owner.WipeRecovery != null)
            {
                RenderState(_owner.WipeRecovery.GetOverlayState(), true);
            }
        }

        internal void Tick()
        {
            if (_disposed || _owner == null || _owner.WipeRecovery == null) return;

            WipeRecoveryService wipe = _owner.WipeRecovery;
            bool active = wipe.IsOverlayActive;

            if (!active)
            {
                if (_wasActive || IsVisible)
                {
                    Hide();
                }
                _wasActive = false;
                return;
            }

            if (DewGUI.canvasTransform == null) return;

            if (!_wasActive || !IsVisible)
            {
                Show();
                _wasActive = true;
            }

            if (_root == null) return;

            UpdateResponsiveScale(false);

            WipeOverlayState state = wipe.GetOverlayState();

            string lang = I18n.CurrentLanguage;
            bool forceRefresh = !string.Equals(lang, _lastLanguage, StringComparison.Ordinal) ||
                                _lastRenderedStateVersion != wipe.StateVersion;
            if (forceRefresh)
            {
                _lastLanguage = lang;
                _lastRenderedStateVersion = wipe.StateVersion;
            }

            if (state.TickSequence != _lastTickSequence)
            {
                _lastTickSequence = state.TickSequence;
                _pulseElapsed = 0f;
            }

            RenderState(state, forceRefresh);
            UpdateAnimations(state);
            HandleHotkeys(state);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Hide();
            DestroyOverlay();
        }

        private void Show()
        {
            try
            {
                UiTheme.EnsureInitialized();

                if (_root != null && _root.transform.parent != DewGUI.canvasTransform)
                {
                    DestroyOverlay();
                }

                if (_root == null)
                {
                    BuildOverlay();
                }
                else
                {
                    _root.SetActive(true);
                }

                _root.transform.SetAsLastSibling();
                UpdateResponsiveScale(true);

                bool windowVisible = _owner.Window != null && _owner.Window.IsVisible;
                if (!_cursorCaptured && !windowVisible)
                {
                    _prevCursorVisible = Cursor.visible;
                    _prevCursorLock = Cursor.lockState;
                    _cursorCaptured = true;
                    Cursor.visible = true;
                    Cursor.lockState = CursorLockMode.None;
                }

                GlobalUIManager mgr = GlobalUIManager.softInstance;
                if (mgr != null)
                {
                    if (_backHandler != null) _backHandler.Remove();
                    _backHandler = mgr.AddBackHandler(_owner, int.MaxValue, OnBackPressed);
                }

                _lastRenderedStateVersion = -1;
                _lastTickSequence = -1;
                _pulseElapsed = 0f;
            }
            catch (Exception ex)
            {
                Hide();
                DestroyOverlay();
                Debug.LogWarning("[Dreamtrace] Could not show wipe countdown overlay: " + ex);
            }
        }

        private void Hide()
        {
            if (_backHandler != null)
            {
                _backHandler.Remove();
                _backHandler = null;
            }
            if (_root != null && _root.activeSelf)
            {
                _root.SetActive(false);
            }
            if (_cursorCaptured)
            {
                Cursor.visible = _prevCursorVisible;
                Cursor.lockState = _prevCursorLock;
                _cursorCaptured = false;
            }
            _lastRenderedStateVersion = -1;
            _lastTickSequence = -1;
        }

        private void DestroyOverlay()
        {
            _voteCards.Clear();
            _lastCanvasSize = Vector2.zero;
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
                _root = null;
            }
            _baseScrim = null;
            _vignetteScrim = null;
            _panelRect = null;
            _panelBorder = null;
            _topBar = null;
            _topGlow = null;
            _emblemIcon = null;
            _titleText = null;
            _previewBadge = null;
            _muteBtn = null;
            _muteIcon = null;
            _previewCloseBtn = null;
            _arenaBg = null;
            _arenaBorder = null;
            _digitHalo = null;
            _subLabel = null;
            _digitText = null;
            _digitRect = null;
            _progressFillRect = null;
            _progressFillImg = null;
            _progressShineImg = null;
            _targetDotLeft = null;
            _targetDotRight = null;
            _targetText = null;
            _voteSection = null;
            _partyHeading = null;
            _voteProgressText = null;
            _cardsRow = null;
            _infoNoticeBox = null;
            _infoNoticeBorder = null;
            _infoNoticeText = null;
            _voteActionsRow = null;
            _continueBtn = null;
            _continueIcon = null;
            _giveUpBtn = null;
            _autoActionsRow = null;
            _rollbackNowBtn = null;
            _cancelAutoBtn = null;
            _footerHintText = null;
            _hostForceBtn = null;
        }

        private bool OnBackPressed()
        {
            if (_owner == null || _owner.WipeRecovery == null || !_owner.WipeRecovery.IsOverlayActive)
            {
                return false;
            }

            WipeOverlayState state = _owner.WipeRecovery.GetOverlayState();
            if (state.IsPreview)
            {
                _owner.WipeRecovery.StopSettingsPreview();
                return true;
            }

            if (state.Phase == WipeSessionPhase.AutoCountdown && state.CanCancelAuto)
            {
                _owner.WipeRecovery.HostCancelAndEndRun();
                return true;
            }

            // Swallow Escape during live vote countdown so pause menu does not obscure the urgent HUD.
            return true;
        }

        private void HandleHotkeys(WipeOverlayState state)
        {
            if (state == null || !state.IsActive) return;
            if (UiPrimitives.IsAnyInputFocused()) return;

            if (state.Phase == WipeSessionPhase.Voting)
            {
                if (Input.GetKeyDown(KeyCode.R) && state.LocalPlayerChoice != WipeVoteChoice.Continue)
                {
                    _owner.WipeRecovery.CastLocalVote(WipeVoteChoice.Continue);
                }
                else if (Input.GetKeyDown(KeyCode.N) && state.LocalPlayerChoice != WipeVoteChoice.GiveUp)
                {
                    _owner.WipeRecovery.CastLocalVote(WipeVoteChoice.GiveUp);
                }
            }
            else if (state.Phase == WipeSessionPhase.AutoCountdown)
            {
                if (Input.GetKeyDown(KeyCode.R) && state.IsHost)
                {
                    _owner.WipeRecovery.HostForceRestoreNow();
                }
                else if (Input.GetKeyDown(KeyCode.N) && state.CanCancelAuto)
                {
                    _owner.WipeRecovery.HostCancelAndEndRun();
                }
            }
        }

        private void BuildOverlay()
        {
            // Soft atmospheric scrim keeping the fallen battlefield visible behind
            _baseScrim = UiPrimitives.CreatePanel(
                DewGUI.canvasTransform,
                "WipeCountdownOverlayRoot",
                UiTheme.Hex(0x050816, 0.44f),
                null,
                true);
            UiPrimitives.Stretch(_baseScrim.rectTransform, 0f);
            _root = _baseScrim.gameObject;

            // Cinema radial vignette layer tinted dynamically by urgency
            _vignetteScrim = UiPrimitives.CreatePanel(
                _root.transform,
                "AtmosphericVignette",
                UiTheme.Hex(0x060A18, 0.80f),
                UiTheme.RadialVignette,
                false);
            UiPrimitives.Stretch(_vignetteScrim.rectTransform, 0f);

            // Centered CSOL Hero Command Panel
            Image shell = UiPrimitives.CreatePanel(
                _root.transform,
                "WipeHeroPanel",
                UiTheme.Hex(0x0A101E, 0.95f),
                UiTheme.Rounded12,
                true);
            _panelRect = shell.rectTransform;
            _panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            _panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            _panelRect.pivot = new Vector2(0.5f, 0.5f);
            _panelRect.sizeDelta = new Vector2(DesignWidth, 0f);
            _panelRect.anchoredPosition = Vector2.zero;

            ContentSizeFitter panelFitter = shell.gameObject.AddComponent<ContentSizeFitter>();
            panelFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            panelFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            shell.gameObject.AddComponent<RectMask2D>();

            // Soft dynamic top atmospheric sheen
            _topGlow = UiPrimitives.CreatePanel(
                shell.transform,
                "TopSheen",
                UiTheme.WithAlpha(UiTheme.AccentCyan, 0.14f),
                UiTheme.TopGlow,
                false);
            RectTransform glowRt = _topGlow.rectTransform;
            glowRt.anchorMin = new Vector2(0f, 1f);
            glowRt.anchorMax = new Vector2(1f, 1f);
            glowRt.pivot = new Vector2(0.5f, 1f);
            glowRt.offsetMin = new Vector2(0f, -150f);
            glowRt.offsetMax = Vector2.zero;
            LayoutElement glowLe = _topGlow.gameObject.AddComponent<LayoutElement>();
            glowLe.ignoreLayout = true;

            VerticalLayoutGroup mainCol = shell.gameObject.AddComponent<VerticalLayoutGroup>();
            mainCol.padding = new RectOffset(0, 0, 0, 0);
            mainCol.spacing = 0f;
            mainCol.childAlignment = TextAnchor.UpperLeft;
            mainCol.childControlWidth = true;
            mainCol.childControlHeight = true;
            mainCol.childForceExpandWidth = true;
            mainCol.childForceExpandHeight = false;

            BuildHeader(shell.transform);
            UiPrimitives.CreateDivider(shell.transform, "HeaderDiv", 1f);
            BuildBody(shell.transform);
            UiPrimitives.CreateDivider(shell.transform, "FooterDiv", 1f);
            BuildFooter(shell.transform);

            // Dynamic luminous outer border + crisp top accent bar
            _panelBorder = UiPrimitives.AddBorderOverlay(shell.transform, UiTheme.Border12, UiTheme.AccentCyan);
            _topBar = UiPrimitives.CreatePanel(shell.transform, "TopAccentBar", UiTheme.AccentCyan, null, false);
            RectTransform barRt = _topBar.rectTransform;
            barRt.anchorMin = new Vector2(0f, 1f);
            barRt.anchorMax = new Vector2(1f, 1f);
            barRt.pivot = new Vector2(0.5f, 1f);
            barRt.offsetMin = new Vector2(14f, -3f);
            barRt.offsetMax = new Vector2(-14f, 0f);
            LayoutElement barLe = _topBar.gameObject.AddComponent<LayoutElement>();
            barLe.ignoreLayout = true;
        }

        private void BuildHeader(Transform parent)
        {
            Image headerBg = UiPrimitives.CreatePanel(parent, "HeaderBar", UiTheme.Hex(0x0E1629, 0.96f), null, false);
            UiPrimitives.SetLayout(headerBg.gameObject, -1f, -1f, 1f, 60f, 60f, 0f);

            HorizontalLayoutGroup row = headerBg.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(22, 18, 10, 10);
            row.spacing = 12f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;

            _emblemIcon = UiPrimitives.CreatePanel(headerBg.transform, "Emblem", UiTheme.AccentCyan, UiTheme.IconStarDiamond, false);
            _emblemIcon.preserveAspect = true;
            UiPrimitives.SetLayout(_emblemIcon.gameObject, 24f, 24f, 0f, 24f, 24f, 0f);

            _titleText = UiPrimitives.CreateText(
                headerBg.transform,
                "Title",
                "",
                UiTheme.HeadingBoldFont,
                22f,
                UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft,
                false);
            UiPrimitives.SetLayout(_titleText.gameObject, 180f, -1f, 1f, 30f, 30f, 0f);

            _previewBadge = UiPrimitives.CreateBadge(headerBg.transform, "PreviewBadge", 11.5f, 10, 4);
            _previewBadge.SetVisible(false);

            // Quick Music Mute Toggle Button
            _muteBtn = UiPrimitives.CreateFittedButton(
                headerBg.transform,
                "Btn_WipeMute",
                null,
                null,
                UiButtonStyle.Secondary,
                34f,
                13f,
                12,
                delegate
                {
                    if (_owner != null && _owner.WipeRecovery != null)
                    {
                        _owner.WipeRecovery.ToggleOverlayMusicMute();
                    }
                });
            _muteIcon = UiPrimitives.CreatePanel(_muteBtn.Root.transform, "AudioIcon", UiTheme.TextPrimary, UiTheme.IconAudioOn, false);
            _muteIcon.preserveAspect = true;
            _muteIcon.transform.SetAsFirstSibling();
            UiPrimitives.SetLayout(_muteIcon.gameObject, 16f, 16f, 0f, 16f, 16f, 0f);

            // Preview Close Button (only shown in preview mode)
            _previewCloseBtn = UiPrimitives.CreateFittedButton(
                headerBg.transform,
                "Btn_WipePreviewClose",
                null,
                null,
                UiButtonStyle.Ghost,
                34f,
                13f,
                12,
                delegate
                {
                    if (_owner != null && _owner.WipeRecovery != null)
                    {
                        _owner.WipeRecovery.StopSettingsPreview();
                    }
                });
            _previewCloseBtn.SetVisible(false);
        }

        private void BuildBody(Transform parent)
        {
            VerticalLayoutGroup body = UiPrimitives.CreateColumn(parent, "OverlayBody", 14f);
            body.padding = new RectOffset(24, 24, 18, 18);

            BuildCountdownArena(body.transform);
            BuildVoteSection(body.transform);
            BuildInfoNotice(body.transform);
            BuildActionBars(body.transform);
        }

        private void BuildCountdownArena(Transform parent)
        {
            _arenaBg = UiPrimitives.CreatePanel(parent, "CountdownArena", UiTheme.Hex(0x070B16, 0.94f), UiTheme.Rounded12, false);
            _arenaBorder = UiPrimitives.AddBorderOverlay(_arenaBg.transform, UiTheme.Border12, UiTheme.WithAlpha(UiTheme.AccentCyan, 0.45f));

            VerticalLayoutGroup col = _arenaBg.gameObject.AddComponent<VerticalLayoutGroup>();
            col.padding = new RectOffset(22, 22, 14, 16);
            col.spacing = 10f;
            col.childAlignment = TextAnchor.UpperCenter;
            col.childControlWidth = true;
            col.childControlHeight = true;
            col.childForceExpandWidth = true;
            col.childForceExpandHeight = false;

            _subLabel = UiPrimitives.CreateText(
                _arenaBg.transform,
                "CountdownSubtitle",
                "",
                UiTheme.HeadingFont,
                12.5f,
                UiTheme.AccentCyan,
                TextAlignmentOptions.Center,
                false);
            _subLabel.fontStyle = FontStyles.Bold;
            UiPrimitives.SetLayout(_subLabel.gameObject, -1f, -1f, 1f, 18f, 18f, 0f);

            // Centerpiece 76pt Countdown Digit inside a clean halo stage
            RectTransform digitStage = UiPrimitives.CreateRect(_arenaBg.transform, "DigitStage");
            UiPrimitives.SetLayout(digitStage.gameObject, -1f, -1f, 1f, 94f, 94f, 0f);

            _digitHalo = UiPrimitives.CreatePanel(digitStage, "DigitHalo", UiTheme.WithAlpha(UiTheme.AccentCyan, 0.14f), UiTheme.Circle, false);
            RectTransform haloRt = _digitHalo.rectTransform;
            haloRt.anchorMin = new Vector2(0.5f, 0.5f);
            haloRt.anchorMax = new Vector2(0.5f, 0.5f);
            haloRt.pivot = new Vector2(0.5f, 0.5f);
            haloRt.sizeDelta = new Vector2(124f, 124f);
            haloRt.anchoredPosition = Vector2.zero;

            TextMeshProUGUI digitTmp = UiPrimitives.CreateText(
                digitStage,
                "CountdownDigits",
                "10",
                UiTheme.HeadingBoldFont,
                76f,
                UiTheme.TextPrimary,
                TextAlignmentOptions.Center,
                false);
            digitTmp.overflowMode = TextOverflowModes.Overflow;
            _digitText = digitTmp;
            _digitRect = digitTmp.rectTransform;
            UiPrimitives.Stretch(_digitRect, 0f);

            // Thick Glowing Horizontal Progress Bar
            Image track = UiPrimitives.CreatePanel(_arenaBg.transform, "CountdownProgressTrack", UiTheme.Hex(0x111A2E, 1f), UiTheme.Pill, false);
            UiPrimitives.AddBorderOverlay(track.transform, UiTheme.PillBorder, UiTheme.Hex(0x283C63, 0.9f));
            UiPrimitives.SetLayout(track.gameObject, -1f, -1f, 1f, 14f, 14f, 0f);
            track.gameObject.AddComponent<RectMask2D>();

            _progressFillImg = UiPrimitives.CreatePanel(track.transform, "ProgressFill", UiTheme.AccentCyan, UiTheme.Pill, false);
            _progressFillRect = _progressFillImg.rectTransform;
            _progressFillRect.anchorMin = new Vector2(0f, 0f);
            _progressFillRect.anchorMax = new Vector2(1f, 1f);
            _progressFillRect.pivot = new Vector2(0f, 0.5f);
            _progressFillRect.offsetMin = new Vector2(1f, 1f);
            _progressFillRect.offsetMax = new Vector2(-1f, -1f);

            _progressShineImg = UiPrimitives.CreatePanel(_progressFillImg.transform, "ProgressShine", new Color(1f, 1f, 1f, 0.30f), UiTheme.Pill, false);
            RectTransform shineRt = _progressShineImg.rectTransform;
            shineRt.anchorMin = new Vector2(0f, 0.55f);
            shineRt.anchorMax = new Vector2(1f, 1f);
            shineRt.offsetMin = new Vector2(2f, 0f);
            shineRt.offsetMax = new Vector2(-2f, -1f);

            // Target Save Info Chip (symmetric flanking dots + centered text)
            Image targetChip = UiPrimitives.CreatePanel(_arenaBg.transform, "TargetSaveChip", UiTheme.Hex(0x101A2F, 0.95f), UiTheme.Pill, false);
            UiPrimitives.AddBorderOverlay(targetChip.transform, UiTheme.PillBorder, UiTheme.Hex(0x273B60, 0.9f));
            UiPrimitives.SetLayout(targetChip.gameObject, -1f, -1f, 1f, 32f, 32f, 0f);

            HorizontalLayoutGroup chipRow = targetChip.gameObject.AddComponent<HorizontalLayoutGroup>();
            chipRow.padding = new RectOffset(14, 14, 4, 4);
            chipRow.spacing = 10f;
            chipRow.childAlignment = TextAnchor.MiddleCenter;
            chipRow.childControlWidth = true;
            chipRow.childControlHeight = true;
            chipRow.childForceExpandWidth = false;
            chipRow.childForceExpandHeight = false;

            _targetDotLeft = UiPrimitives.CreateDot(targetChip.transform, "TargetDotLeft", 7f, UiTheme.AccentCyan);
            _targetText = UiPrimitives.CreateText(
                targetChip.transform,
                "TargetSaveText",
                "",
                UiTheme.BodyFont,
                13.5f,
                UiTheme.TextSecondary,
                TextAlignmentOptions.Center,
                false);
            UiPrimitives.SetLayout(_targetText.gameObject, 120f, -1f, 1f, 22f, 22f, 0f);
            _targetDotRight = UiPrimitives.CreateDot(targetChip.transform, "TargetDotRight", 7f, UiTheme.AccentCyan);
        }

        private void BuildVoteSection(Transform parent)
        {
            VerticalLayoutGroup section = UiPrimitives.CreateColumn(parent, "PartyVoteSection", 8f);
            _voteSection = section.gameObject;

            HorizontalLayoutGroup hdr = UiPrimitives.CreateRow(section.transform, "VoteHeader", 22f, 10f, TextAnchor.MiddleLeft);
            _partyHeading = UiPrimitives.CreateText(
                hdr.transform,
                "PartyHeading",
                "",
                UiTheme.HeadingFont,
                13f,
                UiTheme.TextSecondary,
                TextAlignmentOptions.MidlineLeft,
                false);
            _partyHeading.fontStyle = FontStyles.Bold;
            UiPrimitives.SetLayout(_partyHeading.gameObject, 100f, -1f, 0.4f, 20f, 20f, 0f);

            _voteProgressText = UiPrimitives.CreateText(
                hdr.transform,
                "VoteProgress",
                "",
                UiTheme.BodyFont,
                13f,
                UiTheme.AccentCyan,
                TextAlignmentOptions.MidlineRight,
                false);
            _voteProgressText.fontStyle = FontStyles.Bold;
            UiPrimitives.SetLayout(_voteProgressText.gameObject, 140f, -1f, 0.6f, 20f, 20f, 0f);

            HorizontalLayoutGroup cards = UiPrimitives.CreateRow(section.transform, "VoteCardsRow", 70f, 10f, TextAnchor.MiddleCenter);
            cards.childForceExpandWidth = false;
            _cardsRow = cards.transform;
        }

        private void BuildInfoNotice(Transform parent)
        {
            Image box = UiPrimitives.CreatePanel(parent, "WipeInfoNotice", UiTheme.WithAlpha(UiTheme.AccentCyan, 0.09f), UiTheme.Rounded8, false);
            _infoNoticeBorder = UiPrimitives.AddBorderOverlay(box.transform, UiTheme.Border8, UiTheme.WithAlpha(UiTheme.AccentCyan, 0.35f));
            HorizontalLayoutGroup pad = box.gameObject.AddComponent<HorizontalLayoutGroup>();
            pad.padding = new RectOffset(16, 16, 12, 12);
            pad.childAlignment = TextAnchor.MiddleCenter;
            pad.childControlWidth = true;
            pad.childControlHeight = true;
            pad.childForceExpandWidth = true;
            pad.childForceExpandHeight = false;

            _infoNoticeText = UiPrimitives.CreateText(
                box.transform,
                "NoticeText",
                "",
                UiTheme.BodyFont,
                14f,
                UiTheme.TextPrimary,
                TextAlignmentOptions.Center,
                true);

            _infoNoticeBox = box.gameObject;
            _infoNoticeBox.SetActive(false);
        }

        private void BuildActionBars(Transform parent)
        {
            // Vote Mode Actions
            HorizontalLayoutGroup voteRow = UiPrimitives.CreateRow(parent, "VoteActionsBar", 52f, 14f, TextAnchor.MiddleCenter);
            _voteActionsRow = voteRow.gameObject;

            _continueBtn = UiPrimitives.CreateButton(
                voteRow.transform,
                "Btn_WipeContinue",
                null,
                null,
                UiButtonStyle.Primary,
                0f,
                50f,
                16.5f,
                delegate
                {
                    if (_owner != null && _owner.WipeRecovery != null)
                    {
                        _owner.WipeRecovery.CastLocalVote(WipeVoteChoice.Continue);
                    }
                });
            HorizontalLayoutGroup continueContent = _continueBtn.Root.AddComponent<HorizontalLayoutGroup>();
            continueContent.padding = new RectOffset(16, 16, 4, 4);
            continueContent.spacing = 10f;
            continueContent.childAlignment = TextAnchor.MiddleCenter;
            continueContent.childControlWidth = true;
            continueContent.childControlHeight = true;
            continueContent.childForceExpandWidth = false;
            continueContent.childForceExpandHeight = false;

            _continueBtn.Label.font = UiTheme.HeadingBoldFont;
            _continueBtn.Label.fontStyle = FontStyles.Bold;
            _continueBtn.Label.overflowMode = TextOverflowModes.Overflow;

            _continueIcon = UiPrimitives.CreatePanel(_continueBtn.Root.transform, "ContinueIcon", UiTheme.PrimaryText, UiTheme.IconPlay, false);
            _continueIcon.preserveAspect = true;
            _continueIcon.transform.SetAsFirstSibling();
            UiPrimitives.SetLayout(_continueIcon.gameObject, 18f, 18f, 0f, 18f, 18f, 0f);

            _giveUpBtn = UiPrimitives.CreateButton(
                voteRow.transform,
                "Btn_WipeGiveUp",
                null,
                null,
                UiButtonStyle.Danger,
                220f,
                50f,
                15f,
                delegate
                {
                    if (_owner != null && _owner.WipeRecovery != null)
                    {
                        _owner.WipeRecovery.CastLocalVote(WipeVoteChoice.GiveUp);
                    }
                });
            _giveUpBtn.Label.font = UiTheme.HeadingFont;
            _giveUpBtn.Label.fontStyle = FontStyles.Bold;

            // AutoRollback Mode Actions
            HorizontalLayoutGroup autoRow = UiPrimitives.CreateRow(parent, "AutoActionsBar", 52f, 14f, TextAnchor.MiddleCenter);
            _autoActionsRow = autoRow.gameObject;

            _rollbackNowBtn = UiPrimitives.CreateButton(
                autoRow.transform,
                "Btn_WipeNow",
                null,
                null,
                UiButtonStyle.Primary,
                0f,
                50f,
                16f,
                delegate
                {
                    if (_owner != null && _owner.WipeRecovery != null)
                    {
                        _owner.WipeRecovery.HostForceRestoreNow();
                    }
                });
            _rollbackNowBtn.Label.font = UiTheme.HeadingBoldFont;
            _rollbackNowBtn.Label.fontStyle = FontStyles.Bold;

            _cancelAutoBtn = UiPrimitives.CreateButton(
                autoRow.transform,
                "Btn_WipeCancelAuto",
                null,
                null,
                UiButtonStyle.Danger,
                270f,
                50f,
                15f,
                delegate
                {
                    if (_owner != null && _owner.WipeRecovery != null)
                    {
                        _owner.WipeRecovery.HostCancelAndEndRun();
                    }
                });
            _cancelAutoBtn.Label.font = UiTheme.HeadingFont;
            _cancelAutoBtn.Label.fontStyle = FontStyles.Bold;

            _autoActionsRow.SetActive(false);
        }

        private void BuildFooter(Transform parent)
        {
            Image footerBg = UiPrimitives.CreatePanel(parent, "FooterBar", UiTheme.FooterBg, null, false);
            UiPrimitives.SetLayout(footerBg.gameObject, -1f, -1f, 1f, 40f, 40f, 0f);

            HorizontalLayoutGroup row = footerBg.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(22, 18, 6, 6);
            row.spacing = 12f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;

            _footerHintText = UiPrimitives.CreateText(
                footerBg.transform,
                "FooterHint",
                "",
                UiTheme.BodyFont,
                12.5f,
                UiTheme.TextMuted,
                TextAlignmentOptions.MidlineLeft,
                false);
            UiPrimitives.SetLayout(_footerHintText.gameObject, 120f, -1f, 1f, 24f, 24f, 0f);

            _hostForceBtn = UiPrimitives.CreateFittedButton(
                footerBg.transform,
                "Btn_WipeHostForce",
                null,
                null,
                UiButtonStyle.Ghost,
                28f,
                12.5f,
                12,
                delegate
                {
                    if (_owner != null && _owner.WipeRecovery != null)
                    {
                        _owner.WipeRecovery.HostForceRestoreNow();
                    }
                });
            _hostForceBtn.SetVisible(false);
        }

        private VoteCardView CreateVoteCard(Transform parent)
        {
            Image cardBg = UiPrimitives.CreatePanel(parent, "VoteCard", UiTheme.CardBg, UiTheme.Rounded8, false);
            Image cardBorder = UiPrimitives.AddBorderOverlay(cardBg.transform, UiTheme.Border8, UiTheme.CardBorder);
            LayoutElement cardLe = UiPrimitives.SetLayout(cardBg.gameObject, 160f, 340f, 0f, 70f, 70f, 0f);

            Image glowLine = UiPrimitives.CreatePanel(cardBg.transform, "AccentStrip", UiTheme.AccentSlate, null, false);
            RectTransform glRt = glowLine.rectTransform;
            glRt.anchorMin = new Vector2(0f, 0f);
            glRt.anchorMax = new Vector2(0f, 1f);
            glRt.pivot = new Vector2(0f, 0.5f);
            glRt.offsetMin = new Vector2(0f, 6f);
            glRt.offsetMax = new Vector2(3f, -6f);
            LayoutElement glLe = glowLine.gameObject.AddComponent<LayoutElement>();
            glLe.ignoreLayout = true;

            HorizontalLayoutGroup row = cardBg.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(12, 10, 10, 10);
            row.spacing = 10f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;

            UiHeroAvatar avatar = UiPrimitives.CreateHeroAvatar(cardBg.transform, "HeroAvatar", 46f);

            VerticalLayoutGroup info = UiPrimitives.CreateColumn(cardBg.transform, "PlayerInfo", 4f);
            UiPrimitives.SetLayout(info.gameObject, 60f, -1f, 1f, 50f, 50f, 0f);

            TMP_Text nameText = UiPrimitives.CreateText(
                info.transform,
                "PlayerName",
                "",
                UiTheme.BodyFont,
                14f,
                UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft,
                false);
            nameText.fontStyle = FontStyles.Bold;
            UiPrimitives.SetLayout(nameText.gameObject, -1f, -1f, 1f, 22f, 22f, 0f);

            HorizontalLayoutGroup badgeWrap = UiPrimitives.CreateRow(info.transform, "BadgeWrap", 24f, 0f, TextAnchor.MiddleLeft);
            UiBadge statusBadge = UiPrimitives.CreateBadge(badgeWrap.transform, "StatusBadge", 11.5f, 8, 2);

            VoteCardView view = new VoteCardView();
            view.Root = cardBg.gameObject;
            view.Layout = cardLe;
            view.Background = cardBg;
            view.Border = cardBorder;
            view.GlowLine = glowLine;
            view.Avatar = avatar;
            view.NameText = nameText;
            view.StatusBadge = statusBadge;
            return view;
        }

        private void RenderState(WipeOverlayState state, bool fullRefresh)
        {
            if (state == null || _digitText == null) return;

            bool isPassing = state.Phase == WipeSessionPhase.Passing;
            bool isAuto = state.Phase == WipeSessionPhase.AutoCountdown;
            bool isVote = state.Phase == WipeSessionPhase.Voting;

            // Smooth progress bar drain every frame
            float ratio;
            if (isPassing)
            {
                ratio = 1f;
            }
            else if (state.TotalSeconds > 0.001f)
            {
                ratio = Mathf.Clamp01(state.RemainingSeconds / state.TotalSeconds);
            }
            else
            {
                ratio = 0f;
            }
            if (_progressFillRect != null)
            {
                _progressFillRect.anchorMax = new Vector2(ratio, 1f);
            }

            // Giant countdown number
            _digitText.text = isPassing ? "GO!" : Math.Max(0, state.DisplaySeconds).ToString();

            if (!fullRefresh) return;

            Color accent = ResolveUrgencyAccent(state);

            // Header
            if (_emblemIcon != null) _emblemIcon.color = accent;
            if (_titleText != null)
            {
                if (isPassing) _titleText.text = I18n.T("wipe.overlay.title_passing");
                else if (isAuto) _titleText.text = I18n.T("wipe.overlay.title_auto");
                else _titleText.text = I18n.T("wipe.overlay.title_vote");
            }

            if (_previewBadge != null)
            {
                _previewBadge.SetVisible(state.IsPreview);
                if (state.IsPreview)
                {
                    _previewBadge.Set(
                        I18n.T("wipe.overlay.preview_badge"),
                        UiTheme.WithAlpha(UiTheme.AccentViolet, 0.18f),
                        UiTheme.WithAlpha(UiTheme.AccentViolet, 0.60f),
                        UiTheme.AccentViolet);
                }
            }

            if (_previewCloseBtn != null)
            {
                _previewCloseBtn.SetVisible(state.IsPreview);
                if (state.IsPreview) _previewCloseBtn.SetLabel(I18n.T("wipe.overlay.close_preview"));
            }

            if (_muteBtn != null)
            {
                _muteBtn.SetLabel(I18n.T(state.IsAudioMuted ? "wipe.overlay.bgm_muted" : "wipe.overlay.bgm_on"));
                if (_muteIcon != null)
                {
                    _muteIcon.sprite = state.IsAudioMuted ? UiTheme.IconAudioOff : UiTheme.IconAudioOn;
                    _muteIcon.color = state.IsAudioMuted ? UiTheme.TextMuted : UiTheme.AccentCyan;
                }
            }

            // Countdown arena labels & target chip
            if (_subLabel != null)
            {
                if (isPassing) _subLabel.text = I18n.T("wipe.overlay.sub_passing");
                else if (isAuto) _subLabel.text = I18n.T("wipe.overlay.sub_auto");
                else _subLabel.text = I18n.T("wipe.overlay.sub_vote");
                _subLabel.color = accent;
            }

            if (_targetDotLeft != null) _targetDotLeft.color = accent;
            if (_targetDotRight != null) _targetDotRight.color = accent;
            if (_targetText != null)
            {
                string slotName = string.IsNullOrEmpty(state.TargetSlotName) ? "-" : state.TargetSlotName;
                if (!string.IsNullOrEmpty(state.TargetZoneNodeText))
                {
                    _targetText.text = I18n.F("wipe.overlay.target_chip", slotName, state.TargetZoneNodeText);
                }
                else
                {
                    _targetText.text = I18n.F("wipe.overlay.target_chip_simple", slotName);
                }
            }

            // Vote strip vs Auto/Passing notice
            bool showVoteCards = (isVote || (isPassing && state.Participants != null && state.Participants.Count > 0 && state.RequiredVotes > 0 && state.ContinueVotes > 0)) &&
                                 state.Participants != null && state.Participants.Count > 0;
            if (_voteSection != null) _voteSection.SetActive(showVoteCards);
            if (showVoteCards)
            {
                RenderPartyVoteCards(state);
            }

            bool showNotice = isAuto || isPassing;
            if (_infoNoticeBox != null) _infoNoticeBox.SetActive(showNotice);
            if (showNotice && _infoNoticeText != null)
            {
                _infoNoticeText.text = I18n.T(isPassing ? "wipe.overlay.passing_notice" : "wipe.overlay.auto_notice");
                if (_infoNoticeBorder != null) _infoNoticeBorder.color = UiTheme.WithAlpha(accent, 0.45f);
            }

            // Action bars
            if (_voteActionsRow != null) _voteActionsRow.SetActive(isVote);
            if (_autoActionsRow != null) _autoActionsRow.SetActive(isAuto);

            if (isVote)
            {
                bool localVotedContinue = state.LocalPlayerChoice == WipeVoteChoice.Continue;
                bool localVotedGiveUp = state.LocalPlayerChoice == WipeVoteChoice.GiveUp;

                if (_continueBtn != null)
                {
                    _continueBtn.SetLabel(I18n.T(localVotedContinue ? "wipe.overlay.btn_continue_voted" : "wipe.overlay.btn_continue"));
                    _continueBtn.SetInteractable(!localVotedContinue);
                    if (_continueIcon != null)
                    {
                        _continueIcon.sprite = localVotedContinue ? UiTheme.IconCheck : UiTheme.IconPlay;
                        _continueIcon.color = localVotedContinue ? UiTheme.AccentEmerald : UiTheme.PrimaryText;
                    }
                }

                if (_giveUpBtn != null)
                {
                    _giveUpBtn.SetLabel(I18n.T(localVotedGiveUp ? "wipe.overlay.btn_giveup_voted" : "wipe.overlay.btn_giveup"));
                    _giveUpBtn.SetInteractable(!localVotedGiveUp);
                }
            }
            else if (isAuto)
            {
                if (_rollbackNowBtn != null)
                {
                    _rollbackNowBtn.SetLabel(I18n.T("wipe.overlay.btn_rollback_now"));
                    _rollbackNowBtn.SetVisible(state.IsHost);
                    _rollbackNowBtn.SetInteractable(state.IsHost);
                }
                if (_cancelAutoBtn != null)
                {
                    _cancelAutoBtn.SetLabel(I18n.T("wipe.overlay.btn_cancel_auto"));
                    _cancelAutoBtn.SetVisible(state.CanCancelAuto);
                    _cancelAutoBtn.SetInteractable(state.CanCancelAuto);
                }
            }

            // Footer hint & optional host force button
            if (_footerHintText != null)
            {
                if (state.IsPreview)
                {
                    _footerHintText.text = I18n.T("wipe.overlay.hint_preview");
                }
                else if (isAuto)
                {
                    _footerHintText.text = I18n.T("wipe.overlay.hint_auto");
                }
                else if (state.IsMultiplayer)
                {
                    _footerHintText.text = I18n.T("wipe.overlay.hint_coop");
                }
                else
                {
                    _footerHintText.text = I18n.T("wipe.overlay.hint_solo");
                }
            }

            if (_hostForceBtn != null)
            {
                bool showHostForce = isVote && state.IsHost && state.IsMultiplayer && !state.IsPreview;
                _hostForceBtn.SetVisible(showHostForce);
                if (showHostForce)
                {
                    _hostForceBtn.SetLabel(I18n.T("wipe.overlay.btn_host_force"));
                }
            }
        }

        private void RenderPartyVoteCards(WipeOverlayState state)
        {
            if (_partyHeading != null) _partyHeading.text = I18n.T("wipe.overlay.party_heading");

            int total = state.Participants == null ? 0 : state.Participants.Count;
            if (_voteProgressText != null)
            {
                if (state.ThresholdPercent <= 0)
                {
                    _voteProgressText.text = I18n.F("wipe.overlay.vote_progress_any", state.ContinueVotes, total);
                }
                else
                {
                    _voteProgressText.text = I18n.F(
                        "wipe.overlay.vote_progress_pct",
                        state.ContinueVotes,
                        total,
                        state.RequiredVotes,
                        state.ThresholdPercent);
                }
            }

            if (_cardsRow == null || state.Participants == null) return;

            while (_voteCards.Count < state.Participants.Count)
            {
                _voteCards.Add(CreateVoteCard(_cardsRow));
            }

            float cardWidth = total <= 1 ? 360f : (total == 2 ? 346f : (total == 3 ? 236f : 175f));

            for (int i = 0; i < _voteCards.Count; i++)
            {
                VoteCardView card = _voteCards[i];
                if (i >= state.Participants.Count)
                {
                    card.Root.SetActive(false);
                    continue;
                }

                WipeVoteParticipant p = state.Participants[i];
                card.Root.SetActive(true);
                if (card.Layout != null)
                {
                    card.Layout.minWidth = cardWidth;
                    card.Layout.preferredWidth = cardWidth;
                    card.Layout.flexibleWidth = 0f;
                }

                string displayName = string.IsNullOrEmpty(p.Name) ? p.Guid : p.Name;
                if (!string.IsNullOrEmpty(state.LocalPlayerGuid) &&
                    string.Equals(p.Guid, state.LocalPlayerGuid, StringComparison.Ordinal))
                {
                    displayName += I18n.T("wipe.overlay.you_suffix");
                }

                card.NameText.text = displayName;
                card.Avatar.SetHero(p.HeroType, displayName);

                if (p.Choice == WipeVoteChoice.Continue)
                {
                    card.Background.color = UiTheme.Hex(0x112B44, 0.98f);
                    card.Border.color = UiTheme.WithAlpha(UiTheme.AccentCyan, 0.92f);
                    card.GlowLine.color = UiTheme.AccentCyan;
                    card.StatusBadge.SetWithIcon(
                        UiTheme.IconCheck,
                        I18n.T("wipe.overlay.status_continue"),
                        UiTheme.WithAlpha(UiTheme.AccentCyan, 0.20f),
                        UiTheme.WithAlpha(UiTheme.AccentCyan, 0.65f),
                        UiTheme.AccentCyan);
                }
                else if (p.Choice == WipeVoteChoice.GiveUp)
                {
                    card.Background.color = UiTheme.Hex(0x28131D, 0.96f);
                    card.Border.color = UiTheme.WithAlpha(UiTheme.AccentRose, 0.72f);
                    card.GlowLine.color = UiTheme.AccentRose;
                    card.StatusBadge.SetWithIcon(
                        UiTheme.IconCross,
                        I18n.T("wipe.overlay.status_giveup"),
                        UiTheme.WithAlpha(UiTheme.AccentRose, 0.18f),
                        UiTheme.WithAlpha(UiTheme.AccentRose, 0.55f),
                        UiTheme.AccentRose);
                }
                else
                {
                    card.Background.color = UiTheme.CardBg;
                    card.Border.color = UiTheme.CardBorder;
                    card.GlowLine.color = UiTheme.AccentSlate;
                    card.StatusBadge.Set(
                        I18n.T("wipe.overlay.status_pending"),
                        UiTheme.WithAlpha(UiTheme.AccentSlate, 0.16f),
                        UiTheme.WithAlpha(UiTheme.AccentSlate, 0.42f),
                        UiTheme.TextSecondary);
                }
            }
        }

        private void UpdateAnimations(WipeOverlayState state)
        {
            if (state == null) return;

            float dt = Time.unscaledDeltaTime;
            if (dt > 0f && _pulseElapsed < PulseDuration)
            {
                _pulseElapsed = Mathf.Min(PulseDuration, _pulseElapsed + dt);
            }

            float pulseT = Mathf.Clamp01(_pulseElapsed / PulseDuration);
            // Smooth cubic ease-out pop on every integer tick
            float inv = 1f - pulseT;
            float ease = inv * inv * inv;

            Color accent = ResolveUrgencyAccent(state);
            bool isUrgent = state.Phase != WipeSessionPhase.Passing && state.DisplaySeconds <= 3;

            if (_digitRect != null)
            {
                float popScale = 1f + (isUrgent ? 0.24f : 0.16f) * ease;
                _digitRect.localScale = Vector3.one * popScale;
            }

            if (_digitText != null)
            {
                _digitText.color = Color.Lerp(accent, Color.white, 0.58f + 0.32f * ease);
            }

            if (_digitHalo != null)
            {
                float haloScale = 1f + 0.28f * ease;
                _digitHalo.rectTransform.localScale = Vector3.one * haloScale;
                _digitHalo.color = UiTheme.WithAlpha(accent, (isUrgent ? 0.22f : 0.15f) + 0.14f * ease);
            }

            if (_panelBorder != null)
            {
                _panelBorder.color = Color.Lerp(UiTheme.WithAlpha(accent, 0.80f), Color.white, 0.25f * ease);
            }
            if (_topBar != null)
            {
                _topBar.color = accent;
            }
            if (_topGlow != null)
            {
                _topGlow.color = UiTheme.WithAlpha(accent, 0.13f + 0.08f * ease);
            }
            if (_arenaBorder != null)
            {
                _arenaBorder.color = UiTheme.WithAlpha(accent, 0.42f + 0.30f * ease);
            }
            if (_progressFillImg != null)
            {
                _progressFillImg.color = accent;
            }

            // Subtle breathing vignette: cool cosmic indigo -> warm crimson when <= 3s
            if (_vignetteScrim != null && _baseScrim != null)
            {
                if (state.Phase == WipeSessionPhase.Passing)
                {
                    _baseScrim.color = UiTheme.Hex(0x040E12, 0.42f);
                    _vignetteScrim.color = UiTheme.Hex(0x05181C, 0.76f);
                }
                else if (isUrgent)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7.5f);
                    _baseScrim.color = UiTheme.Hex(0x12050A, 0.44f + 0.06f * pulse);
                    _vignetteScrim.color = UiTheme.Hex(0x2A0610, 0.78f + 0.10f * pulse);
                }
                else if (state.DisplaySeconds <= 5)
                {
                    _baseScrim.color = UiTheme.Hex(0x0B0812, 0.44f);
                    _vignetteScrim.color = UiTheme.Hex(0x1C1108, 0.78f);
                }
                else
                {
                    _baseScrim.color = UiTheme.Hex(0x050816, 0.44f);
                    _vignetteScrim.color = UiTheme.Hex(0x060B1A, 0.80f);
                }
            }
        }

        private void UpdateResponsiveScale(bool force)
        {
            if (_panelRect == null) return;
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
                Mathf.Min((size.x * 0.48f) / DesignWidth, (size.y * 0.66f) / DesignHeight),
                0.55f,
                2.0f);
            _panelRect.localScale = Vector3.one * scale;
        }

        private static Color ResolveUrgencyAccent(WipeOverlayState state)
        {
            if (state.Phase == WipeSessionPhase.Passing)
            {
                return UiTheme.AccentEmerald;
            }
            if (state.DisplaySeconds <= 3)
            {
                return UiTheme.Hex(0xF43F5E, 1.0f);
            }
            if (state.DisplaySeconds <= 5)
            {
                return UiTheme.AccentAmber;
            }
            return UiTheme.AccentCyan;
        }
    }
}
