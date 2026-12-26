using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsStarChart.Core;
using ShapeOfDreamsStarChart.Lobby;

namespace ShapeOfDreamsStarChart.UI
{
    /// <summary>
    /// Tab 5: Lazy-Loaded Career Analytics &amp; Lossless Unlimited Run Archive Browser.
    /// Zero disk I/O or LINQ runs on Hero Select or Combat; computes lazily only when opened.
    /// </summary>
    internal sealed class CareerTabView : IStarChartTabView
    {
        private readonly ShapeOfDreamsStarChart _mod;
        private readonly Action<string, string> _onShowExport;
        private readonly Action<LobbyPresetData> _onConvertToPreset;

        private RectTransform _root;
        private TextMeshProUGUI _kpiText;
        private Button _subHistoryBtn;
        private Button _subTravelersBtn;
        private Button _subSkillsBtn;
        private Button _subGemsBtn;
        private Button _favOnlyBtn;
        private RectTransform _listContent;
        private TextMeshProUGUI _detailText;
        private Button _copyCodeBtn;
        private Button _copyCardBtn;
        private Button _convertPresetBtn;
        private Button _favRunBtn;

        private int _subViewMode; // 0=History, 1=Travelers, 2=TopSkills, 3=TopGems
        private bool _favOnly;
        private ArchivedRunRecord _selectedRun;

        public RectTransform Root { get { return _root; } }
        public bool IsCapturingHotkey { get { return false; } }

        public CareerTabView(
            ShapeOfDreamsStarChart mod,
            Transform parent,
            Action<string, string> onShowExport,
            Action<LobbyPresetData> onConvertToPreset)
        {
            _mod = mod;
            _onShowExport = onShowExport;
            _onConvertToPreset = onConvertToPreset;
            Build(parent);
        }

