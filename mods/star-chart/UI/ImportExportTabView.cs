using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsStarChart.Core;
using ShapeOfDreamsStarChart.Lobby;
using ShapeOfDreamsStarChart.Run;

namespace ShapeOfDreamsStarChart.UI
{
    /// <summary>
    /// Tab 2: Copy-Paste Build Code (SC1-L &amp; SC1-R) Auto-Extractor, Smart Import Preview Diff,
    /// Section Toggles, Cross-Conversion (SC1-R -> Lobby Preset / Mid-Run Checklist),
    /// and 1-Click 13-Language Plain / Markdown / BBCode Build Card Exporter.
    /// </summary>
    internal sealed class ImportExportTabView : IStarChartTabView
    {
        private readonly ShapeOfDreamsStarChart _mod;
        private readonly ImportSectionSelection _selection = new ImportSectionSelection();

        private RectTransform _root;
        private TMP_InputField _codeInput;
        private TextMeshProUGUI _parseStatusText;
        private RectTransform _diffContent;

        private Button _pasteDecodeBtn;
        private Button _decodeBtn;
        private Button _exportLobbyBtn;
        private Button _exportRunBtn;
        private Button _copyPlainCardBtn;
        private Button _copyMdCardBtn;
        private Button _copyBbCardBtn;

        private Button _togSkillsBtn;
        private Button _togStarsBtn;
        private Button _togDejavuBtn;
        private Button _togBansBtn;
        private Button _togLucidsBtn;
        private Button _togCosmeticsBtn;

        private Button _applyBtn;
        private Button _saveToPresetsBtn;
        private Button _pinChecklistBtn;
        private Button _extractLobbyBtn;

        private LobbyPresetData _activePreset;
        private RunSnapshotData _activeRunSnap;
        private ImportPreviewPlan _activePlan;
        private string _lastEncodedCode = string.Empty;

        public RectTransform Root { get { return _root; } }
        public bool IsCapturingHotkey { get { return false; } }

        public ImportExportTabView(ShapeOfDreamsStarChart mod, Transform parent)
        {
            _mod = mod;
            if (mod.Config != null) _selection.ApplyCosmetics = mod.Config.IncludeCosmeticsOnImport;
            Build(parent);
        }

