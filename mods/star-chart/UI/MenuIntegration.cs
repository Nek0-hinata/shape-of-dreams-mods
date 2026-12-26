using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ShapeOfDreamsStarChart.Core;
using ShapeOfDreamsStarChart.Lobby;
using ShapeOfDreamsStarChart.Run;

namespace ShapeOfDreamsStarChart.UI
{
    /// <summary>
    /// Integrates non-intrusive entrypoints across Title Screen, ESC Pause Menu, Lobby,
    /// Mid-Run Hero Detail Panel, and Post-Run ResultView (strictly ZERO native View cloning!).
    /// </summary>
    internal sealed class MenuIntegration : IDisposable
    {
        public const string MenuButtonName = "StarChart_MenuButton";

        private sealed class MenuEntry
        {
            public Component Menu;
            public View ListView;
            public Button SourceButton;
            public Selectable PreviousDown;
            public Button AddedButton;
            public bool IsTitle;
            public CanvasGroup TitleGroup;
            public bool PrevInteractable;
            public bool PrevBlocksRaycasts;
        }

        private readonly ShapeOfDreamsStarChart _mod;
        private readonly List<MenuEntry> _entries = new List<MenuEntry>();
        private MenuEntry _activeEntry;
        private bool _initialized;

        // Lightweight contextual pills (separate procedural GameObjects, zero native View clones)
        private GameObject _lobbyLauncherCanvas;
        private Button _lobbyLauncherBtn;
        private GameObject _heroDetailBtnObj;
        private Button _heroDetailBtn;
        private UI_InGame_HeroDetailWindow _boundDetailWin;

        private GameObject _resultPillRoot;
        private Button _resultCopyCodeBtn;
        private Button _resultCopyCardBtn;
        private UI_InGame_ResultView _boundResultView;

        private float _nextProbeAt;

        public MenuIntegration(ShapeOfDreamsStarChart mod)
        {
            _mod = mod;
        }

        public void Initialize()
        {
            _initialized = true;
            UI_Common_MenuView[] escMenus = UnityEngine.Object.FindObjectsOfType<UI_Common_MenuView>(true);
            for (int i = 0; i < escMenus.Length; i++) AttachEscMenu(escMenus[i]);

            UI_Title_TitleView[] titleMenus = UnityEngine.Object.FindObjectsOfType<UI_Title_TitleView>(true);
            for (int i = 0; i < titleMenus.Length; i++) AttachTitleMenu(titleMenus[i]);
        }

        public void Tick()
        {
            if (!_initialized) return;
            if (Time.unscaledTime < _nextProbeAt) return;
            _nextProbeAt = Time.unscaledTime + 0.5f;

            UpdateLobbyLauncher();
            UpdateHeroDetailButton();
            CleanupDeadResultPill();
        }

        public void AttachEscMenu(UI_Common_MenuView menu)
        {
            if (!_initialized || menu == null || !menu.gameObject.scene.IsValid() || HasMenu(menu)) return;
            if (menu.menuListView == null) return;

            Button source = FindSettingsButton(menu.menuListView.gameObject);
            if (source == null) return;

            Button added = CloneOrFindButton(source);
            if (added == null) return;

            MenuEntry entry = new MenuEntry();
            entry.Menu = menu;
            entry.ListView = menu.menuListView;
            entry.SourceButton = source;
            entry.AddedButton = added;
            entry.IsTitle = false;
            entry.PreviousDown = WireDownNavigation(source, added);

            added.onClick = new Button.ButtonClickedEvent();
            MenuEntry captured = entry;
            added.onClick.AddListener(delegate { OpenFromMenu(captured); });

            _entries.Add(entry);
            UpdateButtonLabel(added);
        }

