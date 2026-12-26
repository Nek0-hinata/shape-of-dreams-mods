using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamSight.UI
{
    /// <summary>
    /// Injects a native-styled "DreamSight" button into BOTH the Pause Menu (UI_Common_MenuView)
    /// and the Title Screen (UI_Title_TitleView, including manual non-LayoutGroup button stacks)
    /// under a unique name ("DreamSight_MenuButton"). Strips DewLocalizedText, wires and restores
    /// explicit Navigation on Dispose(), and never clones native View components.
    /// </summary>
    internal sealed class MenuIntegration : IDisposable
    {
        private const string ButtonName = "DreamSight_MenuButton";

        private sealed class MenuEntry
        {
            public Component Menu;
            public IMenuView MenuView;
            public Component ListView;
            public Button SourceButton;
            public Selectable PreviousDown;
            public Button Button;
            public bool IsTitle;
            public CanvasGroup TitleGroup;
            public bool PrevTitleInteractable;
            public bool PrevTitleBlocksRaycasts;
        }

        private readonly Action _openWindow;
        private readonly List<MenuEntry> _entries = new List<MenuEntry>();
        private MenuEntry _activeEntry;
        private float _nextProbe;
        private bool _ready;

        public MenuIntegration(Action openWindow)
        {
            _openWindow = openWindow;
        }

        public void Initialize()
        {
            _ready = true;
            Probe();
        }

        public void Update()
        {
            if (!_ready || Time.unscaledTime < _nextProbe) return;
            _nextProbe = Time.unscaledTime + 1.0f;
            Probe();
        }

        public void RefreshLocalization()
        {
            string label = Loc.T("梦境明眸", "DreamSight");
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Button == null) continue;
                TMP_Text[] texts = _entries[i].Button.GetComponentsInChildren<TMP_Text>(true);
                for (int j = 0; j < texts.Length; j++)
                {
                    if (texts[j] != null) texts[j].text = label;
                }
            }
        }

        public void NotifyWindowClosed()
        {
            if (_activeEntry == null) return;
            MenuEntry e = _activeEntry;
            _activeEntry = null;

            if (e.Menu == null) return;

            if (e.IsTitle)
            {
                if (e.TitleGroup != null)
                {
                    e.TitleGroup.interactable = e.PrevTitleInteractable;
                    e.TitleGroup.blocksRaycasts = e.PrevTitleBlocksRaycasts;
                }
            }
            else
            {
                if (!IsMenuShowing(e)) return;
                if (!InvokeNoArg(e.Menu, "SetMenuState"))
                {
                    InvokeNoArg(e.ListView, "Show");
                }
            }

            if (EventSystem.current != null && e.Button != null && e.Button.gameObject.activeInHierarchy)
            {
                EventSystem.current.SetSelectedGameObject(e.Button.gameObject);
            }
        }

        public void Dispose()
        {
            if (!_ready) return;
            NotifyWindowClosed();
            _ready = false;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                MenuEntry e = _entries[i];
                RestoreNavigation(e);
                if (e.Button != null)
                {
                    try { UObject.Destroy(e.Button.gameObject); }
                    catch { }
                }
            }
            _entries.Clear();
        }

        private void Probe()
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (_entries[i].Menu == null || _entries[i].Button == null) _entries.RemoveAt(i);
            }

            ProbePauseMenu();
            ProbeTitleMenus();
        }

        private void ProbePauseMenu()
        {
            GlobalUIManager mgr = ManagerBase<GlobalUIManager>.softInstance;
            if (mgr == null || mgr.currentMenuView == null) return;

            Component menu = mgr.currentMenuView as Component;
            if (menu == null || HasMenu(menu)) return;

            Component listView = ReadMember(menu, "menuListView") as Component;
            if (listView == null) return;

            Button settings = FindSettingsButton(listView.gameObject);
            if (settings == null || settings.transform.parent == null) return;

            Button btn = CloneOrFindButton(settings);
            if (btn == null) return;

            MenuEntry entry = new MenuEntry();
            entry.Menu = menu;
            entry.MenuView = mgr.currentMenuView;
            entry.ListView = listView;
            entry.SourceButton = settings;
            entry.Button = btn;
            entry.IsTitle = false;
            entry.PreviousDown = WireNavigation(settings, btn);

            btn.onClick = new Button.ButtonClickedEvent();
            MenuEntry captured = entry;
            btn.onClick.AddListener(delegate
            {
                _activeEntry = captured;
                if (!SetMenuStateCustom(captured.Menu))
                {
                    InvokeNoArg(captured.ListView, "Hide");
                }
                if (_openWindow != null) _openWindow();
            });

            _entries.Add(entry);
            RefreshLocalization();
        }

        private void ProbeTitleMenus()
        {
            try
            {
                UI_Title_TitleView[] titles = UObject.FindObjectsOfType<UI_Title_TitleView>(true);
                if (titles == null) return;
                for (int i = 0; i < titles.Length; i++)
                {
                    AttachTitleMenu(titles[i]);
                }
            }
            catch
            {
            }
        }

        private void AttachTitleMenu(UI_Title_TitleView title)
        {
            if (title == null || !title.gameObject.scene.IsValid() || HasMenu(title)) return;

            GameObject section = ReadMember(title, "mainSection") as GameObject;
            if (section == null) return;

            Button source = FindSettingsButton(section);
            if (source == null)
            {
                Button[] candidates = section.GetComponentsInChildren<Button>(true);
                for (int i = 0; i < candidates.Length; i++)
                {
                    if (candidates[i] != null &&
                        candidates[i].GetComponent<UI_Title_ContinueDreaming>() == null &&
                        candidates[i].GetComponentInChildren<TMP_Text>(true) != null)
                    {
                        source = candidates[i];
                        break;
                    }
                }
            }
            if (source == null || source.transform.parent == null) return;

            Button btn = CloneOrFindButton(source);
            if (btn == null) return;

            // Support manual non-LayoutGroup stacks on Title Screen
            if (source.transform.parent.GetComponent<LayoutGroup>() == null)
            {
                RectTransform rect = btn.transform as RectTransform;
                RectTransform srcRect = source.transform as RectTransform;
                if (rect != null && srcRect != null)
                {
                    float lowest = srcRect.anchoredPosition.y;
                    Button[] siblings = source.transform.parent.GetComponentsInChildren<Button>(true);
                    for (int i = 0; i < siblings.Length; i++)
                    {
                        if (siblings[i] != null && siblings[i] != btn && siblings[i].transform.parent == source.transform.parent)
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
            entry.Button = btn;
            entry.IsTitle = true;
            entry.TitleGroup = ReadMember(title, "mainButtonsGroup") as CanvasGroup;
            entry.PreviousDown = WireNavigation(source, btn);

            btn.onClick = new Button.ButtonClickedEvent();
            MenuEntry captured = entry;
            btn.onClick.AddListener(delegate
            {
                _activeEntry = captured;
                if (captured.TitleGroup != null)
                {
                    captured.PrevTitleInteractable = captured.TitleGroup.interactable;
                    captured.PrevTitleBlocksRaycasts = captured.TitleGroup.blocksRaycasts;
                    captured.TitleGroup.interactable = false;
                    captured.TitleGroup.blocksRaycasts = false;
                }
                if (_openWindow != null) _openWindow();
            });

            _entries.Add(entry);
            RefreshLocalization();
            btn.gameObject.SetActive(true);
        }

        private static Button CloneOrFindButton(Button source)
        {
            if (source == null || source.transform.parent == null) return null;
            Transform existing = source.transform.parent.Find(ButtonName);
            Button btn = existing != null ? existing.GetComponent<Button>() : null;
            if (btn == null)
            {
                GameObject clone = UObject.Instantiate(source.gameObject, source.transform.parent, false);
                clone.name = ButtonName;
                clone.transform.SetSiblingIndex(source.transform.GetSiblingIndex() + 1);
                btn = clone.GetComponent<Button>();
            }
            if (btn == null) return null;

            DewLocalizedText[] locs = btn.GetComponentsInChildren<DewLocalizedText>(true);
            for (int i = 0; i < locs.Length; i++)
            {
                if (locs[i] == null) continue;
                locs[i].enabled = false;
                try { UObject.DestroyImmediate(locs[i]); }
                catch { UObject.Destroy(locs[i]); }
            }
            return btn;
        }

        private static Selectable WireNavigation(Button above, Button inserted)
        {
            Selectable below = null;
            try
            {
                Navigation aboveNav = above.navigation;
                below = aboveNav.selectOnDown;

                Navigation nav = inserted.navigation;
                nav.mode = Navigation.Mode.Explicit;
                nav.selectOnUp = above;
                nav.selectOnDown = below;
                inserted.navigation = nav;

                if (aboveNav.mode == Navigation.Mode.Explicit)
                {
                    aboveNav.selectOnDown = inserted;
                    above.navigation = aboveNav;
                }
                if (below != null && below.navigation.mode == Navigation.Mode.Explicit)
                {
                    Navigation belowNav = below.navigation;
                    belowNav.selectOnUp = inserted;
                    below.navigation = belowNav;
                }
            }
            catch
            {
            }
            return below;
        }

        private static void RestoreNavigation(MenuEntry entry)
        {
            if (entry == null) return;
            try
            {
                if (entry.SourceButton != null && entry.SourceButton.navigation.mode == Navigation.Mode.Explicit)
                {
                    Navigation aboveNav = entry.SourceButton.navigation;
                    if (aboveNav.selectOnDown == entry.Button)
                    {
                        aboveNav.selectOnDown = entry.PreviousDown;
                        entry.SourceButton.navigation = aboveNav;
                    }
                }
                if (entry.PreviousDown != null && entry.PreviousDown.navigation.mode == Navigation.Mode.Explicit)
                {
                    Navigation belowNav = entry.PreviousDown.navigation;
                    if (belowNav.selectOnUp == entry.Button)
                    {
                        belowNav.selectOnUp = entry.SourceButton;
                        entry.PreviousDown.navigation = belowNav;
                    }
                }
            }
            catch
            {
            }
        }

        private bool HasMenu(Component menu)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (ReferenceEquals(_entries[i].Menu, menu)) return true;
            }
            return false;
        }

        private static bool IsMenuShowing(MenuEntry e)
        {
            try
            {
                if (e.MenuView != null) return e.MenuView.IsShowing();
            }
            catch { }
            return false;
        }

        private static Button FindSettingsButton(GameObject root)
        {
            Button[] btns = root.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < btns.Length; i++)
            {
                if (btns[i] == null) continue;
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
                if (btns[i] != null && btns[i].gameObject.name.IndexOf("settings", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return btns[i];
                }
            }
            return null;
        }

        private static bool SetMenuStateCustom(Component menu)
        {
            try
            {
                MethodInfo m = menu.GetType().GetMethod("SetState", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (m == null) return false;
                ParameterInfo[] p = m.GetParameters();
                if (p.Length != 1 || !p[0].ParameterType.IsEnum) return false;
                m.Invoke(menu, new object[] { Enum.ToObject(p[0].ParameterType, 100) });
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool InvokeNoArg(object target, string name)
        {
            if (target == null) return false;
            try
            {
                MethodInfo m = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (m == null || m.GetParameters().Length != 0) return false;
                m.Invoke(target, null);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static object ReadMember(object target, string name)
        {
            try
            {
                Type t = target.GetType();
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (f != null) return f.GetValue(target);
                PropertyInfo p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                return p == null ? null : p.GetValue(target, null);
            }
            catch
            {
                return null;
            }
        }
    }
}