        private void Build(Transform parent)
        {
            _root = UiPrimitives.CreateRect("ImportExportTab", parent);
            UiPrimitives.StretchFill(_root, 0f, 0f, 0f, 0f);

            // Top: Code Paste / Export Box (height 124)
            Image topPanel = UiPrimitives.CreatePanel("CodeBoxPanel", _root, UiTheme.PanelBg, UiTheme.BorderSubtle, false);
            RectTransform topRt = topPanel.rectTransform;
            topRt.anchorMin = new Vector2(0f, 1f);
            topRt.anchorMax = new Vector2(1f, 1f);
            topRt.pivot = new Vector2(0.5f, 1f);
            topRt.anchoredPosition = Vector2.zero;
            topRt.sizeDelta = new Vector2(0f, 128f);

            _codeInput = UiPrimitives.CreateInputField("CodeInput", topRt, string.Empty, 13f, true, null);
            RectTransform inRt = (RectTransform)_codeInput.transform;
            inRt.anchorMin = new Vector2(0f, 0f);
            inRt.anchorMax = new Vector2(1f, 1f);
            inRt.offsetMin = new Vector2(10f, 44f);
            inRt.offsetMax = new Vector2(-10f, -8f);

            // Action strip under input
            RectTransform btnRow = UiPrimitives.CreateRect("CodeActions", topRt);
            btnRow.anchorMin = new Vector2(0f, 0f);
            btnRow.anchorMax = new Vector2(1f, 0f);
            btnRow.pivot = new Vector2(0.5f, 0f);
            btnRow.anchoredPosition = new Vector2(0f, 6f);
            btnRow.sizeDelta = new Vector2(-20f, 32f);
            HorizontalLayoutGroup hlg = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            _pasteDecodeBtn = UiPrimitives.CreateButton("PasteDecode", btnRow, string.Empty, 12.5f, UiTheme.PrimaryFill, UiTheme.PrimaryHover, UiTheme.BorderBright, OnPasteAndDecode);
            _decodeBtn = UiPrimitives.CreateButton("Decode", btnRow, string.Empty, 12.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, delegate { DecodeAndPreview(_codeInput.text); });
            _exportLobbyBtn = UiPrimitives.CreateButton("ExpLobby", btnRow, string.Empty, 12.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderGold, OnExportLobbyCode);
            _exportRunBtn = UiPrimitives.CreateButton("ExpRun", btnRow, string.Empty, 12.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderGold, OnExportRunCode);
            _copyPlainCardBtn = UiPrimitives.CreateButton("CardPlain", btnRow, string.Empty, 12.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, delegate { ExportCard(BuildCardFormat.Plain); });
            _copyMdCardBtn = UiPrimitives.CreateButton("CardMd", btnRow, string.Empty, 12.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, delegate { ExportCard(BuildCardFormat.Markdown); });
            _copyBbCardBtn = UiPrimitives.CreateButton("CardBb", btnRow, string.Empty, 12.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, delegate { ExportCard(BuildCardFormat.BbCode); });

            // Middle: Section checkboxes + Parse status
            Image midBar = UiPrimitives.CreatePanel("SectionBar", _root, UiTheme.PanelBg, UiTheme.BorderSubtle, false);
            RectTransform midRt = midBar.rectTransform;
            midRt.anchorMin = new Vector2(0f, 1f);
            midRt.anchorMax = new Vector2(1f, 1f);
            midRt.pivot = new Vector2(0.5f, 1f);
            midRt.anchoredPosition = new Vector2(0f, -134f);
            midRt.sizeDelta = new Vector2(0f, 66f);

            _parseStatusText = UiPrimitives.CreateText("ParseStatus", midRt, string.Empty, 13.5f, UiTheme.AccentCyan, TextAlignmentOptions.MidlineLeft, false);
            _parseStatusText.rectTransform.anchorMin = new Vector2(0f, 1f);
            _parseStatusText.rectTransform.anchorMax = new Vector2(1f, 1f);
            _parseStatusText.rectTransform.pivot = new Vector2(0.5f, 1f);
            _parseStatusText.rectTransform.anchoredPosition = new Vector2(0f, -4f);
            _parseStatusText.rectTransform.sizeDelta = new Vector2(-20f, 24f);

            RectTransform togRow = UiPrimitives.CreateRect("SectionToggles", midRt);
            togRow.anchorMin = new Vector2(0f, 0f);
            togRow.anchorMax = new Vector2(1f, 0f);
            togRow.pivot = new Vector2(0.5f, 0f);
            togRow.anchoredPosition = new Vector2(0f, 6f);
            togRow.sizeDelta = new Vector2(-20f, 28f);
            HorizontalLayoutGroup thlg = togRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            thlg.spacing = 6f;
            thlg.childControlWidth = true;
            thlg.childControlHeight = true;
            thlg.childForceExpandWidth = true;
            thlg.childForceExpandHeight = true;

            _togSkillsBtn = UiPrimitives.CreateButton("TogSkills", togRow, string.Empty, 12f, UiTheme.PrimaryFill, UiTheme.PrimaryHover, UiTheme.BorderSubtle, delegate { _selection.ApplyHeroAndSkills = !_selection.ApplyHeroAndSkills; RebuildPreview(); });
            _togStarsBtn = UiPrimitives.CreateButton("TogStars", togRow, string.Empty, 12f, UiTheme.PrimaryFill, UiTheme.PrimaryHover, UiTheme.BorderSubtle, delegate { _selection.ApplyConstellations = !_selection.ApplyConstellations; RebuildPreview(); });
            _togDejavuBtn = UiPrimitives.CreateButton("TogDejavu", togRow, string.Empty, 12f, UiTheme.PrimaryFill, UiTheme.PrimaryHover, UiTheme.BorderSubtle, delegate { _selection.ApplyDejavu = !_selection.ApplyDejavu; RebuildPreview(); });
            _togBansBtn = UiPrimitives.CreateButton("TogBans", togRow, string.Empty, 12f, UiTheme.PrimaryFill, UiTheme.PrimaryHover, UiTheme.BorderSubtle, delegate { _selection.ApplyObliterationBans = !_selection.ApplyObliterationBans; RebuildPreview(); });
            _togLucidsBtn = UiPrimitives.CreateButton("TogLucids", togRow, string.Empty, 12f, UiTheme.PrimaryFill, UiTheme.PrimaryHover, UiTheme.BorderSubtle, delegate { _selection.ApplyLucidDreams = !_selection.ApplyLucidDreams; RebuildPreview(); });
            _togCosmeticsBtn = UiPrimitives.CreateButton("TogCos", togRow, string.Empty, 12f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, delegate { _selection.ApplyCosmetics = !_selection.ApplyCosmetics; RebuildPreview(); });

            // Diff Scroll Area
            Image diffPanel = UiPrimitives.CreatePanel("DiffPanel", _root, UiTheme.PanelBg, UiTheme.BorderSubtle, false);
            UiPrimitives.StretchFill(diffPanel.rectTransform, 0f, 206f, 0f, 48f);
            ScrollRect scroll = UiPrimitives.CreateVerticalScrollView("DiffScroll", diffPanel.transform, 4f, out _diffContent);
            UiPrimitives.StretchFill((RectTransform)scroll.transform, 6f, 6f, 6f, 6f);

            // Bottom Apply / Save / Pin bar
            RectTransform bottomRow = UiPrimitives.CreateRect("BottomActions", _root);
            bottomRow.anchorMin = new Vector2(0f, 0f);
            bottomRow.anchorMax = new Vector2(1f, 0f);
            bottomRow.pivot = new Vector2(0.5f, 0f);
            bottomRow.anchoredPosition = Vector2.zero;
            bottomRow.sizeDelta = new Vector2(0f, 40f);
            HorizontalLayoutGroup bhlg = bottomRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            bhlg.spacing = 8f;
            bhlg.childControlWidth = true;
            bhlg.childControlHeight = true;
            bhlg.childForceExpandWidth = true;
            bhlg.childForceExpandHeight = true;

            _applyBtn = UiPrimitives.CreateButton("ApplyBtn", bottomRow, string.Empty, 14f, UiTheme.PrimaryFill, UiTheme.PrimaryHover, UiTheme.BorderGold, OnApplyClicked);
            _saveToPresetsBtn = UiPrimitives.CreateButton("SavePresetBtn", bottomRow, string.Empty, 13.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, OnSavePresetClicked);
            _extractLobbyBtn = UiPrimitives.CreateButton("ExtractLobbyBtn", bottomRow, string.Empty, 13.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderBright, OnExtractLobbyFromRun);
            _pinChecklistBtn = UiPrimitives.CreateButton("PinChecklistBtn", bottomRow, string.Empty, 13.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderGold, OnPinChecklistClicked);
        }

