using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Tab 0: Build Causality Master-Detail Workbench, Boss TTK KPI, Scrollable 20-Encounter History,
    /// Player-Scoped Diagnostic Radar, and Dynamic 5+ Player Co-op Filter.
    /// </summary>
    internal sealed class CausalityTabView
    {
        private readonly CombatInsightWindow _host;
        private readonly ShapeOfDreamsSkillControl _mod;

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

        private readonly GameObject _encounterStripRoot;
        private readonly Transform _encounterStripContent;
        private readonly List<GameObject> _encounterChips = new List<GameObject>();
        private int _selectedEncounterId = -1; // -1 = live scope

        private readonly GameObject _diagCard;
        private readonly Transform _diagRow;
        private readonly List<GameObject> _diagPills = new List<GameObject>();
        private string _swapCacheKey;
        private SocketSwapRecommendation _cachedTopSwap;

        private readonly ScrollRect _leftScroll;
        private readonly ScrollRect _rightScroll;
        private readonly Transform _leftContent;
        private readonly Transform _rightContent;
        private readonly GameObject _playerFilterRoot;
        private readonly Transform _playerFilterContent;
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
        private string _selectedSlotRowKey = string.Empty;

        public int SelectedEncounterId { get { return _selectedEncounterId; } }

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
            public string BoundKey;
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

        public CausalityTabView(CombatInsightWindow host, Transform pageRoot)
        {
            _host = host;
            _mod = host.Mod;

            GameObject kpiStrip = UiFactory.Horizontal("KpiStrip", pageRoot, 8f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(kpiStrip, -1f, 78f, 1f, 0f);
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
            stRt.anchorMax = new Vector2(0.54f, 1f);
            stRt.pivot = new Vector2(0f, 1f);
            stRt.offsetMin = new Vector2(10f, -21f);
            stRt.offsetMax = new Vector2(-4f, -4f);

            _kpiSparkPeak = UiFactory.Text("SparkPeak", sparkCard.transform, string.Empty, 10.5f, TextAlignmentOptions.TopRight, UiTheme.Accent, false, false);
            _kpiSparkPeak.enableAutoSizing = true;
            _kpiSparkPeak.fontSizeMin = 8.5f;
            _kpiSparkPeak.fontSizeMax = 10.5f;
            RectTransform pkRt = _kpiSparkPeak.rectTransform;
            pkRt.anchorMin = new Vector2(0.54f, 1f);
            pkRt.anchorMax = new Vector2(1f, 1f);
            pkRt.pivot = new Vector2(1f, 1f);
            pkRt.offsetMin = new Vector2(4f, -21f);
            pkRt.offsetMax = new Vector2(-10f, -4f);

            GameObject spGo = UiFactory.Rect("Spark", sparkCard.transform);
            _kpiSpark = spGo.AddComponent<DpsSparklineGraphic>();
            _kpiSpark.raycastTarget = false;
            RectTransform spRt = spGo.GetComponent<RectTransform>();
            spRt.anchorMin = Vector2.zero;
            spRt.anchorMax = Vector2.one;
            spRt.offsetMin = new Vector2(8f, 6f);
            spRt.offsetMax = new Vector2(-8f, -23f);

            // Scrollable 20-Encounter History Chip Strip
            UiFactory.HorizontalScrollStrip(pageRoot, "EncounterStrip", 6f, out _encounterStripRoot, out _encounterStripContent);
            UiFactory.SetLayout(_encounterStripRoot, -1f, 26f, 1f, 0f);
            _encounterStripRoot.SetActive(false);

            // Diagnostic Radar Bar
            _diagCard = UiFactory.Card("DiagRadar", pageRoot, new Color(0.055f, 0.085f, 0.120f, 0.90f), false);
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

            GameObject split = UiFactory.Horizontal("Split", pageRoot, 10f, null, TextAnchor.UpperLeft);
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
            GameObject leftScrollGo;
            _leftScroll = UiFactory.ScrollView(leftPane.transform, "LeftScroll", out leftScrollGo, out _leftContent);
            UiFactory.SetLayout(leftScrollGo, -1f, -1f, 1f, 1f);

            // Horizontal scrollable player filter supporting 5+ co-op players (DewMorePlayers)
            UiFactory.HorizontalScrollStrip(_leftContent, "PlayerFilter", 4f, out _playerFilterRoot, out _playerFilterContent);
            UiFactory.SetLayout(_playerFilterRoot, -1f, 26f, 1f, 0f);
            _playerFilterRoot.SetActive(false);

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
            allBtn.onClick.AddListener(delegate
            {
                _selectedSlotRowKey = string.Empty;
                UiFactory.ResetScrollTop(_rightScroll);
                Refresh(true);
            });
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
            GameObject rightScrollGo;
            _rightScroll = UiFactory.ScrollView(rightPane.transform, "RightScroll", out rightScrollGo, out _rightContent);
            UiFactory.SetLayout(rightScrollGo, -1f, -1f, 1f, 1f);

            // Pooled Right Detail Widgets — generous line heights so non-CJK fonts never clip
            _slotHeroCard = UiFactory.Card("SlotHeroCard", _rightContent, UiTheme.SurfaceCardAlt, false);
            UiFactory.SetLayout(_slotHeroCard, -1f, 104f, 1f, 0f);
            VerticalLayoutGroup hvl = _slotHeroCard.AddComponent<VerticalLayoutGroup>();
            hvl.spacing = 6f;
            hvl.padding = new RectOffset(12, 12, 10, 10);
            hvl.childControlWidth = true;
            hvl.childControlHeight = true;
            hvl.childForceExpandWidth = true;
            hvl.childForceExpandHeight = false;
            GameObject head = UiFactory.Horizontal("Head", _slotHeroCard.transform, 10f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(head, -1f, 44f, 1f, 0f);
            UiFactory.IconBadge(head.transform, 38f, out _heroIconBorder, out _heroIcon, out _heroIconGlyph);
            GameObject meta = UiFactory.Vertical("Meta", head.transform, 2f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(meta, -1f, 44f, 1f, 0f);
            _heroName = UiFactory.Text("Name", meta.transform, string.Empty, 15.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, true, false);
            UiFactory.SetLayout(_heroName.gameObject, -1f, 22f, 1f, 0f);
            _heroSub = UiFactory.Text("Sub", meta.transform, string.Empty, 11.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
            _heroSub.enableAutoSizing = true;
            _heroSub.fontSizeMin = 8.5f;
            _heroSub.fontSizeMax = 11.5f;
            UiFactory.SetLayout(_heroSub.gameObject, -1f, 18f, 1f, 0f);
            UiFactory.SegmentBar(_slotHeroCard.transform, 8f, out _heroCausalSegs, new[] { UiTheme.CausalDirect, UiTheme.CausalChain, UiTheme.CausalProc });
            _heroLegend = UiFactory.Text("CausalLegend", _slotHeroCard.transform, string.Empty, 11f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            _heroLegend.enableAutoSizing = true;
            _heroLegend.fontSizeMin = 8.5f;
            _heroLegend.fontSizeMax = 11f;
            UiFactory.SetLayout(_heroLegend.gameObject, -1f, 18f, 1f, 0f);
            _slotHeroCard.SetActive(false);

            _scalingCard = UiFactory.Card("ScalingCard", _rightContent, UiTheme.SurfaceCard, false);
            UiFactory.SetLayout(_scalingCard, -1f, 74f, 1f, 0f);
            VerticalLayoutGroup svl = _scalingCard.AddComponent<VerticalLayoutGroup>();
            svl.spacing = 4f;
            svl.padding = new RectOffset(12, 12, 8, 8);
            svl.childControlWidth = true;
            svl.childControlHeight = true;
            svl.childForceExpandWidth = true;
            svl.childForceExpandHeight = false;
            _scalingTitle = UiFactory.Text("Title", _scalingCard.transform, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            UiFactory.SetLayout(_scalingTitle.gameObject, -1f, 20f, 1f, 0f);
            Color[] scColors = { UiTheme.ScaleBase, UiTheme.ScaleLevel, UiTheme.ScaleAd, UiTheme.ScaleAp, UiTheme.ScaleArmor, UiTheme.ScaleHp, UiTheme.ScaleCrit };
            UiFactory.SegmentBar(_scalingCard.transform, 7f, out _scalingSegs, scColors);
            _scalingLegend = UiFactory.Text("Legend", _scalingCard.transform, string.Empty, 10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            _scalingLegend.enableAutoSizing = true;
            _scalingLegend.fontSizeMin = 8.5f;
            _scalingLegend.fontSizeMax = 10.5f;
            UiFactory.SetLayout(_scalingLegend.gameObject, -1f, 18f, 1f, 0f);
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
                Refresh(true);
            });
            _modSortCfBtn = UiFactory.Button("SortCf", _modHeaderRow.transform, string.Empty, 11f, 136f, 22f, delegate
            {
                _mod.Config.AttributionSortMode = AttributionSortModes.Counterfactual;
                Refresh(true);
            });

            _rightEmptyNote = UiFactory.Text("RightEmpty", _rightContent, string.Empty, 12f, TextAlignmentOptions.Center, UiTheme.TextMuted, false, true);
            UiFactory.SetLayout(_rightEmptyNote.gameObject, -1f, 36f, 1f, 0f);
        }

        public void ClearEncounterSelection()
        {
            _selectedEncounterId = -1;
        }

        public void OnScopeChanged()
        {
            _selectedSlotRowKey = string.Empty;
            ResetScrolls();
        }

        public void OnResetStats()
        {
            _selectedEncounterId = -1;
            _selectedSlotRowKey = string.Empty;
            _selectedPlayerFilter = string.Empty;
            _swapCacheKey = null;
            ResetScrolls();
        }

        public void SelectSlotByKey(string slotRowKey, string playerKey)
        {
            _selectedEncounterId = -1;
            _selectedSlotRowKey = slotRowKey ?? string.Empty;
            if (!string.IsNullOrEmpty(playerKey) && !string.IsNullOrEmpty(_selectedPlayerFilter)
                && !string.Equals(_selectedPlayerFilter, playerKey, StringComparison.Ordinal))
            {
                _selectedPlayerFilter = string.Empty;
            }
            ResetScrolls();
        }

        public void ResetScrolls()
        {
            UiFactory.ResetScrollTop(_leftScroll);
            UiFactory.ResetScrollTop(_rightScroll);
        }

        public void RefreshLocalization()
        {
            _kpiLblDmg.text = Loc.T("有效伤害", "Effective Dmg");
            _kpiLblDps.text = Loc.T("活跃 DPS", "Active DPS");
            _kpiLblCrit.text = Loc.T("暴击与命中", "Crit & Hits");
            _kpiLblDef.text = Loc.T("防御抵消", "Mitigated");
            _sparkTitle.text = Loc.T("近 30s 伤害趋势", "30s Damage Timeline");
            _allSummaryLabel.text = Loc.T("★ 全部构筑汇总（明细与全局归因）", "★ Full Build Summary & Attribution");
            _sourcesHeader.text = Loc.T("直接伤害来源明细", "DIRECT DAMAGE SOURCES");
            UiFactory.SetButtonText(_modSortShapBtn, Loc.T("Shapley 均分", "Shapley"));
            UiFactory.SetButtonText(_modSortCfBtn, Loc.T("反事实移除", "Counterfactual"));
            _swapCacheKey = null;
        }

        public void Refresh(bool revisionChanged)
        {
            ModConfig cfg = _mod.Config;
            EncounterRecord activeEnc = _selectedEncounterId >= 0 ? _mod.Combat.FindEncounter(_selectedEncounterId) : null;
            if (_selectedEncounterId >= 0 && activeEnc == null)
            {
                _selectedEncounterId = -1;
                _host.RefreshButtons();
            }

            ScopeSummary sum;
            List<CausalSlotRow> allSlots;
            List<DamageSourceRow> allSources;
            List<ModifierAttributionRow> allModifiers;
            float bossTtk = 0f;

            if (activeEnc != null && activeEnc.Snapshot != null)
            {
                sum = activeEnc.Snapshot.Summary ?? new ScopeSummary();
                bossTtk = activeEnc.BossTtkSeconds > 0.01f ? activeEnc.BossTtkSeconds : sum.BossTtkSeconds;
                allSlots = (activeEnc.Snapshot.Slots ?? new List<CausalSlotRow>())
                    .OrderByDescending(r => r.TotalDamage).ThenByDescending(r => r.EffectiveHealing + r.ShieldGranted).ToList();
                allSources = (activeEnc.Snapshot.Damage ?? new List<DamageSourceRow>())
                    .OrderByDescending(r => r.EffectiveDamage).Take(cfg.DetailRows).ToList();
                bool bySh = cfg.AttributionSortMode == AttributionSortModes.Shapley;
                allModifiers = (activeEnc.Snapshot.Modifiers ?? new List<ModifierAttributionRow>())
                    .OrderByDescending(r => Math.Abs(bySh ? r.ShapleyDelta : r.CounterfactualDelta)).ToList();
                _kpiSpark.SetSamples(activeEnc.Snapshot.TimelineBuckets);
            }
            else
            {
                sum = _mod.Combat.GetSummary(cfg.DetailScope);
                bossTtk = sum.BossTtkSeconds;
                allSlots = _mod.Combat.GetSlotRows(cfg.DetailScope, cfg.DetailRows);
                allSources = _mod.Combat.GetDamageRows(cfg.DetailScope, cfg.DetailRows);
                bool bySh = cfg.AttributionSortMode == AttributionSortModes.Shapley;
                allModifiers = _mod.Combat.GetModifierRows(cfg.DetailScope, cfg.DetailRows, bySh);
                _mod.Combat.CopyWindowTimeline(cfg.DetailScope, _timelineBuf);
                _kpiSpark.SetSamples(_timelineBuf);
            }

            float combatSec = Math.Max(1f, sum.ActiveCombatSeconds);

            // Top KPI Strip + Boss TTK + 30s Sparkline
            _kpiDmgVal.text = UiFactory.FormatAmount(sum.EffectiveDamage);
            _kpiDmgSub.text = string.Format(
                "{0} {1} · {2} {3}",
                Loc.T("溢出", "Over"), UiFactory.FormatAmount(sum.OverkillDamage),
                Loc.T("时长", "Time"), sum.ActiveCombatSeconds.ToString("0.#") + "s");

            _kpiDpsVal.text = UiFactory.FormatAmount(sum.ActiveDps) + "/s";
            if (bossTtk > 0.1f && sum.BossDamage > 0.01f)
            {
                _kpiDpsSub.text = string.Format(
                    "{0} {1}/s · {2} {3:0.#}s",
                    Loc.T("近5s", "5s"), UiFactory.FormatAmount(sum.WindowDps),
                    Loc.T("Boss耗时", "TTK"), bossTtk);
            }
            else
            {
                _kpiDpsSub.text = string.Format("{0} {1}/s", Loc.T("近5s", "5s"), UiFactory.FormatAmount(sum.WindowDps));
            }

            _kpiCritVal.text = (sum.CritRate * 100f).ToString("0.#") + "%";
            _kpiCritSub.text = string.Format("{0} {1}/{2}", Loc.T("命中", "Hits"), sum.Hits, sum.Attempts);
            _kpiDefVal.text = UiFactory.FormatAmount(sum.ArmorPrevented + sum.ImmunityPrevented);
            _kpiDefSub.text = string.Format(
                "{0} {1} · {2} {3}",
                Loc.T("甲", "Arm"), UiFactory.FormatAmount(sum.ArmorPrevented),
                Loc.T("免", "Imm"), UiFactory.FormatAmount(sum.ImmunityPrevented));

            _kpiSparkPeak.text = _kpiSpark.PeakValue > 0.01f ? (Loc.T("峰值 ", "Peak ") + UiFactory.FormatAmount(_kpiSpark.PeakValue) + "/s") : string.Empty;

            // Scrollable 20-encounter history strip
            RefreshEncounterStrip();

            Hero liveHero = DewPlayer.local != null ? DewPlayer.local.hero : null;
            List<string> players = CollectDistinctPlayers(allSlots);
            if (players.Count <= 1) _selectedPlayerFilter = string.Empty;
            else if (!string.IsNullOrEmpty(_selectedPlayerFilter) && !players.Contains(_selectedPlayerFilter)) _selectedPlayerFilter = string.Empty;

            // Build Diagnostic Radar pills (scoped to selected player or local player!)
            string focusPlayerKey = !string.IsNullOrEmpty(_selectedPlayerFilter)
                ? _selectedPlayerFilter
                : (DewPlayer.local != null ? IdentityResolver.PlayerKey(DewPlayer.local) : null);
            RefreshDiagnosticRadar(sum, allSources, allModifiers, focusPlayerKey);

            _cachedSlots.Clear();
            CausalSlotRow selectedSlot = null;
            for (int i = 0; i < allSlots.Count; i++)
            {
                CausalSlotRow r = allSlots[i];
                if (r.TotalDamage <= 0.01f && r.EffectiveHealing <= 0.01f && r.ShieldGranted <= 0.01f) continue;
                if (!string.IsNullOrEmpty(_selectedPlayerFilter) && r.PlayerKey != _selectedPlayerFilter) continue;
                _cachedSlots.Add(r);
                if (!string.IsNullOrEmpty(_selectedSlotRowKey) && string.Equals(r.Key, _selectedSlotRowKey, StringComparison.Ordinal))
                {
                    selectedSlot = r;
                }
            }
            if (!string.IsNullOrEmpty(_selectedSlotRowKey) && selectedSlot == null)
            {
                _selectedSlotRowKey = string.Empty;
            }

            // Dynamic scrollable player filter row (supports 5+ players)
            if (players.Count > 1)
            {
                _playerFilterRoot.SetActive(true);
                int need = 1 + players.Count;
                while (_playerFilterButtons.Count < need)
                {
                    int bIdx = _playerFilterButtons.Count;
                    Button b = UiFactory.Button("PF" + bIdx, _playerFilterContent, string.Empty, 11f, 76f, 24f, null);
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
                            UiFactory.SetLayout(b.gameObject, 58f, 24f, 0f, 0f);
                            UiFactory.SetButtonText(b, Loc.T("全队", "All"));
                            UiFactory.SetButtonSelected(b, string.IsNullOrEmpty(_selectedPlayerFilter));
                            b.onClick.AddListener(delegate
                            {
                                _selectedPlayerFilter = string.Empty;
                                _selectedSlotRowKey = string.Empty;
                                ResetScrolls();
                                Refresh(true);
                            });
                        }
                        else
                        {
                            string pk = players[i - 1];
                            UiFactory.SetLayout(b.gameObject, 82f, 24f, 0f, 0f);
                            UiFactory.SetButtonText(b, UiFactory.Trim(FindPlayerName(allSlots, pk), 9));
                            UiFactory.SetButtonSelected(b, _selectedPlayerFilter == pk);
                            b.onClick.AddListener(delegate
                            {
                                _selectedPlayerFilter = pk;
                                _selectedSlotRowKey = string.Empty;
                                ResetScrolls();
                                Refresh(true);
                            });
                        }
                    }
                    else b.gameObject.SetActive(false);
                }
            }
            else
            {
                _playerFilterRoot.SetActive(false);
            }

            // All-summary card (scoped to _selectedPlayerFilter when a specific co-op player is selected)
            _allSummaryCard.GetComponent<Image>().color = selectedSlot == null ? UiTheme.SurfaceSelected : UiTheme.SurfaceCard;
            float summaryDmg = sum.EffectiveDamage;
            if (!string.IsNullOrEmpty(_selectedPlayerFilter))
            {
                float filteredSlotDmg = 0f;
                for (int i = 0; i < _cachedSlots.Count; i++)
                {
                    filteredSlotDmg += _cachedSlots[i].TotalDamage;
                }
                summaryDmg = filteredSlotDmg;
            }
            _allSummaryValue.text = UiFactory.FormatAmount(summaryDmg);

            float denom = Math.Max(1f, summaryDmg);
            bool showPlayerPrefix = players.Count > 1 && string.IsNullOrEmpty(_selectedPlayerFilter) && cfg.IncludePlayerName;
            EnsureSlotPool(_cachedSlots.Count);
            for (int i = 0; i < _slotPool.Count; i++)
            {
                if (i < _cachedSlots.Count)
                {
                    CausalSlotRow r = _cachedSlots[i];
                    bool isSel = selectedSlot != null && ReferenceEquals(selectedSlot, r);
                    BindSlotCard(_slotPool[i], i, r, isSel, denom, combatSec, showPlayerPrefix, liveHero);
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

            if (selectedSlot != null)
            {
                BindSlotHeroCard(selectedSlot, denom, combatSec, liveHero);
                _slotHeroCard.SetActive(true);

                DamageSourceRow prim = FindPrimarySource(allSources, selectedSlot.PlayerKey, selectedSlot.RootSkillSlot, selectedSlot.RootSkillKey);
                if (prim != null && prim.FormulaSamples > 0 && BindScalingCard(prim)) _scalingCard.SetActive(true);
                else _scalingCard.SetActive(false);

                _sourcesHeader.gameObject.SetActive(false);
                HideAllSources();

                _modHeaderTitle.text = Loc.T("作用于该槽位的精粹与技能乘区", "Modifiers Affecting This Slot");
                List<ModifierAttributionRow> slotMods = allModifiers
                    .Where(r => string.Equals(r.PlayerKey, selectedSlot.PlayerKey, StringComparison.Ordinal)
                        && string.Equals(r.SkillKey, selectedSlot.RootSkillKey, StringComparison.Ordinal))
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
                    DamageSourceRow src = allSources[i];
                    if (src == null) continue;
                    if (!string.IsNullOrEmpty(_selectedPlayerFilter)
                        && !string.Equals(src.PlayerKey, _selectedPlayerFilter, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    if (src.EffectiveDamage > 0.01f || src.ImmunityPrevented > 0.01f) activeSources.Add(src);
                }
                BindSourcePool(activeSources, denom, cfg.ShowTechnicalSourceNames, liveHero);

                List<ModifierAttributionRow> filteredModifiers;
                if (string.IsNullOrEmpty(_selectedPlayerFilter))
                {
                    filteredModifiers = allModifiers;
                }
                else
                {
                    filteredModifiers = new List<ModifierAttributionRow>();
                    for (int i = 0; i < allModifiers.Count; i++)
                    {
                        ModifierAttributionRow modRow = allModifiers[i];
                        if (modRow != null && string.Equals(modRow.PlayerKey, _selectedPlayerFilter, StringComparison.Ordinal))
                        {
                            filteredModifiers.Add(modRow);
                        }
                    }
                }

                _modHeaderTitle.text = Loc.T("全局增益与减益归因", "BUILD-WIDE MODIFIER ATTRIBUTION");
                BindModifierPool(filteredModifiers, byShapley, liveHero, true);
                _rightEmptyNote.gameObject.SetActive(filteredModifiers.Count == 0);
                _rightEmptyNote.text = Loc.T("当前范围暂无处理器增益/减益归因数据。", "No processor modifier attribution data yet.");
            }
        }

        private void RefreshEncounterStrip()
        {
            List<EncounterRecord> encounters = _mod.Combat.GetEncounters();
            if (encounters.Count == 0)
            {
                _encounterStripRoot.SetActive(false);
                return;
            }
            _encounterStripRoot.SetActive(true);
            int total = 1 + encounters.Count; // All archived encounters (up to 20) via horizontal scroll!
            while (_encounterChips.Count < total)
            {
                GameObject go = UiFactory.Button("EncChip" + _encounterChips.Count, _encounterStripContent, string.Empty, 10.5f, 140f, 22f, null).gameObject;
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
                    UiFactory.SetLayout(go, 66f, 22f, 0f, 0f);
                    UiFactory.SetButtonText(b, Loc.T("实时", "Live"));
                    UiFactory.SetButtonSelected(b, _selectedEncounterId < 0);
                    b.onClick.AddListener(delegate
                    {
                        _selectedEncounterId = -1;
                        _selectedSlotRowKey = string.Empty;
                        ResetScrolls();
                        _host.RefreshButtons();
                        Refresh(true);
                    });
                }
                else
                {
                    EncounterRecord rec = encounters[i - 1];
                    string prefix = rec.HasBoss ? "★ " : string.Empty;
                    string ttk = rec.BossTtkSeconds > 0.1f ? (" · " + rec.BossTtkSeconds.ToString("0.#") + "s") : string.Empty;
                    string label = prefix + rec.Label + " (" + UiFactory.FormatAmount(rec.ActiveDps) + "/s" + ttk + ")";
                    UiFactory.SetLayout(go, rec.HasBoss ? 176f : 142f, 22f, 0f, 0f);
                    UiFactory.SetButtonText(b, UiFactory.Trim(label, 24));
                    UiFactory.SetButtonSelected(b, _selectedEncounterId == rec.Id);
                    int capId = rec.Id;
                    b.onClick.AddListener(delegate
                    {
                        _selectedEncounterId = capId;
                        _selectedSlotRowKey = string.Empty;
                        ResetScrolls();
                        _host.RefreshButtons();
                        Refresh(true);
                    });
                }
            }
        }

        internal static string BuildCalibrationSampleBucket(PlayerEpochSnapshot ep)
        {
            if (ep == null) return "0:0:0";
            int activeSlots = 0;
            int totalHits = 0;
            if (ep.Slots != null)
            {
                foreach (KeyValuePair<int, SlotEpochStats> kv in ep.Slots)
                {
                    SlotEpochStats s = kv.Value;
                    if (s == null) continue;
                    if (s.TotalDamage > 0.01f) activeSlots++;
                    totalHits += s.TotalHits;
                }
            }
            int hitBucket;
            if (totalHits <= 0) hitBucket = 0;
            else if (totalHits < 5) hitBucket = 1;
            else if (totalHits < 15) hitBucket = 2;
            else if (totalHits < 40) hitBucket = 3;
            else if (totalHits < 100) hitBucket = 4;
            else hitBucket = 5 + (totalHits / 100);

            float dmg = ep.CalibrationTotalBuildDamage;
            int dmgBucket = dmg <= 1f ? 0 : (int)Math.Floor(Math.Log10(Math.Max(10.0, (double)dmg)) * 2.0);
            return activeSlots + ":" + hitBucket + ":" + dmgBucket;
        }

        private void RefreshDiagnosticRadar(
            ScopeSummary sum,
            List<DamageSourceRow> sources,
            List<ModifierAttributionRow> modifiers,
            string focusPlayerKey)
        {
            if (!_mod.Config.ShowBuildDiagnostics || sum.EffectiveDamage <= 1f)
            {
                _diagCard.SetActive(false);
                return;
            }
            SocketSwapRecommendation topSwap = null;
            if (_selectedEncounterId < 0 && DewPlayer.local != null)
            {
                string pk = IdentityResolver.PlayerKey(DewPlayer.local);
                PlayerEpochSnapshot ep = _mod.Combat.Epochs.GetSnapshot(pk);
                int epVer = ep != null ? ep.EpochVersion : -1;
                string sampleBucket = BuildCalibrationSampleBucket(ep);
                string key = pk + ":" + epVer + ":" + sampleBucket + ":" + Loc.CurrentLanguage();
                if (!string.Equals(key, _swapCacheKey, StringComparison.Ordinal))
                {
                    _swapCacheKey = key;
                    List<SocketSwapRecommendation> swaps = _mod.Predictor.OptimizeSockets(DewPlayer.local);
                    _cachedTopSwap = swaps != null && swaps.Count > 0 ? swaps[0] : null;
                }
                topSwap = _cachedTopSwap;
            }

            List<DiagnosticInsight> insights = BuildDiagnosticsAnalyzer.Analyze(sum, sources, modifiers, topSwap, focusPlayerKey);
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
                txt.enableAutoSizing = true;
                txt.fontSizeMin = 8.5f;
                txt.fontSizeMax = 10.5f;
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
                    ? UiTheme.WarningBg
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
                UiFactory.SetLayout(card, -1f, 60f, 1f, 0f);
                Button btn = card.AddComponent<Button>();
                btn.targetGraphic = card.GetComponent<Image>();
                ColorBlock cb = btn.colors;
                cb.normalColor = Color.white;
                cb.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
                cb.pressedColor = Color.white;
                cb.fadeDuration = 0.04f;
                btn.colors = cb;

                HorizontalLayoutGroup hl = card.AddComponent<HorizontalLayoutGroup>();
                hl.spacing = 8f;
                hl.padding = new RectOffset(8, 8, 5, 5);
                hl.childAlignment = TextAnchor.MiddleLeft;
                hl.childControlWidth = true;
                hl.childControlHeight = true;
                hl.childForceExpandWidth = false;

                SlotCardView v = new SlotCardView { Root = card, Bg = card.GetComponent<Image>() };
                SlotCardView capturedView = v;
                btn.onClick.AddListener(delegate
                {
                    if (!string.IsNullOrEmpty(capturedView.BoundKey))
                    {
                        _selectedSlotRowKey = capturedView.BoundKey;
                        UiFactory.ResetScrollTop(_rightScroll);
                        Refresh(true);
                    }
                });

                UiFactory.IconBadge(card.transform, 32f, out v.IconBorder, out v.Icon, out v.Glyph);
                GameObject col = UiFactory.Vertical("Col", card.transform, 2f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(col, -1f, -1f, 1f, 0f);
                GameObject top = UiFactory.Horizontal("Top", col.transform, 6f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(top, -1f, 20f, 1f, 0f);
                v.Name = UiFactory.Text("Name", top.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
                UiFactory.SetLayout(v.Name.gameObject, -1f, -1f, 1f, 0f);
                v.Val = UiFactory.Text("Val", top.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineRight, UiTheme.Gold, false, false);
                UiFactory.SetLayout(v.Val.gameObject, 64f, -1f, 0f, 0f);
                GameObject sub = UiFactory.Horizontal("Sub", col.transform, 6f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(sub, -1f, 18f, 1f, 0f);
                v.Sub = UiFactory.Text("SubText", sub.transform, string.Empty, 10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
                v.Sub.enableAutoSizing = true;
                v.Sub.fontSizeMin = 8f;
                v.Sub.fontSizeMax = 10.5f;
                UiFactory.SetLayout(v.Sub.gameObject, -1f, -1f, 1f, 0f);
                v.Share = UiFactory.Text("Share", sub.transform, string.Empty, 10.5f, TextAlignmentOptions.MidlineRight, UiTheme.TextMuted, false, false);
                v.Share.enableAutoSizing = true;
                v.Share.fontSizeMin = 8f;
                v.Share.fontSizeMax = 10.5f;
                UiFactory.SetLayout(v.Share.gameObject, 48f, -1f, 0f, 0f);
                UiFactory.SegmentBar(col.transform, 3.5f, out v.Segs, new[] { UiTheme.CausalDirect, UiTheme.CausalChain, UiTheme.CausalProc });
                _slotPool.Add(v);
            }
            _leftEmptyNote.transform.SetAsLastSibling();
        }

        private static void BindSlotCard(SlotCardView v, int idx, CausalSlotRow r, bool isSelected, float denom, float combatSec, bool showPlayer, Hero liveHero)
        {
            v.BoundKey = r.Key;
            v.Bg.color = isSelected ? UiTheme.SurfaceSelected : (idx % 2 == 0 ? UiTheme.SurfaceCard : UiTheme.SurfaceCardAlt);
            Hero ownerHero = PinnedCombatHud.ResolveHeroForPlayerKey(r.PlayerKey, liveHero);
            UiFactory.ApplyIcon(v.IconBorder, v.Icon, v.Glyph, UiIconCache.ResolveSkill(r.RootSkillKey, r.RootSkillConfigIndex, ownerHero));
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
            Hero ownerHero = PinnedCombatHud.ResolveHeroForPlayerKey(r.PlayerKey, liveHero);
            UiFactory.ApplyIcon(_heroIconBorder, _heroIcon, _heroIconGlyph, UiIconCache.ResolveSkill(r.RootSkillKey, r.RootSkillConfigIndex, ownerHero));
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
                UiFactory.SetLayout(card, -1f, 58f, 1f, 0f);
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
                UiFactory.SetLayout(top, -1f, 20f, 1f, 0f);
                v.Left = UiFactory.Text("Left", top.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
                UiFactory.SetLayout(v.Left.gameObject, -1f, -1f, 1f, 0f);
                v.Right = UiFactory.Text("Right", top.transform, string.Empty, 12f, TextAlignmentOptions.MidlineRight, UiTheme.Gold, false, false);
                UiFactory.SetLayout(v.Right.gameObject, 128f, -1f, 0f, 0f);
                v.Sub = UiFactory.Text("Sub", col.transform, string.Empty, 10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
                v.Sub.enableAutoSizing = true;
                v.Sub.fontSizeMin = 8f;
                v.Sub.fontSizeMax = 10.5f;
                UiFactory.SetLayout(v.Sub.gameObject, -1f, 18f, 1f, 0f);
                UiFactory.SegmentBar(col.transform, 3.5f, out v.Segs, new[] { UiTheme.Physical, UiTheme.Magic, UiTheme.Pure, UiTheme.Other });
                _sourcePool.Add(v);
            }

            int sib = _sourcesHeader.transform.GetSiblingIndex() + 1;
            for (int i = 0; i < _sourcePool.Count; i++)
            {
                SourceCardView v = _sourcePool[i];
                if (i >= list.Count) { v.Root.SetActive(false); continue; }
                v.Root.SetActive(true);
                v.Root.transform.SetSiblingIndex(sib++);
                DamageSourceRow r = list[i];
                v.Bg.color = i % 2 == 0 ? UiTheme.SurfaceCard : UiTheme.SurfaceCardAlt;
                Hero ownerHero = PinnedCombatHud.ResolveHeroForPlayerKey(r.PlayerKey, liveHero);
                UiFactory.ApplyIcon(v.IconBorder, v.Icon, v.Glyph, UiIconCache.ResolveSkill(r.SkillKey, r.SkillConfigIndex, ownerHero));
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
                UiFactory.SetLayout(card, -1f, 56f, 1f, 0f);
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
                UiFactory.SetLayout(top, -1f, 20f, 1f, 0f);
                v.Left = UiFactory.Text("Left", top.transform, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
                UiFactory.SetLayout(v.Left.gameObject, -1f, -1f, 1f, 0f);
                v.Right = UiFactory.Text("Right", top.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineRight, UiTheme.Positive, true, false);
                UiFactory.SetLayout(v.Right.gameObject, 78f, -1f, 0f, 0f);
                v.Sub = UiFactory.Text("Sub", col.transform, string.Empty, 10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
                v.Sub.enableAutoSizing = true;
                v.Sub.fontSizeMin = 8f;
                v.Sub.fontSizeMax = 10.5f;
                UiFactory.SetLayout(v.Sub.gameObject, -1f, 18f, 1f, 0f);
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
                Hero ownerHero = PinnedCombatHud.ResolveHeroForPlayerKey(m.PlayerKey, liveHero);
                UiFactory.ApplyIcon(v.IconBorder, v.Icon, v.Glyph, UiIconCache.ResolveProcessor(m.SourceKey, ownerHero));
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
    }
}
