using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Dream-Prism F7 Build Insight Workbench (v0.6):
    /// 0. Build Causality (Master-Detail: KPI+Sparkline, Left slot rail, Right causal/scaling/modifier drill-down)
    /// 1. Upgrade Advisor (whole-build counterfactual ROI ranking across all equipped skills & gems)
    /// 2. Survival & Support (2-column split: Output vs Taken/Mitigation)
    /// 3. Skill Control (2-column toggles + outlined CSV inputs)
    /// 4. Settings (2-column cards + Reset HUD position)
    /// Strict C# 5.0, zero AssetBundle.
    /// </summary>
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

        // Tab 0: Build Causality Master-Detail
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
        private readonly Transform _leftContent;
        private readonly Transform _rightContent;
        private readonly List<GameObject> _leftItems = new List<GameObject>();
        private readonly List<GameObject> _rightItems = new List<GameObject>();
        private readonly List<CausalSlotRow> _cachedSlots = new List<CausalSlotRow>();
        private string _selectedPlayerFilter = string.Empty;
        private int _selectedSlotIndex = -1; // -1 = All build summary, 0+ = slot index in _filteredSlots

        // Tab 1: Upgrade Advisor
        private readonly TextMeshProUGUI _advisorHint;
        private readonly Button _advStep50Btn;
        private readonly Button _advStep100Btn;
        private readonly Button _advRefreshBtn;
        private readonly Transform _advisorContent;
        private readonly List<GameObject> _advisorItems = new List<GameObject>();

        // Tab 2: Survival & Support (2-column)
        private readonly TextMeshProUGUI _supportSummary;
        private readonly Transform _supLeftContent;
        private readonly Transform _supRightContent;
        private readonly List<GameObject> _supLeftItems = new List<GameObject>();
        private readonly List<GameObject> _supRightItems = new List<GameObject>();

        // Tab 3 & 4
        private readonly TextMeshProUGUI _skillStats;
        private readonly Button _clearSkillBtn;
        private readonly Transform _skillContent;
        private readonly Transform _settingsContent;
        private readonly List<ControlBinding> _bindings = new List<ControlBinding>();
        private bool _suppressControls;
        private int _activeTab = TabCausality;
        private bool _skillBuilt;
        private bool _settingsBuilt;

        private sealed class ControlBinding
        {
            public Action Refresh;
        }

        public Action<bool> VisibilityChanged;

        public bool IsVisible
        {
            get { return _root != null && _root.activeSelf; }
        }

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
                _scopeButtons[i] = UiFactory.Button("Scope" + i, header.transform, string.Empty, 12f, 62f, 26f, delegate
                {
                    _mod.Config.DetailScope = ScopeKeys.FromIndex(idx);
                    RefreshButtons();
                    RefreshDynamicData();
                });
            }

            _resetBtn = UiFactory.Button("ResetBtn", header.transform, string.Empty, 12f, 66f, 26f, delegate
            {
                _mod.ResetCombatStats();
                RefreshDynamicData();
            });
            _closeBtn = UiFactory.Button("CloseBtn", header.transform, "×", 17f, 32f, 26f, delegate
            {
                SetVisible(false);
            });

            // 5-Tab Strip
            GameObject tabs = UiFactory.Horizontal("Tabs", _root.transform, 6f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(tabs, -1f, 30f, 1f, 0f);
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                _tabButtons[i] = UiFactory.Button("Tab" + i, tabs.transform, string.Empty, 13f, -1f, 28f, delegate
                {
                    SelectTab(idx);
                });
            }

            UiFactory.Divider(_root.transform, 1f);

            GameObject body = UiFactory.Rect("Body", _root.transform);
            UiFactory.SetLayout(body, -1f, -1f, 1f, 1f);

            // ---------------- Tab 0: Build Causality Master-Detail ----------------
            _pages[TabCausality] = CreatePage("Page_Causality", body.transform);

            GameObject kpiStrip = UiFactory.Horizontal("KpiStrip", _pages[TabCausality].transform, 8f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(kpiStrip, -1f, 76f, 1f, 0f);
            UiFactory.KpiTile(kpiStrip.transform, Loc.T("有效伤害", "Effective Dmg"), out _kpiDmgVal, out _kpiDmgSub);
            _kpiDmgVal.color = UiTheme.Gold;
            UiFactory.KpiTile(kpiStrip.transform, Loc.T("活跃 DPS", "Active DPS"), out _kpiDpsVal, out _kpiDpsSub);
            _kpiDpsVal.color = UiTheme.Accent;
            UiFactory.KpiTile(kpiStrip.transform, Loc.T("暴击与命中", "Crit & Hits"), out _kpiCritVal, out _kpiCritSub);
            UiFactory.KpiTile(kpiStrip.transform, Loc.T("防御抵消", "Mitigated"), out _kpiDefVal, out _kpiDefSub);

            GameObject sparkCard = UiFactory.Card("KpiSparkCard", kpiStrip.transform, UiTheme.SurfaceCardAlt, false);
            UiFactory.SetLayout(sparkCard, -1f, -1f, 1.45f, 1f);
            TextMeshProUGUI sparkTitle = UiFactory.Text("SparkLbl", sparkCard.transform, Loc.T("近 30s 伤害趋势", "30s Damage Timeline"), 10.5f, TextAlignmentOptions.TopLeft, UiTheme.TextMuted, false, false);
            RectTransform stRt = sparkTitle.rectTransform;
            stRt.anchorMin = new Vector2(0f, 1f);
            stRt.anchorMax = new Vector2(0.7f, 1f);
            stRt.pivot = new Vector2(0f, 1f);
            stRt.offsetMin = new Vector2(10f, -19f);
            stRt.offsetMax = new Vector2(0f, -5f);

            _kpiSparkPeak = UiFactory.Text("SparkPeak", sparkCard.transform, string.Empty, 10.5f, TextAlignmentOptions.TopRight, UiTheme.Accent, false, false);
            RectTransform pkRt = _kpiSparkPeak.rectTransform;
            pkRt.anchorMin = new Vector2(0.5f, 1f);
            pkRt.anchorMax = new Vector2(1f, 1f);
            pkRt.pivot = new Vector2(1f, 1f);
            pkRt.offsetMin = new Vector2(0f, -19f);
            pkRt.offsetMax = new Vector2(-10f, -5f);

            GameObject spGo = UiFactory.Rect("Spark", sparkCard.transform);
            _kpiSpark = spGo.AddComponent<DpsSparklineGraphic>();
            _kpiSpark.raycastTarget = false;
            RectTransform spRt = spGo.GetComponent<RectTransform>();
            spRt.anchorMin = new Vector2(0f, 0f);
            spRt.anchorMax = new Vector2(1f, 1f);
            spRt.offsetMin = new Vector2(8f, 6f);
            spRt.offsetMax = new Vector2(-8f, -22f);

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

            // ---------------- Tab 1: Upgrade Advisor ----------------
            _pages[TabAdvisor] = CreatePage("Page_Advisor", body.transform);
            GameObject advTop = UiFactory.Horizontal("AdvTop", _pages[TabAdvisor].transform, 8f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(advTop, -1f, 32f, 1f, 0f);
            _advisorHint = UiFactory.Text("AdvHint", advTop.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
            UiFactory.SetLayout(_advisorHint.gameObject, -1f, -1f, 1f, 0f);
            _advStep50Btn = UiFactory.Button("Step50", advTop.transform, "+50%", 12f, 70f, 26f, delegate
            {
                _mod.Config.AdvisorGemQualityStep = 50;
                RefreshButtons();
                RefreshAdvisorPage();
            });
            _advStep100Btn = UiFactory.Button("Step100", advTop.transform, "+100%", 12f, 76f, 26f, delegate
            {
                _mod.Config.AdvisorGemQualityStep = 100;
                RefreshButtons();
                RefreshAdvisorPage();
            });
            _advRefreshBtn = UiFactory.Button("AdvRefresh", advTop.transform, string.Empty, 12f, 84f, 26f, delegate
            {
                RefreshAdvisorPage();
            });
            GameObject advScroll = UiFactory.ScrollView(_pages[TabAdvisor].transform, "AdvisorScroll", out _advisorContent);
            UiFactory.SetLayout(advScroll, -1f, -1f, 1f, 1f);

            // ---------------- Tab 2: Survival & Support (2-column) ----------------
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

            // ---------------- Tab 3: Skill Control ----------------
            _pages[TabSkillControl] = CreatePage("Page_SkillControl", body.transform);
            GameObject skillTop = UiFactory.Card("SkillTop", _pages[TabSkillControl].transform, UiTheme.SurfaceCardAlt, false);
            UiFactory.SetLayout(skillTop, -1f, 38f, 1f, 0f);
            GameObject skillTopRow = UiFactory.Horizontal("Row", skillTop.transform, 8f, new RectOffset(12, 8, 4, 4), TextAnchor.MiddleLeft);
            UiFactory.Stretch(skillTopRow.GetComponent<RectTransform>(), 0f, 0f);
            _skillStats = UiFactory.Text("SkillStats", skillTopRow.transform, string.Empty, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            UiFactory.SetLayout(_skillStats.gameObject, -1f, -1f, 1f, 0f);
            _clearSkillBtn = UiFactory.Button("ClearSkillCounters", skillTopRow.transform, string.Empty, 12f, 92f, 26f, delegate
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
            _saveBtn = UiFactory.Button("SaveBtn", footer.transform, string.Empty, 12f, 96f, 24f, delegate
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

        public void Toggle()
        {
            SetVisible(!IsVisible);
        }

        public void ShowDamagePage()
        {
            SelectTab(TabCausality);
            SetVisible(true);
        }

        public void SetVisible(bool visible)
        {
            if (_root.activeSelf == visible) return;
            _root.SetActive(visible);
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
            ModConfig cfg = _mod.Config;
            cfg.Normalize();
            float maxW = Mathf.Max(760f, _canvasRect.rect.width - 36f);
            float maxH = Mathf.Max(520f, _canvasRect.rect.height - 36f);
            _rect.sizeDelta = new Vector2(Mathf.Min(cfg.DetailWindowWidth, maxW), Mathf.Min(cfg.DetailWindowHeight, maxH));
            if (cfg.HasDetailWindowPosition)
            {
                _rect.anchoredPosition = new Vector2(cfg.DetailWindowPositionX, cfg.DetailWindowPositionY);
            }
            _drag.ClampToBounds();
            _bg.color = new Color(UiTheme.Surface.r, UiTheme.Surface.g, UiTheme.Surface.b, Mathf.Clamp(cfg.PanelOpacity + 0.06f, 0.88f, 0.99f));
        }

        public void RefreshLocalization()
        {
            _title.text = Loc.T("梦境战斗剖析工作台 · v0.6", "DREAM COMBAT WORKBENCH · v0.6");
            SetBtnText(_resetBtn, Loc.T("重置", "Reset"));
            SetBtnText(_saveBtn, Loc.T("保存设置", "Save"));
            SetBtnText(_clearSkillBtn, Loc.T("清零计数", "Clear"));
            SetBtnText(_advRefreshBtn, Loc.T("刷新推演", "Refresh"));
            _advisorHint.text = Loc.T("对当前已装备全部记忆 (+1级) 与精粹 (指定品质增量) 进行全身反事实收益排名。", "Ranks all equipped skills (+1 Lv) & essences by whole-build counterfactual DPS gain.");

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

        private void RefreshButtons()
        {
            int si = ScopeKeys.ToIndex(_mod.Config.DetailScope);
            for (int i = 0; i < 3; i++) UiFactory.SetButtonSelected(_scopeButtons[i], i == si);
            for (int i = 0; i < 5; i++) UiFactory.SetButtonSelected(_tabButtons[i], i == _activeTab);
            UiFactory.SetButtonSelected(_advStep50Btn, _mod.Config.AdvisorGemQualityStep <= 75);
            UiFactory.SetButtonSelected(_advStep100Btn, _mod.Config.AdvisorGemQualityStep > 75);
        }

        // =========================================================================
        // Tab 0: Master-Detail Build Causality Workbench
        // =========================================================================
        private void RefreshCausalityPage()
        {
            ModConfig cfg = _mod.Config;
            ScopeSummary sum = _mod.Combat.GetSummary(cfg.DetailScope);
            float combatSec = Math.Max(1f, sum.ActiveCombatSeconds);

            // Top KPI strip + 30s Sparkline
            _kpiDmgVal.text = UiFactory.FormatAmount(sum.EffectiveDamage);
            _kpiDmgSub.text = string.Format("{0} {1} · {2} {3}", Loc.T("溢出", "Over"), UiFactory.FormatAmount(sum.OverkillDamage), Loc.T("时长", "Time"), sum.ActiveCombatSeconds.ToString("0.#") + "s");
            _kpiDpsVal.text = UiFactory.FormatAmount(sum.ActiveDps) + "/s";
            _kpiDpsSub.text = string.Format("{0} {1}/s", Loc.T("近5s", "5s"), UiFactory.FormatAmount(sum.WindowDps));
            _kpiCritVal.text = (sum.CritRate * 100f).ToString("0.#") + "%";
            _kpiCritSub.text = string.Format("{0} {1}/{2}", Loc.T("命中", "Hits"), sum.Hits, sum.Attempts);
            _kpiDefVal.text = UiFactory.FormatAmount(sum.ArmorPrevented + sum.ImmunityPrevented);
            _kpiDefSub.text = string.Format("{0} {1} · {2} {3}", Loc.T("甲", "Arm"), UiFactory.FormatAmount(sum.ArmorPrevented), Loc.T("免", "Imm"), UiFactory.FormatAmount(sum.ImmunityPrevented));

            _mod.Combat.CopyWindowTimeline(cfg.DetailScope, _timelineBuf);
            _kpiSpark.SetSamples(_timelineBuf);
            _kpiSparkPeak.text = _kpiSpark.PeakValue > 0.01f ? (Loc.T("峰值 ", "Peak ") + UiFactory.FormatAmount(_kpiSpark.PeakValue) + "/s") : string.Empty;

            Hero liveHero = DewPlayer.local != null ? DewPlayer.local.hero : null;
            List<CausalSlotRow> allSlots = _mod.Combat.GetSlotRows(cfg.DetailScope, cfg.DetailRows);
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

            // Left rail
            ClearList(_leftItems);
            if (players.Count > 1)
            {
                GameObject pRow = UiFactory.Horizontal("PlayerFilter", _leftContent, 4f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(pRow, -1f, 26f, 1f, 0f);
                Button allP = UiFactory.Button("PAll", pRow.transform, Loc.T("全队", "All"), 11f, -1f, 24f, delegate
                {
                    _selectedPlayerFilter = string.Empty;
                    _selectedSlotIndex = -1;
                    RefreshCausalityPage();
                });
                UiFactory.SetButtonSelected(allP, string.IsNullOrEmpty(_selectedPlayerFilter));
                for (int i = 0; i < Math.Min(players.Count, 4); i++)
                {
                    string pk = players[i];
                    string pName = FindPlayerName(allSlots, pk);
                    Button pb = UiFactory.Button("P" + i, pRow.transform, UiFactory.Trim(pName, 8), 11f, -1f, 24f, delegate
                    {
                        _selectedPlayerFilter = pk;
                        _selectedSlotIndex = -1;
                        RefreshCausalityPage();
                    });
                    UiFactory.SetButtonSelected(pb, _selectedPlayerFilter == pk);
                }
                _leftItems.Add(pRow);
            }

            // "All build summary" card
            AddSelectableAllCard(sum, combatSec);

            float denom = Math.Max(1f, sum.EffectiveDamage);
            bool showPlayerPrefix = players.Count > 1 && string.IsNullOrEmpty(_selectedPlayerFilter) && cfg.IncludePlayerName;
            for (int i = 0; i < _cachedSlots.Count; i++)
            {
                AddSelectableSlotCard(i, _cachedSlots[i], denom, combatSec, showPlayerPrefix, liveHero);
            }
            if (_cachedSlots.Count == 0)
            {
                AddMutedNote(_leftContent, _leftItems, Loc.T("当前范围暂无战斗伤害记录。", "No combat damage recorded yet."));
            }

            // Right detail pane
            ClearList(_rightItems);
            if (_selectedSlotIndex >= 0 && _selectedSlotIndex < _cachedSlots.Count)
            {
                BuildSlotDetailPane(_cachedSlots[_selectedSlotIndex], denom, combatSec, liveHero);
            }
            else
            {
                BuildAllSummaryDetailPane(sum, denom, combatSec, liveHero);
            }
        }

        private void AddSelectableAllCard(ScopeSummary sum, float combatSec)
        {
            bool selected = _selectedSlotIndex == -1;
            Color bg = selected ? UiTheme.SurfaceSelected : UiTheme.SurfaceCard;
            GameObject card = UiFactory.Card("AllSummaryCard", _leftContent, bg, true);
            UiFactory.SetLayout(card, -1f, 44f, 1f, 0f);
            Button btn = card.AddComponent<Button>();
            btn.targetGraphic = card.GetComponent<Image>();
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
            cb.pressedColor = Color.white;
            cb.fadeDuration = 0.04f;
            btn.colors = cb;
            btn.onClick.AddListener(delegate
            {
                _selectedSlotIndex = -1;
                RefreshCausalityPage();
            });

            HorizontalLayoutGroup hl = card.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 8f;
            hl.padding = new RectOffset(10, 10, 6, 6);
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;

            TextMeshProUGUI lbl = UiFactory.Text("Lbl", card.transform, Loc.T("★ 全部构筑汇总（明细与全局归因）", "★ Full Build Summary & Attribution"), 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, true, false);
            UiFactory.SetLayout(lbl.gameObject, -1f, -1f, 1f, 0f);
            TextMeshProUGUI val = UiFactory.Text("Val", card.transform, UiFactory.FormatAmount(sum.EffectiveDamage), 13f, TextAlignmentOptions.MidlineRight, UiTheme.Gold, false, false);
            UiFactory.SetLayout(val.gameObject, 66f, -1f, 0f, 0f);
            _leftItems.Add(card);
        }

        private void AddSelectableSlotCard(int idx, CausalSlotRow r, float denom, float combatSec, bool showPlayer, Hero liveHero)
        {
            bool selected = _selectedSlotIndex == idx;
            Color bg = selected ? UiTheme.SurfaceSelected : (idx % 2 == 0 ? UiTheme.SurfaceCard : UiTheme.SurfaceCardAlt);
            GameObject card = UiFactory.Card("SlotCard" + idx, _leftContent, bg, true);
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
            btn.onClick.AddListener(delegate
            {
                _selectedSlotIndex = captured;
                RefreshCausalityPage();
            });

            HorizontalLayoutGroup hl = card.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 8f;
            hl.padding = new RectOffset(8, 8, 5, 5);
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;

            Image bImg, iImg;
            TextMeshProUGUI gTxt;
            UiFactory.IconBadge(card.transform, 32f, out bImg, out iImg, out gTxt);
            UiFactory.ApplyIcon(bImg, iImg, gTxt, UiIconCache.ResolveSkill(r.RootSkillKey, r.RootSkillConfigIndex, liveHero));

            GameObject col = UiFactory.Vertical("Col", card.transform, 2f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(col, -1f, -1f, 1f, 0f);

            GameObject top = UiFactory.Horizontal("Top", col.transform, 6f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(top, -1f, 18f, 1f, 0f);
            TextMeshProUGUI nameTxt = UiFactory.Text("Name", top.transform, r.DisplayName(showPlayer), 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            UiFactory.SetLayout(nameTxt.gameObject, -1f, -1f, 1f, 0f);
            TextMeshProUGUI valTxt = UiFactory.Text("Val", top.transform, UiFactory.FormatAmount(r.TotalDamage), 12.5f, TextAlignmentOptions.MidlineRight, UiTheme.Gold, false, false);
            UiFactory.SetLayout(valTxt.gameObject, 64f, -1f, 0f, 0f);

            GameObject sub = UiFactory.Horizontal("Sub", col.transform, 6f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(sub, -1f, 14f, 1f, 0f);
            TextMeshProUGUI subTxt = UiFactory.Text("SubText", sub.transform, string.Format("{0}/s · {1} {2}", UiFactory.FormatAmount(r.TotalDamage / combatSec), r.Hits, Loc.T("击", "hits")), 10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
            UiFactory.SetLayout(subTxt.gameObject, -1f, -1f, 1f, 0f);
            TextMeshProUGUI shTxt = UiFactory.Text("Share", sub.transform, UiFactory.FormatPercent(r.TotalDamage / denom), 10.5f, TextAlignmentOptions.MidlineRight, UiTheme.TextMuted, false, false);
            UiFactory.SetLayout(shTxt.gameObject, 46f, -1f, 0f, 0f);

            RectTransform[] segs;
            UiFactory.SegmentBar(col.transform, 3.5f, out segs, new[] { UiTheme.CausalDirect, UiTheme.CausalChain, UiTheme.CausalProc });
            float tot = Math.Max(1f, r.TotalDamage);
            float scale = Mathf.Clamp01(r.TotalDamage / denom);
            float c0 = scale * (r.DirectDamage / tot);
            float c1 = scale * (r.RatioChainDamage / tot);
            float c2 = scale * (r.IndependentProcDamage / tot);
            UiFactory.SetSegment(segs[0], 0f, c0);
            UiFactory.SetSegment(segs[1], c0, c0 + c1);
            UiFactory.SetSegment(segs[2], c0 + c1, c0 + c1 + c2);

            _leftItems.Add(card);
        }

        private void BuildSlotDetailPane(CausalSlotRow r, float denom, float combatSec, Hero liveHero)
        {
            // 1. Hero header card
            GameObject heroCard = UiFactory.Card("SlotHeroCard", _rightContent, UiTheme.SurfaceCardAlt, false);
            UiFactory.SetLayout(heroCard, -1f, 84f, 1f, 0f);
            VerticalLayoutGroup hvl = heroCard.AddComponent<VerticalLayoutGroup>();
            hvl.spacing = 6f;
            hvl.padding = new RectOffset(12, 12, 10, 10);
            hvl.childControlWidth = true;
            hvl.childControlHeight = true;
            hvl.childForceExpandWidth = true;
            hvl.childForceExpandHeight = false;

            GameObject head = UiFactory.Horizontal("Head", heroCard.transform, 10f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(head, -1f, 40f, 1f, 0f);
            Image hb, hi;
            TextMeshProUGUI hg;
            UiFactory.IconBadge(head.transform, 38f, out hb, out hi, out hg);
            UiFactory.ApplyIcon(hb, hi, hg, UiIconCache.ResolveSkill(r.RootSkillKey, r.RootSkillConfigIndex, liveHero));

            GameObject meta = UiFactory.Vertical("Meta", head.transform, 1f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(meta, -1f, 38f, 1f, 0f);
            UiFactory.Text("Name", meta.transform, r.DisplayName(false), 15.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, true, false);
            UiFactory.Text("Sub", meta.transform, string.Format(
                "{0} {1} ({2}) · {3}/s · {4} {5} · {6} {7}",
                Loc.T("总伤", "Total"), UiFactory.FormatAmount(r.TotalDamage),
                UiFactory.FormatPercent(r.TotalDamage / denom),
                UiFactory.FormatAmount(r.TotalDamage / combatSec),
                Loc.T("疗", "H"), UiFactory.FormatAmount(r.EffectiveHealing),
                Loc.T("盾", "S"), UiFactory.FormatAmount(r.ShieldGranted)),
                11.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);

            // Causal waterfall bar + legend
            float tot = Math.Max(1f, r.TotalDamage);
            RectTransform[] cSegs;
            UiFactory.SegmentBar(heroCard.transform, 8f, out cSegs, new[] { UiTheme.CausalDirect, UiTheme.CausalChain, UiTheme.CausalProc });
            float f0 = r.DirectDamage / tot;
            float f1 = r.RatioChainDamage / tot;
            float f2 = r.IndependentProcDamage / tot;
            UiFactory.SetSegment(cSegs[0], 0f, f0);
            UiFactory.SetSegment(cSegs[1], f0, f0 + f1);
            UiFactory.SetSegment(cSegs[2], f0 + f1, f0 + f1 + f2);

            string cLegend = string.Format(
                "<color=#47c7ff>■ {0} {1} ({2:0.#}%)</color>    <color=#c77dff>■ {3} {4} ({5:0.#}%)</color>    <color=#ffa847>■ {6} {7} ({8:0.#}%)</color>",
                Loc.T("直伤", "Direct"), UiFactory.FormatAmount(r.DirectDamage), f0 * 100f,
                Loc.T("比例派生链", "Ratio Chain"), UiFactory.FormatAmount(r.RatioChainDamage), f1 * 100f,
                Loc.T("独立触发", "Indep Proc"), UiFactory.FormatAmount(r.IndependentProcDamage), f2 * 100f);
            UiFactory.Text("CausalLegend", heroCard.transform, cLegend, 11f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            _rightItems.Add(heroCard);

            // 2. Formula Scaling Breakdown Card
            DamageSourceRow prim = _mod.Combat.FindPrimarySourceForSlot(_mod.Config.DetailScope, r.PlayerKey, r.RootSkillSlot, r.RootSkillKey);
            if (prim != null && prim.FormulaSamples > 0)
            {
                AddFormulaScalingCard(prim);
            }

            // 3. Slot Modifier Attribution section with Shapley / Counterfactual toggle
            AddModifiersSectionHeader(_rightContent, _rightItems, Loc.T("作用于该槽位的精粹与技能乘区", "Modifiers Affecting This Slot"));
            bool byShapley = _mod.Config.AttributionSortMode == AttributionSortModes.Shapley;
            List<ModifierAttributionRow> mods = _mod.Combat.GetModifiersForSkill(_mod.Config.DetailScope, r.PlayerKey, r.RootSkillKey, 30, byShapley);
            if (mods.Count == 0)
            {
                AddMutedNote(_rightContent, _rightItems, Loc.T("该槽位暂无处理器增减伤归因记录。", "No processor modifiers recorded for this slot yet."));
            }
            else
            {
                AddModifierCards(_rightContent, _rightItems, mods, byShapley, liveHero, false);
            }
        }

        private void BuildAllSummaryDetailPane(ScopeSummary sum, float denom, float combatSec, Hero liveHero)
        {
            ModConfig cfg = _mod.Config;
            List<DamageSourceRow> sources = _mod.Combat.GetDamageRows(cfg.DetailScope, cfg.DetailRows);
            AddSectionHeader(_rightContent, _rightItems, Loc.T("直接伤害来源明细", "DIRECT DAMAGE SOURCES"));

            int rank = 0;
            for (int i = 0; i < sources.Count; i++)
            {
                DamageSourceRow r = sources[i];
                if (r.EffectiveDamage <= 0.01f && r.ImmunityPrevented <= 0.01f) continue;
                rank++;
                GameObject card = UiFactory.Card("SrcCard" + i, _rightContent, rank % 2 == 1 ? UiTheme.SurfaceCard : UiTheme.SurfaceCardAlt, false);
                UiFactory.SetLayout(card, -1f, 52f, 1f, 0f);
                HorizontalLayoutGroup hl = card.AddComponent<HorizontalLayoutGroup>();
                hl.spacing = 8f;
                hl.padding = new RectOffset(8, 10, 5, 5);
                hl.childAlignment = TextAnchor.MiddleLeft;
                hl.childControlWidth = true;
                hl.childControlHeight = true;
                hl.childForceExpandWidth = false;

                Image bImg, iImg;
                TextMeshProUGUI gTxt;
                UiFactory.IconBadge(card.transform, 28f, out bImg, out iImg, out gTxt);
                UiFactory.ApplyIcon(bImg, iImg, gTxt, UiIconCache.ResolveSkill(r.SkillKey, r.SkillConfigIndex, liveHero));

                GameObject col = UiFactory.Vertical("Col", card.transform, 2f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(col, -1f, -1f, 1f, 0f);
                GameObject top = UiFactory.Horizontal("Top", col.transform, 6f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(top, -1f, 18f, 1f, 0f);
                TextMeshProUGUI lt = UiFactory.Text("Left", top.transform, rank + ". " + r.DisplayName(false, cfg.ShowTechnicalSourceNames), 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
                UiFactory.SetLayout(lt.gameObject, -1f, -1f, 1f, 0f);
                TextMeshProUGUI rt = UiFactory.Text("Right", top.transform, string.Format("{0} ({1})", UiFactory.FormatAmount(r.EffectiveDamage), UiFactory.FormatPercent(r.EffectiveDamage / denom)), 12f, TextAlignmentOptions.MidlineRight, UiTheme.Gold, false, false);
                UiFactory.SetLayout(rt.gameObject, 128f, -1f, 0f, 0f);

                string formula = r.FormulaSamples > 0 ? string.Format(" · LvΔ {0} ({1}×)", UiFactory.FormatSigned(r.DirectLevelGain / r.FormulaSamples), r.FormulaSamples) : string.Empty;
                UiFactory.Text("Sub", col.transform, string.Format("{0} {1} · {2} {3} · {4} {5} · {6:0.#}% {7}{8}",
                    r.Hits, Loc.T("击", "hits"), Loc.T("均", "avg"), UiFactory.FormatAmount(r.AverageHit),
                    Loc.T("峰", "max"), UiFactory.FormatAmount(r.MaxHit), r.CritRate * 100f, Loc.T("暴", "crit"), formula),
                    10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);

                RectTransform[] segs;
                UiFactory.SegmentBar(col.transform, 3.5f, out segs, new[] { UiTheme.Physical, UiTheme.Magic, UiTheme.Pure, UiTheme.Other });
                float tot = Math.Max(1f, r.EffectiveDamage);
                float scale = Mathf.Clamp01(r.EffectiveDamage / denom);
                float cur = 0f;
                float[] vals = { r.PhysicalDamage / tot, r.MagicDamage / tot, r.PureDamage / tot, r.OtherDamage / tot };
                for (int s = 0; s < 4; s++)
                {
                    float w = scale * vals[s];
                    UiFactory.SetSegment(segs[s], cur, cur + w);
                    cur += w;
                }
                _rightItems.Add(card);
            }

            AddModifiersSectionHeader(_rightContent, _rightItems, Loc.T("全局增益与减益归因", "BUILD-WIDE MODIFIER ATTRIBUTION"));
            bool byShapley = cfg.AttributionSortMode == AttributionSortModes.Shapley;
            List<ModifierAttributionRow> mods = _mod.Combat.GetModifierRows(cfg.DetailScope, cfg.DetailRows, byShapley);
            if (mods.Count == 0)
            {
                AddMutedNote(_rightContent, _rightItems, Loc.T("当前范围暂无处理器增益/减益归因数据。", "No processor modifier attribution data yet."));
            }
            else
            {
                AddModifierCards(_rightContent, _rightItems, mods, byShapley, liveHero, true);
            }
        }

        private void AddFormulaScalingCard(DamageSourceRow prim)
        {
            float sum = prim.FormulaBase + prim.FormulaLevel + prim.FormulaAd + prim.FormulaAp
                + prim.FormulaArmor + prim.FormulaBonusHp + prim.FormulaCrit;
            if (sum <= 0.001f) return;

            GameObject card = UiFactory.Card("ScalingCard", _rightContent, UiTheme.SurfaceCard, false);
            UiFactory.SetLayout(card, -1f, 66f, 1f, 0f);
            VerticalLayoutGroup vl = card.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 4f;
            vl.padding = new RectOffset(12, 12, 8, 8);
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;

            string title = string.Format(
                "{0} <color=#9eb5c7>({1} {2} · LvΔ {3})</color>",
                Loc.T("公式缩放构成", "Formula Scaling Breakdown"),
                prim.FormulaSamples,
                Loc.T("样本", "samples"),
                UiFactory.FormatSigned(prim.DirectLevelGain / prim.FormulaSamples));
            UiFactory.Text("Title", card.transform, title, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);

            Color[] colors = { UiTheme.ScaleBase, UiTheme.ScaleLevel, UiTheme.ScaleAd, UiTheme.ScaleAp, UiTheme.ScaleArmor, UiTheme.ScaleHp, UiTheme.ScaleCrit };
            float[] parts = { prim.FormulaBase, prim.FormulaLevel, prim.FormulaAd, prim.FormulaAp, prim.FormulaArmor, prim.FormulaBonusHp, prim.FormulaCrit };
            string[] names = { Loc.T("基础", "Base"), Loc.T("等级", "Lv"), "AD", "AP", Loc.T("护甲", "Arm"), Loc.T("额外生命", "BonusHP"), Loc.T("暴击", "Crit") };
            string[] hex = { "#99adbf", "#7adba8", "#ff9438", "#47c2ff", "#f2cc5c", "#eb7085", "#d685ff" };

            RectTransform[] segs;
            UiFactory.SegmentBar(card.transform, 7f, out segs, colors);
            float cursor = 0f;
            StringBuilder legend = new StringBuilder(128);
            for (int i = 0; i < parts.Length; i++)
            {
                float frac = Math.Max(0f, parts[i] / sum);
                UiFactory.SetSegment(segs[i], cursor, cursor + frac);
                cursor += frac;
                if (frac >= 0.02f)
                {
                    if (legend.Length > 0) legend.Append("   ");
                    legend.AppendFormat("<color={0}>■ {1} {2:0.#}%</color>", hex[i], names[i], frac * 100f);
                }
            }
            UiFactory.Text("Legend", card.transform, legend.ToString(), 10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            _rightItems.Add(card);
        }

        private void AddModifiersSectionHeader(Transform parent, List<GameObject> bucket, string title)
        {
            GameObject row = UiFactory.Horizontal("ModHeader", parent, 6f, new RectOffset(2, 2, 6, 2), TextAnchor.MiddleLeft);
            UiFactory.SetLayout(row, -1f, 26f, 1f, 0f);
            TextMeshProUGUI lbl = UiFactory.Text("Title", row.transform, title, 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            UiFactory.SetLayout(lbl.gameObject, -1f, -1f, 1f, 0f);

            bool byShapley = _mod.Config.AttributionSortMode == AttributionSortModes.Shapley;
            Button sBtn = UiFactory.Button("SortShap", row.transform, Loc.T("Shapley 均分", "Shapley"), 11f, 94f, 22f, delegate
            {
                _mod.Config.AttributionSortMode = AttributionSortModes.Shapley;
                RefreshCausalityPage();
            });
            Button cBtn = UiFactory.Button("SortCf", row.transform, Loc.T("反事实移除", "Counterfactual"), 11f, 102f, 22f, delegate
            {
                _mod.Config.AttributionSortMode = AttributionSortModes.Counterfactual;
                RefreshCausalityPage();
            });
            UiFactory.SetButtonSelected(sBtn, byShapley);
            UiFactory.SetButtonSelected(cBtn, !byShapley);
            bucket.Add(row);
        }

        private static void AddModifierCards(Transform parent, List<GameObject> bucket, List<ModifierAttributionRow> mods, bool byShapley, Hero liveHero, bool showSkillTarget)
        {
            float maxAbs = 1f;
            for (int i = 0; i < mods.Count; i++)
            {
                float v = Math.Abs(byShapley ? mods[i].ShapleyDelta : mods[i].CounterfactualDelta);
                if (v > maxAbs) maxAbs = v;
            }

            for (int i = 0; i < mods.Count; i++)
            {
                ModifierAttributionRow m = mods[i];
                float primary = byShapley ? m.ShapleyDelta : m.CounterfactualDelta;
                float secondary = byShapley ? m.CounterfactualDelta : m.ShapleyDelta;
                string mName = string.IsNullOrEmpty(m.SourceName) ? m.TechnicalName : m.SourceName;
                if (showSkillTarget)
                {
                    mName = mName + " → " + IdentityResolver.LocalizeSkillKey(m.SkillKey, 0, m.SkillName);
                }

                GameObject card = UiFactory.Card("ModCard" + i, parent, i % 2 == 0 ? UiTheme.SurfaceCard : UiTheme.SurfaceCardAlt, false);
                UiFactory.SetLayout(card, -1f, 48f, 1f, 0f);
                HorizontalLayoutGroup hl = card.AddComponent<HorizontalLayoutGroup>();
                hl.spacing = 8f;
                hl.padding = new RectOffset(8, 10, 4, 4);
                hl.childAlignment = TextAnchor.MiddleLeft;
                hl.childControlWidth = true;
                hl.childControlHeight = true;
                hl.childForceExpandWidth = false;

                Image bImg, iImg;
                TextMeshProUGUI gTxt;
                UiFactory.IconBadge(card.transform, 28f, out bImg, out iImg, out gTxt);
                UiFactory.ApplyIcon(bImg, iImg, gTxt, UiIconCache.ResolveProcessor(m.SourceKey, liveHero));

                GameObject col = UiFactory.Vertical("Col", card.transform, 2f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(col, -1f, -1f, 1f, 0f);
                GameObject top = UiFactory.Horizontal("Top", col.transform, 6f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(top, -1f, 18f, 1f, 0f);
                TextMeshProUGUI lt = UiFactory.Text("Left", top.transform, mName, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
                UiFactory.SetLayout(lt.gameObject, -1f, -1f, 1f, 0f);
                Color pCol = primary >= 0f ? UiTheme.Positive : UiTheme.Negative;
                TextMeshProUGUI rt = UiFactory.Text("Right", top.transform, UiFactory.FormatSigned(primary), 12.5f, TextAlignmentOptions.MidlineRight, pCol, true, false);
                UiFactory.SetLayout(rt.gameObject, 78f, -1f, 0f, 0f);

                string stageTag = m.Stage == "Incoming" ? Loc.T("受击", "In") : Loc.T("出伤", "Out");
                string sub = string.Format(
                    "{0} · {1} {2} · {3} {4} · {5} {6}",
                    stageTag,
                    Loc.T("次数", "Hits"), m.Count,
                    Loc.T("均倍", "Geo"), UiFactory.FormatMultiplier(m.GeometricMeanMultiplier),
                    byShapley ? Loc.T("反事实", "CF") : "Shapley", UiFactory.FormatSigned(secondary));
                UiFactory.Text("Sub", col.transform, sub, 10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);

                // Bidirectional centered bar (green right for positive, red left for negative)
                GameObject track = UiFactory.Panel("BiTrack", col.transform, UiTheme.BarTrack, false, false);
                UiFactory.SetLayout(track, -1f, 4f, 1f, 0f);
                GameObject fill = UiFactory.Panel("Fill", track.transform, pCol, false, false);
                RectTransform frt = fill.GetComponent<RectTransform>();
                float mag = Mathf.Clamp01(Math.Abs(primary) / maxAbs) * 0.5f;
                frt.anchorMin = new Vector2(primary >= 0f ? 0.5f : 0.5f - mag, 0f);
                frt.anchorMax = new Vector2(primary >= 0f ? 0.5f + mag : 0.5f, 1f);
                frt.offsetMin = Vector2.zero;
                frt.offsetMax = Vector2.zero;

                bucket.Add(card);
            }
        }

        // =========================================================================
        // Tab 1: Build-Wide Upgrade Advisor
        // =========================================================================
        private void RefreshAdvisorPage()
        {
            ClearList(_advisorItems);
            DewPlayer player = DewPlayer.local;
            Hero hero = player != null ? player.hero : null;
            if (hero == null || hero.Skill == null)
            {
                AddMutedNote(_advisorContent, _advisorItems, Loc.T("进入对局后自动对全身记忆与精粹进行收益排名。", "Enter a run to rank all equipped skills & essences."));
                return;
            }

            int qStep = _mod.Config.AdvisorGemQualityStep;
            List<UpgradeRecommendation> ranked = _mod.Predictor.RankBuildUpgrades(player, 1, qStep);
            if (ranked == null || ranked.Count == 0)
            {
                AddMutedNote(_advisorContent, _advisorItems, Loc.T("当前没有可评估的已装备记忆或精粹。", "No equipped skills or essences available to rank."));
                return;
            }

            float maxScore = 1f;
            for (int i = 0; i < ranked.Count; i++)
            {
                if (Math.Abs(ranked[i].ScorePercent) > maxScore) maxScore = Math.Abs(ranked[i].ScorePercent);
            }

            for (int i = 0; i < ranked.Count; i++)
            {
                UpgradeRecommendation rec = ranked[i];
                ImpactReport rep = rec.Report;
                Color rankColor = i == 0 ? UiTheme.Gold : (i < 3 ? UiTheme.Accent : UiTheme.TextMuted);
                Color cardBg = i == 0 ? new Color(0.11f, 0.125f, 0.145f, 0.96f) : (i % 2 == 0 ? UiTheme.SurfaceCard : UiTheme.SurfaceCardAlt);

                GameObject card = UiFactory.Card("AdvCard" + i, _advisorContent, cardBg, false);
                UiFactory.SetLayout(card, -1f, 64f, 1f, 0f);
                if (i == 0)
                {
                    Outline o = card.AddComponent<Outline>();
                    o.effectColor = new Color(UiTheme.Gold.r, UiTheme.Gold.g, UiTheme.Gold.b, 0.55f);
                    o.effectDistance = new Vector2(1f, -1f);
                }

                HorizontalLayoutGroup hl = card.AddComponent<HorizontalLayoutGroup>();
                hl.spacing = 10f;
                hl.padding = new RectOffset(10, 14, 6, 6);
                hl.childAlignment = TextAnchor.MiddleLeft;
                hl.childControlWidth = true;
                hl.childControlHeight = true;
                hl.childForceExpandWidth = false;

                string rankLabel = i == 0 ? "★ #1" : ("#" + (i + 1));
                TextMeshProUGUI rkTxt = UiFactory.Text("Rank", card.transform, rankLabel, i == 0 ? 15f : 13.5f, TextAlignmentOptions.Center, rankColor, true, false);
                UiFactory.SetLayout(rkTxt.gameObject, 44f, -1f, 0f, 0f);

                Image bImg, iImg;
                TextMeshProUGUI gTxt;
                UiFactory.IconBadge(card.transform, 38f, out bImg, out iImg, out gTxt);
                UiFactory.ApplyIcon(bImg, iImg, gTxt, UiIconCache.ResolveUpgrade(rec, hero));

                GameObject col = UiFactory.Vertical("Col", card.transform, 2f, null, TextAnchor.MiddleLeft);
                UiFactory.SetLayout(col, -1f, -1f, 1f, 0f);

                string badge = rep.Mode == PredictionMode.TelemetryCalibrated
                    ? string.Format("<color=#45c5d2>[{0} · {1}]</color>", Loc.T("实战校准", "Calibrated"), rep.SampleCount)
                    : string.Format("<color=#9eb5c7>[{0}]</color>", Loc.T("理论预估", "Cold-start"));
                string slotTag = rec.IsSkill
                    ? ("[" + SkillSlotIds.Label(rec.Slot) + "]")
                    : ("[" + SkillSlotIds.Label(rec.Slot) + Loc.T("精粹", " Ess") + "]");
                string stepStr = rec.IsSkill
                    ? string.Format("Lv.{0} → Lv.{1}", rec.CurrentValue, rec.NextValue)
                    : string.Format("{0}% → {1}%", rec.CurrentValue, rec.NextValue);

                UiFactory.Text("Title", col.transform,
                    string.Format("{0} <b>{1}</b>  <size=85%><color=#9eb5c7>{2}</color>  {3}</size>", slotTag, rec.DisplayName, stepStr, badge),
                    13f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);

                UiFactory.Text("Details", col.transform, BuildAdvisorSummaryLine(rep), 11f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);

                RectTransform[] segs;
                Color barCol = rec.ScorePercent >= 0f ? (i == 0 ? UiTheme.Gold : UiTheme.Positive) : UiTheme.Negative;
                UiFactory.SegmentBar(col.transform, 4f, out segs, new[] { barCol });
                UiFactory.SetSegment(segs[0], 0f, Mathf.Clamp01(Math.Abs(rec.ScorePercent) / maxScore));

                string headline = rep.WholeBuildDpsPercent.HasValue
                    ? (rep.WholeBuildDpsPercent.Value.ToString("+0.#;-0.#;0") + "%")
                    : (rep.SlotOutputPercent.HasValue ? (rep.SlotOutputPercent.Value.ToString("+0.#;-0.#;0") + "%*") : "—");
                string subMetric = rep.WholeBuildDpsPercent.HasValue
                    ? Loc.T("整套 DPS", "Build DPS")
                    : (rep.SlotOutputPercent.HasValue ? Loc.T("单槽预估", "Slot Est.") : Loc.T("辅助增益", "Utility"));

                GameObject rightCol = UiFactory.Vertical("ScoreCol", card.transform, 1f, null, TextAnchor.MiddleRight);
                UiFactory.SetLayout(rightCol, 96f, -1f, 0f, 0f);
                UiFactory.Text("Score", rightCol.transform, headline, 17f, TextAlignmentOptions.MidlineRight, rec.ScorePercent >= 0f ? UiTheme.Positive : UiTheme.Negative, true, false);
                UiFactory.Text("ScoreSub", rightCol.transform, subMetric, 10.5f, TextAlignmentOptions.MidlineRight, UiTheme.TextMuted, false, false);

                _advisorItems.Add(card);
            }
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
            for (int i = 0; i < Math.Min(3, rep.StatChanges.Count); i++)
            {
                MetricChange s = rep.StatChanges[i];
                if (s.Kind == MetricKind.Percent)
                    parts.Add(string.Format("{0} +{1:0.#}pp", s.Label, s.Delta * 100f));
                else
                    parts.Add(string.Format("{0} {1:+0.#;-0.#;0}", s.Label, s.Delta));
            }
            for (int i = 0; i < Math.Min(2, rep.PrimaryMetrics.Count); i++)
            {
                MetricChange pm = rep.PrimaryMetrics[i];
                if (pm.HasChange)
                {
                    if (pm.Kind == MetricKind.Damage && Math.Abs(pm.Next) <= 2f && Math.Abs(pm.Current) <= 2f)
                    {
                        parts.Add(string.Format("{0} {1:0.#}%→{2:0.#}%", pm.Label, pm.Current * 100f, pm.Next * 100f));
                    }
                    else
                    {
                        parts.Add(string.Format("{0} {1}→{2}", pm.Label, UiFactory.FormatAmount(pm.Current), UiFactory.FormatAmount(pm.Next)));
                    }
                }
            }
            return parts.Count > 0 ? string.Join("  ·  ", parts.ToArray()) : Loc.T("详见技能悬浮窗展开拆解", "Hover item tooltip for breakdown");
        }

        // =========================================================================
        // Tab 2: Survival & Support (Two-Column Split)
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

            ClearList(_supLeftItems);
            ClearList(_supRightItems);

            AddSectionHeader(_supLeftContent, _supLeftItems, Loc.T("治疗与护盾产出", "HEALING & SHIELD OUTPUT"));
            AddSectionHeader(_supRightContent, _supRightItems, Loc.T("承伤与防御抵消", "DAMAGE TAKEN & MITIGATION"));

            List<SupportRow> rows = _mod.Combat.GetSupportRows(cfg.DetailScope, cfg.DetailRows);
            bool multiSup = HasMultiSupportPlayers(rows);
            Hero liveHero = DewPlayer.local != null ? DewPlayer.local.hero : null;

            float maxOut = 1f;
            float maxDef = 1f;
            for (int i = 0; i < rows.Count; i++)
            {
                float o = rows[i].EffectiveHeal + rows[i].Overheal + rows[i].ShieldGranted;
                float d = rows[i].DamageTaken + rows[i].ShieldAbsorbed + rows[i].ArmorPrevented + rows[i].ImmunityPrevented;
                if (o > maxOut) maxOut = o;
                if (d > maxDef) maxDef = d;
            }

            int outRank = 0;
            int defRank = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                SupportRow r = rows[i];
                bool prefixPlayer = multiSup && cfg.IncludePlayerName && !string.IsNullOrEmpty(r.PlayerName);
                string name = prefixPlayer ? (r.PlayerName + " > " + r.SourceName) : r.SourceName;

                float outVal = r.EffectiveHeal + r.Overheal + r.ShieldGranted;
                if (outVal > 0.01f)
                {
                    outRank++;
                    AddSupportCard(_supLeftContent, _supLeftItems, outRank, name, r.EffectiveHeal + r.ShieldGranted,
                        string.Format("{0} {1} ({2} {3}) · {4} {5}", Loc.T("有效疗", "H"), UiFactory.FormatAmount(r.EffectiveHeal), Loc.T("过", "OH"), UiFactory.FormatAmount(r.Overheal), Loc.T("盾", "S"), UiFactory.FormatAmount(r.ShieldGranted)),
                        outVal / maxOut, outVal,
                        new[] { r.EffectiveHeal, r.ShieldGranted, r.Overheal },
                        new[] { UiTheme.Heal, UiTheme.Shield, new Color(0.50f, 0.56f, 0.62f, 0.7f) },
                        UiIconCache.ResolveSkill(r.TechnicalName, 0, liveHero));
                }

                float defVal = r.DamageTaken + r.ShieldAbsorbed + r.ArmorPrevented + r.ImmunityPrevented;
                if (defVal > 0.01f)
                {
                    defRank++;
                    AddSupportCard(_supRightContent, _supRightItems, defRank, name, defVal,
                        string.Format("{0} {1} · {2} {3} · {4} {5}", Loc.T("掉血", "HP"), UiFactory.FormatAmount(r.DamageTaken), Loc.T("盾吸", "Abs"), UiFactory.FormatAmount(r.ShieldAbsorbed), Loc.T("甲/免", "Mit"), UiFactory.FormatAmount(r.ArmorPrevented + r.ImmunityPrevented)),
                        defVal / maxDef, defVal,
                        new[] { r.DamageTaken, r.ShieldAbsorbed, r.ArmorPrevented + r.ImmunityPrevented },
                        new[] { UiTheme.Negative, UiTheme.Shield, UiTheme.Accent },
                        new UiIconInfo { RarityColor = UiTheme.Negative, FallbackGlyph = Loc.T("防", "D") });
                }
            }

            if (outRank == 0) AddMutedNote(_supLeftContent, _supLeftItems, Loc.T("暂无治疗或护盾产出。", "No healing or shield output yet."));
            if (defRank == 0) AddMutedNote(_supRightContent, _supRightItems, Loc.T("暂无承伤或防御抵消记录。", "No damage taken or mitigation yet."));
        }

        private static void AddSupportCard(
            Transform parent,
            List<GameObject> bucket,
            int rank,
            string title,
            float primaryVal,
            string sub,
            float barScale,
            float segDenom,
            float[] vals,
            Color[] cols,
            UiIconInfo iconInfo)
        {
            GameObject card = UiFactory.Card("SupCard" + rank, parent, rank % 2 == 1 ? UiTheme.SurfaceCard : UiTheme.SurfaceCardAlt, false);
            UiFactory.SetLayout(card, -1f, 52f, 1f, 0f);
            HorizontalLayoutGroup hl = card.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 8f;
            hl.padding = new RectOffset(8, 10, 5, 5);
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;

            Image bi, ii;
            TextMeshProUGUI gt;
            UiFactory.IconBadge(card.transform, 28f, out bi, out ii, out gt);
            UiFactory.ApplyIcon(bi, ii, gt, iconInfo);

            GameObject col = UiFactory.Vertical("Col", card.transform, 2f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(col, -1f, -1f, 1f, 0f);
            GameObject top = UiFactory.Horizontal("Top", col.transform, 6f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(top, -1f, 18f, 1f, 0f);
            TextMeshProUGUI lt = UiFactory.Text("Left", top.transform, rank + ". " + title, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            UiFactory.SetLayout(lt.gameObject, -1f, -1f, 1f, 0f);
            TextMeshProUGUI rt = UiFactory.Text("Right", top.transform, UiFactory.FormatAmount(primaryVal), 12f, TextAlignmentOptions.MidlineRight, UiTheme.Gold, false, false);
            UiFactory.SetLayout(rt.gameObject, 72f, -1f, 0f, 0f);
            UiFactory.Text("Sub", col.transform, sub, 10.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);

            RectTransform[] segs;
            UiFactory.SegmentBar(col.transform, 3.5f, out segs, cols);
            float scale = Mathf.Clamp01(barScale);
            float denom = Math.Max(0.01f, segDenom);
            float cur = 0f;
            for (int i = 0; i < vals.Length; i++)
            {
                float w = scale * (Math.Max(0f, vals[i]) / denom);
                UiFactory.SetSegment(segs[i], cur, cur + w);
                cur += w;
            }
            bucket.Add(card);
        }

        // =========================================================================
        // Tab 3 & Tab 4: Clean Two-Column Skill Control & Settings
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
            AddToggle(c1.transform, Loc.T("普通悬浮窗显示实测数据", "Show live synergy preview"), delegate { return cfg.ShowBuildSynergyPreview; }, delegate(bool v) { cfg.ShowBuildSynergyPreview = v; });
            AddToggle(c1.transform, Loc.T("记录处理器归因", "Track processor attributions"), delegate { return cfg.TrackProcessorContributions; }, delegate(bool v) { cfg.TrackProcessorContributions = v; });
            AddToggle(c1.transform, Loc.T("记录公式缩放向量", "Track formula scaling vectors"), delegate { return cfg.TrackFormulaBreakdown; }, delegate(bool v) { cfg.TrackFormulaBreakdown = v; });
            AddToggle(c1.transform, Loc.T("计入木桩/训练目标", "Include training targets"), delegate { return cfg.IncludeTrainingTargets; }, delegate(bool v) { cfg.IncludeTrainingTargets = v; });
            AddToggle(c1.transform, Loc.T("计入 NoTracking 伤害", "Include NoTracking damage"), delegate { return cfg.IncludeNoTrackingDamage; }, delegate(bool v) { cfg.IncludeNoTrackingDamage = v; });
            AddToggle(c1.transform, Loc.T("计入环境伤害", "Include environment damage"), delegate { return cfg.IncludeEnvironmentDamage; }, delegate(bool v) { cfg.IncludeEnvironmentDamage = v; });
            AddToggle(c1.transform, Loc.T("计入友军 / 可破坏物", "Include friendly / prop"), delegate { return cfg.IncludeFriendlyDamage; }, delegate(bool v) { cfg.IncludeFriendlyDamage = v; cfg.IncludePropDamage = v; });
            AddToggle(c1.transform, Loc.T("多人显示玩家名", "Show player names"), delegate { return cfg.IncludePlayerName; }, delegate(bool v) { cfg.IncludePlayerName = v; });
            AddToggle(c1.transform, Loc.T("显示技术类型名", "Show technical names"), delegate { return cfg.ShowTechnicalSourceNames; }, delegate(bool v) { cfg.ShowTechnicalSourceNames = v; });

            // Right card: HUD & Layout
            GameObject c2 = MakeSettingsCard(colR, Loc.T("界面布局与悬浮 HUD", "HUD & Layout"));
            AddToggle(c2.transform, Loc.T("显示常驻悬浮 HUD", "Show pinned HUD"), delegate { return cfg.ShowPinnedPanel; }, delegate(bool v) { cfg.ShowPinnedPanel = v; });
            AddToggle(c2.transform, Loc.T("锁定 HUD 位置（防误拖）", "Lock HUD position"), delegate { return cfg.HudLocked; }, delegate(bool v) { cfg.HudLocked = v; });

            GameObject modeRow = UiFactory.Horizontal("BarColorRow", c2.transform, 6f, new RectOffset(4, 4, 2, 2), TextAnchor.MiddleLeft);
            UiFactory.SetLayout(modeRow, -1f, 28f, 1f, 0f);
            TextMeshProUGUI mcLbl = UiFactory.Text("Lbl", modeRow.transform, Loc.T("HUD 进度条配色", "HUD Bar Colors"), 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            UiFactory.SetLayout(mcLbl.gameObject, 150f, -1f, 0f, 0f);
            Button cCausal = UiFactory.Button("BarCausal", modeRow.transform, Loc.T("因果构成", "Causal"), 11.5f, -1f, 24f, null);
            Button cType = UiFactory.Button("BarType", modeRow.transform, Loc.T("伤害类型", "Dmg Type"), 11.5f, -1f, 24f, null);
            cCausal.onClick.AddListener(delegate
            {
                cfg.HudBarColorMode = HudBarColorModes.Causal;
                UiFactory.SetButtonSelected(cCausal, true);
                UiFactory.SetButtonSelected(cType, false);
            });
            cType.onClick.AddListener(delegate
            {
                cfg.HudBarColorMode = HudBarColorModes.DamageType;
                UiFactory.SetButtonSelected(cCausal, false);
                UiFactory.SetButtonSelected(cType, true);
            });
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
            }
            finally
            {
                _suppressControls = false;
            }
        }

        private void AddToggle(Transform parent, string label, Func<bool> getter, Action<bool> setter)
        {
            TextMeshProUGUI lbl;
            Toggle t = UiFactory.ToggleRow(parent, label, 12.5f, getter, delegate(bool v)
            {
                if (_suppressControls) return;
                setter(v);
            }, out lbl);
            _bindings.Add(new ControlBinding { Refresh = delegate { t.isOn = getter(); } });
        }

        private void AddSlider(Transform parent, string label, float min, float max, bool whole, string fmt, Func<float> getter, Action<float> setter)
        {
            TextMeshProUGUI lbl, val;
            Slider s = UiFactory.SliderRow(parent, label, min, max, whole, fmt, 12.5f, getter, delegate(float v)
            {
                if (_suppressControls) return;
                setter(v);
            }, out lbl, out val);
            _bindings.Add(new ControlBinding
            {
                Refresh = delegate
                {
                    float cur = getter();
                    s.value = cur;
                    val.text = cur.ToString(fmt);
                }
            });
        }

        private void AddInput(Transform parent, string label, Func<string> getter, Action<string> setter)
        {
            TextMeshProUGUI lbl;
            TMP_InputField input = UiFactory.InputRow(parent, label, 12.5f, getter, delegate(string v)
            {
                if (_suppressControls) return;
                setter(v);
            }, out lbl);
            _bindings.Add(new ControlBinding { Refresh = delegate { input.text = getter() ?? string.Empty; } });
        }

        private static GameObject CreatePage(string name, Transform parent)
        {
            GameObject page = UiFactory.Vertical(name, parent, 8f, null, TextAnchor.UpperLeft);
            UiFactory.Stretch(page.GetComponent<RectTransform>(), 0f, 0f);
            return page;
        }

        private static void AddSectionHeader(Transform parent, List<GameObject> bucket, string text)
        {
            TextMeshProUGUI tmp = UiFactory.Text("SectionHeader", parent, text, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            UiFactory.SetLayout(tmp.gameObject, -1f, 22f, 1f, 0f);
            bucket.Add(tmp.gameObject);
        }

        private static void AddMutedNote(Transform parent, List<GameObject> bucket, string text)
        {
            TextMeshProUGUI tmp = UiFactory.Text("Note", parent, text, 12f, TextAlignmentOptions.Center, UiTheme.TextMuted, false, true);
            UiFactory.SetLayout(tmp.gameObject, -1f, 36f, 1f, 0f);
            bucket.Add(tmp.gameObject);
        }

        private static void SetBtnText(Button btn, string text)
        {
            if (btn == null) return;
            TextMeshProUGUI t = btn.GetComponentInChildren<TextMeshProUGUI>(true);
            if (t != null) t.text = text;
        }

        private static void ClearList(List<GameObject> items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null) UObject.Destroy(items[i]);
            }
            items.Clear();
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