        public void OnShow()
        {
            Refresh();
        }

        public void RefreshLocalization()
        {
            TMP_Text ph = _codeInput.placeholder as TMP_Text;
            if (ph != null)
            {
                ph.text = Loc.T("粘贴包含 SC1-L-... 或 SC1-R-... 的聊天记录/攻略文案（自动提取构筑码）...", "Paste any QQ/Bilibili/Discord message containing SC1-L-... or SC1-R-... (auto-extracted)...");
            }
            UiPrimitives.SetButtonLabel(_pasteDecodeBtn, Loc.T("从剪贴板解析", "Paste & Decode"));
            UiPrimitives.SetButtonLabel(_decodeBtn, Loc.T("解析输入框", "Decode Box"));
            UiPrimitives.SetButtonLabel(_exportLobbyBtn, Loc.T("导出大厅码(L)", "Export Lobby (L)"));
            UiPrimitives.SetButtonLabel(_exportRunBtn, Loc.T("导出单局码(R)", "Export Run (R)"));
            UiPrimitives.SetButtonLabel(_copyPlainCardBtn, Loc.T("纯文本卡", "Plain Card"));
            UiPrimitives.SetButtonLabel(_copyMdCardBtn, Loc.T("Markdown卡", "Markdown"));
            UiPrimitives.SetButtonLabel(_copyBbCardBtn, Loc.T("Steam BBCode", "BBCode"));
            UiPrimitives.SetButtonLabel(_saveToPresetsBtn, Loc.T("存入预设库", "Save to Presets"));
            UiPrimitives.SetButtonLabel(_extractLobbyBtn, Loc.T("转为大厅预设", "Extract Lobby Preset"));
            UiPrimitives.SetButtonLabel(_pinChecklistBtn, Loc.T("置顶为局内清单", "Pin Build Checklist"));
            RefreshToggleVisuals();
        }

        public void Refresh()
        {
            RefreshToggleVisuals();
            if (_activePreset != null)
            {
                RebuildPreview();
            }
            else if (_activeRunSnap != null)
            {
                RenderRunSnapshotPreview(_activeRunSnap);
            }
            else
            {
                _parseStatusText.text = Loc.T("支持一键导出 SC1-L（大厅配装）与 SC1-R（单局完整构筑），或粘贴他人代码查看智能差异预览。", "Export SC1-L (Lobby) / SC1-R (Run) codes, or paste a shared code for Smart Diff Preview.");
                UiPrimitives.ClearChildren(_diffContent);
                UpdateBottomButtons();
            }
        }

