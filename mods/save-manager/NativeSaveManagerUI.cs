using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ShapeOfDreamsSaveManager
{
    public partial class ShapeOfDreamsSaveManager
    {
        /// <summary>
        /// The active UI implementation. It adds a Save Manager entry beside the
        /// game's existing ESC-menu actions and opens a dedicated DewGUI window.
        /// The old AssetBundle implementation remains in source only so existing
        /// save logic can be compared during migration.
        /// </summary>
        private sealed class NativeSaveManagerUI
        {
            private const float RefreshInterval = 0.2f;
            private const float ProbeInterval = 0.75f;
            private const string MenuButtonName = "ShapeOfDreams_SaveManagerButton";
            private const string SettingsTabName = "ShapeOfDreams_SaveManagerSettingsTab";
            private const string SettingsPageName = "ShapeOfDreams_NativeSaveManagerContent";

            private readonly ShapeOfDreamsSaveManager _owner;
            private readonly List<SettingsEntry> _settingsEntries = new List<SettingsEntry>();
            private readonly List<OfficialMenuEntry> _officialMenuEntries = new List<OfficialMenuEntry>();
            private readonly Dictionary<string, Type> _typeCache = new Dictionary<string, Type>(StringComparer.Ordinal);
            private readonly List<NativePage> _pages = new List<NativePage>();

            private bool _ready;
            private bool _dirty = true;
            private float _nextRefresh;
            private float _nextProbe;
            private string _lastLanguage = "";
            private Action _refreshDialogLocalization;
            private UI_Window _standaloneWindow;
            private NativePage _standalonePage;
            private BackHandler _standaloneBackHandler;
            private bool _cursorVisibleBefore;
            private CursorLockMode _cursorLockBefore;
            private bool _standaloneCursorCaptured;
            private UI_Window _dialogWindow;
            private BackHandler _dialogBackHandler;
            private bool _openedFromOfficialMenu;
            private OfficialMenuEntry _activeOfficialMenu;
            private string _lastContinueData;

            private sealed class OfficialMenuEntry
            {
                internal Component menu;
                internal Component menuListView;
                internal Button sourceButton;
                internal Selectable previousDown;
                internal Button button;
                internal Component label;
                internal bool isTitle;
                internal CanvasGroup titleGroup;
                internal bool groupInteractable;
                internal bool groupRaycasts;
            }

            private sealed class SettingsEntry
            {
                internal UI_Settings_View view;
                internal UI_Toggle sourceToggle;
                internal Button sourceButton;
                internal Selectable previousRight;
                internal UI_Toggle tabToggle;
                internal Button tabButton;
                internal GameObject contentReference;
                internal GameObject contentRoot;
                internal NativePage page;
                internal int index;
                internal int returnIndex;
                internal UnityAction applyAction;
                internal UnityAction undoAction;
                internal UnityAction backAction;
                internal UnityAction showAction;
            }

            private sealed class LocalizedTextBinding
            {
                internal TMP_Text target;
                internal string zh;
                internal string en;
            }

            private sealed class NativePage
            {
                internal GameObject root;
                internal bool standalone;
                internal readonly List<LocalizedTextBinding> localized = new List<LocalizedTextBinding>();
                internal GameObject[] sectionObjects;
                internal UI_Toggle[] sectionTabs;
                internal int section;
                internal TMP_Text statusText;
                internal TMP_Text runStateText;
                internal TMP_Text selectedSummary;
                internal TMP_Text autoStateText;
                internal TMP_Text hotSelectedText;
                internal TMP_Text hotWarningText;
                internal TMP_InputField manualName;
                internal TMP_InputField manualTag;
                internal TMP_Dropdown filterDropdown;
                internal ScrollRect slotScroll;
                internal Transform slotContent;
                internal TMP_InputField intervalInput;
                internal TMP_InputField runLimitInput;
                internal TMP_InputField backupLimitInput;
                internal UI_Toggle stageToggle;
                internal UI_Toggle timedToggle;
                internal UI_Toggle closeAfterToggle;
                internal Button latestButton;
                internal Button activateContinueButton;
                internal Button hotLoadButton;
                internal Button hotLoadNowButton;
                internal Button directLoadButton;
                internal Button libraryDirectButton;
                internal Button deleteButton;
                internal Button protectButton;
                internal TMP_InputField searchInput;
                internal Button forceAutoButton;
                internal Button clearRunButton;
                internal Button clearAllButton;
                internal Button reloadModsButton;
                internal Button standaloneApplyButton;
                internal bool syncing;
                internal bool pendingLoaded;
                internal bool pendingDirty;
                internal bool dirty = true;
                internal string slotSignature = "";
                internal readonly List<SlotRow> slotRows = new List<SlotRow>();
                internal readonly List<SaveSlot> renderedSlots = new List<SaveSlot>();
                internal TMP_Text emptySlotText;
            }

            private sealed class SlotRow
            {
                internal Button button;
                internal TMP_Text[] texts;
                internal string slotId;
            }

            internal NativeSaveManagerUI(ShapeOfDreamsSaveManager owner)
            {
                _owner = owner;
            }

            internal bool IsReady
            {
                get { return _ready; }
            }

            internal bool IsVisible
            {
                get { return IsStandaloneVisible || _dialogWindow != null; }
            }

            private bool IsStandaloneVisible
            {
                get { return _standaloneWindow != null && _standaloneWindow.gameObject.activeInHierarchy; }
            }

            internal bool IsDialogOpen { get { return _dialogWindow != null; } }

            internal void Initialize()
            {
                _ready = true;
                _lastLanguage = GetLanguageKey();
                ProbeOfficialMenus();
            }

            internal void Dispose()
            {
                _ready = false;
                CloseDialog();
                CloseStandalone();
                DestroyStandalone();

                for (int i = _officialMenuEntries.Count - 1; i >= 0; i--)
                {
                    RestoreOfficialMenuNavigation(_officialMenuEntries[i]);
                    if (_officialMenuEntries[i].button != null)
                    {
                        UnityEngine.Object.Destroy(_officialMenuEntries[i].button.gameObject);
                    }
                }
                _officialMenuEntries.Clear();

                for (int i = _settingsEntries.Count - 1; i >= 0; i--)
                {
                    RestoreSettingsEntry(_settingsEntries[i]);
                }
                _settingsEntries.Clear();
                _pages.Clear();
            }

            internal void MarkDirty()
            {
                _dirty = true;
                for (int i = 0; i < _pages.Count; i++)
                {
                    _pages[i].dirty = true;
                }
            }

            internal void Tick()
            {
                if (!_ready)
                {
                    return;
                }

                float now = Time.unscaledTime;
                if (IsStandaloneVisible) FitNativeWindow(_standaloneWindow, 1320f, 860f);
                FitNativeWindow(_dialogWindow, 820f, 520f);
                if (now >= _nextProbe)
                {
                    _nextProbe = now + ProbeInterval;
                    ProbeOfficialMenus();
                    ProbeTitleMenus();
                    string continueData = DewSave.profileContinue == null ? null : DewSave.profileContinue.continueData;
                    if (!ReferenceEquals(continueData, _lastContinueData))
                    {
                        _lastContinueData = continueData;
                        _owner.RefreshTitleContinue();
                    }
                }

                string language = GetLanguageKey();
                if (!string.Equals(language, _lastLanguage, StringComparison.OrdinalIgnoreCase))
                {
                    _lastLanguage = language;
                    RefreshAllLocalization();
                    MarkDirty();
                }

                if (now < _nextRefresh && !_dirty)
                {
                    return;
                }
                _nextRefresh = now + RefreshInterval;
                _dirty = false;
                RefreshAllPages(false);
            }

            internal void Toggle()
            {
                if (_dialogWindow != null) { CloseDialog(); return; }
                if (IsStandaloneVisible)
                {
                    RequestCloseStandalone();
                }
                else
                {
                    OpenStandalone();
                }
            }

            private static void FitNativeWindow(UI_Window window, float width, float height)
            {
                if (window == null) return;
                RectTransform canvas = DewGUI.canvasTransform as RectTransform;
                if (canvas == null || canvas.rect.width <= 0f || canvas.rect.height <= 0f) return;
                float scale = Mathf.Min(1f, Mathf.Min((canvas.rect.width - 40f) / width, (canvas.rect.height - 40f) / height));
                window.transform.localScale = Vector3.one * Mathf.Max(0.1f, scale);
            }

            internal void Hide()
            {
                CloseDialog();
                CloseStandalone();
            }

            private void ProbeOfficialMenus()
            {
                for (int i = _officialMenuEntries.Count - 1; i >= 0; i--)
                {
                    OfficialMenuEntry existing = _officialMenuEntries[i];
                    if (existing.menu == null || existing.button == null)
                    {
                        RestoreOfficialMenuNavigation(existing);
                        _officialMenuEntries.RemoveAt(i);
                    }
                }

                Type menuType = FindTypeBySimpleName("UI_Common_MenuView");
                if (menuType == null)
                {
                    return;
                }

                UnityEngine.Object[] menus;
                try
                {
                    menus = Resources.FindObjectsOfTypeAll(menuType);
                }
                catch
                {
                    return;
                }

                for (int i = 0; i < menus.Length; i++)
                {
                    Component menu = menus[i] as Component;
                    if (menu == null || menu.gameObject == null || !menu.gameObject.scene.IsValid() || FindOfficialMenuEntry(menu) != null)
                    {
                        continue;
                    }

                    Component menuListView = GetMemberValue(menu, "menuListView") as Component;
                    if (menuListView == null)
                    {
                        continue;
                    }

                    Button settingsButton = FindSettingsButton(menuListView.gameObject);
                    if (settingsButton == null)
                    {
                        continue;
                    }

                    Button entryButton = FindNamedButton(menuListView.gameObject, MenuButtonName);
                    if (entryButton == null)
                    {
                        GameObject clone = UnityEngine.Object.Instantiate(settingsButton.gameObject, settingsButton.transform.parent, false);
                        clone.name = MenuButtonName;
                        clone.transform.SetSiblingIndex(settingsButton.transform.GetSiblingIndex() + 1);
                        entryButton = clone.GetComponent<Button>();
                    }
                    if (entryButton == null)
                    {
                        continue;
                    }

                    OfficialMenuEntry entry = new OfficialMenuEntry();
                    entry.menu = menu;
                    entry.menuListView = menuListView;
                    entry.sourceButton = settingsButton;
                    entry.button = entryButton;
                    entry.label = FindPrimaryTextComponent(entryButton.gameObject);
                    entryButton.onClick = new Button.ButtonClickedEvent();
                    OfficialMenuEntry captured = entry;
                    entryButton.onClick.AddListener(delegate { OpenFromOfficialMenu(captured); });
                    entry.previousDown = ConfigureOfficialMenuNavigation(settingsButton, entryButton);
                    _officialMenuEntries.Add(entry);
                    UpdateOfficialMenuLabel(entry);
                    Debug.Log("[ShapeOfDreamsSaveManager] Added Save Manager to the ESC menu.");
                }
            }

            private void ProbeTitleMenus()
            {
                foreach (UI_Title_TitleView title in Resources.FindObjectsOfTypeAll<UI_Title_TitleView>())
                {
                    if (title == null || !title.gameObject.scene.IsValid() || title.mainSection == null || FindOfficialMenuEntry(title) != null) continue;
                    Button source = FindSettingsButton(title.mainSection);
                    if (source == null)
                    {
                        foreach (Button candidate in title.mainSection.GetComponentsInChildren<Button>(true))
                            if (candidate.GetComponent<UI_Title_ContinueDreaming>() == null && candidate.GetComponentInChildren<TMP_Text>(true) != null)
                            { source = candidate; break; }
                    }
                    if (source == null) continue;
                    GameObject clone = UnityEngine.Object.Instantiate(source.gameObject, source.transform.parent, false);
                    clone.name = MenuButtonName;
                    clone.transform.SetSiblingIndex(source.transform.GetSiblingIndex() + 1);
                    Button button = clone.GetComponent<Button>();
                    button.onClick = new Button.ButtonClickedEvent();
                    OfficialMenuEntry entry = new OfficialMenuEntry { menu = title, menuListView = title, sourceButton = source,
                        button = button, label = FindPrimaryTextComponent(clone), isTitle = true, titleGroup = title.mainButtonsGroup };
                    entry.previousDown = ConfigureOfficialMenuNavigation(source, button);
                    // Some title layouts position buttons manually rather than with a LayoutGroup.
                    if (source.transform.parent.GetComponent<LayoutGroup>() == null)
                    {
                        RectTransform rect = clone.transform as RectTransform;
                        float bottom = (source.transform as RectTransform).anchoredPosition.y;
                        foreach (Button sibling in source.transform.parent.GetComponentsInChildren<Button>(true))
                            if (sibling != button && sibling.transform.parent == source.transform.parent)
                                bottom = Mathf.Min(bottom, (sibling.transform as RectTransform).anchoredPosition.y);
                        rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, bottom - Mathf.Max(rect.rect.height, 48f) - 8f);
                    }
                    button.onClick.AddListener(delegate { _owner._tab = 0; OpenFromOfficialMenu(entry); });
                    _officialMenuEntries.Add(entry);
                    UpdateOfficialMenuLabel(entry);
                    clone.SetActive(true);
                    Debug.Log("[ShapeOfDreamsSaveManager] Added Save Manager to title menu.");
                }
            }

            private OfficialMenuEntry FindOfficialMenuEntry(Component menu)
            {
                for (int i = 0; i < _officialMenuEntries.Count; i++)
                {
                    if (ReferenceEquals(_officialMenuEntries[i].menu, menu))
                    {
                        return _officialMenuEntries[i];
                    }
                }
                return null;
            }

            private static Button FindNamedButton(GameObject root, string name)
            {
                Button[] buttons = root.GetComponentsInChildren<Button>(true);
                for (int i = 0; i < buttons.Length; i++)
                {
                    if (string.Equals(buttons[i].gameObject.name, name, StringComparison.Ordinal))
                    {
                        return buttons[i];
                    }
                }
                return null;
            }

            private static Button FindSettingsButton(GameObject root)
            {
                Button[] buttons = root.GetComponentsInChildren<Button>(true);
                for (int i = 0; i < buttons.Length; i++)
                {
                    Button button = buttons[i];
                    for (int j = 0; j < button.onClick.GetPersistentEventCount(); j++)
                    {
                        if (string.Equals(button.onClick.GetPersistentMethodName(j), "OpenSettings", StringComparison.Ordinal))
                        {
                            return button;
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

            private static Selectable ConfigureOfficialMenuNavigation(Button source, Button added)
            {
                Navigation sourceNavigation = source.navigation;
                if (sourceNavigation.mode != Navigation.Mode.Explicit)
                {
                    return null;
                }

                Selectable previousDown = sourceNavigation.selectOnDown;
                if (ReferenceEquals(previousDown, added))
                {
                    previousDown = added.navigation.selectOnDown;
                }
                sourceNavigation.selectOnDown = added;
                source.navigation = sourceNavigation;

                Navigation addedNavigation = added.navigation;
                addedNavigation.mode = Navigation.Mode.Explicit;
                addedNavigation.selectOnUp = source;
                addedNavigation.selectOnDown = previousDown;
                addedNavigation.selectOnLeft = sourceNavigation.selectOnLeft;
                addedNavigation.selectOnRight = sourceNavigation.selectOnRight;
                added.navigation = addedNavigation;

                if (previousDown != null)
                {
                    Navigation downNavigation = previousDown.navigation;
                    if (downNavigation.mode == Navigation.Mode.Explicit && ReferenceEquals(downNavigation.selectOnUp, source))
                    {
                        downNavigation.selectOnUp = added;
                        previousDown.navigation = downNavigation;
                    }
                }
                return previousDown;
            }

            private static void RestoreOfficialMenuNavigation(OfficialMenuEntry entry)
            {
                if (entry == null || entry.sourceButton == null)
                {
                    return;
                }

                Navigation sourceNavigation = entry.sourceButton.navigation;
                if (sourceNavigation.mode == Navigation.Mode.Explicit && ReferenceEquals(sourceNavigation.selectOnDown, entry.button))
                {
                    sourceNavigation.selectOnDown = entry.previousDown;
                    entry.sourceButton.navigation = sourceNavigation;
                }

                if (entry.previousDown != null)
                {
                    Navigation downNavigation = entry.previousDown.navigation;
                    if (downNavigation.mode == Navigation.Mode.Explicit && ReferenceEquals(downNavigation.selectOnUp, entry.button))
                    {
                        downNavigation.selectOnUp = entry.sourceButton;
                        entry.previousDown.navigation = downNavigation;
                    }
                }
            }

            private static Component FindPrimaryTextComponent(GameObject root)
            {
                TMP_Text[] texts = root.GetComponentsInChildren<TMP_Text>(true);
                if (texts.Length == 0)
                {
                    return null;
                }
                TMP_Text best = texts[0];
                for (int i = 1; i < texts.Length; i++)
                {
                    if (texts[i] != null && (best == null || texts[i].fontSize > best.fontSize))
                    {
                        best = texts[i];
                    }
                }
                return best;
            }

            private void UpdateOfficialMenuLabels()
            {
                for (int i = 0; i < _officialMenuEntries.Count; i++)
                {
                    UpdateOfficialMenuLabel(_officialMenuEntries[i]);
                }
            }

            private static void UpdateOfficialMenuLabel(OfficialMenuEntry entry)
            {
                if (entry != null && entry.button != null)
                {
                    RemoveLocalizationComponents(entry.button.gameObject);
                    SetAllTexts(entry.button.gameObject, Text("存档管理", "Save Manager"));
                    return;
                }
                TMP_Text label = entry == null ? null : entry.label as TMP_Text;
                if (label != null)
                {
                    RemoveLocalizationComponents(label.gameObject);
                    label.text = Text("存档管理", "Save Manager");
                }
            }

            private void OpenFromOfficialMenu(OfficialMenuEntry entry)
            {
                if (!_ready || entry == null || entry.menu == null || entry.menuListView == null)
                {
                    return;
                }

                if (IsStandaloneVisible)
                {
                    _openedFromOfficialMenu = false;
                    _activeOfficialMenu = null;
                    CloseStandalone();
                }

                _activeOfficialMenu = entry;
                _openedFromOfficialMenu = true;
                _owner._tab = 0;
                if (entry.isTitle && entry.titleGroup != null)
                {
                    entry.groupInteractable = entry.titleGroup.interactable;
                    entry.groupRaycasts = entry.titleGroup.blocksRaycasts;
                    entry.titleGroup.interactable = false;
                    entry.titleGroup.blocksRaycasts = false;
                }
                else if (!entry.isTitle && !SetOfficialMenuCustomState(entry.menu))
                {
                    InvokeNoArg(entry.menuListView, "Hide");
                }
                OpenStandalone();
            }

            private void ReturnToOfficialMenu()
            {
                OfficialMenuEntry entry = _activeOfficialMenu;
                _openedFromOfficialMenu = false;
                _activeOfficialMenu = null;
                if (entry == null || entry.menu == null)
                {
                    return;
                }

                if (entry.isTitle)
                {
                    if (entry.titleGroup != null)
                    {
                        entry.titleGroup.interactable = entry.groupInteractable;
                        entry.titleGroup.blocksRaycasts = entry.groupRaycasts;
                    }
                    _owner.RefreshTitleContinue();
                }
                else if (!InvokeNoArg(entry.menu, "SetMenuState"))
                {
                    InvokeNoArg(entry.menuListView, "Show");
                }
                if (EventSystem.current != null && entry.button != null && entry.button.gameObject.activeInHierarchy)
                {
                    EventSystem.current.SetSelectedGameObject(entry.button.gameObject);
                }
            }

            private static bool SetOfficialMenuCustomState(Component menu)
            {
                try
                {
                    MethodInfo method = menu.GetType().GetMethod("SetState", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (method == null)
                    {
                        return false;
                    }
                    ParameterInfo[] parameters = method.GetParameters();
                    if (parameters.Length != 1 || !parameters[0].ParameterType.IsEnum)
                    {
                        return false;
                    }
                    method.Invoke(menu, new[] { Enum.ToObject(parameters[0].ParameterType, 100) });
                    return true;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ShapeOfDreamsSaveManager] Could not enter the Save Manager menu state: " + ex.Message);
                    return false;
                }
            }

            private Type FindTypeBySimpleName(string simpleName)
            {
                Type cached;
                if (_typeCache.TryGetValue(simpleName, out cached))
                {
                    return cached;
                }

                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    Type direct = assemblies[i].GetType(simpleName, false);
                    if (direct != null)
                    {
                        _typeCache[simpleName] = direct;
                        return direct;
                    }

                    Type[] types;
                    try
                    {
                        types = assemblies[i].GetTypes();
                    }
                    catch (ReflectionTypeLoadException ex)
                    {
                        types = ex.Types;
                    }
                    catch
                    {
                        continue;
                    }
                    for (int j = 0; j < types.Length; j++)
                    {
                        if (types[j] != null && string.Equals(types[j].Name, simpleName, StringComparison.Ordinal))
                        {
                            _typeCache[simpleName] = types[j];
                            return types[j];
                        }
                    }
                }
                _typeCache[simpleName] = null;
                return null;
            }

            private static object GetMemberValue(object target, string name)
            {
                if (target == null)
                {
                    return null;
                }
                try
                {
                    Type type = target.GetType();
                    FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (field != null)
                    {
                        return field.GetValue(target);
                    }
                    PropertyInfo property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    return property == null ? null : property.GetValue(target, null);
                }
                catch
                {
                    return null;
                }
            }

            private static bool InvokeNoArg(object target, string name)
            {
                if (target == null)
                {
                    return false;
                }
                try
                {
                    MethodInfo method = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (method == null || method.GetParameters().Length != 0)
                    {
                        return false;
                    }
                    method.Invoke(target, null);
                    return true;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ShapeOfDreamsSaveManager] Menu call failed: " + name + " - " + ex.Message);
                    return false;
                }
            }

            private void ProbeOfficialSettingsViews()
            {
                for (int i = _settingsEntries.Count - 1; i >= 0; i--)
                {
                    SettingsEntry entry = _settingsEntries[i];
                    if (entry.view == null || entry.tabButton == null || entry.contentRoot == null)
                    {
                        RestoreSettingsEntry(entry);
                        _settingsEntries.RemoveAt(i);
                    }
                }

                UI_Settings_View[] views;
                try
                {
                    views = Resources.FindObjectsOfTypeAll<UI_Settings_View>();
                }
                catch
                {
                    return;
                }

                for (int i = 0; i < views.Length; i++)
                {
                    UI_Settings_View view = views[i];
                    if (view == null || view.gameObject == null || !view.gameObject.scene.IsValid() || FindEntry(view) != null)
                    {
                        continue;
                    }
                    TryInstallSettingsEntry(view);
                }
            }

            private SettingsEntry FindEntry(UI_Settings_View view)
            {
                for (int i = 0; i < _settingsEntries.Count; i++)
                {
                    if (ReferenceEquals(_settingsEntries[i].view, view))
                    {
                        return _settingsEntries[i];
                    }
                }
                return null;
            }

            private void TryInstallSettingsEntry(UI_Settings_View view)
            {
                GameObject contentRoot = null;
                GameObject tabObject = null;
                try
                {
                    if (view.toggleGroup == null || view.categoryObjects == null || view.categoryObjects.Length == 0)
                    {
                        return;
                    }

                    UI_Toggle sourceToggle = FindHighestIndexedToggle(view.toggleGroup);
                    if (sourceToggle == null || sourceToggle.GetComponent<Button>() == null)
                    {
                        return;
                    }

                    GameObject contentReference = view.categoryObjects[view.categoryObjects.Length - 1];
                    if (contentReference == null || contentReference.transform.parent == null)
                    {
                        return;
                    }

                    contentRoot = CreateContentRoot(contentReference, SettingsPageName);
                    NativePage page = BuildNativePage(contentRoot, false);
                    contentRoot.SetActive(false);

                    tabObject = UnityEngine.Object.Instantiate(sourceToggle.gameObject, sourceToggle.transform.parent, false);
                    tabObject.name = SettingsTabName;
                    tabObject.transform.SetSiblingIndex(sourceToggle.transform.GetSiblingIndex() + 1);
                    UI_Toggle tabToggle = tabObject.GetComponent<UI_Toggle>();
                    Button tabButton = tabObject.GetComponent<Button>();
                    if (tabToggle == null || tabButton == null)
                    {
                        throw new InvalidOperationException("The cloned Settings tab has no native toggle/button.");
                    }

                    SettingsEntry entry = new SettingsEntry();
                    entry.view = view;
                    entry.sourceToggle = sourceToggle;
                    entry.sourceButton = sourceToggle.GetComponent<Button>();
                    entry.tabToggle = tabToggle;
                    entry.tabButton = tabButton;
                    entry.contentReference = contentReference;
                    entry.contentRoot = contentRoot;
                    entry.page = page;
                    entry.index = view.categoryObjects.Length;
                    entry.returnIndex = 0;

                    tabToggle.index = entry.index;
                    tabToggle.onClick = new UnityEvent();
                    tabToggle.onIsCheckedChanged = new UnityEvent<bool>();
                    RemoveLocalizationComponents(tabObject);
                    SetAllTexts(tabObject, Text("存档管理", "Save Manager"));
                    tabButton.onClick = new Button.ButtonClickedEvent();
                    tabButton.onClick.AddListener(delegate
                    {
                        if (entry.view != null && entry.view.toggleGroup != null)
                        {
                            int current = entry.view.toggleGroup.currentIndex;
                            if (current != entry.index)
                            {
                                entry.returnIndex = current;
                            }
                            entry.tabToggle.isChecked = true;
                            RefreshPage(entry.page, true);
                            FocusFirst(entry.page);
                        }
                    });
                    tabToggle.onIsCheckedChanged.AddListener(delegate (bool selected)
                    {
                        if (selected)
                        {
                            RefreshPage(entry.page, true);
                        }
                    });
                    entry.previousRight = ConfigureSettingsTabNavigation(entry.sourceButton, entry.tabButton);

                    GameObject[] extended = new GameObject[view.categoryObjects.Length + 1];
                    Array.Copy(view.categoryObjects, extended, view.categoryObjects.Length);
                    extended[entry.index] = contentRoot;
                    view.categoryObjects = extended;

                    entry.applyAction = delegate { ApplyPendingSettings(entry.page); };
                    entry.undoAction = delegate
                    {
                        if (entry.view != null && entry.view.toggleGroup != null && entry.view.toggleGroup.currentIndex == entry.index)
                        {
                            DiscardPendingSettings(entry.page);
                        }
                    };
                    entry.backAction = delegate { DiscardPendingSettings(entry.page); };
                    entry.showAction = delegate
                    {
                        entry.page.pendingLoaded = false;
                        entry.page.dirty = true;
                    };
                    if (view.applyButton != null)
                    {
                        view.applyButton.onClick.AddListener(entry.applyAction);
                    }
                    if (view.undoButton != null)
                    {
                        view.undoButton.onClick.AddListener(entry.undoAction);
                    }
                    if (view.onGoBack != null)
                    {
                        view.onGoBack.AddListener(entry.backAction);
                    }
                    if (view.onShow != null)
                    {
                        view.onShow.AddListener(entry.showAction);
                    }

                    _settingsEntries.Add(entry);
                    _pages.Add(page);
                    Debug.Log("[ShapeOfDreamsSaveManager] Installed native DewGUI Save Manager Settings page.");
                }
                catch (Exception ex)
                {
                    if (tabObject != null)
                    {
                        UnityEngine.Object.Destroy(tabObject);
                    }
                    if (contentRoot != null)
                    {
                        UnityEngine.Object.Destroy(contentRoot);
                    }
                    Debug.LogWarning("[ShapeOfDreamsSaveManager] Native Settings page installation will retry: " + ex.Message);
                }
            }

            private void RestoreSettingsEntry(SettingsEntry entry)
            {
                if (entry == null)
                {
                    return;
                }

                if (entry.view != null)
                {
                    if (entry.view.applyButton != null && entry.applyAction != null)
                    {
                        entry.view.applyButton.onClick.RemoveListener(entry.applyAction);
                    }
                    if (entry.view.undoButton != null && entry.undoAction != null)
                    {
                        entry.view.undoButton.onClick.RemoveListener(entry.undoAction);
                    }
                    if (entry.view.onGoBack != null && entry.backAction != null)
                    {
                        entry.view.onGoBack.RemoveListener(entry.backAction);
                    }
                    if (entry.view.onShow != null && entry.showAction != null)
                    {
                        entry.view.onShow.RemoveListener(entry.showAction);
                    }

                    int removedIndex = -1;
                    GameObject[] categories = entry.view.categoryObjects;
                    if (categories != null)
                    {
                        List<GameObject> kept = new List<GameObject>(categories.Length);
                        for (int i = 0; i < categories.Length; i++)
                        {
                            if (ReferenceEquals(categories[i], entry.contentRoot))
                            {
                                removedIndex = i;
                            }
                            else
                            {
                                kept.Add(categories[i]);
                            }
                        }
                        if (removedIndex >= 0)
                        {
                            entry.view.categoryObjects = kept.ToArray();
                            UI_Toggle[] toggles = entry.view.toggleGroup == null
                                ? new UI_Toggle[0]
                                : entry.view.toggleGroup.GetComponentsInChildren<UI_Toggle>(true);
                            for (int i = 0; i < toggles.Length; i++)
                            {
                                if (toggles[i] != null && toggles[i] != entry.tabToggle && toggles[i].index > removedIndex)
                                {
                                    toggles[i].index--;
                                }
                            }
                        }
                    }
                }

                if (entry.sourceButton != null)
                {
                    Navigation navigation = entry.sourceButton.navigation;
                    if (navigation.mode == Navigation.Mode.Explicit && ReferenceEquals(navigation.selectOnRight, entry.tabButton))
                    {
                        navigation.selectOnRight = entry.previousRight;
                        entry.sourceButton.navigation = navigation;
                    }
                }
                if (entry.previousRight != null)
                {
                    Navigation navigation = entry.previousRight.navigation;
                    if (navigation.mode == Navigation.Mode.Explicit && ReferenceEquals(navigation.selectOnLeft, entry.tabButton))
                    {
                        navigation.selectOnLeft = entry.sourceButton;
                        entry.previousRight.navigation = navigation;
                    }
                }

                if (entry.tabButton != null)
                {
                    UnityEngine.Object.Destroy(entry.tabButton.gameObject);
                }
                if (entry.contentRoot != null)
                {
                    UnityEngine.Object.Destroy(entry.contentRoot);
                }
                if (entry.page != null)
                {
                    _pages.Remove(entry.page);
                }
            }

            private static UI_Toggle FindHighestIndexedToggle(UI_ToggleGroup group)
            {
                UI_Toggle[] toggles = group.GetComponentsInChildren<UI_Toggle>(true);
                UI_Toggle best = null;
                int bestIndex = int.MinValue;
                for (int i = 0; i < toggles.Length; i++)
                {
                    UI_Toggle toggle = toggles[i];
                    if (toggle == null || string.Equals(toggle.gameObject.name, SettingsTabName, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    if (toggle.index > bestIndex)
                    {
                        bestIndex = toggle.index;
                        best = toggle;
                    }
                }
                return best;
            }

            private static Selectable ConfigureSettingsTabNavigation(Button source, Button added)
            {
                if (source == null || added == null)
                {
                    return null;
                }
                Navigation sourceNavigation = source.navigation;
                if (sourceNavigation.mode != Navigation.Mode.Explicit)
                {
                    return null;
                }
                Selectable previousRight = sourceNavigation.selectOnRight;
                sourceNavigation.selectOnRight = added;
                source.navigation = sourceNavigation;

                Navigation addedNavigation = added.navigation;
                addedNavigation.mode = Navigation.Mode.Explicit;
                addedNavigation.selectOnLeft = source;
                addedNavigation.selectOnRight = previousRight;
                addedNavigation.selectOnUp = sourceNavigation.selectOnUp;
                addedNavigation.selectOnDown = sourceNavigation.selectOnDown;
                added.navigation = addedNavigation;

                if (previousRight != null)
                {
                    Navigation rightNavigation = previousRight.navigation;
                    if (rightNavigation.mode == Navigation.Mode.Explicit && ReferenceEquals(rightNavigation.selectOnLeft, source))
                    {
                        rightNavigation.selectOnLeft = added;
                        previousRight.navigation = rightNavigation;
                    }
                }
                return previousRight;
            }

            private static GameObject CreateContentRoot(GameObject reference, string name)
            {
                RectTransform referenceRect = reference.transform as RectTransform;
                if (referenceRect == null || referenceRect.parent == null)
                {
                    throw new InvalidOperationException("Official Settings content RectTransform is missing.");
                }
                GameObject root = new GameObject(name, typeof(RectTransform));
                RectTransform rect = root.GetComponent<RectTransform>();
                rect.SetParent(referenceRect.parent, false);
                CopyRectTransform(referenceRect, rect);
                rect.SetSiblingIndex(Mathf.Min(referenceRect.GetSiblingIndex() + 1, referenceRect.parent.childCount - 1));
                return root;
            }

            private static void CopyRectTransform(RectTransform source, RectTransform destination)
            {
                destination.anchorMin = source.anchorMin;
                destination.anchorMax = source.anchorMax;
                destination.pivot = source.pivot;
                destination.sizeDelta = source.sizeDelta;
                destination.anchoredPosition3D = source.anchoredPosition3D;
                destination.localScale = source.localScale;
                destination.localRotation = source.localRotation;
            }

            private static string GetLanguageKey()
            {
                return SaveManagerLocalization.GameLanguage;
            }

            private static void RemoveLocalizationComponents(GameObject root)
            {
                if (root == null)
                {
                    return;
                }
                DewLocalizedText[] localized = root.GetComponentsInChildren<DewLocalizedText>(true);
                for (int i = 0; i < localized.Length; i++)
                {
                    if (localized[i] != null)
                    {
                        UnityEngine.Object.Destroy(localized[i]);
                    }
                }
            }

            private static void SetAllTexts(GameObject root, string value)
            {
                if (root == null)
                {
                    return;
                }
                TMP_Text[] texts = root.GetComponentsInChildren<TMP_Text>(true);
                for (int i = 0; i < texts.Length; i++)
                {
                    texts[i].text = value;
                }
            }

            private NativePage BuildNativePage(GameObject root, bool standalone)
            {
                EnsureNativeWidgetsAvailable();

                NativePage page = new NativePage();
                page.root = root;
                page.standalone = standalone;

                VerticalLayoutGroup main = DewGUI.CreateVerticalLayoutGroup(root.transform, TextAnchor.UpperLeft);
                main.name = "Native Save Manager Layout";
                main.padding = new RectOffset(34, 34, 20, 18);
                main.spacing = 10f;
                main.childForceExpandWidth = true;
                main.childForceExpandHeight = false;
                Stretch(main.transform as RectTransform, 0f, 0f, 0f, 0f);

                HorizontalLayoutGroup titleRow = CreateHorizontal(main.transform, "Title", 54f, 14f, TextAnchor.MiddleLeft);
                TMP_Text title = AddText(page, titleRow.transform, "存档管理", "Save Manager", true, 0f);
                title.alignment = TextAlignmentOptions.MidlineLeft;
                DewGUI.SetExpandWidth(title, true);
                if (standalone)
                {
                    page.standaloneApplyButton = AddButton(page, titleRow.transform, "应用设置", "Apply Settings", 200f, 50f);
                    Button close = AddButton(page, titleRow.transform, "关闭", "Close", 140f, 50f);
                    close.onClick.AddListener(RequestCloseStandalone);
                }

                HorizontalLayoutGroup tabRow = CreateHorizontal(main.transform, "Sections", 52f, 10f, TextAnchor.MiddleLeft);
                UI_ToggleGroup tabGroup = tabRow.gameObject.AddComponent<UI_ToggleGroup>();
                string[] tabZh = { "存档", "自动存档", "更多工具" };
                string[] tabEn = { "Saves", "Auto-save", "More Tools" };
                page.sectionTabs = new UI_Toggle[tabZh.Length];
                for (int i = 0; i < page.sectionTabs.Length; i++)
                {
                    int captured = i;
                    UI_Toggle tab = AddToggleButton(page, tabRow.transform, tabZh[i], tabEn[i], 0f, 50f);
                    tab.index = i;
                    DewGUI.SetExpandWidth(tab, 1f);
                    tab.onIsCheckedChanged.AddListener(delegate (bool selected)
                    {
                        if (selected && !page.syncing)
                        {
                            ShowSection(page, captured);
                        }
                    });
                    page.sectionTabs[i] = tab;
                }

                GameObject pageHost = new GameObject("Section Pages", typeof(RectTransform), typeof(LayoutElement));
                pageHost.transform.SetParent(main.transform, false);
                LayoutElement pageHostLayout = pageHost.GetComponent<LayoutElement>();
                pageHostLayout.flexibleHeight = 1f;
                pageHostLayout.flexibleWidth = 1f;

                page.sectionObjects = new GameObject[3];
                page.sectionObjects[0] = CreateSectionRoot(pageHost.transform, "Save Library");
                page.sectionObjects[1] = CreateSectionRoot(pageHost.transform, "Auto-save Settings");
                page.sectionObjects[2] = CreateSectionRoot(pageHost.transform, "Hot-load and Tools");
                BuildSaveSection(page, page.sectionObjects[0].transform);
                BuildAutoSection(page, page.sectionObjects[1].transform);
                BuildHotLoadSection(page, page.sectionObjects[2].transform);

                page.statusText = AddText(page, main.transform, "准备就绪。", "Ready.", false, 32f);
                page.statusText.alignment = TextAlignmentOptions.MidlineLeft;

                LoadPendingSettings(page);
                RefreshPageLocalization(page);
                BindPageActions(page);
                ShowSection(page, Mathf.Clamp(_owner._tab, 0, page.sectionObjects.Length - 1));
                return page;
            }

            private void EnsureNativeWidgetsAvailable()
            {
                if (DewGUI.widgetButton == null || DewGUI.widgetToggleButton == null ||
                    DewGUI.widgetToggleCheck == null || DewGUI.widgetInputField == null ||
                    DewGUI.widgetDropdown == null || DewGUI.widgetScrollRect == null ||
                    DewGUI.widgetTextHeader == null || DewGUI.widgetTextBody == null || DewGUI.widgetTextLabel == null)
                {
                    throw new InvalidOperationException("DewGUI widgets are not initialized yet.");
                }
            }

            private void BuildSaveSection(NativePage page, Transform parent)
            {
                VerticalLayoutGroup layout = parent.GetComponent<VerticalLayoutGroup>();
                layout.spacing = 10f;

                page.runStateText = AddText(page, parent,
                    "标题页 / 尚未进入对局", "Title screen / no active run", false, 32f);
                page.runStateText.alignment = TextAlignmentOptions.MidlineLeft;

                HorizontalLayoutGroup quick = CreateHorizontal(parent, "Quick Actions", 54f, 10f, TextAnchor.MiddleLeft);
                Button quickSave = AddButton(page, quick.transform, "快速保存", "Quick Save", 0f, 52f);
                DewGUI.SetExpandWidth(quickSave, 1f);
                quickSave.onClick.AddListener(delegate
                {
                    RunAction(delegate
                    {
                        _owner.CreateSnapshot(Text("快速存档 ", "Quick Save ") + DateTime.Now.ToString("MM-dd HH:mm"), "Quick");
                    });
                });
                page.latestButton = AddButton(page, quick.transform, "激活最新", "Activate Latest", 0f, 52f);
                DewGUI.SetExpandWidth(page.latestButton, 1f);
                page.latestButton.onClick.AddListener(delegate { RunAction(_owner.LoadLatestSnapshot); });
                Button refresh = AddButton(page, quick.transform, "刷新", "Refresh", 0f, 52f);
                DewGUI.SetExpandWidth(refresh, 0.7f);
                refresh.onClick.AddListener(delegate { RunAction(_owner.RefreshSlotsFromDisk); });

                HorizontalLayoutGroup create = CreateHorizontal(parent, "Create Save", 54f, 10f, TextAnchor.MiddleLeft);
                page.manualName = AddInput(page, create.transform, "存档名称（可选）", "Save name (optional)", 0f, 52f, false, 80);
                DewGUI.SetExpandWidth(page.manualName, 2.5f);
                page.manualTag = AddInput(page, create.transform, "标签", "Tag", 220f, 52f, false, 20);
                Button createButton = AddButton(page, create.transform, "创建存档", "Create Save", 220f, 52f);
                createButton.onClick.AddListener(delegate
                {
                    RunAction(delegate
                    {
                        _owner._newSlotName = page.manualName.text;
                        _owner._slotTag = string.IsNullOrWhiteSpace(page.manualTag.text) ? "Solo" : page.manualTag.text.Trim();
                        if (_owner.CreateSnapshot(_owner.GetRequestedSlotName(_owner._slotTag), _owner._slotTag))
                        {
                            _owner._newSlotName = "";
                            page.manualName.text = "";
                        }
                    });
                });

                HorizontalLayoutGroup filter = CreateHorizontal(parent, "Filter", 50f, 10f, TextAnchor.MiddleLeft);
                TMP_Text filterLabel = AddLabel(page, filter.transform, "筛选", "Filter", 0f);
                filterLabel.alignment = TextAlignmentOptions.MidlineLeft;
                DewGUI.SetWidth(filterLabel, 90f);
                page.filterDropdown = AddDropdown(filter.transform, 280f, 48f);
                page.searchInput = AddInput(page, filter.transform, "搜索名称或标签", "Search name or tag", 0f, 48f, false, 80);
                DewGUI.SetExpandWidth(page.searchInput, 1f);
                page.searchInput.onValueChanged.AddListener(delegate { RefreshSlotList(page, false); });
                page.selectedSummary = AddText(page, parent, "未选择存档", "No save selected", false, 32f);
                page.selectedSummary.alignment = TextAlignmentOptions.MidlineLeft;
                DewGUI.SetExpandWidth(page.selectedSummary, true);

                page.slotScroll = UnityEngine.Object.Instantiate(DewGUI.widgetScrollRect, parent, false);
                page.slotScroll.name = "Save Slot List";
                DewGUI.SetExpandWidth(page.slotScroll, true);
                DewGUI.SetExpandHeight(page.slotScroll, true);
                page.slotContent = page.slotScroll.content;
                if (page.slotContent == null)
                {
                    throw new InvalidOperationException("The native ScrollRect has no content transform.");
                }
                VerticalLayoutGroup slotLayout = page.slotContent.GetComponent<VerticalLayoutGroup>();
                if (slotLayout == null)
                {
                    slotLayout = page.slotContent.gameObject.AddComponent<VerticalLayoutGroup>();
                }
                DewGUI.ApplyLayoutGroupDefaultSettings(slotLayout, TextAnchor.UpperLeft);
                slotLayout.spacing = 8f;
                slotLayout.childForceExpandWidth = true;
                ContentSizeFitter fitter = page.slotContent.GetComponent<ContentSizeFitter>();
                if (fitter == null)
                {
                    fitter = page.slotContent.gameObject.AddComponent<ContentSizeFitter>();
                }
                fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                HorizontalLayoutGroup actions = CreateHorizontal(parent, "Selected Save Actions", 54f, 10f, TextAnchor.MiddleLeft);
                page.activateContinueButton = AddButton(page, actions.transform, "设为继续游戏", "Set as Continue", 0f, 52f);
                DewGUI.SetExpandWidth(page.activateContinueButton, 1f);
                page.hotLoadButton = AddButton(page, actions.transform, "保持连接并加载", "Restore Together", 0f, 52f);
                DewGUI.SetExpandWidth(page.hotLoadButton, 1f);
                page.libraryDirectButton = AddButton(page, actions.transform, "直接局内重载", "Direct Restore", 0f, 52f);
                DewGUI.SetExpandWidth(page.libraryDirectButton, 1f);
                page.libraryDirectButton.onClick.AddListener(ShowDirectLoadConfirmation);
                HorizontalLayoutGroup manageActions = CreateHorizontal(parent, "Manage Selected Save", 54f, 10f, TextAnchor.MiddleLeft);
                page.deleteButton = AddButton(page, manageActions.transform, "删除存档", "Delete Save", 0f, 52f);
                DewGUI.SetExpandWidth(page.deleteButton, 1f);
                page.protectButton = AddButton(page, manageActions.transform, "保护存档", "Protect Save", 0f, 52f);
                DewGUI.SetExpandWidth(page.protectButton, 1f);
                page.protectButton.onClick.AddListener(delegate { RunAction(_owner.ToggleSelectedProtection); });
            }

            private void BuildAutoSection(NativePage page, Transform parent)
            {
                VerticalLayoutGroup layout = parent.GetComponent<VerticalLayoutGroup>();
                layout.spacing = 0f;
                Transform body = CreateScrollableContent(parent, "Auto-save Settings Scroll");

                page.autoStateText = AddText(page, body,
                    "自动存档状态", "Auto-save status", false, 32f);
                page.autoStateText.alignment = TextAlignmentOptions.MidlineLeft;

                TMP_Text progressHeading = AddText(page, body, "进度存档", "Progress Saves", true, 54f);
                progressHeading.alignment = TextAlignmentOptions.MidlineLeft;
                page.stageToggle = CreateToggleSettingRow(page, body,
                    "保存下一关入口", "Save the next room's entry",
                    "加载完成后归档原生入口存档，保留上一关已拾取物品；本关后续进度需另存。",
                    "Archive the native entry checkpoint after loading, including items collected in the previous room. Later progress needs another save.");
                page.runLimitInput = CreateInputSettingRow(page, body,
                    "单局自动档上限（1–50）", "Per-run auto-save limit (1–50)",
                    "仅轮转本局未保护的自动档；重要存档可单独保护。", "Rotates only unprotected auto-saves from this run; protect important saves to keep them.",
                    3, 1, 50);

                TMP_Text timedHeading = AddText(page, body, "定时备份", "Timed Backup", true, 54f);
                timedHeading.alignment = TextAlignmentOptions.MidlineLeft;
                page.timedToggle = CreateToggleSettingRow(page, body,
                    "定时备份", "Timed backup",
                    "标题页暂停计时；联机仅由房主写入。", "The timer pauses at the title screen; only the host writes in co-op.");
                page.intervalInput = CreateInputSettingRow(page, body,
                    "间隔分钟（1–120）", "Interval in minutes (1–120)",
                    "范围 1–120。", "Range: 1–120.", 3, 1, 120);

                TMP_Text safetyHeading = AddText(page, body, "安全与清理", "Safety & Cleanup", true, 54f);
                safetyHeading.alignment = TextAlignmentOptions.MidlineLeft;
                page.backupLimitInput = CreateInputSettingRow(page, body,
                    "安全备份上限（1–30）", "Safety backup limit (1–30)",
                    "加载前自动备份；在存档页筛选“安全备份”即可恢复。", "Backs up before loading; select Safety Backups on the Saves page to recover.", 2, 1, 30);

                HorizontalLayoutGroup primaryActions = CreateHorizontal(body, "Auto-save Primary Actions", 54f, 10f, TextAnchor.MiddleLeft);
                page.forceAutoButton = AddButton(page, primaryActions.transform, "立即保存", "Save Now", 0f, 52f);
                DewGUI.SetExpandWidth(page.forceAutoButton, 1f);

                HorizontalLayoutGroup cleanupActions = CreateHorizontal(body, "Auto-save Cleanup Actions", 54f, 10f, TextAnchor.MiddleLeft);
                page.clearRunButton = AddButton(page, cleanupActions.transform, "清理本局自动档", "Clear This Run", 0f, 52f);
                DewGUI.SetExpandWidth(page.clearRunButton, 1f);
                page.clearAllButton = AddButton(page, cleanupActions.transform, "清理全部自动档", "Clear All Auto-saves", 0f, 52f);
                DewGUI.SetExpandWidth(page.clearAllButton, 1f);
            }

            private void BuildHotLoadSection(NativePage page, Transform parent)
            {
                VerticalLayoutGroup layout = parent.GetComponent<VerticalLayoutGroup>();
                layout.spacing = 0f;
                Transform body = CreateScrollableContent(parent, "Hot-load Tools Scroll");

                TMP_Text heading = AddText(page, body, "局内加载", "In-game Load", true, 54f);
                heading.alignment = TextAlignmentOptions.MidlineLeft;
                page.hotSelectedText = AddText(page, body, "未选择存档", "No save selected", false, 38f);
                page.hotSelectedText.alignment = TextAlignmentOptions.MidlineLeft;
                page.hotWarningText = AddText(page, body,
                    "保留联机连接并重建场景；全员须安装同版本，队伍须与存档一致。", "Rebuilds the scene without reconnecting. Everyone needs the same version and saved party.",
                    false, 62f);
                page.hotWarningText.alignment = TextAlignmentOptions.TopLeft;
                ConfigureWrappedText(page.hotWarningText);

                page.closeAfterToggle = CreateToggleSettingRow(page, body,
                    "完成后关闭页面", "Close after loading",
                    "加载成功后关闭存档管理。", "Close Save Manager after loading succeeds.");

                HorizontalLayoutGroup hotActions = CreateHorizontal(body, "Hot-load Actions", 56f, 10f, TextAnchor.MiddleLeft);
                Button activateOnly = AddButton(page, hotActions.transform, "设为继续游戏", "Set as Continue", 0f, 54f);
                DewGUI.SetExpandWidth(activateOnly, 1f);
                activateOnly.onClick.AddListener(delegate { RunAction(delegate { _owner.LoadSelectedSnapshot(false); }); });
                page.hotLoadNowButton = AddButton(page, hotActions.transform, "保持连接并加载", "Restore Together", 0f, 54f);
                DewGUI.SetExpandWidth(page.hotLoadNowButton, 1f);
                page.hotLoadNowButton.onClick.AddListener(ShowHotLoadConfirmation);

                TMP_Text directInfo = AddText(page, body,
                    "旧版直接恢复：复用当前游戏管理器，目标房间仍会重新加载；可能残留场景或其他 Mod 的状态。",
                    "Legacy direct restore reuses game managers and reloads the target room. Scene or other-mod state may remain.", false, 62f);
                ConfigureWrappedText(directInfo);
                HorizontalLayoutGroup directActions = CreateHorizontal(body, "Direct Restore Actions", 56f, 10f, TextAnchor.MiddleLeft);
                page.directLoadButton = AddButton(page, directActions.transform, "直接局内重载（旧版）", "Direct Restore (Legacy)", 0f, 54f);
                DewGUI.SetExpandWidth(page.directLoadButton, 1f);
                page.directLoadButton.onClick.AddListener(ShowDirectLoadConfirmation);

                TMP_Text toolsHeading = AddText(page, body, "Mod 工具", "Mod Tools", true, 54f);
                toolsHeading.alignment = TextAlignmentOptions.MidlineLeft;
                HorizontalLayoutGroup tools = CreateHorizontal(body, "Recovery Tools", 56f, 10f, TextAnchor.MiddleLeft);
                page.reloadModsButton = AddButton(page, tools.transform, "重载全部 Mod", "Reload All Mods", 0f, 54f);
                DewGUI.SetExpandWidth(page.reloadModsButton, 1f);
            }

            private static GameObject CreateSectionRoot(Transform parent, string name)
            {
                GameObject root = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup));
                root.transform.SetParent(parent, false);
                Stretch(root.transform as RectTransform, 0f, 0f, 0f, 0f);
                VerticalLayoutGroup layout = root.GetComponent<VerticalLayoutGroup>();
                DewGUI.ApplyLayoutGroupDefaultSettings(layout, TextAnchor.UpperLeft);
                layout.childForceExpandWidth = true;
                layout.childForceExpandHeight = false;
                return root;
            }

            private static HorizontalLayoutGroup CreateHorizontal(Transform parent, string name, float height, float spacing, TextAnchor alignment)
            {
                HorizontalLayoutGroup group = DewGUI.CreateHorizontalLayoutGroup(parent, alignment);
                group.name = name;
                group.spacing = spacing;
                group.childForceExpandHeight = false;
                group.childForceExpandWidth = false;
                DewGUI.SetHeight(group, height);
                DewGUI.SetExpandWidth(group, true);
                return group;
            }

            private static Transform CreateScrollableContent(Transform parent, string name)
            {
                ScrollRect scroll = UnityEngine.Object.Instantiate(DewGUI.widgetScrollRect, parent, false);
                scroll.name = name;
                DewGUI.SetExpandWidth(scroll, true);
                DewGUI.SetExpandHeight(scroll, true);
                if (scroll.content == null)
                {
                    throw new InvalidOperationException("The native ScrollRect has no content transform.");
                }
                VerticalLayoutGroup layout = scroll.content.GetComponent<VerticalLayoutGroup>();
                if (layout == null)
                {
                    layout = scroll.content.gameObject.AddComponent<VerticalLayoutGroup>();
                }
                DewGUI.ApplyLayoutGroupDefaultSettings(layout, TextAnchor.UpperLeft);
                layout.spacing = 10f;
                layout.padding = new RectOffset(2, 12, 2, 8);
                layout.childForceExpandWidth = true;
                ContentSizeFitter fitter = scroll.content.GetComponent<ContentSizeFitter>();
                if (fitter == null)
                {
                    fitter = scroll.content.gameObject.AddComponent<ContentSizeFitter>();
                }
                fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                return scroll.content;
            }

            private TMP_Text AddText(NativePage page, Transform parent, string zh, string en, bool header, float height)
            {
                TextMeshProUGUI prefab = header ? DewGUI.widgetTextHeader : DewGUI.widgetTextBody;
                TMP_Text text = UnityEngine.Object.Instantiate(prefab, parent, false);
                text.name = header ? "Header" : "Body";
                RemoveLocalizationComponents(text.gameObject);
                ConfigureCompactText(text, header);
                if (height > 0f)
                {
                    DewGUI.SetHeight(text, height);
                }
                RegisterLocalizedText(page, text, zh, en);
                return text;
            }

            private TMP_Text AddLabel(NativePage page, Transform parent, string zh, string en, float height)
            {
                TMP_Text text = UnityEngine.Object.Instantiate(DewGUI.widgetTextLabel, parent, false);
                text.name = "Label";
                RemoveLocalizationComponents(text.gameObject);
                ConfigureCompactText(text, false);
                if (height > 0f)
                {
                    DewGUI.SetHeight(text, height);
                }
                RegisterLocalizedText(page, text, zh, en);
                return text;
            }

            private Button AddButton(NativePage page, Transform parent, string zh, string en, float width, float height)
            {
                Button button = UnityEngine.Object.Instantiate(DewGUI.widgetButton, parent, false);
                button.name = en;
                button.onClick = new Button.ButtonClickedEvent();
                RemoveLocalizationComponents(button.gameObject);
                RegisterLocalizedObject(page, button.gameObject, zh, en);
                if (width > 0f)
                {
                    DewGUI.SetWidth(button, width);
                }
                if (height > 0f)
                {
                    DewGUI.SetHeight(button, height);
                }
                return button;
            }

            private UI_Toggle AddToggleButton(NativePage page, Transform parent, string zh, string en, float width, float height)
            {
                UI_Toggle toggle = UnityEngine.Object.Instantiate(DewGUI.widgetToggleButton, parent, false);
                toggle.name = en;
                toggle.onClick = new UnityEvent();
                toggle.onIsCheckedChanged = new UnityEvent<bool>();
                RemoveLocalizationComponents(toggle.gameObject);
                RegisterLocalizedObject(page, toggle.gameObject, zh, en);
                if (width > 0f)
                {
                    DewGUI.SetWidth(toggle, width);
                }
                if (height > 0f)
                {
                    DewGUI.SetHeight(toggle, height);
                }
                return toggle;
            }

            private TMP_InputField AddInput(NativePage page, Transform parent, string zhPlaceholder, string enPlaceholder,
                float width, float height, bool integer, int characterLimit)
            {
                TMP_InputField input = UnityEngine.Object.Instantiate(DewGUI.widgetInputField, parent, false);
                input.name = enPlaceholder;
                input.onValueChanged = new TMP_InputField.OnChangeEvent();
                input.onEndEdit = new TMP_InputField.SubmitEvent();
                input.contentType = integer ? TMP_InputField.ContentType.IntegerNumber : TMP_InputField.ContentType.Standard;
                input.characterLimit = characterLimit;
                if (width > 0f)
                {
                    DewGUI.SetWidth(input, width);
                }
                if (height > 0f)
                {
                    DewGUI.SetHeight(input, height);
                }
                TMP_Text placeholder = input.placeholder as TMP_Text;
                if (placeholder != null)
                {
                    RemoveLocalizationComponents(placeholder.gameObject);
                    ConfigureCompactText(placeholder, false);
                    RegisterLocalizedText(page, placeholder, zhPlaceholder, enPlaceholder);
                }
                if (input.textComponent != null)
                {
                    ConfigureCompactText(input.textComponent, false);
                }
                return input;
            }

            private static TMP_Dropdown AddDropdown(Transform parent, float width, float height)
            {
                TMP_Dropdown dropdown = UnityEngine.Object.Instantiate(DewGUI.widgetDropdown, parent, false);
                dropdown.name = "Save Filter";
                dropdown.onValueChanged = new TMP_Dropdown.DropdownEvent();
                RemoveLocalizationComponents(dropdown.gameObject);
                ConfigureObjectText(dropdown.gameObject, false);
                DewGUI.SetWidth(dropdown, width);
                DewGUI.SetHeight(dropdown, height);
                return dropdown;
            }

            private UI_Toggle CreateToggleSettingRow(NativePage page, Transform parent, string zhLabel, string enLabel,
                string zhHelp, string enHelp)
            {
                HorizontalLayoutGroup row = CreateHorizontal(parent, enLabel, 56f, 16f, TextAnchor.MiddleLeft);
                TMP_Text label = AddLabel(page, row.transform, zhLabel, enLabel, 0f);
                label.alignment = TextAlignmentOptions.MidlineLeft;
                DewGUI.SetExpandWidth(label, true);
                UI_Toggle toggle = UnityEngine.Object.Instantiate(DewGUI.widgetToggleButton, row.transform, false);
                toggle.name = enLabel;
                toggle.onClick = new UnityEvent();
                toggle.onIsCheckedChanged = new UnityEvent<bool>();
                RemoveLocalizationComponents(toggle.gameObject);
                SetAllTexts(toggle.gameObject, Text("关闭", "Off"));
                ConfigureObjectText(toggle.gameObject, false);
                DewGUI.SetWidth(toggle, 170f);
                DewGUI.SetHeight(toggle, 52f);
                return toggle;
            }

            private TMP_InputField CreateInputSettingRow(NativePage page, Transform parent, string zhLabel, string enLabel,
                string zhHelp, string enHelp, int characterLimit, int min, int max)
            {
                HorizontalLayoutGroup row = CreateHorizontal(parent, enLabel, 56f, 16f, TextAnchor.MiddleLeft);
                TMP_Text label = AddLabel(page, row.transform, zhLabel, enLabel, 0f);
                label.alignment = TextAlignmentOptions.MidlineLeft;
                DewGUI.SetExpandWidth(label, true);
                TMP_InputField input = AddInput(page, row.transform, min + "–" + max, min + "–" + max, 190f, 52f, true, characterLimit);
                input.onEndEdit.AddListener(delegate { MarkPendingDirty(page); });
                return input;
            }

            private static void ConfigureCompactText(TMP_Text text, bool header)
            {
                if (text == null)
                {
                    return;
                }
                text.enableAutoSizing = true;
                text.fontSizeMin = header ? 24f : 17f;
                text.fontSizeMax = header ? 38f : 30f;
                text.textWrappingMode = TextWrappingModes.NoWrap;
                text.overflowMode = TextOverflowModes.Ellipsis;
            }

            private static void ConfigureWrappedText(TMP_Text text)
            {
                if (text == null)
                {
                    return;
                }
                text.enableAutoSizing = true;
                text.fontSizeMin = 17f;
                text.fontSizeMax = 27f;
                text.textWrappingMode = TextWrappingModes.Normal;
                text.overflowMode = TextOverflowModes.Truncate;
            }

            private static void ConfigureObjectText(GameObject root, bool header)
            {
                if (root == null)
                {
                    return;
                }
                TMP_Text[] texts = root.GetComponentsInChildren<TMP_Text>(true);
                for (int i = 0; i < texts.Length; i++)
                {
                    ConfigureCompactText(texts[i], header);
                }
            }

            private void RegisterLocalizedObject(NativePage page, GameObject root, string zh, string en)
            {
                TMP_Text[] texts = root.GetComponentsInChildren<TMP_Text>(true);
                for (int i = 0; i < texts.Length; i++)
                {
                    ConfigureCompactText(texts[i], false);
                    RegisterLocalizedText(page, texts[i], zh, en);
                }
            }

            private void RegisterLocalizedText(NativePage page, TMP_Text target, string zh, string en)
            {
                if (target == null)
                {
                    return;
                }
                LocalizedTextBinding binding = new LocalizedTextBinding();
                binding.target = target;
                binding.zh = zh;
                binding.en = en;
                page.localized.Add(binding);
                target.text = Text(zh, en);
            }

            private static void Stretch(RectTransform rect, float left, float right, float bottom, float top)
            {
                if (rect == null)
                {
                    return;
                }
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.offsetMin = new Vector2(left, bottom);
                rect.offsetMax = new Vector2(-right, -top);
                rect.localScale = Vector3.one;
            }

            private void BindPageActions(NativePage page)
            {
                page.filterDropdown.onValueChanged.AddListener(delegate (int value)
                {
                    if (page.syncing)
                    {
                        return;
                    }
                    _owner._slotFilter = Mathf.Clamp(value, 0, 5);
                    _owner._selectedIndex = -1;
                    page.slotSignature = "";
                    page.dirty = true;
                    RefreshPage(page, true);
                });

                page.activateContinueButton.onClick.AddListener(delegate
                {
                    RunAction(delegate { _owner.LoadSelectedSnapshot(false); });
                });
                page.hotLoadButton.onClick.AddListener(ShowHotLoadConfirmation);
                page.deleteButton.onClick.AddListener(ShowDeleteConfirmation);

                page.stageToggle.onIsCheckedChanged.AddListener(delegate (bool value)
                {
                    if (!page.syncing)
                    {
                        MarkPendingDirty(page);
                        page.dirty = true;
                    }
                });
                page.timedToggle.onIsCheckedChanged.AddListener(delegate (bool value)
                {
                    if (!page.syncing)
                    {
                        MarkPendingDirty(page);
                        page.dirty = true;
                    }
                });
                page.closeAfterToggle.onIsCheckedChanged.AddListener(delegate (bool value)
                {
                    if (!page.syncing)
                    {
                        MarkPendingDirty(page);
                        page.dirty = true;
                    }
                });
                page.intervalInput.onValueChanged.AddListener(delegate { if (!page.syncing) MarkPendingDirty(page); });
                page.runLimitInput.onValueChanged.AddListener(delegate { if (!page.syncing) MarkPendingDirty(page); });
                page.backupLimitInput.onValueChanged.AddListener(delegate { if (!page.syncing) MarkPendingDirty(page); });

                page.forceAutoButton.onClick.AddListener(delegate { RunAction(_owner.ForceAutoSaveNow); });
                page.clearRunButton.onClick.AddListener(delegate
                {
                    string confirmedRun = GetCurrentRunId();
                    ShowConfirmation(SaveManagerLocalization.Capture(delegate { return Text("清理当前局自动档", "Clear Current-run Auto-saves"); }),
                    SaveManagerLocalization.Capture(delegate { return Text("只会删除当前这把游戏由自动存档产生的快照；手动档和其他对局都会保留。", "Only automatic snapshots from the current run will be deleted. Manual saves and other runs are preserved."); }),
                    SaveManagerLocalization.Capture(delegate { return Text("清理", "Clear"); }),
                    
                        delegate { RunAction(delegate
                        {
                            if (string.Equals(confirmedRun, GetCurrentRunId(), StringComparison.Ordinal)) _owner.ClearAutoSaves(true);
                            else _owner.SetStatus(delegate { return Text("对局已变化，请重新确认清理。", "The run changed; confirm cleanup again."); });
                        }); });
                });
                page.clearAllButton.onClick.AddListener(delegate
                {
                    ShowConfirmation(SaveManagerLocalization.Capture(delegate { return Text("清理全部自动档", "Clear All Auto-saves"); }),
                    SaveManagerLocalization.Capture(delegate { return Text("将删除所有对局的自动快照，但不会删除任何手动存档。", "Deletes automatic snapshots from every run, while preserving every manual save."); }),
                    SaveManagerLocalization.Capture(delegate { return Text("全部清理", "Clear All"); }),
                    
                        delegate { RunAction(delegate { _owner.ClearAutoSaves(false); }); });
                });
                if (page.standaloneApplyButton != null)
                {
                    page.standaloneApplyButton.onClick.AddListener(delegate { ApplyPendingSettings(page); });
                }

                page.reloadModsButton.onClick.AddListener(ShowReloadConfirmation);
            }

            private void MarkPendingDirty(NativePage page)
            {
                if (page == null || page.syncing)
                {
                    return;
                }
                page.pendingDirty = true;
                page.dirty = true;
                for (int i = 0; i < _settingsEntries.Count; i++)
                {
                    SettingsEntry entry = _settingsEntries[i];
                    if (ReferenceEquals(entry.page, page) && entry.view != null)
                    {
                        entry.view.MarkAsDirty();
                    }
                }
            }

            private void ShowSection(NativePage page, int index)
            {
                if (page == null || page.sectionObjects == null || page.sectionObjects.Length == 0)
                {
                    return;
                }
                page.section = Mathf.Clamp(index, 0, page.sectionObjects.Length - 1);
                _owner._tab = page.section;
                bool wasSyncing = page.syncing;
                page.syncing = true;
                try
                {
                    for (int i = 0; i < page.sectionObjects.Length; i++)
                    {
                        page.sectionObjects[i].SetActive(i == page.section);
                        if (page.sectionTabs != null && i < page.sectionTabs.Length && page.sectionTabs[i] != null &&
                            page.sectionTabs[i].isChecked != (i == page.section))
                            page.sectionTabs[i].isChecked = i == page.section;
                    }
                }
                finally { page.syncing = wasSyncing; }
                page.dirty = true;
                RefreshPage(page, false);
            }

            private void RunAction(Action action)
            {
                if (action == null)
                {
                    return;
                }
                action();
                MarkDirty();
                RefreshAllPages(true);
            }

            private void RefreshAllPages(bool forceSlots)
            {
                for (int i = _pages.Count - 1; i >= 0; i--)
                {
                    NativePage page = _pages[i];
                    if (page == null || page.root == null)
                    {
                        _pages.RemoveAt(i);
                        continue;
                    }
                    if (page.root.activeInHierarchy)
                    {
                        RefreshPage(page, forceSlots);
                    }
                }
            }

            private void RefreshPage(NativePage page, bool forceSlots)
            {
                if (page == null || page.root == null)
                {
                    return;
                }
                if (!page.pendingLoaded)
                {
                    LoadPendingSettings(page);
                }

                page.dirty = false;
                page.syncing = true;
                try
                {
                    bool activeRun = _owner.IsInActiveRun();
                    SaveSlot selected = _owner.GetSelectedSlot();
                    string selectedText = selected == null
                        ? Text("未选择存档", "No save selected")
                        : Text("已选择：", "Selected: ") + selected.manifest.name + "  [" + selected.manifest.GetDisplayTag() + "]";

                    page.statusText.text = string.IsNullOrEmpty(_owner._status) ? Text("准备就绪。", "Ready.") : _owner._status;
                    page.runStateText.text = activeRun
                        ? Text("对局进行中  ·  节点 ", "Run active  ·  Node ") + (GetCurrentNodeIndex() + 1).ToString() +
                            Text("  ·  当前局自动档 ", "  ·  Current-run auto-saves ") +
                            _owner.CountAutoSavesForRun(GetCurrentRunId()).ToString() + " / " + _owner._config.autoSaveMaxSlots.ToString()
                        : Text("标题页 / 尚未进入对局", "Title screen / no active run");
                    page.selectedSummary.text = selectedText;
                    page.hotSelectedText.text = selectedText;

                    if (_owner._config.autoSaveEnabled && activeRun)
                    {
                        float remaining = Mathf.Max(0f, _owner._nextAutoSaveAt - _owner._autoSaveTimer);
                        page.autoStateText.text = Text("自动档 ", "Auto-saves ") +
                            _owner.CountAutoSavesForRun(GetCurrentRunId()).ToString() + " / " + _owner._config.autoSaveMaxSlots.ToString() +
                            Text("  ·  下次定时 ", "  ·  Next timed ") + FormatRemaining(remaining);
                    }
                    else if (_owner._config.autoSaveEnabled)
                    {
                        page.autoStateText.text = Text("等待进入对局  ·  定时备份已开启", "Waiting for a run  ·  Timed backup is on");
                    }
                    else
                    {
                        page.autoStateText.text = Text("定时备份已关闭", "Timed backup is off");
                    }

                    if (_owner._hotLoadInProgress)
                    {
                        page.hotWarningText.text = Text("正在同步全员状态并恢复场景，请等待加载完成……", "Synchronizing the party and restoring the scene. Wait for loading to finish…");
                    }
                    else if (!activeRun)
                    {
                        page.hotWarningText.text = Text("局内加载需要本机作为房主的进行中对局。", "In-game loading requires an active run hosted by this machine.");
                    }
                    else if (selected != null && !_owner.IsSelectedProfileCompatible())
                    {
                        page.hotWarningText.text = Text("所选存档属于另一个游戏档案，已阻止局内加载。", "The selected save belongs to another profile; in-game loading is blocked.");
                    }
                    else if (!_owner.IsSessionRestoreReady())
                    {
                        page.hotWarningText.text = Text("当前会话正在切换，请等待房间稳定后再试。", "The current session is transitioning. Try again when the room is stable.");
                    }
                    else
                    {
                        page.hotWarningText.text = Text("保留联机连接并重建场景；全员须安装同版本，队伍须与存档一致。", "Rebuilds the scene without reconnecting. Everyone needs the same version and saved party.");
                    }

                    if (!page.manualTag.isFocused && string.IsNullOrEmpty(page.manualTag.text))
                    {
                        page.manualTag.text = string.IsNullOrEmpty(_owner._slotTag) ? "Solo" : _owner._slotTag;
                    }
                    if (!page.filterDropdown.IsExpanded)
                    {
                        page.filterDropdown.value = Mathf.Clamp(_owner._slotFilter, 0, 5);
                        page.filterDropdown.RefreshShownValue();
                    }

                    bool idle = !_owner._hotLoadInProgress;
                    bool hasSelection = selected != null;
                    page.latestButton.interactable = _owner._slots.Count > 0 && idle;
                    page.activateContinueButton.interactable = hasSelection && idle && GameManager.softInstance == null && _owner.IsSelectedProfileCompatible();
                    page.hotLoadButton.interactable = hasSelection && _owner.CanHotLoadSelected() && idle;
                    page.libraryDirectButton.interactable = hasSelection && _owner.CanHotLoadSelected() && idle;
                    page.hotLoadNowButton.interactable = hasSelection && _owner.CanHotLoadSelected() && idle;
                    page.directLoadButton.interactable = hasSelection && _owner.CanHotLoadSelected() && idle;
                    page.deleteButton.interactable = hasSelection && idle && !selected.isSafetyBackup && !selected.manifest.isProtected;
                    page.protectButton.interactable = hasSelection && idle && !selected.isSafetyBackup;
                    SetAllTexts(page.protectButton.gameObject, hasSelection && selected.manifest.isProtected
                        ? Text("取消保护", "Unprotect") : Text("保护存档", "Protect Save"));
                    page.forceAutoButton.interactable = activeRun && idle;
                    page.clearRunButton.interactable = activeRun && _owner.CountAutoSavesForRun(GetCurrentRunId()) > 0 && idle;
                    page.clearAllButton.interactable = _owner.CountAutoSavesForRun(null) > 0 && idle;
                    page.reloadModsButton.interactable = idle;
                    if (page.standaloneApplyButton != null)
                    {
                        page.standaloneApplyButton.interactable = page.pendingDirty && idle;
                    }
                    SetAllTexts(page.stageToggle.gameObject, page.stageToggle.isChecked ? Text("开启", "On") : Text("关闭", "Off"));
                    SetAllTexts(page.timedToggle.gameObject, page.timedToggle.isChecked ? Text("开启", "On") : Text("关闭", "Off"));
                    SetAllTexts(page.closeAfterToggle.gameObject, page.closeAfterToggle.isChecked ? Text("开启", "On") : Text("关闭", "Off"));
                }
                finally
                {
                    page.syncing = false;
                }

                RefreshSlotList(page, forceSlots);
            }

            private void LoadPendingSettings(NativePage page)
            {
                if (page == null)
                {
                    return;
                }
                page.syncing = true;
                try
                {
                    page.stageToggle.isChecked = _owner._config.autoSaveOnStageClear;
                    page.timedToggle.isChecked = _owner._config.autoSaveEnabled;
                    page.closeAfterToggle.isChecked = _owner._config.closeWindowAfterHotLoad;
                    if (!page.intervalInput.isFocused)
                    {
                        page.intervalInput.text = _owner._config.autoSaveIntervalMinutes.ToString();
                    }
                    if (!page.runLimitInput.isFocused)
                    {
                        page.runLimitInput.text = _owner._config.autoSaveMaxSlots.ToString();
                    }
                    if (!page.backupLimitInput.isFocused)
                    {
                        page.backupLimitInput.text = _owner._config.safetyBackupMaxSlots.ToString();
                    }
                    page.pendingLoaded = true;
                    page.pendingDirty = false;
                }
                finally
                {
                    page.syncing = false;
                }
            }

            private bool ApplyPendingSettings(NativePage page)
            {
                if (page == null || !page.pendingLoaded)
                {
                    return false;
                }

                int interval;
                int runLimit;
                int backupLimit;
                if (!int.TryParse(page.intervalInput.text, out interval) ||
                    !int.TryParse(page.runLimitInput.text, out runLimit) ||
                    !int.TryParse(page.backupLimitInput.text, out backupLimit))
                {
                    _owner.SetStatus(delegate { return Text("设置未保存：请输入有效整数。", "Settings not saved: enter valid whole numbers."); });
                    MarkPendingDirty(page);
                    return false;
                }

                ManagerConfig previous = Newtonsoft.Json.JsonConvert.DeserializeObject<ManagerConfig>(Newtonsoft.Json.JsonConvert.SerializeObject(_owner._config));
                _owner._config.autoSaveOnStageClear = page.stageToggle.isChecked;
                _owner._config.autoSaveEnabled = page.timedToggle.isChecked;
                _owner._config.closeWindowAfterHotLoad = page.closeAfterToggle.isChecked;
                _owner._autoIntervalText = interval.ToString();
                _owner._autoMaxSlotsText = runLimit.ToString();
                _owner._safetyMaxSlotsText = backupLimit.ToString();
                if (!_owner.ApplyAutoSaveSettings())
                {
                    _owner._config = previous;
                    MarkPendingDirty(page);
                    return false;
                }
                _owner.CaptureStageBaseline();
                LoadPendingSettings(page);
                MarkDirty();
                RefreshAllPages(true);
                return true;
            }

            private void DiscardPendingSettings(NativePage page)
            {
                if (page == null)
                {
                    return;
                }
                page.pendingLoaded = false;
                LoadPendingSettings(page);
            }

            private void RefreshSlotList(NativePage page, bool force)
            {
                if (page.slotContent == null)
                {
                    return;
                }
                string selectedId = _owner.GetSelectedSlot() == null ? "" : _owner.GetSelectedSlot().manifest.id;
                System.Text.StringBuilder signature = new System.Text.StringBuilder();
                string search = page.searchInput == null ? "" : page.searchInput.text.Trim();
                signature.Append(_owner._slotFilter).Append('|').Append(selectedId).Append('|').Append(_lastLanguage).Append('|').Append(search);
                bool sameSlots = page.renderedSlots.Count == _owner._slots.Count;
                for (int i = 0; i < _owner._slots.Count; i++)
                {
                    SaveSlot slot = _owner._slots[i];
                    if (sameSlots && !ReferenceEquals(page.renderedSlots[i], slot)) sameSlots = false;
                    SaveSlotManifest m = slot.manifest;
                    // Check cheap presentation fields without reading the Continue payload.
                    signature.Append('|').Append(m.id).Append(':').Append(m.name).Append(':').Append(m.tag)
                        .Append(':').Append(m.isProtected).Append(':').Append(m.createdUtc)
                        .Append(':').Append(m.gameType).Append(':').Append(m.description)
                        .Append(':').Append(m.participantCount).Append(':').Append(m.nodeIndex).Append(':').Append(m.elapsedSeconds);
                }
                string current = signature.ToString();
                if (!force && sameSlots && string.Equals(current, page.slotSignature, StringComparison.Ordinal))
                {
                    return;
                }
                page.slotSignature = current;
                page.renderedSlots.Clear();
                page.renderedSlots.AddRange(_owner._slots);
                float scrollPosition = page.slotScroll.verticalNormalizedPosition;
                string focusedName = EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null
                    ? EventSystem.current.currentSelectedGameObject.name : "";
                GameObject restoreFocus = null;

                int visible = 0;
                for (int i = 0; i < _owner._slots.Count; i++)
                {
                    SaveSlot slot = _owner._slots[i];
                    if (!_owner.MatchesSlotFilter(slot) || (!string.IsNullOrEmpty(search) &&
                        (slot.manifest.name ?? "").IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                        slot.manifest.GetDisplayTag().IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0))
                    {
                        continue;
                    }
                    string id = slot.manifest.id;
                    bool selected = string.Equals(id, selectedId, StringComparison.Ordinal);
                    SlotRow binding;
                    if (visible < page.slotRows.Count)
                    {
                        binding = page.slotRows[visible];
                    }
                    else
                    {
                        binding = new SlotRow();
                        binding.button = UnityEngine.Object.Instantiate(DewGUI.widgetButton, page.slotContent, false);
                        binding.button.onClick = new Button.ButtonClickedEvent();
                        RemoveLocalizationComponents(binding.button.gameObject);
                        binding.texts = binding.button.GetComponentsInChildren<TMP_Text>(true);
                        foreach (TMP_Text text in binding.texts)
                        {
                            text.alignment = TextAlignmentOptions.MidlineLeft;
                            text.textWrappingMode = TextWrappingModes.NoWrap;
                            text.richText = false;
                            text.enableAutoSizing = true;
                            text.fontSizeMin = 16f;
                            text.fontSizeMax = 24f;
                            text.overflowMode = TextOverflowModes.Ellipsis;
                        }
                        DewGUI.SetHeight(binding.button, 78f);
                        DewGUI.SetExpandWidth(binding.button, true);
                        SlotRow captured = binding;
                        binding.button.onClick.AddListener(delegate
                        {
                            _owner.SelectSlot(captured.slotId);
                            page.dirty = true;
                            RefreshAllPages(false);
                        });
                        page.slotRows.Add(binding);
                    }
                    Button row = binding.button;
                    binding.slotId = id;
                    row.name = "Save " + id;
                    row.gameObject.SetActive(true);
                    if (row.name == focusedName) restoreFocus = row.gameObject;
                    string label = (selected ? "◆  " : "    ") + slot.GetListLabel();
                    foreach (TMP_Text text in binding.texts) text.text = label;
                    visible++;
                }

                for (int i = visible; i < page.slotRows.Count; i++)
                {
                    page.slotRows[i].slotId = null;
                    page.slotRows[i].button.gameObject.SetActive(false);
                }

                if (visible == 0)
                {
                    if (page.emptySlotText == null)
                    {
                        page.emptySlotText = UnityEngine.Object.Instantiate(DewGUI.widgetTextBody, page.slotContent, false);
                        RemoveLocalizationComponents(page.emptySlotText.gameObject);
                        page.emptySlotText.alignment = TextAlignmentOptions.Center;
                        DewGUI.SetHeight(page.emptySlotText, 90f);
                        DewGUI.SetExpandWidth(page.emptySlotText, true);
                    }
                    TMP_Text empty = page.emptySlotText;
                    empty.text = Text("当前筛选条件下没有存档。", "No saves match this filter.");
                }
                if (page.emptySlotText != null) page.emptySlotText.gameObject.SetActive(visible == 0);
                // Rebuild only this list, rather than every canvas in the game.
                LayoutRebuilder.ForceRebuildLayoutImmediate(page.slotContent as RectTransform);
                page.slotScroll.verticalNormalizedPosition = scrollPosition;
                if (restoreFocus != null && EventSystem.current != null && !IsDialogOpen)
                    EventSystem.current.SetSelectedGameObject(restoreFocus);
            }

            private void RefreshAllLocalization()
            {
                UpdateOfficialMenuLabels();
                if (_refreshDialogLocalization != null) _refreshDialogLocalization();
                _owner.RefreshTitleContinue();
                for (int i = 0; i < _settingsEntries.Count; i++)
                {
                    SettingsEntry entry = _settingsEntries[i];
                    if (entry.tabButton != null)
                    {
                        SetAllTexts(entry.tabButton.gameObject, Text("存档管理", "Save Manager"));
                    }
                }
                for (int i = 0; i < _pages.Count; i++)
                {
                    RefreshPageLocalization(_pages[i]);
                    _pages[i].slotSignature = "";
                }
            }

            private void RefreshPageLocalization(NativePage page)
            {
                if (page == null)
                {
                    return;
                }
                for (int i = page.localized.Count - 1; i >= 0; i--)
                {
                    LocalizedTextBinding binding = page.localized[i];
                    if (binding.target == null)
                    {
                        page.localized.RemoveAt(i);
                    }
                    else
                    {
                        binding.target.text = Text(binding.zh, binding.en);
                    }
                }

                int filter = page.filterDropdown == null ? 0 : page.filterDropdown.value;
                if (page.filterDropdown != null)
                {
                    page.filterDropdown.ClearOptions();
                    page.filterDropdown.AddOptions(new List<string>
                    {
                        Text("全部", "All"),
                        Text("当前局", "Current Run"),
                        Text("自动存档", "Auto"),
                        Text("手动存档", "Manual"),
                        Text("安全备份", "Safety Backups"),
                        Text("已保护", "Protected")
                    });
                    page.filterDropdown.value = Mathf.Clamp(filter, 0, 5);
                    page.filterDropdown.RefreshShownValue();
                }
            }

            private void OpenStandalone()
            {
                try
                {
                    EnsureNativeWidgetsAvailable();
                    UI_Window prefab = DewGUI.widgetWindow;
                    if (prefab == null || DewGUI.canvasTransform == null)
                    {
                        throw new InvalidOperationException("The game's native window canvas is not ready.");
                    }

                    _cursorVisibleBefore = Cursor.visible;
                    _cursorLockBefore = Cursor.lockState;
                    _standaloneCursorCaptured = true;
                    Cursor.visible = true;
                    Cursor.lockState = CursorLockMode.None;

                    if (_standaloneWindow != null && _standaloneWindow.transform.parent != DewGUI.canvasTransform)
                        DestroyStandalone();
                    bool created = _standaloneWindow == null;
                    if (created)
                    {
                        DestroyStandalone();
                        _standaloneWindow = UnityEngine.Object.Instantiate(prefab, DewGUI.canvasTransform, false);
                        _standaloneWindow.name = "Save Manager";
                        _standaloneWindow.isDraggable = true;
                        DewGUI.SetWidth(_standaloneWindow, 1320f);

                        VerticalLayoutGroup frame = DewGUI.CreateVerticalLayoutGroup(_standaloneWindow.transform, TextAnchor.UpperLeft);
                        frame.name = "Save Manager Native Frame";
                        frame.padding = new RectOffset(0, 0, 0, 0);
                        frame.spacing = 0f;
                        DewGUI.SetWidth(frame, 1260f);
                        DewGUI.SetHeight(frame, 820f);
                        _standalonePage = BuildNativePage(frame.gameObject, true);
                        _pages.Add(_standalonePage);
                    }
                    else
                    {
                        _standaloneWindow.gameObject.SetActive(true);
                        LoadPendingSettings(_standalonePage);
                        ShowSection(_standalonePage, _owner._tab);
                    }
                    _standaloneWindow.transform.SetAsLastSibling();
                    _standaloneWindow.enableBackdrop = true;
                    FitNativeWindow(_standaloneWindow, 1320f, 860f);

                    GlobalUIManager manager = GlobalUIManager.instance;
                    if (manager != null)
                    {
                        _standaloneBackHandler = manager.AddBackHandler(_owner, int.MaxValue - 1, delegate
                        {
                            RequestCloseStandalone();
                            return true;
                        });
                        manager.SetFocusOnFirstFocusable(_standaloneWindow.gameObject);
                    }
                    // The owner refreshes the index while visible. Opening uses
                    // its current snapshot and does not synchronously reread disk.
                    _owner._lastRefreshTime = Time.unscaledTime;
                }
                catch (Exception ex)
                {
                    CloseStandalone();
                    DestroyStandalone();
                    _owner.SetStatus(delegate { return Text("窗口暂不可用，请稍后重试。", "The window is not ready yet. Try again shortly."); });
                    Debug.LogWarning("[ShapeOfDreamsSaveManager] Could not open standalone native UI: " + ex);
                }
            }

            private void RequestCloseStandalone()
            {
                if (_standalonePage != null && _standalonePage.pendingDirty)
                {
                    ShowConfirmation(SaveManagerLocalization.Capture(delegate { return Text("尚未应用设置", "Unapplied Settings"); }),
                    SaveManagerLocalization.Capture(delegate { return Text("要放弃尚未应用的设置并关闭吗？选择取消可返回，随后点击“应用”保存。", "Discard unapplied settings and close? Choose Cancel to return, then select Apply to save them."); }),
                    SaveManagerLocalization.Capture(delegate { return Text("放弃并关闭", "Discard & Close"); }),
                     CloseStandalone);
                    return;
                }
                CloseStandalone();
            }

            private void CloseStandalone()
            {
                CloseDialog();
                bool returnToMenu = _openedFromOfficialMenu && _ready;
                if (_standaloneBackHandler != null)
                {
                    _standaloneBackHandler.Remove();
                    _standaloneBackHandler = null;
                }
                if (_standaloneWindow != null)
                {
                    // The game's backdrop is a sibling, so hide it explicitly.
                    _standaloneWindow.enableBackdrop = false;
                    _standaloneWindow.gameObject.SetActive(false);
                }
                if (_standalonePage != null) _standalonePage.pendingLoaded = false;
                if (_standaloneCursorCaptured)
                {
                    Cursor.visible = _cursorVisibleBefore;
                    Cursor.lockState = _cursorLockBefore;
                    _standaloneCursorCaptured = false;
                }
                if (returnToMenu)
                {
                    ReturnToOfficialMenu();
                }
                else
                {
                    _openedFromOfficialMenu = false;
                    _activeOfficialMenu = null;
                }
            }

            private void DestroyStandalone()
            {
                if (_standalonePage != null) _pages.Remove(_standalonePage);
                _standalonePage = null;
                if (_standaloneWindow != null) UnityEngine.Object.Destroy(_standaloneWindow.gameObject);
                _standaloneWindow = null;
            }

            private void ShowDeleteConfirmation()
            {
                SaveSlot slot = _owner.GetSelectedSlot();
                if (slot == null)
                {
                    _owner.SetStatus(delegate { return Text("请先选择一个存档。", "Select a save first."); });
                    MarkDirty();
                    return;
                }
                string name = slot.manifest == null ? "" : slot.manifest.name;
                ShowConfirmation(SaveManagerLocalization.Capture(delegate { return Text("删除存档", "Delete Save"); }),
                    SaveManagerLocalization.Capture(delegate { return Text("确定永久删除这个存档吗？\n\n", "Permanently delete this save?\n\n") + name; }),
                    SaveManagerLocalization.Capture(delegate { return Text("删除", "Delete"); }),
                    
                    delegate
                    {
                        _owner.SelectSlot(slot.manifest.id);
                        _owner._confirmDelete = true;
                        RunAction(_owner.DeleteSelectedSnapshot);
                        _owner._confirmDelete = false;
                    });
            }

            private void ShowHotLoadConfirmation()
            {
                ShowRestoreConfirmation(RestoreMode.RebuildScene);
            }

            private void ShowDirectLoadConfirmation()
            {
                ShowRestoreConfirmation(RestoreMode.DirectApply);
            }

            private void ShowRestoreConfirmation(RestoreMode mode)
            {
                SaveSlot slot = _owner.GetSelectedSlot();
                if (slot == null)
                {
                    _owner.SetStatus(delegate { return Text("请先选择一个存档。", "Select a save first."); });
                    MarkDirty();
                    return;
                }
                if (!_owner.CanHotLoadSelected())
                {
                    _owner.SetStatus(delegate { return Text("局内加载当前不可用，请检查房主、会话和存档档案状态。", "In-game loading is unavailable; check the host, session, and save profile."); });
                    MarkDirty();
                    return;
                }
                bool direct = mode == RestoreMode.DirectApply;
                ShowConfirmation(SaveManagerLocalization.Capture(delegate { return direct ? Text("确认直接局内重载", "Confirm Direct Restore") : Text("确认全员热加载", "Confirm Restore Together"); }),
                    SaveManagerLocalization.Capture(delegate { return (direct
                        ? Text("将备份当前进度，并直接恢复到现有游戏管理器：\n\n", "Back up current progress and restore into the existing game managers:\n\n")
                        : Text("将先核对全员版本并创建安全备份，然后保持连接恢复：\n\n", "Everyone is checked first, then a safety backup is created and the scene is restored without reconnecting:\n\n")) +
                    slot.manifest.name + (direct
                        ? Text("\n\n旧版方式仍会重载目标房间，可能残留奖励、状态或其他 Mod 数据。出现异常可用安全备份和完整重建方式恢复。联机全员须为同版本、同一存档队伍。", "\n\nLegacy mode reloads the target room and may retain reward, effect or other-mod state. Use the safety backup and full rebuild if needed. Co-op requires the same version and saved party.")
                        : Text("\n\n全员须启用同版本存档管理器，队伍须与存档一致；加载时会短暂黑屏。", "\n\nEveryone must enable the same version, with the same saved party. A loading screen appears briefly.")); }),
                    SaveManagerLocalization.Capture(delegate { return direct ? Text("直接局内重载", "Direct Restore") : Text("保持连接并加载", "Restore Together"); }),
                    
                    delegate
                    {
                        _owner._confirmHotLoad = true;
                        _owner.SelectSlot(slot.manifest.id);
                        _owner.RestoreSnapshot(slot, true, mode);
                        _owner._confirmHotLoad = false;
                        MarkDirty();
                    });
            }

            private void ShowReloadConfirmation()
            {
                ShowConfirmation(SaveManagerLocalization.Capture(delegate { return Text("重载全部 Mod", "Reload All Mods"); }),
                    SaveManagerLocalization.Capture(delegate { return Text("重载可能在战斗中造成短暂卡顿，并会重新创建各模组的界面。确定继续吗？",
                        "Reloading may briefly freeze combat and recreates mod interfaces. Continue?"); }),
                    SaveManagerLocalization.Capture(delegate { return Text("重载", "Reload"); }),
                    
                    delegate
                    {
                        _owner._confirmModReload = true;
                        _owner.ReloadAllMods();
                        _owner._confirmModReload = false;
                    });
            }

            private void ShowConfirmation(LocalizedMessage title, LocalizedMessage body, LocalizedMessage confirmText, Action onConfirm)
            {
                CloseDialog();
                try
                {
                    UI_Window prefab = DewGUI.widgetWindow;
                    if (prefab == null || DewGUI.canvasTransform == null)
                    {
                        throw new InvalidOperationException("The native dialog widget is unavailable.");
                    }

                    _dialogWindow = UnityEngine.Object.Instantiate(prefab, DewGUI.canvasTransform, false);
                    _dialogWindow.name = "Save Manager Confirmation";
                    _dialogWindow.isDraggable = false;
                    _dialogWindow.enableBackdrop = true;
                    DewGUI.SetWidth(_dialogWindow, 820f);

                    VerticalLayoutGroup content = DewGUI.CreateVerticalLayoutGroup(_dialogWindow.transform, TextAnchor.UpperLeft);
                    content.name = "Dialog Content";
                    content.padding = new RectOffset(42, 42, 36, 34);
                    content.spacing = 18f;
                    content.childForceExpandWidth = true;

                    TMP_Text titleText = UnityEngine.Object.Instantiate(DewGUI.widgetTextHeader, content.transform, false);
                    RemoveLocalizationComponents(titleText.gameObject);
                    titleText.text = title.Value;
                    titleText.alignment = TextAlignmentOptions.Center;
                    ConfigureCompactText(titleText, true);
                    DewGUI.SetHeight(titleText, 58f);

                    TMP_Text bodyText = UnityEngine.Object.Instantiate(DewGUI.widgetTextBody, content.transform, false);
                    RemoveLocalizationComponents(bodyText.gameObject);
                    bodyText.text = body.Value;
                    bodyText.richText = false;
                    bodyText.alignment = TextAlignmentOptions.TopLeft;
                    bodyText.textWrappingMode = TextWrappingModes.Normal;
                    bodyText.enableAutoSizing = true;
                    bodyText.fontSizeMin = 18f;
                    bodyText.fontSizeMax = 26f;
                    DewGUI.SetHeight(bodyText, 210f);

                    HorizontalLayoutGroup buttons = CreateHorizontal(content.transform, "Dialog Buttons", 62f, 18f, TextAnchor.MiddleCenter);
                    Button confirm = UnityEngine.Object.Instantiate(DewGUI.widgetButton, buttons.transform, false);
                    confirm.name = "Confirm";
                    confirm.onClick = new Button.ButtonClickedEvent();
                    RemoveLocalizationComponents(confirm.gameObject);
                    SetAllTexts(confirm.gameObject, confirmText.Value);
                    ConfigureObjectText(confirm.gameObject, false);
                    DewGUI.SetWidth(confirm, 250f);
                    DewGUI.SetHeight(confirm, 60f);
                    confirm.onClick.AddListener(delegate
                    {
                        CloseDialog();
                        if (onConfirm != null)
                        {
                            onConfirm();
                        }
                    });

                    Button cancel = UnityEngine.Object.Instantiate(DewGUI.widgetButton, buttons.transform, false);
                    cancel.name = "Cancel";
                    cancel.onClick = new Button.ButtonClickedEvent();
                    RemoveLocalizationComponents(cancel.gameObject);
                    SetAllTexts(cancel.gameObject, Text("取消", "Cancel"));
                    DewGUI.SetWidth(cancel, 250f);
                    DewGUI.SetHeight(cancel, 60f);
                    cancel.onClick.AddListener(CloseDialog);
                    ConfigureObjectText(cancel.gameObject, false);
                    _refreshDialogLocalization = delegate
                    {
                        titleText.text = title.Value;
                        bodyText.text = body.Value;
                        SetAllTexts(confirm.gameObject, confirmText.Value);
                        SetAllTexts(cancel.gameObject, Text("取消", "Cancel"));
                    };

                    GlobalUIManager manager = GlobalUIManager.instance;
                    if (manager != null)
                    {
                        _dialogBackHandler = manager.AddBackHandler(_owner, int.MaxValue, delegate
                        {
                            CloseDialog();
                            return true;
                        });
                        manager.SetFocusOnComponent(cancel);
                    }
                }
                catch (Exception ex)
                {
                    CloseDialog();
                    Debug.LogWarning("[ShapeOfDreamsSaveManager] Could not show native confirmation dialog: " + ex.Message);
                }
            }

            private void CloseDialog()
            {
                _refreshDialogLocalization = null;
                if (_dialogBackHandler != null)
                {
                    _dialogBackHandler.Remove();
                    _dialogBackHandler = null;
                }
                if (_dialogWindow != null)
                {
                    _dialogWindow.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(_dialogWindow.gameObject);
                    _dialogWindow = null;
                    FocusFirst(_standalonePage);
                }
            }

            private void FocusFirst(NativePage page)
            {
                if (page == null || EventSystem.current == null || page.sectionTabs == null || page.sectionTabs.Length == 0)
                {
                    return;
                }
                Button button = page.sectionTabs[Mathf.Clamp(page.section, 0, page.sectionTabs.Length - 1)].GetComponent<Button>();
                if (button != null && button.gameObject.activeInHierarchy)
                {
                    EventSystem.current.SetSelectedGameObject(button.gameObject);
                }
            }
        }
    }
}
