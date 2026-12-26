using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ShapeOfDreamsSkillControl
{
    internal sealed class CombatInsightWindow
    {
        internal const int TabCausality = 0;
        internal const int TabAdvisor = 1;
        internal const int TabSupport = 2;
        internal const int TabSkillControl = 3;
        internal const int TabSettings = 4;

        private static readonly KeyCode[] AllKeyCodes = (KeyCode[])Enum.GetValues(typeof(KeyCode));

        private readonly ShapeOfDreamsSkillControl _mod;
        private readonly RectTransform _canvasRect;
        private readonly GameObject _root;
        private readonly RectTransform _rect;
        private readonly Image _bg;
        private readonly RuntimeWindowDragHandle _drag;
        private readonly RuntimeWindowResizeHandle _resize;

        private readonly TextMeshProUGUI _title;
        private readonly TextMeshProUGUI _status;
        private readonly Button[] _scopeButtons = new Button[3];
        private readonly Button[] _tabButtons = new Button[5];
        private readonly Button _copyBtn;
        private readonly Button _resetBtn;
        private readonly Button _closeBtn;
        private readonly Button _tierBtn;
        private readonly Button _saveBtn;
        private readonly GameObject[] _pages = new GameObject[5];

        private readonly CausalityTabView _causalityView;
        private readonly AdvisorTabView _advisorView;
        private readonly SupportTabView _supportView;
        private readonly SkillControlTabView _skillControlView;
        private readonly SettingsTabView _settingsView;

        // 13-Language grid popup overlay
        private readonly GameObject _langPopupOverlay;
        private readonly TextMeshProUGUI _langPopupTitle;
        private readonly List<LangPopupEntry> _langPopupButtons = new List<LangPopupEntry>();
        private readonly Button _langPopupCloseBtn;

        private int _activeTab = TabCausality;
        private int _capturingHotkeyKind; // 0 = none, 1 = toggle window, 2 = reset stats
        private int _lastHotkeyCancelFrame = -1;
        private const float AdvisorCombatRefreshInterval = 1.5f;
        private float _nextAdvisorCombatRefresh;

        // Visual dirty tracking (prevents per-frame drag snap-back)
        private bool _visualDirty = true;
        private Vector2 _lastCanvasSize;
        private float _lastWinWidth;
        private float _lastWinHeight;
        private bool _lastHasPos;
        private float _lastPosX;
        private float _lastPosY;
        private float _lastOpacity;
        private float _lastDetailFontSize;

        private sealed class LangPopupEntry
        {
            public string Code;
            public Button Button;
        }

        public Action<bool> VisibilityChanged;

        internal ShapeOfDreamsSkillControl Mod { get { return _mod; } }
        public bool IsVisible { get { return _root != null && _root.activeSelf; } }
        public bool IsCapturingHotkey { get { return _capturingHotkeyKind != 0; } }
        public int LastHotkeyCancelFrame { get { return _lastHotkeyCancelFrame; } }
        public bool IsLiveHudPreviewActive
        {
            get { return IsVisible && _activeTab == TabSettings && _settingsView != null && _settingsView.LiveHudPreviewEnabled; }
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
            GameObject header = UiFactory.Horizontal("Header", _root.transform, 6f, new RectOffset(2, 2, 0, 2), TextAnchor.MiddleLeft);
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
                _lastHasPos = true;
                _lastPosX = pos.x;
                _lastPosY = pos.y;
            };

            _title = UiFactory.Text("Title", header.transform, string.Empty, 17f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            _title.enableAutoSizing = true;
            _title.fontSizeMin = 12f;
            _title.fontSizeMax = 17f;
            UiFactory.SetLayout(_title.gameObject, -1f, -1f, 1f, 0f);

            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                _scopeButtons[i] = UiFactory.Button("Scope" + i, header.transform, string.Empty, 12f, 74f, 26f, delegate
                {
                    _mod.Config.DetailScope = ScopeKeys.FromIndex(idx);
                    _causalityView.ClearEncounterSelection();
                    _causalityView.OnScopeChanged();
                    _supportView.ResetScrolls();
                    RefreshButtons();
                    RefreshDynamicDataInternal(true, true);
                });
            }

            _copyBtn = UiFactory.Button("CopyBtn", header.transform, string.Empty, 11.5f, 88f, 26f, CopyBuildReport);
            _resetBtn = UiFactory.Button("ResetBtn", header.transform, string.Empty, 12f, 80f, 26f, delegate
            {
                _causalityView.OnResetStats();
                _mod.ResetCombatStats();
                _advisorView.InvalidateCache();
                RefreshButtons();
                RefreshDynamicDataInternal(true, true);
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

            // Build the 5 focused tab views
            _pages[TabCausality] = CreatePage("Page_Causality", body.transform);
            _pages[TabAdvisor] = CreatePage("Page_Advisor", body.transform);
            _pages[TabSupport] = CreatePage("Page_Support", body.transform);
            _pages[TabSkillControl] = CreatePage("Page_SkillControl", body.transform);
            _pages[TabSettings] = CreatePage("Page_Settings", body.transform);

            _causalityView = new CausalityTabView(this, _pages[TabCausality].transform);
            _advisorView = new AdvisorTabView(this, _pages[TabAdvisor].transform);
            _supportView = new SupportTabView(this, _pages[TabSupport].transform);
            _skillControlView = new SkillControlTabView(this, _pages[TabSkillControl].transform);
            _settingsView = new SettingsTabView(this, _pages[TabSettings].transform);

            // Footer
            UiFactory.Divider(_root.transform, 1f);
            GameObject footer = UiFactory.Horizontal("Footer", _root.transform, 8f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(footer, -1f, 26f, 1f, 0f);
            _status = UiFactory.Text("Status", footer.transform, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, false);
            UiFactory.SetLayout(_status.gameObject, -1f, -1f, 1f, 0f);
            _tierBtn = UiFactory.Button("TierQuickBtn", footer.transform, string.Empty, 11.5f, 102f, 24f, delegate
            {
                string nextTier = ExperienceTiers.Next(_mod.Config.ExperienceTier);
                _mod.Config.ApplyExperienceTier(nextTier);
                _mod.Ui.NotifyConfigChanged();
                OnExperienceTierChanged();
            });
            _saveBtn = UiFactory.Button("SaveBtn", footer.transform, string.Empty, 12f, 118f, 24f, delegate
            {
                _mod.SaveConfig();
                UpdateStatusText();
            });

            // Bottom-right resize grip (ignored by root VerticalLayoutGroup)
            GameObject gripGo = UiFactory.Panel("ResizeGrip", _root.transform, new Color(0.28f, 0.82f, 0.88f, 0.25f), true, true);
            LayoutElement gripLe = gripGo.AddComponent<LayoutElement>();
            gripLe.ignoreLayout = true;
            RectTransform gripRt = gripGo.GetComponent<RectTransform>();
            gripRt.anchorMin = new Vector2(1f, 0f);
            gripRt.anchorMax = new Vector2(1f, 0f);
            gripRt.pivot = new Vector2(1f, 0f);
            gripRt.sizeDelta = new Vector2(18f, 18f);
            gripRt.anchoredPosition = new Vector2(-2f, 2f);
            // Procedural diagonal grip lines (zero TMP glyph dependency)
            GameObject line1 = UiFactory.Panel("GripL1", gripGo.transform, UiTheme.Accent, false, false);
            RectTransform l1Rt = line1.GetComponent<RectTransform>();
            l1Rt.anchorMin = new Vector2(0.5f, 0.5f);
            l1Rt.anchorMax = new Vector2(0.5f, 0.5f);
            l1Rt.sizeDelta = new Vector2(12f, 1.5f);
            l1Rt.anchoredPosition = new Vector2(1f, -1f);
            l1Rt.localRotation = Quaternion.Euler(0f, 0f, 45f);
            GameObject line2 = UiFactory.Panel("GripL2", gripGo.transform, UiTheme.Accent, false, false);
            RectTransform l2Rt = line2.GetComponent<RectTransform>();
            l2Rt.anchorMin = new Vector2(0.5f, 0.5f);
            l2Rt.anchorMax = new Vector2(0.5f, 0.5f);
            l2Rt.sizeDelta = new Vector2(7f, 1.5f);
            l2Rt.anchoredPosition = new Vector2(3.5f, -3.5f);
            l2Rt.localRotation = Quaternion.Euler(0f, 0f, 45f);
            _resize = gripGo.AddComponent<RuntimeWindowResizeHandle>();
            _resize.Target = _rect;
            _resize.Bounds = _canvasRect;
            _resize.DragHandle = _drag;
            _resize.OnSizeChanged = delegate(Vector2 sz)
            {
                _mod.Config.DetailWindowWidth = sz.x;
                _mod.Config.DetailWindowHeight = sz.y;
                _lastWinWidth = sz.x;
                _lastWinHeight = sz.y;
            };

            // 13-Language Grid Popup Overlay (sibling inside window canvas)
            _langPopupOverlay = BuildLanguagePopup(canvasParent, out _langPopupTitle, out _langPopupCloseBtn);
            _langPopupOverlay.SetActive(false);

            RefreshLocalization();
            ApplyVisualSettingsIfNeeded();
            SelectTab(TabCausality);
            _root.SetActive(false);
        }

        private GameObject BuildLanguagePopup(Transform canvasParent, out TextMeshProUGUI titleTxt, out Button closeBtn)
        {
            GameObject backdrop = UiFactory.Panel("LangPopupBackdrop", canvasParent, new Color(0f, 0f, 0f, 0.52f), false, true);
            UiFactory.Stretch(backdrop.GetComponent<RectTransform>(), 0f, 0f);
            Button bgDismiss = backdrop.AddComponent<Button>();
            bgDismiss.transition = Selectable.Transition.None;
            bgDismiss.onClick.AddListener(delegate { ClosePopupIfOpen(); });

            GameObject dialog = UiFactory.Panel("LangPopupDialog", backdrop.transform, UiTheme.Surface, true, true);
            RectTransform drt = dialog.GetComponent<RectTransform>();
            drt.anchorMin = new Vector2(0.5f, 0.5f);
            drt.anchorMax = new Vector2(0.5f, 0.5f);
            drt.pivot = new Vector2(0.5f, 0.5f);
            drt.sizeDelta = new Vector2(520f, 290f);
            Outline outline = dialog.AddComponent<Outline>();
            outline.effectColor = UiTheme.Accent;
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            VerticalLayoutGroup vl = dialog.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 8f;
            vl.padding = new RectOffset(14, 14, 10, 12);
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;

            UiFactory.TopAccentBar(dialog.transform, 2f);

            GameObject head = UiFactory.Horizontal("Head", dialog.transform, 8f, null, TextAnchor.MiddleLeft);
            UiFactory.SetLayout(head, -1f, 28f, 1f, 0f);
            titleTxt = UiFactory.Text("Title", head.transform, string.Empty, 14.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Accent, true, false);
            UiFactory.SetLayout(titleTxt.gameObject, -1f, -1f, 1f, 0f);
            closeBtn = UiFactory.Button("Close", head.transform, "×", 16f, 30f, 24f, delegate { ClosePopupIfOpen(); });

            // "Auto (Game)" full-width top button
            Button autoBtn = UiFactory.Button("Lang_auto", dialog.transform, string.Empty, 12f, -1f, 28f, delegate { PickLanguage("auto"); });
            _langPopupButtons.Add(new LangPopupEntry { Code = "auto", Button = autoBtn });

            // 13 official languages in a crisp 3-column grid
            GameObject gridGo = UiFactory.Rect("LangGrid", dialog.transform);
            UiFactory.SetLayout(gridGo, -1f, -1f, 1f, 1f);
            GridLayoutGroup grid = gridGo.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 3;
            grid.cellSize = new Vector2(158f, 30f);
            grid.spacing = new Vector2(8f, 6f);
            grid.childAlignment = TextAnchor.UpperLeft;

            for (int i = 0; i < Loc.SupportedLanguages.Length; i++)
            {
                string code = Loc.SupportedLanguages[i];
                string capCode = code;
                string displayName = Loc.LanguageDisplayName(code);
                Button b = UiFactory.Button("Lang_" + code, gridGo.transform, displayName, 12f, -1f, -1f, delegate
                {
                    PickLanguage(capCode);
                });
                if (!UiFactory.ContainsCjkOrHangul(displayName))
                {
                    TextMeshProUGUI lbl = b.GetComponentInChildren<TextMeshProUGUI>(true);
                    if (lbl != null) UiFactory.ApplyNonCjkFont(lbl);
                }
                _langPopupButtons.Add(new LangPopupEntry { Code = code, Button = b });
            }

            return backdrop;
        }

        private void PickLanguage(string code)
        {
            _mod.Config.LanguageOverride = code;
            ClosePopupIfOpen();
            _mod.Ui.ForceLocalizationRefresh();
        }

        internal void OpenLanguagePicker()
        {
            CancelHotkeyCapture();
            RefreshLanguagePopupState();
            _langPopupOverlay.SetActive(true);
            _langPopupOverlay.transform.SetAsLastSibling();
        }

        public bool ClosePopupIfOpen()
        {
            if (_langPopupOverlay != null && _langPopupOverlay.activeSelf)
            {
                _langPopupOverlay.SetActive(false);
                return true;
            }
            return false;
        }

        private void RefreshLanguagePopupState()
        {
            if (_langPopupTitle != null)
            {
                _langPopupTitle.text = Loc.T("选择界面语言", "Select Interface Language");
            }
            string cur = string.IsNullOrWhiteSpace(_mod.Config.LanguageOverride) ? "auto" : _mod.Config.LanguageOverride;
            for (int i = 0; i < _langPopupButtons.Count; i++)
            {
                LangPopupEntry entry = _langPopupButtons[i];
                if (entry.Code == "auto")
                {
                    UiFactory.SetButtonText(entry.Button, Loc.T("跟随游戏", "Auto (Game)") + " (" + Loc.LanguageDisplayName(Loc.GameLanguage()) + ")");
                }
                else
                {
                    string displayName = Loc.LanguageDisplayName(entry.Code);
                    UiFactory.SetButtonText(entry.Button, displayName);
                    if (!UiFactory.ContainsCjkOrHangul(displayName))
                    {
                        TextMeshProUGUI lbl = entry.Button.GetComponentInChildren<TextMeshProUGUI>(true);
                        if (lbl != null) UiFactory.ApplyNonCjkFont(lbl);
                    }
                }
                bool sel = string.Equals(entry.Code, cur, StringComparison.OrdinalIgnoreCase);
                UiFactory.SetButtonSelected(entry.Button, sel);
            }
        }

        public void Toggle() { SetVisible(!IsVisible); }

        public void ShowDamagePage()
        {
            SelectTab(TabCausality);
            SetVisible(true);
        }

        public void ShowSlotDetail(string slotRowKey, string playerKey)
        {
            _causalityView.SelectSlotByKey(slotRowKey, playerKey);
            SelectTab(TabCausality);
            SetVisible(true);
        }

        public void MarkVisualDirty()
        {
            _visualDirty = true;
        }

        public void UpdateStatusText()
        {
            if (_status != null) _status.text = _mod.Status;
        }

        internal void ResetWindowLayout()
        {
            ModConfig cfg = _mod.Config;
            cfg.HasDetailWindowPosition = false;
            cfg.DetailWindowPositionX = 0f;
            cfg.DetailWindowPositionY = 0f;
            cfg.DetailWindowWidth = 1180f;
            cfg.DetailWindowHeight = 760f;
            cfg.DetailWindowFontSize = 14f;
            _rect.anchoredPosition = Vector2.zero;
            _visualDirty = true;
            ApplyVisualSettingsIfNeeded();
            _settingsView.RefreshControlsFromConfig();
            _mod.SetStatus(Loc.T("工作台尺寸与位置已重置。", "Workbench size & position reset."));
            UpdateStatusText();
        }

        public void SetVisible(bool visible)
        {
            if (_root.activeSelf == visible) return;
            _root.SetActive(visible);
            if (!visible)
            {
                CancelHotkeyCapture();
                ClosePopupIfOpen();
            }
            if (visible)
            {
                _root.transform.SetAsLastSibling();
                _visualDirty = true;
                ApplyVisualSettingsIfNeeded();
                _skillControlView.RefreshControlsFromConfig();
                _settingsView.RefreshControlsFromConfig();
                RefreshButtons();
                RefreshDynamicDataInternal(true, true);
            }
            if (VisibilityChanged != null) VisibilityChanged(visible);
        }

        public void ApplyVisualSettingsIfNeeded()
        {
            if ((_drag != null && _drag.IsDragging) || (_resize != null && _resize.IsResizing)) return;

            ModConfig cfg = _mod.Config;
            Vector2 canvasSize = _canvasRect.rect.size;
            bool fontChanged = Math.Abs(cfg.DetailWindowFontSize - _lastDetailFontSize) > 0.05f;
            bool changed = _visualDirty
                || fontChanged
                || Math.Abs(canvasSize.x - _lastCanvasSize.x) > 0.5f
                || Math.Abs(canvasSize.y - _lastCanvasSize.y) > 0.5f
                || Math.Abs(cfg.DetailWindowWidth - _lastWinWidth) > 0.5f
                || Math.Abs(cfg.DetailWindowHeight - _lastWinHeight) > 0.5f
                || cfg.HasDetailWindowPosition != _lastHasPos
                || Math.Abs(cfg.DetailWindowPositionX - _lastPosX) > 0.5f
                || Math.Abs(cfg.DetailWindowPositionY - _lastPosY) > 0.5f
                || Math.Abs(cfg.PanelOpacity - _lastOpacity) > 0.005f;

            if (!changed) return;

            _visualDirty = false;
            cfg.Normalize();

            _lastCanvasSize = canvasSize;
            _lastWinWidth = cfg.DetailWindowWidth;
            _lastWinHeight = cfg.DetailWindowHeight;
            _lastHasPos = cfg.HasDetailWindowPosition;
            _lastPosX = cfg.DetailWindowPositionX;
            _lastPosY = cfg.DetailWindowPositionY;
            _lastOpacity = cfg.PanelOpacity;
            _lastDetailFontSize = cfg.DetailWindowFontSize;

            float maxW = Mathf.Max(760f, canvasSize.x - 36f);
            float maxH = Mathf.Max(520f, canvasSize.y - 36f);
            _rect.sizeDelta = new Vector2(Mathf.Min(cfg.DetailWindowWidth, maxW), Mathf.Min(cfg.DetailWindowHeight, maxH));
            if (cfg.HasDetailWindowPosition)
            {
                _rect.anchoredPosition = new Vector2(cfg.DetailWindowPositionX, cfg.DetailWindowPositionY);
            }
            _drag.ClampToBounds();
            _bg.color = new Color(UiTheme.Surface.r, UiTheme.Surface.g, UiTheme.Surface.b, Mathf.Clamp(cfg.PanelOpacity + 0.06f, 0.88f, 0.99f));

            if (fontChanged)
            {
                UiFactory.ApplyFontScale(_root, cfg.DetailWindowFontSize);
            }
        }

        public void RefreshLocalization()
        {
            CancelHotkeyCapture();
            _title.text = string.Format(Loc.T("梦境战斗剖析工作台 · {0}", "DREAM COMBAT WORKBENCH · {0}"), ShapeOfDreamsSkillControl.VersionText);
            UiFactory.SetButtonText(_copyBtn, Loc.T("复制报告", "Copy Report"));
            UiFactory.SetButtonText(_resetBtn, Loc.T("重置", "Reset"));
            UiFactory.SetButtonText(_saveBtn, Loc.T("保存设置", "Save"));

            for (int i = 0; i < 3; i++) UiFactory.SetButtonText(_scopeButtons[i], Loc.Scope(ScopeKeys.FromIndex(i)));
            string[] tabLabels =
            {
                Loc.T("构筑因果", "Causality"),
                Loc.T("升级顾问", "Advisor"),
                Loc.T("生存与支援", "Support"),
                Loc.T("技能控制", "Skill Control"),
                Loc.T("设置", "Settings"),
            };
            for (int i = 0; i < 5; i++) UiFactory.SetButtonText(_tabButtons[i], tabLabels[i]);

            _causalityView.RefreshLocalization();
            _advisorView.RefreshLocalization();
            _supportView.RefreshLocalization();
            _skillControlView.RebuildControls();
            _settingsView.RebuildControls(_capturingHotkeyKind);
            RefreshLanguagePopupState();
            RefreshButtons();
            UpdateStatusText();

            // Re-apply detail font scale to newly rebuilt Settings / SkillControl controls.
            UiFactory.ApplyFontScale(_root, _mod.Config.DetailWindowFontSize);

            if (IsVisible) RefreshDynamicDataInternal(true, true);
        }

        public void RefreshDynamicData(bool revisionChanged)
        {
            RefreshDynamicDataInternal(revisionChanged, false);
        }

        private void RefreshDynamicDataInternal(bool revisionChanged, bool explicitUserAction)
        {
            if (!IsVisible) return;
            UpdateStatusText();

            bool advisorRendered = false;
            if (_activeTab == TabCausality)
            {
                _causalityView.Refresh(revisionChanged);
            }
            else if (_activeTab == TabAdvisor)
            {
                float now = Time.unscaledTime;
                bool forceAdvisor = explicitUserAction || (revisionChanged && now >= _nextAdvisorCombatRefresh);
                advisorRendered = _advisorView.Refresh(forceAdvisor);
                if (advisorRendered || forceAdvisor)
                {
                    _nextAdvisorCombatRefresh = now + AdvisorCombatRefreshInterval;
                }
            }
            else if (_activeTab == TabSupport)
            {
                _supportView.Refresh();
            }
            else if (_activeTab == TabSkillControl)
            {
                _skillControlView.RefreshStats();
            }

            // Apply configured workbench font scale to any lazily pooled cards created during refresh.
            if ((revisionChanged || advisorRendered) && Math.Abs(_mod.Config.DetailWindowFontSize - 14f) > 0.1f)
            {
                UiFactory.ApplyFontScale(_pages[_activeTab], _mod.Config.DetailWindowFontSize);
            }
        }

        internal void SelectTab(int tab)
        {
            int next = Math.Max(0, Math.Min(4, tab));
            if (next != _activeTab)
            {
                CancelHotkeyCapture();
                ClosePopupIfOpen();
            }
            _activeTab = next;
            for (int i = 0; i < 5; i++) _pages[i].SetActive(i == _activeTab);

            if (_activeTab == TabCausality) _causalityView.ResetScrolls();
            else if (_activeTab == TabAdvisor) _advisorView.ResetScroll();
            else if (_activeTab == TabSupport) _supportView.ResetScrolls();
            else if (_activeTab == TabSkillControl) _skillControlView.RefreshControlsFromConfig();
            else if (_activeTab == TabSettings) _settingsView.RefreshControlsFromConfig();

            RefreshButtons();
            RefreshDynamicDataInternal(true, true);
        }

        internal void ToggleHotkeyCapture(int kind)
        {
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            _capturingHotkeyKind = _capturingHotkeyKind == kind ? 0 : kind;
            _settingsView.RefreshHotkeyButtons(_capturingHotkeyKind);
        }

        public void CancelHotkeyCapture()
        {
            if (_capturingHotkeyKind == 0) return;
            _capturingHotkeyKind = 0;
            _lastHotkeyCancelFrame = Time.frameCount;
            _settingsView.RefreshHotkeyButtons(0);
        }

        public void PollHotkeyCapture()
        {
            if (_capturingHotkeyKind == 0 || !Input.anyKeyDown) return;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                CancelHotkeyCapture();
                return;
            }
            for (int i = 0; i < AllKeyCodes.Length; i++)
            {
                KeyCode k = AllKeyCodes[i];
                if (k == KeyCode.None || k == KeyCode.Mouse0 || k == KeyCode.Mouse1 || k == KeyCode.Mouse2) continue;
                if (!Input.GetKeyDown(k)) continue;

                // Prevent duplicate binding between ToggleWindowKey and ResetStatsKey!
                if (_capturingHotkeyKind == 1 && k == _mod.Config.ResetStatsKey)
                {
                    _mod.SetStatus(Loc.T("按键冲突：该键已绑定给重置统计。", "Hotkey conflict: already bound to Reset Stats."));
                    UpdateStatusText();
                    CancelHotkeyCapture();
                    return;
                }
                if (_capturingHotkeyKind == 2 && k == _mod.Config.ToggleWindowKey)
                {
                    _mod.SetStatus(Loc.T("按键冲突：该键已绑定给打开工作台。", "Hotkey conflict: already bound to Workbench."));
                    UpdateStatusText();
                    CancelHotkeyCapture();
                    return;
                }

                if (_capturingHotkeyKind == 1) _mod.Config.ToggleWindowKey = k;
                else if (_capturingHotkeyKind == 2) _mod.Config.ResetStatsKey = k;
                _capturingHotkeyKind = 0;
                _settingsView.RefreshHotkeyButtons(0);
                _mod.Ui.NotifyConfigChanged();
                if (k == KeyCode.F5 || k == KeyCode.F8 || k == KeyCode.F9)
                {
                    _mod.SetStatus(string.Format(
                        Loc.T("快捷键已设为 {0}（注意：该键与存档管理 Mod 快捷键 F5/F8/F9 重叠）。", "Hotkey set to {0} (Note: overlaps Save Manager hotkey F5/F8/F9)."),
                        k.ToString()));
                }
                else if (k == KeyCode.F3 || k == KeyCode.F4 || k == KeyCode.F10)
                {
                    _mod.SetStatus(string.Format(
                        Loc.T("快捷键已设为 {0}（注意：该键与套件其他 Mod 快捷键 F3/F4/F10 重叠）。", "Hotkey set to {0} (Note: overlaps companion suite hotkey F3/F4/F10)."),
                        k.ToString()));
                }
                else if (k == KeyCode.F12)
                {
                    _mod.SetStatus(Loc.T("快捷键已设为 F12（注意：可能与 Steam 截图键冲突）。", "Hotkey set to F12 (Note: may overlap Steam screenshot key)."));
                }
                else
                {
                    _mod.SetStatus(Loc.T("快捷键已更新，请点击保存设置。", "Hotkey updated. Click Save to persist."));
                }
                UpdateStatusText();
                return;
            }
        }

        internal void OnExperienceTierChanged()
        {
            _advisorView.InvalidateCache();
            _settingsView.RefreshControlsFromConfig();
            RefreshButtons();
            _mod.SetStatus(string.Format(
                Loc.T("已切换体验层级：{0}（点击保存设置生效）", "Experience tier: {0} (click Save to persist)"),
                ExperienceTiers.Label(_mod.Config.ExperienceTier)));
            UpdateStatusText();
            if (IsVisible) RefreshDynamicDataInternal(true, true);
        }

        internal void OnTooltipDetailChanged()
        {
            _advisorView.InvalidateCache();
            RefreshButtons();
            _mod.SetStatus(string.Format(
                Loc.T("已调整悬浮窗提示深度：{0}", "Tooltip detail level: {0}"),
                ExperienceTiers.ShortLabel(_mod.Config.TooltipDetailLevel)));
            UpdateStatusText();
            if (IsVisible) RefreshDynamicDataInternal(true, true);
        }

        internal void RefreshButtons()
        {
            int si = ScopeKeys.ToIndex(_mod.Config.DetailScope);
            // Only deselect scope buttons when actively viewing an archived encounter on Tab 0.
            bool viewingArchivedEnc = _activeTab == TabCausality && _causalityView.SelectedEncounterId >= 0;
            for (int i = 0; i < 3; i++) UiFactory.SetButtonSelected(_scopeButtons[i], i == si && !viewingArchivedEnc);
            for (int i = 0; i < 5; i++) UiFactory.SetButtonSelected(_tabButtons[i], i == _activeTab);
            if (_tierBtn != null)
            {
                UiFactory.SetButtonText(_tierBtn, ExperienceTiers.ShortLabel(_mod.Config.ExperienceTier));
            }
            _advisorView.RefreshButtons();
        }

        private void CopyBuildReport()
        {
            string report = BuildTextReport();
            bool ok = UiFactory.CopyToClipboard(report);
            if (ok)
            {
                _mod.SetStatus(Loc.T("已复制构筑与战斗摘要到剪贴板。", "Copied build & combat summary to clipboard."));
            }
            else
            {
                _mod.SetStatus(Loc.T("复制失败：当前环境不支持剪贴板。", "Copy failed: clipboard unavailable."));
            }
            UpdateStatusText();
        }

        private string BuildTextReport()
        {
            ModConfig cfg = _mod.Config;
            string scope = cfg.DetailScope;
            ScopeSummary sum = _mod.Combat.GetSummary(scope);
            List<CausalSlotRow> slots = _mod.Combat.GetSlotRows(scope, 10);
            List<ModifierAttributionRow> mods = _mod.Combat.GetModifierRows(scope, 5, cfg.AttributionSortMode == AttributionSortModes.Shapley);

            StringBuilder sb = new StringBuilder(512);
            sb.AppendFormat("### Shape of Dreams Combat Insight ({0} · {1})\n", ShapeOfDreamsSkillControl.VersionText, Loc.Scope(scope));
            sb.AppendFormat(
                "- {0}: **{1}** | {2}: **{3}/s** ({4} {5}/s) | {6}: {7:0.#}% | {8}: {9:0.#}s",
                Loc.T("有效伤害", "Effective Dmg"), UiFactory.FormatAmount(sum.EffectiveDamage),
                Loc.T("活跃 DPS", "Active DPS"), UiFactory.FormatAmount(sum.ActiveDps),
                Loc.T("近5s", "5s"), UiFactory.FormatAmount(sum.WindowDps),
                Loc.T("暴击", "Crit"), sum.CritRate * 100f,
                Loc.T("时长", "Time"), sum.ActiveCombatSeconds);
            if (sum.BossTtkSeconds > 0.1f)
            {
                sb.AppendFormat(" | {0}: {1:0.#}s", Loc.T("Boss击杀耗时", "Boss TTK"), sum.BossTtkSeconds);
            }
            sb.Append('\n');

            float denom = Math.Max(1f, sum.EffectiveDamage);
            for (int i = 0; i < slots.Count && i < 6; i++)
            {
                CausalSlotRow r = slots[i];
                if (r.TotalDamage <= 0.01f) continue;
                sb.AppendFormat(
                    "  {0}. {1}: {2} ({3}) [D:{4} C:{5} P:{6}]\n",
                    i + 1,
                    r.DisplayName(cfg.IncludePlayerName),
                    UiFactory.FormatAmount(r.TotalDamage),
                    UiFactory.FormatPercent(r.TotalDamage / denom),
                    UiFactory.FormatAmount(r.DirectDamage),
                    UiFactory.FormatAmount(r.RatioChainDamage),
                    UiFactory.FormatAmount(r.IndependentProcDamage));
            }
            if (mods.Count > 0)
            {
                sb.Append("- ").Append(Loc.T("关键乘区:", "Top modifiers:")).Append(' ');
                for (int i = 0; i < mods.Count && i < 4; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.AppendFormat("{0} ({1}, {2})",
                        mods[i].DisplaySourceName(),
                        UiFactory.FormatSigned(mods[i].ShapleyDelta),
                        UiFactory.FormatMultiplier(mods[i].GeometricMeanMultiplier));
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }

        private static GameObject CreatePage(string name, Transform parent)
        {
            GameObject page = UiFactory.Vertical(name, parent, 8f, null, TextAnchor.UpperLeft);
            UiFactory.Stretch(page.GetComponent<RectTransform>(), 0f, 0f);
            return page;
        }
    }
}