        public void LoadPresetForPreview(LobbyPresetData preset)
        {
            _activeRunSnap = null;
            _activePreset = preset != null ? preset.Clone() : null;
            if (_activePreset != null)
            {
                bool incCos = _mod.Config != null && _mod.Config.IncludeCosmeticsOnExport;
                _lastEncodedCode = BuildCodeCodec.EncodeLobbyPreset(_activePreset, incCos);
                _codeInput.text = _lastEncodedCode;
            }
            RebuildPreview();
        }

        public void DisplayExportOutput(string code, string card)
        {
            _lastEncodedCode = code ?? string.Empty;
            _codeInput.text = !string.IsNullOrEmpty(card) ? card : _lastEncodedCode;
            if (!string.IsNullOrEmpty(code)) DecodeAndPreview(code);
        }

        public void DecodeAndPreview(string rawText)
        {
            BuildCodeDecodeResult res = BuildCodeCodec.Decode(rawText);
            if (!res.IsOk)
            {
                _activePreset = null;
                _activeRunSnap = null;
                _activePlan = null;
                _parseStatusText.text = "<color=#EE606C>" + FormatDecodeError(res) + "</color>";
                UiPrimitives.ClearChildren(_diffContent);
                UpdateBottomButtons();
                return;
            }

            _lastEncodedCode = res.ExtractedCode;
            if (res.Kind == BuildCodeKind.Lobby && res.LobbyPreset != null)
            {
                _activePreset = res.LobbyPreset;
                _activeRunSnap = null;
                RebuildPreview();
            }
            else if (res.Kind == BuildCodeKind.Run && res.RunSnapshot != null)
            {
                _activeRunSnap = res.RunSnapshot;
                _activePreset = null;
                _activePlan = null;
                RenderRunSnapshotPreview(_activeRunSnap);
            }
        }

        private void OnPasteAndDecode()
        {
            string clip;
            if (!ReflectionHelper.TryReadClipboard(out clip) || string.IsNullOrWhiteSpace(clip))
            {
                _mod.SetStatus(Loc.T("剪贴板为空或当前环境不支持读取剪贴板。", "Clipboard is empty or unavailable."));
                return;
            }
            _codeInput.text = clip;
            DecodeAndPreview(clip);
        }

        private void OnExportLobbyCode()
        {
            bool incCos = _mod.Config != null && _mod.Config.IncludeCosmeticsOnExport;
            LobbyPresetData preset = _mod.Lobby.CaptureCurrentLobbyPreset(string.Empty, incCos);
            if (preset == null)
            {
                _mod.SetStatus(Loc.T("请先进入大厅再导出大厅配装码。", "Enter Lobby first to export SC1-L Lobby code."));
                return;
            }
            string code = BuildCodeCodec.EncodeLobbyPreset(preset, incCos);
            _activePreset = preset;
            _activeRunSnap = null;
            _lastEncodedCode = code;
            _codeInput.text = code;
            bool copied = ReflectionHelper.CopyToClipboard(code);
            _mod.SetStatus(copied
                ? string.Format(Loc.T("已导出并复制大厅配装码 SC1-L（{0} 字符）。", "Exported & copied SC1-L code ({0} chars)."), code.Length)
                : Loc.T("已生成大厅配装码（请从上方输入框手动复制）。", "Generated SC1-L code (copy from text box above)."));
            RebuildPreview();
        }

        private void OnExportRunCode()
        {
            RunSnapshotData snap = MidRunBuildInspector.CaptureLocalRunSnapshot();
            if (snap == null)
            {
                _mod.SetStatus(Loc.T("当前不在对局中；可在“生涯与历史”中导出任意历史对局码。", "Not in an active run; export past runs from Career tab."));
                return;
            }
            string code = BuildCodeCodec.EncodeRunSnapshot(snap);
            _activeRunSnap = snap;
            _activePreset = null;
            _activePlan = null;
            _lastEncodedCode = code;
            _codeInput.text = code;
            bool copied = ReflectionHelper.CopyToClipboard(code);
            _mod.SetStatus(copied
                ? string.Format(Loc.T("已导出并复制单局构筑码 SC1-R（{0} 字符）。", "Exported & copied SC1-R code ({0} chars)."), code.Length)
                : Loc.T("已生成单局构筑码（请从上方输入框手动复制）。", "Generated SC1-R code (copy from text box above)."));
            RenderRunSnapshotPreview(snap);
        }

