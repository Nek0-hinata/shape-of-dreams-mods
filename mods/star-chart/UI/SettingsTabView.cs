using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsStarChart.Core;

namespace ShapeOfDreamsStarChart.UI
{
    /// <summary>
    /// Tab 6: Rebindable Hotkeys (with sibling-mod collision warning), 13-language selector,
    /// overlay visibility/boss-hide toggles, export/import defaults, and health diagnostics.
    /// </summary>
    internal sealed class SettingsTabView : IStarChartTabView
    {
        private readonly ShapeOfDreamsStarChart _mod;
        private readonly List<Action> _labelUpdaters = new List<Action>();
        private RectTransform _root;
        private RectTransform _content;

        private Button _hubKeyBtn;
        private Button _langBtn;
        private Button _reloadLocBtn;
        private Button _cardFmtBtn;
        private Button _expCosBtn;
        private Button _impCosBtn;
        private Button _postRunPillBtn;
        private Button _toastBtn;
        private Button _bossHideBtn;
        private Button _lobbyLauncherBtn;
        private TextMeshProUGUI _hotkeyWarnText;
        private TextMeshProUGUI _diagText;

        private bool _capturingHubKey;
        private int _lastHotkeyCancelFrame = -1;

        public RectTransform Root { get { return _root; } }
        public bool IsCapturingHotkey { get { return _capturingHubKey; } }
        public int LastHotkeyCancelFrame { get { return _lastHotkeyCancelFrame; } }

        public bool CancelHotkeyCapture()
        {
            if (!_capturingHubKey) return false;
            _capturingHubKey = false;
            _lastHotkeyCancelFrame = Time.frameCount;
            Refresh();
            return true;
        }

        public SettingsTabView(ShapeOfDreamsStarChart mod, Transform parent)
        {
            _mod = mod;
            Build(parent);
        }