        public void AttachTitleMenu(UI_Title_TitleView title)
        {
            if (!_initialized || title == null || !title.gameObject.scene.IsValid() || title.mainSection == null || HasMenu(title)) return;

            Button source = FindSettingsButton(title.mainSection);
            if (source == null)
            {
                Button[] candidates = title.mainSection.GetComponentsInChildren<Button>(true);
                for (int i = 0; i < candidates.Length; i++)
                {
                    if (candidates[i].GetComponent<UI_Title_ContinueDreaming>() == null &&
                        candidates[i].GetComponentInChildren<TMP_Text>(true) != null)
                    {
                        source = candidates[i];
                        break;
                    }
                }
            }
            if (source == null) return;

            Button added = CloneOrFindButton(source);
            if (added == null) return;

            if (source.transform.parent.GetComponent<LayoutGroup>() == null)
            {
                RectTransform rect = added.transform as RectTransform;
                RectTransform srcRect = source.transform as RectTransform;
                if (rect != null && srcRect != null)
                {
                    float lowest = srcRect.anchoredPosition.y;
                    Button[] siblings = source.transform.parent.GetComponentsInChildren<Button>(true);
                    for (int i = 0; i < siblings.Length; i++)
                    {
                        if (siblings[i] != added && siblings[i].transform.parent == source.transform.parent)
                        {
                            RectTransform sibRect = siblings[i].transform as RectTransform;
                            if (sibRect != null && sibRect.anchoredPosition.y < lowest) lowest = sibRect.anchoredPosition.y;
                        }
                    }
                    rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, lowest - Mathf.Max(rect.rect.height, 48f) - 8f);
                }
            }

            MenuEntry entry = new MenuEntry();
            entry.Menu = title;
            entry.SourceButton = source;
            entry.AddedButton = added;
            entry.IsTitle = true;
            entry.TitleGroup = title.mainButtonsGroup;
            entry.PreviousDown = WireDownNavigation(source, added);

            added.onClick = new Button.ButtonClickedEvent();
            MenuEntry captured = entry;
            added.onClick.AddListener(delegate { OpenFromMenu(captured); });

            _entries.Add(entry);
            UpdateButtonLabel(added);
            added.gameObject.SetActive(true);
        }

        /// <summary>
        /// Mounts a lightweight 2-button Copy SC1-R / Copy Card pill on UI_InGame_ResultView
        /// (strictly zero cloning of native View components!).
        /// </summary>
        public void AttachResultCopyPill(UI_InGame_ResultView resultView)
        {
            if (!_initialized || resultView == null) return;
            if (_mod.Config != null && !_mod.Config.ShowPostRunCopyPill) return;

            if (_resultPillRoot != null && ReferenceEquals(_boundResultView, resultView))
            {
                RefreshLocalization();
                _resultPillRoot.SetActive(true);
                return;
            }

            DestroyResultPill();
            _boundResultView = resultView;

            RectTransform pill = UiPrimitives.CreatePanel(
                "StarChart_ResultCopyPill",
                resultView.transform,
                UiTheme.PanelBg,
                UiTheme.BorderGold,
                true).rectTransform;
            _resultPillRoot = pill.gameObject;
            pill.anchorMin = new Vector2(1f, 0f);
            pill.anchorMax = new Vector2(1f, 0f);
            pill.pivot = new Vector2(1f, 0f);
            pill.anchoredPosition = new Vector2(-28f, 28f);
            pill.sizeDelta = new Vector2(310f, 44f);

            LayoutElement ignoreLe = pill.gameObject.AddComponent<LayoutElement>();
            ignoreLe.ignoreLayout = true;

            HorizontalLayoutGroup hlg = pill.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(6, 6, 5, 5);
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            _resultCopyCodeBtn = UiPrimitives.CreateButton(
                "CopyCodeBtn",
                pill,
                Loc.T("复制构筑码", "Copy SC1-R"),
                13.5f,
                UiTheme.PrimaryFill,
                UiTheme.PrimaryHover,
                UiTheme.BorderBright,
                CopyFromActiveResultCode);

            _resultCopyCardBtn = UiPrimitives.CreateButton(
                "CopyCardBtn",
                pill,
                Loc.T("复制图文卡", "Copy Card"),
                13.5f,
                UiTheme.SecondaryFill,
                UiTheme.SecondaryHover,
                UiTheme.BorderSubtle,
                CopyFromActiveResultCard);
        }

        public void RefreshLocalization()
        {
            PruneDead();
            for (int i = 0; i < _entries.Count; i++) UpdateButtonLabel(_entries[i].AddedButton);
            if (_lobbyLauncherBtn != null) UiPrimitives.SetButtonLabel(_lobbyLauncherBtn, Loc.T("★ 星轨档案", "★ StarChart"));
            if (_heroDetailBtn != null) UiPrimitives.SetButtonLabel(_heroDetailBtn, Loc.T("星轨星座", "StarChart"));
            if (_resultCopyCodeBtn != null) UiPrimitives.SetButtonLabel(_resultCopyCodeBtn, Loc.T("复制构筑码", "Copy SC1-R"));
            if (_resultCopyCardBtn != null) UiPrimitives.SetButtonLabel(_resultCopyCardBtn, Loc.T("复制图文卡", "Copy Card"));
        }

