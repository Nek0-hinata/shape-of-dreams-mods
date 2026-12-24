using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Tab 4: Settings — Telemetry & Prediction switches, 13-Language Popup Picker,
    /// Hotkeys + F6 confirm guard, HUD click-through / auto-fade / mini-goal / live preview,
    /// DetailWindowFontSize scaling, and position/size resets.
    /// </summary>
    internal sealed class SettingsTabView
    {
        private readonly CombatInsightWindow _host;
        private readonly ShapeOfDreamsSkillControl _mod;
        private readonly Transform _content;
        private readonly List<Action> _refreshBindings = new List<Action>();

        private Button _hkToggleBtn;
        private Button _hkResetBtn;
        private bool _suppress;
        private bool _liveHudPreview;

        public bool LiveHudPreviewEnabled { get { return _liveHudPreview; } }

        public SettingsTabView(CombatInsightWindow host, Transform pageRoot)
        {
            _host = host;
            _mod = host.Mod;
            GameObject scrollGo;
            UiFactory.ScrollView(pageRoot, "SettingsScroll", out scrollGo, out _content);
            UiFactory.SetLayout(scrollGo, -1f, -1f, 1f, 1f);
        }

        public void RebuildControls(int capturingKind)
        {
            UiFactory.ClearChildrenImmediateSafe(_content);
            _refreshBindings.Clear();
            _hkToggleBtn = null;
            _hkResetBtn = null;

            ModConfig cfg = _mod.Config;

            // Top full-width card: Progressive Experience Tier Preset + Independent Tooltip Depth
            GameObject tierCard = MakeCard(_content, Loc.T("体验层级预设 · 递进式提示", "Experience Tier · Progressive Hints"));

            GameObject tierRow = UiFactory.Horizontal("TierRow", tierCard.transform, 8f, new RectOffset(4, 4, 2, 2), TextAnchor.MiddleLeft);
            UiFactory.SetLayout(tierRow, -1f, 30f, 1f, 0f);
            Button tierLiteBtn = UiFactory.Button("TierLite", tierRow.transform, ExperienceTiers.Label(ExperienceTiers.Lite), 12f, -1f, 28f, null);
            Button tierStdBtn = UiFactory.Button("TierStd", tierRow.transform, ExperienceTiers.Label(ExperienceTiers.Standard), 12f, -1f, 28f, null);
            Button tierExpBtn = UiFactory.Button("TierExp", tierRow.transform, ExperienceTiers.Label(ExperienceTiers.Expert), 12f, -1f, 28f, null);

            TextMeshProUGUI tierDesc = UiFactory.Text("TierDesc", tierCard.transform, string.Empty, 11.5f, TextAlignmentOptions.MidlineLeft, UiTheme.TextMuted, false, true);
            UiFactory.SetLayout(tierDesc.gameObject, -1f, -1f, 1f, 0f);

            GameObject tipRow = UiFactory.Horizontal("TooltipDepthRow", tierCard.transform, 6f, new RectOffset(4, 4, 2, 2), TextAnchor.MiddleLeft);
            UiFactory.SetLayout(tipRow, -1f, 28f, 1f, 0f);
            TextMeshProUGUI tipLbl = UiFactory.Text("Lbl", tipRow.transform, Loc.T("悬浮窗提示深度（可单独微调）", "Tooltip detail level (override)"), 12f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            tipLbl.enableAutoSizing = true;
            tipLbl.fontSizeMin = 9.5f;
            tipLbl.fontSizeMax = 12f;
            LayoutElement tipLe = UiFactory.SetLayout(tipLbl.gameObject, 200f, -1f, 0.45f, 0f);
            tipLe.minWidth = 140f;
            Button tipLiteBtn = UiFactory.Button("TipLite", tipRow.transform, Loc.T("L1 精简", "L1 Lite"), 11.5f, -1f, 24f, null);
            Button tipStdBtn = UiFactory.Button("TipStd", tipRow.transform, Loc.T("L2 标准", "L2 Std"), 11.5f, -1f, 24f, null);
            Button tipExpBtn = UiFactory.Button("TipExp", tipRow.transform, Loc.T("L3 详尽", "L3 Full"), 11.5f, -1f, 24f, null);

            Action<string> applyTier = delegate(string t)
            {
                if (_suppress) return;
                cfg.ApplyExperienceTier(t);
                _mod.Ui.NotifyConfigChanged();
                _host.OnExperienceTierChanged();
            };
            tierLiteBtn.onClick.AddListener(delegate { applyTier(ExperienceTiers.Lite); });
            tierStdBtn.onClick.AddListener(delegate { applyTier(ExperienceTiers.Standard); });
            tierExpBtn.onClick.AddListener(delegate { applyTier(ExperienceTiers.Expert); });

            Action<string> setTipDepth = delegate(string lvl)
            {
                if (_suppress) return;
                cfg.TooltipDetailLevel = lvl;
                _mod.Ui.NotifyConfigChanged();
                _host.OnTooltipDetailChanged();
                RefreshControlsFromConfig();
            };
            tipLiteBtn.onClick.AddListener(delegate { setTipDepth(ExperienceTiers.Lite); });
            tipStdBtn.onClick.AddListener(delegate { setTipDepth(ExperienceTiers.Standard); });
            tipExpBtn.onClick.AddListener(delegate { setTipDepth(ExperienceTiers.Expert); });

            _refreshBindings.Add(delegate
            {
                UiFactory.SetButtonSelected(tierLiteBtn, cfg.ExperienceTier == ExperienceTiers.Lite);
                UiFactory.SetButtonSelected(tierStdBtn, cfg.ExperienceTier == ExperienceTiers.Standard);
                UiFactory.SetButtonSelected(tierExpBtn, cfg.ExperienceTier == ExperienceTiers.Expert);
                tierDesc.text = ExperienceTiers.Description(cfg.ExperienceTier);
                UiFactory.SetButtonSelected(tipLiteBtn, cfg.TooltipDetailLevel == ExperienceTiers.Lite);
                UiFactory.SetButtonSelected(tipStdBtn, cfg.TooltipDetailLevel == ExperienceTiers.Standard);
                UiFactory.SetButtonSelected(tipExpBtn, cfg.TooltipDetailLevel == ExperienceTiers.Expert);
            });

            // Core 2-column settings (always visible across all tiers)
            GameObject twoCols = UiFactory.Horizontal("TwoCols", _content, 10f, null, TextAnchor.UpperLeft);
            GameObject colL = UiFactory.Vertical("ColL", twoCols.transform, 6f, null, TextAnchor.UpperLeft);
            UiFactory.SetLayout(colL, -1f, -1f, 0.5f, 0f);
            GameObject colR = UiFactory.Vertical("ColR", twoCols.transform, 6f, null, TextAnchor.UpperLeft);
            UiFactory.SetLayout(colR, -1f, -1f, 0.5f, 0f);

            // Left core card: Granular Hint & Tooltip Switches (free individual toggle + All On / All Off)
            GameObject c1 = MakeCard(colL.transform, Loc.T("提示项自由开关", "Hint & Tooltip Switches"));
            GameObject hintQuickRow = UiFactory.Horizontal("HintQuickRow", c1.transform, 6f, new RectOffset(4, 4, 2, 2), TextAnchor.MiddleLeft);
            UiFactory.SetLayout(hintQuickRow, -1f, 26f, 1f, 0f);
            UiFactory.Button("HintsAllOn", hintQuickRow.transform, Loc.T("全部开启", "All On"), 11f, -1f, 24f, delegate
            {
                cfg.SetAllHintsEnabled(true);
                RefreshControlsFromConfig();
                _mod.Ui.NotifyConfigChanged();
                _mod.SetStatus(Loc.T("已开启全部提示项。", "All hint switches enabled."));
                _host.UpdateStatusText();
            });
            UiFactory.Button("HintsAllOff", hintQuickRow.transform, Loc.T("全部关闭", "All Off"), 11f, -1f, 24f, delegate
            {
                cfg.SetAllHintsEnabled(false);
                RefreshControlsFromConfig();
                _mod.Ui.NotifyConfigChanged();
                _mod.SetStatus(Loc.T("已关闭全部提示项（可按需勾选）。", "All hint switches disabled."));
                _host.UpdateStatusText();
            });
            AddToggle(c1.transform, Loc.T("升级预测：微光之井 / 强化祭坛", "Upgrade preview (Well & shrines)"), delegate { return cfg.ShowUpgradeImpactPreview; }, delegate(bool v) { cfg.ShowUpgradeImpactPreview = v; });
            AddToggle(c1.transform, Loc.T("全身顺位徽章（★ 全身 #1）", "Build-rank badge (★ #1 Best)"), delegate { return cfg.ShowTooltipRankBadge; }, delegate(bool v) { cfg.ShowTooltipRankBadge = v; });
            AddToggle(c1.transform, Loc.T("混沌 / 腐化混沌祭坛 3 选 1 预测", "Chaos & Corrupted Chaos preview"), delegate { return cfg.ShowChaosRewardPreview; }, delegate(bool v) { cfg.ShowChaosRewardPreview = v; });
            AddToggle(c1.transform, Loc.T("拖拽换技能 / 换精粹对比预测", "Drag-to-equip swap comparison"), delegate { return cfg.ShowDragSwapPreview; }, delegate(bool v) { cfg.ShowDragSwapPreview = v; });
            AddToggle(c1.transform, Loc.T("商店 / 选择祭坛精粹最佳槽位", "Shop & shrine essence advice"), delegate { return cfg.ShowGroundGemAdvice; }, delegate(bool v) { cfg.ShowGroundGemAdvice = v; });
            AddToggle(c1.transform, Loc.T("地面掉落精粹脚底快捷提示", "Floor-drop essence interact hint"), delegate { return cfg.ShowFloorDropAdvice; }, delegate(bool v) { cfg.ShowFloorDropAdvice = v; });
            AddToggle(c1.transform, Loc.T("已装备记忆 / 精粹普通悬浮实测", "Equipped item live hover stats"), delegate { return cfg.ShowBuildSynergyPreview; }, delegate(bool v) { cfg.ShowBuildSynergyPreview = v; });
            AddToggle(c1.transform, Loc.T("悬浮窗显示梦尘 / 金币性价比与拆解", "Show dust/gold ROI & dismantle"), delegate { return cfg.ShowTooltipCostRoi; }, delegate(bool v) { cfg.ShowTooltipCostRoi = v; });
            AddToggle(c1.transform, Loc.T("悬浮窗底部显示“按住显示详情”提示", "Show 'Hold Show Details' hint"), delegate { return cfg.ShowTooltipHoldDetailsHint; }, delegate(bool v) { cfg.ShowTooltipHoldDetailsHint = v; });
            AddToggle(c1.transform, Loc.T("工作台构筑诊断雷达横幅", "Build diagnostic radar banner"), delegate { return cfg.ShowBuildDiagnostics; }, delegate(bool v) { cfg.ShowBuildDiagnostics = v; });

            // Right core card: Language, Hotkeys & Core HUD
            GameObject c2 = MakeCard(colR.transform, Loc.T("语言、快捷键与常用 HUD", "Language, Hotkeys & HUD"));

            // 13-Language popup picker row
            GameObject langRow = UiFactory.Horizontal("LangRow", c2.transform, 6f, new RectOffset(4, 4, 2, 2), TextAnchor.MiddleLeft);
            UiFactory.SetLayout(langRow, -1f, 28f, 1f, 0f);
            TextMeshProUGUI lLbl = UiFactory.Text("Lbl", langRow.transform, Loc.T("界面语言", "Language"), 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            LayoutElement lLe = UiFactory.SetLayout(lLbl.gameObject, 100f, -1f, 0.30f, 0f);
            lLe.minWidth = 76f;
            Button langBtn = UiFactory.Button("LangPick", langRow.transform, Loc.LanguageDisplayName(cfg.LanguageOverride) + " »", 11.5f, -1f, 24f, delegate
            {
                _host.OpenLanguagePicker();
            });
            UiFactory.Button("LangReload", langRow.transform, Loc.T("重载语言包", "Reload"), 11f, 88f, 24f, delegate
            {
                _mod.ReloadLocalizationOverrides();
                _host.UpdateStatusText();
            });
            _refreshBindings.Add(delegate { UiFactory.SetButtonText(langBtn, Loc.LanguageDisplayName(cfg.LanguageOverride) + " »"); });

            AddToggle(c2.transform, Loc.T("启用战斗数据收集", "Enable combat telemetry"), delegate { return cfg.EnableCombatInsight; }, delegate(bool v) { cfg.EnableCombatInsight = v; _mod.Ui.NotifyConfigChanged(); });

            // Hotkeys rows (responsive label widths so ru-RU/de-DE capture prompt fits even at 780px width)
            GameObject hk1 = UiFactory.Horizontal("HkToggle", c2.transform, 6f, new RectOffset(4, 4, 2, 2), TextAnchor.MiddleLeft);
            UiFactory.SetLayout(hk1, -1f, 28f, 1f, 0f);
            TextMeshProUGUI h1Lbl = UiFactory.Text("Lbl", hk1.transform, Loc.T("打开工作台按键", "Workbench hotkey"), 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            h1Lbl.enableAutoSizing = true;
            h1Lbl.fontSizeMin = 9.5f;
            h1Lbl.fontSizeMax = 12.5f;
            LayoutElement h1Le = UiFactory.SetLayout(h1Lbl.gameObject, 150f, -1f, 0.45f, 0f);
            h1Le.minWidth = 110f;
            _hkToggleBtn = UiFactory.Button("HkToggleBtn", hk1.transform, cfg.ToggleWindowKey.ToString(), 11.5f, -1f, 24f, delegate
            {
                _host.ToggleHotkeyCapture(1);
            });
            UiFactory.SetLayout(_hkToggleBtn.gameObject, 120f, 24f, 0.55f, 0f);

            GameObject hk2 = UiFactory.Horizontal("HkReset", c2.transform, 6f, new RectOffset(4, 4, 2, 2), TextAnchor.MiddleLeft);
            UiFactory.SetLayout(hk2, -1f, 28f, 1f, 0f);
            TextMeshProUGUI h2Lbl = UiFactory.Text("Lbl", hk2.transform, Loc.T("重置统计按键", "Reset stats hotkey"), 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            h2Lbl.enableAutoSizing = true;
            h2Lbl.fontSizeMin = 9.5f;
            h2Lbl.fontSizeMax = 12.5f;
            LayoutElement h2Le = UiFactory.SetLayout(h2Lbl.gameObject, 150f, -1f, 0.45f, 0f);
            h2Le.minWidth = 110f;
            _hkResetBtn = UiFactory.Button("HkResetBtn", hk2.transform, cfg.ResetStatsKey.ToString(), 11.5f, -1f, 24f, delegate
            {
                _host.ToggleHotkeyCapture(2);
            });
            UiFactory.SetLayout(_hkResetBtn.gameObject, 120f, 24f, 0.55f, 0f);

            AddToggle(c2.transform, Loc.T("重置快捷键二次确认 (防误触)", "Double-press to confirm stats reset"), delegate { return cfg.ConfirmF6Reset; }, delegate(bool v) { cfg.ConfirmF6Reset = v; });
            AddToggle(c2.transform, Loc.T("显示常驻悬浮 HUD", "Show pinned HUD"), delegate { return cfg.ShowPinnedPanel; }, delegate(bool v) { cfg.ShowPinnedPanel = v; _mod.Ui.NotifyConfigChanged(); });
            AddToggle(c2.transform, Loc.T("设置页实时预览 HUD", "Live preview HUD while editing"), delegate { return _liveHudPreview; }, delegate(bool v) { _liveHudPreview = v; _mod.Ui.NotifyConfigChanged(); });
            AddToggle(c2.transform, Loc.T("锁定 HUD 位置（防误拖）", "Lock HUD position"), delegate { return cfg.HudLocked; }, delegate(bool v) { cfg.HudLocked = v; _mod.Ui.NotifyConfigChanged(); });
            AddToggle(c2.transform, Loc.T("脱战自动淡化 HUD", "Fade HUD out of combat"), delegate { return cfg.HudOutOfCombatFade; }, delegate(bool v) { cfg.HudOutOfCombatFade = v; _mod.Ui.NotifyConfigChanged(); });
            AddSlider(c2.transform, Loc.T("工作台字号", "Workbench font size"), 11f, 22f, true, "0", delegate { return cfg.DetailWindowFontSize; }, delegate(float v) { cfg.DetailWindowFontSize = v; _mod.Ui.NotifyConfigChanged(); });
            AddSlider(c2.transform, Loc.T("HUD 不透明度", "HUD opacity"), 0.30f, 0.98f, false, "0.00", delegate { return cfg.PanelOpacity; }, delegate(float v) { cfg.PanelOpacity = v; _mod.Ui.NotifyConfigChanged(); });

            GameObject resetPosRow = UiFactory.Horizontal("ResetPos", c2.transform, 8f, new RectOffset(4, 4, 6, 2), TextAnchor.MiddleLeft);
            UiFactory.SetLayout(resetPosRow, -1f, 28f, 1f, 0f);
            UiFactory.Button("ResetHudPos", resetPosRow.transform, Loc.T("重置 HUD 到右上默认位", "Reset HUD Position"), 11.5f, -1f, 26f, delegate
            {
                cfg.HasHudPosition = false;
                cfg.HudLocked = false;
                _mod.Ui.NotifyConfigChanged();
                RefreshControlsFromConfig();
                _mod.SetStatus(Loc.T("HUD 已恢复默认右上位置。", "HUD position reset."));
                _host.UpdateStatusText();
            });
            UiFactory.Button("ResetWinPos", resetPosRow.transform, Loc.T("重置工作台布局", "Reset Window"), 11.5f, -1f, 26f, delegate
            {
                _host.ResetWindowLayout();
            });

            // Collapsible Advanced Settings toggle bar + symmetrical 2-column advanced drawer
            Button advToggleBtn = UiFactory.Button("AdvToggleBtn", _content, string.Empty, 12f, -1f, 28f, null);
            UiFactory.SetLayout(advToggleBtn.gameObject, -1f, 28f, 1f, 0f);

            GameObject advTwoCols = UiFactory.Horizontal("AdvTwoCols", _content, 10f, null, TextAnchor.UpperLeft);
            GameObject advColL = UiFactory.Vertical("AdvColL", advTwoCols.transform, 6f, null, TextAnchor.UpperLeft);
            UiFactory.SetLayout(advColL, -1f, -1f, 0.5f, 0f);
            GameObject advColR = UiFactory.Vertical("AdvColR", advTwoCols.transform, 6f, null, TextAnchor.UpperLeft);
            UiFactory.SetLayout(advColR, -1f, -1f, 0.5f, 0f);

            // Advanced Left: Telemetry & Debug
            GameObject cAdv1 = MakeCard(advColL.transform, Loc.T("高级遥测与调试", "Advanced Telemetry & Debug"));
            AddToggle(cAdv1.transform, Loc.T("记录处理器归因", "Track processor attributions"), delegate { return cfg.TrackProcessorContributions; }, delegate(bool v) { cfg.TrackProcessorContributions = v; });
            AddToggle(cAdv1.transform, Loc.T("记录公式缩放向量", "Track formula scaling vectors"), delegate { return cfg.TrackFormulaBreakdown; }, delegate(bool v) { cfg.TrackFormulaBreakdown = v; });
            AddToggle(cAdv1.transform, Loc.T("计入 NoTracking 伤害", "Include NoTracking damage"), delegate { return cfg.IncludeNoTrackingDamage; }, delegate(bool v) { cfg.IncludeNoTrackingDamage = v; });
            AddToggle(cAdv1.transform, Loc.T("计入环境伤害", "Include environment damage"), delegate { return cfg.IncludeEnvironmentDamage; }, delegate(bool v) { cfg.IncludeEnvironmentDamage = v; });
            AddToggle(cAdv1.transform, Loc.T("计入友军伤害", "Include friendly damage"), delegate { return cfg.IncludeFriendlyDamage; }, delegate(bool v) { cfg.IncludeFriendlyDamage = v; });
            AddToggle(cAdv1.transform, Loc.T("计入可破坏物伤害", "Include prop damage"), delegate { return cfg.IncludePropDamage; }, delegate(bool v) { cfg.IncludePropDamage = v; });
            AddToggle(cAdv1.transform, Loc.T("多人显示玩家名", "Show player names"), delegate { return cfg.IncludePlayerName; }, delegate(bool v) { cfg.IncludePlayerName = v; });
            AddToggle(cAdv1.transform, Loc.T("显示技术类型名", "Show technical names"), delegate { return cfg.ShowTechnicalSourceNames; }, delegate(bool v) { cfg.ShowTechnicalSourceNames = v; });
            AddSlider(cAdv1.transform, Loc.T("详情最大行数", "Detail max rows"), 10f, 120f, true, "0", delegate { return cfg.DetailRows; }, delegate(float v) { cfg.DetailRows = Mathf.RoundToInt(v); });
            AddSlider(cAdv1.transform, Loc.T("联机同步间隔 (秒)", "Sync interval (s)"), 1f, 5f, false, "0.0", delegate { return cfg.MultiplayerSyncInterval; }, delegate(float v) { cfg.MultiplayerSyncInterval = v; });

            // Advanced Right: HUD Fine Tuning
            GameObject cAdv2 = MakeCard(advColR.transform, Loc.T("高级 HUD 细调", "Advanced HUD Tuning"));
            AddToggle(cAdv2.transform, Loc.T("锁定 HUD 时点击穿透", "Click-through HUD when locked"), delegate { return cfg.HudLockedClickThrough; }, delegate(bool v) { cfg.HudLockedClickThrough = v; _mod.Ui.NotifyConfigChanged(); });
            AddToggle(cAdv2.transform, Loc.T("极简 HUD 固定 #1 升级目标", "Pin #1 upgrade goal on Mini HUD"), delegate { return cfg.PinTopUpgradeOnMiniHud; }, delegate(bool v) { cfg.PinTopUpgradeOnMiniHud = v; _mod.Ui.NotifyConfigChanged(); });

            GameObject modeRow = UiFactory.Horizontal("BarColorRow", cAdv2.transform, 6f, new RectOffset(4, 4, 2, 2), TextAnchor.MiddleLeft);
            UiFactory.SetLayout(modeRow, -1f, 28f, 1f, 0f);
            TextMeshProUGUI mcLbl = UiFactory.Text("Lbl", modeRow.transform, Loc.T("HUD 进度条配色", "HUD Bar Colors"), 12.5f, TextAlignmentOptions.MidlineLeft, UiTheme.Text, false, false);
            mcLbl.enableAutoSizing = true;
            mcLbl.fontSizeMin = 9.5f;
            mcLbl.fontSizeMax = 12.5f;
            LayoutElement mcLe = UiFactory.SetLayout(mcLbl.gameObject, 130f, -1f, 0.40f, 0f);
            mcLe.minWidth = 96f;
            Button cCausal = UiFactory.Button("BarCausal", modeRow.transform, Loc.T("因果构成", "Causal"), 11.5f, -1f, 24f, null);
            Button cType = UiFactory.Button("BarType", modeRow.transform, Loc.T("伤害类型", "Dmg Type"), 11.5f, -1f, 24f, null);
            cCausal.onClick.AddListener(delegate { cfg.HudBarColorMode = HudBarColorModes.Causal; UiFactory.SetButtonSelected(cCausal, true); UiFactory.SetButtonSelected(cType, false); _mod.Ui.NotifyConfigChanged(); });
            cType.onClick.AddListener(delegate { cfg.HudBarColorMode = HudBarColorModes.DamageType; UiFactory.SetButtonSelected(cCausal, false); UiFactory.SetButtonSelected(cType, true); _mod.Ui.NotifyConfigChanged(); });
            _refreshBindings.Add(delegate
            {
                bool isCausal = cfg.HudBarColorMode == HudBarColorModes.Causal;
                UiFactory.SetButtonSelected(cCausal, isCausal);
                UiFactory.SetButtonSelected(cType, !isCausal);
            });

            AddSlider(cAdv2.transform, Loc.T("HUD 宽度", "HUD width"), 340f, 680f, true, "0", delegate { return cfg.PanelWidth; }, delegate(float v) { cfg.PanelWidth = v; _mod.Ui.NotifyConfigChanged(); });
            AddSlider(cAdv2.transform, Loc.T("脱战淡化透明度", "Out-of-combat HUD opacity"), 0.10f, 0.90f, false, "0.00", delegate { return cfg.HudOutOfCombatOpacity; }, delegate(float v) { cfg.HudOutOfCombatOpacity = v; _mod.Ui.NotifyConfigChanged(); });
            AddSlider(cAdv2.transform, Loc.T("HUD 最大行数", "HUD max rows"), 3f, 14f, true, "0", delegate { return cfg.PanelRows; }, delegate(float v) { cfg.PanelRows = Mathf.RoundToInt(v); _mod.Ui.NotifyConfigChanged(); });

            Action syncAdvDrawer = delegate
            {
                bool exp = cfg.ExpandAdvancedSettings;
                advTwoCols.SetActive(exp);
                UiFactory.SetButtonText(advToggleBtn, exp
                    ? Loc.T("▼ 收起高级设置（遥测归因 / 过滤 / HUD 细调）", "▼ Hide Advanced Settings (Telemetry / Filters / HUD)")
                    : Loc.T("▶ 展开高级设置（遥测归因 / 过滤 / HUD 细调）", "▶ Show Advanced Settings (Telemetry / Filters / HUD)"));
                UiFactory.SetButtonSelected(advToggleBtn, exp);
                RectTransform crt = _content as RectTransform;
                if (crt != null) LayoutRebuilder.ForceRebuildLayoutImmediate(crt);
            };
            advToggleBtn.onClick.AddListener(delegate
            {
                if (_suppress) return;
                cfg.ExpandAdvancedSettings = !cfg.ExpandAdvancedSettings;
                syncAdvDrawer();
            });
            _refreshBindings.Add(syncAdvDrawer);

            // Always sync button highlights & advanced drawer state immediately after rebuild.
            RefreshControlsFromConfig();
            RefreshHotkeyButtons(capturingKind);
        }

        public void RefreshControlsFromConfig()
        {
            _suppress = true;
            try
            {
                for (int i = 0; i < _refreshBindings.Count; i++) _refreshBindings[i]();
            }
            finally { _suppress = false; }
        }

        public void RefreshHotkeyButtons(int capturingKind)
        {
            if (_hkToggleBtn != null)
            {
                UiFactory.SetButtonText(_hkToggleBtn, capturingKind == 1
                    ? Loc.T("请按键... (Esc取消)", "Press key... (Esc)")
                    : _mod.Config.ToggleWindowKey.ToString());
                UiFactory.SetButtonSelected(_hkToggleBtn, capturingKind == 1);
            }
            if (_hkResetBtn != null)
            {
                UiFactory.SetButtonText(_hkResetBtn, capturingKind == 2
                    ? Loc.T("请按键... (Esc取消)", "Press key... (Esc)")
                    : _mod.Config.ResetStatsKey.ToString());
                UiFactory.SetButtonSelected(_hkResetBtn, capturingKind == 2);
            }
        }

        private static GameObject MakeCard(Transform parent, string title)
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

        private void AddToggle(Transform parent, string label, Func<bool> getter, Action<bool> setter)
        {
            TextMeshProUGUI lbl;
            Toggle t = UiFactory.ToggleRow(parent, label, 12.5f, getter, delegate(bool v) { if (!_suppress) setter(v); }, out lbl);
            _refreshBindings.Add(delegate { t.isOn = getter(); });
        }

        private void AddSlider(Transform parent, string label, float min, float max, bool whole, string fmt, Func<float> getter, Action<float> setter)
        {
            TextMeshProUGUI lbl, val;
            Slider s = UiFactory.SliderRow(parent, label, min, max, whole, fmt, 12.5f, getter, delegate(float v) { if (!_suppress) setter(v); }, out lbl, out val);
            _refreshBindings.Add(delegate { float cur = getter(); s.value = cur; val.text = cur.ToString(fmt); });
        }
    }
}
