using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ShapeOfDreamsSkillControl
{
    internal sealed class HudRowHoverTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public Action OnEnter;
        public Action OnExit;
        public Action OnClick;

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (OnEnter != null) OnEnter();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (OnExit != null) OnExit();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData != null && eventData.button == PointerEventData.InputButton.Left && OnClick != null)
            {
                OnClick();
            }
        }
    }

    /// <summary>
    /// Adaptive 3-mode draggable Dream-Prism HUD:
    /// - Minimal: 1-line KPI + 30s sparkline + optional #1 pinned upgrade goal
    /// - Standard: compact native-icon rows with causal/type bars + click-to-inspect + hover micro-card
    /// - Support: healing/shield/absorb/taken rows
    /// Supports locked click-through, out-of-combat smooth fade, and ultrawide safe bounds.
    /// </summary>
    internal sealed class PinnedCombatHud
    {
        private readonly ShapeOfDreamsSkillControl _mod;
        private readonly RectTransform _canvasRect;
        private readonly Action<string, string> _onInspectSlot;
        private readonly GameObject _root;
        private readonly RectTransform _rect;
        private readonly CanvasGroup _rootGroup;
        private readonly Image _bg;
        private readonly Image _headerHit;
        private readonly RuntimeWindowDragHandle _drag;

        private readonly TextMeshProUGUI _title;
        private readonly Button[] _scopeButtons = new Button[3];
        private readonly Button _modeBtn;
        private readonly Button _lockBtn;
        private readonly Button _openBtn;

        private readonly TextMeshProUGUI _summary;
        private readonly TextMeshProUGUI _subSummary;
        private readonly GameObject _sparkWrap;
        private readonly DpsSparklineGraphic _spark;
        private readonly TextMeshProUGUI _sparkPeak;
        private readonly GameObject _miniGoalWrap;
        private readonly TextMeshProUGUI _miniGoalText;
        private readonly GameObject _rowsContainer;
        private readonly CanvasGroup _rowsGroup;
        private readonly Transform _rowsParent;
        private readonly TextMeshProUGUI _empty;
        private readonly float[] _timelineBuf = new float[30];

        private readonly List<HudRow> _pool = new List<HudRow>();
        private readonly List<Entry> _currentEntries = new List<Entry>();

        // Hover drill-down micro-card anchored next to HUD
        private readonly GameObject _hoverCard;
        private readonly RectTransform _hoverRect;
        private readonly Image _hoverIconBorder;
        private readonly Image _hoverIcon;
        private readonly TextMeshProUGUI _hoverIconGlyph;
        private readonly TextMeshProUGUI _hoverTitle;
        private readonly TextMeshProUGUI _hoverSub;
        private readonly TextMeshProUGUI _hoverBody;
        private int _hoveredIndex = -1;

        // Dirty-check state for ApplyLayoutIfNeeded (prevents per-frame drag snap-back!)
        private bool _layoutDirty = true;
        private Vector2 _lastCanvasSize;
        private float _lastAppliedHeight;
        private float _lastPanelWidth;
        private float _lastPanelTop;
        private float _lastPanelRight;
        private float _lastOpacity;
        private float _lastTitleFont;
        private float _lastBodyFont;
        private float _lastSubFont;
        private float _lastRowHeight;
        private bool _lastHasPos;
        private float _lastPosX;
        private float _lastPosY;
        private bool _lastLocked;
        private bool _lastClickThrough;
        private KeyCode _lastToggleKey;

        // Cached Mini-HUD top upgrade goal
        private string _miniGoalCacheKey;
        private string _miniGoalCachedText;

        private sealed class HudRow
        {
            public GameObject Root;
            public Image Bg;
            public LayoutElement Layout;
            public Image IconBorder;
            public Image Icon;
            public TextMeshProUGUI IconGlyph;
            public TextMeshProUGUI Name;
            public TextMeshProUGUI Value;
            public TextMeshProUGUI Sub;
            public TextMeshProUGUI Share;
            public RectTransform[] Segs;
            public HudRowHoverTrigger Hover;
        }

        private sealed class Entry
        {
            public string Label;
            public string Sub;
            public float Value;
            public float Share;
            public float S0;
            public float S1;
            public float S2;
            public float S3;
            public CausalSlotRow SlotRow;
            public SupportRow SupportRow;
            public UiIconInfo IconInfo;
        }

        public PinnedCombatHud(
            ShapeOfDreamsSkillControl mod,
            Transform canvasParent,
            RectTransform canvasRect,
            Action onOpenDetail,
            Action<string, string> onInspectSlot)
        {
            _mod = mod;
            _canvasRect = canvasRect;
            _onInspectSlot = onInspectSlot;

            _root = UiFactory.Panel("PinnedCombatHud", canvasParent, UiTheme.Surface, true, true);
            _rect = _root.GetComponent<RectTransform>();
            _rect.anchorMin = new Vector2(1f, 1f);
            _rect.anchorMax = new Vector2(1f, 1f);
            _rect.pivot = new Vector2(1f, 1f);
            _bg = _root.GetComponent<Image>();
            _rootGroup = _root.AddComponent<CanvasGroup>();
            _rootGroup.alpha = 1f;
            Outline outline = _root.AddComponent<Outline>();
            outline.effectColor = UiTheme.Border;
            outline.effectDistance = new Vector2(1f, -1f);

            VerticalLayoutGroup vl = _root.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 4f;
            vl.padding = new RectOffset(10, 10, 6, 8);
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;

            ContentSizeFitter csf = _root.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            UiFactory.TopAccentBar(_root.transform, 2f);

            // Draggable Header (compact button widths so Title stays readable even at 340px width)
            GameObject header = UiFactory.Horizontal("Header", _root.transform, 3f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(header, -1f, 24f, 1f, 0f);
            _headerHit = header.AddComponent<Image>();
            _headerHit.color = new Color(0f, 0f, 0f, 0f);
            _headerHit.raycastTarget = true;
            _drag = header.AddComponent<RuntimeWindowDragHandle>();
            _drag.Target = _rect;
            _drag.Bounds = _canvasRect;
            _drag.OnPositionChanged = delegate(Vector2 pos)
            {
                _mod.Config.HasHudPosition = true;
                _mod.Config.HudPositionX = pos.x;
                _mod.Config.HudPositionY = pos.y;
                _lastHasPos = true;
                _lastPosX = pos.x;
                _lastPosY = pos.y;
                PositionHoverCard();
            };

            _title = UiFactory.Text("Title", header.transform, string.Empty, 14f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            _title.enableAutoSizing = true;
            _title.fontSizeMin = 9.5f;
            _title.fontSizeMax = 14f;
            UiFactory.SetLayout(_title.gameObject, -1f, -1f, 1f, 0f);

            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                _scopeButtons[i] = UiFactory.Button("Scope" + i, header.transform, string.Empty, 10f, 42f, 21f, delegate
                {
                    _mod.Config.PinnedScope = ScopeKeys.FromIndex(idx);
                    HideHoverPreview();
                    RefreshButtons();
                    RefreshData(true);
                });
            }

            _modeBtn = UiFactory.Button("ModeBtn", header.transform, string.Empty, 10f, 42f, 21f, delegate
            {
                _mod.Config.HudMode = HudModes.Next(_mod.Config.HudMode);
                HideHoverPreview();
                RefreshButtons();
                RefreshData(true);
            });

            _lockBtn = UiFactory.Button("LockBtn", header.transform, string.Empty, 10f, 24f, 21f, delegate
            {
                _mod.Config.HudLocked = !_mod.Config.HudLocked;
                _layoutDirty = true;
                ApplyLayoutIfNeeded();
                RefreshButtons();
            });

            _openBtn = UiFactory.Button("OpenBtn", header.transform, UiFactory.ShortKeyName(_mod.Config.ToggleWindowKey), 10f, 30f, 21f, onOpenDetail);

            // KPI line + sub line
            _summary = UiFactory.Text("Summary", _root.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            _summary.enableAutoSizing = true;
            _summary.fontSizeMin = 9f;
            _summary.fontSizeMax = 12.5f;
            UiFactory.SetLayout(_summary.gameObject, -1f, 20f, 1f, 0f);
            _subSummary = UiFactory.Text("SubSummary", _root.transform, string.Empty, 10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
            _subSummary.enableAutoSizing = true;
            _subSummary.fontSizeMin = 8f;
            _subSummary.fontSizeMax = 10.5f;
            UiFactory.SetLayout(_subSummary.gameObject, -1f, 18f, 1f, 0f);

            // Vector DPS Sparkline
            _sparkWrap = UiFactory.Card("SparkWrap", _root.transform, new Color(0.03f, 0.045f, 0.068f, 0.72f), false);
            UiFactory.SetLayout(_sparkWrap, -1f, 38f, 1f, 0f);
            GameObject sparkGo = UiFactory.Rect("Spark", _sparkWrap.transform);
            _spark = sparkGo.AddComponent<DpsSparklineGraphic>();
            _spark.raycastTarget = false;
            RectTransform sparkRt = sparkGo.GetComponent<RectTransform>();
            sparkRt.anchorMin = Vector2.zero;
            sparkRt.anchorMax = Vector2.one;
            sparkRt.offsetMin = new Vector2(3f, 2f);
            sparkRt.offsetMax = new Vector2(-3f, -16f);
            _sparkPeak = UiFactory.Text("SparkPeak", _sparkWrap.transform, string.Empty, 9.5f, TextAlignmentOptions.TopRight, new Color(0.68f, 0.80f, 0.88f, 0.90f), false, false);
            _sparkPeak.enableAutoSizing = true;
            _sparkPeak.fontSizeMin = 7.5f;
            _sparkPeak.fontSizeMax = 9.5f;
            RectTransform spkRt = _sparkPeak.rectTransform;
            spkRt.anchorMin = new Vector2(0f, 1f);
            spkRt.anchorMax = Vector2.one;
            spkRt.pivot = new Vector2(1f, 1f);
            spkRt.offsetMin = new Vector2(4f, -16f);
            spkRt.offsetMax = new Vector2(-5f, -1f);

            // Pinned #1 Upgrade Goal strip (Minimal mode)
            _miniGoalWrap = UiFactory.Card("MiniGoal", _root.transform, new Color(0.08f, 0.11f, 0.145f, 0.85f), false);
            UiFactory.SetLayout(_miniGoalWrap, -1f, 22f, 1f, 0f);
            _miniGoalText = UiFactory.Text("GoalTxt", _miniGoalWrap.transform, string.Empty, 10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Gold, false, false);
            _miniGoalText.enableAutoSizing = true;
            _miniGoalText.fontSizeMin = 8f;
            _miniGoalText.fontSizeMax = 10.5f;
            UiFactory.Stretch(_miniGoalText.rectTransform, 6f, 1f);
            _miniGoalWrap.SetActive(false);

            // Adaptive rows container (hidden in Minimal mode)
            _rowsContainer = UiFactory.Vertical("Rows", _root.transform, 3f, new RectOffset(0, 0, 2, 0), TextAnchor.UpperLeft);
            _rowsGroup = _rowsContainer.AddComponent<CanvasGroup>();
            _rowsParent = _rowsContainer.transform;
            _empty = UiFactory.Text("Empty", _rowsParent, string.Empty, 11f, TextAlignmentOptions.Center, UiTheme.TextMuted, false, false);
            UiFactory.SetLayout(_empty.gameObject, -1f, 28f, 1f, 0f);

            // Floating hover drill-down micro-card (sibling of HUD on HUD canvas, non-blocking)
            _hoverCard = UiFactory.Panel("HudHoverCard", canvasParent, new Color(0.035f, 0.048f, 0.072f, 0.97f), true, false);
            _hoverRect = _hoverCard.GetComponent<RectTransform>();
            _hoverRect.anchorMin = new Vector2(1f, 1f);
            _hoverRect.anchorMax = new Vector2(1f, 1f);
            _hoverRect.pivot = new Vector2(1f, 1f);
            _hoverRect.sizeDelta = new Vector2(284f, 140f);
            Outline hOut = _hoverCard.AddComponent<Outline>();
            hOut.effectColor = UiTheme.Accent;
            hOut.effectDistance = new Vector2(1f, -1f);
            VerticalLayoutGroup hvl = _hoverCard.AddComponent<VerticalLayoutGroup>();
            hvl.spacing = 4f;
            hvl.padding = new RectOffset(10, 10, 8, 8);
            hvl.childControlWidth = true;
            hvl.childControlHeight = true;
            hvl.childForceExpandWidth = true;
            hvl.childForceExpandHeight = false;
            ContentSizeFitter hcsf = _hoverCard.AddComponent<ContentSizeFitter>();
            hcsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            UiFactory.TopAccentBar(_hoverCard.transform, 2f);
            GameObject hHead = UiFactory.Horizontal("Head", _hoverCard.transform, 8f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(hHead, -1f, 40f, 1f, 0f);
            UiFactory.IconBadge(hHead.transform, 34f, out _hoverIconBorder, out _hoverIcon, out _hoverIconGlyph);
            GameObject hMeta = UiFactory.Vertical("Meta", hHead.transform, 2f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(hMeta, -1f, 40f, 1f, 0f);
            _hoverTitle = UiFactory.Text("Title", hMeta.transform, string.Empty, 13f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, true, false);
            UiFactory.SetLayout(_hoverTitle.gameObject, -1f, 19f, 1f, 0f);
            _hoverSub = UiFactory.Text("Sub", hMeta.transform, string.Empty, 10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
            _hoverSub.enableAutoSizing = true;
            _hoverSub.fontSizeMin = 8f;
            _hoverSub.fontSizeMax = 10.5f;
            UiFactory.SetLayout(_hoverSub.gameObject, -1f, 18f, 1f, 0f);
            UiFactory.Divider(_hoverCard.transform, 1f);
            _hoverBody = UiFactory.Text("Body", _hoverCard.transform, string.Empty, 11f, TextAlignmentOptions.TopLeft, UiTheme.Text, false, true);
            _hoverCard.SetActive(false);

            RefreshLocalization();
            ApplyLayoutIfNeeded();
        }

        public void MarkLayoutDirty()
        {
            _layoutDirty = true;
        }

        public void SetVisible(bool visible)
        {
            if (_root.activeSelf != visible) _root.SetActive(visible);
            if (!visible) HideHoverPreview();
        }

        public void UpdateFade(bool anyInCombat, bool forceFullAlpha)
        {
            ModConfig cfg = _mod.Config;
            float target = (cfg.HudOutOfCombatFade && !anyInCombat && !forceFullAlpha)
                ? Mathf.Clamp(cfg.HudOutOfCombatOpacity, 0.10f, 0.90f)
                : 1f;
            if (Math.Abs(_rootGroup.alpha - target) < 0.005f)
            {
                _rootGroup.alpha = target;
            }
            else
            {
                _rootGroup.alpha = Mathf.MoveTowards(_rootGroup.alpha, target, Time.unscaledDeltaTime * 2.5f);
            }
        }

        public void RefreshLocalization()
        {
            _title.text = Loc.T("战斗洞察", "INSIGHT");
            _empty.text = Loc.T("等待战斗结算数据", "Waiting for combat data");
            for (int i = 0; i < 3; i++)
            {
                UiFactory.SetButtonText(_scopeButtons[i], Loc.Scope(ScopeKeys.FromIndex(i)));
            }
            _miniGoalCacheKey = null;
            RefreshButtons();
        }

        public void ApplyLayoutIfNeeded()
        {
            // Never overwrite anchoredPosition while the user is actively dragging!
            if (_drag != null && _drag.IsDragging) return;

            ModConfig cfg = _mod.Config;
            Vector2 canvasSize = _canvasRect.rect.size;
            float curHeight = _rect.rect.height;

            bool changed = _layoutDirty
                || Math.Abs(canvasSize.x - _lastCanvasSize.x) > 0.5f
                || Math.Abs(canvasSize.y - _lastCanvasSize.y) > 0.5f
                || Math.Abs(curHeight - _lastAppliedHeight) > 1f
                || Math.Abs(cfg.PanelWidth - _lastPanelWidth) > 0.5f
                || Math.Abs(cfg.PanelTop - _lastPanelTop) > 0.5f
                || Math.Abs(cfg.PanelRight - _lastPanelRight) > 0.5f
                || Math.Abs(cfg.PanelOpacity - _lastOpacity) > 0.005f
                || Math.Abs(cfg.PanelTitleFontSize - _lastTitleFont) > 0.1f
                || Math.Abs(cfg.PanelFontSize - _lastBodyFont) > 0.1f
                || Math.Abs(cfg.PanelSubFontSize - _lastSubFont) > 0.1f
                || Math.Abs(cfg.PanelRowHeight - _lastRowHeight) > 0.5f
                || cfg.HasHudPosition != _lastHasPos
                || Math.Abs(cfg.HudPositionX - _lastPosX) > 0.5f
                || Math.Abs(cfg.HudPositionY - _lastPosY) > 0.5f
                || cfg.HudLocked != _lastLocked
                || cfg.HudLockedClickThrough != _lastClickThrough
                || cfg.ToggleWindowKey != _lastToggleKey;

            if (!changed) return;

            _layoutDirty = false;
            cfg.Normalize();

            _lastCanvasSize = canvasSize;
            _lastAppliedHeight = curHeight;
            _lastPanelWidth = cfg.PanelWidth;
            _lastPanelTop = cfg.PanelTop;
            _lastPanelRight = cfg.PanelRight;
            _lastOpacity = cfg.PanelOpacity;
            _lastTitleFont = cfg.PanelTitleFontSize;
            _lastBodyFont = cfg.PanelFontSize;
            _lastSubFont = cfg.PanelSubFontSize;
            _lastRowHeight = cfg.PanelRowHeight;
            _lastHasPos = cfg.HasHudPosition;
            _lastPosX = cfg.HudPositionX;
            _lastPosY = cfg.HudPositionY;
            _lastLocked = cfg.HudLocked;
            _lastClickThrough = cfg.HudLockedClickThrough;
            _lastToggleKey = cfg.ToggleWindowKey;

            float w = Mathf.Min(cfg.PanelWidth, Mathf.Max(340f, canvasSize.x - 16f));
            _rect.sizeDelta = new Vector2(w, _rect.sizeDelta.y);
            if (cfg.HasHudPosition)
            {
                _rect.anchoredPosition = new Vector2(cfg.HudPositionX, cfg.HudPositionY);
            }
            else
            {
                _rect.anchoredPosition = new Vector2(-cfg.PanelRight, -cfg.PanelTop);
            }
            _drag.ClampToBounds();

            bool clickThrough = cfg.HudLocked && cfg.HudLockedClickThrough;
            _drag.DragEnabled = !cfg.HudLocked;
            _bg.raycastTarget = !clickThrough;
            _headerHit.raycastTarget = !clickThrough;
            _rowsGroup.blocksRaycasts = !clickThrough;
            if (clickThrough) HideHoverPreview();

            _bg.color = new Color(UiTheme.Surface.r, UiTheme.Surface.g, UiTheme.Surface.b, cfg.PanelOpacity);
            _title.fontSizeMax = Math.Max(12f, cfg.PanelTitleFontSize - 1f);
            float sumFont = Math.Max(11f, cfg.PanelFontSize - 0.5f);
            float subSumFont = Math.Max(9.5f, cfg.PanelSubFontSize - 0.5f);
            _summary.fontSize = sumFont;
            _summary.fontSizeMax = sumFont;
            _subSummary.fontSize = subSumFont;
            _subSummary.fontSizeMax = subSumFont;
            float rowH = Math.Max(54f, cfg.PanelRowHeight);
            float rowMainFont = Math.Max(11f, cfg.PanelFontSize - 1f);
            float rowSubFont = Math.Max(9.5f, cfg.PanelSubFontSize - 0.5f);
            for (int i = 0; i < _pool.Count; i++)
            {
                _pool[i].Layout.preferredHeight = rowH;
                _pool[i].Name.fontSize = rowMainFont;
                _pool[i].Name.fontSizeMax = rowMainFont;
                _pool[i].Value.fontSize = rowMainFont;
                _pool[i].Value.fontSizeMax = rowMainFont;
                _pool[i].Sub.fontSize = rowSubFont;
                _pool[i].Sub.fontSizeMax = rowSubFont;
                _pool[i].Share.fontSize = rowSubFont;
                _pool[i].Share.fontSizeMax = rowSubFont;
            }
            UiFactory.SetButtonText(_openBtn, UiFactory.ShortKeyName(cfg.ToggleWindowKey));
            if (_hoverCard.activeSelf) PositionHoverCard();
        }

        public void RefreshData(bool revisionChanged)
        {
            ModConfig cfg = _mod.Config;
            ScopeSummary sum = _mod.Combat.GetSummary(cfg.PinnedScope);
            string hudMode = cfg.HudMode;
            bool isMinimal = hudMode == HudModes.Minimal;
            bool isSupport = hudMode == HudModes.Support;

            // Update 30s timeline sparkline
            _mod.Combat.CopyWindowTimeline(cfg.PinnedScope, _timelineBuf);
            _spark.SetSamples(_timelineBuf);
            _sparkPeak.text = _spark.PeakValue > 0.01f ? (Loc.T("峰 ", "pk ") + UiFactory.FormatAmount(_spark.PeakValue) + "/s") : string.Empty;

            if (isSupport)
            {
                _summary.text = string.Format(
                    "{0} {1}   {2} {3}",
                    Loc.T("有效治疗", "Heal"), UiFactory.FormatAmount(sum.EffectiveHealing),
                    Loc.T("护盾", "Shield"), UiFactory.FormatAmount(sum.ShieldGranted));
                _subSummary.text = string.Format(
                    "{0} {1}   {2} {3}   {4} {5}",
                    Loc.T("过量", "Over"), UiFactory.FormatAmount(sum.Overhealing),
                    Loc.T("实吸", "Absorb"), UiFactory.FormatAmount(sum.ShieldAbsorbed),
                    Loc.T("承伤", "Taken"), UiFactory.FormatAmount(sum.DamageTaken));
                _subSummary.gameObject.SetActive(true);
                _sparkWrap.SetActive(false);
                _miniGoalWrap.SetActive(false);
            }
            else if (isMinimal)
            {
                _summary.text = string.Format(
                    "{0} {1}   {2} {3}   {4} {5}",
                    Loc.T("总伤", "Dmg"), UiFactory.FormatAmount(sum.EffectiveDamage),
                    Loc.T("DPS", "DPS"), UiFactory.FormatAmount(sum.ActiveDps),
                    Loc.T("5s", "5s"), UiFactory.FormatAmount(sum.WindowDps));
                _subSummary.gameObject.SetActive(false);
                _sparkWrap.SetActive(true);
                UiFactory.SetLayout(_sparkWrap, -1f, 42f, 1f, 0f);
                UpdateMiniUpgradeGoal(cfg);
            }
            else
            {
                _summary.text = string.Format(
                    "{0} {1}   {2} {3}   {4} {5}",
                    Loc.T("总伤", "Dmg"), UiFactory.FormatAmount(sum.EffectiveDamage),
                    Loc.T("均秒伤", "DPS"), UiFactory.FormatAmount(sum.ActiveDps),
                    Loc.T("5s", "5s"), UiFactory.FormatAmount(sum.WindowDps));
                _subSummary.text = string.Format(
                    "{0} {1}   {2} {3}   {4} {5:0.#}%   {6:0.#}s",
                    Loc.T("护甲减免", "Armor"), UiFactory.FormatAmount(sum.ArmorPrevented),
                    Loc.T("溢出", "Over"), UiFactory.FormatAmount(sum.OverkillDamage),
                    Loc.T("暴", "Crit"), sum.CritRate * 100f,
                    sum.ActiveCombatSeconds);
                _subSummary.gameObject.SetActive(true);
                _sparkWrap.SetActive(true);
                UiFactory.SetLayout(_sparkWrap, -1f, 38f, 1f, 0f);
                _miniGoalWrap.SetActive(false);
            }

            if (isMinimal)
            {
                _rowsContainer.SetActive(false);
                HideHoverPreview();
                return;
            }

            _rowsContainer.SetActive(true);
            Hero liveHero = DewPlayer.local != null ? DewPlayer.local.hero : null;
            List<Entry> entries = BuildEntries(cfg, sum, isSupport, liveHero);
            _currentEntries.Clear();
            _currentEntries.AddRange(entries);

            // Cap visible rows safely on ultrawide/short viewports so HUD cannot grow taller than the canvas.
            float canvasH = Math.Max(420f, _canvasRect.rect.height);
            float effectiveRowH = Math.Max(54f, cfg.PanelRowHeight);
            int maxFitRows = Math.Max(2, (int)((canvasH - 168f) / Math.Max(40f, effectiveRowH + 3f)));
            int count = Math.Min(Math.Min(cfg.PanelRows, maxFitRows), entries.Count);
            EnsurePool(count);

            for (int i = 0; i < _pool.Count; i++)
            {
                if (i < count)
                {
                    BindRow(_pool[i], entries[i], i, isSupport, cfg);
                    _pool[i].Root.SetActive(true);
                }
                else
                {
                    _pool[i].Root.SetActive(false);
                }
            }
            _empty.gameObject.SetActive(count == 0);

            if (_hoveredIndex >= 0 && _hoveredIndex < count)
            {
                PopulateHoverCard(_currentEntries[_hoveredIndex], liveHero);
            }
            else if (_hoveredIndex >= 0)
            {
                HideHoverPreview();
            }
        }

        private void UpdateMiniUpgradeGoal(ModConfig cfg)
        {
            if (!cfg.PinTopUpgradeOnMiniHud || DewPlayer.local == null || DewPlayer.local.hero == null)
            {
                _miniGoalWrap.SetActive(false);
                return;
            }

            DewPlayer local = DewPlayer.local;
            string pk = IdentityResolver.PlayerKey(local);
            PlayerEpochSnapshot ep = _mod.Combat.Epochs.GetSnapshot(pk);
            int epVer = ep != null ? ep.EpochVersion : -1;
            int dust = 0;
            try { dust = local.dreamDust; } catch { }

            string sampleBucket = CausalityTabView.BuildCalibrationSampleBucket(ep);
            string key = pk + ":" + epVer + ":" + sampleBucket + ":" + dust + ":" + cfg.AdvisorGemQualityStep + ":" + cfg.AdvisorSortMode + ":" + Loc.CurrentLanguage();
            if (!string.Equals(key, _miniGoalCacheKey, StringComparison.Ordinal))
            {
                _miniGoalCacheKey = key;
                _miniGoalCachedText = string.Empty;
                List<UpgradeRecommendation> ranked = _mod.Predictor.RankBuildUpgrades(local, 1, cfg.AdvisorGemQualityStep, cfg.AdvisorSortMode);
                if (ranked != null && ranked.Count > 0)
                {
                    UpgradeRecommendation top = ranked[0];
                    string slotTag = "[" + SkillSlotIds.Label(top.Slot) + "]";
                    string step = top.IsSkill ? "+1" : ("+" + (top.NextValue - top.CurrentValue) + "%");
                    string gain = top.Report != null && top.Report.WholeBuildDpsPercent.HasValue
                        ? top.Report.WholeBuildDpsPercent.Value.ToString("+0.#;-0.#;0") + "%"
                        : (top.ScorePercent.ToString("+0.#;-0.#;0") + "%");
                    string costPart = string.Empty;
                    if (top.DreamDustCost > 0)
                    {
                        string costCol = dust >= top.DreamDustCost ? "#70eb8f" : "#ffd65c";
                        costPart = string.Format(" · <color={0}>{1}/{2}{3}</color>", costCol, dust, top.DreamDustCost, Loc.T("尘", " dust"));
                    }
                    _miniGoalCachedText = string.Format(
                        "★ {0} {1} {2} <color=#70eb8f>({3})</color>{4}",
                        slotTag,
                        UiFactory.Trim(top.DisplayName, 14),
                        step,
                        gain,
                        costPart);
                }
            }

            bool hasGoal = !string.IsNullOrEmpty(_miniGoalCachedText);
            _miniGoalWrap.SetActive(hasGoal);
            if (hasGoal) _miniGoalText.text = _miniGoalCachedText;
        }

        internal void ShowHoverPreviewForRow(int index)
        {
            if (index < 0 || index >= _currentEntries.Count || _mod.Config.HudMode == HudModes.Minimal)
            {
                HideHoverPreview();
                return;
            }
            if (_mod.Config.HudLocked && _mod.Config.HudLockedClickThrough)
            {
                HideHoverPreview();
                return;
            }
            _hoveredIndex = index;
            Hero liveHero = DewPlayer.local != null ? DewPlayer.local.hero : null;
            PopulateHoverCard(_currentEntries[index], liveHero);
            _hoverCard.SetActive(true);
            _hoverCard.transform.SetAsLastSibling();
            PositionHoverCard();
        }

        internal void HideHoverPreview()
        {
            _hoveredIndex = -1;
            if (_hoverCard != null && _hoverCard.activeSelf) _hoverCard.SetActive(false);
        }

        private void HandleRowClick(int index)
        {
            if (_onInspectSlot == null || index < 0 || index >= _currentEntries.Count) return;
            Entry e = _currentEntries[index];
            if (e.SlotRow != null)
            {
                HideHoverPreview();
                _onInspectSlot(e.SlotRow.Key, e.SlotRow.PlayerKey);
            }
        }

        private void PositionHoverCard()
        {
            if (_hoverRect == null || _rect == null || !_hoverCard.activeSelf) return;
            LayoutRebuilder.ForceRebuildLayoutImmediate(_hoverRect);

            Vector2 pos = _rect.anchoredPosition;
            float hudW = _rect.rect.width > 1f ? _rect.rect.width : _rect.sizeDelta.x;
            float hovW = _hoverRect.rect.width > 1f ? _hoverRect.rect.width : _hoverRect.sizeDelta.x;
            float hovH = _hoverRect.rect.height > 1f ? _hoverRect.rect.height : _hoverRect.sizeDelta.y;
            float canvasW = _canvasRect.rect.width;
            float canvasH = _canvasRect.rect.height;

            // Default: anchor right edge of hover card 8px left of HUD left edge.
            float x = pos.x - hudW - 8f;
            float minX = -canvasW + hovW + 8f;
            if (x < minX)
            {
                // Flip to right side of HUD: hover left edge = pos.x + 8 => right edge (pivot.x=1) = pos.x + 8 + hovW.
                x = Mathf.Min(-8f, pos.x + hovW + 8f);
            }

            float minY = -canvasH + hovH + 8f;
            float y = minY <= -8f ? Mathf.Clamp(pos.y, minY, -8f) : -8f;
            _hoverRect.anchoredPosition = new Vector2(x, y);
        }

        private void PopulateHoverCard(Entry e, Hero liveHero)
        {
            UiFactory.ApplyIcon(_hoverIconBorder, _hoverIcon, _hoverIconGlyph, e.IconInfo);
            _hoverTitle.text = UiFactory.Trim(e.Label, 24);
            _hoverSub.text = string.Format("{0} · {1:0.#}%", UiFactory.FormatAmount(e.Value), e.Share * 100f);

            StringBuilder sb = new StringBuilder(256);
            if (e.SlotRow != null)
            {
                CausalSlotRow r = e.SlotRow;
                sb.AppendFormat(
                    "<color=#47c7ff>{0} {1}</color> · <color=#c77dff>{2} {3}</color> · <color=#ffa847>{4} {5}</color>",
                    Loc.T("直伤", "Dir"), UiFactory.FormatAmount(r.DirectDamage),
                    Loc.T("派生", "Chain"), UiFactory.FormatAmount(r.RatioChainDamage),
                    Loc.T("触发", "Proc"), UiFactory.FormatAmount(r.IndependentProcDamage));

                DamageSourceRow prim = _mod.Combat.FindPrimarySourceForSlot(_mod.Config.PinnedScope, r.PlayerKey, r.RootSkillSlot, r.RootSkillKey);
                if (prim != null && prim.FormulaSamples > 0)
                {
                    float sum = Math.Max(0.01f, prim.FormulaBase + prim.FormulaLevel + prim.FormulaAd + prim.FormulaAp + prim.FormulaArmor + prim.FormulaBonusHp + prim.FormulaCrit);
                    sb.Append("\n<color=#9eb5c7>").Append(Loc.T("缩放: ", "Scale: ")).Append("</color>");
                    AppendScaleTerm(sb, Loc.T("基础", "Base"), prim.FormulaBase / sum);
                    AppendScaleTerm(sb, Loc.T("等级", "Lv"), prim.FormulaLevel / sum);
                    AppendScaleTerm(sb, "AD", prim.FormulaAd / sum);
                    AppendScaleTerm(sb, "AP", prim.FormulaAp / sum);
                    AppendScaleTerm(sb, Loc.T("护甲", "Arm"), prim.FormulaArmor / sum);
                    AppendScaleTerm(sb, Loc.T("生命", "HP"), prim.FormulaBonusHp / sum);
                    AppendScaleTerm(sb, Loc.T("暴击", "Crit"), prim.FormulaCrit / sum);
                }

                List<ModifierAttributionRow> mods = _mod.Combat.GetModifiersForSkill(_mod.Config.PinnedScope, r.PlayerKey, r.RootSkillKey, 3, true);
                if (mods.Count > 0)
                {
                    sb.Append("\n<color=#9eb5c7>").Append(Loc.T("关键乘区:", "Top modifiers:")).Append("</color>");
                    for (int i = 0; i < mods.Count; i++)
                    {
                        ModifierAttributionRow m = mods[i];
                        string mName = m.DisplaySourceName();
                        string col = m.ShapleyDelta >= 0f ? "#70eb8f" : "#ff7a73";
                        sb.AppendFormat("\n  • {0} <color={1}>{2}</color> ({3})",
                            UiFactory.Trim(mName, 14), col, UiFactory.FormatSigned(m.ShapleyDelta), UiFactory.FormatMultiplier(m.GeometricMeanMultiplier));
                    }
                }

                // +1 level preview ONLY if the hovered row actually belongs to the local player & matches the equipped skill!
                string localKey = DewPlayer.local != null ? IdentityResolver.PlayerKey(DewPlayer.local) : string.Empty;
                if (liveHero != null && liveHero.Skill != null
                    && !string.IsNullOrEmpty(localKey)
                    && string.Equals(r.PlayerKey, localKey, StringComparison.Ordinal)
                    && r.RootSkillSlot >= 0 && r.RootSkillSlot <= 5)
                {
                    SkillTrigger st = liveHero.Skill.GetSkill((HeroSkillLocation)r.RootSkillSlot);
                    if (st != null && string.Equals(st.GetType().Name, r.RootSkillKey, StringComparison.Ordinal))
                    {
                        ImpactReport up = _mod.Predictor.PredictSkillUpgrade(DewPlayer.local, st, st.level + 1);
                        if (up != null && up.WholeBuildDpsPercent.HasValue)
                        {
                            float p = up.WholeBuildDpsPercent.Value;
                            sb.AppendFormat("\n<color=#ffd65c>▲ +1 {0}:</color> <color={1}><b>{2}</b></color> {3}",
                                Loc.T("级", "Lv"),
                                p >= 0f ? "#70eb8f" : "#ff7a73",
                                p.ToString("+0.#;-0.#;0") + "%",
                                Loc.T("整套 DPS", "Build DPS"));
                        }
                    }
                }
            }
            else if (e.SupportRow != null)
            {
                SupportRow s = e.SupportRow;
                sb.AppendFormat(
                    "{0} {1} ({2} {3})\n{4} {5} · {6} {7}\n{8} {9}",
                    Loc.T("有效治疗", "Heal"), UiFactory.FormatAmount(s.EffectiveHeal),
                    Loc.T("过量", "Over"), UiFactory.FormatAmount(s.Overheal),
                    Loc.T("护盾", "Shield"), UiFactory.FormatAmount(s.ShieldGranted),
                    Loc.T("实吸", "Abs"), UiFactory.FormatAmount(s.ShieldAbsorbed),
                    Loc.T("承伤", "Taken"), UiFactory.FormatAmount(s.DamageTaken));
            }
            _hoverBody.text = sb.ToString();
            if (_hoverCard.activeSelf) PositionHoverCard();
        }

        private static void AppendScaleTerm(StringBuilder sb, string label, float ratio)
        {
            if (ratio < 0.04f) return;
            sb.Append(label).Append(' ').Append(Mathf.RoundToInt(ratio * 100f)).Append("%  ");
        }

        private List<Entry> BuildEntries(ModConfig cfg, ScopeSummary sum, bool isSupport, Hero liveHero)
        {
            List<Entry> list = new List<Entry>();
            float combatSec = Math.Max(1f, sum.ActiveCombatSeconds);

            if (isSupport)
            {
                List<SupportRow> rows = _mod.Combat.GetSupportRows(cfg.PinnedScope, 30);
                float total = 0f;
                for (int i = 0; i < rows.Count; i++) total += rows[i].TotalValue;
                total = Math.Max(1f, total);
                for (int i = 0; i < rows.Count; i++)
                {
                    SupportRow r = rows[i];
                    if (r.TotalValue <= 0.01f) continue;
                    Entry e = new Entry();
                    e.Label = r.DisplayName(false);
                    e.Value = r.TotalValue;
                    e.Share = r.TotalValue / total;
                    e.Sub = string.Format(
                        "{0} {1} · {2} {3} · {4} {5}",
                        Loc.T("疗", "H"), UiFactory.FormatAmount(r.EffectiveHeal),
                        Loc.T("盾", "S"), UiFactory.FormatAmount(r.ShieldGranted),
                        Loc.T("伤", "T"), UiFactory.FormatAmount(r.DamageTaken));
                    e.S0 = r.EffectiveHeal / r.TotalValue;
                    e.S1 = r.ShieldGranted / r.TotalValue;
                    e.S2 = r.ShieldAbsorbed / r.TotalValue;
                    e.S3 = r.DamageTaken / r.TotalValue;
                    e.SupportRow = r;
                    Hero supOwnerHero = ResolveHeroForPlayerKey(r.PlayerKey, liveHero);
                    e.IconInfo = r.IsTakenRow
                        ? new UiIconInfo { RarityColor = r.IsSelfDamage ? UiTheme.Gold : UiTheme.Negative, FallbackGlyph = Loc.T("防", "D") }
                        : UiIconCache.ResolveSkill(!string.IsNullOrEmpty(r.SkillKey) ? r.SkillKey : r.TechnicalName, r.SkillConfigIndex, supOwnerHero);
                    list.Add(e);
                }
                return list;
            }

            bool causalBar = cfg.HudBarColorMode == HudBarColorModes.Causal;
            List<CausalSlotRow> slots = _mod.Combat.GetSlotRows(cfg.PinnedScope, 30);
            float denom = Math.Max(1f, sum.EffectiveDamage);
            bool multiPlayer = HasMultiplePlayers(slots);
            for (int i = 0; i < slots.Count; i++)
            {
                CausalSlotRow r = slots[i];
                if (r.TotalDamage <= 0.01f) continue;
                Entry e = new Entry();
                e.Label = r.DisplayName(multiPlayer && cfg.IncludePlayerName);
                e.Value = r.TotalDamage;
                e.Share = r.TotalDamage / denom;
                e.Sub = string.Format(
                    "{0} {1} · {2} {3} · {4} {5} · {6}/s",
                    Loc.T("直", "D"), UiFactory.FormatAmount(r.DirectDamage),
                    Loc.T("链", "C"), UiFactory.FormatAmount(r.RatioChainDamage),
                    Loc.T("触", "P"), UiFactory.FormatAmount(r.IndependentProcDamage),
                    UiFactory.FormatAmount(r.TotalDamage / combatSec));
                float tot = Math.Max(1f, r.TotalDamage);
                if (causalBar)
                {
                    e.S0 = r.DirectDamage / tot;
                    e.S1 = r.RatioChainDamage / tot;
                    e.S2 = r.IndependentProcDamage / tot;
                    e.S3 = 0f;
                }
                else
                {
                    e.S0 = r.PhysicalDamage / tot;
                    e.S1 = r.MagicDamage / tot;
                    e.S2 = r.PureDamage / tot;
                    e.S3 = r.OtherDamage / tot;
                }
                e.SlotRow = r;
                Hero ownerHero = ResolveHeroForPlayerKey(r.PlayerKey, liveHero);
                e.IconInfo = UiIconCache.ResolveSkill(r.RootSkillKey, r.RootSkillConfigIndex, ownerHero);
                list.Add(e);
            }
            return list;
        }

        internal static Hero ResolveHeroForPlayerKey(string playerKey, Hero fallbackLocalHero)
        {
            try
            {
                if (DewPlayer.gamePlayers != null && !string.IsNullOrEmpty(playerKey))
                {
                    for (int i = 0; i < DewPlayer.gamePlayers.Count; i++)
                    {
                        DewPlayer p = DewPlayer.gamePlayers[i];
                        if (p != null && p.hero != null && string.Equals(IdentityResolver.PlayerKey(p), playerKey, StringComparison.Ordinal))
                        {
                            return p.hero;
                        }
                    }
                }
                if (!string.IsNullOrEmpty(playerKey) && DewPlayer.local != null
                    && !string.Equals(IdentityResolver.PlayerKey(DewPlayer.local), playerKey, StringComparison.Ordinal))
                {
                    return null;
                }
            }
            catch
            {
            }
            return fallbackLocalHero;
        }

        private void EnsurePool(int count)
        {
            ModConfig cfg = _mod.Config;
            while (_pool.Count < count)
            {
                int idx = _pool.Count;
                GameObject go = UiFactory.Card("Row" + idx, _rowsParent, UiTheme.SurfaceCard, true);
                HorizontalLayoutGroup hl = go.AddComponent<HorizontalLayoutGroup>();
                hl.spacing = 7f;
                hl.padding = new RectOffset(6, 7, 4, 4);
                hl.childAlignment = TextAnchor.MiddleLeft;
                hl.childControlWidth = true;
                hl.childControlHeight = true;
                hl.childForceExpandWidth = false;
                hl.childForceExpandHeight = false;

                HudRow r = new HudRow();
                r.Root = go;
                r.Bg = go.GetComponent<Image>();
                r.Layout = UiFactory.SetLayout(go, -1f, Math.Max(54f, cfg.PanelRowHeight), 1f, 0f);

                UiFactory.IconBadge(go.transform, 30f, out r.IconBorder, out r.Icon, out r.IconGlyph);

                GameObject body = UiFactory.Vertical("Body", go.transform, 2f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(body, -1f, -1f, 1f, 0f);

                float mainFont = Math.Max(11f, cfg.PanelFontSize - 1f);
                float subFont = Math.Max(9.5f, cfg.PanelSubFontSize - 0.5f);

                GameObject top = UiFactory.Horizontal("Top", body.transform, 6f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(top, -1f, 19f, 1f, 0f);
                r.Name = UiFactory.Text("Name", top.transform, string.Empty, mainFont, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
                r.Name.enableAutoSizing = true;
                r.Name.fontSizeMin = 9f;
                r.Name.fontSizeMax = mainFont;
                UiFactory.SetLayout(r.Name.gameObject, -1f, -1f, 1f, 0f);
                r.Value = UiFactory.Text("Val", top.transform, string.Empty, mainFont, TextAlignmentOptions.MidlineRight, UiTheme.Gold, false, false);
                r.Value.enableAutoSizing = true;
                r.Value.fontSizeMin = 9f;
                r.Value.fontSizeMax = mainFont;
                UiFactory.SetLayout(r.Value.gameObject, 66f, -1f, 0f, 0f);

                GameObject sub = UiFactory.Horizontal("Sub", body.transform, 6f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(sub, -1f, 18f, 1f, 0f);
                r.Sub = UiFactory.Text("SubText", sub.transform, string.Empty, subFont, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
                r.Sub.enableAutoSizing = true;
                r.Sub.fontSizeMin = 8f;
                r.Sub.fontSizeMax = subFont;
                UiFactory.SetLayout(r.Sub.gameObject, -1f, -1f, 1f, 0f);
                r.Share = UiFactory.Text("Share", sub.transform, string.Empty, subFont, TextAlignmentOptions.MidlineRight, UiTheme.TextMuted, false, false);
                r.Share.enableAutoSizing = true;
                r.Share.fontSizeMin = 8f;
                r.Share.fontSizeMax = subFont;
                UiFactory.SetLayout(r.Share.gameObject, 44f, -1f, 0f, 0f);

                UiFactory.SegmentBar(body.transform, 3.5f, out r.Segs, new[] { UiTheme.CausalDirect, UiTheme.CausalChain, UiTheme.CausalProc, UiTheme.Other });

                r.Hover = go.AddComponent<HudRowHoverTrigger>();
                int capturedIdx = idx;
                r.Hover.OnEnter = delegate { ShowHoverPreviewForRow(capturedIdx); };
                r.Hover.OnExit = delegate
                {
                    if (_hoveredIndex == capturedIdx) HideHoverPreview();
                };
                r.Hover.OnClick = delegate { HandleRowClick(capturedIdx); };

                _pool.Add(r);
            }
        }

        private static void BindRow(HudRow row, Entry e, int idx, bool isSupport, ModConfig cfg)
        {
            row.Bg.color = idx % 2 == 0 ? UiTheme.SurfaceCard : UiTheme.SurfaceCardAlt;
            UiFactory.ApplyIcon(row.IconBorder, row.Icon, row.IconGlyph, e.IconInfo);
            row.Name.text = (idx + 1) + ". " + UiFactory.Trim(e.Label, cfg.SourceMaxCharacters);
            row.Value.text = UiFactory.FormatAmount(e.Value);
            row.Sub.text = e.Sub;
            row.Share.text = Mathf.RoundToInt(e.Share * 100f) + "%";

            Color[] cols;
            if (isSupport)
            {
                cols = new[] { UiTheme.Heal, UiTheme.Shield, UiTheme.Accent, UiTheme.Negative };
            }
            else if (cfg.HudBarColorMode == HudBarColorModes.Causal)
            {
                cols = new[] { UiTheme.CausalDirect, UiTheme.CausalChain, UiTheme.CausalProc, UiTheme.Other };
            }
            else
            {
                cols = new[] { UiTheme.Physical, UiTheme.Magic, UiTheme.Pure, UiTheme.Other };
            }

            float[] fracs = { e.S0, e.S1, e.S2, e.S3 };
            float cursor = 0f;
            float rowShare = Mathf.Clamp01(e.Share);
            for (int i = 0; i < 4; i++)
            {
                row.Segs[i].GetComponent<Image>().color = cols[i];
                float w = rowShare * Math.Max(0f, fracs[i]);
                UiFactory.SetSegment(row.Segs[i], cursor, cursor + w);
                cursor += w;
            }
        }

        public void RefreshButtons()
        {
            int si = ScopeKeys.ToIndex(_mod.Config.PinnedScope);
            for (int i = 0; i < 3; i++) UiFactory.SetButtonSelected(_scopeButtons[i], i == si);

            UiFactory.SetButtonText(_modeBtn, HudModes.Label(_mod.Config.HudMode));
            UiFactory.SetButtonSelected(_modeBtn, _mod.Config.HudMode != HudModes.Standard);

            UiFactory.SetButtonText(_lockBtn, _mod.Config.HudLocked ? Loc.T("锁", "L") : Loc.T("拖", "D"));
            UiFactory.SetButtonSelected(_lockBtn, _mod.Config.HudLocked);

            UiFactory.SetButtonText(_openBtn, UiFactory.ShortKeyName(_mod.Config.ToggleWindowKey));
        }

        private static bool HasMultiplePlayers(List<CausalSlotRow> rowsOrSlots)
        {
            string first = null;
            for (int i = 0; i < rowsOrSlots.Count; i++)
            {
                string pk = rowsOrSlots[i].PlayerKey;
                if (string.IsNullOrEmpty(pk) || pk == "environment") continue;
                if (first == null) first = pk;
                else if (first != pk) return true;
            }
            return false;
        }
    }
}
