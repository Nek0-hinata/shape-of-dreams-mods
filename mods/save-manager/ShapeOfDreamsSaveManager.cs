using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ShapeOfDreamsSaveManager
{
    public partial class ShapeOfDreamsSaveManager : ModBehaviour
    {
        internal static ShapeOfDreamsSaveManager Instance;

        private const int WindowId = 24447501;
        private const string ManagerFolderName = "ShapeOfDreamsSaveManager";
        private const string SlotsFolderName = "Slots";
        private const string SafetyFolderName = "SafetyBackups";
        private const string ManifestFileName = "manifest.json";
        private const string ConfigFileName = "config.json";
        private const string AutoSaveTag = "Auto";
        private const float HotLoadTimeoutSeconds = 60f;

        private Rect _windowRect = new Rect(60f, 60f, 780f, 720f);
        private Vector2 _scroll;
        private readonly List<SaveSlot> _slots = new List<SaveSlot>();
        private readonly Dictionary<string, SlotMetadataCacheEntry> _slotMetadataCache = new Dictionary<string, SlotMetadataCacheEntry>(StringComparer.OrdinalIgnoreCase);
        private int _selectedIndex = -1;
        private int _tab;
        private int _slotFilter;
        private bool _showWindow;
        private string _newSlotName = "";
        private string _slotTag = "Solo";
        private bool _confirmHotLoad;
        private bool _confirmModReload;
        private bool _confirmDirectLoad;
        private bool _confirmDelete;
        private bool _confirmClearAuto;
        private bool _hotLoadInProgress;
        private bool _sessionRestartHotLoad;
        private int _hotLoadOperationId;
        private string _pendingHotLoadSlotName = "";
        private LocalizedMessage _statusMessage;
        private string _status { get { return _statusMessage == null ? "" : _statusMessage.Value; } }
        private float _lastRefreshTime;

        private GUIStyle _titleStyle;
        private GUIStyle _sectionStyle;
        private GUIStyle _subtleStyle;
        private GUIStyle _statusStyle;
        private GUIStyle _slotStyle;
        private GUIStyle _selectedSlotStyle;
        private GUIStyle _warningStyle;

        private ManagerConfig _config = new ManagerConfig();
        private string _autoIntervalText = "5";
        private string _autoMaxSlotsText = "5";
        private string _safetyMaxSlotsText = "10";
        private float _autoSaveTimer;
        private float _nextAutoSaveAt;
        private bool _autoSaveInFlight;
        private readonly StageAutoSaveTracker _stageAutoSave = new StageAutoSaveTracker();
        private string _loadedConfigPath;
        private bool _capturingSnapshot;
        private string _captureError;

        private void Awake()
        {
            Instance = this;
            if (instance != null)
            {
                instance.isAlteringGameplay = true;
            }

            RegisterConsoleCommand("CmdSave", "sod_save", Text("创建存档管理器快照。", "Create a save-manager snapshot."));
            RegisterConsoleCommand("CmdSaveNamed", "sod_save_named", Text("创建命名存档管理器快照。", "Create a named save-manager snapshot."));
            RegisterConsoleCommand("CmdLoadLatest", "sod_load_latest", Text("激活最新的存档管理器快照。", "Activate the newest save-manager snapshot."));
            RegisterConsoleCommand("CmdList", "sod_saves", Text("列出存档管理器快照。", "List save-manager snapshots."));
            RegisterConsoleCommand("CmdAutoSave", "sod_autosave", Text("开关定时自动存档兜底。", "Toggle timed auto-save fallback on/off."));

            LoadConfig();
            SyncSettingsText();
            ResetAutoSaveTimer();

            RefreshSlots();
            CaptureStageBaseline();
            harmony.PatchAll();
            _connectedLoad = new ConnectedSessionHotLoad(this);
            Application.logMessageReceived += ObserveRecoveryLog;
            StartCoroutine(RepairStatusEffectIconsAfterHotLoad(_hotLoadOperationId));
            InitializeRuntimeUI();
            SetStatus(delegate { return Text("准备就绪。", "Ready."); });
            Debug.Log("[ShapeOfDreamsSaveManager] Loaded.");
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= ObserveRecoveryLog;
            SafeSessionHotLoadBridge.Release(_hotLoadOperationId);
            DisposeRuntimeUI();
            SaveConfig();
            if (harmony != null)
            {
                harmony.UnpatchAll();
            }
            if (Instance == this)
            {
                Instance = null;
            }
            Debug.Log("[ShapeOfDreamsSaveManager] Unloaded.");
        }

        private void Update()
        {
            if (_connectedLoad != null) _connectedLoad.Tick();
            if (Input.GetKeyDown(KeyCode.F9))
            {
                if (ToggleRuntimeUI())
                {
                    _showWindow = false;
                }
                else
                {
                    _showWindow = !_showWindow;
                    if (_showWindow)
                    {
                        RefreshSlots();
                    }
                }
            }

            if (Input.GetKeyDown(KeyCode.F5) && !IsRuntimeDialogOpen())
            {
                CreateSnapshot(Text("快速存档 ", "Quick Save ") + DateTime.Now.ToString("MM-dd HH:mm"), "Quick");
            }

            if (Input.GetKeyDown(KeyCode.F8) && !_hotLoadInProgress && !IsRuntimeDialogOpen())
            {
                LoadLatestSnapshot();
            }

            EnsureConfigLocation();
            TrackRunIdentity();
            TickAutoSave();
            TickRuntimeUI();

            if ((_showWindow || IsRuntimeUIVisible()) && !_hotLoadInProgress && Time.unscaledTime - _lastRefreshTime > 2f)
            {
                RefreshSlots();
            }
        }

        private void ObserveRecoveryLog(string condition, string stackTrace, LogType type)
        {
            if (_capturingSnapshot && (type == LogType.Error || type == LogType.Exception) &&
                (stackTrace ?? "").IndexOf("DewPersistence", StringComparison.Ordinal) >= 0 && _captureError == null)
                _captureError = condition;
            if (_connectedLoad != null) _connectedLoad.ObservePersistenceError(condition, stackTrace, type);
        }

        private void TickAutoSave()
        {
            if (!_config.autoSaveEnabled || _autoSaveInFlight || !CanWriteCurrentSave() ||
                (GameManager.softInstance != null && !GameManager.softInstance.IsEligibleForMidRunSave()))
            {
                return;
            }

            if (_config.autoSaveIntervalMinutes <= 0)
            {
                return;
            }

            if (!IsInActiveRun())
            {
                return;
            }

            _autoSaveTimer += Time.unscaledDeltaTime;
            if (_autoSaveTimer < _nextAutoSaveAt)
            {
                return;
            }

            _autoSaveInFlight = true;
            try
            {
                string name = Text("定时存档 ", "Timed Save ") + DateTime.Now.ToString("MM-dd HH:mm");
                string runId = GetCurrentRunId();
                if (CreateSnapshot(name, AutoSaveTag, "Timer", GetCurrentNodeIndex()))
                {
                    PruneAutoSaves(runId);
                }
            }
            finally
            {
                _autoSaveInFlight = false;
                ResetAutoSaveTimer();
            }
        }

        private void TrackRunIdentity()
        {
            ObserveStageProgress();
            StageAutoSaveTracker.Ticket ticket = _stageAutoSave.GetDue(Time.unscaledTime);
            if (ticket == null || _autoSaveInFlight || !CanWriteCurrentSave()) return;

            bool saved = false;
            _autoSaveInFlight = true;
            try
            {
                string name = Text("入口存档 · 第 ", "Entry Save · Node ") + (ticket.NodeIndex + 1).ToString() + Text(" 节点 · ", " · ") + DateTime.Now.ToString("HH:mm");
                StageEntryCheckpoint checkpoint = GetStageEntryCheckpoint(ticket);
                if (checkpoint == null)
                    throw new InvalidOperationException(Text("本次切换没有可用的原生入口存档，已跳过不安全的房间快照。", "No native entry checkpoint is available for this transition; the unsafe room snapshot was skipped."));
                saved = CreateSnapshot(name, AutoSaveTag, "Stage", ticket.NodeIndex, checkpoint);
                if (saved)
                {
                    PruneAutoSaves(ticket.RunId);
                    ResetAutoSaveTimer();
                    SetStatus(delegate { return Text("过关自动存档已保存（第 ", "Stage auto-save completed (node ") + (ticket.NodeIndex + 1).ToString() + Text(" 节点）。", ")."); });
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
            finally
            {
                _autoSaveInFlight = false;
                bool exhausted = _stageAutoSave.Complete(ticket, saved, Time.unscaledTime);
                if (!saved)
                {
                    LocalizedMessage message = SaveManagerLocalization.Capture(delegate { return exhausted
                        ? Text("本次入口存档未成功，请查看错误提示；下一关仍会自动尝试。", "This entry checkpoint could not be archived. Check the error message; the next stage will still be attempted.")
                        : Text("过关自动存档暂未成功，5 秒后重试。", "Stage auto-save did not succeed; retrying in 5 seconds."); });
                    SetStatus(delegate { return message.Value; });
                    Debug.LogWarning("[ShapeOfDreamsSaveManager] " + message.Value);
                }
            }
        }

        private void ObserveStageProgress()
        {
            if (!IsInActiveRun() || _hotLoadInProgress || SafeSessionHotLoadBridge.IsArmed)
            {
                _stageAutoSave.Reset();
                _stageEntryCheckpoint = null;
                return;
            }
            ZoneManager zone = ZoneManager.softInstance;
            LoadNodeSettings settings = zone == null ? null : zone.lastLoadNodeSettings;
            bool stable = zone != null && !zone.isInRoomTransition && settings != null &&
                settings.to == zone.currentNodeIndex && CanWriteCurrentSave();
            _stageAutoSave.Observe(GameManager.softInstance, GetCurrentRunId(), settings,
                zone == null ? -1 : zone.currentZoneIndex, GetCurrentNodeIndex(), stable,
                settings != null && settings.isLoadingFromSave, settings != null && settings.advanceTurn,
                _config.autoSaveOnStageClear, Time.unscaledTime);
        }

        private void CaptureStageBaseline()
        {
            _stageAutoSave.Reset();
            _stageEntryCheckpoint = null;
            ObserveStageProgress();
        }

        internal void NotifyRunStarted()
        {
            _stageAutoSave.Reset();
            _stageEntryCheckpoint = null;
            ResetAutoSaveTimer();
        }

        internal void NotifyProgressLoaded(bool isLoadingFromSave, bool advanceTurn)
        {
            // Room RPCs can fire before transition completion; Update independently
            // observes the authoritative settings after the room becomes stable.
            ObserveStageProgress();
        }

        internal void NotifyHotLoadRoomReady(bool isLoadingFromSave)
        {
            if (!_hotLoadInProgress || !_sessionRestartHotLoad || !isLoadingFromSave) return;
            CompleteHotLoad(_hotLoadOperationId, _pendingHotLoadSlotName);
        }

        private static string GetCurrentRunId()
        {
            GameManager gm = GameManager.softInstance;
            return gm == null || gm.runId == null ? "" : gm.runId;
        }

        private static int GetCurrentNodeIndex()
        {
            ZoneManager zone = ZoneManager.softInstance;
            return zone == null ? -1 : zone.currentNodeIndex;
        }

        private bool IsInActiveRun()
        {
            try
            {
                GameManager gm = GameManager.softInstance;
                if (gm == null)
                {
                    return false;
                }

                if (!gm.IsContinueSaveSupported())
                {
                    return false;
                }

                if (!gm.isServer)
                {
                    return false;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        private bool CanWriteCurrentSave()
        {
            if (_hotLoadInProgress || SafeSessionHotLoadBridge.IsArmed) return false;
            DewNetworkManager network = DewNetworkManager.softInstance;
            if (network != null && network.isEndingSession) return false;
            if (GameManager.softInstance == null) return true;
            ZoneManager zone = ZoneManager.softInstance;
            return IsInActiveRun() && zone != null && !zone.isInRoomTransition && zone.currentNodeIndex >= 0;
        }

        private void ResetAutoSaveTimer()
        {
            _autoSaveTimer = 0f;
            _nextAutoSaveAt = Mathf.Max(0.1f, _config.autoSaveIntervalMinutes) * 60f;
        }

        private void OnGUI()
        {
            if (HasRuntimeUI())
            {
                return;
            }

            if (!_showWindow)
            {
                return;
            }

            EnsureStyles();
            _windowRect.width = Mathf.Max(360f, Mathf.Min(780f, Screen.width - 32f));
            _windowRect.height = Mathf.Max(340f, Mathf.Min(720f, Screen.height - 32f));
            _windowRect.x = Mathf.Clamp(_windowRect.x, 0f, Mathf.Max(0f, Screen.width - _windowRect.width));
            _windowRect.y = Mathf.Clamp(_windowRect.y, 0f, Mathf.Max(0f, Screen.height - _windowRect.height));
            _windowRect = GUI.Window(WindowId, _windowRect, DrawWindow, "");
        }

        private void DrawWindow(int id)
        {
            Color oldColor = GUI.color;
            GUI.color = new Color(0.035f, 0.045f, 0.07f, 0.97f);
            GUI.DrawTexture(new Rect(2f, 2f, _windowRect.width - 4f, _windowRect.height - 4f), Texture2D.whiteTexture, ScaleMode.StretchToFill, true);
            GUI.color = oldColor;
            Color oldContentColor = GUI.contentColor;
            GUI.contentColor = new Color(0.96f, 0.98f, 1f);

            GUILayout.BeginVertical();
            GUILayout.BeginHorizontal();
            GUILayout.Label(Text("智能存档管理", "Smart Save Manager"), _titleStyle);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("×", GUILayout.Width(32f), GUILayout.Height(28f)))
            {
                _showWindow = false;
            }
            GUILayout.EndHorizontal();

            string runState = IsInActiveRun()
                ? Text("● 对局进行中  ·  节点 ", "● Run active  ·  Node ") + (GetCurrentNodeIndex() + 1).ToString()
                : Text("○ 当前在标题页或尚未进入对局", "○ At title screen or no active run");
            GUILayout.Label(runState, IsInActiveRun() ? _sectionStyle : _subtleStyle);

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            DrawTabButton(0, Text("总览", "Overview"));
            DrawTabButton(1, Text("存档库", "Save Library"));
            DrawTabButton(2, Text("自动存档", "Auto-save"));
            DrawTabButton(3, Text("局内加载与工具", "In-game Load & Tools"));
            GUILayout.EndHorizontal();
            GUILayout.Space(8f);

            if (_tab == 0)
            {
                DrawOverviewTab();
            }
            else if (_tab == 1)
            {
                DrawSaveLibraryTab();
            }
            else if (_tab == 2)
            {
                DrawAutoSaveTab();
            }
            else
            {
                DrawHotLoadAndToolsTab();
            }

            GUILayout.FlexibleSpace();
            GUILayout.Space(6f);
            GUILayout.Label(_status, _statusStyle, GUILayout.MinHeight(38f));
            GUILayout.Label(Text("F5 快速保存  ·  F8 激活最新存档  ·  F9 打开/关闭面板", "F5 Quick Save  ·  F8 Activate Latest  ·  F9 Toggle Panel"), _subtleStyle);
            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0f, 0f, _windowRect.width - 42f, 50f));
            GUI.contentColor = oldContentColor;
        }

        private void EnsureStyles()
        {
            if (_titleStyle != null)
            {
                return;
            }

            _titleStyle = new GUIStyle(GUI.skin.label);
            _titleStyle.fontSize = 22;
            _titleStyle.fontStyle = FontStyle.Bold;
            _titleStyle.normal.textColor = new Color(0.96f, 0.98f, 1f);

            _sectionStyle = new GUIStyle(GUI.skin.label);
            _sectionStyle.fontSize = 14;
            _sectionStyle.fontStyle = FontStyle.Bold;
            _sectionStyle.normal.textColor = new Color(0.35f, 0.85f, 1f);

            _subtleStyle = new GUIStyle(GUI.skin.label);
            _subtleStyle.fontSize = 12;
            _subtleStyle.wordWrap = true;
            _subtleStyle.normal.textColor = new Color(0.86f, 0.89f, 0.94f);

            _statusStyle = new GUIStyle(GUI.skin.box);
            _statusStyle.alignment = TextAnchor.MiddleLeft;
            _statusStyle.wordWrap = true;
            _statusStyle.padding = new RectOffset(12, 12, 7, 7);
            _statusStyle.normal.textColor = new Color(0.96f, 0.98f, 1f);

            _slotStyle = new GUIStyle(GUI.skin.button);
            _slotStyle.alignment = TextAnchor.MiddleLeft;
            _slotStyle.wordWrap = true;
            _slotStyle.padding = new RectOffset(12, 12, 8, 8);
            _slotStyle.normal.textColor = new Color(0.96f, 0.98f, 1f);
            _slotStyle.hover.textColor = Color.white;

            _selectedSlotStyle = new GUIStyle(GUI.skin.box);
            _selectedSlotStyle.alignment = TextAnchor.MiddleLeft;
            _selectedSlotStyle.wordWrap = true;
            _selectedSlotStyle.padding = new RectOffset(12, 12, 8, 8);
            _selectedSlotStyle.fontStyle = FontStyle.Bold;
            _selectedSlotStyle.normal.textColor = Color.white;

            _warningStyle = new GUIStyle(_subtleStyle);
            _warningStyle.normal.textColor = new Color(1f, 0.72f, 0.28f);
        }

        private void DrawTabButton(int tab, string label)
        {
            Color old = GUI.backgroundColor;
            if (_tab == tab)
            {
                GUI.backgroundColor = new Color(0.35f, 0.75f, 1f);
            }
            if (GUILayout.Button(label, GUILayout.Height(32f)))
            {
                _tab = tab;
                _scroll = Vector2.zero;
            }
            GUI.backgroundColor = old;
        }

        private void DrawOverviewTab()
        {
            int currentAuto = CountAutoSavesForRun(GetCurrentRunId());
            int autoTotal = CountAutoSavesForRun(null);

            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(Text("存档总数", "Total Saves"), _subtleStyle);
            GUILayout.Label(_slots.Count.ToString(), _titleStyle);
            GUILayout.EndVertical();
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(Text("当前局自动档", "Current Run Auto-saves"), _subtleStyle);
            GUILayout.Label(currentAuto.ToString() + " / " + _config.autoSaveMaxSlots.ToString(), _titleStyle);
            GUILayout.EndVertical();
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(Text("全部自动档", "All Auto-saves"), _subtleStyle);
            GUILayout.Label(autoTotal.ToString(), _titleStyle);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);
            GUILayout.Label(Text("快速操作", "Quick Actions"), _sectionStyle);
            GUILayout.BeginHorizontal();
            GUI.enabled = !_hotLoadInProgress;
            if (GUILayout.Button(Text("立即快速保存", "Quick Save Now"), GUILayout.Height(42f)))
            {
                CreateSnapshot(Text("快速存档 ", "Quick Save ") + DateTime.Now.ToString("MM-dd HH:mm"), "Quick");
            }
            GUI.enabled = _slots.Count > 0 && !_hotLoadInProgress;
            if (GUILayout.Button(Text("激活最新 Continue", "Activate Latest Continue"), GUILayout.Height(42f)))
            {
                LoadLatestSnapshot();
            }
            GUI.enabled = true;
            if (GUILayout.Button(Text("刷新存档库", "Refresh Library"), GUILayout.Height(42f)))
            {
                RefreshSlots();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(10f);
            GUILayout.Label(Text("自动存档状态", "Auto-save Status"), _sectionStyle);
            string stageState = _config.autoSaveOnStageClear
                ? Text("已开启：进入下一节点且加载稳定后自动存档。", "Enabled: saves after advancing to the next node and finishing its load.")
                : Text("已关闭：不会在过关后自动存档。", "Disabled: no save will be created after clearing a stage.");
            GUILayout.Label(stageState, _config.autoSaveOnStageClear ? _subtleStyle : _warningStyle);
            string timerState = _config.autoSaveEnabled
                ? Text("定时兜底：每 ", "Timed fallback: every ") + _config.autoSaveIntervalMinutes.ToString() + Text(" 分钟。", " minutes.")
                : Text("定时兜底：关闭。", "Timed fallback: off.");
            GUILayout.Label(timerState, _subtleStyle);

            GUILayout.Space(10f);
            GUILayout.Label(Text("最近存档", "Recent Saves"), _sectionStyle);
            int shown = 0;
            for (int i = 0; i < _slots.Count && shown < 4; i++)
            {
                if (DrawSlotButton(i))
                {
                    _tab = 1;
                }
                shown++;
            }
            if (shown == 0)
            {
                GUILayout.Label(Text("还没有存档。进入对局后按 F5，或开启过关自动存档。", "No saves yet. Start a run and press F5, or enable stage auto-save."), _subtleStyle);
            }
        }

        private void DrawSaveLibraryTab()
        {
            GUILayout.Label(Text("创建手动存档", "Create Manual Save"), _sectionStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label(Text("名称", "Name"), GUILayout.Width(42f));
            _newSlotName = GUILayout.TextField(_newSlotName, GUILayout.MinWidth(180f));
            GUILayout.Label(Text("标签", "Tag"), GUILayout.Width(36f));
            _slotTag = GUILayout.TextField(_slotTag, GUILayout.Width(90f));
            if (GUILayout.Button(Text("保存", "Save"), GUILayout.Width(82f)))
            {
                CreateSnapshot(GetRequestedSlotName(_slotTag), _slotTag);
                _newSlotName = "";
            }
            if (GUILayout.Button(Text("刷新", "Refresh"), GUILayout.Width(64f)))
            {
                RefreshSlots();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(Text("筛选", "Filter"), _subtleStyle, GUILayout.Width(42f));
            DrawFilterButton(0, Text("全部", "All"));
            DrawFilterButton(1, Text("当前局", "Current Run"));
            DrawFilterButton(2, Text("自动", "Auto"));
            DrawFilterButton(3, Text("手动", "Manual"));
            GUILayout.EndHorizontal();

            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(Mathf.Max(220f, _windowRect.height - 365f)));
            int visible = 0;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (!MatchesSlotFilter(_slots[i]))
                {
                    continue;
                }
                DrawSlotButton(i);
                visible++;
            }
            if (visible == 0)
            {
                GUILayout.Label(Text("这个筛选条件下没有存档。", "No saves match this filter."), _subtleStyle);
            }
            GUILayout.EndScrollView();

            GUILayout.Space(6f);
            DrawSelectedSummary();
            GUILayout.BeginHorizontal();
            GUI.enabled = GetSelectedSlot() != null && !_hotLoadInProgress;
            if (GUILayout.Button(Text("激活为 Continue", "Activate as Continue"), GUILayout.Height(36f)))
            {
                LoadSelectedSnapshot(false);
            }
            if (GUILayout.Button(Text("前往局内加载", "Open In-game Load"), GUILayout.Height(36f)))
            {
                _tab = 3;
            }
            GUI.enabled = _confirmDelete && GetSelectedSlot() != null && !_hotLoadInProgress;
            if (GUILayout.Button(Text("删除选中", "Delete Selected"), GUILayout.Height(36f)))
            {
                DeleteSelectedSnapshot();
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            _confirmDelete = GUILayout.Toggle(_confirmDelete, Text("确认删除选中存档（不可恢复）", "Confirm deletion of the selected save (cannot be undone)"));
        }

        private void DrawFilterButton(int filter, string label)
        {
            Color old = GUI.backgroundColor;
            if (_slotFilter == filter)
            {
                GUI.backgroundColor = new Color(0.35f, 0.75f, 1f);
            }
            if (GUILayout.Button(label, GUILayout.Width(72f)))
            {
                _slotFilter = filter;
                _scroll = Vector2.zero;
            }
            GUI.backgroundColor = old;
        }

        private bool MatchesSlotFilter(SaveSlot slot)
        {
            if (_slotFilter == 4) return slot.isSafetyBackup;
            if (_slotFilter == 5) return slot.manifest.isProtected && !slot.isSafetyBackup;
            if (slot.isSafetyBackup) return false;
            bool isAuto = IsAutoSlot(slot);
            if (_slotFilter == 1)
            {
                return string.Equals(slot.manifest.runId, GetCurrentRunId(), StringComparison.Ordinal) && !string.IsNullOrEmpty(GetCurrentRunId());
            }
            if (_slotFilter == 2)
            {
                return isAuto;
            }
            if (_slotFilter == 3)
            {
                return !isAuto;
            }
            return true;
        }

        private bool DrawSlotButton(int index)
        {
            SaveSlot slot = _slots[index];
            bool selected = index == _selectedIndex;
            Color old = GUI.backgroundColor;
            if (selected)
            {
                GUI.backgroundColor = new Color(0.35f, 0.75f, 1f);
            }
            bool clicked = GUILayout.Button(slot.GetListLabel(), selected ? _selectedSlotStyle : _slotStyle, GUILayout.MinHeight(58f));
            GUI.backgroundColor = old;
            if (clicked)
            {
                _selectedIndex = index;
                _confirmDelete = false;
            }
            return clicked;
        }

        private void DrawSelectedSummary()
        {
            SaveSlot slot = GetSelectedSlot();
            if (slot == null)
            {
                GUILayout.Label(Text("未选择存档", "No save selected"), _subtleStyle);
                return;
            }

            GUILayout.Label(Text("已选择：", "Selected: ") + slot.manifest.name + "  [" + slot.manifest.GetDisplayTag() + "]", _sectionStyle);
        }

        private void DrawAutoSaveTab()
        {
            GUILayout.Label(Text("过关自动存档", "Stage Auto-save"), _sectionStyle);
            bool oldStage = _config.autoSaveOnStageClear;
            _config.autoSaveOnStageClear = GUILayout.Toggle(_config.autoSaveOnStageClear, Text("每次进入下一节点并完成加载后，归档游戏原生的入口存档", "Archive the native entry checkpoint after the next node finishes loading"));
            if (oldStage != _config.autoSaveOnStageClear)
            {
                CaptureStageBaseline();
                SaveConfig();
            }
            GUILayout.Label(Text("首次进入对局只建立追踪基线；从存档恢复不会被误判为过关。联机时只由房主保存。", "The first load only establishes a baseline. Save restores are not treated as cleared stages. Only the host saves in co-op."), _subtleStyle);

            GUILayout.Space(10f);
            GUILayout.Label(Text("定时兜底", "Timed Fallback"), _sectionStyle);
            bool oldTimed = _config.autoSaveEnabled;
            _config.autoSaveEnabled = GUILayout.Toggle(_config.autoSaveEnabled, Text("同时启用按分钟自动保存", "Also save automatically on a timer"));
            if (oldTimed != _config.autoSaveEnabled)
            {
                ResetAutoSaveTimer();
                SaveConfig();
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label(Text("间隔分钟", "Interval (min)"), GUILayout.Width(96f));
            _autoIntervalText = GUILayout.TextField(_autoIntervalText, GUILayout.Width(58f));
            GUILayout.Space(18f);
            GUILayout.Label(Text("当前局自动档上限", "Per-run Limit"), GUILayout.Width(128f));
            _autoMaxSlotsText = GUILayout.TextField(_autoMaxSlotsText, GUILayout.Width(58f));
            GUILayout.Space(18f);
            GUILayout.Label(Text("安全备份上限", "Backup Limit"), GUILayout.Width(104f));
            _safetyMaxSlotsText = GUILayout.TextField(_safetyMaxSlotsText, GUILayout.Width(58f));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Text("应用设置", "Apply Settings"), GUILayout.Width(110f), GUILayout.Height(34f)))
            {
                ApplyAutoSaveSettings();
            }
            if (_config.autoSaveEnabled)
            {
                float remaining = Mathf.Max(0f, _nextAutoSaveAt - _autoSaveTimer);
                GUILayout.Label(Text("定时保存倒计时 ", "Next timed save in ") + FormatRemaining(remaining), _subtleStyle);
            }
            GUILayout.EndHorizontal();
            GUILayout.Label(Text("上限按 runId 分组，仅轮转删除该局的自动档；手动档和其他对局不会被删除。", "Limits are grouped by runId. Rotation only removes that run's auto-saves; manual saves and other runs are preserved."), _subtleStyle);

            GUILayout.Space(10f);
            GUILayout.Label(Text("当前状态", "Current Status"), _sectionStyle);
            string runId = GetCurrentRunId();
            int currentCount = CountAutoSavesForRun(runId);
            GUILayout.Label(IsInActiveRun()
                ? Text("当前局已有 ", "Current run: ") + currentCount.ToString() + " / " + _config.autoSaveMaxSlots.ToString() + Text(" 个自动档。", " auto-saves.")
                : Text("等待进入对局；计时器不会在标题页累计。", "Waiting for a run; the timer does not advance at the title screen."), _subtleStyle);

            GUILayout.BeginHorizontal();
            GUI.enabled = IsInActiveRun() && !_hotLoadInProgress;
            if (GUILayout.Button(Text("立即创建自动档", "Create Auto-save Now"), GUILayout.Height(36f)))
            {
                ForceAutoSaveNow();
            }
            GUI.enabled = _confirmClearAuto && IsInActiveRun() && !_hotLoadInProgress;
            if (GUILayout.Button(Text("清理当前局自动档", "Clear Current Run"), GUILayout.Height(36f)))
            {
                ClearAutoSaves(true);
                _confirmClearAuto = false;
            }
            GUI.enabled = _confirmClearAuto && !_hotLoadInProgress;
            if (GUILayout.Button(Text("清理全部自动档", "Clear All Auto-saves"), GUILayout.Height(36f)))
            {
                ClearAutoSaves(false);
                _confirmClearAuto = false;
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            _confirmClearAuto = GUILayout.Toggle(_confirmClearAuto, Text("确认清理自动档（手动档不会受影响）", "Confirm clearing auto-saves (manual saves are preserved)"));
        }

        private void DrawHotLoadAndToolsTab()
        {
            GUILayout.Label(Text("局内加载", "In-game Load"), _sectionStyle);
            DrawSelectedSummary();
            GUILayout.Label(Text("加载前会验证档案并创建安全备份。保持连接加载会完整重建场景；联机全员须为同版本、同一存档队伍。", "Validates and backs up the save, then rebuilds the scene with connections retained. Co-op requires the same version and saved party."), _subtleStyle);

            if (_hotLoadInProgress)
            {
                GUILayout.Label(Text("正在恢复存档，请不要重复操作或退出游戏……", "Restoring the save. Do not repeat the action or quit the game…"), _warningStyle);
            }
            else if (!IsInActiveRun())
            {
                GUILayout.Label(Text("局内加载需要本机作为房主的进行中对局。仍可激活 Continue，回标题页后正常继续。", "In-game loading requires an active run hosted by this machine. You can still activate Continue and resume normally from the title screen."), _warningStyle);
            }
            else if (!IsSelectedProfileCompatible() && GetSelectedSlot() != null)
            {
                GUILayout.Label(Text("所选存档与当前游戏档案不一致，已禁用局内加载。", "The selected save belongs to another profile, so in-game loading is disabled."), _warningStyle);
            }
            else if (!IsSessionRestoreReady())
            {
                GUILayout.Label(Text("当前会话正在切换或无法加载，请稳定后再试。", "The current session is transitioning or cannot restore. Try again when it is stable."), _warningStyle);
            }

            _confirmHotLoad = GUILayout.Toggle(_confirmHotLoad, Text("确认保持连接并加载选中的存档", "Confirm restoring the selected save with connections retained"));
            bool oldCloseAfterLoad = _config.closeWindowAfterHotLoad;
            _config.closeWindowAfterHotLoad = GUILayout.Toggle(_config.closeWindowAfterHotLoad, Text("加载成功后自动关闭管理面板", "Close this panel after a successful load"));
            if (oldCloseAfterLoad != _config.closeWindowAfterHotLoad)
            {
                SaveConfig();
            }
            GUILayout.BeginHorizontal();
            GUI.enabled = GetSelectedSlot() != null && !_hotLoadInProgress;
            if (GUILayout.Button(Text("仅激活为 Continue", "Activate Continue Only"), GUILayout.Height(42f)))
            {
                LoadSelectedSnapshot(false);
            }
            GUI.enabled = CanHotLoadSelected() && _confirmHotLoad && !_hotLoadInProgress;
            Color old = GUI.backgroundColor;
            GUI.backgroundColor = new Color(1f, 0.65f, 0.25f);
            if (GUILayout.Button(Text("保持连接并加载", "Restore Together"), GUILayout.Height(42f)))
            {
                LoadSelectedSnapshot(true);
            }
            GUI.backgroundColor = old;
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            GUILayout.Space(14f);
            GUILayout.Label(Text("旧版直接恢复会复用游戏管理器并重载目标房间，可能残留奖励或其他 Mod 的状态。", "Legacy direct restore reuses game managers and reloads the target room. Reward or other-mod state may remain."), _warningStyle);
            _confirmDirectLoad = GUILayout.Toggle(_confirmDirectLoad, Text("确认使用旧版直接局内重载", "Confirm legacy direct restore"));
            GUI.enabled = _confirmDirectLoad && CanHotLoadSelected() && !_hotLoadInProgress;
            if (GUILayout.Button(Text("直接局内重载（旧版）", "Direct Restore (Legacy)"), GUILayout.Height(42f)))
            {
                _confirmHotLoad = true;
                RestoreSnapshot(GetSelectedSlot(), true, RestoreMode.DirectApply);
                _confirmHotLoad = false;
                _confirmDirectLoad = false;
            }
            GUI.enabled = true;
            GUILayout.Space(14f);
            GUILayout.Label(Text("Mod 工具", "Mod Tools"), _sectionStyle);
            GUI.enabled = _confirmModReload && !_hotLoadInProgress;
            if (GUILayout.Button(Text("重载全部 Mod", "Reload All Mods"), GUILayout.Height(36f)))
            {
                ReloadAllMods();
            }
            GUI.enabled = true;
            _confirmModReload = GUILayout.Toggle(_confirmModReload, Text("确认重载全部 Mod（战斗中可能短暂卡顿或重置 Mod 面板）", "Confirm reloading all mods (may briefly freeze or reset mod panels during combat)"));
        }

        private bool CanHotLoadSelected()
        {
            SaveSlot slot = GetSelectedSlot();
            return slot != null && IsSelectedProfileCompatible() && IsSessionRestoreReady();
        }

        private bool IsSelectedProfileCompatible()
        {
            SaveSlot slot = GetSelectedSlot();
            if (slot == null)
            {
                return false;
            }

            string currentProfile = DewSave.profileMain == null ? "" : DewSave.profileMain.guid;
            return !string.IsNullOrEmpty(currentProfile) &&
                string.Equals(slot.manifest.profileGuid, currentProfile, StringComparison.Ordinal);
        }

        private bool IsSessionRestoreReady()
        {
            try
            {
                DewNetworkManager network = DewNetworkManager.softInstance;
                return IsInActiveRun() &&
                    ZoneManager.softInstance != null && !ZoneManager.softInstance.isInRoomTransition &&
                    network != null &&
                    !network.isEndingSession &&
                    DewNetworkManager.startSettings != null &&
                    Mirror.NetworkServer.active;
            }
            catch
            {
                return false;
            }
        }

        private SaveSlot GetSelectedSlot()
        {
            return _selectedIndex < 0 || _selectedIndex >= _slots.Count ? null : _slots[_selectedIndex];
        }

        private static bool IsAutoSlot(SaveSlot slot)
        {
            return slot != null && !slot.isSafetyBackup && slot.manifest != null &&
                (slot.manifest.saveReason == "Stage" || slot.manifest.saveReason == "Timer" ||
                 slot.manifest.saveReason == "Forced" ||
                 (slot.manifest.formatVersion < 2 && slot.manifest.saveReason == "Manual" && string.Equals(slot.manifest.tag, AutoSaveTag, StringComparison.OrdinalIgnoreCase)));
        }

        private int CountAutoSavesForRun(string runId)
        {
            int count = 0;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (!IsAutoSlot(_slots[i]))
                {
                    continue;
                }
                if (runId == null || string.Equals(_slots[i].manifest.runId, runId, StringComparison.Ordinal))
                {
                    count++;
                }
            }
            return count;
        }

        private void SyncSettingsText()
        {
            _autoIntervalText = _config.autoSaveIntervalMinutes.ToString();
            _autoMaxSlotsText = _config.autoSaveMaxSlots.ToString();
            _safetyMaxSlotsText = _config.safetyBackupMaxSlots.ToString();
        }

        private bool ApplyAutoSaveSettings()
        {
            int interval;
            int maxSlots;
            int safetySlots;
            if (!int.TryParse(_autoIntervalText, out interval) || !int.TryParse(_autoMaxSlotsText, out maxSlots) || !int.TryParse(_safetyMaxSlotsText, out safetySlots))
            {
                SetStatus(delegate { return Text("设置未保存：请输入有效整数。", "Settings not saved: enter valid whole numbers."); });
                return false;
            }

            _config.autoSaveIntervalMinutes = Mathf.Clamp(interval, 1, 120);
            _config.autoSaveMaxSlots = Mathf.Clamp(maxSlots, 1, 50);
            _config.safetyBackupMaxSlots = Mathf.Clamp(safetySlots, 1, 30);
            SyncSettingsText();
            ResetAutoSaveTimer();
            if (!SaveConfig()) return false;
            if (IsInActiveRun())
            {
                PruneAutoSaves(GetCurrentRunId());
            }
            PruneSafetyBackups();
            SetStatus(delegate { return Text("自动存档设置已应用。", "Auto-save settings applied."); });
            return true;
        }

        private static string FormatRemaining(float seconds)
        {
            int total = Mathf.Max(0, Mathf.RoundToInt(seconds));
            int m = total / 60;
            int s = total % 60;
            return m.ToString("00") + ":" + s.ToString("00");
        }

        public void CmdSave()
        {
            CreateSnapshot("Console Save", "Console");
        }

        public void CmdSaveNamed(string name)
        {
            CreateSnapshot(name, "Console");
        }

        public void CmdLoadLatest()
        {
            LoadLatestSnapshot();
        }

        public void CmdList()
        {
            RefreshSlots();
            for (int i = 0; i < _slots.Count; i++)
            {
                Debug.Log("[ShapeOfDreamsSaveManager] " + i + ": " + _slots[i].GetListLabel());
            }
        }

        public void CmdAutoSave()
        {
            _config.autoSaveEnabled = !_config.autoSaveEnabled;
            ResetAutoSaveTimer();
            SaveConfig();
            SetStatus(delegate { return Text("定时自动存档兜底：", "Timed auto-save fallback: ") + (_config.autoSaveEnabled ? Text("已开启", "On") : Text("已关闭", "Off")); });
        }

        private string GetRequestedSlotName(string fallbackTag)
        {
            if (!string.IsNullOrEmpty(_newSlotName))
            {
                return _newSlotName;
            }

            return NormalizeTag(fallbackTag) + " " + DateTime.Now.ToString("MM-dd HH:mm");
        }

        private bool CreateSnapshot(string name, string tag)
        {
            return CreateSnapshot(name, tag, "Manual", GetCurrentNodeIndex());
        }

        private bool CreateSnapshot(string name, string tag, string reason, int nodeIndex)
        {
            return CreateSnapshot(name, tag, reason, nodeIndex, null);
        }

        private bool CreateSnapshot(string name, string tag, string reason, int nodeIndex, StageEntryCheckpoint checkpoint)
        {
            string slotDir = "";
            try
            {
                if (!CanWriteCurrentSave())
                    throw new InvalidOperationException(Text("请等待房间加载完成；联机仅房主可保存。", "Wait for the room to finish loading; only the host can save."));
                if (checkpoint == null) EnsureActiveSaveIsCurrent();

                string saveDir = GetSaveDirectory();
                if (string.IsNullOrEmpty(saveDir))
                {
                    SetStatus(delegate { return Text("存档目录尚不可用，请先进入游戏档案。", "The save directory is not available yet. Load a game profile first."); });
                    return false;
                }

                string slotId = CreateUniqueId(GetSlotsRoot());
                slotDir = Path.Combine(GetSlotsRoot(), slotId);
                Directory.CreateDirectory(slotDir);

                CopyTopLevelSaveFiles(saveDir, slotDir);

                // Archive the frozen official checkpoint without changing live Continue
                // or reserializing combat that may have started during the settling delay.
                if (checkpoint != null)
                    SaveStorage.WriteAtomic(Path.Combine(slotDir, checkpoint.FileName), checkpoint.OuterJson);

                string continuePath = SaveStorage.ResolveContinue(slotDir, Path.GetFileName(DewSave.profileContinuePath));
                if (string.IsNullOrEmpty(continuePath) || !ValidateGameData(TryReadGameData(continuePath)))
                {
                    Directory.Delete(slotDir, true);
                    SetStatus(delegate { return Text("保存失败：没有找到可用的 Continue 数据。", "Save failed: no usable Continue data was found."); });
                    return false;
                }

                SaveSlotManifest manifest = BuildManifest(slotId, continuePath, name, tag, reason, nodeIndex);
                if (checkpoint != null) manifest.snapshotKind = "StageEntry";
                SaveStorage.WriteAtomic(Path.Combine(slotDir, ManifestFileName), JsonConvert.SerializeObject(manifest, Formatting.Indented));

                RefreshSlots();
                SelectSlot(slotId);
                SetStatus(delegate { return Text("已保存槽位：", "Saved slot: ") + manifest.name; });
                return true;
            }
            catch (Exception ex)
            {
                if (!string.IsNullOrEmpty(slotDir) && Directory.Exists(slotDir))
                {
                    try
                    {
                        Directory.Delete(slotDir, true);
                    }
                    catch
                    {
                    }
                }
                SetStatus(delegate { return Text("保存失败：", "Save failed: ") + ex.Message; });
                Debug.LogException(ex);
                return false;
            }
        }

        private void ForceAutoSaveNow()
        {
            if (!IsInActiveRun())
            {
                SetStatus(delegate { return Text("无法自动保存：当前不在游戏运行中。", "Cannot auto-save: there is no active run."); });
                return;
            }

            string runId = GetCurrentRunId();
            string name = Text("手动自动档 ", "Manual Auto-save ") + DateTime.Now.ToString("MM-dd HH:mm");
            if (CreateSnapshot(name, AutoSaveTag, "Forced", GetCurrentNodeIndex()))
            {
                PruneAutoSaves(runId);
            }
            ResetAutoSaveTimer();
        }

        private void PruneAutoSaves(string runId)
        {
            try
            {
                int keep = Mathf.Max(1, _config.autoSaveMaxSlots);
                List<SaveSlot> autoSlots = new List<SaveSlot>();
                for (int i = 0; i < _slots.Count; i++)
                {
                    if (IsAutoSlot(_slots[i]) && !_slots[i].manifest.isProtected && string.Equals(_slots[i].manifest.runId, runId, StringComparison.Ordinal))
                    {
                        autoSlots.Add(_slots[i]);
                    }
                }

                autoSlots.Sort(delegate (SaveSlot a, SaveSlot b)
                {
                    return string.CompareOrdinal(b.manifest.createdUtc, a.manifest.createdUtc);
                });

                int removed = 0;
                for (int i = keep; i < autoSlots.Count; i++)
                {
                    try
                    {
                        Directory.Delete(autoSlots[i].directory, true);
                        removed++;
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("[ShapeOfDreamsSaveManager] Prune auto-save failed: " + ex.Message);
                    }
                }

                if (removed > 0)
                {
                    RefreshSlots();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSaveManager] PruneAutoSaves error: " + ex.Message);
            }
        }

        private void ClearAutoSaves(bool currentRunOnly)
        {
            if (_hotLoadInProgress || (currentRunOnly && string.IsNullOrEmpty(GetCurrentRunId()))) return;
            int removed = 0;
            string runId = GetCurrentRunId();
            try
            {
                for (int i = _slots.Count - 1; i >= 0; i--)
                {
                    SaveSlot slot = _slots[i];
                    if (!IsAutoSlot(slot) || slot.manifest.isProtected)
                    {
                        continue;
                    }
                    if (currentRunOnly && !string.Equals(slot.manifest.runId, runId, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    try
                    {
                        Directory.Delete(slot.directory, true);
                        removed++;
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("[ShapeOfDreamsSaveManager] Clear auto-save failed: " + ex.Message);
                    }
                }

                _selectedIndex = -1;
                RefreshSlots();
                SetStatus(delegate { return Text("已清理", "Cleared ") + (currentRunOnly ? Text("当前局", "current-run") : Text("全部", "all")) + Text("自动存档：", " auto-saves: ") + removed.ToString() + Text(" 个。", "."); });
            }
            catch (Exception ex)
            {
                SetStatus(delegate { return Text("清理失败：", "Cleanup failed: ") + ex.Message; });
                Debug.LogException(ex);
            }
        }

        private void EnsureActiveSaveIsCurrent()
        {
            if (GameManager.softInstance != null && !GameManager.softInstance.IsEligibleForMidRunSave())
                throw new InvalidOperationException(Text("当前房间尚未通关或正在结算，暂不能安全保存。过关自动存档会保留下一关入口。", "This room is unfinished or resolving an event, so it cannot be saved safely yet. Stage auto-save preserves the next room's entry checkpoint."));
            if (GameManager.softInstance != null && !TrySerializeCurrentRunToContinueProfile())
                throw new InvalidOperationException(Text("未能保存当前进度，操作已取消。", "Could not save the current progress; the operation was cancelled."));
            DewSave.SaveProfileAll(true);
            VerifyContinueWritten();
        }

        private void RefreshTitleContinue()
        {
            try
            {
                int refreshed = TitleContinueRefresh.Refresh();
                Debug.Log("[ShapeOfDreamsSaveManager] Continue UI refreshed: " + refreshed);
                NotifyRuntimeUIChanged();
            }
            catch (Exception ex) { Debug.LogException(ex); }
        }

        private void VerifyContinueWritten()
        {
            // The official save API catches disk errors internally. Check the bytes
            // it actually wrote before accepting a snapshot or pruning older ones.
            string expected = DewSave.profileContinue == null ? null : DewSave.profileContinue.continueData;
            if (!File.Exists(DewSave.profileContinuePath))
            {
                if (string.IsNullOrEmpty(expected)) return;
                throw new IOException("Continue was not written to disk.");
            }
            string actual = (string)JObject.Parse(File.ReadAllText(DewSave.profileContinuePath)).SelectToken("root.continueData");
            if (!string.Equals(expected ?? "", actual ?? "", StringComparison.Ordinal))
                throw new IOException(Text("磁盘存档与当前进度不一致，请检查磁盘空间或文件权限。", "The disk save does not match current progress; check free space and file permissions."));
        }

        private bool TrySerializeCurrentRunToContinueProfile()
        {
            _capturingSnapshot = true;
            _captureError = null;
            try
            {
                GameManager gm = GameManager.softInstance;
                if (gm == null || !gm.IsEligibleForMidRunSave() || !gm.isServer)
                {
                    return false;
                }

                ZoneManager zone = ZoneManager.softInstance;
                if (zone == null || zone.isInRoomTransition || zone.currentNodeIndex < 0 ||
                    zone.currentNodeIndex >= zone.visitedNodesSaveData.Count) return false;
                List<string> participantIds = new List<string>();
                foreach (DewPlayer player in DewPlayer.gamePlayers)
                {
                    if (player == null || player.hero == null || string.IsNullOrEmpty(player.guid))
                        throw new InvalidOperationException("A participant has no ready hero; snapshot deferred.");
                    participantIds.Add(player.guid);
                }
                foreach (DewPlayer player in DewPlayer.allHumanPlayers)
                    if (player == null || !participantIds.Contains(player.guid))
                        throw new InvalidOperationException("A connected participant is not ready for a complete snapshot.");
                gm.CollectAllPlayersRejoinData();
                LoadNodeSettings settings = CreateCurrentLoadNodeSettings();
                DewPersistence.GameData data;
                int capturedNode = zone.currentNodeIndex;
                DewPersistence.RoomData previousRoom = zone.visitedNodesSaveData[capturedNode];
                try
                {
                    // Same ordering as the official mid-run save: include the
                    // current room before serializing the zone's cached room list.
                    zone.visitedNodesSaveData[capturedNode] = DewPersistence.SerializeRoomData();
                    data = DewPersistence.SerializeGameData(settings);
                    SnapshotContract.ValidateParty(JObject.Parse(DewPersistence.ToJson(data, null)), participantIds, true);
                    if (_captureError != null) throw new InvalidOperationException("Game serialization failed: " + _captureError);
                }
                finally { zone.visitedNodesSaveData[capturedNode] = previousRoom; }
                if (!ValidateGameData(data))
                {
                    return false;
                }

                if (DewSave.profileContinue == null)
                {
                    DewSave.profileContinue = new DewProfileContinue();
                }

                DewSave.profileContinue.continueData = DewPersistence.ToJson(data, null);
                if (DewSave.profileMain != null)
                {
                    DewSave.profileContinue.Validate();
                }
                DewSave.SaveProfileContinue(true);
                VerifyContinueWritten();
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSaveManager] Direct run serialization failed: " + ex.Message);
                return false;
            }
            finally { _capturingSnapshot = false; }
        }

        private LoadNodeSettings CreateCurrentLoadNodeSettings()
        {
            object settings = Activator.CreateInstance(typeof(LoadNodeSettings));
            ZoneManager zone = ZoneManager.softInstance;
            int currentNode = zone != null ? zone.currentNodeIndex : -1;

            SetMember(settings, "from", -1);
            SetMember(settings, "to", currentNode);
            SetMember(settings, "advanceTurn", false);
            SetMember(settings, "isSidetrackTransition", false);
            SetMember(settings, "newZoneNoAdvance", false);
            SetMember(settings, "isLoadingFromSave", true);
            SetMember(settings, "isTravelingRoom", false);
            SetMember(settings, "isTravelingZone", false);
            SetMember(settings, "isWhiteTransition", false);
            SetMember(settings, "dontDoRiftTransition", false);
            SetMember(settings, "dontStopLoading", false);

            return (LoadNodeSettings)settings;
        }

        private static void SetMember(object target, string name, object value)
        {
            Type type = target.GetType();
            FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field != null)
            {
                field.SetValue(target, value);
                return;
            }

            PropertyInfo prop = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (prop != null && prop.CanWrite)
            {
                prop.SetValue(target, value, null);
            }
        }

        private SaveSlotManifest BuildManifest(string slotId, string continuePath, string requestedName, string requestedTag, string reason, int nodeIndex)
        {
            SaveSlotManifest manifest = new SaveSlotManifest();
            manifest.formatVersion = 4;
            manifest.id = slotId;
            manifest.name = string.IsNullOrEmpty(requestedName) ? "Save " + slotId : requestedName;
            manifest.tag = NormalizeTag(requestedTag);
            manifest.createdUtc = DateTime.UtcNow.ToString("o");
            manifest.gameVersion = ReadGameVersion();
            manifest.profileGuid = DewSave.profileMain != null ? DewSave.profileMain.guid : "";
            manifest.runId = GameManager.softInstance != null ? GameManager.softInstance.runId : "";
            manifest.saveReason = string.IsNullOrEmpty(reason) ? "Manual" : reason;
            manifest.nodeIndex = nodeIndex;
            manifest.continueFileName = string.IsNullOrEmpty(continuePath) ? "" : Path.GetFileName(continuePath);
            manifest.continueSha256 = SaveStorage.Hash(continuePath);
            manifest.elapsedSeconds = 0;
            manifest.gameType = "";
            manifest.description = "";

            DewPersistence.GameData data = TryReadGameData(continuePath);
            if (data != null)
            {
                manifest.participantCount = data.players == null ? 0 : data.players.Count;
                manifest.completeRoomSnapshot = SnapshotContract.HasCompleteRoom(JObject.Parse(DewPersistence.ToJson(data, null)));
                manifest.elapsedSeconds = data.GetElapsedGameTimeSeconds();
                manifest.gameType = SafeString(delegate { return data.GetReadableGameType(); });
                manifest.description = SafeString(delegate { return data.GetReadableDescription(); });
            }

            return manifest;
        }

        private void LoadLatestSnapshot()
        {
            RefreshSlots();
            if (_slots.Count == 0)
            {
                SetStatus(delegate { return Text("尚无可用存档。", "No saves are available."); });
                return;
            }

            for (int i = 0; i < _slots.Count; i++)
            {
                SaveSlot slot = _slots[i];
                string profile = DewSave.profileMain == null ? "" : DewSave.profileMain.guid;
                if (!slot.isSafetyBackup && !string.IsNullOrEmpty(profile) && slot.manifest.profileGuid == profile)
                {
                    _selectedIndex = i;
                    LoadSelectedSnapshot(false);
                    return;
                }
            }
            SetStatus(delegate { return Text("当前档案没有可用存档。", "No saves are available for the current profile."); });
        }

        private void LoadSelectedSnapshot(bool applyInGame)
        {
            if (_selectedIndex < 0 || _selectedIndex >= _slots.Count)
            {
                SetStatus(delegate { return Text("请先选择一个槽位。", "Select a save slot first."); });
                return;
            }

            RestoreSnapshot(_slots[_selectedIndex], applyInGame);
        }

        private void RestoreSnapshot(SaveSlot slot, bool applyInGame, RestoreMode mode = RestoreMode.RebuildScene)
        {
            if (applyInGame)
            {
                if (!_confirmHotLoad || _connectedLoad == null || _hotLoadInProgress) return;
                _connectedLoad.Begin(slot, mode);
                return;
            }
            RestoreSnapshotCore(slot, false);
        }

        private void RestoreSnapshotCore(SaveSlot slot, bool applyInGame)
        {
            try
            {
                if (applyInGame && !_confirmHotLoad)
                {
                    SetStatus(delegate { return Text("请先确认所选的局内加载方式和存档。", "Confirm the selected in-game restore mode and save first."); });
                    return;
                }

                if (_hotLoadInProgress)
                {
                    SetStatus(delegate { return Text("局内加载已经在进行中，请稍等。", "An in-game load is already in progress. Please wait."); });
                    return;
                }

                string profile = DewSave.profileMain == null ? "" : DewSave.profileMain.guid;
                if (string.IsNullOrEmpty(profile) || !string.Equals(slot.manifest.profileGuid, profile, StringComparison.Ordinal))
                    throw new InvalidOperationException(Text("请先切换到此存档所属的游戏档案。", "Switch to the game profile that owns this save first."));
                if (!applyInGame && GameManager.softInstance != null)
                    throw new InvalidOperationException(Text("对局中请使用“局内加载”；设为继续游戏请先返回标题页。", "Use In-game Load during a run; return to the title screen before setting Continue."));

                if (applyInGame && !CanHotLoadSelected())
                {
                    string currentProfile = DewSave.profileMain == null ? "" : DewSave.profileMain.guid;
                    if (!string.IsNullOrEmpty(slot.manifest.profileGuid) && !string.IsNullOrEmpty(currentProfile) && !string.Equals(slot.manifest.profileGuid, currentProfile, StringComparison.Ordinal))
                    {
                        SetStatus(delegate { return Text("局内加载已阻止：该存档属于另一个游戏档案。", "In-game load blocked: this save belongs to another game profile."); });
                    }
                    else
                    {
                        SetStatus(delegate { return Text("局内加载不可用：请检查房主与当前会话状态。", "In-game loading is unavailable; check the host and current session state."); });
                    }
                    return;
                }

                if (applyInGame && ZoneManager.softInstance != null && ZoneManager.softInstance.isInRoomTransition)
                {
                    SetStatus(delegate { return Text("当前正在切换房间，请稳定后再加载。", "A room transition is in progress. Try loading again after it finishes."); });
                    return;
                }

                string continueFile = SaveStorage.ResolveContinue(slot.directory, slot.manifest.continueFileName);
                if (string.IsNullOrEmpty(continueFile))
                {
                    SetStatus(delegate { return Text("所选槽位没有 Continue 文件。", "The selected slot has no Continue file."); });
                    return;
                }

                DewPersistence.GameData data = TryReadGameData(continueFile);
                if (!string.IsNullOrEmpty(slot.manifest.continueSha256) &&
                    !string.Equals(SaveStorage.Hash(continueFile), slot.manifest.continueSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(Text("存档完整性校验失败，原进度未更改。", "Save integrity check failed; current progress was not changed."));
                if (data == null || !ValidateGameData(data))
                {
                    SetStatus(delegate { return Text("载入已取消：存档数据损坏或版本不兼容。", "Load cancelled: the save is damaged or incompatible with this game version."); });
                    return;
                }

                if (slot.manifest.snapshotKind == "StageEntry")
                    SnapshotContract.ValidateStageEntry(JObject.Parse(DewPersistence.ToJson(data, null)),
                        data.players.ConvertAll(delegate(DewPersistence.PlayerData player) { return player.playerGuid; }),
                        slot.manifest.runId, null, slot.manifest.nodeIndex);

                if (applyInGame && (DewNetworkManager.startSettings == null ||
                    data.isMultiplayer != (DewNetworkManager.startSettings.networkMode != DewNetworkMode.Singleplayer)))
                    throw new InvalidOperationException(Text("单人与联机存档切换请先返回标题页。", "Return to the title screen to switch between solo and co-op saves."));

                byte[] selectedBytes = File.ReadAllBytes(continueFile);
                if (applyInGame) ConnectedSessionHotLoad.ValidateRoster(data);
                EnsureActiveSaveIsCurrent();
                MakeSafetyBackup();
                byte[] previousBytes = File.Exists(DewSave.profileContinuePath) ? File.ReadAllBytes(DewSave.profileContinuePath) : null;
                DewProfileContinue previousProfile = DewSave.profileContinue;
                try
                {
                    // Refresh only Continue; reloading the entire profile during a run can reset unrelated progress.
                    JObject selectedOuter = JObject.Parse(System.Text.Encoding.UTF8.GetString(selectedBytes).TrimStart('\uFEFF'));
                    DewProfileContinue restored = DewPersistence.FromJson<DewProfileContinue>(selectedOuter["root"].ToString(), null);
                    if (restored == null) throw new InvalidDataException("Continue profile is missing.");
                    restored.continueData = DewPersistence.ToJson(data, null);
                    restored.Validate();
                    if (string.IsNullOrEmpty(restored.continueData)) throw new InvalidDataException("Continue validation failed.");
                    selectedOuter["root"]["continueData"] = restored.continueData;
                    SaveStorage.WriteAtomic(DewSave.profileContinuePath, selectedOuter.ToString(Formatting.Indented));
                    DewSave.profileContinue = restored;
                    VerifyContinueWritten();
                }
                catch
                {
                    DewSave.profileContinue = previousProfile;
                    if (previousBytes != null) SaveStorage.WriteAtomic(DewSave.profileContinuePath, previousBytes);
                    else if (File.Exists(DewSave.profileContinuePath)) File.Delete(DewSave.profileContinuePath);
                    throw;
                }

                if (applyInGame)
                {
                    if (_connectedLoad != null && _connectedLoad.StartSceneRestore(data, slot.manifest.name))
                    {
                        SetStatus(delegate { return (_connectedLoad.IsDirect
                            ? Text("正在直接恢复当前对局：", "Restoring directly into the current game: ")
                            : Text("正在保留联机连接并重建场景：", "Rebuilding the scene while keeping the party connected: ")) + slot.manifest.name; });
                    }
                    else
                    {
                        DewSave.profileContinue = previousProfile;
                        if (previousBytes != null) SaveStorage.WriteAtomic(DewSave.profileContinuePath, previousBytes);
                        else if (File.Exists(DewSave.profileContinuePath)) File.Delete(DewSave.profileContinuePath);
                        CaptureStageBaseline();
                        ResetAutoSaveTimer();
                        SetStatus(delegate { return Text("局内加载未启动，已还原加载前的继续游戏数据。", "In-game loading did not start; the previous Continue data was restored."); });
                    }
                }
                else
                {
                    RefreshTitleContinue();
                    bool hasCompleteRoom = slot.manifest.snapshotKind == "StageEntry" || SnapshotContract.HasCompleteRoom(JObject.Parse(DewPersistence.ToJson(data, null)));
                    SetStatus(delegate { return Text("已设为继续游戏：", "Set as Continue: ") + slot.manifest.name + Text("。关闭此窗口后选择“继续游戏”。", ". Close this window and choose Continue.") + (hasCompleteRoom ? "" :
                        Text(" 该旧档缺少房间快照，继续时房间可能重新生成。", " This legacy save lacks a room snapshot; its room may regenerate.")) +
                        (slot.manifest.snapshotKind == "StageEntry" ? Text(" 将从本关入口开始。", " Resumes at this room's entry.") :
                        slot.manifest.formatVersion == 3 && slot.manifest.saveReason == "Stage" ?
                        Text(" 此旧版过关档可能错误恢复为已通关房间，建议改用新版入口档。", " This older stage save may incorrectly restore an already-cleared room; prefer a new entry save.") : ""); });
                }
            }
            catch (Exception ex)
            {
                SetStatus(delegate { return Text("载入失败：", "Load failed: ") + ex.Message; });
                Debug.LogException(ex);
            }
        }

        private static bool ValidateGameData(DewPersistence.GameData data)
        {
            try
            {
                return data != null && data.Validate();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSaveManager] GameData validation failed: " + ex.Message);
                return false;
            }
        }

        private void CompleteHotLoad(int operationId, string slotName)
        {
            if (operationId != _hotLoadOperationId)
            {
                return;
            }

            SafeSessionHotLoadBridge.Release(operationId);
            _hotLoadInProgress = false;
            _sessionRestartHotLoad = false;
            _pendingHotLoadSlotName = "";
            _confirmHotLoad = false;
            CaptureStageBaseline();
            ResetAutoSaveTimer();
            StartCoroutine(RepairStatusEffectIconsAfterHotLoad(operationId));
            SetStatus(delegate { return Text("局内加载完成：", "In-game load complete: ") + slotName + Text("。房间已完整重建。", ". The room was fully rebuilt."); });
            if (_config.closeWindowAfterHotLoad)
            {
                _showWindow = false;
                HideRuntimeUI();
            }
        }

        private IEnumerator MonitorHotLoad(int operationId)
        {
            float startedAt = Time.unscaledTime;
            while (_hotLoadInProgress && operationId == _hotLoadOperationId && Time.unscaledTime - startedAt < HotLoadTimeoutSeconds)
            {
                yield return null;
            }

            if (_hotLoadInProgress && operationId == _hotLoadOperationId)
            {
                SafeSessionHotLoadBridge.Release(operationId);
                _hotLoadInProgress = false;
                _sessionRestartHotLoad = false;
                _pendingHotLoadSlotName = "";
                CaptureStageBaseline();
                StartCoroutine(RepairStatusEffectIconsAfterHotLoad(operationId));
                SetStatus(delegate { return Text("会话重建等待超时。请确认场景状态；必要时回标题页用 Continue 恢复。", "Session rebuild timed out. Check the scene state; return to the title screen and use Continue if recovery is needed."); });
            }
        }

        private IEnumerator RepairStatusEffectIconsAfterHotLoad(int operationId)
        {
            int removed = 0;

            yield return null;
            if (operationId != _hotLoadOperationId)
            {
                yield break;
            }
            removed += StatusEffectIconGuard.RepairAll();

            yield return new WaitForSecondsRealtime(0.25f);
            if (operationId != _hotLoadOperationId)
            {
                yield break;
            }
            removed += StatusEffectIconGuard.RepairAll();

            yield return new WaitForSecondsRealtime(0.75f);
            if (operationId != _hotLoadOperationId)
            {
                yield break;
            }
            removed += StatusEffectIconGuard.RepairAll();

            if (removed > 0)
            {
                Debug.Log("[ShapeOfDreamsSaveManager] Removed " + removed.ToString() +
                    " stale or duplicate status-effect icon(s) after hot-load.");
            }
        }

        private DewPersistence.GameData TryReadGameData(string continueFile)
        {
            try
            {
                if (string.IsNullOrEmpty(continueFile) || !File.Exists(continueFile))
                {
                    return null;
                }

                JObject outer = JObject.Parse(File.ReadAllText(continueFile));
                JToken root = outer["root"];
                if (root == null || root["continueData"] == null)
                {
                    return null;
                }

                string continueJson = root["continueData"].Value<string>();
                if (string.IsNullOrEmpty(continueJson))
                {
                    return null;
                }

                return DewPersistence.FromJson<DewPersistence.GameData>(continueJson, null);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSaveManager] Failed to read game data: " + ex.Message);
                return null;
            }
        }

        private void DeleteSelectedSnapshot()
        {
            if (_hotLoadInProgress) return;
            if (_selectedIndex < 0 || _selectedIndex >= _slots.Count)
            {
                SetStatus(delegate { return Text("请先选择一个槽位。", "Select a save slot first."); });
                return;
            }

            if (!_confirmDelete)
            {
                SetStatus(delegate { return Text("请先勾选删除确认。", "Confirm deletion first."); });
                return;
            }

            try
            {
                SaveSlot slot = _slots[_selectedIndex];
                if (slot.isSafetyBackup || slot.manifest.isProtected)
                    throw new InvalidOperationException(Text("请先取消保护；安全备份由保留上限管理。", "Unprotect the save first; safety backups are managed by their retention limit."));
                string dir = slot.directory;
                string label = slot.manifest != null ? slot.manifest.name : Path.GetFileName(dir);
                Directory.Delete(dir, true);
                _selectedIndex = -1;
                _confirmDelete = false;
                RefreshSlots();
                SetStatus(delegate { return Text("已删除槽位：", "Deleted slot: ") + label; });
            }
            catch (Exception ex)
            {
                SetStatus(delegate { return Text("删除失败：", "Delete failed: ") + ex.Message; });
                Debug.LogException(ex);
            }
        }

        private void ToggleSelectedProtection()
        {
            SaveSlot slot = GetSelectedSlot();
            if (slot == null || slot.isSafetyBackup || _hotLoadInProgress) return;
            bool wasProtected = slot.manifest.isProtected;
            try
            {
                slot.manifest.isProtected = !wasProtected;
                SaveStorage.WriteAtomic(Path.Combine(slot.directory, ManifestFileName), JsonConvert.SerializeObject(slot.manifest, Formatting.Indented));
                RefreshSlots();
                SetStatus(delegate { return !wasProtected ? Text("已保护：自动清理和删除会保留此存档。", "Protected: this save is kept during cleanup and deletion.")
                    : Text("已取消保护。", "Save protection removed."); });
            }
            catch (Exception ex)
            {
                slot.manifest.isProtected = wasProtected;
                SetStatus(delegate { return Text("无法更新存档保护：", "Could not update save protection: ") + ex.Message; });
            }
        }

        private void RefreshSlots()
        {
            string selectedId = GetSelectedSlot() == null || GetSelectedSlot().manifest == null ? "" : GetSelectedSlot().manifest.id;
            _slots.Clear();
            _selectedIndex = -1;

            try
            {
                HashSet<string> seenDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string root = GetSlotsRoot();
                Directory.CreateDirectory(root);
                string[] dirs = Directory.GetDirectories(root);
                for (int i = 0; i < dirs.Length; i++)
                {
                    seenDirectories.Add(dirs[i]);
                    SaveSlot slot = ReadSlot(dirs[i]);
                    if (slot != null)
                    {
                        _slots.Add(slot);
                    }
                }
                string safetyRoot = GetSafetyRoot();
                if (Directory.Exists(safetyRoot))
                {
                    foreach (string dir in Directory.GetDirectories(safetyRoot))
                    {
                        seenDirectories.Add(dir);
                        SaveSlot backup = ReadSlot(dir);
                        if (backup == null) continue;
                        backup.isSafetyBackup = true;
                        backup.manifest.id = "backup:" + Path.GetFileName(dir);
                        backup.manifest.tag = "Backup";
                        _slots.Add(backup);
                    }
                }

                foreach (string cachedDirectory in new List<string>(_slotMetadataCache.Keys))
                    if (!seenDirectories.Contains(cachedDirectory)) _slotMetadataCache.Remove(cachedDirectory);

                _slots.Sort(delegate (SaveSlot a, SaveSlot b)
                {
                    return string.CompareOrdinal(b.manifest.createdUtc, a.manifest.createdUtc);
                });

                if (!string.IsNullOrEmpty(selectedId))
                {
                    SelectSlot(selectedId);
                }

                _lastRefreshTime = Time.unscaledTime;
                NotifyRuntimeUIChanged();
            }
            catch (Exception ex)
            {
                SetStatus(delegate { return Text("刷新失败：", "Refresh failed: ") + ex.Message; });
                Debug.LogException(ex);
            }
        }

        private void RefreshSlotsFromDisk()
        {
            _slotMetadataCache.Clear();
            RefreshSlots();
        }

        private sealed class SlotMetadataCacheEntry
        {
            internal long manifestLength;
            internal DateTime manifestWrittenUtc;
            internal DateTime directoryWrittenUtc;
            internal long continueLength;
            internal DateTime continueWrittenUtc;
            internal SaveSlot slot;
        }

        private void ReloadAllMods()
        {
            if (_hotLoadInProgress || SafeSessionHotLoadBridge.IsArmed) return;
            if (!_confirmModReload)
            {
                SetStatus(delegate { return Text("请先勾选 Mod 重载风险确认。", "Confirm the mod-reload warning first."); });
                return;
            }

            Type dewModType = FindLoadedType("DewMod");
            if (dewModType == null)
            {
                SetStatus(delegate { return Text("找不到 DewMod 类型，无法重载。", "DewMod type was not found, so mods cannot be reloaded."); });
                return;
            }

            if (InvokeStaticNoArg(dewModType, "ReloadFromActiveMods") ||
                InvokeStaticNoArg(dewModType, "Reload") ||
                InvokeStaticNoArg(dewModType, "LoadActiveMods"))
            {
                SetStatus(delegate { return Text("已请求重载全部 Mod。", "Requested reload of all mods."); });
                return;
            }

            SetStatus(delegate { return Text("当前游戏版本没有可调用的 Mod 重载入口。", "This game version has no callable mod-reload entry point."); });
        }

        private SaveSlot ReadSlot(string dir)
        {
            try
            {
            string manifestPath = Path.Combine(dir, ManifestFileName);
            FileInfo manifestInfo = new FileInfo(manifestPath);
            DateTime directoryWrittenUtc = Directory.GetLastWriteTimeUtc(dir);
            SlotMetadataCacheEntry cached;
            if (manifestInfo.Exists && _slotMetadataCache.TryGetValue(dir, out cached) &&
                cached.manifestLength == manifestInfo.Length && cached.manifestWrittenUtc == manifestInfo.LastWriteTimeUtc &&
                cached.directoryWrittenUtc == directoryWrittenUtc)
            {
                FileInfo payload = new FileInfo(Path.Combine(dir, cached.slot.manifest.continueFileName));
                if (payload.Exists && payload.Length == cached.continueLength && payload.LastWriteTimeUtc == cached.continueWrittenUtc)
                    return cached.slot;
            }
            _slotMetadataCache.Remove(dir);
            SaveSlotManifest manifest = null;
            if (File.Exists(manifestPath))
            {
                try
                {
                    manifest = JsonConvert.DeserializeObject<SaveSlotManifest>(File.ReadAllText(manifestPath));
                }
                catch
                {
                    manifest = null;
                }
            }

            bool cacheable = manifest != null && !string.IsNullOrEmpty(manifest.profileGuid);
            if (manifest == null)
            {
                DirectoryInfo info = new DirectoryInfo(dir);
                manifest = new SaveSlotManifest();
                manifest.id = info.Name;
                manifest.name = info.Name;
                manifest.tag = "Legacy";
                manifest.createdUtc = info.CreationTimeUtc.ToString("o");
                manifest.continueFileName = Path.GetFileName(FindContinueFile(dir));
                manifest.description = "";
                manifest.gameType = "";
            }
            else
            {
                DirectoryInfo info = new DirectoryInfo(dir);
                if (string.IsNullOrEmpty(manifest.id))
                {
                    manifest.id = info.Name;
                }
                if (string.IsNullOrEmpty(manifest.name))
                {
                    manifest.name = info.Name;
                }
                if (string.IsNullOrEmpty(manifest.createdUtc))
                {
                    manifest.createdUtc = info.CreationTimeUtc.ToString("o");
                }
                if (string.IsNullOrEmpty(manifest.tag))
                {
                    manifest.tag = "Legacy";
                }
            }

            SaveSlot slot = new SaveSlot();
            // The physical directory is the stable identity, not editable metadata.
            manifest.id = Path.GetFileName(dir);
            string continueFile = SaveStorage.ResolveContinue(dir, manifest.continueFileName);
            if (string.IsNullOrEmpty(continueFile)) return null;
            manifest.continueFileName = Path.GetFileName(continueFile);
            if (string.IsNullOrEmpty(manifest.profileGuid))
            {
                string profileName = Path.GetFileName(continueFile).Replace("r_continue", "r_profile");
                string profilePath = Path.Combine(dir, profileName);
                if (File.Exists(profilePath))
                    manifest.profileGuid = (string)JObject.Parse(File.ReadAllText(profilePath)).SelectToken("root.guid") ?? "";
            }
            slot.directory = dir;
            slot.manifest = manifest;
            // Legacy metadata may derive its profile identity from another file;
            // keep that fallback live rather than caching an incomplete identity.
            if (manifestInfo.Exists && cacheable)
            {
                FileInfo payload = new FileInfo(continueFile);
                _slotMetadataCache[dir] = new SlotMetadataCacheEntry
                {
                    manifestLength = manifestInfo.Length,
                    manifestWrittenUtc = manifestInfo.LastWriteTimeUtc,
                    directoryWrittenUtc = directoryWrittenUtc,
                    continueLength = payload.Length,
                    continueWrittenUtc = payload.LastWriteTimeUtc,
                    slot = slot
                };
            }
            return slot;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSaveManager] Skipped unreadable slot " + Path.GetFileName(dir) + ": " + ex.Message);
                return null;
            }
        }

        private void SelectSlot(string slotId)
        {
            _selectedIndex = -1;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].manifest.id == slotId)
                {
                    _selectedIndex = i;
                    return;
                }
            }
        }

        private void CopyTopLevelSaveFiles(string saveDir, string slotDir)
        {
            string[] files = Directory.GetFiles(saveDir);
            for (int i = 0; i < files.Length; i++)
            {
                string file = files[i];
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext != ".json" && ext != ".vdf")
                {
                    continue;
                }

                string dest = Path.Combine(slotDir, Path.GetFileName(file));
                File.Copy(file, dest, true);
            }
        }

        private static string CreateUniqueId(string root)
        {
            string baseId = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff");
            string candidate = baseId;
            int suffix = 1;
            while (Directory.Exists(Path.Combine(root, candidate)))
            {
                candidate = baseId + "_" + suffix.ToString();
                suffix++;
            }
            return candidate;
        }

        private void MakeSafetyBackup()
        {
            string saveDir = GetSaveDirectory();
            if (string.IsNullOrEmpty(saveDir))
            {
                throw new InvalidOperationException("The save directory is unavailable; no backup was created.");
            }

            Directory.CreateDirectory(GetSafetyRoot());
            string backupDir = Path.Combine(GetSafetyRoot(), CreateUniqueId(GetSafetyRoot()));
            Directory.CreateDirectory(backupDir);
            try
            {
                CopyTopLevelSaveFiles(saveDir, backupDir);
                string current = SaveStorage.ResolveContinue(backupDir, Path.GetFileName(DewSave.profileContinuePath));
                if (!string.IsNullOrEmpty(current))
                {
                    SaveSlotManifest manifest = BuildManifest(Path.GetFileName(backupDir), current,
                        Text("加载前备份 ", "Before Load ") + DateTime.Now.ToString("MM-dd HH:mm:ss"), "Backup", "Backup", GetCurrentNodeIndex());
                    SaveStorage.WriteAtomic(Path.Combine(backupDir, ManifestFileName), JsonConvert.SerializeObject(manifest, Formatting.Indented));
                }
            }
            catch
            {
                Directory.Delete(backupDir, true);
                throw;
            }
            PruneSafetyBackups();
            RefreshSlots();
        }

        private void PruneSafetyBackups()
        {
            try
            {
                string root = GetSafetyRoot();
                if (!Directory.Exists(root))
                {
                    return;
                }

                string[] dirs = Directory.GetDirectories(root);
                Array.Sort(dirs, delegate (string a, string b)
                {
                    return string.CompareOrdinal(b, a);
                });

                int keep = Mathf.Clamp(_config.safetyBackupMaxSlots, 1, 30);
                for (int i = keep; i < dirs.Length; i++)
                {
                    try
                    {
                        Directory.Delete(dirs[i], true);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("[ShapeOfDreamsSaveManager] Prune safety backup failed: " + ex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSaveManager] PruneSafetyBackups error: " + ex.Message);
            }
        }

        private string FindContinueFile(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                return "";
            }

            return SaveStorage.ResolveContinue(dir, null);
        }

        private string GetSaveDirectory()
        {
            if (string.IsNullOrEmpty(DewSave.profileContinuePath))
            {
                return "";
            }

            return Path.GetDirectoryName(DewSave.profileContinuePath);
        }

        private string GetManagerRoot()
        {
            string saveDir = GetSaveDirectory();
            if (string.IsNullOrEmpty(saveDir))
            {
                saveDir = Application.persistentDataPath;
            }

            return Path.Combine(saveDir, ManagerFolderName);
        }

        private string GetSlotsRoot()
        {
            return Path.Combine(GetManagerRoot(), SlotsFolderName);
        }

        private string GetSafetyRoot()
        {
            return Path.Combine(GetManagerRoot(), SafetyFolderName);
        }

        private string GetConfigPath()
        {
            return Path.Combine(GetManagerRoot(), ConfigFileName);
        }

        private void EnsureConfigLocation()
        {
            // Mods may awaken before DewSave selects QuickSave/the active profile.
            // Do not let temporary startup defaults replace the user's real settings.
            if (string.IsNullOrEmpty(GetSaveDirectory())) return;
            string path = GetConfigPath();
            if (string.Equals(path, _loadedConfigPath, StringComparison.OrdinalIgnoreCase)) return;
            if (File.Exists(path)) LoadConfig();
            else
            {
                _loadedConfigPath = path;
                SaveConfig();
            }
            SyncSettingsText();
            ResetAutoSaveTimer();
            RefreshSlots();
        }

        private void LoadConfig()
        {
            _loadedConfigPath = GetConfigPath();
            try
            {
                Directory.CreateDirectory(GetManagerRoot());
                string path = GetConfigPath();
                if (!File.Exists(path))
                {
                    _config = new ManagerConfig();
                    SaveConfig();
                    return;
                }

                ManagerConfig parsed = JsonConvert.DeserializeObject<ManagerConfig>(File.ReadAllText(path));
                if (parsed == null)
                {
                    parsed = new ManagerConfig();
                }

                if (parsed.autoSaveIntervalMinutes <= 0)
                {
                    parsed.autoSaveIntervalMinutes = 5;
                }
                if (parsed.autoSaveMaxSlots <= 0)
                {
                    parsed.autoSaveMaxSlots = 5;
                }
                parsed.autoSaveIntervalMinutes = Mathf.Clamp(parsed.autoSaveIntervalMinutes, 1, 120);
                parsed.autoSaveMaxSlots = Mathf.Clamp(parsed.autoSaveMaxSlots, 1, 50);
                parsed.safetyBackupMaxSlots = Mathf.Clamp(parsed.safetyBackupMaxSlots, 1, 30);

                _config = parsed;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSaveManager] LoadConfig failed: " + ex.Message);
                _config = new ManagerConfig();
            }
        }

        private bool SaveConfig()
        {
            try
            {
                // Save back to the file actually loaded. During startup/shutdown the
                // game's active profile path can change before the next Update.
                string path = _loadedConfigPath ?? GetConfigPath();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                SaveStorage.WriteAtomic(path, JsonConvert.SerializeObject(_config, Formatting.Indented));
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSaveManager] SaveConfig failed: " + ex.Message);
                SetStatus(delegate { return Text("设置未保存：", "Settings were not saved: ") + ex.Message; });
                return false;
            }
        }

        private string ReadGameVersion()
        {
            try
            {
                string gameRoot = Directory.GetParent(Application.dataPath).FullName;
                string versionPath = Path.Combine(gameRoot, "version.txt");
                if (File.Exists(versionPath))
                {
                    return File.ReadAllText(versionPath).Trim();
                }
            }
            catch
            {
            }

            return "";
        }

        private void SetStatus(Func<string> render)
        {
            _statusMessage = SaveManagerLocalization.Capture(render);
            string text = _status;
            NotifyRuntimeUIChanged();
            Debug.Log("[ShapeOfDreamsSaveManager] " + text);
        }

        private delegate string StringGetter();

        private static string SafeString(StringGetter getter)
        {
            try
            {
                string value = getter();
                return value == null ? "" : value;
            }
            catch
            {
                return "";
            }
        }

        private static string NormalizeTag(string tag)
        {
            if (string.IsNullOrEmpty(tag))
            {
                return "Custom";
            }

            return tag.Trim();
        }

        internal static string Text(string zh, string en)
        {
            return SaveManagerLocalization.Text(zh, en);
        }

        private static Type FindLoadedType(string fullName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType(fullName, false);
                if (type != null)
                {
                    return type;
                }
            }

            return null;
        }

        private bool InvokeStaticNoArg(Type type, string methodName)
        {
            object result = InvokeStaticNoArgWithResult(type, methodName);
            return result != Missing.Value;
        }

        private object InvokeStaticNoArgWithResult(Type type, string methodName)
        {
            try
            {
                if (type == null)
                {
                    return Missing.Value;
                }

                MethodInfo method = type.GetMethod(methodName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (method == null || method.GetParameters().Length != 0)
                {
                    return Missing.Value;
                }

                object result = method.Invoke(null, null);
                HandleInvocationResult(result);
                return result;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSaveManager] Static call failed: " + methodName + " - " + ex.Message);
                return Missing.Value;
            }
        }

        private void HandleInvocationResult(object result)
        {
            IEnumerator routine = result as IEnumerator;
            if (routine != null)
            {
                StartCoroutine(routine);
            }
        }

        private static object GetStaticPropertyValue(Type type, string propertyName)
        {
            try
            {
                PropertyInfo prop = type.GetProperty(propertyName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                return prop == null ? null : prop.GetValue(null, null);
            }
            catch
            {
                return null;
            }
        }

        private static bool InvokeOptionalNoArg(object target, string methodName)
        {
            try
            {
                if (target == null)
                {
                    return false;
                }

                MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (method == null || method.GetParameters().Length != 0)
                {
                    return false;
                }

                method.Invoke(target, null);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSaveManager] Optional no-arg call failed: " + methodName + " - " + ex.Message);
                return false;
            }
        }

        private static void InvokeOptional(object target, string methodName, object arg)
        {
            try
            {
                if (target == null)
                {
                    return;
                }

                MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (method == null)
                {
                    return;
                }

                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length == 0)
                {
                    method.Invoke(target, null);
                }
                else if (parameters.Length == 1)
                {
                    method.Invoke(target, new object[] { arg });
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSaveManager] Optional call failed: " + methodName + " - " + ex.Message);
            }
        }

    }

    [HarmonyPatch(typeof(GameManager), "OnStart")]
    internal static class SaveManagerGameStartPatch
    {
        private static void Postfix()
        {
            ShapeOfDreamsSaveManager manager = ShapeOfDreamsSaveManager.Instance;
            if (manager != null)
            {
                manager.NotifyRunStarted();
            }
        }
    }

    [HarmonyPatch(typeof(ZoneManager), "InvokeOnZoneLoaded")]
    internal static class SaveManagerZoneLoadedPatch
    {
        private static void Postfix(EventInfoLoadZone __0)
        {
            ShapeOfDreamsSaveManager manager = ShapeOfDreamsSaveManager.Instance;
            if (manager != null)
            {
                LoadNodeSettings settings = ZoneManager.softInstance == null ? null : ZoneManager.softInstance.lastLoadNodeSettings;
                manager.NotifyProgressLoaded(__0.isLoadingFromSave, settings != null && settings.advanceTurn);
            }
        }
    }

    [HarmonyPatch(typeof(ZoneManager), "InvokeOnRoomLoaded")]
    internal static class SaveManagerRoomLoadedPatch
    {
        private static void Postfix(EventInfoLoadRoom __0)
        {
            ShapeOfDreamsSaveManager manager = ShapeOfDreamsSaveManager.Instance;
            if (manager != null)
            {
                LoadNodeSettings settings = ZoneManager.softInstance == null ? null : ZoneManager.softInstance.lastLoadNodeSettings;
                manager.NotifyProgressLoaded(__0.isLoadingFromSave, settings != null && settings.advanceTurn);
                manager.NotifyHotLoadRoomReady(__0.isLoadingFromSave);
            }
        }
    }

    public class SaveSlot
    {
        public string directory;
        public SaveSlotManifest manifest;
        public bool isSafetyBackup;
        private string summaryLanguage;
        private string localizedGameType;
        private string localizedDescription;

        private void RefreshSummaryLanguage()
        {
            string language = SaveManagerLocalization.GameLanguage;
            if (summaryLanguage == language) return;
            summaryLanguage = language;
            localizedGameType = manifest.gameType;
            localizedDescription = manifest.description;
            try
            {
                string path = SaveStorage.ResolveContinue(directory, manifest.continueFileName);
                if (string.IsNullOrEmpty(path)) return;
                // Read presentation data only. Never apply, rewrite or rename an existing save.
                JObject outer = JObject.Parse(File.ReadAllText(path));
                JToken root = outer["root"];
                string json = root == null ? null : (string)root["continueData"];
                if (string.IsNullOrEmpty(json)) return;
                DewPersistence.GameData data = DewPersistence.FromJson<DewPersistence.GameData>(json, null);
                if (data == null) return;
                localizedGameType = data.GetReadableGameType();
                localizedDescription = data.GetReadableDescription();
            }
            catch { /* Old/unreadable saves retain their original readable summary. */ }
        }

        public string GetListLabel()
        {
            RefreshSummaryLanguage();
            string elapsed = manifest.elapsedSeconds > 0 ? FormatTime(manifest.elapsedSeconds) : "";
            string tag = manifest.GetDisplayTag();
            string line1 = (manifest.isProtected ? "★ " : "") + "[" + tag + "] " + manifest.name + "  " + FormatDate(manifest.createdUtc);
            string line2 = localizedGameType;
            if (manifest.participantCount > 0)
                line2 += "  ·  " + manifest.participantCount.ToString() + ShapeOfDreamsSaveManager.Text(" 人", " players");
            if (manifest.nodeIndex >= 0)
            {
                string node = ShapeOfDreamsSaveManager.Text("第 ", "Node ") + (manifest.nodeIndex + 1).ToString() + ShapeOfDreamsSaveManager.Text(" 节点", "");
                line2 = string.IsNullOrEmpty(line2) ? node : node + "  ·  " + line2;
            }
            if (!string.IsNullOrEmpty(elapsed))
            {
                line2 = string.IsNullOrEmpty(line2) ? elapsed : line2 + "  ·  " + elapsed;
            }
            if (!string.IsNullOrEmpty(localizedDescription))
            {
                line2 = string.IsNullOrEmpty(line2) ? localizedDescription : line2 + "\n" + localizedDescription;
            }
            return line1 + "\n" + line2;
        }

        private static string FormatDate(string createdUtc)
        {
            return SaveManagerLocalization.FormatDate(createdUtc);
        }

        private static string FormatTime(int seconds)
        {
            TimeSpan span = TimeSpan.FromSeconds(seconds);
            return ((int)span.TotalHours).ToString("00") + ":" + span.Minutes.ToString("00") + ":" + span.Seconds.ToString("00");
        }
    }

    public class SaveSlotManifest
    {
        public int participantCount;
        public bool completeRoomSnapshot;
        public string snapshotKind;
        public int formatVersion;
        public string id;
        public string name;
        public string tag;
        public string createdUtc;
        public string gameVersion;
        public string profileGuid;
        public string runId;
        public string saveReason = "Manual";
        public int nodeIndex = -1;
        public string continueFileName;
        public string continueSha256;
        public bool isProtected;
        public int elapsedSeconds;
        public string gameType;
        public string description;

        public string GetDisplayTag()
        {
            if (string.Equals(tag, "Manual", StringComparison.OrdinalIgnoreCase))
                return ShapeOfDreamsSaveManager.Text("手动", "Manual");
            if (string.Equals(tag, "Custom", StringComparison.OrdinalIgnoreCase))
                return ShapeOfDreamsSaveManager.Text("自定义", "Custom");
            if (string.Equals(tag, "Backup", StringComparison.OrdinalIgnoreCase))
                return ShapeOfDreamsSaveManager.Text("安全备份", "Safety Backup");
            if (string.Equals(tag, "Auto", StringComparison.OrdinalIgnoreCase))
            {
                return ShapeOfDreamsSaveManager.Text("自动", "Auto");
            }
            if (string.Equals(tag, "Quick", StringComparison.OrdinalIgnoreCase))
            {
                return ShapeOfDreamsSaveManager.Text("快速", "Quick");
            }
            if (string.Equals(tag, "Solo", StringComparison.OrdinalIgnoreCase))
            {
                return ShapeOfDreamsSaveManager.Text("单人", "Solo");
            }
            if (string.Equals(tag, "Coop", StringComparison.OrdinalIgnoreCase))
            {
                return ShapeOfDreamsSaveManager.Text("联机", "Co-op");
            }
            if (string.Equals(tag, "Console", StringComparison.OrdinalIgnoreCase))
            {
                return ShapeOfDreamsSaveManager.Text("控制台", "Console");
            }
            if (string.Equals(tag, "Legacy", StringComparison.OrdinalIgnoreCase))
            {
                return ShapeOfDreamsSaveManager.Text("旧版", "Legacy");
            }
            return string.IsNullOrEmpty(tag) ? ShapeOfDreamsSaveManager.Text("自定义", "Custom") : tag;
        }
    }

    public class ManagerConfig
    {
        public bool autoSaveOnStageClear = true;
        public bool autoSaveEnabled = false;
        public int autoSaveIntervalMinutes = 5;
        public int autoSaveMaxSlots = 8;
        public int safetyBackupMaxSlots = 10;
        public bool closeWindowAfterHotLoad = true;
    }
}
