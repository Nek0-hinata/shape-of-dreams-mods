using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using ShapeOfDreamsSaveManager.Capture;
using ShapeOfDreamsSaveManager.Core;
using ShapeOfDreamsSaveManager.Patches;
using ShapeOfDreamsSaveManager.Recovery;
using ShapeOfDreamsSaveManager.UI;

namespace ShapeOfDreamsSaveManager
{
    public sealed class ShapeOfDreamsSaveManager : ModBehaviour
    {
        private static MethodInfo _isHostingCrossPlayMethod;
        private static bool _isHostingCrossPlayResolved;

        internal static ShapeOfDreamsSaveManager Instance { get; private set; }

        internal ArchiveStore Store { get; private set; }
        internal SnapshotCaptureService Capture { get; private set; }
        internal SessionRecoveryService Recovery { get; private set; }
        internal WipeRecoveryService WipeRecovery { get; private set; }
        internal WipeCountdownOverlay WipeOverlay { get; private set; }
        internal PatchHost Patches { get; private set; }
        internal MenuInjection Menus { get; private set; }
        internal SaveManagerWindow Window { get; private set; }

        private readonly object _dispatchLock = new object();
        private readonly Queue<Action> _mainThreadQueue = new Queue<Action>();
        private LocalizedText _statusText;
        private string _gameVersion = "";
        private string _boundSaveDir = "";

        internal int StatusVersion { get; private set; }

        internal bool IsActiveRecoveryEnabled
        {
            get { return Store != null && Store.ConfigSnapshot.EnableActiveRecovery; }
        }

        internal string CurrentStatus
        {
            get { return _statusText == null ? I18n.T("status.ready") : _statusText.Value; }
        }

