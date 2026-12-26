using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsStarChart.Core;
using ShapeOfDreamsStarChart.Lobby;
using ShapeOfDreamsStarChart.Run;

namespace ShapeOfDreamsStarChart.UI
{
    /// <summary>
    /// Non-blocking, click-through mid-run overlay (Shift+F4) showing:
    /// 1) Pinned Build Checklist (target Memories &amp; Essences from SC1-L/SC1-R)
    /// 2) 1-5 Pinned Unlock / Reverie / Secret Boss Goals
    /// 3) Transient Compendium Discovery / Achievement Completion Toasts
    /// Strictly zero native View cloning; never blocks gameplay input.
    /// </summary>
    internal sealed class PinnedTrackerOverlay : IDisposable
    {
        private readonly ShapeOfDreamsStarChart _mod;
        private GameObject _canvasObj;
        private RectTransform _panelRt;
        private CanvasGroup _panelGroup;
        private TextMeshProUGUI _titleText;
        private TextMeshProUGUI _bodyText;
        private RectTransform _toastRt;
        private TextMeshProUGUI _toastText;

        private int _lastSeenVersion = -1;
        private bool _visible = true;
        private bool _disposed;

        public bool IsVisible { get { return _visible; } }

        public PinnedTrackerOverlay(ShapeOfDreamsStarChart mod)
        {
            _mod = mod;
            _visible = mod.Config == null || mod.Config.OverlayVisible;
        }