        public void NotifyWindowClosed()
        {
            MenuEntry entry = _activeEntry;
            _activeEntry = null;
            if (entry == null || entry.Menu == null) return;

            if (entry.IsTitle)
            {
                if (entry.TitleGroup != null)
                {
                    entry.TitleGroup.interactable = entry.PrevInteractable;
                    entry.TitleGroup.blocksRaycasts = entry.PrevBlocksRaycasts;
                }
            }
            else
            {
                UI_Common_MenuView esc = entry.Menu as UI_Common_MenuView;
                if (esc != null) esc.SetMenuState();
                else if (entry.ListView != null) entry.ListView.Show();
            }

            if (EventSystem.current != null && entry.AddedButton != null && entry.AddedButton.gameObject.activeInHierarchy)
            {
                EventSystem.current.SetSelectedGameObject(entry.AddedButton.gameObject);
            }
        }

        private void UpdateLobbyLauncher()
        {
            bool show = _mod.Config == null || _mod.Config.ShowLobbyLauncher;
            bool inLobby = show && _mod.Lobby != null && _mod.Lobby.IsInLobby();

            if (!inLobby)
            {
                if (_lobbyLauncherCanvas != null) _lobbyLauncherCanvas.SetActive(false);
                return;
            }

            if (_lobbyLauncherCanvas == null)
            {
                GameObject root = new GameObject("StarChart_LobbyLauncherCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                UnityEngine.Object.DontDestroyOnLoad(root);
                Canvas cv = root.GetComponent<Canvas>();
                cv.renderMode = RenderMode.ScreenSpaceOverlay;
                cv.sortingOrder = 180;
                CanvasScaler cs = root.GetComponent<CanvasScaler>();
                cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                cs.referenceResolution = new Vector2(1920f, 1080f);
                cs.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                cs.matchWidthOrHeight = 0.5f;

                _lobbyLauncherBtn = UiPrimitives.CreateButton(
                    "LobbyLauncherBtn",
                    root.transform,
                    Loc.T("★ 星轨档案", "★ StarChart"),
                    15f,
                    UiTheme.PanelBg,
                    UiTheme.CardHover,
                    UiTheme.BorderGold,
                    delegate { if (_mod.Window != null) _mod.Window.OpenTab(StarChartTab.Presets); });

                RectTransform rt = (RectTransform)_lobbyLauncherBtn.transform;
                rt.anchorMin = new Vector2(1f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(1f, 1f);
                rt.anchoredPosition = new Vector2(-24f, -84f);
                rt.sizeDelta = new Vector2(146f, 38f);
                _lobbyLauncherCanvas = root;
            }

            bool hubOpen = _mod.Window != null && _mod.Window.IsOpen;
            _lobbyLauncherCanvas.SetActive(!hubOpen);
        }

        private void UpdateHeroDetailButton()
        {
            bool enabled = _mod.Config == null || _mod.Config.ShowHeroDetailButton;
            if (!enabled || !MidRunBuildInspector.IsInActiveRun())
            {
                if (_heroDetailBtnObj != null) _heroDetailBtnObj.SetActive(false);
                return;
            }

            UI_InGame_HeroDetailWindow detail = FindHeroDetailWindow();
            if (detail == null)
            {
                if (_heroDetailBtnObj != null) _heroDetailBtnObj.SetActive(false);
                return;
            }

            if (_heroDetailBtnObj == null || !ReferenceEquals(_boundDetailWin, detail))
            {
                if (_heroDetailBtnObj != null) UnityEngine.Object.Destroy(_heroDetailBtnObj);
                _boundDetailWin = detail;

                _heroDetailBtn = UiPrimitives.CreateButton(
                    "StarChart_HeroDetailBtn",
                    detail.transform,
                    Loc.T("星轨星座", "StarChart"),
                    14f,
                    UiTheme.PanelBg,
                    UiTheme.CardHover,
                    UiTheme.BorderGold,
                    delegate { if (_mod.Window != null) _mod.Window.OpenTab(StarChartTab.InRun); });

                _heroDetailBtnObj = _heroDetailBtn.gameObject;
                LayoutElement le = _heroDetailBtnObj.AddComponent<LayoutElement>();
                le.ignoreLayout = true;
                UI_GameInputPassThrough pt = _heroDetailBtnObj.AddComponent<UI_GameInputPassThrough>();
                pt.exceptLeftClick = true;

                RectTransform rt = (RectTransform)_heroDetailBtnObj.transform;
                rt.anchorMin = new Vector2(1f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(8f, -44f);
                rt.sizeDelta = new Vector2(124f, 34f);
            }

            bool shown = ReflectionHelper.ReadBool(detail, "isShown", false);
            _heroDetailBtnObj.SetActive(shown);
        }

        private void CopyFromActiveResultCode()
        {
            RunSnapshotData snap = CaptureFromBoundResult();
            if (snap == null)
            {
                _mod.SetStatus(Loc.T("未读取到结算构筑数据。", "No post-run build snapshot available."));
                return;
            }
            string code = BuildCodeCodec.EncodeRunSnapshot(snap);
            if (ReflectionHelper.CopyToClipboard(code))
            {
                _mod.SetStatus(Loc.T("已复制结算构筑代码到剪贴板。", "Copied post-run SC1-R code to clipboard."));
            }
            else
            {
                _mod.SetStatus(Loc.T("剪贴板不可用，已打开导出面板。", "Clipboard unavailable; opening Export tab."));
                if (_mod.Window != null) _mod.Window.ShowExportCode(code, string.Empty);
            }
        }

        private void CopyFromActiveResultCard()
        {
            RunSnapshotData snap = CaptureFromBoundResult();
            if (snap == null)
            {
                _mod.SetStatus(Loc.T("未读取到结算构筑数据。", "No post-run build snapshot available."));
                return;
            }
            string code = BuildCodeCodec.EncodeRunSnapshot(snap);
            BuildCardFormat fmt = _mod.Config != null ? _mod.Config.DefaultCardFormat : BuildCardFormat.Plain;
            string card = BuildCardFormatter.FormatRunCard(
                snap,
                code,
                fmt,
                GameLocalizationBridge.Shared,
                GameLocalizationBridge.CreateLocalizedCardLabels());
            if (ReflectionHelper.CopyToClipboard(card))
            {
                _mod.SetStatus(Loc.T("已复制结算图文构筑卡到剪贴板。", "Copied localized post-run build card to clipboard."));
            }
            else if (_mod.Window != null)
            {
                _mod.Window.ShowExportCode(code, card);
            }
        }

        private RunSnapshotData CaptureFromBoundResult()
        {
            DewGameResult res = null;
            int playerIdx = 0;
            if (_boundResultView != null)
            {
                res = ReflectionHelper.ReadMember(_boundResultView, "current") as DewGameResult;
                playerIdx = ReflectionHelper.ReadInt(_boundResultView, "_playerIndex", 0);
            }
            if (res == null && NetworkedManagerBase<GameResultManager>.softInstance != null)
            {
                res = NetworkedManagerBase<GameResultManager>.softInstance.current;
            }
            return RunArchiveService.CaptureFromGameResult(res, playerIdx);
        }

        private static UI_InGame_HeroDetailWindow FindHeroDetailWindow()
        {
            try
            {
                object inst = ReflectionHelper.ReadStaticMember(typeof(UI_InGame_HeroDetailWindow), "softInstance");
                UI_InGame_HeroDetailWindow win = inst as UI_InGame_HeroDetailWindow;
                if (win != null) return win;
                return UnityEngine.Object.FindObjectOfType<UI_InGame_HeroDetailWindow>();
            }
            catch
            {
                return null;
            }
        }

        private void OpenFromMenu(MenuEntry entry)
        {
            if (!_initialized || entry == null || entry.Menu == null) return;
            _activeEntry = entry;
            if (entry.IsTitle)
            {
                if (entry.TitleGroup != null)
                {
                    entry.PrevInteractable = entry.TitleGroup.interactable;
                    entry.PrevBlocksRaycasts = entry.TitleGroup.blocksRaycasts;
                    entry.TitleGroup.interactable = false;
                    entry.TitleGroup.blocksRaycasts = false;
                }
            }
            else
            {
                UI_Common_MenuView esc = entry.Menu as UI_Common_MenuView;
                if (esc != null) esc.SetState((UI_Common_MenuView.StateType)100);
                else if (entry.ListView != null) entry.ListView.Hide();
            }
            if (_mod.Window != null) _mod.Window.Open();
        }

        private void CleanupDeadResultPill()
        {
            if (_boundResultView == null && _resultPillRoot != null)
            {
                DestroyResultPill();
            }
        }

        private void DestroyResultPill()
        {
            if (_resultPillRoot != null)
            {
                UnityEngine.Object.Destroy(_resultPillRoot);
                _resultPillRoot = null;
            }
            _resultCopyCodeBtn = null;
            _resultCopyCardBtn = null;
            _boundResultView = null;
        }

        private bool HasMenu(Component menu)
        {
            PruneDead();
            for (int i = 0; i < _entries.Count; i++)
            {
                if (ReferenceEquals(_entries[i].Menu, menu)) return true;
            }
            return false;
        }

        private void PruneDead()
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (_entries[i].Menu == null || _entries[i].AddedButton == null)
                {
                    RestoreNavigation(_entries[i]);
                    _entries.RemoveAt(i);
                }
            }
        }

        private static Button CloneOrFindButton(Button source)
        {
            Transform parent = source.transform.parent;
            if (parent == null) return null;
            Transform existing = parent.Find(MenuButtonName);
            if (existing != null)
            {
                Button found = existing.GetComponent<Button>();
                if (found != null) return found;
            }
            GameObject clone = UnityEngine.Object.Instantiate(source.gameObject, parent, false);
            clone.name = MenuButtonName;
            clone.transform.SetSiblingIndex(source.transform.GetSiblingIndex() + 1);
            UiPrimitives.StripLocalizationComponents(clone);
            return clone.GetComponent<Button>();
        }

        private static Button FindSettingsButton(GameObject root)
        {
            Button[] btns = root.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < btns.Length; i++)
            {
                for (int j = 0; j < btns[i].onClick.GetPersistentEventCount(); j++)
                {
                    if (string.Equals(btns[i].onClick.GetPersistentMethodName(j), "OpenSettings", StringComparison.Ordinal))
                    {
                        return btns[i];
                    }
                }
            }
            for (int i = 0; i < btns.Length; i++)
            {
                if (btns[i].gameObject.name.IndexOf("settings", StringComparison.OrdinalIgnoreCase) >= 0) return btns[i];
            }
            return null;
        }

