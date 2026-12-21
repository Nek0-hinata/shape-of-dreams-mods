using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ShapeOfDreamsSaveManager.Core;
using ShapeOfDreamsSaveManager.Recovery;

namespace ShapeOfDreamsSaveManager.UI
{
    internal sealed class MenuInjection : IDisposable
    {
        private const string MenuButtonName = "Dreamtrace_SaveManagerButton";

        private sealed class MenuEntry
        {
            internal Component Menu;
            internal View ListView;
            internal Button SourceButton;
            internal Selectable PreviousDown;
            internal Button AddedButton;
            internal bool IsTitle;
            internal CanvasGroup TitleGroup;
            internal bool PrevInteractable;
            internal bool PrevBlocksRaycasts;
        }

        private readonly Action _openWindow;
        private readonly List<MenuEntry> _entries = new List<MenuEntry>();
        private MenuEntry _activeEntry;
        private bool _initialized;

        internal MenuInjection(Action openWindow)
        {
            _openWindow = openWindow;
        }

        internal void Initialize()
        {
            _initialized = true;
            // Single startup scan handles hot-reloading the mod after menus already started.
            // Ongoing injection is purely event-driven via Start() Postfix patches.
            UI_Common_MenuView[] escMenus = UnityEngine.Object.FindObjectsOfType<UI_Common_MenuView>(true);
            for (int i = 0; i < escMenus.Length; i++) AttachEscMenu(escMenus[i]);

            UI_Title_TitleView[] titleMenus = UnityEngine.Object.FindObjectsOfType<UI_Title_TitleView>(true);
            for (int i = 0; i < titleMenus.Length; i++) AttachTitleMenu(titleMenus[i]);
        }

        internal void AttachEscMenu(UI_Common_MenuView menu)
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

        internal void AttachTitleMenu(UI_Title_TitleView title)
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

            // Support manual non-LayoutGroup button stacks on title screen.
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

        internal void RefreshLocalization()
        {
            PruneDead();
            for (int i = 0; i < _entries.Count; i++)
            {
                UpdateButtonLabel(_entries[i].AddedButton);
            }
        }

        internal void NotifyWindowClosed()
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
                ContinueProfileBridge.RefreshTitleContinueButton();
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

        public void Dispose()
        {
            _initialized = false;
            NotifyWindowClosed();
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                MenuEntry e = _entries[i];
                RestoreNavigation(e);
                if (e.AddedButton != null) UnityEngine.Object.Destroy(e.AddedButton.gameObject);
            }
            _entries.Clear();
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
            if (_openWindow != null) _openWindow();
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
            NativeUiHelpers.StripLocalizationComponents(clone);
            return clone.GetComponent<Button>();
        }

        private static void UpdateButtonLabel(Button button)
        {
            if (button == null) return;
            NativeUiHelpers.StripLocalizationComponents(button.gameObject);
            NativeUiHelpers.SetAllTexts(button.gameObject, I18n.T("ui.menu_entry"));
        }

        private static Button FindSettingsButton(GameObject root)
        {
            Button[] buttons = root.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                Button b = buttons[i];
                for (int j = 0; j < b.onClick.GetPersistentEventCount(); j++)
                {
                    if (string.Equals(b.onClick.GetPersistentMethodName(j), "OpenSettings", StringComparison.Ordinal))
                    {
                        return b;
                    }
                }
            }
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i].gameObject.name.IndexOf("settings", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return buttons[i];
                }
            }
            return null;
        }

        private static Selectable WireDownNavigation(Button source, Button added)
        {
            Navigation srcNav = source.navigation;
            if (srcNav.mode != Navigation.Mode.Explicit) return null;

            Selectable prevDown = srcNav.selectOnDown;
            if (ReferenceEquals(prevDown, added)) prevDown = added.navigation.selectOnDown;
            srcNav.selectOnDown = added;
            source.navigation = srcNav;

            Navigation addNav = added.navigation;
            addNav.mode = Navigation.Mode.Explicit;
            addNav.selectOnUp = source;
            addNav.selectOnDown = prevDown;
            addNav.selectOnLeft = srcNav.selectOnLeft;
            addNav.selectOnRight = srcNav.selectOnRight;
            added.navigation = addNav;

            if (prevDown != null)
            {
                Navigation downNav = prevDown.navigation;
                if (downNav.mode == Navigation.Mode.Explicit && ReferenceEquals(downNav.selectOnUp, source))
                {
                    downNav.selectOnUp = added;
                    prevDown.navigation = downNav;
                }
            }
            return prevDown;
        }

        private static void RestoreNavigation(MenuEntry entry)
        {
            if (entry == null || entry.SourceButton == null) return;
            Navigation srcNav = entry.SourceButton.navigation;
            if (srcNav.mode == Navigation.Mode.Explicit && ReferenceEquals(srcNav.selectOnDown, entry.AddedButton))
            {
                srcNav.selectOnDown = entry.PreviousDown;
                entry.SourceButton.navigation = srcNav;
            }
            if (entry.PreviousDown != null)
            {
                Navigation downNav = entry.PreviousDown.navigation;
                if (downNav.mode == Navigation.Mode.Explicit && ReferenceEquals(downNav.selectOnUp, entry.AddedButton))
                {
                    downNav.selectOnUp = entry.SourceButton;
                    entry.PreviousDown.navigation = downNav;
                }
            }
        }
    }

    [HarmonyPatch(typeof(UI_Common_MenuView), "Start")]
    internal static class EscMenuStartPatch
    {
        private static void Postfix(UI_Common_MenuView __instance)
        {
            ShapeOfDreamsSaveManager mod = ShapeOfDreamsSaveManager.Instance;
            if (mod != null && mod.Menus != null)
            {
                mod.Menus.AttachEscMenu(__instance);
            }
        }
    }

    [HarmonyPatch(typeof(UI_Title_TitleView), "Start")]
    internal static class TitleMenuStartPatch
    {
        private static void Postfix(UI_Title_TitleView __instance)
        {
            ShapeOfDreamsSaveManager mod = ShapeOfDreamsSaveManager.Instance;
            if (mod != null && mod.Menus != null)
            {
                mod.Menus.AttachTitleMenu(__instance);
            }
        }
    }
}
