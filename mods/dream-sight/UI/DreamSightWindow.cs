using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsDreamSight.Core;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamSight.UI
{
    /// <summary>
    /// 4-Tab Zero-AssetBundle Settings Workbench modal (sortingOrder = 31000):
    /// Tab 0: Presets & Quick Clarity (3 Presets, Master switches, Colorblind palette, live channel swatch, TransparentEffects compat banner)
    /// Tab 1: VFX Channels & Cursor (Self/Ally/Enemy/XP-Orb sliders, Shake/Flash comfort, Combat Cursor style & size)
    /// Tab 2: Crisis HUD & Audio Coach (Alerts, OSP, Pillars, Live HUD preview, Audio volume + per-cue Test Sound buttons)
    /// Tab 3: FPS Optimizer & Diagnostics (Adaptive target FPS, live FPS/EMA/Tier/Pool readout, Damage Number coalescer, Client Cleanup, Potato options)
    /// </summary>
    internal sealed class DreamSightWindow : IDisposable
    {
        private readonly ShapeOfDreamsDreamSight _mod;
        private readonly GameObject _backdrop;
        private readonly GameObject _panel;
        private readonly Transform _contentHost;
        private readonly TextMeshProUGUI _headerTitle;
        private readonly TextMeshProUGUI _headerSubtitle;
        private readonly TextMeshProUGUI _statusText;
        private readonly Button[] _tabButtons = new Button[4];
        private readonly TextMeshProUGUI[] _tabLabels = new TextMeshProUGUI[4];
        private readonly Image[] _tabBgs = new Image[4];

        private int _activeTab;
        private bool _visible;
        private bool _liveHudPreview;
        private TextMeshProUGUI _diagReadout;
        private float _nextDiagRefresh;
        private bool _disposed;

        public Action<bool> VisibilityChanged;

        public bool IsVisible { get { return _visible; } }
        public bool IsLiveHudPreviewActive { get { return _visible && _liveHudPreview; } }

        public DreamSightWindow(ShapeOfDreamsDreamSight mod, Transform canvasParent)
        {
            _mod = mod;

            _backdrop = new GameObject("DreamSight_Backdrop");
            _backdrop.transform.SetParent(canvasParent, false);
            RectTransform bdRt = _backdrop.AddComponent<RectTransform>();
            bdRt.anchorMin = Vector2.zero;
            bdRt.anchorMax = Vector2.one;
            bdRt.offsetMin = Vector2.zero;
            bdRt.offsetMax = Vector2.zero;
            Image bdImg = _backdrop.AddComponent<Image>();
            bdImg.color = UiTheme.Backdrop;

            _panel = UiPrimitives.CreatePanel(_backdrop.transform, "DreamSight_Window", UiTheme.Surface);
            RectTransform pRt = _panel.GetComponent<RectTransform>();
            pRt.anchorMin = new Vector2(0.5f, 0.5f);
            pRt.anchorMax = new Vector2(0.5f, 0.5f);
            pRt.pivot = new Vector2(0.5f, 0.5f);
            pRt.sizeDelta = new Vector2(920f, 680f);

            // Top glowing accent strip
            GameObject topGlow = new GameObject("TopGlow");
            topGlow.transform.SetParent(_panel.transform, false);
            RectTransform tgRt = topGlow.AddComponent<RectTransform>();
            tgRt.anchorMin = new Vector2(0.05f, 1f);
            tgRt.anchorMax = new Vector2(0.95f, 1f);
            tgRt.pivot = new Vector2(0.5f, 1f);
            tgRt.sizeDelta = new Vector2(0f, 3f);
            Image tgImg = topGlow.AddComponent<Image>();
            tgImg.sprite = UiPrimitives.TopGlowSprite;
            tgImg.raycastTarget = false;

            // Header
            _headerTitle = UiPrimitives.CreateText(_panel.transform, "Title", "", 22f, UiTheme.TextPrimary, TextAlignmentOptions.Left, true);
            _headerTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            _headerTitle.rectTransform.anchorMax = new Vector2(0.75f, 1f);
            _headerTitle.rectTransform.pivot = new Vector2(0f, 1f);
            _headerTitle.rectTransform.anchoredPosition = new Vector2(22f, -14f);
            _headerTitle.rectTransform.sizeDelta = new Vector2(0f, 30f);

            _headerSubtitle = UiPrimitives.CreateText(_panel.transform, "Subtitle", "", 12.5f, UiTheme.AccentCyan, TextAlignmentOptions.Left, false);
            _headerSubtitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            _headerSubtitle.rectTransform.anchorMax = new Vector2(0.78f, 1f);
            _headerSubtitle.rectTransform.pivot = new Vector2(0f, 1f);
            _headerSubtitle.rectTransform.anchoredPosition = new Vector2(22f, -44f);
            _headerSubtitle.rectTransform.sizeDelta = new Vector2(0f, 20f);

            TextMeshProUGUI closeLbl;
            Button closeBtn = UiPrimitives.CreateButton(_panel.transform, "CloseBtn", "×", 36f, 32f, UiTheme.DangerBg, UiTheme.DangerHover, Hide, out closeLbl);
            RectTransform closeRt = closeBtn.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(1f, 1f);
            closeRt.anchorMax = new Vector2(1f, 1f);
            closeRt.pivot = new Vector2(1f, 1f);
            closeRt.anchoredPosition = new Vector2(-18f, -16f);

            // Tab Strip
            GameObject tabStrip = new GameObject("TabStrip");
            tabStrip.transform.SetParent(_panel.transform, false);
            RectTransform tsRt = tabStrip.AddComponent<RectTransform>();
            tsRt.anchorMin = new Vector2(0f, 1f);
            tsRt.anchorMax = new Vector2(1f, 1f);
            tsRt.pivot = new Vector2(0.5f, 1f);
            tsRt.anchoredPosition = new Vector2(0f, -72f);
            tsRt.sizeDelta = new Vector2(-36f, 38f);
            HorizontalLayoutGroup hlg = tabStrip.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            for (int i = 0; i < 4; i++)
            {
                int tabIdx = i;
                TextMeshProUGUI lbl;
                Button b = UiPrimitives.CreateButton(tabStrip.transform, "Tab_" + i, "", 0f, 36f, UiTheme.ButtonBg, UiTheme.ButtonHover, delegate
                {
                    SelectTab(tabIdx);
                }, out lbl);
                _tabButtons[i] = b;
                _tabLabels[i] = lbl;
                _tabBgs[i] = b.GetComponent<Image>();
            }

            // Scrollable Body Area
            GameObject scrollGo = UiPrimitives.CreatePanel(_panel.transform, "BodyScroll", UiTheme.SurfaceCard);
            RectTransform scRt = scrollGo.GetComponent<RectTransform>();
            scRt.anchorMin = new Vector2(0f, 0f);
            scRt.anchorMax = new Vector2(1f, 1f);
            scRt.offsetMin = new Vector2(18f, 56f);
            scRt.offsetMax = new Vector2(-18f, -120f);

            GameObject viewport = new GameObject("Viewport");
            viewport.transform.SetParent(scrollGo.transform, false);
            RectTransform vpRt = viewport.AddComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = new Vector2(10f, 8f);
            vpRt.offsetMax = new Vector2(-10f, -8f);
            viewport.AddComponent<RectMask2D>();

            GameObject content = new GameObject("Content");
            content.transform.SetParent(viewport.transform, false);
            RectTransform cRt = content.AddComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 1f);
            cRt.anchorMax = new Vector2(1f, 1f);
            cRt.pivot = new Vector2(0.5f, 1f);
            cRt.anchoredPosition = Vector2.zero;
            cRt.sizeDelta = new Vector2(0f, 0f);

            VerticalLayoutGroup bodyVlg = content.AddComponent<VerticalLayoutGroup>();
            bodyVlg.spacing = 8f;
            bodyVlg.padding = new RectOffset(6, 6, 6, 12);
            bodyVlg.childControlWidth = true;
            bodyVlg.childControlHeight = true;
            bodyVlg.childForceExpandWidth = true;
            bodyVlg.childForceExpandHeight = false;

            ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ScrollRect sr = scrollGo.AddComponent<ScrollRect>();
            sr.viewport = vpRt;
            sr.content = cRt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.scrollSensitivity = 28f;

            _contentHost = content.transform;

            // Footer Bar
            _statusText = UiPrimitives.CreateText(_panel.transform, "Status", "", 12.5f, UiTheme.TextMuted, TextAlignmentOptions.Left, false);
            _statusText.rectTransform.anchorMin = new Vector2(0f, 0f);
            _statusText.rectTransform.anchorMax = new Vector2(0.62f, 0f);
            _statusText.rectTransform.pivot = new Vector2(0f, 0f);
            _statusText.rectTransform.anchoredPosition = new Vector2(20f, 14f);
            _statusText.rectTransform.sizeDelta = new Vector2(0f, 28f);

            GameObject footerBtns = new GameObject("FooterButtons");
            footerBtns.transform.SetParent(_panel.transform, false);
            RectTransform fbRt = footerBtns.AddComponent<RectTransform>();
            fbRt.anchorMin = new Vector2(0.62f, 0f);
            fbRt.anchorMax = new Vector2(1f, 0f);
            fbRt.pivot = new Vector2(1f, 0f);
            fbRt.anchoredPosition = new Vector2(-18f, 12f);
            fbRt.sizeDelta = new Vector2(0f, 34f);
            HorizontalLayoutGroup fhlg = footerBtns.AddComponent<HorizontalLayoutGroup>();
            fhlg.spacing = 8f;
            fhlg.childAlignment = TextAnchor.MiddleRight;
            fhlg.childControlWidth = false;
            fhlg.childControlHeight = true;

            TextMeshProUGUI langBtnLbl;
            UiPrimitives.CreateButton(footerBtns.transform, "LangBtn", "", 115f, 32f, UiTheme.ButtonBg, UiTheme.ButtonHover, delegate
            {
                _mod.Config.LanguageOverride = Loc.NextLanguageOverride(_mod.Config.LanguageOverride);
                _mod.SaveConfig();
                _mod.Ui.ForceLocalizationRefresh();
            }, out langBtnLbl);
            _footerLangLabel = langBtnLbl;

            TextMeshProUGUI saveBtnLbl;
            UiPrimitives.CreateButton(footerBtns.transform, "SaveBtn", "", 95f, 32f, UiTheme.ButtonActive, UiTheme.ButtonHover, delegate
            {
                _mod.SaveConfig();
                _mod.VfxVariants.RebuildNow();
                UpdateStatusText();
            }, out saveBtnLbl);
            _footerSaveLabel = saveBtnLbl;

            TextMeshProUGUI resetBtnLbl;
            UiPrimitives.CreateButton(footerBtns.transform, "ResetBtn", "", 95f, 32f, UiTheme.DangerBg, UiTheme.DangerHover, delegate
            {
                DreamSightConfig.ApplyPreset(_mod.Config, DreamSightPreset.Balanced);
                _mod.NotifySettingsEdited(true);
                RebuildActiveTab();
            }, out resetBtnLbl);
            _footerResetLabel = resetBtnLbl;

            _backdrop.SetActive(false);
            RefreshLocalization();
        }

        private readonly TextMeshProUGUI _footerLangLabel;
        private readonly TextMeshProUGUI _footerSaveLabel;
        private readonly TextMeshProUGUI _footerResetLabel;

        public void Show()
        {
            if (_disposed || _visible) return;
            _visible = true;
            _backdrop.SetActive(true);
            RefreshHeaderAndTabs();
            RebuildActiveTab();
            UpdateStatusText();
            if (VisibilityChanged != null) VisibilityChanged(true);
        }

        public void Hide()
        {
            if (_disposed || !_visible) return;
            _visible = false;
            _liveHudPreview = false;
            _backdrop.SetActive(false);
            if (VisibilityChanged != null) VisibilityChanged(false);
        }

        public void Toggle()
        {
            if (_visible) Hide();
            else Show();
        }

        public void SelectTab(int idx)
        {
            _activeTab = Math.Max(0, Math.Min(3, idx));
            RefreshTabStyles();
            RebuildActiveTab();
        }

        public void RefreshLocalization()
        {
            RefreshHeaderAndTabs();
            if (_visible) RebuildActiveTab();
            UpdateStatusText();
        }

        public void UpdateStatusText()
        {
            if (_statusText != null && _mod != null)
            {
                _statusText.text = _mod.Status ?? string.Empty;
            }
        }

        public void UpdateLiveDiagnostics()
        {
            if (!_visible || _activeTab != 3 || _diagReadout == null) return;
            if (Time.unscaledTime < _nextDiagRefresh) return;
            _nextDiagRefresh = Time.unscaledTime + 0.35f;
            _diagReadout.text = _mod.BuildPerfDiagnosticsLine();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _visible = false;
            if (_backdrop != null)
            {
                try { UObject.Destroy(_backdrop); }
                catch { }
            }
        }

        private void RefreshHeaderAndTabs()
        {
            _headerTitle.text = Loc.T("梦境明眸 · DreamSight", "DreamSight — Combat Clarity & FPS") + " " + ShapeOfDreamsDreamSight.VersionText;
            _headerSubtitle.text = Loc.T("纯客户端零[MOD]标签 · 跨平台安全 · 零AssetBundle", "Pure Client (Zero [MOD] Tag) · Cross-Play Safe · Zero AssetBundles");

            _tabLabels[0].text = Loc.T("预设与总览", "Presets & Clarity");
            _tabLabels[1].text = Loc.T("特效分通道与准星", "VFX & Cursor");
            _tabLabels[2].text = Loc.T("危机预警与音效", "Crisis & Audio");
            _tabLabels[3].text = Loc.T("帧率优化与诊断", "FPS & Cleanup");

            if (_footerLangLabel != null) _footerLangLabel.text = Loc.LanguageDisplayName(_mod.Config.LanguageOverride);
            if (_footerSaveLabel != null) _footerSaveLabel.text = Loc.T("保存应用", "Save & Apply");
            if (_footerResetLabel != null) _footerResetLabel.text = Loc.T("恢复默认", "Reset");

            RefreshTabStyles();
        }

        private void RefreshTabStyles()
        {
            for (int i = 0; i < 4; i++)
            {
                if (_tabBgs[i] != null)
                {
                    _tabBgs[i].color = (i == _activeTab) ? UiTheme.ButtonActive : UiTheme.ButtonBg;
                }
            }
        }

        private void RebuildActiveTab()
        {
            _diagReadout = null;
            ClearChildren(_contentHost);
            if (_activeTab == 0) BuildPresetsTab();
            else if (_activeTab == 1) BuildVfxAndCursorTab();
            else if (_activeTab == 2) BuildCrisisAndAudioTab();
            else BuildPerfTab();
        }

        private void BuildPresetsTab()
        {
            DreamSightConfig cfg = _mod.Config;

            // TransparentEffects compatibility banner if co-installed
            if (_mod.VfxVariants != null && _mod.VfxVariants.TransparentEffectsDetected)
            {
                GameObject warn = UiPrimitives.CreatePanel(_contentHost, "CompatBanner", UiTheme.P2Bg);
                LayoutElement wle = warn.AddComponent<LayoutElement>();
                wle.preferredHeight = 56f;
                HorizontalLayoutGroup wh = warn.AddComponent<HorizontalLayoutGroup>();
                wh.padding = new RectOffset(12, 12, 6, 6);
                wh.spacing = 10f;
                wh.childControlWidth = true;
                wh.childControlHeight = true;

                TextMeshProUGUI wt = UiPrimitives.CreateText(warn.transform, "WarnText",
                    Loc.T("检测到已安装 TransparentEffects：建议开启「仅危机预警/准星/帧率模式」以避免重复变暗特效。",
                          "TransparentEffects detected: enable 'Crisis/Cursor/FPS Only' mode to avoid double-dimming VFX."),
                    13f, UiTheme.AccentGold, TextAlignmentOptions.Left, false);
                wt.enableWordWrapping = true;

                TextMeshProUGUI compatLbl;
                UiPrimitives.CreateButton(warn.transform, "CompatBtn",
                    cfg.CompatCrisisPerfOnly ? Loc.T("兼容模式：已开", "Compat: ON") : Loc.T("一键开启兼容", "Enable Compat"),
                    150f, 34f, cfg.CompatCrisisPerfOnly ? UiTheme.ButtonActive : UiTheme.ButtonBg, UiTheme.ButtonHover, delegate
                    {
                        cfg.CompatCrisisPerfOnly = !cfg.CompatCrisisPerfOnly;
                        _mod.NotifySettingsEdited(true);
                        RebuildActiveTab();
                    }, out compatLbl);
            }

            AddSectionHeader(Loc.T("一键场景预设（快捷键 Shift+F3 快速切换）", "One-Click Presets (Shift+F3 Quick Toggle)"));

            GameObject presetRow = new GameObject("PresetRow");
            presetRow.transform.SetParent(_contentHost, false);
            LayoutElement prLe = presetRow.AddComponent<LayoutElement>();
            prLe.preferredHeight = 68f;
            HorizontalLayoutGroup prH = presetRow.AddComponent<HorizontalLayoutGroup>();
            prH.spacing = 10f;
            prH.childControlWidth = true;
            prH.childControlHeight = true;
            prH.childForceExpandWidth = true;

            AddPresetCard(presetRow.transform, DreamSightPreset.Balanced,
                Loc.T("均衡清晰（默认）", "Balanced (Clarity)"),
                Loc.T("自己80% · 队友45% · 敌方预警完整", "Self 80% · Ally 45% · Full Enemy Telegraphs"));
            AddPresetCard(presetRow.transform, DreamSightPreset.CoopChaos,
                Loc.T("联机混战（强压队友）", "Co-op Chaos (Strong Ally Dim)"),
                Loc.T("自己55% · 队友18% · 友方技能冷色调", "Self 55% · Ally 18% · Cool Ally Tint"));
            AddPresetCard(presetRow.transform, DreamSightPreset.PotatoFps,
                Loc.T("无尽循环 / 帧率极限", "Potato / Endless Loop FPS"),
                Loc.T("极致减负 · 关副光源/碎屑/浓雾 · 保留敌方预警", "Max FPS · No Extra Lights/Gibs/Fog · Enemy Safe"));

            AddSectionHeader(Loc.T("总开关与色盲友好调色板", "Master Switches & Colorblind Palette"));

            AddToggleRow(Loc.T("启用战场特效清晰度管线", "Enable VFX Clarity Pipeline"), cfg.EnableVfxClarity, delegate(bool v)
            {
                cfg.EnableVfxClarity = v;
                _mod.NotifySettingsEdited(true);
            });
            AddToggleRow(Loc.T("仅危机预警/准星/帧率模式（不修改特效变体）", "Crisis / Cursor / FPS Only (Bypass VFX Variants)"), cfg.CompatCrisisPerfOnly, delegate(bool v)
            {
                cfg.CompatCrisisPerfOnly = v;
                _mod.NotifySettingsEdited(true);
            });
            AddToggleRow(Loc.T("接管原版「降低其他玩家特效」（避免双重叠加与槽位溢出）", "Supersede Vanilla Ally Dimming (Saves Variant Slot)"), cfg.OverrideVanillaOtherPlayerDimming, delegate(bool v)
            {
                cfg.OverrideVanillaOtherPlayerDimming = v;
                _mod.NotifySettingsEdited(true);
            });

            AddCycleRow(Loc.T("敌我预警色板（支持色盲友好）", "Danger Palette (Colorblind Safe)"), GetPaletteName(cfg.DangerPalette), delegate
            {
                cfg.DangerPalette = (ColorblindPalette)(((int)cfg.DangerPalette + 1) % 4);
                cfg.ActivePreset = DreamSightPreset.Custom;
                _mod.NotifySettingsEdited(true);
                RebuildActiveTab();
            });

            // Live 4-Channel Color Swatch Bar
            AddChannelSwatchBar(cfg);
        }

        private void BuildVfxAndCursorTab()
        {
            DreamSightConfig cfg = _mod.Config;

            AddSectionHeader(Loc.T("分通道特效透明度与泛光控制（敌方危险预警永久免疫变暗）", "Per-Channel Opacity & HDR Control (Enemy Telegraphs Always Safe)"));
            AddSliderRow(Loc.T("自身技能透明度", "Self VFX Opacity"), 0f, 1f, cfg.SelfVfxOpacity, "{0:0%}", delegate(float v)
            {
                cfg.SelfVfxOpacity = v;
                cfg.ActivePreset = DreamSightPreset.Custom;
                _mod.NotifySettingsEdited(true);
            });
            AddSliderRow(Loc.T("自身 HDR 发光抑制", "Self HDR Bloom Factor"), 0f, 1f, cfg.SelfHdrSuppression, "{0:0%}", delegate(float v)
            {
                cfg.SelfHdrSuppression = v;
                cfg.ActivePreset = DreamSightPreset.Custom;
                _mod.NotifySettingsEdited(true);
            });
            AddSliderRow(Loc.T("队友技能透明度", "Ally VFX Opacity"), 0f, 1f, cfg.AllyVfxOpacity, "{0:0%}", delegate(float v)
            {
                cfg.AllyVfxOpacity = v;
                cfg.ActivePreset = DreamSightPreset.Custom;
                _mod.NotifySettingsEdited(true);
            });
            AddSliderRow(Loc.T("队友 HDR 发光抑制", "Ally HDR Bloom Factor"), 0f, 1f, cfg.AllyHdrSuppression, "{0:0%}", delegate(float v)
            {
                cfg.AllyHdrSuppression = v;
                cfg.ActivePreset = DreamSightPreset.Custom;
                _mod.NotifySettingsEdited(true);
            });

            AddSectionHeader(Loc.T("敌我 AoE 区分与紫色经验球降噪", "Friend-vs-Foe AoE & Purple XP Orb De-Escalation"));
            AddCycleRow(Loc.T("友方技能冷色调区分范围", "Friendly Cool-Tint Scope"), GetFriendlyTintScopeName(cfg.FriendlyAoETintScope), delegate
            {
                cfg.FriendlyAoETintScope = (FriendlyTintScope)(((int)cfg.FriendlyAoETintScope + 1) % 3);
                cfg.ActivePreset = DreamSightPreset.Custom;
                _mod.NotifySettingsEdited(true);
                RebuildActiveTab();
            });
            AddToggleRow(Loc.T("强化敌方红圈/预警边框对比度", "Boost Enemy Danger Telegraph Borders"), cfg.EnhanceEnemyTelegraphs, delegate(bool v)
            {
                cfg.EnhanceEnemyTelegraphs = v;
                cfg.ActivePreset = DreamSightPreset.Custom;
                _mod.NotifySettingsEdited(true);
            });
            AddToggleRow(Loc.T("紫色经验球降噪（缩小并转为柔和青/金色，不再误躲）", "De-Escalate Purple XP Orbs (Shrink & Soft Tint)"), cfg.DeescalateExpOrbs, delegate(bool v)
            {
                cfg.DeescalateExpOrbs = v;
                _mod.NotifySettingsEdited(true);
            });
            AddSliderRow(Loc.T("经验球视觉缩放（不影响拾取范围）", "XP Orb Visual Scale (Pickup Unchanged)"), 0.35f, 1f, cfg.ExpOrbVisualScale, "{0:0%}", delegate(float v)
            {
                cfg.ExpOrbVisualScale = v;
                _mod.NotifySettingsEdited(true);
            });
            AddSliderRow(Loc.T("经验球透明度", "XP Orb Opacity"), 0.15f, 1f, cfg.ExpOrbOpacity, "{0:0%}", delegate(float v)
            {
                cfg.ExpOrbOpacity = v;
                _mod.NotifySettingsEdited(true);
            });

            AddSectionHeader(Loc.T("视觉舒适度（镜头抖动 & 全屏闪光）", "Visual Comfort (Camera Shake & Screen Flash)"));
            AddSliderRow(Loc.T("队友镜头抖动强度", "Ally Camera Shake"), 0f, 1f, cfg.AllyCameraShakeScale, "{0:0%}", delegate(float v)
            {
                cfg.AllyCameraShakeScale = v;
                _mod.NotifySettingsEdited(false);
            });
            AddSliderRow(Loc.T("自身镜头抖动强度", "Self Camera Shake"), 0f, 1f, cfg.SelfCameraShakeScale, "{0:0%}", delegate(float v)
            {
                cfg.SelfCameraShakeScale = v;
                _mod.NotifySettingsEdited(false);
            });
            AddSliderRow(Loc.T("队友闪光/滤镜强度", "Ally Screen Flash / Volume"), 0f, 1f, cfg.AllyScreenFlashScale, "{0:0%}", delegate(float v)
            {
                cfg.AllyScreenFlashScale = v;
                _mod.NotifySettingsEdited(false);
            });
            AddSliderRow(Loc.T("自身闪光/滤镜强度", "Self Screen Flash / Volume"), 0f, 1f, cfg.SelfScreenFlashScale, "{0:0%}", delegate(float v)
            {
                cfg.SelfScreenFlashScale = v;
                _mod.NotifySettingsEdited(false);
            });

            AddSectionHeader(Loc.T("高对比度战斗准星（零 AssetBundle 程序化 SDF）", "High-Contrast Procedural Combat Cursor"));
            AddToggleRow(Loc.T("启用战斗准星光环", "Enable High-Contrast Combat Cursor"), cfg.EnableCombatCursor, delegate(bool v)
            {
                cfg.EnableCombatCursor = v;
                _mod.NotifySettingsEdited(false);
            });
            AddCycleRow(Loc.T("准星样式", "Cursor Style"), GetCursorStyleName(cfg.CombatCursorStyle), delegate
            {
                cfg.CombatCursorStyle = (CursorStyle)(((int)cfg.CombatCursorStyle + 1) % 4);
                _mod.NotifySettingsEdited(false);
                RebuildActiveTab();
            });
            AddSliderRow(Loc.T("准星尺寸 (px)", "Cursor Size (px)"), 20f, 72f, cfg.CombatCursorSize, "{0:0}", delegate(float v)
            {
                cfg.CombatCursorSize = v;
                _mod.NotifySettingsEdited(false);
            });
            AddToggleRow(Loc.T("准星外圈生存状态环（防秒杀/残血/妄想/硬控）", "Cursor Survival Status Ring (OSP/Low-HP/CC)"), cfg.CombatCursorStatusRing, delegate(bool v)
            {
                cfg.CombatCursorStatusRing = v;
                _mod.NotifySettingsEdited(false);
            });
        }

        private void BuildCrisisAndAudioTab()
        {
            DreamSightConfig cfg = _mod.Config;

            AddSectionHeader(Loc.T("实时生存危机 HUD（互补 DreamMeter 事后死因回放）", "Real-Time Crisis HUD (Live Prevention)"));
            AddToggleRow(Loc.T("启用危机预警 HUD", "Enable Real-Time Crisis HUD"), cfg.EnableCrisisHud, delegate(bool v)
            {
                cfg.EnableCrisisHud = v;
                _mod.NotifySettingsEdited(false);
            });
            AddToggleRow(Loc.T("实时预览 HUD 布局（当前窗口打开时显示示例横幅）", "Live Preview Crisis HUD Banners"), _liveHudPreview, delegate(bool v)
            {
                _liveHudPreview = v;
            });
            AddToggleRow(Loc.T("防秒杀保护 (OSP) 就绪环 & 免死护符徽章", "One-Shot Protection (OSP) Ring & Lifeline Badge"), cfg.ShowOspIndicator, delegate(bool v)
            {
                cfg.ShowOspIndicator = v;
                _mod.NotifySettingsEdited(false);
            });
            AddToggleRow(Loc.T("致命减益横幅（妄想 -90%治疗 / 忘却锁技）", "Fatal Debuff Banners (Delusional -90% Heal / Oblivion)"), cfg.ShowFatalDebuffBanners, delegate(bool v)
            {
                cfg.ShowFatalDebuffBanners = v;
                _mod.NotifySettingsEdited(false);
            });
            AddToggleRow(Loc.T("危险诅咒提示（脆弱/碎裂禁OSP/黑暗冲动友伤等）", "Dangerous Curse Pills (Fragility/Dark Urge/Inductive)"), cfg.ShowCursePills, delegate(bool v)
            {
                cfg.ShowCursePills = v;
                _mod.NotifySettingsEdited(false);
            });
            AddToggleRow(Loc.T("硬控与高叠层 DoT 警告", "Hard CC & High-Stack DoT Alerts"), cfg.ShowHardCcAlert, delegate(bool v)
            {
                cfg.ShowHardCcAlert = v;
                cfg.ShowHighDotAlert = v;
                _mod.NotifySettingsEdited(false);
            });
            AddToggleRow(Loc.T("屏外 Boss 免疫柱 & 庇护无敌链指向箭头", "Off-Screen Boss Immunity Pillar & Sanctify Pointers"), cfg.ShowOffscreenPillarPointers, delegate(bool v)
            {
                cfg.ShowOffscreenPillarPointers = v;
                _mod.NotifySettingsEdited(false);
            });
            AddSliderRow(Loc.T("残血预警阈值", "Low-HP Alert Threshold"), 0.15f, 0.55f, cfg.LowHpAlertThreshold, "{0:0%}", delegate(float v)
            {
                cfg.LowHpAlertThreshold = v;
                _mod.NotifySettingsEdited(false);
            });
            AddSliderRow(Loc.T("危机 HUD 整体缩放", "Crisis HUD Scale"), 0.70f, 1.50f, cfg.HudScale, "{0:0%}", delegate(float v)
            {
                cfg.HudScale = v;
                _mod.NotifySettingsEdited(false);
            });

            AddSectionHeader(Loc.T("程序化音频教练（内置合成音效 + 支持本地 audio/ 替换）", "Procedural Audio Coach (Built-In Synth + Custom Drop-In)"));
            AddToggleRow(Loc.T("启用音频教练预警", "Enable Audio Coach Alerts"), cfg.EnableAudioCoach, delegate(bool v)
            {
                cfg.EnableAudioCoach = v;
                _mod.NotifySettingsEdited(false);
            });
            AddSliderRow(Loc.T("预警音效音量倍率", "Audio Coach Volume"), 0f, 1f, cfg.AudioCoachVolume, "{0:0%}", delegate(float v)
            {
                cfg.AudioCoachVolume = v;
                _mod.NotifySettingsEdited(false);
            });

            AddAudioCueRow(Loc.T("防秒杀 (OSP) 触发提示音", "OSP Triggered Chime"), CrisisAudioCue.OspTriggered, cfg.AudioCueOspTriggered, delegate(bool v) { cfg.AudioCueOspTriggered = v; _mod.NotifySettingsEdited(false); });
            AddAudioCueRow(Loc.T("防秒杀被诅咒禁用警报", "OSP Blocked by Curse Alarm"), CrisisAudioCue.OspBlocked, cfg.AudioCueOspBlocked, delegate(bool v) { cfg.AudioCueOspBlocked = v; _mod.NotifySettingsEdited(false); });
            AddAudioCueRow(Loc.T("致命减益 / 诅咒施加提示音", "Fatal Debuff / Curse Cue"), CrisisAudioCue.FatalCurse, cfg.AudioCueFatalCurse, delegate(bool v) { cfg.AudioCueFatalCurse = v; _mod.NotifySettingsEdited(false); });
            AddAudioCueRow(Loc.T("硬控 / 锁技提示音", "Hard CC / Skill Lock Cue"), CrisisAudioCue.HardCc, cfg.AudioCueHardCc, delegate(bool v) { cfg.AudioCueHardCc = v; _mod.NotifySettingsEdited(false); });
            AddAudioCueRow(Loc.T("残血心跳提示音", "Low-HP Heartbeat Cue"), CrisisAudioCue.LowHp, cfg.AudioCueLowHp, delegate(bool v) { cfg.AudioCueLowHp = v; _mod.NotifySettingsEdited(false); });
            AddAudioCueRow(Loc.T("Boss 免疫柱生成声呐提示", "Boss Immunity Pillar Sonar"), CrisisAudioCue.PillarSpawn, cfg.AudioCuePillarSpawn, delegate(bool v) { cfg.AudioCuePillarSpawn = v; _mod.NotifySettingsEdited(false); });
        }

        private void BuildPerfTab()
        {
            DreamSightConfig cfg = _mod.Config;

            // Live Diagnostic Card
            GameObject diagCard = UiPrimitives.CreatePanel(_contentHost, "DiagCard", UiTheme.SurfaceRaised);
            LayoutElement dle = diagCard.AddComponent<LayoutElement>();
            dle.preferredHeight = 46f;
            _diagReadout = UiPrimitives.CreateText(diagCard.transform, "DiagLine", _mod.BuildPerfDiagnosticsLine(), 13f, UiTheme.AccentCyan, TextAlignmentOptions.Center, false);
            _diagReadout.rectTransform.anchorMin = Vector2.zero;
            _diagReadout.rectTransform.anchorMax = Vector2.one;
            _diagReadout.rectTransform.offsetMin = new Vector2(8f, 4f);
            _diagReadout.rectTransform.offsetMax = new Vector2(-8f, -4f);

            AddSectionHeader(Loc.T("自适应粒子与动态光源预算器（纯客户端）", "Adaptive Particle & Dynamic Light Budgeter (Pure Client)"));
            AddToggleRow(Loc.T("启用自适应帧率预算器", "Enable Adaptive FPS Budgeter"), cfg.EnableAdaptivePerfBudgeter, delegate(bool v)
            {
                cfg.EnableAdaptivePerfBudgeter = v;
                _mod.NotifySettingsEdited(false);
            });
            AddCycleRow(Loc.T("目标帧率阈值", "Target FPS Floor"), cfg.TargetFps.ToString(CultureInfo.InvariantCulture) + " FPS", delegate
            {
                int[] steps = new int[] { 45, 60, 75, 90, 120, 144 };
                int next = steps[0];
                for (int i = 0; i < steps.Length; i++)
                {
                    if (steps[i] > cfg.TargetFps) { next = steps[i]; break; }
                }
                cfg.TargetFps = next;
                _mod.NotifySettingsEdited(false);
                RebuildActiveTab();
            });
            AddSliderRow(Loc.T("非敌方动态点光源上限", "Max Non-Enemy Point Lights"), 0f, 24f, cfg.MaxNonEnemyPointLights, "{0:0}", delegate(float v)
            {
                cfg.MaxNonEnemyPointLights = (int)Math.Round(v);
                _mod.NotifySettingsEdited(false);
            });
            AddToggleRow(Loc.T("右上角显示迷你 FPS / 压力诊断胶囊", "Show Top-Right Mini FPS Telemetry Pill"), cfg.ShowMiniPerfPill, delegate(bool v)
            {
                cfg.ShowMiniPerfPill = v;
                _mod.NotifySettingsEdited(false);
            });

            AddSectionHeader(Loc.T("浮动伤害数字聚合与节流（保留暴击与自身承伤）", "Floating Damage Number Coalescer (Crits & Self-Taken Safe)"));
            AddToggleRow(Loc.T("启用高频微小伤害数字聚合", "Enable Rapid Micro-Hit Coalescing"), cfg.EnableDamageNumberOptimizer, delegate(bool v)
            {
                cfg.EnableDamageNumberOptimizer = v;
                _mod.NotifySettingsEdited(false);
            });
            AddSliderRow(Loc.T("聚合时间窗口 (ms)", "Coalesce Window (ms)"), 0f, 500f, cfg.DamageNumberCoalesceMs, "{0:0} ms", delegate(float v)
            {
                cfg.DamageNumberCoalesceMs = v;
                _mod.NotifySettingsEdited(false);
            });
            AddSliderRow(Loc.T("同屏活跃数字软上限", "Active Damage Number Cap"), 10f, 96f, cfg.MaxActiveDamageNumbers, "{0:0}", delegate(float v)
            {
                cfg.MaxActiveDamageNumbers = (int)Math.Round(v);
                _mod.NotifySettingsEdited(false);
            });
            AddSliderRow(Loc.T("伤害数字字号缩放", "Damage Number Font Scale"), 0.60f, 1.30f, cfg.DamageNumberScale, "{0:0%}", delegate(float v)
            {
                cfg.DamageNumberScale = v;
                _mod.NotifySettingsEdited(false);
                if (_mod.DamageNumbers != null) _mod.DamageNumbers.RefreshFontScaleNow();
            });

            AddSectionHeader(Loc.T("纯客户端视觉残留加速清理 & 极限场景减负", "Client-Only VFX Cleanup & Potato Scene Options"));
            AddToggleRow(Loc.T("启用卡死特效加速回收与对象池修剪", "Enable Stuck-VFX & Pool Cleanup Accelerator"), cfg.EnableClientVfxCleanup, delegate(bool v)
            {
                cfg.EnableClientVfxCleanup = v;
                _mod.NotifySettingsEdited(false);
            });
            AddSliderRow(Loc.T("卡死特效自动回收超时 (秒)", "Stuck-VFX Auto-Cleanup Timeout (s)"), 8f, 60f, cfg.StuckVfxTimeoutSeconds, "{0:0}s", delegate(float v)
            {
                cfg.StuckVfxTimeoutSeconds = v;
                _mod.NotifySettingsEdited(false);
            });
            AddToggleRow(Loc.T("关闭非关键体积雾（极限帧率）", "Disable Non-Important Volumetric Fog (Potato)"), cfg.DisableNonImportantVolumetricFog, delegate(bool v)
            {
                cfg.DisableNonImportantVolumetricFog = v;
                _mod.NotifySettingsEdited(false);
                if (v) Performance.PotatoSceneOptimizer.ApplyFogPolicy(cfg);
                else Performance.PotatoSceneOptimizer.RestoreVanillaSceneQuality();
            });
            AddToggleRow(Loc.T("精简地表草木细节（极限帧率）", "Trim Terrain Grass/Foliage Density (Potato)"), cfg.TrimTerrainFoliage, delegate(bool v)
            {
                cfg.TrimTerrainFoliage = v;
                _mod.NotifySettingsEdited(false);
                if (v) Performance.PotatoSceneOptimizer.ApplyTerrainFoliagePolicy(cfg);
                else Performance.PotatoSceneOptimizer.RestoreVanillaSceneQuality();
            });
        }

        private void AddSectionHeader(string title)
        {
            GameObject go = new GameObject("Header");
            go.transform.SetParent(_contentHost, false);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredHeight = 28f;
            TextMeshProUGUI txt = UiPrimitives.CreateText(go.transform, "Title", title, 14.5f, UiTheme.AccentCyan, TextAlignmentOptions.Left, true);
            txt.rectTransform.anchorMin = Vector2.zero;
            txt.rectTransform.anchorMax = Vector2.one;
            txt.rectTransform.offsetMin = new Vector2(4f, 0f);
            txt.rectTransform.offsetMax = new Vector2(-4f, 0f);
        }

        private void AddPresetCard(Transform parent, DreamSightPreset preset, string title, string desc)
        {
            bool selected = _mod.Config.ActivePreset == preset;
            Color bg = selected ? UiTheme.SurfaceSelected : UiTheme.SurfaceRaised;
            GameObject card = UiPrimitives.CreatePanel(parent, "Preset_" + preset, bg);
            Button btn = card.AddComponent<Button>();
            btn.targetGraphic = card.GetComponent<Image>();

            TextMeshProUGUI t = UiPrimitives.CreateText(card.transform, "Title", title, 14.5f, selected ? UiTheme.AccentGold : UiTheme.TextPrimary, TextAlignmentOptions.Center, true);
            t.rectTransform.anchorMin = new Vector2(0f, 0.45f);
            t.rectTransform.anchorMax = new Vector2(1f, 1f);
            t.rectTransform.offsetMin = new Vector2(8f, 0f);
            t.rectTransform.offsetMax = new Vector2(-8f, -6f);

            TextMeshProUGUI d = UiPrimitives.CreateText(card.transform, "Desc", desc, 11.5f, UiTheme.TextMuted, TextAlignmentOptions.Center, false);
            d.enableWordWrapping = true;
            d.rectTransform.anchorMin = new Vector2(0f, 0f);
            d.rectTransform.anchorMax = new Vector2(1f, 0.50f);
            d.rectTransform.offsetMin = new Vector2(8f, 4f);
            d.rectTransform.offsetMax = new Vector2(-8f, 0f);

            btn.onClick.AddListener(delegate
            {
                _mod.ApplyPreset(preset);
                RebuildActiveTab();
            });
        }

        private void AddChannelSwatchBar(DreamSightConfig cfg)
        {
            GameObject bar = UiPrimitives.CreatePanel(_contentHost, "SwatchBar", UiTheme.SurfaceRaised);
            LayoutElement le = bar.AddComponent<LayoutElement>();
            le.preferredHeight = 42f;
            HorizontalLayoutGroup h = bar.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(12, 12, 6, 6);
            h.spacing = 12f;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = true;

            Color friendlyCol = UiTheme.ToUnityColor(VfxChannelPolicy.GetFriendlyPaletteColor(cfg.DangerPalette, cfg.FriendlyAoEHueDegrees));
            Color enemyCol = UiTheme.ToUnityColor(VfxChannelPolicy.GetEnemyDangerColor(cfg.DangerPalette));
            Color xpCol = cfg.ExpOrbTint == ExpOrbTintStyle.SoftGold ? UiTheme.AccentGold : new Color(0.45f, 0.88f, 0.86f, 1f);

            AddSwatchChip(bar.transform, Loc.T("自身 VFX", "Self VFX"), new Color(friendlyCol.r, friendlyCol.g, friendlyCol.b, Mathf.Max(0.25f, cfg.SelfVfxOpacity)));
            AddSwatchChip(bar.transform, Loc.T("队友 VFX", "Ally VFX"), new Color(friendlyCol.r, friendlyCol.g, friendlyCol.b, Mathf.Max(0.20f, cfg.AllyVfxOpacity)));
            AddSwatchChip(bar.transform, Loc.T("敌方预警", "Enemy Danger"), enemyCol);
            AddSwatchChip(bar.transform, Loc.T("经验球", "XP Orb"), new Color(xpCol.r, xpCol.g, xpCol.b, Mathf.Max(0.25f, cfg.ExpOrbOpacity)));
        }

        private static void AddSwatchChip(Transform parent, string label, Color chipColor)
        {
            GameObject chip = UiPrimitives.CreatePanel(parent, "Swatch_" + label, new Color(0.03f, 0.05f, 0.07f, 0.85f));
            GameObject dot = new GameObject("Dot");
            dot.transform.SetParent(chip.transform, false);
            RectTransform drt = dot.AddComponent<RectTransform>();
            drt.anchorMin = new Vector2(0f, 0.5f);
            drt.anchorMax = new Vector2(0f, 0.5f);
            drt.anchoredPosition = new Vector2(16f, 0f);
            drt.sizeDelta = new Vector2(16f, 16f);
            Image dImg = dot.AddComponent<Image>();
            dImg.sprite = UiPrimitives.CircleSprite;
            dImg.color = chipColor;
            dImg.raycastTarget = false;

            TextMeshProUGUI txt = UiPrimitives.CreateText(chip.transform, "Lbl", label, 12.5f, UiTheme.TextPrimary, TextAlignmentOptions.Left, false);
            txt.rectTransform.anchorMin = Vector2.zero;
            txt.rectTransform.anchorMax = Vector2.one;
            txt.rectTransform.offsetMin = new Vector2(30f, 0f);
            txt.rectTransform.offsetMax = new Vector2(-6f, 0f);
        }

        private void AddToggleRow(string label, bool initial, Action<bool> onChanged)
        {
            GameObject row = CreateSettingRow();
            TextMeshProUGUI lbl = UiPrimitives.CreateText(row.transform, "Lbl", label, 13.5f, UiTheme.TextPrimary, TextAlignmentOptions.Left, false);
            LayoutElement lle = lbl.gameObject.AddComponent<LayoutElement>();
            lle.flexibleWidth = 1f;

            bool state = initial;
            TextMeshProUGUI btnLbl = null;
            Button btn = null;
            btn = UiPrimitives.CreateButton(row.transform, "ToggleBtn", state ? Loc.T("开启", "ON") : Loc.T("关闭", "OFF"),
                86f, 28f, state ? UiTheme.ButtonActive : UiTheme.ButtonBg, UiTheme.ButtonHover, delegate
                {
                    state = !state;
                    if (btnLbl != null) btnLbl.text = state ? Loc.T("开启", "ON") : Loc.T("关闭", "OFF");
                    if (btn != null && btn.GetComponent<Image>() != null)
                    {
                        btn.GetComponent<Image>().color = state ? UiTheme.ButtonActive : UiTheme.ButtonBg;
                    }
                    if (onChanged != null) onChanged(state);
                }, out btnLbl);
        }

        private void AddCycleRow(string label, string currentValue, Action onCycle)
        {
            GameObject row = CreateSettingRow();
            TextMeshProUGUI lbl = UiPrimitives.CreateText(row.transform, "Lbl", label, 13.5f, UiTheme.TextPrimary, TextAlignmentOptions.Left, false);
            LayoutElement lle = lbl.gameObject.AddComponent<LayoutElement>();
            lle.flexibleWidth = 1f;

            TextMeshProUGUI btnLbl;
            UiPrimitives.CreateButton(row.transform, "CycleBtn", currentValue, 220f, 28f, UiTheme.ButtonBg, UiTheme.ButtonHover, onCycle, out btnLbl);
        }

        private void AddSliderRow(string label, float min, float max, float initial, string format, Action<float> onChanged)
        {
            GameObject row = CreateSettingRow();
            TextMeshProUGUI lbl = UiPrimitives.CreateText(row.transform, "Lbl", label, 13.5f, UiTheme.TextPrimary, TextAlignmentOptions.Left, false);
            LayoutElement lle = lbl.gameObject.AddComponent<LayoutElement>();
            lle.flexibleWidth = 1f;

            TextMeshProUGUI valText = UiPrimitives.CreateText(row.transform, "Val", string.Format(CultureInfo.InvariantCulture, format, initial),
                13f, UiTheme.AccentCyan, TextAlignmentOptions.Right, false);
            LayoutElement vle = valText.gameObject.AddComponent<LayoutElement>();
            vle.preferredWidth = 68f;

            UiPrimitives.CreateSlider(row.transform, "Slider", min, max, initial, delegate(float v)
            {
                valText.text = string.Format(CultureInfo.InvariantCulture, format, v);
                if (onChanged != null) onChanged(v);
            });
        }

        private void AddAudioCueRow(string label, CrisisAudioCue cue, bool enabled, Action<bool> onToggle)
        {
            GameObject row = CreateSettingRow();
            bool hasCustom = _mod.AudioCoach != null && _mod.AudioCoach.HasCustomOverride(cue);
            string fullLabel = hasCustom ? (label + Loc.T(" [自定义音频]", " [Custom]")) : label;

            TextMeshProUGUI lbl = UiPrimitives.CreateText(row.transform, "Lbl", fullLabel, 13.5f, UiTheme.TextPrimary, TextAlignmentOptions.Left, false);
            LayoutElement lle = lbl.gameObject.AddComponent<LayoutElement>();
            lle.flexibleWidth = 1f;

            TextMeshProUGUI testLbl;
            UiPrimitives.CreateButton(row.transform, "TestBtn", Loc.T("试听", "Test"), 72f, 28f, UiTheme.ButtonBg, UiTheme.ButtonHover, delegate
            {
                if (_mod.AudioCoach != null) _mod.AudioCoach.PlayCue(cue, true);
            }, out testLbl);

            bool state = enabled;
            TextMeshProUGUI toggleLbl = null;
            Button toggleBtn = null;
            toggleBtn = UiPrimitives.CreateButton(row.transform, "ToggleBtn", state ? Loc.T("开启", "ON") : Loc.T("关闭", "OFF"),
                76f, 28f, state ? UiTheme.ButtonActive : UiTheme.ButtonBg, UiTheme.ButtonHover, delegate
                {
                    state = !state;
                    if (toggleLbl != null) toggleLbl.text = state ? Loc.T("开启", "ON") : Loc.T("关闭", "OFF");
                    if (toggleBtn != null && toggleBtn.GetComponent<Image>() != null)
                    {
                        toggleBtn.GetComponent<Image>().color = state ? UiTheme.ButtonActive : UiTheme.ButtonBg;
                    }
                    if (onToggle != null) onToggle(state);
                }, out toggleLbl);
        }

        private GameObject CreateSettingRow()
        {
            GameObject row = UiPrimitives.CreatePanel(_contentHost, "Row", new Color(0.055f, 0.075f, 0.105f, 0.72f));
            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredHeight = 36f;
            HorizontalLayoutGroup h = row.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(12, 12, 4, 4);
            h.spacing = 10f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            return row;
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                if (child != null) UObject.Destroy(child.gameObject);
            }
        }

        private static string GetPaletteName(ColorblindPalette p)
        {
            switch (p)
            {
                case ColorblindPalette.HighVisAmber: return Loc.T("高对比琥珀金", "High-Vis Amber");
                case ColorblindPalette.ProtanDeutanSafe: return Loc.T("红绿色盲友好（青/洋红）", "Protan/Deutan (Cyan/Magenta)");
                case ColorblindPalette.TritanopiaSafe: return Loc.T("蓝黄色盲友好（碧/绯红）", "Tritanopia (Teal/Crimson)");
                default: return Loc.T("经典深红预警", "Classic Crimson");
            }
        }

        private static string GetFriendlyTintScopeName(FriendlyTintScope s)
        {
            switch (s)
            {
                case FriendlyTintScope.Off: return Loc.T("关闭", "Off");
                case FriendlyTintScope.AllAllySkillVfx: return Loc.T("全部队友技能特效", "All Ally Skill VFX");
                default: return Loc.T("仅友方地面预警圈", "Ground Telegraphs Only");
            }
        }

        private static string GetCursorStyleName(CursorStyle s)
        {
            switch (s)
            {
                case CursorStyle.TacticalCrosshair: return Loc.T("战术十字准星", "Tactical Crosshair");
                case CursorStyle.CompactRing: return Loc.T("紧凑光环", "Compact Ring");
                case CursorStyle.MinimalDot: return Loc.T("极简圆点", "Minimal Dot");
                default: return Loc.T("高对比光环+中心点", "Halo + Center Dot");
            }
        }
    }
}