        private static Selectable WireDownNavigation(Button source, Button added)
        {
            Navigation srcNav = source.navigation;
            Selectable prevDown = srcNav.selectOnDown;
            if (srcNav.mode == Navigation.Mode.Explicit)
            {
                srcNav.selectOnDown = added;
                source.navigation = srcNav;
                Navigation addNav = added.navigation;
                addNav.mode = Navigation.Mode.Explicit;
                addNav.selectOnUp = source;
                addNav.selectOnDown = prevDown;
                added.navigation = addNav;
                if (prevDown != null)
                {
                    Navigation downNav = prevDown.navigation;
                    downNav.selectOnUp = added;
                    prevDown.navigation = downNav;
                }
            }
            return prevDown;
        }

        private static void RestoreNavigation(MenuEntry e)
        {
            if (e == null || e.SourceButton == null) return;
            Navigation srcNav = e.SourceButton.navigation;
            if (srcNav.mode == Navigation.Mode.Explicit && ReferenceEquals(srcNav.selectOnDown, e.AddedButton))
            {
                srcNav.selectOnDown = e.PreviousDown;
                e.SourceButton.navigation = srcNav;
            }
            if (e.PreviousDown != null)
            {
                Navigation downNav = e.PreviousDown.navigation;
                if (downNav.mode == Navigation.Mode.Explicit && ReferenceEquals(downNav.selectOnUp, e.AddedButton))
                {
                    downNav.selectOnUp = e.SourceButton;
                    e.PreviousDown.navigation = downNav;
                }
            }
        }

        private static void UpdateButtonLabel(Button btn)
        {
            if (btn == null) return;
            string label = Loc.T("星轨档案", "StarChart");
            TMP_Text[] texts = btn.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++) texts[i].text = label;
        }

        public void Dispose()
        {
            _initialized = false;
            NotifyWindowClosed();
            DestroyResultPill();
            if (_lobbyLauncherCanvas != null)
            {
                UnityEngine.Object.Destroy(_lobbyLauncherCanvas);
                _lobbyLauncherCanvas = null;
            }
            if (_heroDetailBtnObj != null)
            {
                UnityEngine.Object.Destroy(_heroDetailBtnObj);
                _heroDetailBtnObj = null;
            }
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                RestoreNavigation(_entries[i]);
                if (_entries[i].AddedButton != null) UnityEngine.Object.Destroy(_entries[i].AddedButton.gameObject);
            }
            _entries.Clear();
        }
    }
}