        private void Build(Transform parent)
        {
            _root = UiPrimitives.CreateRect("SettingsTab", parent);
            UiPrimitives.StretchFill(_root, 0f, 0f, 0f, 0f);

            Image panel = UiPrimitives.CreatePanel("SettingsPanel", _root, UiTheme.PanelBg, UiTheme.BorderSubtle, false);
            UiPrimitives.StretchFill(panel.rectTransform, 0f, 0f, 0f, 0f);

            ScrollRect scroll = UiPrimitives.CreateVerticalScrollView("SettingsScroll", panel.transform, 8f, out _content);
            UiPrimitives.StretchFill((RectTransform)scroll.transform, 10f, 10f, 10f, 10f);

            _hubKeyBtn = AddSettingRow(delegate { return Loc.T("主界面快捷键（按 Shift+同键 切换局内追踪）", "Hub Toggle Hotkey (Shift+Key toggles mid-run tracker)"); }, delegate
            {
                _capturingHubKey = true;
                Refresh();
            });

            _hotkeyWarnText = UiPrimitives.CreateText("HotkeyWarn", _content, string.Empty, 12.5f, UiTheme.Amber, TextAlignmentOptions.MidlineLeft, false);
            _hotkeyWarnText.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

            _langBtn = AddSettingRow(delegate { return Loc.T("界面语言（支持 13 种官方语言与外部覆写）", "UI Language (13 official languages + external override)"); }, delegate
            {
                _mod.Config.LanguageOverride = Loc.NextLanguageOverride(_mod.Config.LanguageOverride);
                _mod.SaveConfig();
                _mod.RefreshAllLocalization();
            });

            _reloadLocBtn = AddSettingRow(delegate { return Loc.T("热重载外置本地化覆写文件", "Hot-Reload External Localization Overrides"); }, delegate
            {
                _mod.ReloadLocalizationOverrides();
                Refresh();
            });

            _cardFmtBtn = AddSettingRow(delegate { return Loc.T("默认图文构筑卡格式", "Default Build Card Export Format"); }, delegate
            {
                int next = ((int)_mod.Config.DefaultCardFormat + 1) % 3;
                _mod.Config.DefaultCardFormat = (BuildCardFormat)next;
                _mod.SaveConfig();
                Refresh();
            });

            _expCosBtn = AddSettingRow(delegate { return Loc.T("导出构筑代码时附带外观与饰品", "Include Skin & Accessories when Exporting SC1-L"); }, delegate
            {
                _mod.Config.IncludeCosmeticsOnExport = !_mod.Config.IncludeCosmeticsOnExport;
                _mod.SaveConfig();
                Refresh();
            });

            _impCosBtn = AddSettingRow(delegate { return Loc.T("导入他人代码时默认勾选外观（建议关闭）", "Auto-Select Cosmetics on Import (Recommended OFF)"); }, delegate
            {
                _mod.Config.IncludeCosmeticsOnImport = !_mod.Config.IncludeCosmeticsOnImport;
                _mod.SaveConfig();
                Refresh();
            });

            _postRunPillBtn = AddSettingRow(delegate { return Loc.T("结算界面显示一键复制单局码按钮", "Show Copy SC1-R / Card Pill on Post-Run Result Screen"); }, delegate
            {
                _mod.Config.ShowPostRunCopyPill = !_mod.Config.ShowPostRunCopyPill;
                _mod.SaveConfig();
                Refresh();
            });

            _lobbyLauncherBtn = AddSettingRow(delegate { return Loc.T("大厅右上角显示星轨快捷入口", "Show Floating StarChart Launcher Pill in Lobby"); }, delegate
            {
                _mod.Config.ShowLobbyLauncher = !_mod.Config.ShowLobbyLauncher;
                _mod.SaveConfig();
                Refresh();
            });

            _toastBtn = AddSettingRow(delegate { return Loc.T("图鉴新发现与置顶目标进度弹窗提醒", "Show Compendium Discovery & Goal Progress Toasts"); }, delegate
            {
                _mod.Config.ShowDiscoveryToasts = !_mod.Config.ShowDiscoveryToasts;
                _mod.SaveConfig();
                Refresh();
            });

            _bossHideBtn = AddSettingRow(delegate { return Loc.T("Boss 战期间自动隐藏局内追踪面板", "Auto-Hide Mid-Run Tracker Overlay During Boss Fights"); }, delegate
            {
                _mod.Config.OverlayHideInBossCombat = !_mod.Config.OverlayHideInBossCombat;
                _mod.SaveConfig();
                Refresh();
            });

            _diagText = UiPrimitives.CreateText("DiagText", _content, string.Empty, 12.5f, UiTheme.TextMuted, TextAlignmentOptions.TopLeft, false);
            _diagText.overflowMode = TextOverflowModes.Overflow;
        }

        private Button AddSettingRow(Func<string> labelProvider, Action onClick)
        {
            Image row = UiPrimitives.CreatePanel("SettingRow", _content, UiTheme.CardBg, UiTheme.BorderSubtle, false);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 44f;

            HorizontalLayoutGroup hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(12, 10, 5, 5);
            hlg.spacing = 10f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            TextMeshProUGUI lbl = UiPrimitives.CreateText("Lbl", row.transform, labelProvider(), 13.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
            lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            _labelUpdaters.Add(delegate { lbl.text = labelProvider(); });

            Button btn = UiPrimitives.CreateButton("Btn", row.transform, string.Empty, 13f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderBright, onClick);
            btn.gameObject.AddComponent<LayoutElement>().preferredWidth = 190f;
            return btn;
        }

        public void OnShow()
        {
            _capturingHubKey = false;
            Refresh();
        }

        public void RefreshLocalization()
        {
            for (int i = 0; i < _labelUpdaters.Count; i++) _labelUpdaters[i]();
            Refresh();
        }

        public void TickCapture()
        {
            if (!_capturingHubKey) return;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                CancelHotkeyCapture();
                return;
            }
            for (int k = (int)KeyCode.F1; k <= (int)KeyCode.F15; k++)
            {
                KeyCode kc = (KeyCode)k;
                if (Input.GetKeyDown(kc))
                {
                    _capturingHubKey = false;
                    _mod.Config.ToggleHubKey = kc;
                    _mod.SaveConfig();
                    Refresh();
                    return;
                }
            }
        }