        private void ExportCard(BuildCardFormat fmt)
        {
            string card = string.Empty;
            if (_activeRunSnap != null)
            {
                string code = BuildCodeCodec.EncodeRunSnapshot(_activeRunSnap);
                card = BuildCardFormatter.FormatRunCard(_activeRunSnap, code, fmt, GameLocalizationBridge.Shared, GameLocalizationBridge.CreateLocalizedCardLabels());
            }
            else if (_activePreset != null)
            {
                bool incCos = _mod.Config != null && _mod.Config.IncludeCosmeticsOnExport;
                string code = BuildCodeCodec.EncodeLobbyPreset(_activePreset, incCos);
                card = BuildCardFormatter.FormatLobbyCard(_activePreset, code, fmt, GameLocalizationBridge.Shared, GameLocalizationBridge.CreateLocalizedCardLabels());
            }
            else
            {
                _mod.SetStatus(Loc.T("请先导出或解析一套构筑，再生成图文卡。", "Export or decode a build first before generating a Build Card."));
                return;
            }

            bool copied = ReflectionHelper.CopyToClipboard(card);
            if (!copied) _codeInput.text = card;
            _mod.SetStatus(copied
                ? Loc.T("已复制多语言图文构筑卡到剪贴板。", "Copied localized Build Card to clipboard.")
                : Loc.T("已生成图文构筑卡到输入框。", "Rendered Build Card into input box."));
        }

        private void RebuildPreview()
        {
            RefreshToggleVisuals();
            UiPrimitives.ClearChildren(_diffContent);

            if (_activePreset == null)
            {
                _activePlan = null;
                UpdateBottomButtons();
                return;
            }

            _activePlan = _mod.Lobby.BuildImportPreview(_activePreset, _selection);
            string heroName = GameLocalizationBridge.Shared.GetHeroName(_activePreset.HeroKey);
            string title = string.IsNullOrEmpty(_activePreset.Name) ? heroName : (_activePreset.Name + " (" + heroName + ")");
            _parseStatusText.text = string.Format(
                Loc.T("[SC1-L] {0}  ·  <color=#5EE09C>就绪 {1}</color>  <color=#74D6FF>降级 {2}</color>  <color=#F6B64C>跳过 {3}</color>  <color=#EE606C>阻断 {4}</color>",
                      "[SC1-L] {0}  ·  <color=#5EE09C>Ready {1}</color>  <color=#74D6FF>LocalLv {2}</color>  <color=#F6B64C>Skipped {3}</color>  <color=#EE606C>Fatal {4}</color>"),
                title,
                _activePlan.ReadyCount,
                _activePlan.DowngradedCount,
                _activePlan.SkippedCount,
                _activePlan.FatalCount);

            for (int i = 0; i < _activePlan.Entries.Count; i++)
            {
                AddDiffRow(_activePlan.Entries[i]);
            }

            UpdateBottomButtons();
        }

        private void RenderRunSnapshotPreview(RunSnapshotData run)
        {
            UiPrimitives.ClearChildren(_diffContent);
            string heroName = GameLocalizationBridge.Shared.GetHeroName(run.HeroKey);
            _parseStatusText.text = string.Format(
                Loc.T("[SC1-R 单局快照] {0} Lv.{1} · 迷失域 {2} · 记忆 {3} · 精粹 {4}",
                      "[SC1-R Snapshot] {0} Lv.{1} · Limbo {2} · Memories {3} · Essences {4}"),
                heroName, run.HeroLevel, run.LimboDepth, run.Skills.Count, run.Gems.Count);

            string previewText = BuildCardFormatter.FormatRunCard(
                run,
                string.Empty,
                BuildCardFormat.Plain,
                GameLocalizationBridge.Shared,
                GameLocalizationBridge.CreateLocalizedCardLabels());
            TextMeshProUGUI body = UiPrimitives.CreateText("RunPreview", _diffContent, previewText, 13.5f, UiTheme.TextPrimary, TextAlignmentOptions.TopLeft, false);
            body.overflowMode = TextOverflowModes.Overflow;
            UpdateBottomButtons();
        }