        public void Initialize()
        {
            GameObject root = new GameObject("StarChart_PinnedOverlayCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            UnityEngine.Object.DontDestroyOnLoad(root);
            Canvas cv = root.GetComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceOverlay;
            cv.sortingOrder = 920;
            CanvasScaler cs = root.GetComponent<CanvasScaler>();
            cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            cs.referenceResolution = new Vector2(1920f, 1080f);
            cs.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            cs.matchWidthOrHeight = 0.5f;
            _canvasObj = root;

            Image card = UiPrimitives.CreatePanel("PinnedCard", root.transform, UiTheme.OverlayBg, UiTheme.BorderSubtle, false);
            _panelRt = card.rectTransform;
            _panelRt.anchorMin = new Vector2(1f, 0.5f);
            _panelRt.anchorMax = new Vector2(1f, 0.5f);
            _panelRt.pivot = new Vector2(1f, 0.5f);
            _panelRt.anchoredPosition = new Vector2(-18f, 40f);
            _panelRt.sizeDelta = new Vector2(300f, 220f);
            _panelGroup = _panelRt.gameObject.AddComponent<CanvasGroup>();
            _panelGroup.interactable = false;
            _panelGroup.blocksRaycasts = false;

            VerticalLayoutGroup vlg = _panelRt.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(10, 10, 8, 8);
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter csf = _panelRt.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _titleText = UiPrimitives.CreateText("Title", _panelRt, string.Empty, 14f, UiTheme.AccentGold, TextAlignmentOptions.Left, true);
            _bodyText = UiPrimitives.CreateText("Body", _panelRt, string.Empty, 12.5f, UiTheme.TextPrimary, TextAlignmentOptions.TopLeft, false);
            _bodyText.overflowMode = TextOverflowModes.Overflow;

            // Transient toast banner (Top-Right below header)
            Image toastImg = UiPrimitives.CreatePanel("ToastCard", root.transform, UiTheme.PanelBg, UiTheme.BorderGold, false);
            _toastRt = toastImg.rectTransform;
            _toastRt.anchorMin = new Vector2(1f, 1f);
            _toastRt.anchorMax = new Vector2(1f, 1f);
            _toastRt.pivot = new Vector2(1f, 1f);
            _toastRt.anchoredPosition = new Vector2(-20f, -92f);
            _toastRt.sizeDelta = new Vector2(320f, 58f);
            CanvasGroup tcg = _toastRt.gameObject.AddComponent<CanvasGroup>();
            tcg.interactable = false;
            tcg.blocksRaycasts = false;

            _toastText = UiPrimitives.CreateText("ToastText", _toastRt, string.Empty, 13.5f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, false);
            UiPrimitives.StretchFill(_toastText.rectTransform, 12f, 6f, 12f, 6f);
            _toastRt.gameObject.SetActive(false);
            _panelRt.gameObject.SetActive(false);
        }

        public void Toggle()
        {
            _visible = !_visible;
            if (_mod.Config != null)
            {
                _mod.Config.OverlayVisible = _visible;
                _mod.SaveConfigSilent();
            }
            _lastSeenVersion = -1;
            _mod.SetStatus(_visible
                ? Loc.T("已显示局内星轨追踪面板。", "Shown mid-run StarChart tracker overlay.")
                : Loc.T("已隐藏局内星轨追踪面板。", "Hidden mid-run StarChart tracker overlay."));
        }

        public void RefreshLocalization()
        {
            _lastSeenVersion = -1;
        }

        public void Tick()
        {
            if (_disposed || _canvasObj == null || _mod.Unlocks == null) return;

            bool inRun = MidRunBuildInspector.IsInActiveRun();
            bool hideForBoss = _mod.Config != null && _mod.Config.OverlayHideInBossCombat && IsBossCombatActive();
            bool hubOpen = _mod.Window != null && _mod.Window.IsOpen;

            // Update toast regardless of pinned panel visibility
            IList<LiveToastItem> toasts = _mod.Unlocks.ActiveToasts;
            if (toasts != null && toasts.Count > 0)
            {
                LiveToastItem top = toasts[toasts.Count - 1];
                string hex = top.IsCompletion ? "#5EE09C" : "#F4CC72";
                _toastText.text = "<color=" + hex + "><b>" + top.Title + "</b></color>\n" + top.Subtitle;
                _toastRt.gameObject.SetActive(true);
            }
            else
            {
                _toastRt.gameObject.SetActive(false);
            }

            if (!inRun || !_visible || hideForBoss || hubOpen)
            {
                _panelRt.gameObject.SetActive(false);
                return;
            }

            if (_lastSeenVersion == _mod.Unlocks.Version) return;
            _lastSeenVersion = _mod.Unlocks.Version;

            ChecklistEvaluation eval = _mod.Unlocks.ActiveChecklistEval;
            IList<TrackedGoalState> pinned = _mod.Unlocks.PinnedGoals;

            bool hasChecklist = eval != null && eval.TotalItems > 0;
            bool hasGoals = pinned != null && pinned.Count > 0;
            if (!hasChecklist && !hasGoals)
            {
                _panelRt.gameObject.SetActive(false);
                return;
            }

            _titleText.text = Loc.T("★ 星轨追踪", "★ StarChart Tracker") + "  <size=11><color=#7C8CAA>[Shift+F4]</color></size>";
            StringBuilder sb = new StringBuilder(384);

            if (hasChecklist)
            {
                string title = string.IsNullOrEmpty(_mod.Unlocks.ActiveChecklistTitle)
                    ? Loc.T("目标构筑清单", "Target Build Checklist")
                    : _mod.Unlocks.ActiveChecklistTitle;
                sb.Append("<color=#74D6FF><b>").Append(title).Append(" (").Append(eval.AcquiredItems).Append('/').Append(eval.TotalItems).AppendLine(")</b></color>");

                int shown = 0;
                for (int i = 0; i < eval.Items.Count && shown < 8; i++)
                {
                    ChecklistItemStatus it = eval.Items[i];
                    string name = it.IsGem
                        ? GameLocalizationBridge.Shared.GetGemName(it.ItemKey)
                        : GameLocalizationBridge.Shared.GetSkillName(it.ItemKey);
                    string mark = it.Acquired ? "<color=#5EE09C>[✓]</color> " : "<color=#F6B64C>[ ]</color> ";
                    string core = it.IsCore ? " <color=#F4CC72>*</color>" : string.Empty;
                    sb.Append(mark).Append(BuildCardFormatter.SlotCode(it.Location)).Append(" ").Append(name).AppendLine(core);
                    shown++;
                }
                if (eval.Items.Count > shown)
                {
                    sb.Append("<color=#7C8CAA>+").Append(eval.Items.Count - shown).AppendLine(" ...</color>");
                }
            }

            if (hasGoals)
            {
                if (hasChecklist) sb.AppendLine();
                sb.Append("<color=#F4CC72><b>").Append(Loc.T("置顶解锁目标", "Pinned Unlocks")).AppendLine("</b></color>");
                for (int i = 0; i < pinned.Count; i++)
                {
                    TrackedGoalState g = pinned[i];
                    string color = g.Completed ? "#5EE09C" : "#EEF3FC";
                    sb.Append("<color=").Append(color).Append(">• ").Append(g.DisplayTitle).Append(": ")
                      .Append(g.SubText).AppendLine("</color>");
                }
            }

            _bodyText.text = sb.ToString().TrimEnd();
            _panelRt.gameObject.SetActive(true);
        }

        private static bool IsBossCombatActive()
        {
            try
            {
                ActorManager am = NetworkedManagerBase<ActorManager>.softInstance;
                if (am == null || am.allEntities == null) return false;
                foreach (Entity ent in am.allEntities)
                {
                    BossMonster boss = ent as BossMonster;
                    if (boss != null && boss.isActive) return true;
                }
            }
            catch
            {
            }
            return false;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_canvasObj != null)
            {
                UnityEngine.Object.Destroy(_canvasObj);
                _canvasObj = null;
            }
        }
    }
}
