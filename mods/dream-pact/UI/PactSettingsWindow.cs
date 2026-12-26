using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsDreamPact.Core;
using ShapeOfDreamsDreamPact.Patches;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamPact.UI
{
    /// <summary>
    /// Main F10 DreamPact Hub window (zero AssetBundles, GlobalUIManager.AddBackHandler Esc support).
    /// Header features 1-click Cross-Play Pure Client Mode (isAlteringGameplay=false) vs Host Co-op Guardian switch.
    /// 5 Tabs: Squad Inspector / Protection / Escort / Anti-Cheat / Settings.
    /// </summary>
    internal sealed class PactSettingsWindow : IDisposable
    {
        private readonly ShapeOfDreamsDreamPact _mod;
        private readonly SquadInspectorView _inspector;

        private Canvas _canvas;
        private GameObject _backdrop;
        private RectTransform _window;
        private TextMeshProUGUI _titleText;
        private TextMeshProUGUI _modeBadgeText;
        private Image _modeBadgeBg;
        private TextMeshProUGUI _modeSwitchBtnText;
        private TextMeshProUGUI _statusText;

        private Button[] _tabButtons;
        private TextMeshProUGUI[] _tabLabels;
        private GameObject[] _tabPanels;
        private int _activeTab;

        private readonly List<Action> _refreshCallbacks = new List<Action>();
        private BackHandler _backHandler;
        private bool _isOpen;
        private float _nextLiveRefresh;

        public bool IsOpen
        {
            get { return _isOpen; }
        }

        public PactSettingsWindow(ShapeOfDreamsDreamPact mod)
        {
            _mod = mod;
            _inspector = new SquadInspectorView(mod.AntiCheat, mod.SetStatus);
        }

        public void Initialize()
        {
            _canvas = PactUiPrimitives.CreateOverlayCanvas("DreamPact_MainWindowCanvas", 30900);

            GameObject bgGo = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(_canvas.transform, false);
            PactUiPrimitives.Stretch((RectTransform)bgGo.transform, 0f, 0f, 0f, 0f);
            bgGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.56f);
            _backdrop = bgGo;

            Image winPanel = PactUiPrimitives.CreatePanel(bgGo.transform, "Window", PactTheme.Surface);
            _window = winPanel.rectTransform;
            _window.anchorMin = new Vector2(0.5f, 0.5f);
            _window.anchorMax = new Vector2(0.5f, 0.5f);
            _window.pivot = new Vector2(0.5f, 0.5f);
            _window.sizeDelta = new Vector2(860f, 580f);

            BuildHeader(_window);
            BuildTabBar(_window);
            BuildBodyTabs(_window);
            BuildStatusFooter(_window);

            _backdrop.SetActive(false);
            RefreshAll();
        }

        public void Open(int tabIndex)
        {
            if (_backdrop == null) return;
            _activeTab = Mathf.Clamp(tabIndex, 0, 4);
            _isOpen = true;
            _backdrop.SetActive(true);
            RegisterBackHandler();
            RefreshAll();
        }

        public void OpenInspectorForPlayer(string guid)
        {
            Open(0);
            _inspector.SelectPlayer(guid);
        }

        public void Toggle()
        {
            if (_isOpen) Close();
            else Open(_activeTab);
        }

        public void Close()
        {
            if (!_isOpen) return;
            _isOpen = false;
            if (_backdrop != null) _backdrop.SetActive(false);
            UnregisterBackHandler();
            if (_mod.MenuIntegration != null) _mod.MenuIntegration.NotifyWindowClosed();
        }

        public void Update()
        {
            if (!_isOpen) return;
            if (Time.unscaledTime >= _nextLiveRefresh)
            {
                _nextLiveRefresh = Time.unscaledTime + 0.5f;
                if (_activeTab == 0) _inspector.Refresh();
                UpdateModeBanner();
                if (_statusText != null) _statusText.text = _mod.CurrentStatus;
            }
        }

        public void RefreshLocalization()
        {
            if (_titleText != null) _titleText.text = Loc.T("梦境契约 · 联机护航与公平审计", "DreamPact · Co-op Guard & Fair-Play");
            if (_tabLabels != null)
            {
                _tabLabels[0].text = Loc.T("小队核验", "Squad");
                _tabLabels[1].text = Loc.T("防抢与锁装", "Protection");
                _tabLabels[2].text = Loc.T("战术护航", "Escort");
                _tabLabels[3].text = Loc.T("公平策略", "Anti-Cheat");
                _tabLabels[4].text = Loc.T("界面与设置", "Settings");
            }
            _inspector.RefreshLocalization();
            RefreshAll();
        }

        public void Dispose()
        {
            UnregisterBackHandler();
            if (_canvas != null)
            {
                UObject.Destroy(_canvas.gameObject);
                _canvas = null;
            }
            _backdrop = null;
        }

        private void BuildHeader(Transform root)
        {
            Image header = PactUiPrimitives.CreatePanel(root, "Header", PactTheme.SurfaceCard);
            RectTransform rt = header.rectTransform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(12f, -62f);
            rt.offsetMax = new Vector2(-12f, -10f);

            _titleText = PactUiPrimitives.CreateText(header.transform, "Title",
                Loc.T("梦境契约 · 联机护航与公平审计", "DreamPact · Co-op Guard & Fair-Play"),
                18f, PactTheme.Text, TextAlignmentOptions.MidlineLeft);
            _titleText.rectTransform.anchorMin = new Vector2(0f, 0f);
            _titleText.rectTransform.anchorMax = new Vector2(0.46f, 1f);
            _titleText.rectTransform.offsetMin = new Vector2(14f, 0f);
            _titleText.rectTransform.offsetMax = Vector2.zero;

            // Live isAlteringGameplay status pill
            _modeBadgeBg = PactUiPrimitives.CreatePanel(header.transform, "ModeBadge", new Color(0.10f, 0.30f, 0.42f, 1f));
            RectTransform mbRt = _modeBadgeBg.rectTransform;
            mbRt.anchorMin = new Vector2(0.46f, 0.16f);
            mbRt.anchorMax = new Vector2(0.67f, 0.84f);
            mbRt.offsetMin = Vector2.zero;
            mbRt.offsetMax = Vector2.zero;
            _modeBadgeText = PactUiPrimitives.CreateText(_modeBadgeBg.transform, "Text", "", 11.5f, PactTheme.Text, TextAlignmentOptions.Center);
            PactUiPrimitives.Stretch(_modeBadgeText.rectTransform, 4f, 0f, 4f, 0f);

            // 1-click Pure Client Cross-Play Mode switch button
            Button modeBtn = PactUiPrimitives.CreateButton(header.transform, "ModeSwitchBtn", "", PactTheme.SurfaceSelected, 12f, OnToggleCrossPlayMode, out _modeSwitchBtnText);
            RectTransform swRt = modeBtn.GetComponent<RectTransform>();
            swRt.anchorMin = new Vector2(0.68f, 0.14f);
            swRt.anchorMax = new Vector2(0.92f, 0.86f);
            swRt.offsetMin = Vector2.zero;
            swRt.offsetMax = Vector2.zero;

            // Close button
            TextMeshProUGUI closeLbl;
            Button closeBtn = PactUiPrimitives.CreateButton(header.transform, "CloseBtn", "X", PactTheme.SurfaceRaised, 14f, Close, out closeLbl);
            RectTransform clRt = closeBtn.GetComponent<RectTransform>();
            clRt.anchorMin = new Vector2(0.93f, 0.16f);
            clRt.anchorMax = new Vector2(0.99f, 0.84f);
            clRt.offsetMin = Vector2.zero;
            clRt.offsetMax = Vector2.zero;
        }

        private void BuildTabBar(Transform root)
        {
            GameObject bar = new GameObject("TabBar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            bar.transform.SetParent(root, false);
            RectTransform rt = (RectTransform)bar.transform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(12f, -104f);
            rt.offsetMax = new Vector2(-12f, -68f);

            HorizontalLayoutGroup hlg = bar.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;

            _tabButtons = new Button[5];
            _tabLabels = new TextMeshProUGUI[5];
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                TextMeshProUGUI lbl;
                _tabButtons[i] = PactUiPrimitives.CreateButton(bar.transform, "Tab_" + i, "", PactTheme.SurfaceRaised, 14f, delegate
                {
                    _activeTab = idx;
                    RefreshAll();
                }, out lbl);
                _tabLabels[i] = lbl;
            }
            _tabLabels[0].text = Loc.T("小队核验", "Squad");
            _tabLabels[1].text = Loc.T("防抢与锁装", "Protection");
            _tabLabels[2].text = Loc.T("战术护航", "Escort");
            _tabLabels[3].text = Loc.T("公平策略", "Anti-Cheat");
            _tabLabels[4].text = Loc.T("界面与设置", "Settings");
        }

        private void BuildBodyTabs(Transform root)
        {
            _tabPanels = new GameObject[5];
            for (int i = 0; i < 5; i++)
            {
                GameObject p = new GameObject("TabPanel_" + i, typeof(RectTransform));
                p.transform.SetParent(root, false);
                RectTransform rt = (RectTransform)p.transform;
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.offsetMin = new Vector2(12f, 44f);
                rt.offsetMax = new Vector2(-12f, -112f);
                _tabPanels[i] = p;
            }

            // Tab 0: Squad Inspector
            _inspector.Build(_tabPanels[0].transform);

            // Tab 1: Protection (Anti-Yoink, Equipment Lock, Shift-Swap, Quick Dismantle)
            Transform t1 = CreateSettingsColumn(_tabPanels[1].transform);
            AddToggleRow(t1,
                delegate { return Loc.T("房主防抢保护（Anti-Yoink，兼容原版私密掉落设置）", "Host Anti-Yoink (cooperates with vanilla drop privacy)"); },
                delegate { return _mod.Config.Data.AntiYoinkEnabled; },
                delegate(bool v) { _mod.Config.Data.AntiYoinkEnabled = v; if (v) _mod.Config.Data.PureClientCrossPlayMode = false; ApplyConfigChanged(); });
            AddCycleRow(t1,
                delegate { return Loc.T("防抢锁定模式", "Anti-Yoink Mode"); },
                delegate { return _mod.Config.Data.AntiYoinkMode == AntiYoinkMode.TimedLock ? Loc.T("限时锁定 (自动公开)", "Timed Lock") : Loc.T("私密直到标记 (Ping)", "Private Until Ping"); },
                delegate
                {
                    _mod.Config.Data.AntiYoinkMode = _mod.Config.Data.AntiYoinkMode == AntiYoinkMode.TimedLock ? AntiYoinkMode.PrivateUntilPing : AntiYoinkMode.TimedLock;
                    ApplyConfigChanged();
                });
            AddStepIntRow(t1,
                delegate { return Loc.T("限时防抢保护时长（秒）", "Anti-Yoink Timed Lock (seconds)"); },
                delegate { return _mod.Config.Data.AntiYoinkLockSeconds; },
                delegate(int v) { _mod.Config.Data.AntiYoinkLockSeconds = v; ApplyConfigChanged(); },
                5, 60, 5);
            AddStepIntRow(t1,
                delegate { return Loc.T("公开后防误拆缓冲期（秒）", "Post-Share Dismantle Grace (seconds)"); },
                delegate { return _mod.Config.Data.AntiYoinkPostShareDismantleGraceSeconds; },
                delegate(int v) { _mod.Config.Data.AntiYoinkPostShareDismantleGraceSeconds = v; ApplyConfigChanged(); },
                0, 10, 1);
            AddToggleRow(t1,
                delegate { return Loc.T("个人装备锁定（纯客机安全，Alt+右键锁/解锁）", "Personal Equipment Lock (Pure Client, LAlt+RightClick)"); },
                delegate { return _mod.Config.Data.EquipmentLockEnabled; },
                delegate(bool v) { _mod.Config.Data.EquipmentLockEnabled = v; ApplyConfigChanged(); });
            AddToggleRow(t1,
                delegate { return Loc.T("锁定同时阻止风险祭坛（噩梦之口/分解祭坛）", "Lock Also Blocks Destructive Shrines (Maw/Disintegration)"); },
                delegate { return _mod.Config.Data.LockBlocksDestructiveShrines; },
                delegate(bool v) { _mod.Config.Data.LockBlocksDestructiveShrines = v; ApplyConfigChanged(); });
            AddToggleRow(t1,
                delegate { return Loc.T("Shift+拖拽 联动交换记忆与挂载精粹（兼容原版房主）", "LShift+Drag Swap Memory + Attached Essences (Vanilla Host Safe)"); },
                delegate { return _mod.Config.Data.ShiftDragSwapEnabled; },
                delegate(bool v) { _mod.Config.Data.ShiftDragSwapEnabled = v; ApplyConfigChanged(); });
            AddToggleRow(t1,
                delegate { return Loc.T("背包内长按快速拆解（仅单人/房主/模组房主，按 Delete）", "In-Inventory Quick Dismantle (Solo/Host/Modded-Host Only, Hold Delete)"); },
                delegate { return _mod.Config.Data.InInventoryDismantleHostEnabled; },
                delegate(bool v) { _mod.Config.Data.InInventoryDismantleHostEnabled = v; if (v) _mod.Config.Data.PureClientCrossPlayMode = false; ApplyConfigChanged(); });

            // Tab 2: Escort (Jonas, Rift Readiness, Boss Ready Check, Lobby QoL)
            Transform t2 = CreateSettingsColumn(_tabPanels[2].transform);
            AddCycleRow(t2,
                delegate { return Loc.T("商人乔纳斯防误伤保护（房主）", "Jonas Shopkeeper Anti-Grief (Host)"); },
                delegate
                {
                    JonasGuardMode m = _mod.Config.Data.JonasGuardMode;
                    if (m == JonasGuardMode.Off) return Loc.T("关闭", "Off");
                    if (m == JonasGuardMode.WarnAndGrace) return Loc.T("告警 + 3秒防误触护盾", "Warn & 3s Grace");
                    if (m == JonasGuardMode.ChatVoteUnlock) return Loc.T("聊天 !jonas 投票解锁", "Chat !jonas Vote");
                    return Loc.T("严格无敌保护", "Strict Invulnerable");
                },
                delegate
                {
                    _mod.Config.Data.JonasGuardMode = (JonasGuardMode)(((int)_mod.Config.Data.JonasGuardMode + 1) % 4);
                    if (_mod.Config.Data.JonasGuardMode != JonasGuardMode.Off) _mod.Config.Data.PureClientCrossPlayMode = false;
                    ApplyConfigChanged();
                });
            AddCycleRow(t2,
                delegate { return Loc.T("裂隙离房就绪提醒（未领混沌/未用井/商店/传说）", "Rift Readiness Check (Chaos/Well/Shop/Legendary)"); },
                delegate
                {
                    RiftReadinessMode m = _mod.Config.Data.RiftReadinessMode;
                    if (m == RiftReadinessMode.Off) return Loc.T("关闭", "Off");
                    if (m == RiftReadinessMode.Advisory) return Loc.T("仅聊天提醒（不拦截）", "Advisory Notice");
                    return Loc.T("软拦截（8秒内二次交互强行出发）", "Soft-Gate (Double-Click)");
                },
                delegate
                {
                    _mod.Config.Data.RiftReadinessMode = (RiftReadinessMode)(((int)_mod.Config.Data.RiftReadinessMode + 1) % 3);
                    if (_mod.Config.Data.RiftReadinessMode == RiftReadinessMode.SoftGate) _mod.Config.Data.PureClientCrossPlayMode = false;
                    ApplyConfigChanged();
                });
            AddToggleRow(t2,
                delegate { return Loc.T("首领战前全队准备确认（零客机Mod聊天 1/0 投票）", "Boss Pre-Fight Ready Check (Zero-Client-Mod Chat 1/0 Vote)"); },
                delegate { return _mod.Config.Data.BossReadyCheckEnabled; },
                delegate(bool v) { _mod.Config.Data.BossReadyCheckEnabled = v; if (v) _mod.Config.Data.PureClientCrossPlayMode = false; ApplyConfigChanged(); });
            AddStepIntRow(t2,
                delegate { return Loc.T("首领准备确认超时（秒）", "Boss Ready Check Timeout (seconds)"); },
                delegate { return _mod.Config.Data.BossReadyCheckTimeoutSeconds; },
                delegate(int v) { _mod.Config.Data.BossReadyCheckTimeoutSeconds = v; ApplyConfigChanged(); },
                10, 30, 5);
            AddStepIntRow(t2,
                delegate { return Loc.T("自定义房主人数上限（2P / 3P / 4P）", "Host Custom Max Players Cap (2P / 3P / 4P)"); },
                delegate { return _mod.Config.Data.CustomMaxPlayers; },
                delegate(int v) { _mod.Config.Data.CustomMaxPlayers = v; if (v != 4) _mod.Config.Data.PureClientCrossPlayMode = false; ApplyConfigChanged(); },
                2, 4, 1);
            AddToggleRow(t2,
                delegate { return Loc.T("修正大厅已进行时长显示（修复续档显示 2m Bug）", "Fix Lobby Elapsed Time Display (Continue-Save Bug)"); },
                delegate { return _mod.Config.Data.FixLobbyElapsedTime; },
                delegate(bool v) { _mod.Config.Data.FixLobbyElapsedTime = v; ApplyConfigChanged(); });

            // Tab 3: Anti-Cheat Policy
            Transform t3 = CreateSettingsColumn(_tabPanels[3].transform);
            AddToggleRow(t3,
                delegate { return Loc.T("启用多层零误报公平性审计引擎", "Enable Zero-FP Multi-Layer Fair-Play Audit Engine"); },
                delegate { return _mod.Config.Data.AntiCheatEnabled; },
                delegate(bool v) { _mod.Config.Data.AntiCheatEnabled = v; ApplyConfigChanged(); });
            AddCycleRow(t3,
                delegate { return Loc.T("房主响应策略（客机自动保持只读审计模式）", "Host Enforcement Policy (Guests Always Read-Only Audit)"); },
                delegate
                {
                    AntiCheatPolicy p = _mod.Config.Data.HostAntiCheatPolicy;
                    if (p == AntiCheatPolicy.MonitorAndAlert) return Loc.T("监控告警（默认·零干扰）", "Monitor & Alert (Default)");
                    if (p == AntiCheatPolicy.ChatBroadcast) return Loc.T("聊天通报 + 徽章", "Chat Broadcast & Badge");
                    if (p == AntiCheatPolicy.SanitizeAndClamp) return Loc.T("自动修正与拦截 (T1)", "Sanitize & Clamp (T1)");
                    return Loc.T("确认后自动移出 (仅T1)", "Auto-Kick (Tier-1 Only)");
                },
                delegate
                {
                    _mod.Config.Data.HostAntiCheatPolicy = (AntiCheatPolicy)(((int)_mod.Config.Data.HostAntiCheatPolicy + 1) % 4);
                    if (_mod.Config.Data.HostAntiCheatPolicy >= AntiCheatPolicy.SanitizeAndClamp) _mod.Config.Data.PureClientCrossPlayMode = false;
                    ApplyConfigChanged();
                });
            AddStepIntRow(t3,
                delegate { return Loc.T("自动移出所需 T1 确凿违规次数", "Tier-1 Confirmed Strikes Before Auto-Kick"); },
                delegate { return _mod.Config.Data.AutoKickTier1Strikes; },
                delegate(int v) { _mod.Config.Data.AutoKickTier1Strikes = v; ApplyConfigChanged(); },
                1, 5, 1);
            AddToggleRow(t3,
                delegate { return Loc.T("客机检测未标注 [MOD] 的伪装篡改房间", "Detect Un-Badged Stealth-Modded Lobbies (Guest)"); },
                delegate { return _mod.Config.Data.DetectStealthModdedLobbies; },
                delegate(bool v) { _mod.Config.Data.DetectStealthModdedLobbies = v; ApplyConfigChanged(); });

            // Tab 4: Settings & Diagnostics
            Transform t4 = CreateSettingsColumn(_tabPanels[4].transform);
            AddToggleRow(t4,
                delegate { return Loc.T("显示左上角精简小队状态与公平徽章 HUD", "Show Top-Left Compact Squad Status & Integrity HUD"); },
                delegate { return _mod.Config.Data.SquadHudEnabled; },
                delegate(bool v) { _mod.Config.Data.SquadHudEnabled = v; ApplyConfigChanged(); });
            AddToggleRow(t4,
                delegate { return Loc.T("小队 HUD 包含自己", "Include Self Row in Squad HUD"); },
                delegate { return _mod.Config.Data.SquadHudShowSelf; },
                delegate(bool v) { _mod.Config.Data.SquadHudShowSelf = v; ApplyConfigChanged(); });
            AddToggleRow(t4,
                delegate { return Loc.T("锁定小队 HUD 位置（鼠标穿透）", "Lock Squad HUD Position (Click-Through)"); },
                delegate { return _mod.Config.Data.SquadHudLocked; },
                delegate(bool v) { _mod.Config.Data.SquadHudLocked = v; ApplyConfigChanged(); });
            AddToggleRow(t4,
                delegate { return Loc.T("脱战时小队 HUD 自动淡化", "Fade Squad HUD Out of Combat"); },
                delegate { return _mod.Config.Data.SquadHudFadeOutOfCombat; },
                delegate(bool v) { _mod.Config.Data.SquadHudFadeOutOfCombat = v; ApplyConfigChanged(); });
            AddCycleRow(t4,
                delegate { return Loc.T("界面语言（支持全部 13 种官方语言）", "UI Language (13 Official Languages)"); },
                delegate { return Loc.LanguageDisplayName(_mod.Config.Data.LanguageOverride); },
                delegate
                {
                    _mod.Config.Data.LanguageOverride = Loc.NextLanguageOverride(_mod.Config.Data.LanguageOverride);
                    _mod.Config.Save();
                    _mod.RefreshAllLocalization();
                });

            // Capability health summary line
            TextMeshProUGUI healthText = PactUiPrimitives.CreateText(t4, "CapHealth", "", 12f, PactTheme.TextMuted, TextAlignmentOptions.MidlineLeft);
            healthText.gameObject.AddComponent<LayoutElement>().preferredHeight = 44f;
            _refreshCallbacks.Add(delegate
            {
                healthText.text = BuildCapabilityHealthText();
            });
        }

        private void BuildStatusFooter(Transform root)
        {
            Image foot = PactUiPrimitives.CreatePanel(root, "Footer", PactTheme.SurfaceCard);
            RectTransform rt = foot.rectTransform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.offsetMin = new Vector2(12f, 8f);
            rt.offsetMax = new Vector2(-12f, 38f);

            _statusText = PactUiPrimitives.CreateText(foot.transform, "Status", "", 12.5f, PactTheme.TextMuted, TextAlignmentOptions.MidlineLeft);
            PactUiPrimitives.Stretch(_statusText.rectTransform, 10f, 0f, 10f, 0f);
        }

        private void OnToggleCrossPlayMode()
        {
            if (_mod.Config.Data.PureClientCrossPlayMode)
            {
                _mod.Config.Data.ApplyHostCoopGuardianPreset();
                _mod.SetStatus(Loc.T("已切换至【房主联机护航模式】（防抢/乔纳斯/就绪已启用）。", "Switched to Host Co-op Guardian Mode (Anti-Yoink / Jonas / Ready active)."));
            }
            else
            {
                _mod.Config.Data.ApplyPureClientCrossPlayPreset();
                _mod.SetStatus(Loc.T("已切换至【跨平台纯客机模式】（isAlteringGameplay = false，无 [MOD] 标记）。", "Switched to Cross-Play Pure Client Mode (isAlteringGameplay = false, zero [MOD] tag)."));
            }
            ApplyConfigChanged();
        }

        private void ApplyConfigChanged()
        {
            _mod.Config.Save();
            _mod.RefreshGameplayAlteringFlag();
            RefreshAll();
        }

        private void RefreshAll()
        {
            if (_tabPanels == null) return;
            for (int i = 0; i < _tabPanels.Length; i++)
            {
                _tabPanels[i].SetActive(i == _activeTab);
                Image img = _tabButtons[i].GetComponent<Image>();
                if (img != null) img.color = i == _activeTab ? PactTheme.SurfaceSelected : PactTheme.SurfaceRaised;
            }
            UpdateModeBanner();
            for (int i = 0; i < _refreshCallbacks.Count; i++) _refreshCallbacks[i]();
            if (_activeTab == 0) _inspector.Refresh();
            if (_statusText != null) _statusText.text = _mod.CurrentStatus;
        }

        private void UpdateModeBanner()
        {
            if (_modeBadgeText == null || _modeSwitchBtnText == null) return;
            bool alters = _mod.Config.IsAlteringGameplay;
            if (!alters)
            {
                _modeBadgeBg.color = new Color(0.08f, 0.32f, 0.22f, 1f);
                _modeBadgeText.color = PactTheme.Emerald;
                _modeBadgeText.text = Loc.T("跨平台安全 · 纯客机", "Cross-Play Safe (Pure)");
                _modeSwitchBtnText.text = Loc.T("切至房主护航模式", "Enable Host Guardian");
            }
            else
            {
                _modeBadgeBg.color = new Color(0.10f, 0.26f, 0.40f, 1f);
                _modeBadgeText.color = PactTheme.Sky;
                _modeBadgeText.text = Loc.T("房主护航 · [MOD]房", "Host Guardian ([MOD])");
                _modeSwitchBtnText.text = Loc.T("一键切跨平台纯客机", "Cross-Play Pure Mode");
            }
        }

        private Transform CreateSettingsColumn(Transform parent)
        {
            Image card = PactUiPrimitives.CreatePanel(parent, "SettingsCard", PactTheme.SurfaceCard);
            PactUiPrimitives.Stretch(card.rectTransform, 0f, 0f, 0f, 0f);
            VerticalLayoutGroup vlg = card.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(14, 14, 12, 12);
            vlg.spacing = 8f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            return card.transform;
        }

        private void AddToggleRow(Transform parent, Func<string> labelProvider, Func<bool> getter, Action<bool> setter)
        {
            GameObject row = CreateRowContainer(parent);
            TextMeshProUGUI lbl = PactUiPrimitives.CreateText(row.transform, "Lbl", "", 13.5f, PactTheme.Text, TextAlignmentOptions.MidlineLeft);
            lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            TextMeshProUGUI btnText;
            Button btn = PactUiPrimitives.CreateButton(row.transform, "Toggle", "", PactTheme.SurfaceRaised, 13f, delegate
            {
                setter(!getter());
            }, out btnText);
            btn.gameObject.AddComponent<LayoutElement>().preferredWidth = 140f;

            _refreshCallbacks.Add(delegate
            {
                lbl.text = labelProvider();
                bool on = getter();
                btnText.text = on ? Loc.T("已开启", "ON") : Loc.T("已关闭", "OFF");
                Image img = btn.GetComponent<Image>();
                if (img != null) img.color = on ? new Color(0.12f, 0.44f, 0.30f, 1f) : PactTheme.SurfaceRaised;
            });
        }

        private void AddCycleRow(Transform parent, Func<string> labelProvider, Func<string> valueProvider, Action onNext)
        {
            GameObject row = CreateRowContainer(parent);
            TextMeshProUGUI lbl = PactUiPrimitives.CreateText(row.transform, "Lbl", "", 13.5f, PactTheme.Text, TextAlignmentOptions.MidlineLeft);
            lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            TextMeshProUGUI btnText;
            Button btn = PactUiPrimitives.CreateButton(row.transform, "Cycle", "", PactTheme.SurfaceSelected, 13f, onNext, out btnText);
            btn.gameObject.AddComponent<LayoutElement>().preferredWidth = 230f;

            _refreshCallbacks.Add(delegate
            {
                lbl.text = labelProvider();
                btnText.text = valueProvider();
            });
        }

        private void AddStepIntRow(Transform parent, Func<string> labelProvider, Func<int> getter, Action<int> setter, int min, int max, int step)
        {
            GameObject row = CreateRowContainer(parent);
            TextMeshProUGUI lbl = PactUiPrimitives.CreateText(row.transform, "Lbl", "", 13.5f, PactTheme.Text, TextAlignmentOptions.MidlineLeft);
            lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            TextMeshProUGUI minusTxt, valTxt, plusTxt;
            Button minus = PactUiPrimitives.CreateButton(row.transform, "Minus", "-", PactTheme.SurfaceRaised, 15f, delegate
            {
                int next = getter() - step;
                if (next < min) next = min;
                setter(next);
            }, out minusTxt);
            minus.gameObject.AddComponent<LayoutElement>().preferredWidth = 36f;

            valTxt = PactUiPrimitives.CreateText(row.transform, "Val", "", 14f, PactTheme.Accent, TextAlignmentOptions.Center);
            valTxt.gameObject.AddComponent<LayoutElement>().preferredWidth = 64f;

            Button plus = PactUiPrimitives.CreateButton(row.transform, "Plus", "+", PactTheme.SurfaceRaised, 15f, delegate
            {
                int next = getter() + step;
                if (next > max) next = max;
                setter(next);
            }, out plusTxt);
            plus.gameObject.AddComponent<LayoutElement>().preferredWidth = 36f;

            _refreshCallbacks.Add(delegate
            {
                lbl.text = labelProvider();
                valTxt.text = getter().ToString(CultureInfo.InvariantCulture);
            });
        }

        private static GameObject CreateRowContainer(Transform parent)
        {
            GameObject row = new GameObject("Row", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            row.GetComponent<LayoutElement>().preferredHeight = 36f;
            HorizontalLayoutGroup hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;
            return row;
        }

        private string BuildCapabilityHealthText()
        {
            if (_mod.Patches == null) return string.Empty;
            IList<CapabilityStatus> caps = _mod.Patches.Capabilities;
            StringBuilder sb = new StringBuilder();
            sb.Append(Loc.T("模块补丁健康状态：", "Patch Health: "));
            for (int i = 0; i < caps.Count; i++)
            {
                if (i > 0) sb.Append(" | ");
                sb.Append(caps[i].Key).Append(caps[i].IsHealthy ? " OK" : " DEGRADED");
            }
            return sb.ToString();
        }

        private void RegisterBackHandler()
        {
            UnregisterBackHandler();
            try
            {
                GlobalUIManager ui = ManagerBase<GlobalUIManager>.softInstance;
                if (ui != null)
                {
                    _backHandler = ui.AddBackHandler(_mod, 3210, delegate
                    {
                        if (!_isOpen) return false;
                        Close();
                        return true;
                    });
                }
            }
            catch
            {
            }
        }

        private void UnregisterBackHandler()
        {
            if (_backHandler != null)
            {
                try { _backHandler.Remove(); }
                catch { }
                _backHandler = null;
            }
        }
    }
}