        private void AddDiffRow(ImportDiffEntry e)
        {
            Color col = UiTheme.GetDiffStatusColor(e.Status);
            Image row = UiPrimitives.CreatePanel("DiffRow", _diffContent, UiTheme.CardBg, new Color(col.r, col.g, col.b, 0.45f), false);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 32f;

            string itemDisplay = string.IsNullOrEmpty(e.ItemKey) ? string.Empty : GameLocalizationBridge.Shared.GetItemName(e.ItemKey);
            string desc = DescribeDiffDetail(e, itemDisplay);
            string hex = ColorUtility.ToHtmlStringRGB(col);
            string badge = UiTheme.GetDiffBadgeTag(e.Status);

            TextMeshProUGUI txt = UiPrimitives.CreateText(
                "Txt",
                row.transform,
                "<color=#" + hex + "><b>[" + badge + "]</b></color>  " + desc,
                13f,
                UiTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft,
                false);
            UiPrimitives.StretchFill(txt.rectTransform, 10f, 2f, 10f, 2f);
        }

        private static string DescribeDiffDetail(ImportDiffEntry e, string itemName)
        {
            switch (e.DetailCode)
            {
                case "not_in_lobby": return Loc.T("当前不在大厅：可先存入预设库，进入大厅后再应用。", "Not in Lobby: save to Presets now and apply once in Lobby.");
                case "game_starting": return Loc.T("对局正在启动，配装已锁定。", "Match is starting; loadouts are locked.");
                case "player_ready": return Loc.T("当前处于已准备状态：点击“取消准备并应用”即可继续。", "Currently Ready: click 'Unready & Apply' to proceed.");
                case "unknown_hero": return string.Format(Loc.T("未知旅行者：{0}", "Unknown Traveler: {0}"), e.ItemKey);
                case "locked_hero": return string.Format(Loc.T("旅行者尚未解锁：{0}", "Traveler is locked: {0}"), itemName);
                case "hero_ready": return string.Format(Loc.T("旅行者：{0}", "Traveler: {0}"), itemName);
                case "skill_ready": return string.Format(Loc.T("初始记忆：{0}", "Traveler Memory: {0}"), itemName);
                case "locked_traveler_skill": return string.Format(Loc.T("未解锁记忆（已跳过）：{0}", "Locked Memory (skipped): {0}"), itemName);
                case "unknown_traveler_skill": return string.Format(Loc.T("不匹配的记忆（已跳过）：{0}", "Unknown Memory (skipped): {0}"), e.ItemKey);
                case "star_ready": return string.Format(Loc.T("星座：{0} (Lv.{1}/{2})", "Star: {0} (Lv.{1}/{2})"), itemName, e.ExtraIntA, e.ExtraIntB);
                case "star_local_level": return string.Format(Loc.T("星座按本地等级生效：{0} (Lv.{1}/{2})", "Star uses local level: {0} (Lv.{1}/{2})"), itemName, e.ExtraIntA, e.ExtraIntB);
                case "locked_star": return string.Format(Loc.T("未解锁星座（已跳过）：{0}", "Locked Star (skipped): {0}"), itemName);
                case "slot_cap_overflow": return string.Format(Loc.T("星座槽位不足（已跳过，需第{1}槽/已有{2}槽）：{0}", "Star slot cap overflow (skipped, need #{1}/have {2}): {0}"), itemName, e.ExtraIntA, e.ExtraIntB);
                case "incompatible_star": return string.Format(Loc.T("星座与当前记忆不兼容（已跳过）：{0}", "Incompatible Star (skipped): {0}"), itemName);
                case "wrong_hero_star": return string.Format(Loc.T("跨角色专属星座（已跳过）：{0}", "Wrong-Traveler Star (skipped): {0}"), itemName);
                case "duplicate_star": return string.Format(Loc.T("重复星座（已跳过）：{0}", "Duplicate Star (skipped): {0}"), itemName);
                case "unknown_star": return string.Format(Loc.T("未知星座资源（已跳过）：{0}", "Unknown Star asset (skipped): {0}"), e.ItemKey);
                case "host_only_bans": return string.Format(Loc.T("房主专属：客机已安全跳过 {0} 项湮灭禁用。", "Host-only: safely skipped {0} Obliteration bans as guest."), e.ExtraIntA);
                case "ban_ready": return string.Format(Loc.T("湮灭禁用：{0}", "Obliteration Ban: {0}"), itemName);
                case "obliteration_slot_cap": return string.Format(Loc.T("湮灭槽位不足（已跳过）：{0}", "Obliteration slot cap reached (skipped): {0}"), itemName);
                case "dejavu_clear": return Loc.T("既视感：清空当前既视感", "Deja Vu: Clear active Deja Vu");
                case "dejavu_ready": return string.Format(Loc.T("既视感：{0}（费用 {1} 星尘）", "Deja Vu: {0} (Cost {1} Stardust)"), itemName, e.ExtraIntA);
                case "dejavu_disabled_by_room": return string.Format(Loc.T("房间规则禁止既视感（已跳过）：{0}", "Deja Vu disabled by room/Limbo (skipped): {0}"), itemName);
                case "dejavu_banned": return string.Format(Loc.T("既视感物品已被湮灭禁用（已跳过）：{0}", "Deja Vu item is Obliterated (skipped): {0}"), itemName);
                case "dejavu_locked": return string.Format(Loc.T("未满足既视感解锁条件（需总熟练度50且通关1次，已跳过）：{0}", "Deja Vu locked (needs Mastery 50 + 1 win, skipped): {0}"), itemName);
                case "dejavu_insufficient_stardust": return string.Format(Loc.T("星尘不足（需 {1}，现有 {2}，已跳过）：{0}", "Insufficient Stardust (need {1}, have {2}, skipped): {0}"), itemName, e.ExtraIntA, e.ExtraIntB);
                case "host_only_lucids": return string.Format(Loc.T("房主专属：客机已安全跳过 {0} 项清醒梦。", "Host-only: safely skipped {0} Lucid Dreams as guest."), e.ExtraIntA);
                case "lucid_ready": return string.Format(Loc.T("清醒梦：{0}", "Lucid Dream: {0}"), itemName);
                case "locked_lucid": return string.Format(Loc.T("队伍未解锁清醒梦（已跳过）：{0}", "Unavailable Lucid Dream (skipped): {0}"), itemName);
                case "skin_ready": return string.Format(Loc.T("外观皮肤：{0}", "Skin: {0}"), itemName);
                case "locked_skin": return string.Format(Loc.T("未解锁皮肤（已跳过）：{0}", "Locked Skin (skipped): {0}"), itemName);
                case "accessory_ready": return string.Format(Loc.T("饰品：{0}", "Accessory: {0}"), itemName);
                case "locked_accessory": return string.Format(Loc.T("未解锁饰品（已跳过）：{0}", "Locked Accessory (skipped): {0}"), itemName);
                default: return string.IsNullOrEmpty(itemName) ? e.DetailCode : (itemName + " (" + e.DetailCode + ")");
            }
        }

