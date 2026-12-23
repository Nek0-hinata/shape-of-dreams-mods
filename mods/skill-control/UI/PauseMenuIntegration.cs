using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ShapeOfDreamsSkillControl
{
    internal sealed class PauseMenuIntegration
    {
        private const string ButtonName = "ShapeOfDreams_CombatInsightButton";
        private readonly Action _openWindow;
        private readonly List<MenuEntry> _entries = new List<MenuEntry>();
        private float _nextProbe;
        private bool _ready;
        private MenuEntry _activeEntry;

        private sealed class MenuEntry
        {
            public Component Menu;
            public IMenuView MenuView;
            public Component ListView;
            public Button Button;
        }

        public PauseMenuIntegration(Action openWindow)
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
            _nextProbe = Time.unscaledTime + 1f;
            Probe();
        }

        public void RefreshLocalization()
        {
            string label = Loc.T("战斗洞察", "Combat Insight");
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Button == null) continue;
                TMP_Text[] texts = _entries[i].Button.GetComponentsInChildren<TMP_Text>(true);
                for (int j = 0; j < texts.Length; j++) texts[j].text = label;
            }
        }

        public void NotifyWindowClosed()
        {
            if (_activeEntry == null) return;
            MenuEntry e = _activeEntry;
            _activeEntry = null;

            // Only restore menuListView if the parent pause menu is still actively showing.
            if (e.Menu == null || !IsMenuShowing(e)) return;

            if (!InvokeNoArg(e.Menu, "SetMenuState"))
            {
                InvokeNoArg(e.ListView, "Show");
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
                if (_entries[i].Button != null) UnityEngine.Object.Destroy(_entries[i].Button.gameObject);
            }
            _entries.Clear();
        }

        private void Probe()
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (_entries[i].Menu == null || _entries[i].Button == null) _entries.RemoveAt(i);
            }

            GlobalUIManager mgr = GlobalUIManager.softInstance;
            if (mgr == null || mgr.currentMenuView == null) return;

            Component menu = mgr.currentMenuView as Component;
            if (menu == null || !menu.gameObject.scene.IsValid() || HasMenu(menu)) return;

            Component listView = ReadMember(menu, "menuListView") as Component;
            if (listView == null) return;
            Button settings = FindSettingsButton(listView.gameObject);
            if (settings == null || settings.transform.parent == null) return;

            // Search the exact parent where cloned buttons live so deduplication works on reload.
            Transform existing = settings.transform.parent.Find(ButtonName);
            Button btn = existing != null ? existing.GetComponent<Button>() : null;
            if (btn == null)
            {
                GameObject clone = UnityEngine.Object.Instantiate(settings.gameObject, settings.transform.parent, false);
                clone.name = ButtonName;
                clone.transform.SetSiblingIndex(settings.transform.GetSiblingIndex() + 1);
                btn = clone.GetComponent<Button>();
            }
            if (btn == null) return;

            // Disable & strip DewLocalizedText immediately so Start() cannot overwrite our label on the same frame.
            DewLocalizedText[] loc = btn.GetComponentsInChildren<DewLocalizedText>(true);
            for (int j = 0; j < loc.Length; j++)
            {
                if (loc[j] == null) continue;
                loc[j].enabled = false;
                try { UnityEngine.Object.DestroyImmediate(loc[j]); }
                catch { UnityEngine.Object.Destroy(loc[j]); }
            }

            MenuEntry entry = new MenuEntry();
            entry.Menu = menu;
            entry.MenuView = mgr.currentMenuView;
            entry.ListView = listView;
            entry.Button = btn;
            btn.onClick = new Button.ButtonClickedEvent();
            MenuEntry captured = entry;
            btn.onClick.AddListener(delegate
            {
                _activeEntry = captured;
                if (!SetMenuStateCustom(captured.Menu)) InvokeNoArg(captured.ListView, "Hide");
                _openWindow();
            });
            _entries.Add(entry);
            RefreshLocalization();
        }

        private static bool IsMenuShowing(MenuEntry e)
        {
            try
            {
                if (e.MenuView != null) return e.MenuView.IsShowing();
                if (e.Menu == null) return false;
                MethodInfo m = e.Menu.GetType().GetMethod("IsShowing", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (m != null && m.GetParameters().Length == 0 && m.ReturnType == typeof(bool))
                {
                    return (bool)m.Invoke(e.Menu, null);
                }
            }
            catch
            {
            }
            return false;
        }

        private bool HasMenu(Component menu)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (ReferenceEquals(_entries[i].Menu, menu)) return true;
            }
            return false;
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

        private static bool SetMenuStateCustom(Component menu)
        {
            try
            {
                MethodInfo m = menu.GetType().GetMethod("SetState", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (m == null) return false;
                ParameterInfo[] p = m.GetParameters();
                if (p.Length != 1 || !p[0].ParameterType.IsEnum) return false;
                m.Invoke(menu, new[] { Enum.ToObject(p[0].ParameterType, 100) });
                return true;
            }
            catch { return false; }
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
            catch { return false; }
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
            catch { return null; }
        }
    }
}