        internal static bool IsHostingCrossPlayLobby()
        {
            try
            {
                if (!_isHostingCrossPlayResolved)
                {
                    _isHostingCrossPlayResolved = true;
                    _isHostingCrossPlayMethod = typeof(DewMod).GetMethod(
                        "IsHostingCrossPlayLobby",
                        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                }
                if (_isHostingCrossPlayMethod != null && _isHostingCrossPlayMethod.GetParameters().Length == 0)
                {
                    object result = _isHostingCrossPlayMethod.Invoke(null, null);
                    if (result is bool) return (bool)result;
                }
            }
            catch
            {
            }
            return false;
        }

        internal static bool IsHostingLobby()
        {
            try
            {
                LobbyManager lm = ManagerBase<LobbyManager>.softInstance;
                return lm != null && lm.isLobbyLeader;
            }
            catch
            {
                return false;
            }
        }

        private void Awake()
        {
            Instance = this;
            if (instance != null)
            {
                instance.isAlteringGameplay = false;
            }

            I18n.LanguageProvider = ReadGameLanguage;
            _gameVersion = ReadGameVersion();

            Store = new ArchiveStore(EnqueueMainThread);
            Recovery = new SessionRecoveryService(this, Store, SetStatus, OnRestoreCompleted, GetGameVersion);
            WipeRecovery = new WipeRecoveryService(this, Store, Recovery, SetStatus, mod == null ? "" : mod.path);
            WipeOverlay = new WipeCountdownOverlay(this);
            Capture = new SnapshotCaptureService(Store, IsRecoveryLocked, SetStatus, GetGameVersion);
            Window = new SaveManagerWindow(this);
            Menus = new MenuInjection(delegate { Window.Open(); });
            Patches = new PatchHost("com.yemengqi.shapeofdreams.savemanager.v2");

            int failedCaps = Patches.InstallPassive();
            Menus.Initialize();
            DewSave.onSettingsChanged += OnGameSettingsChanged;

            RegisterCommand("CmdSave", "sod_save", "cmd.save");
            RegisterCommand("CmdSaveNamed", "sod_save_named", "cmd.save_named");
            RegisterCommand("CmdLoadLatest", "sod_load_latest", "cmd.load_latest");
            RegisterCommand("CmdList", "sod_saves", "cmd.list");
            RegisterCommand("CmdAutoSave", "sod_autosave", "cmd.autosave");
            RegisterCommand("CmdExportLatest", "sod_export_latest", "cmd.export_latest");

            EnsureStoreBound();
            failedCaps += SyncGameplayAlteringState(false);
            SetStatus(I18n.FromKey("status.ready"));
            Debug.Log(string.Format(
                "[Dreamtrace] v2.1.0 loaded (isAlteringGameplay={0}, activeRecoveryPatched={1}, degradedCapabilities={2}, game={3}).",
                IsActiveRecoveryEnabled,
                Patches.IsActiveRecoveryPatched,
                failedCaps,
                _gameVersion));
        }

        private void OnDestroy()
        {
            DewSave.onSettingsChanged -= OnGameSettingsChanged;
            if (WipeOverlay != null) WipeOverlay.Dispose();
            if (Window != null) Window.Dispose();
            if (Menus != null) Menus.Dispose();
            if (WipeRecovery != null) WipeRecovery.Dispose();
            if (Recovery != null) Recovery.Dispose();
            if (Store != null) Store.Dispose();
            if (Patches != null) Patches.Dispose();
            if (Instance == this) Instance = null;
            Debug.Log("[Dreamtrace] v2.1.0 unloaded.");
        }

        private void Update()
        {
            DrainMainThreadQueue();
            EnsureStoreBound();

            bool overlayActive = WipeOverlay != null && WipeOverlay.IsVisible;
            bool blockHotkeys = overlayActive || (Window != null && (Window.IsDialogOpen || Window.IsInputFocused));
            if (Input.GetKeyDown(KeyCode.F9) && Window != null && !Window.IsInputFocused && !overlayActive)
            {
                Window.Toggle();
            }
            if (Input.GetKeyDown(KeyCode.F5) && !blockHotkeys)
            {
                QuickSave();
            }
            if (Input.GetKeyDown(KeyCode.F8) && !blockHotkeys && SessionRecoveryService.IsTitleScreen())
            {
                LoadLatestOnTitle();
            }

            if (Capture != null) Capture.Tick();
            if (Recovery != null) Recovery.Tick();
            if (WipeRecovery != null) WipeRecovery.Tick();
            if (Window != null) Window.Tick();
            if (WipeOverlay != null) WipeOverlay.Tick();
        }

        internal void SetStatus(LocalizedText message)
        {
            _statusText = message;
            StatusVersion++;
            if (Window != null) Window.MarkDirty();
            Debug.Log("[Dreamtrace] " + CurrentStatus);
        }

        internal int SyncGameplayAlteringState(bool notifyStatus)
        {
            bool active = IsActiveRecoveryEnabled;
            int failures = 0;

            if (!active)
            {
                if (WipeRecovery != null) WipeRecovery.CancelLiveSessionIfActive();
                if (Recovery != null && Recovery.IsBusy) Recovery.CancelPendingRestore(null);
            }

            if (Patches != null)
            {
                failures = Patches.SetActiveRecoveryPatched(active);
            }
            if (instance != null)
            {
                instance.isAlteringGameplay = active;
            }
            if (Window != null) Window.MarkDirty();

            if (notifyStatus)
            {
                bool hostingCrossPlay = IsHostingCrossPlayLobby();
                bool hostingLobby = IsHostingLobby();
                if (active)
                {
                    if (hostingCrossPlay) SetStatus(I18n.FromKey("status.active_mode_crossplay_warn"));
                    else if (hostingLobby) SetStatus(I18n.FromKey("status.active_mode_enabled_recreate"));
                    else SetStatus(I18n.FromKey("status.active_mode_enabled"));
                }
                else
                {
                    if (hostingLobby) SetStatus(I18n.FromKey("status.passive_mode_enabled_recreate"));
                    else SetStatus(I18n.FromKey("status.passive_mode_enabled"));
                }
            }
            return failures;
        }

        internal void SetActiveRecoveryEnabled(bool enabled)
        {
            if (Store == null) return;
            ManagerConfig cfg = Store.ConfigSnapshot;
            if (cfg.EnableActiveRecovery == enabled) return;
            cfg.EnableActiveRecovery = enabled;
            Store.SaveConfig(cfg);
            if (Capture != null) Capture.ResetTimer();
            SyncGameplayAlteringState(true);
        }

        internal bool QuickSave()
        {
            string name = I18n.F("status.latest_default_name", DateTime.Now.ToString("MM-dd HH:mm"));
            return Capture.CaptureMidRun(name, "Quick", SaveReason.Quick);
        }

        internal bool CreateManualSave(string requestedName, string tag)
        {
            return Capture.CaptureMidRun(requestedName, tag, SaveReason.Manual);
        }

        internal void ReloadAllMods()
        {
            if (Recovery.IsBusy) return;
            try
            {
                DewMod.ReloadFromActiveMods();
                SetStatus(I18n.FromKey("status.mods_reloading"));
            }
            catch (Exception ex)
            {
                SetStatus(I18n.FromKey("err.no_mod_reload"));
                Debug.LogWarning("[Dreamtrace] Mod reload failed: " + ex.Message);
            }
        }

        public void CmdSave()
        {
            string name = I18n.F("status.console_default_name", DateTime.Now.ToString("MM-dd HH:mm"));
            Capture.CaptureMidRun(name, "Console", SaveReason.Manual);
        }

        public void CmdSaveNamed(string name)
        {
            Capture.CaptureMidRun(name, "Console", SaveReason.Manual);
        }

        public void CmdLoadLatest()
        {
            LoadLatestOnTitle();
        }

        public void CmdList()
        {
            List<SlotRecord> slots = Store.GetSlotsSnapshot();
            for (int i = 0; i < slots.Count; i++)
            {
                SlotRecord s = slots[i];
                Debug.Log(string.Format(
                    "[Dreamtrace] {0}: [{1}] {2} ({3}, {4:0.0} KB)",
                    i,
                    I18n.TagDisplay(s.Tag),
                    s.Name,
                    I18n.KindDisplay(s.Kind),
                    s.CompressedBytes / 1024.0));
            }
        }

        public void CmdAutoSave()
        {
            ManagerConfig cfg = Store.ConfigSnapshot;
            if (!cfg.EnableActiveRecovery && !cfg.TimedAutoSaveEnabled)
            {
                SetStatus(I18n.FromKey("err.active_mode_required"));
                return;
            }
            cfg.TimedAutoSaveEnabled = !cfg.TimedAutoSaveEnabled;
            Store.SaveConfig(cfg);
            Capture.ResetTimer();
            SetStatus(I18n.FromKey("status.timed_autosave_toggled", I18n.T(cfg.TimedAutoSaveEnabled ? "ui.label.on" : "ui.label.off")));
        }

        public void CmdExportLatest()
        {
            List<SlotRecord> slots = Store.GetSlotsSnapshot();
            for (int i = 0; i < slots.Count; i++)
            {
                if (!slots[i].IsBackup)
                {
                    string dest = Store.ExportSlot(slots[i].Id, null);
                    SetStatus(I18n.FromKey("status.exported", dest));
                    return;
                }
            }
            SetStatus(I18n.FromKey("err.no_saves_for_profile"));
        }

        private void LoadLatestOnTitle()
        {
            if (!SessionRecoveryService.IsTitleScreen())
            {
                SetStatus(I18n.FromKey("err.not_title_screen"));
                return;
            }
            string profile = DewSave.profileMain == null ? "" : (DewSave.profileMain.guid ?? "");
            List<SlotRecord> slots = Store.GetSlotsSnapshot();
            for (int i = 0; i < slots.Count; i++)
            {
                SlotRecord s = slots[i];
                if (!s.IsBackup && !string.IsNullOrEmpty(profile) && string.Equals(s.ProfileGuid, profile, StringComparison.Ordinal))
                {
                    Recovery.SetAsContinue(s);
                    return;
                }
            }
            SetStatus(I18n.FromKey("err.no_saves_for_profile"));
        }

        private void EnsureStoreBound()
        {
            string continuePath = DewSave.profileContinuePath;
            if (string.IsNullOrEmpty(continuePath)) return;
            string saveDir = Path.GetDirectoryName(continuePath);
            if (string.IsNullOrEmpty(saveDir)) return;
            if (string.Equals(saveDir, _boundSaveDir, StringComparison.OrdinalIgnoreCase) && Store.IsBound) return;

            _boundSaveDir = saveDir;
            Store.BindDirectory(saveDir);
            SyncGameplayAlteringState(false);
        }

        private void OnGameSettingsChanged()
        {
            if (Menus != null) Menus.RefreshLocalization();
            if (Window != null) Window.RefreshLocalization();
            if (WipeOverlay != null) WipeOverlay.RefreshLocalization();
            if (GameManager.softInstance == null) ContinueProfileBridge.RefreshTitleContinueButton();
        }

        private void OnRestoreCompleted()
        {
            if (Capture != null) Capture.OnRunStarted();
            if (WipeRecovery != null) WipeRecovery.OnRunStarted();
            if (Window != null && Store.ConfigSnapshot.CloseWindowAfterRestore)
            {
                Window.Close();
            }
        }

        private bool IsRecoveryLocked()
        {
            return Recovery != null && Recovery.WritesPaused;
        }

        private string GetGameVersion()
        {
            return _gameVersion;
        }

        private void RegisterCommand(string methodName, string commandName, string descKey)
        {
            System.Reflection.MethodInfo method = typeof(ShapeOfDreamsSaveManager).GetMethod(methodName);
            if (method != null)
            {
                RegisterConsoleCommand(method, commandName, I18n.T(descKey));
            }
        }

        private void EnqueueMainThread(Action action)
        {
            if (action == null) return;
            lock (_dispatchLock)
            {
                _mainThreadQueue.Enqueue(action);
            }
        }

        private void DrainMainThreadQueue()
        {
            while (true)
            {
                Action next = null;
                lock (_dispatchLock)
                {
                    if (_mainThreadQueue.Count > 0) next = _mainThreadQueue.Dequeue();
                }
                if (next == null) break;
                try
                {
                    next();
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                }
            }
        }

        private static string ReadGameLanguage()
        {
            try
            {
                string selected = DewSave.profileMain == null ? null : DewSave.profileMain.language;
                if (!string.IsNullOrWhiteSpace(selected)) return selected;
                return DewLocalization.GetRecommendedSupportedLanguage() ?? "en-US";
            }
            catch
            {
                return "en-US";
            }
        }

        private static string ReadGameVersion()
        {
            try
            {
                DirectoryInfo parent = Directory.GetParent(Application.dataPath);
                if (parent != null)
                {
                    string versionPath = Path.Combine(parent.FullName, "version.txt");
                    if (File.Exists(versionPath))
                    {
                        string[] lines = File.ReadAllLines(versionPath);
                        for (int i = 0; i < lines.Length; i++)
                        {
                            string trimmed = (lines[i] ?? "").Trim();
                            if (trimmed.Length > 0) return trimmed;
                        }
                    }
                }
            }
            catch
            {
            }
            return Application.version ?? "";
        }
    }
}