        private static string FormatDecodeError(BuildCodeDecodeResult res)
        {
            switch (res.Status)
            {
                case BuildCodeDecodeStatus.Empty: return Loc.T("请输入或粘贴构筑代码。", "Please paste a build code first.");
                case BuildCodeDecodeStatus.NotFound: return Loc.T("未在文本中识别到 SC1-L 或 SC1-R 构筑代码。", "No valid SC1-L or SC1-R build code found in text.");
                case BuildCodeDecodeStatus.Truncated: return Loc.T("构筑代码似乎被截断（缺少末尾 8 位校验码）。", "Build code appears truncated (missing 8-char checksum).");
                case BuildCodeDecodeStatus.ChecksumMismatch: return Loc.T("构筑代码校验失败：请检查是否漏字或被聊天软件篡改。", "CRC32 checksum mismatch: code may be corrupted or altered.");
                case BuildCodeDecodeStatus.UnsupportedVersion: return Loc.T("构筑代码版本较新，请升级星轨档案 Mod。", "Newer build code version detected; please update StarChart.");
                case BuildCodeDecodeStatus.SizeLimitExceeded: return Loc.T("构筑代码超出安全体积上限（16 KiB），已拒绝加载。", "Build code exceeds 16 KiB safety cap; rejected.");
                default: return Loc.T("构筑代码格式无效。", "Malformed build code payload.");
            }
        }

        private void OnApplyClicked()
        {
            if (_activePlan == null) return;
            bool unreadyFirst = _activePlan.RequiresUnready;
            _mod.Lobby.BeginApplyPlan(_mod, _activePlan, unreadyFirst, delegate(bool ok, string msg)
            {
                _mod.SetStatus(msg);
                RebuildPreview();
            });
        }

        private void OnSavePresetClicked()
        {
            LobbyPresetData toSave = _activePreset;
            if (toSave == null && _activeRunSnap != null)
            {
                toSave = BuildCodeCodec.ConvertRunToLobbyPreset(_activeRunSnap, _activeRunSnap.Title);
            }
            if (toSave == null) return;
            LobbyPresetData saved = _mod.Presets.SaveOrUpdate(toSave);
            _mod.SetStatus(string.Format(Loc.T("已保存到预设库：{0}", "Saved into Preset Library: {0}"), saved.Name));
        }