        private void Build(Transform parent)
        {
            _root = UiPrimitives.CreateRect("CareerTab", parent);
            UiPrimitives.StretchFill(_root, 0f, 0f, 0f, 0f);

            // KPI Strip
            Image kpiPanel = UiPrimitives.CreatePanel("KpiPanel", _root, UiTheme.PanelBg, UiTheme.BorderGold, false);
            RectTransform kpiRt = kpiPanel.rectTransform;
            kpiRt.anchorMin = new Vector2(0f, 1f);
            kpiRt.anchorMax = new Vector2(1f, 1f);
            kpiRt.pivot = new Vector2(0.5f, 1f);
            kpiRt.anchoredPosition = Vector2.zero;
            kpiRt.sizeDelta = new Vector2(0f, 54f);
            _kpiText = UiPrimitives.CreateText("KpiText", kpiRt, string.Empty, 13.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.StretchFill(_kpiText.rectTransform, 12f, 4f, 12f, 4f);

            // Sub-view strip
            RectTransform subRow = UiPrimitives.CreateRect("CareerSubRow", _root);
            subRow.anchorMin = new Vector2(0f, 1f);
            subRow.anchorMax = new Vector2(1f, 1f);
            subRow.pivot = new Vector2(0.5f, 1f);
            subRow.anchoredPosition = new Vector2(0f, -60f);
            subRow.sizeDelta = new Vector2(0f, 34f);
            HorizontalLayoutGroup hlg = subRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            _subHistoryBtn = UiPrimitives.CreateButton("SubHistory", subRow, string.Empty, 13f, UiTheme.PrimaryFill, UiTheme.PrimaryHover, UiTheme.BorderSubtle, delegate { _subViewMode = 0; Refresh(); });
            _subTravelersBtn = UiPrimitives.CreateButton("SubTravelers", subRow, string.Empty, 13f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, delegate { _subViewMode = 1; Refresh(); });
            _subSkillsBtn = UiPrimitives.CreateButton("SubSkills", subRow, string.Empty, 13f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, delegate { _subViewMode = 2; Refresh(); });
            _subGemsBtn = UiPrimitives.CreateButton("SubGems", subRow, string.Empty, 13f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, delegate { _subViewMode = 3; Refresh(); });
            _favOnlyBtn = UiPrimitives.CreateButton("FavOnly", subRow, string.Empty, 13f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, delegate { _favOnly = !_favOnly; Refresh(); });

            // Left list (55%)
            Image leftPanel = UiPrimitives.CreatePanel("CareerListPanel", _root, UiTheme.PanelBg, UiTheme.BorderSubtle, false);
            RectTransform lRt = leftPanel.rectTransform;
            lRt.anchorMin = new Vector2(0f, 0f);
            lRt.anchorMax = new Vector2(0.55f, 1f);
            lRt.offsetMin = Vector2.zero;
            lRt.offsetMax = new Vector2(-6f, -100f);

            ScrollRect listScroll = UiPrimitives.CreateVerticalScrollView("CareerListScroll", lRt, 5f, out _listContent);
            UiPrimitives.StretchFill((RectTransform)listScroll.transform, 6f, 6f, 6f, 6f);

            // Right detail drawer (45%)
            Image rightPanel = UiPrimitives.CreatePanel("CareerDetailPanel", _root, UiTheme.PanelBg, UiTheme.BorderSubtle, false);
            RectTransform rRt = rightPanel.rectTransform;
            rRt.anchorMin = new Vector2(0.55f, 0f);
            rRt.anchorMax = new Vector2(1f, 1f);
            rRt.offsetMin = new Vector2(6f, 0f);
            rRt.offsetMax = new Vector2(0f, -100f);

            RectTransform detContent;
            ScrollRect detScroll = UiPrimitives.CreateVerticalScrollView("DetailScroll", rRt, 2f, out detContent);
            UiPrimitives.StretchFill((RectTransform)detScroll.transform, 8f, 8f, 8f, 52f);
            _detailText = UiPrimitives.CreateText("DetailText", detContent, string.Empty, 13f, UiTheme.TextPrimary, TextAlignmentOptions.TopLeft, false);
            _detailText.overflowMode = TextOverflowModes.Overflow;

            RectTransform actRow = UiPrimitives.CreateRect("RunActions", rRt);
            actRow.anchorMin = new Vector2(0f, 0f);
            actRow.anchorMax = new Vector2(1f, 0f);
            actRow.pivot = new Vector2(0.5f, 0f);
            actRow.anchoredPosition = new Vector2(0f, 6f);
            actRow.sizeDelta = new Vector2(-16f, 36f);
            HorizontalLayoutGroup ahlg = actRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            ahlg.spacing = 6f;
            ahlg.childControlWidth = true;
            ahlg.childControlHeight = true;
            ahlg.childForceExpandWidth = true;
            ahlg.childForceExpandHeight = true;

            _copyCodeBtn = UiPrimitives.CreateButton("RunCopyCode", actRow, string.Empty, 12.5f, UiTheme.PrimaryFill, UiTheme.PrimaryHover, UiTheme.BorderBright, OnCopyRunCode);
            _copyCardBtn = UiPrimitives.CreateButton("RunCopyCard", actRow, string.Empty, 12.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderGold, OnCopyRunCard);
            _convertPresetBtn = UiPrimitives.CreateButton("RunToPreset", actRow, string.Empty, 12.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, OnConvertRunToPreset);
            _favRunBtn = UiPrimitives.CreateButton("RunFav", actRow, string.Empty, 12.5f, UiTheme.SecondaryFill, UiTheme.SecondaryHover, UiTheme.BorderSubtle, OnToggleFavoriteRun);
        }

        public void OnShow()
        {
            Refresh();
        }

        public void RefreshLocalization()
        {
            UiPrimitives.SetButtonLabel(_subHistoryBtn, Loc.T("对局归档", "Run Archive"));
            UiPrimitives.SetButtonLabel(_subTravelersBtn, Loc.T("旅行者统计", "Travelers"));
            UiPrimitives.SetButtonLabel(_subSkillsBtn, Loc.T("热门记忆", "Top Memories"));
            UiPrimitives.SetButtonLabel(_subGemsBtn, Loc.T("热门精粹", "Top Essences"));
            UiPrimitives.SetButtonLabel(_copyCodeBtn, Loc.T("复制单局码", "Copy SC1-R"));
            UiPrimitives.SetButtonLabel(_copyCardBtn, Loc.T("复制图文卡", "Copy Card"));
            UiPrimitives.SetButtonLabel(_convertPresetBtn, Loc.T("转为大厅预设", "To Preset"));
            UiPrimitives.SetButtonLabel(_favRunBtn, Loc.T("收藏", "Star"));
        }

        public void Refresh()
        {
            UiPrimitives.SetButtonFill(_subHistoryBtn, _subViewMode == 0 ? UiTheme.PrimaryFill : UiTheme.SecondaryFill);
            UiPrimitives.SetButtonFill(_subTravelersBtn, _subViewMode == 1 ? UiTheme.PrimaryFill : UiTheme.SecondaryFill);
            UiPrimitives.SetButtonFill(_subSkillsBtn, _subViewMode == 2 ? UiTheme.PrimaryFill : UiTheme.SecondaryFill);
            UiPrimitives.SetButtonFill(_subGemsBtn, _subViewMode == 3 ? UiTheme.PrimaryFill : UiTheme.SecondaryFill);
            UiPrimitives.SetButtonLabel(_favOnlyBtn, _favOnly ? Loc.T("★ 仅收藏", "★ Favs") : Loc.T("☆ 全部归档", "☆ All Runs"));
            UiPrimitives.SetButtonFill(_favOnlyBtn, _favOnly ? UiTheme.PrimaryFill : UiTheme.SecondaryFill);

            CareerSummary summary = _mod.Archive.GetCareerSummaryLazy();
            _kpiText.text = string.Format(
                Loc.T("总对局 <b>{0}</b>  ·  胜率 <color=#5EE09C><b>{1:0.0}%</b></color>  ·  最高迷失域 <color=#F4CC72><b>{2}</b></color>  ·  纯白 <b>{3}</b> / 无星 <color=#B694FF><b>{4}</b></color>  ·  无损归档 <b>{5}</b> 局  ·  总时长 <b>{6:0.0}h</b>",
                      "Runs <b>{0}</b>  ·  WinRate <color=#5EE09C><b>{1:0.0}%</b></color>  ·  Best Limbo <color=#F4CC72><b>{2}</b></color>  ·  PureWhite <b>{3}</b> / Starless <color=#B694FF><b>{4}</b></color>  ·  Archived <b>{5}</b>  ·  Playtime <b>{6:0.0}h</b>"),
                summary.TotalRuns,
                summary.OverallWinRate * 100f,
                summary.BestLimboDepth,
                summary.PureWhiteCount,
                summary.StarlessPathCount,
                summary.ArchivedRunCount,
                summary.TotalPlayTimeMinutes / 60.0);

            UiPrimitives.ClearChildren(_listContent);
            if (_subViewMode == 0) RenderRunHistoryList();
            else if (_subViewMode == 1) RenderTravelersList(summary.Travelers);
            else if (_subViewMode == 2) RenderItemsList(summary.TopSkills, false);
            else RenderItemsList(summary.TopGems, true);

            RenderSelectedRunDetail();
        }

        private void RenderRunHistoryList()
        {
            List<ArchivedRunRecord> runs = _mod.Archive.GetArchivedRunsLazy();
            int rendered = 0;
            for (int i = 0; i < runs.Count && rendered < 120; i++)
            {
                ArchivedRunRecord r = runs[i];
                if (_favOnly && !r.Favorite) continue;
                if (_selectedRun == null) _selectedRun = r;

                ArchivedPlayerBuild me = r.GetLocalOrFirstPlayer();
                string heroName = me != null ? GameLocalizationBridge.Shared.GetHeroName(me.HeroKey) : "?";
                string outcomeTag = FormatOutcomeTag(r.Outcome);
                string limboPart = r.LimboDepth > 0 ? (" L" + r.LimboDepth) : string.Empty;
                string favStar = r.Favorite ? "<color=#F4CC72>★ </color>" : string.Empty;
                bool selected = _selectedRun != null && string.Equals(_selectedRun.RunId, r.RunId, StringComparison.Ordinal);

                ArchivedRunRecord captured = r;
                Button btn = UiPrimitives.CreateButton(
                    "Run_" + i,
                    _listContent,
                    string.Empty,
                    12.5f,
                    selected ? UiTheme.CardSelected : UiTheme.CardBg,
                    UiTheme.CardHover,
                    selected ? UiTheme.BorderGold : UiTheme.BorderSubtle,
                    delegate { _selectedRun = captured; Refresh(); });
                btn.gameObject.AddComponent<LayoutElement>().preferredHeight = 44f;

                TMP_Text old = btn.GetComponentInChildren<TMP_Text>(true);
                if (old != null) old.text = string.Empty;

                string rowLabel = favStar + "<b>" + heroName + "</b>" + limboPart + "  ·  " + outcomeTag +
                                  "  <color=#B4C2DC>(" + BuildCardFormatter.FormatDuration(r.ElapsedSeconds) + " · W" + r.VisitedWorlds + ")</color>";
                TextMeshProUGUI txt = UiPrimitives.CreateText("RowTxt", btn.transform, rowLabel, 13f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
                UiPrimitives.StretchFill(txt.rectTransform, 10f, 2f, 10f, 2f);
                rendered++;
            }

            if (rendered == 0)
            {
                TextMeshProUGUI empty = UiPrimitives.CreateText("NoRuns", _listContent, Loc.T("暂无归档对局记录。完成任意对局后将自动无损归档。", "No archived runs yet. Finished runs are archived losslessly."), 13.5f, UiTheme.TextMuted, TextAlignmentOptions.Center, false);
                empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 52f;
            }
        }

        private void RenderTravelersList(List<TravelerCareerRow> rows)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                TravelerCareerRow r = rows[i];
                Image card = UiPrimitives.CreatePanel("Tr_" + r.HeroKey, _listContent, UiTheme.CardBg, UiTheme.BorderSubtle, false);
                card.gameObject.AddComponent<LayoutElement>().preferredHeight = 46f;
                string heroName = GameLocalizationBridge.Shared.GetHeroName(r.HeroKey);
                string line = string.Format(
                    Loc.T("<b>{0}</b>  Lv.{1}  ·  {2} 局 / 胜率 <color=#5EE09C>{3:0.0}%</color>  ·  最高迷失域 <color=#F4CC72>{4}</color>  ·  {5:0.0}h",
                          "<b>{0}</b>  Lv.{1}  ·  {2} runs / <color=#5EE09C>{3:0.0}%</color> WR  ·  Limbo <color=#F4CC72>{4}</color>  ·  {5:0.0}h"),
                    heroName, r.MasteryLevel, r.LifetimePlays, r.LifetimeWinRate * 100f, r.BestLimboDepth, r.PlayTimeMinutes / 60.0);
                TextMeshProUGUI txt = UiPrimitives.CreateText("Txt", card.transform, line, 13f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
                UiPrimitives.StretchFill(txt.rectTransform, 10f, 2f, 10f, 2f);
            }
        }

        private void RenderItemsList(List<ItemCareerRow> rows, bool isGem)
        {
            int cap = Math.Min(rows.Count, 50);
            for (int i = 0; i < cap; i++)
            {
                ItemCareerRow r = rows[i];
                Image card = UiPrimitives.CreatePanel("It_" + i, _listContent, UiTheme.CardBg, UiTheme.BorderSubtle, false);
                card.gameObject.AddComponent<LayoutElement>().preferredHeight = 38f;
                string name = isGem ? GameLocalizationBridge.Shared.GetGemName(r.ItemKey) : GameLocalizationBridge.Shared.GetSkillName(r.ItemKey);
                string line = string.Format(
                    Loc.T("#{0}  <b>{1}</b>  ·  出场 {2}  ·  胜率 <color=#5EE09C>{3:0.0}%</color>  ·  强化 {4}",
                          "#{0}  <b>{1}</b>  ·  Picks {2}  ·  WR <color=#5EE09C>{3:0.0}%</color>  ·  Upgrades {4}"),
                    i + 1, name, r.PlayCount, r.WinRate * 100f, r.Upgrades);
                TextMeshProUGUI txt = UiPrimitives.CreateText("Txt", card.transform, line, 12.8f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
                UiPrimitives.StretchFill(txt.rectTransform, 10f, 2f, 10f, 2f);
            }
        }

        private void RenderSelectedRunDetail()
        {
            bool has = _selectedRun != null;
            _copyCodeBtn.interactable = has;
            _copyCardBtn.interactable = has;
            _convertPresetBtn.interactable = has;
            _favRunBtn.interactable = has;

            if (!has)
            {
                _detailText.text = Loc.T("从左侧选择任意归档对局查看完整记忆、精粹与星座快照，并一键导出 SC1-R 代码或转为大厅预设。", "Select an archived run on the left to inspect its full build and export SC1-R codes or convert to a Lobby Preset.");
                return;
            }

            RunSnapshotData snap = _selectedRun.ToRunSnapshot(-1);
            if (snap == null)
            {
                _detailText.text = string.Empty;
                return;
            }
            _detailText.text = BuildCardFormatter.FormatRunCard(
                snap,
                string.Empty,
                BuildCardFormat.Plain,
                GameLocalizationBridge.Shared,
                GameLocalizationBridge.CreateLocalizedCardLabels());
        }

        private void OnCopyRunCode()
        {
            if (_selectedRun == null) return;
            RunSnapshotData snap = _selectedRun.ToRunSnapshot(-1);
            if (snap == null) return;
            string code = BuildCodeCodec.EncodeRunSnapshot(snap);
            if (ReflectionHelper.CopyToClipboard(code))
            {
                _mod.SetStatus(Loc.T("已复制该历史对局的 SC1-R 构筑代码。", "Copied archived run SC1-R code."));
            }
            else if (_onShowExport != null)
            {
                _onShowExport(code, string.Empty);
            }
        }

        private void OnCopyRunCard()
        {
            if (_selectedRun == null) return;
            RunSnapshotData snap = _selectedRun.ToRunSnapshot(-1);
            if (snap == null) return;
            string code = BuildCodeCodec.EncodeRunSnapshot(snap);
            BuildCardFormat fmt = _mod.Config != null ? _mod.Config.DefaultCardFormat : BuildCardFormat.Plain;
            string card = BuildCardFormatter.FormatRunCard(snap, code, fmt, GameLocalizationBridge.Shared, GameLocalizationBridge.CreateLocalizedCardLabels());
            if (ReflectionHelper.CopyToClipboard(card))
            {
                _mod.SetStatus(Loc.T("已复制该历史对局的多语言图文构筑卡。", "Copied archived run Build Card."));
            }
            else if (_onShowExport != null)
            {
                _onShowExport(code, card);
            }
        }

        private void OnConvertRunToPreset()
        {
            if (_selectedRun == null) return;
            RunSnapshotData snap = _selectedRun.ToRunSnapshot(-1);
            if (snap == null) return;
            LobbyPresetData preset = BuildCodeCodec.ConvertRunToLobbyPreset(snap, GameLocalizationBridge.Shared.GetHeroName(snap.HeroKey) + " L" + snap.LimboDepth);
            if (preset != null && _onConvertToPreset != null)
            {
                _onConvertToPreset(preset);
            }
        }

        private void OnToggleFavoriteRun()
        {
            if (_selectedRun == null) return;
            _mod.Archive.Store.ToggleFavorite(_selectedRun.RunId);
            _selectedRun.Favorite = !_selectedRun.Favorite;
            Refresh();
        }

        private static string FormatOutcomeTag(RunOutcome o)
        {
            switch (o)
            {
                case RunOutcome.PureWhiteDream: return "<color=#5EE09C>" + Loc.T("纯白通关", "Pure White") + "</color>";
                case RunOutcome.StarlessPath: return "<color=#B694FF>" + Loc.T("无星通关", "Starless Path") + "</color>";
                case RunOutcome.GameOver: return "<color=#EE606C>" + Loc.T("败北", "Defeat") + "</color>";
                case RunOutcome.Conceded: return "<color=#92A2C0>" + Loc.T("放弃", "Conceded") + "</color>";
                default: return "<color=#92A2C0>" + Loc.T("未知", "Unknown") + "</color>";
            }
        }
    }
}