        public void Refresh()
        {
            ModConfig cfg = _mod.Config;
            if (cfg == null) return;

            UiPrimitives.SetButtonLabel(_hubKeyBtn, _capturingHubKey
                ? Loc.T("请按 F1-F15（Esc取消）", "Press F1-F15 (Esc)")
                : UiPrimitives.ShortKeyName(cfg.ToggleHubKey));

            _hotkeyWarnText.text = BuildHotkeyCollisionWarning(cfg.ToggleHubKey);

            UiPrimitives.SetButtonLabel(_langBtn, Loc.LanguageDisplayName(cfg.LanguageOverride));
            UiPrimitives.SetButtonLabel(_reloadLocBtn, Loc.T("立即重载", "Reload Now"));
            UiPrimitives.SetButtonLabel(_cardFmtBtn, cfg.DefaultCardFormat.ToString());
            SetBoolBtn(_expCosBtn, cfg.IncludeCosmeticsOnExport);
            SetBoolBtn(_impCosBtn, cfg.IncludeCosmeticsOnImport);
            SetBoolBtn(_postRunPillBtn, cfg.ShowPostRunCopyPill);
            SetBoolBtn(_lobbyLauncherBtn, cfg.ShowLobbyLauncher);
            SetBoolBtn(_toastBtn, cfg.ShowDiscoveryToasts);
            SetBoolBtn(_bossHideBtn, cfg.OverlayHideInBossCombat);

            int patchFails = _mod.Patches != null ? _mod.Patches.FailedGroups.Count : 0;
            _diagText.text = string.Format(
                Loc.T("诊断信息：StarChart {0} · 纯客户端 isAlteringGameplay=false · 预设数 {1} · 归档局数 {2} · 降级补丁 {3} · 内嵌词条 {4}",
                      "Diagnostics: StarChart {0} · Pure Client isAlteringGameplay=false · Presets {1} · Archived Runs {2} · Degraded Patches {3} · Loc Keys {4}"),
                ShapeOfDreamsStarChart.VersionText,
                _mod.Presets != null ? _mod.Presets.Count : 0,
                _mod.Archive != null && _mod.Archive.Store != null ? _mod.Archive.Store.Count : 0,
                patchFails,
                Loc.EmbeddedKeyCount);
        }

        private static string BuildHotkeyCollisionWarning(KeyCode k)
        {
            if (k == KeyCode.F5 || k == KeyCode.F8 || k == KeyCode.F9)
            {
                return Loc.T("提示：该键位与《梦痕档案 Dreamtrace》默认快捷键重叠。", "Warning: overlaps with Dreamtrace default hotkey.");
            }
            if (k == KeyCode.F6 || k == KeyCode.F7)
            {
                return Loc.T("提示：该键位与《梦境战策 DreamMeter》默认快捷键重叠。", "Warning: overlaps with DreamMeter default hotkey.");
            }
            if (k == KeyCode.F3 || k == KeyCode.F10)
            {
                return Loc.T("提示：该键位与同系列 Mod（DreamSight F3 / DreamPact F10）默认快捷键重叠。", "Warning: overlaps with sibling mod default hotkey (DreamSight F3 / DreamPact F10).");
            }
            if (k == KeyCode.F11 || k == KeyCode.F12)
            {
                return Loc.T("提示：F11/F12 常被全屏或 Steam 截图占用。", "Warning: F11/F12 are commonly reserved by fullscreen or Steam screenshots.");
            }
            return string.Empty;
        }

        private static void SetBoolBtn(Button btn, bool on)
        {
            UiPrimitives.SetButtonLabel(btn, on ? Loc.T("已开启", "ON") : Loc.T("已关闭", "OFF"));
            UiPrimitives.SetButtonFill(btn, on ? UiTheme.PrimaryFill : UiTheme.SecondaryFill);
        }
    }
}
