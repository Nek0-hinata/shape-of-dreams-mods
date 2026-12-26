using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamPact.UI
{
    /// <summary>
    /// Injects DreamPact_MenuButton cleanly into UI_Common_MenuView (Pause) and UI_Title_TitleView (Title)
    /// by cloning the native Settings button, stripping DewLocalizedText, and wiring explicit Navigation.
    /// Never clones native View components.
    /// </summary>
    internal sealed class PactMenuIntegration : IDisposable
    {
        public const string MenuButtonName = "DreamPact_MenuButton";

        private sealed class MenuEntry
        {
            public Component Menu;
            public View ListView;
            public Button SourceButton;
            public Selectable PrevDown;
            public Button AddedButton;
            public bool IsTitle;
        }

        private readonly Action _openWindow;
        private readonly List<MenuEntry> _entries = new List<MenuEntry>();
        private MenuEntry _activeEntry;
        private bool _initialized;

        public PactMenuIntegration(Action openWindow)
        {
            _openWindow = openWindow;
        }

        public void Initialize()
        {
            _initialized = true;
            try
            {
                UI_Common_MenuView[] escMenus = UObject.FindObjectsOfType<UI_Common_MenuView>(true);
                for (int i = 0; i < escMenus.Length; i++) AttachEscMenu(escMenus[i]);

                UI_Title_TitleView[] titleMenus = UObject.FindObjectsOfType<UI_Title_TitleView>(true);
                for (int i = 0; i < titleMenus.Length; i++) AttachTitleMenu(titleMenus[i]);
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            _initialized = false;
            NotifyWindowClosed();
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                MenuEntry e = _entries[i];
                RestoreNavigation(e);
                if (e.AddedButton != null) UObject.Destroy(e.AddedButton.gameObject);
            }
            _entries.Clear();
        }

        public void RefreshLocalization()
        {
            string label = Loc.T("梦境契约", "DreamPact");
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].AddedButton != null) SetButtonLabel(_entries[i].AddedButton, label);
            }
        }

        public void NotifyWindowClosed()
        {
            if (_activeEntry == null) return;
            MenuEntry e = _activeEntry;
            _activeEntry = null;

            if (!e.IsTitle && e.Menu is UI_Common_MenuView)
            {
                UI_Common_MenuView mv = (UI_Common_MenuView)e.Menu;
                if (mv != null && IsMenuViewShowing(mv))
                {
                    try { mv.SetMenuState(); }
                    catch { if (e.ListView != null) e.ListView.Show(); }
                }
            }
            if (EventSystem.current != null && e.AddedButton != null && e.AddedButton.gameObject.activeInHierarchy)
            {
                EventSystem.current.SetSelectedGameObject(e.AddedButton.gameObject);
            }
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
            entry.PrevDown = WireDownNavigation(source, added);

            added.onClick = new Button.ButtonClickedEvent();
            MenuEntry captured = entry;
            added.onClick.AddListener(delegate
            {
                _activeEntry = captured;
                UI_Common_MenuView mv = captured.Menu as UI_Common_MenuView;
                bool hidViaState = false;
                if (mv != null)
                {
                    try
                    {
                        mv.SetState((UI_Common_MenuView.StateType)100);
                        hidViaState = true;
                    }
                    catch
                    {
                    }
                }
                if (!hidViaState && captured.ListView != null) captured.ListView.Hide();
                if (_openWindow != null) _openWindow();
            });

            _entries.Add(entry);
            SetButtonLabel(added, Loc.T("梦境契约", "DreamPact"));
        }

        public void AttachTitleMenu(UI_Title_TitleView title)
        {
            if (!_initialized || title == null || !title.gameObject.scene.IsValid() || title.mainSection == null || HasMenu(title)) return;

            Button source = FindSettingsButton(title.mainSection);
            if (source == null) return;
            Button added = CloneOrFindButton(source);
            if (added == null) return;

            // Support manual non-LayoutGroup button stacks on Title Screen (matches Dreamtrace/StarChart)
            if (source.transform.parent != null && source.transform.parent.GetComponent<LayoutGroup>() == null)
            {
                RectTransform rect = added.transform as RectTransform;
                RectTransform srcRect = source.transform as RectTransform;
                if (rect != null && srcRect != null)
                {
                    float lowest = srcRect.anchoredPosition.y;
                    Button[] siblings = source.transform.parent.GetComponentsInChildren<Button>(true);
                    for (int i = 0; i < siblings.Length; i++)
                    {
                        if (siblings[i] != null && siblings[i] != added && siblings[i].transform.parent == source.transform.parent)
                        {
                            RectTransform sibRect = siblings[i].transform as RectTransform;
                            if (sibRect != null && sibRect.anchoredPosition.y < lowest)
                            {
                                lowest = sibRect.anchoredPosition.y;
                            }
                        }
                    }
                    rect.anchoredPosition = new Vector2(srcRect.anchoredPosition.x, lowest - Mathf.Max(rect.rect.height, 48f) - 8f);
                }
            }

            MenuEntry entry = new MenuEntry();
            entry.Menu = title;
            entry.SourceButton = source;
            entry.AddedButton = added;
            entry.IsTitle = true;
            entry.PrevDown = WireDownNavigation(source, added);

            added.onClick = new Button.ButtonClickedEvent();
            MenuEntry captured = entry;
            added.onClick.AddListener(delegate
            {
                _activeEntry = captured;
                if (_openWindow != null) _openWindow();
            });

            _entries.Add(entry);
            SetButtonLabel(added, Loc.T("梦境契约", "DreamPact"));
        }

        private bool HasMenu(Component menu)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (ReferenceEquals(_entries[i].Menu, menu)) return true;
            }
            return false;
        }

        private static Button CloneOrFindButton(Button source)
        {
            if (source == null || source.transform.parent == null) return null;
            Transform existing = source.transform.parent.Find(MenuButtonName);
            Button btn = existing != null ? existing.GetComponent<Button>() : null;
            if (btn == null)
            {
                GameObject clone = UObject.Instantiate(source.gameObject, source.transform.parent, false);
                clone.name = MenuButtonName;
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

        private static Button FindSettingsButton(GameObject root)
        {
            if (root == null) return null;
            Button[] buttons = root.GetComponentsInChildren<Button>(true);
            Button fallback = null;
            for (int i = 0; i < buttons.Length; i++)
            {
                Button b = buttons[i];
                if (b == null || b.name == MenuButtonName) continue;
                if (b.name.IndexOf("Setting", StringComparison.OrdinalIgnoreCase) >= 0) return b;
                if (fallback == null && b.GetComponentInChildren<TMP_Text>(true) != null) fallback = b;
            }
            return fallback;
        }

        private static Selectable WireDownNavigation(Button source, Button added)
        {
            if (source == null || added == null) return null;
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
                    Navigation nextNav = prevDown.navigation;
                    if (nextNav.mode == Navigation.Mode.Explicit)
                    {
                        nextNav.selectOnUp = added;
                        prevDown.navigation = nextNav;
                    }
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
                srcNav.selectOnDown = e.PrevDown;
                e.SourceButton.navigation = srcNav;
            }
            if (e.PrevDown != null)
            {
                Navigation nextNav = e.PrevDown.navigation;
                if (nextNav.mode == Navigation.Mode.Explicit && ReferenceEquals(nextNav.selectOnUp, e.AddedButton))
                {
                    nextNav.selectOnUp = e.SourceButton;
                    e.PrevDown.navigation = nextNav;
                }
            }
        }

        private static void SetButtonLabel(Button btn, string label)
        {
            TMP_Text[] texts = btn.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] != null) texts[i].text = label;
            }
        }

        private static bool IsMenuViewShowing(Component menu)
        {
            if (menu == null) return false;
            IMenuView imv = menu as IMenuView;
            if (imv != null)
            {
                try { return imv.IsShowing(); }
                catch { }
            }
            try
            {
                System.Reflection.MethodInfo m = menu.GetType().GetMethod("IsShowing", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (m != null && m.GetParameters().Length == 0)
                {
                    object r = m.Invoke(menu, null);
                    if (r is bool) return (bool)r;
                }
            }
            catch
            {
            }
            return menu.gameObject.activeInHierarchy;
        }
    }
}