        private void OnExtractLobbyFromRun()
        {
            if (_activeRunSnap == null) return;
            LobbyPresetData converted = BuildCodeCodec.ConvertRunToLobbyPreset(_activeRunSnap, _activeRunSnap.Title);
            if (converted != null) LoadPresetForPreview(converted);
        }

        private void OnPinChecklistClicked()
        {
            PlannedBuild planned = null;
            string title = string.Empty;
            string codeToPersist = _lastEncodedCode;

            if (_activePreset != null && _activePreset.Planned != null && !_activePreset.Planned.IsEmpty)
            {
                planned = _activePreset.Planned;
                title = _activePreset.Name;
            }
            else if (_activeRunSnap != null)
            {
                LobbyPresetData conv = BuildCodeCodec.ConvertRunToLobbyPreset(_activeRunSnap, _activeRunSnap.Title);
                if (conv != null)
                {
                    planned = conv.Planned;
                    title = string.IsNullOrEmpty(_activeRunSnap.Title)
                        ? GameLocalizationBridge.Shared.GetHeroName(_activeRunSnap.HeroKey)
                        : _activeRunSnap.Title;
                }
            }

            if (planned == null || planned.IsEmpty)
            {
                _mod.SetStatus(Loc.T("该预设不含局内目标记忆/精粹清单（SC1-R 单局码可直接置顶）。", "This preset has no in-run target checklist (SC1-R snapshots always include one)."));
                return;
            }

            _mod.Unlocks.SetActiveChecklist(planned, title);
            if (_mod.Config != null)
            {
                _mod.Config.ActiveChecklistCode = codeToPersist ?? string.Empty;
                _mod.SaveConfigSilent();
            }
            _mod.SetStatus(string.Format(Loc.T("已置顶局内构筑清单：{0}（按 Shift+F4 随时开关）。", "Pinned mid-run build checklist: {0} (Shift+F4 to toggle)."), title));
        }

        private void RefreshToggleVisuals()
        {
            StyleToggle(_togSkillsBtn, _selection.ApplyHeroAndSkills, Loc.T("角色与记忆", "Hero & Mem"));
            StyleToggle(_togStarsBtn, _selection.ApplyConstellations, Loc.T("星座", "Stars"));
            StyleToggle(_togDejavuBtn, _selection.ApplyDejavu, Loc.T("既视感", "Deja Vu"));
            StyleToggle(_togBansBtn, _selection.ApplyObliterationBans, Loc.T("湮灭禁用", "Bans"));
            StyleToggle(_togLucidsBtn, _selection.ApplyLucidDreams, Loc.T("清醒梦", "Lucids"));
            StyleToggle(_togCosmeticsBtn, _selection.ApplyCosmetics, Loc.T("外观饰品", "Cosmetics"));
        }

        private static void StyleToggle(Button btn, bool on, string label)
        {
            if (btn == null) return;
            UiPrimitives.SetButtonLabel(btn, (on ? "[✓] " : "[ ] ") + label);
            UiPrimitives.SetButtonFill(btn, on ? UiTheme.PrimaryFill : UiTheme.SecondaryFill);
        }

        private void UpdateBottomButtons()
        {
            bool canApplyNow = _activePlan != null && (_activePlan.CanApply || (_activePlan.RequiresUnready && _activePlan.FatalCount == 1));
            _applyBtn.interactable = canApplyNow && !_mod.Lobby.IsApplyInProgress;
            if (_activePlan != null && _activePlan.RequiresUnready && _activePlan.FatalCount == 1)
            {
                UiPrimitives.SetButtonLabel(_applyBtn, Loc.T("取消准备并应用", "Unready & Apply"));
            }
            else if (_activePlan != null && _activePlan.SkippedCount > 0)
            {
                UiPrimitives.SetButtonLabel(_applyBtn, Loc.T("智能部分应用", "Smart Partial Apply"));
            }
            else
            {
                UiPrimitives.SetButtonLabel(_applyBtn, Loc.T("一键应用到大厅", "Apply to Lobby"));
            }

            _saveToPresetsBtn.interactable = _activePreset != null || _activeRunSnap != null;
            _extractLobbyBtn.gameObject.SetActive(_activeRunSnap != null);
            bool hasChecklist = (_activeRunSnap != null) || (_activePreset != null && _activePreset.Planned != null && !_activePreset.Planned.IsEmpty);
            _pinChecklistBtn.interactable = hasChecklist;
        }
    }
}
