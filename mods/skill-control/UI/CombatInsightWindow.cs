using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsSkillControl
{
    internal sealed class CombatInsightWindow
    {
        private const int TabCausality = 0;
        private const int TabAdvisor = 1;
        private const int TabSupport = 2;
        private const int TabSkillControl = 3;
        private const int TabSettings = 4;

        private readonly ShapeOfDreamsSkillControl _mod;
        private readonly RectTransform _canvasRect;
        private readonly GameObject _root;
        private readonly RectTransform _rect;
        private readonly Image _bg;
        private readonly RuntimeWindowDragHandle _drag;

        private readonly TextMeshProUGUI _title;
        private readonly TextMeshProUGUI _status;
        private readonly Button[] _scopeButtons = new Button[3];
        private readonly Button[] _tabButtons = new Button[5];
        private readonly Button _resetBtn;
        private readonly Button _closeBtn;
        private readonly Button _saveBtn;
        private readonly GameObject[] _pages = new GameObject[5];

        // Tab 0: Build Causality Master-Detail + Encounter History + Diagnostic Radar
        private readonly TextMeshProUGUI _kpiLblDmg;
        private readonly TextMeshProUGUI _kpiLblDps;
        private readonly TextMeshProUGUI _kpiLblCrit;
        private readonly TextMeshProUGUI _kpiLblDef;
        private readonly TextMeshProUGUI _sparkTitle;
        private readonly TextMeshProUGUI _kpiDmgVal;
        private readonly TextMeshProUGUI _kpiDmgSub;
        private readonly TextMeshProUGUI _kpiDpsVal;
        private readonly TextMeshProUGUI _kpiDpsSub;
        private readonly TextMeshProUGUI _kpiCritVal;
        private readonly TextMeshProUGUI _kpiCritSub;
        private readonly TextMeshProUGUI _kpiDefVal;
        private readonly TextMeshProUGUI _kpiDefSub;
        private readonly DpsSparklineGraphic _kpiSpark;
        private readonly TextMeshProUGUI _kpiSparkPeak;
        private readonly float[] _timelineBuf = new float[30];

        private readonly GameObject _encounterStrip;
        private readonly List<GameObject> _encounterChips = new List<GameObject>();
        private int _selectedEncounterId = -1; // -1 = live scope

        private readonly GameObject _diagCard;
        private readonly Transform _diagRow;
        private readonly List<GameObject> _diagPills = new List<GameObject>();

        private readonly Transform _leftContent;
        private readonly Transform _rightContent;
        private readonly GameObject _playerFilterRow;
        private readonly List<Button> _playerFilterButtons = new List<Button>();
        private readonly GameObject _allSummaryCard;
        private readonly TextMeshProUGUI _allSummaryLabel;
        private readonly TextMeshProUGUI _allSummaryValue;
        private readonly List<SlotCardView> _slotPool = new List<SlotCardView>();
        private readonly TextMeshProUGUI _leftEmptyNote;

        private readonly GameObject _slotHeroCard;
        private readonly Image _heroIconBorder;
        private readonly Image _heroIcon;
        private readonly TextMeshProUGUI _heroIconGlyph;
        private readonly TextMeshProUGUI _heroName;
        private readonly TextMeshProUGUI _heroSub;
        private readonly RectTransform[] _heroCausalSegs;
        private readonly TextMeshProUGUI _heroLegend;

        private readonly GameObject _scalingCard;
        private readonly TextMeshProUGUI _scalingTitle;
        private readonly RectTransform[] _scalingSegs;
        private readonly TextMeshProUGUI _scalingLegend;

        private readonly TextMeshProUGUI _sourcesHeader;
        private readonly List<SourceCardView> _sourcePool = new List<SourceCardView>();
        private readonly GameObject _modHeaderRow;
        private readonly TextMeshProUGUI _modHeaderTitle;
        private readonly Button _modSortShapBtn;
        private readonly Button _modSortCfBtn;
        private readonly List<ModifierCardView> _modPool = new List<ModifierCardView>();
        private readonly TextMeshProUGUI _rightEmptyNote;

        private readonly List<CausalSlotRow> _cachedSlots = new List<CausalSlotRow>();
        private string _selectedPlayerFilter = string.Empty;
        private int _selectedSlotIndex = -1;

        // Tab 1: Upgrade Advisor + Free Socket Optimizer + Dust ROI
        private readonly TextMeshProUGUI _advisorHint;
        private readonly Button _advSortDpsBtn;
        private readonly Button _advSortRoiBtn;
        private readonly Button _advStep50Btn;
        private readonly Button _advStep100Btn;
        private readonly Button _advRefreshBtn;
        private readonly Transform _advisorContent;
        private readonly TextMeshProUGUI _swapHeader;
        private readonly List<SwapCardView> _swapPool = new List<SwapCardView>();
        private readonly TextMeshProUGUI _advCalHeader;
        private readonly List<AdvisorCardView> _advisorPool = new List<AdvisorCardView>();
        private readonly TextMeshProUGUI _advColdHeader;
        private readonly TextMeshProUGUI _advisorEmptyNote;

        // Tab 2: Survival & Support (2-column pooled)
        private readonly TextMeshProUGUI _supportSummary;
        private readonly Transform _supLeftContent;
        private readonly Transform _supRightContent;
        private readonly TextMeshProUGUI _supLeftHeader;
        private readonly TextMeshProUGUI _supRightHeader;
        private readonly List<SupportCardView> _supLeftPool = new List<SupportCardView>();
        private readonly List<SupportCardView> _supRightPool = new List<SupportCardView>();
        private readonly TextMeshProUGUI _supLeftEmpty;
        private readonly TextMeshProUGUI _supRightEmpty;

        // Tab 3 & Tab 4
        private readonly TextMeshProUGUI _skillStats;
        private readonly Button _clearSkillBtn;
        private readonly Transform _skillContent;
        private readonly Transform _settingsContent;
        private readonly List<ControlBinding> _bindings = new List<ControlBinding>();
        private bool _suppressControls;
        private int _activeTab = TabCausality;
        private bool _skillBuilt;
        private bool _settingsBuilt;

        // Hotkey capture state
        private int _capturingHotkeyKind; // 0 = none, 1 = toggle window, 2 = reset stats
        private Button _hkToggleBtn;
        private Button _hkResetBtn;

        private sealed class ControlBinding { public Action Refresh; }

        private sealed class SlotCardView
        {
            public GameObject Root;
            public Image Bg;
            public Image IconBorder;
            public Image Icon;
            public TextMeshProUGUI Glyph;
            public TextMeshProUGUI Name;
            public TextMeshProUGUI Val;
            public TextMeshProUGUI Sub;
            public TextMeshProUGUI Share;
            public RectTransform[] Segs;
        }

        private sealed class SourceCardView
        {
            public GameObject Root;
            public Image Bg;
            public Image IconBorder;
            public Image Icon;
            public TextMeshProUGUI Glyph;
            public TextMeshProUGUI Left;
            public TextMeshProUGUI Right;
            public TextMeshProUGUI Sub;
            public RectTransform[] Segs;
        }

        private sealed class ModifierCardView
        {
            public GameObject Root;
            public Image Bg;
            public Image IconBorder;
            public Image Icon;
            public TextMeshProUGUI Glyph;
            public TextMeshProUGUI Left;
            public TextMeshProUGUI Right;
            public TextMeshProUGUI Sub;
            public Image FillImg;
            public RectTransform FillRt;
        }

        private sealed class SwapCardView
        {
            public GameObject Root;
            public Image IconBorder;
            public Image Icon;
            public TextMeshProUGUI Glyph;
            public TextMeshProUGUI Title;
            public TextMeshProUGUI Sub;
            public TextMeshProUGUI Gain;
        }

        private sealed class AdvisorCardView
        {
            public GameObject Root;
            public Image Bg;
            public Outline Outline;
            public TextMeshProUGUI Rank;
            public Image IconBorder;
            public Image Icon;
            public TextMeshProUGUI Glyph;
            public TextMeshProUGUI Title;
            public TextMeshProUGUI Details;
            public RectTransform[] BarSegs;
            public Image BarImg;
            public TextMeshProUGUI Score;
            public TextMeshProUGUI ScoreSub;
        }

        private sealed class SupportCardView
        {
            public GameObject Root;
            public Image Bg;
            public Image IconBorder;
            public Image Icon;
            public TextMeshProUGUI Glyph;
            public TextMeshProUGUI Left;
            public TextMeshProUGUI Right;
            public TextMeshProUGUI Sub;
            public RectTransform[] Segs;
        }

        public Action<bool> VisibilityChanged;

        public bool IsVisible { get { return _root != null && _root.activeSelf; } }
        public bool IsCapturingHotkey { get { return _capturingHotkeyKind != 0; } }

        public CombatInsightWindow(ShapeOfDreamsSkillControl mod, Transform canvasParent, RectTransform canvasRect)
        {
            _mod = mod;
            _canvasRect = canvasRect;

            _root = UiFactory.Panel("CombatInsightWindow", canvasParent, UiTheme.Surface, true, true);
            _rect = _root.GetComponent<RectTransform>();
            _rect.anchorMin = new Vector2(0.5f, 0.5f);
            _rect.anchorMax = new Vector2(0.5f, 0.5f);
            _rect.pivot = new Vector2(0.5f, 0.5f);
            _bg = _root.GetComponent<Image>();
            _root.AddComponent<RectMask2D>();
            Outline outline = _root.AddComponent<Outline>();
            outline.effectColor = UiTheme.Border;
            outline.effectDistance = new Vector2(1f, -1f);

            VerticalLayoutGroup rootVl = _root.AddComponent<VerticalLayoutGroup>();
            rootVl.spacing = 6f;
            rootVl.padding = new RectOffset(14, 14, 8, 12);
            rootVl.childControlWidth = true;
            rootVl.childControlHeight = true;
            rootVl.childForceExpandWidth = true;
            rootVl.childForceExpandHeight = false;

            UiFactory.TopAccentBar(_root.transform, 2.5f);

            // Draggable Header
            GameObject header = UiFactory.Horizontal("Header", _root.transform, 8f, new RectOffset(2, 2, 0, 2), TextAnchor.MiddleLeft);
            UiFactory.SetLayout(header, -1f, 34f, 1f, 0f);
            Image headerHit = header.AddComponent<Image>();
            headerHit.color = new Color(0f, 0f, 0f, 0f);
            headerHit.raycastTarget = true;
            _drag = header.AddComponent<RuntimeWindowDragHandle>();
            _drag.Target = _rect;
            _drag.Bounds = _canvasRect;
            _drag.OnPositionChanged = delegate(Vector2 pos)
            {
                _mod.Config.HasDetailWindowPosition = true;
                _mod.Config.DetailWindowPositionX = pos.x;
                _mod.Config.DetailWindowPositionY = pos.y;
            };

            _title = UiFactory.Text("Title", header.transform, string.Empty, 17f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            UiFactory.SetLayout(_title.gameObject, -1f, -1f, 1f, 0f);

            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                _scopeButtons[i] = UiFactory.Button("Scope" + i, header.transform, string.Empty, 12f, 78f, 26f, delegate
                {
                    _selectedEncounterId = -1;
                    _mod.Config.DetailScope = ScopeKeys.FromIndex(idx);
                    RefreshButtons();
                    RefreshDynamicData();
                });
            }

            _resetBtn = UiFactory.Button("ResetBtn", header.transform, string.Empty, 12f, 84f, 26f, delegate
            {
                _selectedEncounterId = -1;
                _mod.ResetCombatStats();
                RefreshDynamicData();
            });
            _closeBtn = UiFactory.Button("CloseBtn", header.transform, "×", 17f, 32f, 26f, delegate { SetVisible(false); });

            // 5-Tab Strip
            GameObject tabs = UiFactory.Horizontal("Tabs", _root.transform, 6f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(tabs, -1f, 30f, 1f, 0f);
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                _tabButtons[i] = UiFactory.Button("Tab" + i, tabs.transform, string.Empty, 12.5f, -1f, 28f, delegate { SelectTab(idx); });
            }

            UiFactory.Divider(_root.transform, 1f);

            GameObject body = UiFactory.Rect("Body", _root.transform);
            UiFactory.SetLayout(body, -1f, -1f, 1f, 1f);

            // ---------------- Tab 0: Causality + Encounter History + Diagnostic Radar ----------------
            _pages[TabCausality] = CreatePage("Page_Causality", body.transform);

            GameObject kpiStrip = UiFactory.Horizontal("KpiStrip", _pages[TabCausality].transform, 8f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(kpiStrip, -1f, 74f, 1f, 0f);
            UiFactory.KpiTile(kpiStrip.transform, "Dmg", out _kpiLblDmg, out _kpiDmgVal, out _kpiDmgSub);
            _kpiDmgVal.color = UiTheme.Gold;
            UiFactory.KpiTile(kpiStrip.transform, "Dps", out _kpiLblDps, out _kpiDpsVal, out _kpiDpsSub);
            _kpiDpsVal.color = UiTheme.Accent;
            UiFactory.KpiTile(kpiStrip.transform, "Crit", out _kpiLblCrit, out _kpiCritVal, out _kpiCritSub);
            UiFactory.KpiTile(kpiStrip.transform, "Def", out _kpiLblDef, out _kpiDefVal, out _kpiDefSub);

            GameObject sparkCard = UiFactory.Card("KpiSparkCard", kpiStrip.transform, UiTheme.SurfaceCardAlt, false);
            UiFactory.SetLayout(sparkCard, -1f, -1f, 1.45f, 1f);
            _sparkTitle = UiFactory.Text("SparkLbl", sparkCard.transform, string.Empty, 10.5f, TextAlignmentOptions.TopLeft, UiTheme.TextMuted, false, false);
            _sparkTitle.enableAutoSizing = true;
            _sparkTitle.fontSizeMin = 8.5f;
            _sparkTitle.fontSizeMax = 10.5f;
            RectTransform stRt = _sparkTitle.rectTransform;
            stRt.anchorMin = new Vector2(0f, 1f);
            stRt.anchorMax = new Vector2(0.46f, 1f);
            stRt.pivot = new Vector2(0f, 1f);
            stRt.offsetMin = new Vector2(10f, -19f);
            stRt.offsetMax = new Vector2(-4f, -5f);

            _kpiSparkPeak = UiFactory.Text("SparkPeak", sparkCard.transform, string.Empty, 10.5f, TextAlignmentOptions.TopRight, UiTheme.Accent, false, false);
            _kpiSparkPeak.enableAutoSizing = true;
            _kpiSparkPeak.fontSizeMin = 8.5f;
            _kpiSparkPeak.fontSizeMax = 10.5f;
            RectTransform pkRt = _kpiSparkPeak.rectTransform;
            pkRt.anchorMin = new Vector2(0.46f, 1f);
            pkRt.anchorMax = new Vector2(1f, 1f);
            pkRt.pivot = new Vector2(1f, 1f);
            pkRt.offsetMin = new Vector2(4f, -19f);
            pkRt.offsetMax = new Vector2(-10f, -5f);

            GameObject spGo = UiFactory.Rect("Spark", sparkCard.transform);
            _kpiSpark = spGo.AddComponent<DpsSparklineGraphic>();
            _kpiSpark.raycastTarget = false;
            RectTransform spRt = spGo.GetComponent<RectTransform>();
            spRt.anchorMin = Vector2.zero;
            spRt.anchorMax = Vector2.one;
            spRt.offsetMin = new Vector2(8f, 6f);
            spRt.offsetMax = new Vector2(-8f, -22f);

            // Encounter History Chip Strip (auto-hidden when zero archived encounters)
            _encounterStrip = UiFactory.Horizontal("EncounterStrip", _pages[TabCausality].transform, 6f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(_encounterStrip, -1f, 24f, 1f, 0f);
            _encounterStrip.SetActive(false);

            // Diagnostic Radar Bar (auto-hidden when empty or disabled)
            _diagCard = UiFactory.Card("DiagRadar", _pages[TabCausality].transform, new Color(0.055f, 0.085f, 0.120f, 0.90f), false);
            UiFactory.SetLayout(_diagCard, -1f, 28f, 1f, 0f);
            HorizontalLayoutGroup dhl = _diagCard.AddComponent<HorizontalLayoutGroup>();
            dhl.spacing = 6f;
            dhl.padding = new RectOffset(8, 8, 3, 3);
            dhl.childAlignment = TextAnchor.MiddleLeft;
            dhl.childControlWidth = true;
            dhl.childControlHeight = true;
            dhl.childForceExpandWidth = false;
            dhl.childForceExpandHeight = true;
            _diagRow = _diagCard.transform;
            _diagCard.SetActive(false);

            GameObject split = UiFactory.Horizontal("Split", _pages[TabCausality].transform, 10f, null, TextAnchor.UpperLeft);
            UiFactory.SetLayout(split, -1f, -1f, 1f, 1f);

            GameObject leftPane = UiFactory.Card("LeftPane", split.transform, new Color(0.036f, 0.050f, 0.074f, 0.85f), false);
            UiFactory.SetLayout(leftPane, -1f, -1f, 0.39f, 1f);
            VerticalLayoutGroup lvl = leftPane.AddComponent<VerticalLayoutGroup>();
            lvl.padding = new RectOffset(8, 8, 8, 8);
            lvl.spacing = 4f;
            lvl.childControlWidth = true;
            lvl.childControlHeight = true;
            lvl.childForceExpandWidth = true;
            lvl.childForceExpandHeight = true;
            GameObject leftScroll = UiFactory.ScrollView(leftPane.transform, "LeftScroll", out _leftContent);
            UiFactory.SetLayout(leftScroll, -1f, -1f, 1f, 1f);

            _playerFilterRow = UiFactory.Horizontal("PlayerFilter", _leftContent, 4f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(_playerFilterRow, -1f, 26f, 1f, 0f);
            _playerFilterRow.SetActive(false);

            _allSummaryCard = UiFactory.Card("AllSummaryCard", _leftContent, UiTheme.SurfaceSelected, true);
            UiFactory.SetLayout(_allSummaryCard, -1f, 44f, 1f, 0f);
            Button allBtn = _allSummaryCard.AddComponent<Button>();
            allBtn.targetGraphic = _allSummaryCard.GetComponent<Image>();
            ColorBlock acb = allBtn.colors;
            acb.normalColor = Color.white;
            acb.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
            acb.pressedColor = Color.white;
            acb.fadeDuration = 0.04f;
            allBtn.colors = acb;
            allBtn.onClick.AddListener(delegate { _selectedSlotIndex = -1; RefreshCausalityPage(); });
            HorizontalLayoutGroup ahl = _allSummaryCard.AddComponent<HorizontalLayoutGroup>();
            ahl.spacing = 8f;
            ahl.padding = new RectOffset(10, 10, 6, 6);
            ahl.childAlignment = TextAnchor.MiddleLeft;
            ahl.childControlWidth = true;
            ahl.childControlHeight = true;
            ahl.childForceExpandWidth = false;
            _allSummaryLabel = UiFactory.Text("Lbl", _allSummaryCard.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, true, false);
            _allSummaryLabel.enableAutoSizing = true;
            _allSummaryLabel.fontSizeMin = 9.5f;
            _allSummaryLabel.fontSizeMax = 12f;
            UiFactory.SetLayout(_allSummaryLabel.gameObject, -1f, -1f, 1f, 0f);
            _allSummaryValue = UiFactory.Text("Val", _allSummaryCard.transform, "0", 13f, TextAlignmentOptions.MidlineRight, UiTheme.Gold, false, false);
            UiFactory.SetLayout(_allSummaryValue.gameObject, 68f, -1f, 0f, 0f);

            _leftEmptyNote = UiFactory.Text("LeftEmpty", _leftContent, string.Empty, 12f, TextAlignmentOptions.Center, UiTheme.TextMuted, false, true);
            UiFactory.SetLayout(_leftEmptyNote.gameObject, -1f, 36f, 1f, 0f);

            GameObject rightPane = UiFactory.Card("RightPane", split.transform, new Color(0.036f, 0.050f, 0.074f, 0.85f), false);
            UiFactory.SetLayout(rightPane, -1f, -1f, 0.61f, 1f);
            VerticalLayoutGroup rvl = rightPane.AddComponent<VerticalLayoutGroup>();
            rvl.padding = new RectOffset(10, 10, 8, 8);
            rvl.spacing = 4f;
            rvl.childControlWidth = true;
            rvl.childControlHeight = true;
            rvl.childForceExpandWidth = true;
            rvl.childForceExpandHeight = true;
            GameObject rightScroll = UiFactory.ScrollView(rightPane.transform, "RightScroll", out _rightContent);
            UiFactory.SetLayout(rightScroll, -1f, -1f, 1f, 1f);

            // Pooled Right Detail Widgets
            _slotHeroCard = UiFactory.Card("SlotHeroCard", _rightContent, UiTheme.SurfaceCardAlt, false);
            UiFactory.SetLayout(_slotHeroCard, -1f, 84f, 1f, 0f);
            VerticalLayoutGroup hvl = _slotHeroCard.AddComponent<VerticalLayoutGroup>();
            hvl.spacing = 6f;
            hvl.padding = new RectOffset(12, 12, 10, 10);
            hvl.childControlWidth = true;
            hvl.childControlHeight = true;
            hvl.childForceExpandWidth = true;
            hvl.childForceExpandHeight = false;
            GameObject head = UiFactory.Horizontal("Head", _slotHeroCard.transform, 10f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(head, -1f, 40f, 1f, 0f);
            UiFactory.IconBadge(head.transform, 38f, out _heroIconBorder, out _heroIcon, out _heroIconGlyph);
            GameObject meta = UiFactory.Vertical("Meta", head.transform, 1f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(meta, -1f, 38f, 1f, 0f);
            _heroName = UiFactory.Text("Name", meta.transform, string.Empty, 15.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, true, false);
            _heroSub = UiFactory.Text("Sub", meta.transform, string.Empty, 11.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
            UiFactory.SegmentBar(_slotHeroCard.transform, 8f, out _heroCausalSegs, new[] { UiTheme.CausalDirect, UiTheme.CausalChain, UiTheme.CausalProc });
            _heroLegend = UiFactory.Text("CausalLegend", _slotHeroCard.transform, string.Empty, 11f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            _slotHeroCard.SetActive(false);

            _scalingCard = UiFactory.Card("ScalingCard", _rightContent, UiTheme.SurfaceCard, false);
            UiFactory.SetLayout(_scalingCard, -1f, 66f, 1f, 0f);
            VerticalLayoutGroup svl = _scalingCard.AddComponent<VerticalLayoutGroup>();
            svl.spacing = 4f;
            svl.padding = new RectOffset(12, 12, 8, 8);
            svl.childControlWidth = true;
            svl.childControlHeight = true;
            svl.childForceExpandWidth = true;
            svl.childForceExpandHeight = false;
            _scalingTitle = UiFactory.Text("Title", _scalingCard.transform, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            Color[] scColors = { UiTheme.ScaleBase, UiTheme.ScaleLevel, UiTheme.ScaleAd, UiTheme.ScaleAp, UiTheme.ScaleArmor, UiTheme.ScaleHp, UiTheme.ScaleCrit };
            UiFactory.SegmentBar(_scalingCard.transform, 7f, out _scalingSegs, scColors);
            _scalingLegend = UiFactory.Text("Legend", _scalingCard.transform, string.Empty, 10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            _scalingCard.SetActive(false);

            _sourcesHeader = UiFactory.Text("SourcesHeader", _rightContent, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            UiFactory.SetLayout(_sourcesHeader.gameObject, -1f, 22f, 1f, 0f);

            _modHeaderRow = UiFactory.Horizontal("ModHeader", _rightContent, 6f, new RectOffset(2, 2, 6, 2), TextAnchor.MiddleLeft);
            UiFactory.SetLayout(_modHeaderRow, -1f, 26f, 1f, 0f);
            _modHeaderTitle = UiFactory.Text("Title", _modHeaderRow.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            UiFactory.SetLayout(_modHeaderTitle.gameObject, -1f, -1f, 1f, 0f);
            _modSortShapBtn = UiFactory.Button("SortShap", _modHeaderRow.transform, string.Empty, 11f, 112f, 22f, delegate
            {
                _mod.Config.AttributionSortMode = AttributionSortModes.Shapley;
                RefreshCausalityPage();
            });
            _modSortCfBtn = UiFactory.Button("SortCf", _modHeaderRow.transform, string.Empty, 11f, 136f, 22f, delegate
            {
                _mod.Config.AttributionSortMode = AttributionSortModes.Counterfactual;
                RefreshCausalityPage();
            });

            _rightEmptyNote = UiFactory.Text("RightEmpty", _rightContent, string.Empty, 12f, TextAlignmentOptions.Center, UiTheme.TextMuted, false, true);
            UiFactory.SetLayout(_rightEmptyNote.gameObject, -1f, 36f, 1f, 0f);

            // ---------------- Tab 1: Upgrade Advisor + Free Socket Optimizer + Dust ROI ----------------
            _pages[TabAdvisor] = CreatePage("Page_Advisor", body.transform);
            GameObject advTop = UiFactory.Horizontal("AdvTop", _pages[TabAdvisor].transform, 6f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(advTop, -1f, 32f, 1f, 0f);
            _advisorHint = UiFactory.Text("AdvHint", advTop.transform, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
            UiFactory.SetLayout(_advisorHint.gameObject, -1f, -1f, 1f, 0f);

            _advSortDpsBtn = UiFactory.Button("SortDps", advTop.transform, string.Empty, 11.5f, 94f, 26f, delegate
            {
                _mod.Config.AdvisorSortMode = AdvisorSortModes.BuildDps;
                RefreshButtons();
                RefreshAdvisorPage();
            });
            _advSortRoiBtn = UiFactory.Button("SortRoi", advTop.transform, string.Empty, 11.5f, 98f, 26f, delegate
            {
                _mod.Config.AdvisorSortMode = AdvisorSortModes.DustRoi;
                RefreshButtons();
                RefreshAdvisorPage();
            });
            _advStep50Btn = UiFactory.Button("Step50", advTop.transform, "+50%", 11.5f, 64f, 26f, delegate
            {
                _mod.Config.AdvisorGemQualityStep = 50;
                RefreshButtons();
                RefreshAdvisorPage();
            });
            _advStep100Btn = UiFactory.Button("Step100", advTop.transform, "+100%", 11.5f, 70f, 26f, delegate
            {
                _mod.Config.AdvisorGemQualityStep = 100;
                RefreshButtons();
                RefreshAdvisorPage();
            });
            _advRefreshBtn = UiFactory.Button("AdvRefresh", advTop.transform, string.Empty, 11.5f, 104f, 26f, delegate { RefreshAdvisorPage(); });

            GameObject advScroll = UiFactory.ScrollView(_pages[TabAdvisor].transform, "AdvisorScroll", out _advisorContent);
            UiFactory.SetLayout(advScroll, -1f, -1f, 1f, 1f);
            _swapHeader = UiFactory.Text("SwapHeader", _advisorContent, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Gold, true, false);
            UiFactory.SetLayout(_swapHeader.gameObject, -1f, 22f, 1f, 0f);
            _swapHeader.gameObject.SetActive(false);
            _advCalHeader = UiFactory.Text("CalHeader", _advisorContent, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            UiFactory.SetLayout(_advCalHeader.gameObject, -1f, 22f, 1f, 0f);
            _advCalHeader.gameObject.SetActive(false);
            _advColdHeader = UiFactory.Text("ColdHeader", _advisorContent, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, true, false);
            UiFactory.SetLayout(_advColdHeader.gameObject, -1f, 22f, 1f, 0f);
            _advColdHeader.gameObject.SetActive(false);
            _advisorEmptyNote = UiFactory.Text("AdvEmpty", _advisorContent, string.Empty, 12f, TextAlignmentOptions.Center, UiTheme.TextMuted, false, true);
            UiFactory.SetLayout(_advisorEmptyNote.gameObject, -1f, 36f, 1f, 0f);

            // ---------------- Tab 2: Survival & Support (2-column pooled) ----------------
            _pages[TabSupport] = CreatePage("Page_Support", body.transform);
            GameObject supHeadCard = UiFactory.Card("SupSummaryCard", _pages[TabSupport].transform, UiTheme.SurfaceCardAlt, false);
            UiFactory.SetLayout(supHeadCard, -1f, 52f, 1f, 0f);
            _supportSummary = UiFactory.Text("SupportSummary", supHeadCard.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, true);
            UiFactory.Stretch(_supportSummary.rectTransform, 12f, 6f);

            GameObject supCols = UiFactory.Horizontal("SupCols", _pages[TabSupport].transform, 10f, null, TextAnchor.UpperLeft);
            UiFactory.SetLayout(supCols, -1f, -1f, 1f, 1f);

            GameObject supL = UiFactory.Card("SupOutput", supCols.transform, new Color(0.036f, 0.050f, 0.074f, 0.85f), false);
            UiFactory.SetLayout(supL, -1f, -1f, 0.5f, 1f);
            VerticalLayoutGroup slvl = supL.AddComponent<VerticalLayoutGroup>();
            slvl.padding = new RectOffset(8, 8, 8, 8);
            slvl.spacing = 4f;
            slvl.childControlWidth = true;
            slvl.childControlHeight = true;
            slvl.childForceExpandWidth = true;
            slvl.childForceExpandHeight = true;
            GameObject supLScroll = UiFactory.ScrollView(supL.transform, "SupLScroll", out _supLeftContent);
            UiFactory.SetLayout(supLScroll, -1f, -1f, 1f, 1f);
            _supLeftHeader = UiFactory.Text("SupLHeader", _supLeftContent, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            UiFactory.SetLayout(_supLeftHeader.gameObject, -1f, 22f, 1f, 0f);
            _supLeftEmpty = UiFactory.Text("SupLEmpty", _supLeftContent, string.Empty, 12f, TextAlignmentOptions.Center, UiTheme.TextMuted, false, true);
            UiFactory.SetLayout(_supLeftEmpty.gameObject, -1f, 36f, 1f, 0f);

            GameObject supR = UiFactory.Card("SupDefense", supCols.transform, new Color(0.036f, 0.050f, 0.074f, 0.85f), false);
            UiFactory.SetLayout(supR, -1f, -1f, 0.5f, 1f);
            VerticalLayoutGroup srvl = supR.AddComponent<VerticalLayoutGroup>();
            srvl.padding = new RectOffset(8, 8, 8, 8);
            srvl.spacing = 4f;
            srvl.childControlWidth = true;
            srvl.childControlHeight = true;
            srvl.childForceExpandWidth = true;
            srvl.childForceExpandHeight = true;
            GameObject supRScroll = UiFactory.ScrollView(supR.transform, "SupRScroll", out _supRightContent);
            UiFactory.SetLayout(supRScroll, -1f, -1f, 1f, 1f);
            _supRightHeader = UiFactory.Text("SupRHeader", _supRightContent, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            UiFactory.SetLayout(_supRightHeader.gameObject, -1f, 22f, 1f, 0f);
            _supRightEmpty = UiFactory.Text("SupREmpty", _supRightContent, string.Empty, 12f, TextAlignmentOptions.Center, UiTheme.TextMuted, false, true);
            UiFactory.SetLayout(_supRightEmpty.gameObject, -1f, 36f, 1f, 0f);

            // ---------------- Tab 3: Skill Control ----------------
            _pages[TabSkillControl] = CreatePage("Page_SkillControl", body.transform);
            GameObject skillTop = UiFactory.Card("SkillTop", _pages[TabSkillControl].transform, UiTheme.SurfaceCardAlt, false);
            UiFactory.SetLayout(skillTop, -1f, 38f, 1f, 0f);
            GameObject skillTopRow = UiFactory.Horizontal("Row", skillTop.transform, 8f, new RectOffset(12, 8, 4, 4), TextAnchor.MiddleLeft);
            UiFactory.Stretch(skillTopRow.GetComponent<RectTransform>(), 0f, 0f);
            _skillStats = UiFactory.Text("SkillStats", skillTopRow.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            UiFactory.SetLayout(_skillStats.gameObject, -1f, -1f, 1f, 0f);
            _clearSkillBtn = UiFactory.Button("ClearSkillCounters", skillTopRow.transform, string.Empty, 12f, 104f, 26f, delegate
            {
                _mod.AutoCast.ResetCounters();
                RefreshSkillStatsText();
            });
            GameObject skillScroll = UiFactory.ScrollView(_pages[TabSkillControl].transform, "SkillScroll", out _skillContent);
            UiFactory.SetLayout(skillScroll, -1f, -1f, 1f, 1f);

            // ---------------- Tab 4: Settings ----------------
            _pages[TabSettings] = CreatePage("Page_Settings", body.transform);
            GameObject settingsScroll = UiFactory.ScrollView(_pages[TabSettings].transform, "SettingsScroll", out _settingsContent);
            UiFactory.SetLayout(settingsScroll, -1f, -1f, 1f, 1f);

            // Footer
            UiFactory.Divider(_root.transform, 1f);
            GameObject footer = UiFactory.Horizontal("Footer", _root.transform, 8f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(footer, -1f, 26f, 1f, 0f);
            _status = UiFactory.Text("Status", footer.transform, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
            UiFactory.SetLayout(_status.gameObject, -1f, -1f, 1f, 0f);
            _saveBtn = UiFactory.Button("SaveBtn", footer.transform, string.Empty, 12f, 118f, 24f, delegate
            {
                _mod.SaveConfig();
                _status.text = _mod.Status;
            });

            BuildSkillControlPage();
            BuildSettingsPage();
            RefreshLocalization();
            ApplyVisualSettings();
            SelectTab(TabCausality);
            _root.SetActive(false);
        }

        public void Toggle() { SetVisible(!IsVisible); }

        public void ShowDamagePage()
        {
            SelectTab(TabCausality);
            SetVisible(true);
        }

        public void SetVisible(bool visible)
        {
            if (_root.activeSelf == visible) return;
            _root.SetActive(visible);
            if (!visible) _capturingHotkeyKind = 0;
            if (visible)
            {
                _root.transform.SetAsLastSibling();
                ApplyVisualSettings();
                RefreshControlsFromConfig();
                RefreshDynamicData();
            }
            if (VisibilityChanged != null) VisibilityChanged(visible);
        }

        public void ApplyVisualSettings()
        {
            PollHotkeyCapture();
            ModConfig cfg = _mod.Config;
            cfg.Normalize();
            float maxW = Mathf.Max(760f, _canvasRect.rect.width - 36f);
            float maxH = Mathf.Max(520f, _canvasRect.rect.height - 36f);
            _rect.sizeDelta = new Vector2(Mathf.Min(cfg.DetailWindowWidth, maxW), Mathf.Min(cfg.DetailWindowHeight, maxH));
            if (cfg.HasDetailWindowPosition) _rect.anchoredPosition = new Vector2(cfg.DetailWindowPositionX, cfg.DetailWindowPositionY);
            _drag.ClampToBounds();
            _bg.color = new Color(UiTheme.Surface.r, UiTheme.Surface.g, UiTheme.Surface.b, Mathf.Clamp(cfg.PanelOpacity + 0.06f, 0.88f, 0.99f));
        }

        public void RefreshLocalization()
        {
            _title.text = string.Format(Loc.T("梦境战斗剖析工作台 · {0}", "DREAM COMBAT WORKBENCH · {0}"), ShapeOfDreamsSkillControl.VersionText);
            _kpiLblDmg.text = Loc.T("有效伤害", "Effective Dmg");
            _kpiLblDps.text = Loc.T("活跃 DPS", "Active DPS");
            _kpiLblCrit.text = Loc.T("暴击与命中", "Crit & Hits");
            _kpiLblDef.text = Loc.T("防御抵消", "Mitigated");
            _sparkTitle.text = Loc.T("近 30s 伤害趋势", "30s Damage Timeline");
            _allSummaryLabel.text = Loc.T("★ 全部构筑汇总（明细与全局归因）", "★ Full Build Summary & Attribution");
            _sourcesHeader.text = Loc.T("直接伤害来源明细", "DIRECT DAMAGE SOURCES");
            _swapHeader.text = Loc.T("★ 零成本换槽优化建议", "★ FREE SOCKET OPTIMIZER");
            _advCalHeader.text = Loc.T("实战校准升级榜", "CALIBRATED UPGRADES");
            _advColdHeader.text = Loc.T("理论冷启动参考（暂无实战样本）", "COLD-START REFERENCE (NO LIVE DATA)");
            _supLeftHeader.text = Loc.T("治疗与护盾产出", "HEALING & SHIELD OUTPUT");
            _supRightHeader.text = Loc.T("承伤与防御抵消", "DAMAGE TAKEN & MITIGATION");

            SetBtnText(_resetBtn, Loc.T("重置", "Reset"));
            SetBtnText(_saveBtn, Loc.T("保存设置", "Save"));
            SetBtnText(_clearSkillBtn, Loc.T("清零计数", "Clear"));
            SetBtnText(_advRefreshBtn, Loc.T("刷新推演", "Refresh"));
            SetBtnText(_advSortDpsBtn, Loc.T("整套 DPS", "Build DPS"));
            SetBtnText(_advSortRoiBtn, Loc.T("梦尘性价比", "Dust ROI"));
            SetBtnText(_modSortShapBtn, Loc.T("Shapley 均分", "Shapley"));
            SetBtnText(_modSortCfBtn, Loc.T("反事实移除", "Counterfactual"));
            _advisorHint.text = Loc.T("对已装备记忆 (+1级) 与精粹进行反事实收益排名。", "Ranks equipped skills (+1 Lv) & essences by counterfactual gain.");

            for (int i = 0; i < 3; i++) SetBtnText(_scopeButtons[i], Loc.Scope(ScopeKeys.FromIndex(i)));
            string[] tabLabels =
            {
                Loc.T("构筑因果", "Causality"),
                Loc.T("升级顾问", "Advisor"),
                Loc.T("生存与支援", "Support"),
                Loc.T("技能控制", "Skill Control"),
                Loc.T("设置", "Settings"),
            };
            for (int i = 0; i < 5; i++) SetBtnText(_tabButtons[i], tabLabels[i]);

            RefreshButtons();
            RebuildDynamicControls();
            if (IsVisible) RefreshDynamicData();
        }

        public void RefreshDynamicData()
        {
            if (!IsVisible) return;
            _status.text = _mod.Status;
            if (_activeTab == TabCausality) RefreshCausalityPage();
            else if (_activeTab == TabAdvisor) RefreshAdvisorPage();
            else if (_activeTab == TabSupport) RefreshSupportPage();
            else if (_activeTab == TabSkillControl) RefreshSkillStatsText();
        }

        internal void SelectTab(int tab)
        {
            _activeTab = Math.Max(0, Math.Min(4, tab));
            for (int i = 0; i < 5; i++) _pages[i].SetActive(i == _activeTab);
            RefreshButtons();
            if (_activeTab == TabSkillControl || _activeTab == TabSettings) RefreshControlsFromConfig();
            RefreshDynamicData();
        }

        internal void SelectCausalSlotIndex(int index)
        {
            _selectedSlotIndex = index;
            if (_activeTab == TabCausality) RefreshCausalityPage();
        }

        private void PollHotkeyCapture()
        {
            if (_capturingHotkeyKind == 0 || !Input.anyKeyDown) return;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                _capturingHotkeyKind = 0;
                RefreshHotkeyButtons();
                return;
            }
            foreach (KeyCode k in Enum.GetValues(typeof(KeyCode)))
            {
                if (k == KeyCode.None || k == KeyCode.Mouse0 || k == KeyCode.Mouse1 || k == KeyCode.Mouse2) continue;
                if (Input.GetKeyDown(k))
                {
                    if (_capturingHotkeyKind == 1) _mod.Config.ToggleWindowKey = k;
                    else if (_capturingHotkeyKind == 2) _mod.Config.ResetStatsKey = k;
                    _capturingHotkeyKind = 0;
                    RefreshHotkeyButtons();
                    _mod.SetStatus(Loc.T("快捷键已更新，请点击保存设置。", "Hotkey updated. Click Save to persist."));
                    _status.text = _mod.Status;
                    return;
                }
            }
        }

        private void RefreshHotkeyButtons()
        {
            if (_hkToggleBtn != null)
            {
                SetBtnText(_hkToggleBtn, _capturingHotkeyKind == 1
                    ? Loc.T("请按键... (Esc取消)", "Press key... (Esc)")
                    : _mod.Config.ToggleWindowKey.ToString());
                UiFactory.SetButtonSelected(_hkToggleBtn, _capturingHotkeyKind == 1);
            }
            if (_hkResetBtn != null)
            {
                SetBtnText(_hkResetBtn, _capturingHotkeyKind == 2
                    ? Loc.T("请按键... (Esc取消)", "Press key... (Esc)")
                    : _mod.Config.ResetStatsKey.ToString());
                UiFactory.SetButtonSelected(_hkResetBtn, _capturingHotkeyKind == 2);
            }
        }

        private void RefreshButtons()
        {
            int si = ScopeKeys.ToIndex(_mod.Config.DetailScope);
            for (int i = 0; i < 3; i++) UiFactory.SetButtonSelected(_scopeButtons[i], i == si && _selectedEncounterId < 0);
            for (int i = 0; i < 5; i++) UiFactory.SetButtonSelected(_tabButtons[i], i == _activeTab);
            UiFactory.SetButtonSelected(_advStep50Btn, _mod.Config.AdvisorGemQualityStep <= 75);
            UiFactory.SetButtonSelected(_advStep100Btn, _mod.Config.AdvisorGemQualityStep > 75);
            bool byRoi = _mod.Config.AdvisorSortMode == AdvisorSortModes.DustRoi;
            UiFactory.SetButtonSelected(_advSortDpsBtn, !byRoi);
            UiFactory.SetButtonSelected(_advSortRoiBtn, byRoi);
        }

        // =========================================================================
        // Tab 0: Master-Detail Causality Workbench (Pooled)
        // =========================================================================
        private void RefreshCausalityPage()
        {
            ModConfig cfg = _mod.Config;
            EncounterRecord activeEnc = _selectedEncounterId >= 0 ? _mod.Combat.FindEncounter(_selectedEncounterId) : null;
            if (_selectedEncounterId >= 0 && activeEnc == null) _selectedEncounterId = -1;

            ScopeSummary sum;
            List<CausalSlotRow> allSlots;
            List<DamageSourceRow> allSources;
            List<ModifierAttributionRow> allModifiers;
            if (activeEnc != null && activeEnc.Snapshot != null)
            {
                sum = activeEnc.Snapshot.Summary ?? new ScopeSummary();
                allSlots = (activeEnc.Snapshot.Slots ?? new List<CausalSlotRow>())
                    .OrderByDescending(r => r.TotalDamage).ThenByDescending(r => r.EffectiveHealing + r.ShieldGranted).ToList();
                allSources = (activeEnc.Snapshot.Damage ?? new List<DamageSourceRow>())
                    .OrderByDescending(r => r.EffectiveDamage).Take(cfg.DetailRows).ToList();
                bool bySh = cfg.AttributionSortMode == AttributionSortModes.Shapley;
                allModifiers = (activeEnc.Snapshot.Modifiers ?? new List<ModifierAttributionRow>())
                    .OrderByDescending(r => Math.Abs(bySh ? r.ShapleyDelta : r.CounterfactualDelta)).ToList();
                CopyBucketsToBuf(activeEnc.Snapshot.TimelineBuckets, _timelineBuf);
            }
            else
            {
                sum = _mod.Combat.GetSummary(cfg.DetailScope);
                allSlots = _mod.Combat.GetSlotRows(cfg.DetailScope, cfg.DetailRows);
                allSources = _mod.Combat.GetDamageRows(cfg.DetailScope, cfg.DetailRows);
                bool bySh = cfg.AttributionSortMode == AttributionSortModes.Shapley;
                allModifiers = _mod.Combat.GetModifierRows(cfg.DetailScope, cfg.DetailRows, bySh);
                _mod.Combat.CopyWindowTimeline(cfg.DetailScope, _timelineBuf);
            }

            float combatSec = Math.Max(1f, sum.ActiveCombatSeconds);

            // Top KPI Strip + 30s Sparkline
            _kpiDmgVal.text = UiFactory.FormatAmount(sum.EffectiveDamage);
            _kpiDmgSub.text = string.Format("{0} {1} · {2} {3}", Loc.T("溢出", "Over"), UiFactory.FormatAmount(sum.OverkillDamage), Loc.T("时长", "Time"), sum.ActiveCombatSeconds.ToString("0.#") + "s");
            _kpiDpsVal.text = UiFactory.FormatAmount(sum.ActiveDps) + "/s";
            _kpiDpsSub.text = string.Format("{0} {1}/s", Loc.T("近5s", "5s"), UiFactory.FormatAmount(sum.WindowDps));
            _kpiCritVal.text = (sum.CritRate * 100f).ToString("0.#") + "%";
            _kpiCritSub.text = string.Format("{0} {1}/{2}", Loc.T("命中", "Hits"), sum.Hits, sum.Attempts);
            _kpiDefVal.text = UiFactory.FormatAmount(sum.ArmorPrevented + sum.ImmunityPrevented);
            _kpiDefSub.text = string.Format("{0} {1} · {2} {3}", Loc.T("甲", "Arm"), UiFactory.FormatAmount(sum.ArmorPrevented), Loc.T("免", "Imm"), UiFactory.FormatAmount(sum.ImmunityPrevented));

            _kpiSpark.SetSamples(_timelineBuf);
            _kpiSparkPeak.text = _kpiSpark.PeakValue > 0.01f ? (Loc.T("峰值 ", "Peak ") + UiFactory.FormatAmount(_kpiSpark.PeakValue) + "/s") : string.Empty;

            // Encounter history strip
            RefreshEncounterStrip();

            // Build Diagnostic Radar pills
            RefreshDiagnosticRadar(sum, allSources, allModifiers);

            Hero liveHero = DewPlayer.local != null ? DewPlayer.local.hero : null;
            List<string> players = CollectDistinctPlayers(allSlots);
            if (players.Count <= 1) _selectedPlayerFilter = string.Empty;
            else if (!string.IsNullOrEmpty(_selectedPlayerFilter) && !players.Contains(_selectedPlayerFilter)) _selectedPlayerFilter = string.Empty;

            _cachedSlots.Clear();
            for (int i = 0; i < allSlots.Count; i++)
            {
                CausalSlotRow r = allSlots[i];
                if (r.TotalDamage <= 0.01f && r.EffectiveHealing <= 0.01f && r.ShieldGranted <= 0.01f) continue;
                if (!string.IsNullOrEmpty(_selectedPlayerFilter) && r.PlayerKey != _selectedPlayerFilter) continue;
                _cachedSlots.Add(r);
            }
            if (_selectedSlotIndex >= _cachedSlots.Count) _selectedSlotIndex = -1;

            // Player filter row (only for multiplayer)
            if (players.Count > 1)
            {
                _playerFilterRow.SetActive(true);
                int need = 1 + Math.Min(players.Count, 4);
                while (_playerFilterButtons.Count < need)
                {
                    int bIdx = _playerFilterButtons.Count;
                    Button b = UiFactory.Button("PF" + bIdx, _playerFilterRow.transform, string.Empty, 11f, -1f, 24f, null);
                    _playerFilterButtons.Add(b);
                }
                for (int i = 0; i < _playerFilterButtons.Count; i++)
                {
                    Button b = _playerFilterButtons[i];
                    if (i < need)
                    {
                        b.gameObject.SetActive(true);
                        b.onClick.RemoveAllListeners();
                        if (i == 0)
                        {
                            SetBtnText(b, Loc.T("全队", "All"));
                            UiFactory.SetButtonSelected(b, string.IsNullOrEmpty(_selectedPlayerFilter));
                            b.onClick.AddListener(delegate { _selectedPlayerFilter = string.Empty; _selectedSlotIndex = -1; RefreshCausalityPage(); });
                        }
                        else
                        {
                            string pk = players[i - 1];
                            SetBtnText(b, UiFactory.Trim(FindPlayerName(allSlots, pk), 8));
                            UiFactory.SetButtonSelected(b, _selectedPlayerFilter == pk);
                            b.onClick.AddListener(delegate { _selectedPlayerFilter = pk; _selectedSlotIndex = -1; RefreshCausalityPage(); });
                        }
                    }
                    else b.gameObject.SetActive(false);
                }
            }
            else
            {
                _playerFilterRow.SetActive(false);
            }

            // All-summary card
            _allSummaryCard.GetComponent<Image>().color = _selectedSlotIndex == -1 ? UiTheme.SurfaceSelected : UiTheme.SurfaceCard;
            _allSummaryValue.text = UiFactory.FormatAmount(sum.EffectiveDamage);

            float denom = Math.Max(1f, sum.EffectiveDamage);
            bool showPlayerPrefix = players.Count > 1 && string.IsNullOrEmpty(_selectedPlayerFilter) && cfg.IncludePlayerName;
            EnsureSlotPool(_cachedSlots.Count);
            for (int i = 0; i < _slotPool.Count; i++)
            {
                if (i < _cachedSlots.Count)
                {
                    BindSlotCard(_slotPool[i], i, _cachedSlots[i], denom, combatSec, showPlayerPrefix, liveHero);
                    _slotPool[i].Root.SetActive(true);
                }
                else _slotPool[i].Root.SetActive(false);
            }
            _leftEmptyNote.gameObject.SetActive(_cachedSlots.Count == 0);
            _leftEmptyNote.text = Loc.T("当前范围暂无战斗伤害记录。", "No combat damage recorded yet.");

            // Right detail pane (pooled)
            bool byShapley = cfg.AttributionSortMode == AttributionSortModes.Shapley;
            UiFactory.SetButtonSelected(_modSortShapBtn, byShapley);
            UiFactory.SetButtonSelected(_modSortCfBtn, !byShapley);

            if (_selectedSlotIndex >= 0 && _selectedSlotIndex < _cachedSlots.Count)
            {
                CausalSlotRow slot = _cachedSlots[_selectedSlotIndex];
                BindSlotHeroCard(slot, denom, combatSec, liveHero);
                _slotHeroCard.SetActive(true);

                DamageSourceRow prim = FindPrimarySource(allSources, slot.PlayerKey, slot.RootSkillSlot, slot.RootSkillKey);
                if (prim != null && prim.FormulaSamples > 0 && BindScalingCard(prim)) _scalingCard.SetActive(true);
                else _scalingCard.SetActive(false);

                _sourcesHeader.gameObject.SetActive(false);
                HideAllSources();

                _modHeaderTitle.text = Loc.T("作用于该槽位的精粹与技能乘区", "Modifiers Affecting This Slot");
                List<ModifierAttributionRow> slotMods = allModifiers
                    .Where(r => string.Equals(r.PlayerKey, slot.PlayerKey, StringComparison.Ordinal)
                        && string.Equals(r.SkillKey, slot.RootSkillKey, StringComparison.Ordinal))
                    .OrderByDescending(r => Math.Abs(byShapley ? r.ShapleyDelta : r.CounterfactualDelta))
                    .Take(30).ToList();
                BindModifierPool(slotMods, byShapley, liveHero, false);
                _rightEmptyNote.gameObject.SetActive(slotMods.Count == 0);
                _rightEmptyNote.text = Loc.T("该槽位暂无处理器增减伤归因记录。", "No processor modifiers recorded for this slot yet.");
            }
            else
            {
                _slotHeroCard.SetActive(false);
                _scalingCard.SetActive(false);
                _sourcesHeader.gameObject.SetActive(true);

                List<DamageSourceRow> activeSources = new List<DamageSourceRow>();
                for (int i = 0; i < allSources.Count; i++)
                {
                    if (allSources[i].EffectiveDamage > 0.01f || allSources[i].ImmunityPrevented > 0.01f) activeSources.Add(allSources[i]);
                }
                BindSourcePool(activeSources, denom, cfg.ShowTechnicalSourceNames, liveHero);

                _modHeaderTitle.text = Loc.T("全局增益与减益归因", "BUILD-WIDE MODIFIER ATTRIBUTION");
                BindModifierPool(allModifiers, byShapley, liveHero, true);
                _rightEmptyNote.gameObject.SetActive(allModifiers.Count == 0);
                _rightEmptyNote.text = Loc.T("当前范围暂无处理器增益/减益归因数据。", "No processor modifier attribution data yet.");
            }
        }

        private void RefreshEncounterStrip()
        {
            List<EncounterRecord> encounters = _mod.Combat.GetEncounters();
            if (encounters.Count == 0)
            {
                _encounterStrip.SetActive(false);
                return;
            }
            _encounterStrip.SetActive(true);
            int maxChips = Math.Min(6, encounters.Count);
            int total = 1 + maxChips;
            while (_encounterChips.Count < total)
            {
                GameObject go = UiFactory.Button("EncChip" + _encounterChips.Count, _encounterStrip.transform, string.Empty, 10.5f, -1f, 22f, null).gameObject;
                _encounterChips.Add(go);
            }
            for (int i = 0; i < _encounterChips.Count; i++)
            {
                GameObject go = _encounterChips[i];
                if (i >= total) { go.SetActive(false); continue; }
                go.SetActive(true);
                Button b = go.GetComponent<Button>();
                b.onClick.RemoveAllListeners();
                if (i == 0)
                {
                    SetBtnText(b, Loc.T("实时", "Live"));
                    UiFactory.SetButtonSelected(b, _selectedEncounterId < 0);
                    b.onClick.AddListener(delegate { _selectedEncounterId = -1; RefreshButtons(); RefreshCausalityPage(); });
                }
                else
                {
                    EncounterRecord rec = encounters[i - 1];
                    string prefix = rec.HasBoss ? "★ " : string.Empty;
                    SetBtnText(b, UiFactory.Trim(prefix + rec.Label + " (" + UiFactory.FormatAmount(rec.ActiveDps) + "/s)", 20));
                    UiFactory.SetButtonSelected(b, _selectedEncounterId == rec.Id);
                    int capId = rec.Id;
                    b.onClick.AddListener(delegate { _selectedEncounterId = capId; RefreshButtons(); RefreshCausalityPage(); });
                }
            }
        }

        private void RefreshDiagnosticRadar(ScopeSummary sum, List<DamageSourceRow> sources, List<ModifierAttributionRow> modifiers)
        {
            if (!_mod.Config.ShowBuildDiagnostics || sum.EffectiveDamage <= 1f)
            {
                _diagCard.SetActive(false);
                return;
            }
            SocketSwapRecommendation topSwap = null;
            if (_selectedEncounterId < 0 && DewPlayer.local != null)
            {
                List<SocketSwapRecommendation> swaps = _mod.Predictor.OptimizeSockets(DewPlayer.local);
                if (swaps.Count > 0) topSwap = swaps[0];
            }
            List<DiagnosticInsight> insights = BuildDiagnosticsAnalyzer.Analyze(sum, sources, modifiers, topSwap);
            if (insights.Count == 0)
            {
                _diagCard.SetActive(false);
                return;
            }
            _diagCard.SetActive(true);
            while (_diagPills.Count < insights.Count)
            {
                GameObject pill = UiFactory.Card("Pill" + _diagPills.Count, _diagRow, UiTheme.SurfaceRaised, false);
                UiFactory.SetLayout(pill, -1f, 22f, 1f, 0f);
                TextMeshProUGUI txt = UiFactory.Text("Txt", pill.transform, string.Empty, 10.5f, TextAlignmentOptions.Center, UiTheme.Text, false, false);
                UiFactory.Stretch(txt.rectTransform, 6f, 1f);
                _diagPills.Add(pill);
            }
            for (int i = 0; i < _diagPills.Count; i++)
            {
                GameObject pill = _diagPills[i];
                if (i >= insights.Count) { pill.SetActive(false); continue; }
                pill.SetActive(true);
                DiagnosticInsight ins = insights[i];
                Color tint = ins.Severity == DiagnosticSeverity.Warning
                    ? new Color(0.32f, 0.14f, 0.14f, 0.92f)
                    : (ins.Severity == DiagnosticSeverity.Tip ? new Color(0.11f, 0.24f, 0.22f, 0.92f) : UiTheme.SurfaceRaised);
                Color txtCol = ins.Severity == DiagnosticSeverity.Warning
                    ? UiTheme.Negative
                    : (ins.Severity == DiagnosticSeverity.Tip ? UiTheme.Gold : UiTheme.Accent);
                pill.GetComponent<Image>().color = tint;
                TextMeshProUGUI t = pill.GetComponentInChildren<TextMeshProUGUI>(true);
                if (t != null) { t.text = ins.Text; t.color = txtCol; }
            }
        }

        private void EnsureSlotPool(int count)
        {
            while (_slotPool.Count < count)
            {
                int idx = _slotPool.Count;
                GameObject card = UiFactory.Card("SlotCard" + idx, _leftContent, UiTheme.SurfaceCard, true);
                UiFactory.SetLayout(card, -1f, 54f, 1f, 0f);
                Button btn = card.AddComponent<Button>();
                btn.targetGraphic = card.GetComponent<Image>();
                ColorBlock cb = btn.colors;
                cb.normalColor = Color.white;
                cb.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
                cb.pressedColor = Color.white;
                cb.fadeDuration = 0.04f;
                btn.colors = cb;
                int captured = idx;
                btn.onClick.AddListener(delegate { _selectedSlotIndex = captured; RefreshCausalityPage(); });

                HorizontalLayoutGroup hl = card.AddComponent<HorizontalLayoutGroup>();
                hl.spacing = 8f;
                hl.padding = new RectOffset(8, 8, 5, 5);
                hl.childAlignment = TextAnchor.MiddleLeft;
                hl.childControlWidth = true;
                hl.childControlHeight = true;
                hl.childForceExpandWidth = false;

                SlotCardView v = new SlotCardView { Root = card, Bg = card.GetComponent<Image>() };
                UiFactory.IconBadge(card.transform, 32f, out v.IconBorder, out v.Icon, out v.Glyph);
                GameObject col = UiFactory.Vertical("Col", card.transform, 2f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(col, -1f, -1f, 1f, 0f);
                GameObject top = UiFactory.Horizontal("Top", col.transform, 6f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(top, -1f, 18f, 1f, 0f);
                v.Name = UiFactory.Text("Name", top.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
                UiFactory.SetLayout(v.Name.gameObject, -1f, -1f, 1f, 0f);
                v.Val = UiFactory.Text("Val", top.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineRight, UiTheme.Gold, false, false);
                UiFactory.SetLayout(v.Val.gameObject, 64f, -1f, 0f, 0f);
                GameObject sub = UiFactory.Horizontal("Sub", col.transform, 6f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(sub, -1f, 14f, 1f, 0f);
                v.Sub = UiFactory.Text("SubText", sub.transform, string.Empty, 10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
                UiFactory.SetLayout(v.Sub.gameObject, -1f, -1f, 1f, 0f);
                v.Share = UiFactory.Text("Share", sub.transform, string.Empty, 10.5f, TextAlignmentOptions.MidlineRight, UiTheme.TextMuted, false, false);
                UiFactory.SetLayout(v.Share.gameObject, 46f, -1f, 0f, 0f);
                UiFactory.SegmentBar(col.transform, 3.5f, out v.Segs, new[] { UiTheme.CausalDirect, UiTheme.CausalChain, UiTheme.CausalProc });
                _slotPool.Add(v);
            }
            _leftEmptyNote.transform.SetAsLastSibling();
        }

        private void BindSlotCard(SlotCardView v, int idx, CausalSlotRow r, float denom, float combatSec, bool showPlayer, Hero liveHero)
        {
            v.Bg.color = _selectedSlotIndex == idx ? UiTheme.SurfaceSelected : (idx % 2 == 0 ? UiTheme.SurfaceCard : UiTheme.SurfaceCardAlt);
            UiFactory.ApplyIcon(v.IconBorder, v.Icon, v.Glyph, UiIconCache.ResolveSkill(r.RootSkillKey, r.RootSkillConfigIndex, liveHero));
            v.Name.text = r.DisplayName(showPlayer);
            v.Val.text = UiFactory.FormatAmount(r.TotalDamage);
            v.Sub.text = string.Format("{0}/s · {1} {2}", UiFactory.FormatAmount(r.TotalDamage / combatSec), r.Hits, Loc.T("击", "hits"));
            v.Share.text = UiFactory.FormatPercent(r.TotalDamage / denom);
            float tot = Math.Max(1f, r.TotalDamage);
            float scale = Mathf.Clamp01(r.TotalDamage / denom);
            float c0 = scale * (r.DirectDamage / tot);
            float c1 = scale * (r.RatioChainDamage / tot);
            float c2 = scale * (r.IndependentProcDamage / tot);
            UiFactory.SetSegment(v.Segs[0], 0f, c0);
            UiFactory.SetSegment(v.Segs[1], c0, c0 + c1);
            UiFactory.SetSegment(v.Segs[2], c0 + c1, c0 + c1 + c2);
        }

        private void BindSlotHeroCard(CausalSlotRow r, float denom, float combatSec, Hero liveHero)
        {
            UiFactory.ApplyIcon(_heroIconBorder, _heroIcon, _heroIconGlyph, UiIconCache.ResolveSkill(r.RootSkillKey, r.RootSkillConfigIndex, liveHero));
            _heroName.text = r.DisplayName(false);
            _heroSub.text = string.Format(
                "{0} {1} ({2}) · {3}/s · {4} {5} · {6} {7}",
                Loc.T("总伤", "Total"), UiFactory.FormatAmount(r.TotalDamage),
                UiFactory.FormatPercent(r.TotalDamage / denom),
                UiFactory.FormatAmount(r.TotalDamage / combatSec),
                Loc.T("疗", "H"), UiFactory.FormatAmount(r.EffectiveHealing),
                Loc.T("盾", "S"), UiFactory.FormatAmount(r.ShieldGranted));
            float tot = Math.Max(1f, r.TotalDamage);
            float f0 = r.DirectDamage / tot;
            float f1 = r.RatioChainDamage / tot;
            float f2 = r.IndependentProcDamage / tot;
            UiFactory.SetSegment(_heroCausalSegs[0], 0f, f0);
            UiFactory.SetSegment(_heroCausalSegs[1], f0, f0 + f1);
            UiFactory.SetSegment(_heroCausalSegs[2], f0 + f1, f0 + f1 + f2);
            _heroLegend.text = string.Format(
                "<color=#47c7ff>■ {0} {1} ({2:0.#}%)</color>    <color=#c77dff>■ {3} {4} ({5:0.#}%)</color>    <color=#ffa847>■ {6} {7} ({8:0.#}%)</color>",
                Loc.T("直伤", "Direct"), UiFactory.FormatAmount(r.DirectDamage), f0 * 100f,
                Loc.T("比例派生链", "Ratio Chain"), UiFactory.FormatAmount(r.RatioChainDamage), f1 * 100f,
                Loc.T("独立触发", "Indep Proc"), UiFactory.FormatAmount(r.IndependentProcDamage), f2 * 100f);
        }

        private bool BindScalingCard(DamageSourceRow prim)
        {
            float sum = prim.FormulaBase + prim.FormulaLevel + prim.FormulaAd + prim.FormulaAp
                + prim.FormulaArmor + prim.FormulaBonusHp + prim.FormulaCrit;
            if (sum <= 0.001f) return false;
            _scalingTitle.text = string.Format(
                "{0} <color=#9eb5c7>({1} {2} · LvΔ {3})</color>",
                Loc.T("公式缩放构成", "Formula Scaling Breakdown"),
                prim.FormulaSamples,
                Loc.T("样本", "samples"),
                UiFactory.FormatSigned(prim.DirectLevelGain / prim.FormulaSamples));
            float[] parts = { prim.FormulaBase, prim.FormulaLevel, prim.FormulaAd, prim.FormulaAp, prim.FormulaArmor, prim.FormulaBonusHp, prim.FormulaCrit };
            string[] names = { Loc.T("基础", "Base"), Loc.T("等级", "Lv"), "AD", "AP", Loc.T("护甲", "Arm"), Loc.T("额外生命", "BonusHP"), Loc.T("暴击", "Crit") };
            string[] hex = { "#99adbf", "#7adba8", "#ff9438", "#47c2ff", "#f2cc5c", "#eb7085", "#d685ff" };
            float cursor = 0f;
            StringBuilder legend = new StringBuilder(128);
            for (int i = 0; i < parts.Length; i++)
            {
                float frac = Math.Max(0f, parts[i] / sum);
                UiFactory.SetSegment(_scalingSegs[i], cursor, cursor + frac);
                cursor += frac;
                if (frac >= 0.02f)
                {
                    if (legend.Length > 0) legend.Append("   ");
                    legend.AppendFormat("<color={0}>■ {1} {2:0.#}%</color>", hex[i], names[i], frac * 100f);
                }
            }
            _scalingLegend.text = legend.ToString();
            return true;
        }

        private void HideAllSources()
        {
            for (int i = 0; i < _sourcePool.Count; i++) _sourcePool[i].Root.SetActive(false);
        }

        private void BindSourcePool(List<DamageSourceRow> list, float denom, bool showTech, Hero liveHero)
        {
            while (_sourcePool.Count < list.Count)
            {
                GameObject card = UiFactory.Card("SrcCard" + _sourcePool.Count, _rightContent, UiTheme.SurfaceCard, false);
                UiFactory.SetLayout(card, -1f, 52f, 1f, 0f);
                HorizontalLayoutGroup hl = card.AddComponent<HorizontalLayoutGroup>();
                hl.spacing = 8f;
                hl.padding = new RectOffset(8, 10, 5, 5);
                hl.childAlignment = TextAnchor.MiddleLeft;
                hl.childControlWidth = true;
                hl.childControlHeight = true;
                hl.childForceExpandWidth = false;

                SourceCardView v = new SourceCardView { Root = card, Bg = card.GetComponent<Image>() };
                UiFactory.IconBadge(card.transform, 28f, out v.IconBorder, out v.Icon, out v.Glyph);
                GameObject col = UiFactory.Vertical("Col", card.transform, 2f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(col, -1f, -1f, 1f, 0f);
                GameObject top = UiFactory.Horizontal("Top", col.transform, 6f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(top, -1f, 18f, 1f, 0f);
                v.Left = UiFactory.Text("Left", top.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
                UiFactory.SetLayout(v.Left.gameObject, -1f, -1f, 1f, 0f);
                v.Right = UiFactory.Text("Right", top.transform, string.Empty, 12f, TextAlignmentOptions.MidlineRight, UiTheme.Gold, false, false);
                UiFactory.SetLayout(v.Right.gameObject, 128f, -1f, 0f, 0f);
                v.Sub = UiFactory.Text("Sub", col.transform, string.Empty, 10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
                UiFactory.SegmentBar(col.transform, 3.5f, out v.Segs, new[] { UiTheme.Physical, UiTheme.Magic, UiTheme.Pure, UiTheme.Other });
                _sourcePool.Add(v);
            }

            // Ensure sibling ordering: SourcesHeader -> Sources -> ModHeader -> Modifiers -> RightEmpty
            int sib = _sourcesHeader.transform.GetSiblingIndex() + 1;
            for (int i = 0; i < _sourcePool.Count; i++)
            {
                SourceCardView v = _sourcePool[i];
                if (i >= list.Count) { v.Root.SetActive(false); continue; }
                v.Root.SetActive(true);
                v.Root.transform.SetSiblingIndex(sib++);
                DamageSourceRow r = list[i];
                v.Bg.color = i % 2 == 0 ? UiTheme.SurfaceCard : UiTheme.SurfaceCardAlt;
                UiFactory.ApplyIcon(v.IconBorder, v.Icon, v.Glyph, UiIconCache.ResolveSkill(r.SkillKey, r.SkillConfigIndex, liveHero));
                v.Left.text = (i + 1) + ". " + r.DisplayName(false, showTech);
                v.Right.text = string.Format("{0} ({1})", UiFactory.FormatAmount(r.EffectiveDamage), UiFactory.FormatPercent(r.EffectiveDamage / denom));
                string formula = r.FormulaSamples > 0 ? string.Format(" · LvΔ {0} ({1}×)", UiFactory.FormatSigned(r.DirectLevelGain / r.FormulaSamples), r.FormulaSamples) : string.Empty;
                v.Sub.text = string.Format("{0} {1} · {2} {3} · {4} {5} · {6:0.#}% {7}{8}",
                    r.Hits, Loc.T("击", "hits"), Loc.T("均", "avg"), UiFactory.FormatAmount(r.AverageHit),
                    Loc.T("峰", "max"), UiFactory.FormatAmount(r.MaxHit), r.CritRate * 100f, Loc.T("暴", "crit"), formula);
                float tot = Math.Max(1f, r.EffectiveDamage);
                float scale = Mathf.Clamp01(r.EffectiveDamage / denom);
                float cur = 0f;
                float[] vals = { r.PhysicalDamage / tot, r.MagicDamage / tot, r.PureDamage / tot, r.OtherDamage / tot };
                for (int s = 0; s < 4; s++) { float w = scale * vals[s]; UiFactory.SetSegment(v.Segs[s], cur, cur + w); cur += w; }
            }
            _modHeaderRow.transform.SetSiblingIndex(sib);
        }

        private void BindModifierPool(List<ModifierAttributionRow> mods, bool byShapley, Hero liveHero, bool showSkillTarget)
        {
            while (_modPool.Count < mods.Count)
            {
                GameObject card = UiFactory.Card("ModCard" + _modPool.Count, _rightContent, UiTheme.SurfaceCard, false);
                UiFactory.SetLayout(card, -1f, 48f, 1f, 0f);
                HorizontalLayoutGroup hl = card.AddComponent<HorizontalLayoutGroup>();
                hl.spacing = 8f;
                hl.padding = new RectOffset(8, 10, 4, 4);
                hl.childAlignment = TextAnchor.MiddleLeft;
                hl.childControlWidth = true;
                hl.childControlHeight = true;
                hl.childForceExpandWidth = false;

                ModifierCardView v = new ModifierCardView { Root = card, Bg = card.GetComponent<Image>() };
                UiFactory.IconBadge(card.transform, 28f, out v.IconBorder, out v.Icon, out v.Glyph);
                GameObject col = UiFactory.Vertical("Col", card.transform, 2f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(col, -1f, -1f, 1f, 0f);
                GameObject top = UiFactory.Horizontal("Top", col.transform, 6f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(top, -1f, 18f, 1f, 0f);
                v.Left = UiFactory.Text("Left", top.transform, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
                UiFactory.SetLayout(v.Left.gameObject, -1f, -1f, 1f, 0f);
                v.Right = UiFactory.Text("Right", top.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineRight, UiTheme.Positive, true, false);
                UiFactory.SetLayout(v.Right.gameObject, 78f, -1f, 0f, 0f);
                v.Sub = UiFactory.Text("Sub", col.transform, string.Empty, 10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
                GameObject track = UiFactory.Panel("BiTrack", col.transform, UiTheme.BarTrack, false, false);
                UiFactory.SetLayout(track, -1f, 4f, 1f, 0f);
                GameObject fill = UiFactory.Panel("Fill", track.transform, UiTheme.Positive, false, false);
                v.FillImg = fill.GetComponent<Image>();
                v.FillRt = fill.GetComponent<RectTransform>();
                _modPool.Add(v);
            }

            float maxAbs = 1f;
            for (int i = 0; i < mods.Count; i++)
            {
                float val = Math.Abs(byShapley ? mods[i].ShapleyDelta : mods[i].CounterfactualDelta);
                if (val > maxAbs) maxAbs = val;
            }

            int sib = _modHeaderRow.transform.GetSiblingIndex() + 1;
            for (int i = 0; i < _modPool.Count; i++)
            {
                ModifierCardView v = _modPool[i];
                if (i >= mods.Count) { v.Root.SetActive(false); continue; }
                v.Root.SetActive(true);
                v.Root.transform.SetSiblingIndex(sib++);
                ModifierAttributionRow m = mods[i];
                float primary = byShapley ? m.ShapleyDelta : m.CounterfactualDelta;
                float secondary = byShapley ? m.CounterfactualDelta : m.ShapleyDelta;
                string mName = m.DisplaySourceName();
                if (showSkillTarget) mName = mName + " → " + IdentityResolver.LocalizeSkillKey(m.SkillKey, 0, m.SkillName);
                Color pCol = primary >= 0f ? UiTheme.Positive : UiTheme.Negative;
                v.Bg.color = i % 2 == 0 ? UiTheme.SurfaceCard : UiTheme.SurfaceCardAlt;
                UiFactory.ApplyIcon(v.IconBorder, v.Icon, v.Glyph, UiIconCache.ResolveProcessor(m.SourceKey, liveHero));
                v.Left.text = mName;
                v.Right.text = UiFactory.FormatSigned(primary);
                v.Right.color = pCol;
                string stageTag = m.Stage == "Incoming" ? Loc.T("受击", "In") : Loc.T("出伤", "Out");
                v.Sub.text = string.Format(
                    "{0} · {1} {2} · {3} {4} · {5} {6}",
                    stageTag,
                    Loc.T("次数", "Hits"), m.Count,
                    Loc.T("均倍", "Geo"), UiFactory.FormatMultiplier(m.GeometricMeanMultiplier),
                    byShapley ? Loc.T("反事实", "CF") : "Shapley", UiFactory.FormatSigned(secondary));
                v.FillImg.color = pCol;
                float mag = Mathf.Clamp01(Math.Abs(primary) / maxAbs) * 0.5f;
                v.FillRt.anchorMin = new Vector2(primary >= 0f ? 0.5f : 0.5f - mag, 0f);
                v.FillRt.anchorMax = new Vector2(primary >= 0f ? 0.5f + mag : 0.5f, 1f);
                v.FillRt.offsetMin = Vector2.zero;
                v.FillRt.offsetMax = Vector2.zero;
            }
            _rightEmptyNote.transform.SetAsLastSibling();
        }

        // =========================================================================
        // Tab 1: Upgrade Advisor + Free Socket Optimizer + Dust ROI (Pooled)
        // =========================================================================
        private void RefreshAdvisorPage()
        {
            DewPlayer player = DewPlayer.local;
            Hero hero = player != null ? player.hero : null;
            if (hero == null || hero.Skill == null)
            {
                HideAdvisorPools();
                _advisorEmptyNote.gameObject.SetActive(true);
                _advisorEmptyNote.text = Loc.T("进入对局后自动对全身记忆与精粹进行收益排名。", "Enter a run to rank all equipped skills & essences.");
                return;
            }

            List<SocketSwapRecommendation> swaps = _mod.Predictor.OptimizeSockets(player);
            List<UpgradeRecommendation> ranked = _mod.Predictor.RankBuildUpgrades(player, 1, _mod.Config.AdvisorGemQualityStep, _mod.Config.AdvisorSortMode);
            if ((swaps == null || swaps.Count == 0) && (ranked == null || ranked.Count == 0))
            {
                HideAdvisorPools();
                _advisorEmptyNote.gameObject.SetActive(true);
                _advisorEmptyNote.text = Loc.T("当前没有可评估的已装备记忆或精粹。", "No equipped skills or essences available to rank.");
                return;
            }
            _advisorEmptyNote.gameObject.SetActive(false);

            int sib = 0;
            // 1. Free Socket Optimizer section
            bool hasSwaps = swaps != null && swaps.Count > 0;
            _swapHeader.gameObject.SetActive(hasSwaps);
            if (hasSwaps)
            {
                _swapHeader.transform.SetSiblingIndex(sib++);
                int sc = Math.Min(3, swaps.Count);
                while (_swapPool.Count < sc)
                {
                    GameObject card = UiFactory.Card("SwapCard" + _swapPool.Count, _advisorContent, new Color(0.11f, 0.145f, 0.135f, 0.96f), false);
                    UiFactory.SetLayout(card, -1f, 48f, 1f, 0f);
                    Outline o = card.AddComponent<Outline>();
                    o.effectColor = new Color(UiTheme.Gold.r, UiTheme.Gold.g, UiTheme.Gold.b, 0.45f);
                    o.effectDistance = new Vector2(1f, -1f);
                    HorizontalLayoutGroup hl = card.AddComponent<HorizontalLayoutGroup>();
                    hl.spacing = 10f;
                    hl.padding = new RectOffset(10, 14, 5, 5);
                    hl.childAlignment = TextAnchor.MiddleLeft;
                    hl.childControlWidth = true;
                    hl.childControlHeight = true;
                    hl.childForceExpandWidth = false;

                    SwapCardView sv = new SwapCardView { Root = card };
                    UiFactory.IconBadge(card.transform, 32f, out sv.IconBorder, out sv.Icon, out sv.Glyph);
                    GameObject col = UiFactory.Vertical("Col", card.transform, 1f, null, TextAnchor.MiddleLeft);
                    UiFactory.SetLayout(col, -1f, -1f, 1f, 0f);
                    sv.Title = UiFactory.Text("Title", col.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Gold, true, false);
                    sv.Sub = UiFactory.Text("Sub", col.transform, string.Empty, 11f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
                    sv.Gain = UiFactory.Text("Gain", card.transform, string.Empty, 15f, TextAlignmentOptions.MidlineRight, UiTheme.Positive, true, false);
                    UiFactory.SetLayout(sv.Gain.gameObject, 92f, -1f, 0f, 0f);
                    _swapPool.Add(sv);
                }
                for (int i = 0; i < _swapPool.Count; i++)
                {
                    SwapCardView sv = _swapPool[i];
                    if (i >= sc) { sv.Root.SetActive(false); continue; }
                    SocketSwapRecommendation sw = swaps[i];
                    sv.Root.SetActive(true);
                    sv.Root.transform.SetSiblingIndex(sib++);
                    UiFactory.ApplyIcon(sv.IconBorder, sv.Icon, sv.Glyph, UiIconCache.ResolveGem(sw.GemTypeKey, hero));
                    sv.Title.text = string.Format("{0}  [{1}] {2} → [{3}] {4}", sw.GemDisplayName, SkillSlotIds.Label(sw.FromSlot), sw.FromSkillName, SkillSlotIds.Label(sw.ToSlot), sw.ToSkillName);
                    sv.Sub.text = sw.Reason;
                    sv.Gain.text = sw.BuildDpsGainPercent.ToString("+0.#;-0.#;0") + "%";
                }
            }
            else
            {
                for (int i = 0; i < _swapPool.Count; i++) _swapPool[i].Root.SetActive(false);
            }

            // 2. Calibrated + Cold-start Upgrade Rankings
            bool byRoi = _mod.Config.AdvisorSortMode == AdvisorSortModes.DustRoi;
            int calCount = 0;
            int coldCount = 0;
            float maxScore = 1f;
            for (int i = 0; i < ranked.Count; i++)
            {
                if (ranked[i].IsCalibrated) calCount++;
                else coldCount++;
                float metric = byRoi && ranked[i].DustRoiPercentPer100.HasValue ? ranked[i].DustRoiPercentPer100.Value : ranked[i].ScorePercent;
                if (Math.Abs(metric) > maxScore) maxScore = Math.Abs(metric);
            }

            while (_advisorPool.Count < ranked.Count)
            {
                GameObject card = UiFactory.Card("AdvCard" + _advisorPool.Count, _advisorContent, UiTheme.SurfaceCard, false);
                UiFactory.SetLayout(card, -1f, 64f, 1f, 0f);
                Outline o = card.AddComponent<Outline>();
                o.effectColor = new Color(UiTheme.Gold.r, UiTheme.Gold.g, UiTheme.Gold.b, 0.55f);
                o.effectDistance = new Vector2(1f, -1f);
                o.enabled = false;
                HorizontalLayoutGroup hl = card.AddComponent<HorizontalLayoutGroup>();
                hl.spacing = 10f;
                hl.padding = new RectOffset(10, 14, 6, 6);
                hl.childAlignment = TextAnchor.MiddleLeft;
                hl.childControlWidth = true;
                hl.childControlHeight = true;
                hl.childForceExpandWidth = false;

                AdvisorCardView av = new AdvisorCardView { Root = card, Bg = card.GetComponent<Image>(), Outline = o };
                av.Rank = UiFactory.Text("Rank", card.transform, string.Empty, 13.5f, TextAlignmentOptions.Center, UiTheme.Accent, true, false);
                UiFactory.SetLayout(av.Rank.gameObject, 44f, -1f, 0f, 0f);
                UiFactory.IconBadge(card.transform, 38f, out av.IconBorder, out av.Icon, out av.Glyph);
                GameObject col = UiFactory.Vertical("Col", card.transform, 2f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(col, -1f, -1f, 1f, 0f);
                av.Title = UiFactory.Text("Title", col.transform, string.Empty, 13f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
                av.Details = UiFactory.Text("Details", col.transform, string.Empty, 11f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
                UiFactory.SegmentBar(col.transform, 4f, out av.BarSegs, new[] { UiTheme.Positive });
                av.BarImg = av.BarSegs[0].GetComponent<Image>();
                GameObject rightCol = UiFactory.Vertical("ScoreCol", card.transform, 1f, null, TextAnchor.MiddleRight);
                UiFactory.SetLayout(rightCol, 108f, -1f, 0f, 0f);
                av.Score = UiFactory.Text("Score", rightCol.transform, string.Empty, 16.5f, TextAlignmentOptions.MidlineRight, UiTheme.Positive, true, false);
                av.ScoreSub = UiFactory.Text("ScoreSub", rightCol.transform, string.Empty, 10.5f, TextAlignmentOptions.MidlineRight, UiTheme.TextMuted, false, false);
                _advisorPool.Add(av);
            }

            bool calHeaderShown = false;
            bool coldHeaderShown = false;
            for (int i = 0; i < _advisorPool.Count; i++)
            {
                AdvisorCardView av = _advisorPool[i];
                if (i >= ranked.Count) { av.Root.SetActive(false); continue; }
                UpgradeRecommendation rec = ranked[i];
                if (rec.IsCalibrated && !calHeaderShown && calCount > 0 && coldCount > 0)
                {
                    calHeaderShown = true;
                    _advCalHeader.gameObject.SetActive(true);
                    _advCalHeader.transform.SetSiblingIndex(sib++);
                }
                if (!rec.IsCalibrated && !coldHeaderShown && coldCount > 0 && calCount > 0)
                {
                    coldHeaderShown = true;
                    _advColdHeader.gameObject.SetActive(true);
                    _advColdHeader.transform.SetSiblingIndex(sib++);
                }
                av.Root.SetActive(true);
                av.Root.transform.SetSiblingIndex(sib++);

                ImpactReport rep = rec.Report;
                bool isBest = i == 0 && (rec.IsCalibrated || calCount == 0);
                av.Bg.color = isBest ? new Color(0.11f, 0.125f, 0.145f, 0.96f) : (i % 2 == 0 ? UiTheme.SurfaceCard : UiTheme.SurfaceCardAlt);
                av.Outline.enabled = isBest;
                av.Rank.text = isBest ? "★ #1" : ("#" + (i + 1));
                av.Rank.fontSize = isBest ? 15f : 13.5f;
                av.Rank.color = isBest ? UiTheme.Gold : (i < 3 ? UiTheme.Accent : UiTheme.TextMuted);

                UiFactory.ApplyIcon(av.IconBorder, av.Icon, av.Glyph, UiIconCache.ResolveUpgrade(rec, hero));

                string badge = rec.IsCalibrated
                    ? string.Format("<color=#45c5d2>[{0} · {1}]</color>", Loc.T("实战校准", "Calibrated"), rep.SampleCount)
                    : string.Format("<color=#9eb5c7>[{0}]</color>", Loc.T("理论预估", "Cold-start"));
                string slotTag = rec.IsSkill
                    ? ("[" + SkillSlotIds.Label(rec.Slot) + "]")
                    : ("[" + SkillSlotIds.Label(rec.Slot) + Loc.T("精粹", " Ess") + "]");
                string stepStr = rec.IsSkill
                    ? string.Format("Lv.{0} → Lv.{1}", rec.CurrentValue, rec.NextValue)
                    : string.Format("{0}% → {1}%", rec.CurrentValue, rec.NextValue);
                string costStr = rec.DreamDustCost > 0 ? string.Format("  <color=#ffd35a>{0}{1}</color>", rec.DreamDustCost, Loc.T("尘", " dust")) : string.Empty;

                av.Title.text = string.Format("{0} <b>{1}</b>  <size=84%><color=#9eb5c7>{2}</color>{3}  {4}</size>", slotTag, rec.DisplayName, stepStr, costStr, badge);
                av.Details.text = BuildAdvisorSummaryLine(rep);

                float barMetric = byRoi && rec.DustRoiPercentPer100.HasValue ? rec.DustRoiPercentPer100.Value : rec.ScorePercent;
                Color barCol = barMetric >= 0f ? (isBest ? UiTheme.Gold : UiTheme.Positive) : UiTheme.Negative;
                av.BarImg.color = barCol;
                UiFactory.SetSegment(av.BarSegs[0], 0f, Mathf.Clamp01(Math.Abs(barMetric) / maxScore));

                string headline;
                string subMetric;
                if (byRoi && rec.DustRoiPercentPer100.HasValue)
                {
                    headline = rec.DustRoiPercentPer100.Value.ToString("+0.#;-0.#;0") + "%";
                    subMetric = Loc.T("每100尘", "/100 dust");
                }
                else if (rep.WholeBuildDpsPercent.HasValue)
                {
                    headline = rep.WholeBuildDpsPercent.Value.ToString("+0.#;-0.#;0") + "%";
                    subMetric = Loc.T("整套 DPS", "Build DPS");
                }
                else if (rep.SlotOutputPercent.HasValue)
                {
                    headline = rep.SlotOutputPercent.Value.ToString("+0.#;-0.#;0") + "%*";
                    subMetric = Loc.T("单槽预估", "Slot Est.");
                }
                else
                {
                    headline = "—";
                    subMetric = Loc.T("辅助增益", "Utility");
                }
                av.Score.text = headline;
                av.Score.color = barMetric >= 0f ? UiTheme.Positive : UiTheme.Negative;
                av.ScoreSub.text = subMetric;
            }
            if (!calHeaderShown) _advCalHeader.gameObject.SetActive(false);
            if (!coldHeaderShown) _advColdHeader.gameObject.SetActive(false);
        }

        private void HideAdvisorPools()
        {
            _swapHeader.gameObject.SetActive(false);
            _advCalHeader.gameObject.SetActive(false);
            _advColdHeader.gameObject.SetActive(false);
            for (int i = 0; i < _swapPool.Count; i++) _swapPool[i].Root.SetActive(false);
            for (int i = 0; i < _advisorPool.Count; i++) _advisorPool[i].Root.SetActive(false);
        }

        private static string BuildAdvisorSummaryLine(ImpactReport rep)
        {
            List<string> parts = new List<string>();
            if (rep.PrimaryHit != null && rep.PrimaryHit.HasChange)
            {
                parts.Add(string.Format("{0} {1}→{2}", Loc.T("均伤", "Hit"), UiFactory.FormatAmount(rep.PrimaryHit.Current), UiFactory.FormatAmount(rep.PrimaryHit.Next)));
            }
            if (rep.CooldownChange != null && rep.CooldownChange.HasChange)
            {
                parts.Add(string.Format("CD {0:0.##}→{1:0.##}s", rep.CooldownChange.Current, rep.CooldownChange.Next));
            }
            if (rep.DustRoiPercentPer100.HasValue && rep.DreamDustCost > 0)
            {
                parts.Add(string.Format("{0}{1}", rep.DustRoiPercentPer100.Value.ToString("+0.#;-0.#;0"), Loc.T("%/100尘", "%/100d")));
            }
            for (int i = 0; i < Math.Min(3, rep.StatChanges.Count); i++)
            {
                MetricChange s = rep.StatChanges[i];
                if (s.Kind == MetricKind.Percent) parts.Add(string.Format("{0} +{1:0.#}pp", s.Label, s.Delta * 100f));
                else parts.Add(string.Format("{0} {1:+0.#;-0.#;0}", s.Label, s.Delta));
            }
            for (int i = 0; i < Math.Min(2, rep.PrimaryMetrics.Count); i++)
            {
                MetricChange pm = rep.PrimaryMetrics[i];
                if (!pm.HasChange) continue;
                // FIX: check MetricKind.Percent explicitly (fixes "0→1" bug for ratio/percent essences!)
                if (pm.Kind == MetricKind.Percent)
                {
                    parts.Add(string.Format("{0} {1:0.#}%→{2:0.#}%", pm.Label, pm.Current * 100f, pm.Next * 100f));
                }
                else
                {
                    parts.Add(string.Format("{0} {1}→{2}", pm.Label, UiFactory.FormatAmount(pm.Current), UiFactory.FormatAmount(pm.Next)));
                }
            }
            return parts.Count > 0 ? string.Join("  ·  ", parts.ToArray()) : Loc.T("详见技能悬浮窗展开拆解", "Hover item tooltip for breakdown");
        }

        // =========================================================================
        // Tab 2: Survival & Support (Pooled)
        // =========================================================================
        private void RefreshSupportPage()
        {
            ModConfig cfg = _mod.Config;
            ScopeSummary sum = _mod.Combat.GetSummary(cfg.DetailScope);
            float healTotal = sum.EffectiveHealing + sum.Overhealing;
            float healEff = healTotal > 0.01f ? (sum.EffectiveHealing / healTotal * 100f) : 0f;
            float shieldEff = sum.ShieldGranted > 0.01f ? (sum.ShieldAbsorbed / sum.ShieldGranted * 100f) : 0f;

            _supportSummary.text = string.Format(
                "{0} {1} ({2:0.#}% {3})   ·   {4} {5}   ·   {6} {7} / {8} {9}\n{10} {11} ({12:0.#}% {13})   ·   {14} {15}   ·   {16} {17}",
                Loc.T("有效治疗", "Heal"), UiFactory.FormatAmount(sum.EffectiveHealing), healEff, Loc.T("利用", "eff"),
                Loc.T("过量", "Over"), UiFactory.FormatAmount(sum.Overhealing),
                Loc.T("自疗", "Self"), UiFactory.FormatAmount(sum.SelfHealing),
                Loc.T("友疗", "Ally"), UiFactory.FormatAmount(sum.AllyHealing),
                Loc.T("赋予护盾", "Shield"), UiFactory.FormatAmount(sum.ShieldGranted), shieldEff, Loc.T("吸收率", "used"),
                Loc.T("实际承伤", "Taken"), UiFactory.FormatAmount(sum.DamageTaken),
                Loc.T("护甲/免疫", "Mit"), UiFactory.FormatAmount(sum.ArmorPrevented + sum.ImmunityPrevented));

            List<SupportRow> rows = _mod.Combat.GetSupportRows(cfg.DetailScope, cfg.DetailRows);
            bool multiSup = HasMultiSupportPlayers(rows);
            Hero liveHero = DewPlayer.local != null ? DewPlayer.local.hero : null;

            float maxOut = 1f, maxDef = 1f;
            List<SupportRow> outRows = new List<SupportRow>();
            List<SupportRow> defRows = new List<SupportRow>();
            for (int i = 0; i < rows.Count; i++)
            {
                float o = rows[i].EffectiveHeal + rows[i].Overheal + rows[i].ShieldGranted;
                float d = rows[i].DamageTaken + rows[i].ShieldAbsorbed + rows[i].ArmorPrevented + rows[i].ImmunityPrevented;
                if (o > 0.01f) { outRows.Add(rows[i]); if (o > maxOut) maxOut = o; }
                if (d > 0.01f) { defRows.Add(rows[i]); if (d > maxDef) maxDef = d; }
            }

            BindSupportPool(_supLeftContent, _supLeftPool, _supLeftEmpty, outRows, true, maxOut, multiSup && cfg.IncludePlayerName, liveHero);
            BindSupportPool(_supRightContent, _supRightPool, _supRightEmpty, defRows, false, maxDef, multiSup && cfg.IncludePlayerName, liveHero);
        }

        private static void BindSupportPool(Transform parent, List<SupportCardView> pool, TextMeshProUGUI emptyNote, List<SupportRow> rows, bool isOutput, float maxVal, bool includePlayer, Hero liveHero)
        {
            while (pool.Count < rows.Count)
            {
                GameObject card = UiFactory.Card("SupCard" + pool.Count, parent, UiTheme.SurfaceCard, false);
                UiFactory.SetLayout(card, -1f, 52f, 1f, 0f);
                HorizontalLayoutGroup hl = card.AddComponent<HorizontalLayoutGroup>();
                hl.spacing = 8f;
                hl.padding = new RectOffset(8, 10, 5, 5);
                hl.childAlignment = TextAnchor.MiddleLeft;
                hl.childControlWidth = true;
                hl.childControlHeight = true;
                hl.childForceExpandWidth = false;
                SupportCardView v = new SupportCardView { Root = card, Bg = card.GetComponent<Image>() };
                UiFactory.IconBadge(card.transform, 28f, out v.IconBorder, out v.Icon, out v.Glyph);
                GameObject col = UiFactory.Vertical("Col", card.transform, 2f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(col, -1f, -1f, 1f, 0f);
                GameObject top = UiFactory.Horizontal("Top", col.transform, 6f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(top, -1f, 18f, 1f, 0f);
                v.Left = UiFactory.Text("Left", top.transform, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
                UiFactory.SetLayout(v.Left.gameObject, -1f, -1f, 1f, 0f);
                v.Right = UiFactory.Text("Right", top.transform, string.Empty, 12f, TextAlignmentOptions.MidlineRight, UiTheme.Gold, false, false);
                UiFactory.SetLayout(v.Right.gameObject, 72f, -1f, 0f, 0f);
                v.Sub = UiFactory.Text("Sub", col.transform, string.Empty, 10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
                Color[] cols = isOutput
                    ? new[] { UiTheme.Heal, UiTheme.Shield, new Color(0.50f, 0.56f, 0.62f, 0.7f) }
                    : new[] { UiTheme.Negative, UiTheme.Shield, UiTheme.Accent };
                UiFactory.SegmentBar(col.transform, 3.5f, out v.Segs, cols);
                pool.Add(v);
            }

            for (int i = 0; i < pool.Count; i++)
            {
                SupportCardView v = pool[i];
                if (i >= rows.Count) { v.Root.SetActive(false); continue; }
                v.Root.SetActive(true);
                SupportRow r = rows[i];
                v.Bg.color = i % 2 == 0 ? UiTheme.SurfaceCard : UiTheme.SurfaceCardAlt;
                string title = r.DisplayName(includePlayer);
                v.Left.text = (i + 1) + ". " + title;
                if (isOutput)
                {
                    float outVal = r.EffectiveHeal + r.Overheal + r.ShieldGranted;
                    v.Right.text = UiFactory.FormatAmount(r.EffectiveHeal + r.ShieldGranted);
                    v.Sub.text = string.Format("{0} {1} ({2} {3}) · {4} {5}", Loc.T("有效疗", "H"), UiFactory.FormatAmount(r.EffectiveHeal), Loc.T("过", "OH"), UiFactory.FormatAmount(r.Overheal), Loc.T("盾", "S"), UiFactory.FormatAmount(r.ShieldGranted));
                    UiFactory.ApplyIcon(v.IconBorder, v.Icon, v.Glyph, UiIconCache.ResolveSkill(!string.IsNullOrEmpty(r.SkillKey) ? r.SkillKey : r.TechnicalName, r.SkillConfigIndex, liveHero));
                    float scale = Mathf.Clamp01(outVal / maxVal);
                    float d = Math.Max(0.01f, outVal);
                    float c0 = scale * r.EffectiveHeal / d;
                    float c1 = scale * r.ShieldGranted / d;
                    float c2 = scale * r.Overheal / d;
                    UiFactory.SetSegment(v.Segs[0], 0f, c0);
                    UiFactory.SetSegment(v.Segs[1], c0, c0 + c1);
                    UiFactory.SetSegment(v.Segs[2], c0 + c1, c0 + c1 + c2);
                }
                else
                {
                    float defVal = r.DamageTaken + r.ShieldAbsorbed + r.ArmorPrevented + r.ImmunityPrevented;
                    v.Right.text = UiFactory.FormatAmount(defVal);
                    v.Sub.text = string.Format("{0} {1} · {2} {3} · {4} {5}", Loc.T("掉血", "HP"), UiFactory.FormatAmount(r.DamageTaken), Loc.T("盾吸", "Abs"), UiFactory.FormatAmount(r.ShieldAbsorbed), Loc.T("甲/免", "Mit"), UiFactory.FormatAmount(r.ArmorPrevented + r.ImmunityPrevented));
                    UiFactory.ApplyIcon(v.IconBorder, v.Icon, v.Glyph, new UiIconInfo { RarityColor = UiTheme.Negative, FallbackGlyph = Loc.T("防", "D") });
                    float scale = Mathf.Clamp01(defVal / maxVal);
                    float d = Math.Max(0.01f, defVal);
                    float c0 = scale * r.DamageTaken / d;
                    float c1 = scale * r.ShieldAbsorbed / d;
                    float c2 = scale * (r.ArmorPrevented + r.ImmunityPrevented) / d;
                    UiFactory.SetSegment(v.Segs[0], 0f, c0);
                    UiFactory.SetSegment(v.Segs[1], c0, c0 + c1);
                    UiFactory.SetSegment(v.Segs[2], c0 + c1, c0 + c1 + c2);
                }
            }
            emptyNote.gameObject.SetActive(rows.Count == 0);
            emptyNote.text = isOutput ? Loc.T("暂无治疗或护盾产出。", "No healing or shield output yet.") : Loc.T("暂无承伤或防御抵消记录。", "No damage taken or mitigation yet.");
            emptyNote.transform.SetAsLastSibling();
        }

        // =========================================================================
        // Tab 3 & Tab 4: Skill Control & Settings (13-Language Selector + Hotkeys)
        // =========================================================================
        private void RefreshSkillStatsText()
        {
            AutoCastController ac = _mod.AutoCast;
            _skillStats.text = string.Format(
                "{0}: {1}    {2}: {3}    {4}: {5}",
                Loc.T("观察自动施法", "Seen"), ac.AutoCastsSeen,
                Loc.T("改写目标", "Rewritten"), ac.TargetsRewritten,
                Loc.T("最近", "Last"), string.IsNullOrEmpty(ac.LastRewrite) ? "-" : ac.LastRewrite);
        }

        private void BuildSkillControlPage()
        {
            if (_skillBuilt) return;
            _skillBuilt = true;
            ModConfig cfg = _mod.Config;

            GameObject card = UiFactory.Card("ToggleCard", _skillContent, UiTheme.SurfaceCard, false);
            VerticalLayoutGroup cvl = card.AddComponent<VerticalLayoutGroup>();
            cvl.spacing = 4f;
            cvl.padding = new RectOffset(12, 12, 10, 10);
            cvl.childControlWidth = true;
            cvl.childControlHeight = true;
            cvl.childForceExpandWidth = true;
            cvl.childForceExpandHeight = false;

            Transform colA, colB;
            CreateTwoColumns(card.transform, out colA, out colB);
            AddToggle(colA, Loc.T("启用自动施法目标控制", "Enable auto-cast control"), delegate { return cfg.EnableSkillControl; }, delegate(bool v) { cfg.EnableSkillControl = v; });
            AddToggle(colA, Loc.T("仅在房主/服务端改写", "Server-only rewrite"), delegate { return cfg.AutoCastServerOnly; }, delegate(bool v) { cfg.AutoCastServerOnly = v; });
            AddToggle(colA, Loc.T("群体净化强制对自身释放", "Force MassCleanse to self"), delegate { return cfg.ForceMassCleanseToSelf; }, delegate(bool v) { cfg.ForceMassCleanseToSelf = v; });
            AddToggle(colB, Loc.T("净化类技能优先自身", "Prefer self for cleanse"), delegate { return cfg.PreferSelfForCleanse; }, delegate(bool v) { cfg.PreferSelfForCleanse = v; });
            AddToggle(colB, Loc.T("辅助技能优先低血量队友", "Prefer lowest-HP ally"), delegate { return cfg.PreferLowestHealthAlly; }, delegate(bool v) { cfg.PreferLowestHealthAlly = v; });
            AddToggle(colB, Loc.T("显示改写通知日志", "Log rewrite notifications"), delegate { return cfg.ShowRewriteNotifications; }, delegate(bool v) { cfg.ShowRewriteNotifications = v; });

            GameObject inputCard = UiFactory.Card("InputCard", _skillContent, UiTheme.SurfaceCard, false);
            VerticalLayoutGroup ivl = inputCard.AddComponent<VerticalLayoutGroup>();
            ivl.spacing = 6f;
            ivl.padding = new RectOffset(12, 12, 10, 12);
            ivl.childControlWidth = true;
            ivl.childControlHeight = true;
            ivl.childForceExpandWidth = true;
            ivl.childForceExpandHeight = false;
            AddInput(inputCard.transform, Loc.T("友方技能关键词（逗号分隔）", "Friendly skill keywords (CSV)"), delegate { return cfg.FriendlySkillKeywords; }, delegate(string v) { cfg.FriendlySkillKeywords = v; });
            AddInput(inputCard.transform, Loc.T("强制自身关键词（逗号分隔）", "Self-target keywords (CSV)"), delegate { return cfg.SelfSkillKeywords; }, delegate(string v) { cfg.SelfSkillKeywords = v; });
            AddInput(inputCard.transform, Loc.T("禁止改写关键词（逗号分隔）", "Never-rewrite keywords (CSV)"), delegate { return cfg.NeverRewriteKeywords; }, delegate(string v) { cfg.NeverRewriteKeywords = v; });
        }

        private void BuildSettingsPage()
        {
            if (_settingsBuilt) return;
            _settingsBuilt = true;
            ModConfig cfg = _mod.Config;

            Transform colL, colR;
            CreateTwoColumns(_settingsContent, out colL, out colR);

            // Left card: Telemetry & Prediction
            GameObject c1 = MakeSettingsCard(colL, Loc.T("遥测与预测引擎", "Telemetry & Prediction"));
            AddToggle(c1.transform, Loc.T("启用战斗数据收集", "Enable combat telemetry"), delegate { return cfg.EnableCombatInsight; }, delegate(bool v) { cfg.EnableCombatInsight = v; });
            AddToggle(c1.transform, Loc.T("升级弹窗显示收益预测", "Show upgrade impact preview"), delegate { return cfg.ShowUpgradeImpactPreview; }, delegate(bool v) { cfg.ShowUpgradeImpactPreview = v; });
            AddToggle(c1.transform, Loc.T("升级弹窗显示全身顺位徽章", "Show Tooltip build-rank badge"), delegate { return cfg.ShowTooltipRankBadge; }, delegate(bool v) { cfg.ShowTooltipRankBadge = v; });
            AddToggle(c1.transform, Loc.T("掉落/商店精粹显示最佳槽位", "Show ground essence socket advice"), delegate { return cfg.ShowGroundGemAdvice; }, delegate(bool v) { cfg.ShowGroundGemAdvice = v; });
            AddToggle(c1.transform, Loc.T("显示构筑诊断雷达", "Show build diagnostic radar"), delegate { return cfg.ShowBuildDiagnostics; }, delegate(bool v) { cfg.ShowBuildDiagnostics = v; });
            AddToggle(c1.transform, Loc.T("普通悬浮窗显示实测数据", "Show live synergy preview"), delegate { return cfg.ShowBuildSynergyPreview; }, delegate(bool v) { cfg.ShowBuildSynergyPreview = v; });
            AddToggle(c1.transform, Loc.T("记录处理器归因", "Track processor attributions"), delegate { return cfg.TrackProcessorContributions; }, delegate(bool v) { cfg.TrackProcessorContributions = v; });
            AddToggle(c1.transform, Loc.T("记录公式缩放向量", "Track formula scaling vectors"), delegate { return cfg.TrackFormulaBreakdown; }, delegate(bool v) { cfg.TrackFormulaBreakdown = v; });
            AddToggle(c1.transform, Loc.T("计入木桩/训练目标", "Include training targets"), delegate { return cfg.IncludeTrainingTargets; }, delegate(bool v) { cfg.IncludeTrainingTargets = v; });
            AddToggle(c1.transform, Loc.T("计入 NoTracking 伤害", "Include NoTracking damage"), delegate { return cfg.IncludeNoTrackingDamage; }, delegate(bool v) { cfg.IncludeNoTrackingDamage = v; });
            AddToggle(c1.transform, Loc.T("计入环境伤害", "Include environment damage"), delegate { return cfg.IncludeEnvironmentDamage; }, delegate(bool v) { cfg.IncludeEnvironmentDamage = v; });
            AddToggle(c1.transform, Loc.T("计入友军伤害", "Include friendly damage"), delegate { return cfg.IncludeFriendlyDamage; }, delegate(bool v) { cfg.IncludeFriendlyDamage = v; });
            AddToggle(c1.transform, Loc.T("计入可破坏物伤害", "Include prop damage"), delegate { return cfg.IncludePropDamage; }, delegate(bool v) { cfg.IncludePropDamage = v; });
            AddToggle(c1.transform, Loc.T("多人显示玩家名", "Show player names"), delegate { return cfg.IncludePlayerName; }, delegate(bool v) { cfg.IncludePlayerName = v; });
            AddToggle(c1.transform, Loc.T("显示技术类型名", "Show technical names"), delegate { return cfg.ShowTechnicalSourceNames; }, delegate(bool v) { cfg.ShowTechnicalSourceNames = v; });

            // Right card: Language, Hotkeys & HUD
            GameObject c2 = MakeSettingsCard(colR, Loc.T("语言、快捷键与 HUD", "Language, Hotkeys & HUD"));

            // Language selector row
            GameObject langRow = UiFactory.Horizontal("LangRow", c2.transform, 6f, new RectOffset(4, 4, 2, 2), TextAnchor.MiddleLeft);
            UiFactory.SetLayout(langRow, -1f, 28f, 1f, 0f);
            TextMeshProUGUI lLbl = UiFactory.Text("Lbl", langRow.transform, Loc.T("界面语言", "Language"), 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            UiFactory.SetLayout(lLbl.gameObject, 120f, -1f, 0f, 0f);
            Button langBtn = UiFactory.Button("LangCycle", langRow.transform, Loc.LanguageDisplayName(cfg.LanguageOverride), 11.5f, -1f, 24f, delegate
            {
                cfg.LanguageOverride = Loc.NextLanguageOverride(cfg.LanguageOverride);
                _mod.Ui.ForceLocalizationRefresh();
            });
            UiFactory.Button("LangReload", langRow.transform, Loc.T("重载语言包", "Reload"), 11f, 92f, 24f, delegate
            {
                _mod.ReloadLocalizationOverrides();
                _status.text = _mod.Status;
            });
            _bindings.Add(new ControlBinding { Refresh = delegate { SetBtnText(langBtn, Loc.LanguageDisplayName(cfg.LanguageOverride)); } });

            // Hotkeys row
            GameObject hk1 = UiFactory.Horizontal("HkToggle", c2.transform, 6f, new RectOffset(4, 4, 2, 2), TextAnchor.MiddleLeft);
            UiFactory.SetLayout(hk1, -1f, 28f, 1f, 0f);
            TextMeshProUGUI h1Lbl = UiFactory.Text("Lbl", hk1.transform, Loc.T("打开工作台按键", "Workbench hotkey"), 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            UiFactory.SetLayout(h1Lbl.gameObject, 210f, -1f, 0f, 0f);
            _hkToggleBtn = UiFactory.Button("HkToggleBtn", hk1.transform, cfg.ToggleWindowKey.ToString(), 11.5f, -1f, 24f, delegate
            {
                _capturingHotkeyKind = _capturingHotkeyKind == 1 ? 0 : 1;
                RefreshHotkeyButtons();
            });

            GameObject hk2 = UiFactory.Horizontal("HkReset", c2.transform, 6f, new RectOffset(4, 4, 2, 2), TextAnchor.MiddleLeft);
            UiFactory.SetLayout(hk2, -1f, 28f, 1f, 0f);
            TextMeshProUGUI h2Lbl = UiFactory.Text("Lbl", hk2.transform, Loc.T("重置统计按键", "Reset stats hotkey"), 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            UiFactory.SetLayout(h2Lbl.gameObject, 210f, -1f, 0f, 0f);
            _hkResetBtn = UiFactory.Button("HkResetBtn", hk2.transform, cfg.ResetStatsKey.ToString(), 11.5f, -1f, 24f, delegate
            {
                _capturingHotkeyKind = _capturingHotkeyKind == 2 ? 0 : 2;
                RefreshHotkeyButtons();
            });

            AddToggle(c2.transform, Loc.T("显示常驻悬浮 HUD", "Show pinned HUD"), delegate { return cfg.ShowPinnedPanel; }, delegate(bool v) { cfg.ShowPinnedPanel = v; });
            AddToggle(c2.transform, Loc.T("锁定 HUD 位置（防误拖）", "Lock HUD position"), delegate { return cfg.HudLocked; }, delegate(bool v) { cfg.HudLocked = v; });

            GameObject modeRow = UiFactory.Horizontal("BarColorRow", c2.transform, 6f, new RectOffset(4, 4, 2, 2), TextAnchor.MiddleLeft);
            UiFactory.SetLayout(modeRow, -1f, 28f, 1f, 0f);
            TextMeshProUGUI mcLbl = UiFactory.Text("Lbl", modeRow.transform, Loc.T("HUD 进度条配色", "HUD Bar Colors"), 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            UiFactory.SetLayout(mcLbl.gameObject, 150f, -1f, 0f, 0f);
            Button cCausal = UiFactory.Button("BarCausal", modeRow.transform, Loc.T("因果构成", "Causal"), 11.5f, -1f, 24f, null);
            Button cType = UiFactory.Button("BarType", modeRow.transform, Loc.T("伤害类型", "Dmg Type"), 11.5f, -1f, 24f, null);
            cCausal.onClick.AddListener(delegate { cfg.HudBarColorMode = HudBarColorModes.Causal; UiFactory.SetButtonSelected(cCausal, true); UiFactory.SetButtonSelected(cType, false); });
            cType.onClick.AddListener(delegate { cfg.HudBarColorMode = HudBarColorModes.DamageType; UiFactory.SetButtonSelected(cCausal, false); UiFactory.SetButtonSelected(cType, true); });
            _bindings.Add(new ControlBinding
            {
                Refresh = delegate
                {
                    bool isCausal = cfg.HudBarColorMode == HudBarColorModes.Causal;
                    UiFactory.SetButtonSelected(cCausal, isCausal);
                    UiFactory.SetButtonSelected(cType, !isCausal);
                }
            });

            AddSlider(c2.transform, Loc.T("HUD 宽度", "HUD width"), 340f, 680f, true, "0", delegate { return cfg.PanelWidth; }, delegate(float v) { cfg.PanelWidth = v; });
            AddSlider(c2.transform, Loc.T("HUD 不透明度", "HUD opacity"), 0.30f, 0.98f, false, "0.00", delegate { return cfg.PanelOpacity; }, delegate(float v) { cfg.PanelOpacity = v; });
            AddSlider(c2.transform, Loc.T("HUD 最大行数", "HUD max rows"), 3f, 14f, true, "0", delegate { return cfg.PanelRows; }, delegate(float v) { cfg.PanelRows = Mathf.RoundToInt(v); });
            AddSlider(c2.transform, Loc.T("详情最大行数", "Detail max rows"), 10f, 120f, true, "0", delegate { return cfg.DetailRows; }, delegate(float v) { cfg.DetailRows = Mathf.RoundToInt(v); });
            AddSlider(c2.transform, Loc.T("联机同步间隔 (秒)", "Sync interval (s)"), 1f, 5f, false, "0.0", delegate { return cfg.MultiplayerSyncInterval; }, delegate(float v) { cfg.MultiplayerSyncInterval = v; });

            GameObject resetPosRow = UiFactory.Horizontal("ResetPos", c2.transform, 8f, new RectOffset(4, 4, 6, 2), TextAnchor.MiddleLeft);
            UiFactory.SetLayout(resetPosRow, -1f, 28f, 1f, 0f);
            UiFactory.Button("ResetHudPos", resetPosRow.transform, Loc.T("重置 HUD 到右上默认位", "Reset HUD Position"), 12f, -1f, 26f, delegate
            {
                cfg.HasHudPosition = false;
                cfg.HudLocked = false;
                RefreshControlsFromConfig();
                _mod.SetStatus(Loc.T("HUD 已恢复默认右上位置。", "HUD position reset."));
                _status.text = _mod.Status;
            });
            RefreshHotkeyButtons();
        }

        private static GameObject MakeSettingsCard(Transform parent, string title)
        {
            GameObject card = UiFactory.Card("Card_" + title, parent, UiTheme.SurfaceCard, false);
            VerticalLayoutGroup vl = card.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 4f;
            vl.padding = new RectOffset(12, 12, 10, 12);
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            UiFactory.Text("Title", card.transform, title, 13.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            UiFactory.Divider(card.transform, 1f);
            return card;
        }

        private static void CreateTwoColumns(Transform parent, out Transform left, out Transform right)
        {
            GameObject row = UiFactory.Horizontal("TwoCols", parent, 10f, null, TextAnchor.UpperLeft);
            GameObject l = UiFactory.Vertical("ColL", row.transform, 6f, null, TextAnchor.UpperLeft);
            UiFactory.SetLayout(l, -1f, -1f, 0.5f, 0f);
            GameObject r = UiFactory.Vertical("ColR", row.transform, 6f, null, TextAnchor.UpperLeft);
            UiFactory.SetLayout(r, -1f, -1f, 0.5f, 0f);
            left = l.transform;
            right = r.transform;
        }

        private void RebuildDynamicControls()
        {
            ClearChildren(_skillContent);
            ClearChildren(_settingsContent);
            _bindings.Clear();
            _hkToggleBtn = null;
            _hkResetBtn = null;
            _skillBuilt = false;
            _settingsBuilt = false;
            BuildSkillControlPage();
            BuildSettingsPage();
        }

        private void RefreshControlsFromConfig()
        {
            _suppressControls = true;
            try
            {
                for (int i = 0; i < _bindings.Count; i++) _bindings[i].Refresh();
                RefreshHotkeyButtons();
            }
            finally { _suppressControls = false; }
        }

        private void AddToggle(Transform parent, string label, Func<bool> getter, Action<bool> setter)
        {
            TextMeshProUGUI lbl;
            Toggle t = UiFactory.ToggleRow(parent, label, 12.5f, getter, delegate(bool v) { if (!_suppressControls) setter(v); }, out lbl);
            _bindings.Add(new ControlBinding { Refresh = delegate { t.isOn = getter(); } });
        }

        private void AddSlider(Transform parent, string label, float min, float max, bool whole, string fmt, Func<float> getter, Action<float> setter)
        {
            TextMeshProUGUI lbl, val;
            Slider s = UiFactory.SliderRow(parent, label, min, max, whole, fmt, 12.5f, getter, delegate(float v) { if (!_suppressControls) setter(v); }, out lbl, out val);
            _bindings.Add(new ControlBinding { Refresh = delegate { float cur = getter(); s.value = cur; val.text = cur.ToString(fmt); } });
        }

        private void AddInput(Transform parent, string label, Func<string> getter, Action<string> setter)
        {
            TextMeshProUGUI lbl;
            TMP_InputField input = UiFactory.InputRow(parent, label, 12.5f, getter, delegate(string v) { if (!_suppressControls) setter(v); }, out lbl);
            _bindings.Add(new ControlBinding { Refresh = delegate { input.text = getter() ?? string.Empty; } });
        }

        private static DamageSourceRow FindPrimarySource(List<DamageSourceRow> sources, string playerKey, int slot, string rootSkillKey)
        {
            DamageSourceRow best = null;
            for (int i = 0; i < sources.Count; i++)
            {
                DamageSourceRow r = sources[i];
                if (!string.Equals(r.PlayerKey, playerKey, StringComparison.Ordinal)) continue;
                bool match = string.Equals(r.SkillKey, rootSkillKey, StringComparison.Ordinal) || (slot != SkillSlotIds.Unknown && r.SkillSlot == slot);
                if (!match) continue;
                if (best == null || r.EffectiveDamage > best.EffectiveDamage) best = r;
            }
            return best;
        }

        private static void CopyBucketsToBuf(float[] src, float[] dst)
        {
            for (int i = 0; i < dst.Length; i++) dst[i] = 0f;
            if (src == null || src.Length == 0) return;
            int n = Math.Min(src.Length, dst.Length);
            int sOff = src.Length - n;
            int dOff = dst.Length - n;
            for (int i = 0; i < n; i++) dst[dOff + i] = src[sOff + i];
        }

        private static GameObject CreatePage(string name, Transform parent)
        {
            GameObject page = UiFactory.Vertical(name, parent, 8f, null, TextAnchor.UpperLeft);
            UiFactory.Stretch(page.GetComponent<RectTransform>(), 0f, 0f);
            return page;
        }

        private static void SetBtnText(Button btn, string text)
        {
            if (btn == null) return;
            TextMeshProUGUI t = btn.GetComponentInChildren<TextMeshProUGUI>(true);
            if (t != null) t.text = text;
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--) UObject.Destroy(parent.GetChild(i).gameObject);
        }

        private static List<string> CollectDistinctPlayers(List<CausalSlotRow> rows)
        {
            List<string> list = new List<string>();
            for (int i = 0; i < rows.Count; i++)
            {
                string pk = rows[i].PlayerKey;
                if (string.IsNullOrEmpty(pk) || pk == "environment" || list.Contains(pk)) continue;
                list.Add(pk);
            }
            return list;
        }

        private static string FindPlayerName(List<CausalSlotRow> rows, string playerKey)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].PlayerKey == playerKey && !string.IsNullOrEmpty(rows[i].PlayerName)) return rows[i].PlayerName;
            }
            return playerKey;
        }

        private static bool HasMultiSupportPlayers(List<SupportRow> rows)
        {
            string first = null;
            for (int i = 0; i < rows.Count; i++)
            {
                string pk = rows[i].PlayerKey;
                if (string.IsNullOrEmpty(pk) || pk == "environment") continue;
                if (first == null) first = pk;
                else if (first != pk) return true;
            }
            return false;
        }
    }
}
