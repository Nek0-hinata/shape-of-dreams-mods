using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Mirror;
using UnityEngine;
using ShapeOfDreamsSaveManager.Capture;
using ShapeOfDreamsSaveManager.Core;

namespace ShapeOfDreamsSaveManager.Recovery
{
    // Pure native recovery engine built directly on DewNetworkManager.RestartSession() -> PlayLobby -> LoadSceneAsync("PlayGame") -> ApplyGameData().
    // Works with 100% unmodded multiplayer clients on Steam/EOS without ChatManager hacks or IL transpilers.
    internal sealed class SessionRecoveryService
    {
        private const float LobbyStartupTimeoutSeconds = 15f;
        private const float LobbyPeerWaitTimeoutSeconds = 25f;
        private const float RestartTimeoutSeconds = 30f;
        private const float LoadingTimeoutSeconds = 120f;

        private sealed class PendingRestore
        {
            internal SlotRecord Slot;
            internal ArchiveEnvelope Envelope;
            internal DewPersistence.GameData TargetData;
            internal List<string> ExpectedGuids = new List<string>();
            internal bool AllowPartialParty;
            internal bool WaitInLobbyForPeers;
            internal bool SuppressShutdownSave;
            internal float ArmedAt;
            internal LobbyRejoinTracker RejoinTracker;
            internal int LastReadyCount = -1;
        }

        private readonly MonoBehaviour _coroutineHost;
        private readonly ArchiveStore _store;
        private readonly Action<LocalizedText> _setStatus;
        private readonly Action _onRestoreCompleted;
        private readonly Func<string> _readGameVersion;

        private PendingRestore _pending;
        private MethodInfo _updateLobbyStateMethod;
        private bool _updateLobbyStateResolved;

        internal SessionRecoveryState State { get; private set; }
        internal int StateVersion { get; private set; }

        internal SessionRecoveryService(
            MonoBehaviour coroutineHost,
            ArchiveStore store,
            Action<LocalizedText> setStatus,
            Action onRestoreCompleted,
            Func<string> readGameVersion)
        {
            _coroutineHost = coroutineHost;
            _store = store;
            _setStatus = setStatus;
            _onRestoreCompleted = onRestoreCompleted;
            _readGameVersion = readGameVersion;
            State = SessionRecoveryState.Idle;
        }

        internal bool IsBusy
        {
            get { return State != SessionRecoveryState.Idle; }
        }

        internal bool WritesPaused
        {
            get
            {
                return _pending != null &&
                       (_pending.SuppressShutdownSave ||
                        State == SessionRecoveryState.Restarting ||
                        State == SessionRecoveryState.LoadingGame);
            }
        }

        internal bool IsWaitingInLobby
        {
            get
            {
                return _pending != null &&
                       (State == SessionRecoveryState.WaitingLobbyPeers ||
                        State == SessionRecoveryState.WaitingManualLaunch);
            }
        }

        internal int WaitingReadyCount
        {
            get { return _pending == null ? 0 : Math.Max(0, _pending.LastReadyCount); }
        }

        internal int WaitingExpectedCount
        {
            get { return _pending == null ? 0 : _pending.ExpectedGuids.Count; }
        }

        internal string PendingSlotName
        {
            get { return _pending == null || _pending.Slot == null ? "" : _pending.Slot.Name; }
        }

        internal static bool IsTitleScreen()
        {
            return GameManager.softInstance == null && PlayLobbyManager.softInstance == null;
        }

        internal static bool IsLobbyHost()
        {
            return PlayLobbyManager.softInstance != null &&
                   GameManager.softInstance == null &&
                   NetworkServer.active;
        }

        internal static bool IsActiveRunHost()
        {
            return SnapshotCaptureService.IsHostInActiveRun();
        }

        internal bool LaunchFromTitle(SlotRecord slot)
        {
            if (!_store.ConfigSnapshot.EnableActiveRecovery)
            {
                _setStatus(I18n.FromKey("err.active_mode_required"));
                return false;
            }
            if (slot == null)
            {
                _setStatus(I18n.FromKey("err.no_save_selected"));
                return false;
            }
            if (State != SessionRecoveryState.Idle || !IsTitleScreen() || TransitionManager.softInstance == null)
            {
                _setStatus(I18n.FromKey("err.not_title_screen"));
                return false;
            }

            try
            {
                EnsureProfileMatches(slot);
                ArchiveEnvelope env = _store.ReadArchive(slot);
                DewPersistence.GameData data = ParseAndValidate(env);
                if (data.isMultiplayer && !DewSteam.isInitialized)
                {
                    throw new InvalidOperationException(I18n.T("err.steam_offline"));
                }

                // Launch directly via TransitionManager without overwriting official r_continue.
                ContinueProfileBridge.MergeRunAchievementsInMemory(env);
                DewNetworkStartSettings settings = new DewNetworkStartSettings();
                settings.networkMode = data.isMultiplayer ? DewNetworkMode.MultiplayerHost : DewNetworkMode.Singleplayer;
                settings.continueData = data;
                settings.lobbyType = data.lobbyType;
                settings.maxPlayers = data.GetMaxPlayers();

                _setStatus(I18n.FromKey("status.launching", slot.Name));
                TransitionManager.instance.PlayGame(settings);
                return true;
            }
            catch (Exception ex)
            {
                _setStatus(I18n.FromKey("err.load_failed", ex.Message));
                Debug.LogException(ex);
                return false;
            }
        }

        internal bool SetAsContinue(SlotRecord slot)
        {
            if (slot == null)
            {
                _setStatus(I18n.FromKey("err.no_save_selected"));
                return false;
            }
            if (State != SessionRecoveryState.Idle || !IsTitleScreen())
            {
                _setStatus(I18n.FromKey("err.not_title_screen"));
                return false;
            }

            try
            {
                EnsureProfileMatches(slot);
                ArchiveEnvelope env = _store.ReadArchive(slot);
                DewPersistence.GameData data = ParseAndValidate(env);
                CreatePreRestoreBackup();
                ContinueProfileBridge.ApplyToOfficialContinue(env, data);
                ContinueProfileBridge.RefreshTitleContinueButton();
                _setStatus(I18n.FromKey("status.set_continue", slot.Name));
                return true;
            }
            catch (Exception ex)
            {
                _setStatus(I18n.FromKey("err.load_failed", ex.Message));
                Debug.LogException(ex);
                return false;
            }
        }

        internal bool RestoreSlot(SlotRecord slot, bool allowPartialParty)
        {
            if (!_store.ConfigSnapshot.EnableActiveRecovery)
            {
                _setStatus(I18n.FromKey("err.active_mode_required"));
                return false;
            }
            if (ShapeOfDreamsSaveManager.IsHostingCrossPlayLobby())
            {
                _setStatus(I18n.FromKey("err.crossplay_lobby_blocked"));
                return false;
            }
            if (IsLobbyHost()) return StartRestoreFromLobby(slot, allowPartialParty);
            if (IsActiveRunHost()) return StartRestoreFromRun(slot, allowPartialParty);
            _setStatus(I18n.FromKey("err.not_host_stable"));
            return false;
        }

        internal bool UndoLastRestore()
        {
            SlotRecord backup = _store.GetLastRestoreBackup();
            if (backup == null)
            {
                _setStatus(I18n.FromKey("err.no_undo_backup"));
                return false;
            }
            if (IsTitleScreen()) return SetAsContinue(backup);
            return RestoreSlot(backup, _store.ConfigSnapshot.AllowPartialPartyRestore);
        }

        internal bool ForceLaunchFromLobby()
        {
            if (_pending == null || !IsWaitingInLobby || !IsLobbyHost())
            {
                return false;
            }
            _coroutineHost.StartCoroutine(LaunchPendingFromLobbyRoutine(_pending));
            return true;
        }

        internal void CancelPendingRestore(string reasonKeyOrNull)
        {
            if (_pending == null && State == SessionRecoveryState.Idle) return;
            _pending = null;
            SetState(SessionRecoveryState.Idle);
            if (!string.IsNullOrEmpty(reasonKeyOrNull))
            {
                _setStatus(I18n.FromKey(reasonKeyOrNull));
            }
            else
            {
                _setStatus(I18n.FromKey("status.restore_cancelled"));
            }
        }

        internal void OnDewNetworkManagerStartPrefix(DewNetworkManager manager)
        {
            PendingRestore pending = _pending;
            if (pending == null || State != SessionRecoveryState.Restarting ||
                NetworkServer.active || NetworkClient.active ||
                !ReferenceEquals(manager, DewNetworkManager.softInstance))
            {
                return;
            }

            pending.SuppressShutdownSave = false;
            if (!pending.WaitInLobbyForPeers)
            {
                // Solo fast path: inject continueData before native StartSession -> StartHost -> OnStartHost.
                ApplyStartSettings(pending.TargetData);
                pending.ArmedAt = Time.unscaledTime;
                SetState(SessionRecoveryState.LoadingGame);
                _setStatus(I18n.FromKey("status.launching_lobby", pending.Slot.Name));
                return;
            }

            // Steam/EOS co-op: keep continueData null so native PlayLobby opens and pulls all unmodded clients back in.
            DewNetworkManager.startSettings.continueData = null;
            pending.ArmedAt = Time.unscaledTime;
            pending.LastReadyCount = -1;
            pending.RejoinTracker = new LobbyRejoinTracker(
                pending.ExpectedGuids,
                pending.AllowPartialParty,
                LobbyPeerWaitTimeoutSeconds,
                Time.unscaledTime);
            SetState(SessionRecoveryState.WaitingLobbyPeers);
            _coroutineHost.StartCoroutine(WaitLobbyPeersRoutine(pending));
        }

        internal void OnApplyGameDataPrefix(DewPersistence.GameData data, ref Action onFinish)
        {
            PendingRestore pending = _pending;
            if (pending == null || !ReferenceEquals(data, pending.TargetData)) return;

            Action original = onFinish;
            DewPersistence.GameData targetData = data;
            string slotName = pending.Slot == null ? "" : pending.Slot.Name;

            onFinish = delegate
            {
                if (original != null) original();
                if (DewNetworkManager.startSettings != null &&
                    ReferenceEquals(DewNetworkManager.startSettings.continueData, targetData))
                {
                    DewNetworkManager.startSettings.continueData = null;
                }
                if (ReferenceEquals(_pending, pending))
                {
                    _pending = null;
                    SetState(SessionRecoveryState.Idle);
                    _setStatus(I18n.FromKey("status.restore_complete", slotName));
                    if (_onRestoreCompleted != null) _onRestoreCompleted();
                }
            };
        }

        internal void Tick()
        {
            PendingRestore pending = _pending;
            if (pending == null) return;

            if (State == SessionRecoveryState.Restarting && Time.unscaledTime - pending.ArmedAt > RestartTimeoutSeconds)
            {
                _pending = null;
                SetState(SessionRecoveryState.Idle);
                _setStatus(I18n.FromKey("err.scene_timeout"));
            }
            else if (State == SessionRecoveryState.LoadingGame && Time.unscaledTime - pending.ArmedAt > LoadingTimeoutSeconds)
            {
                _pending = null;
                SetState(SessionRecoveryState.Idle);
                _setStatus(I18n.FromKey("err.scene_timeout"));
            }
            else if (IsWaitingInLobby && TitleManager.softInstance != null)
            {
                CancelPendingRestore(null);
            }
        }

        internal void Dispose()
        {
            _pending = null;
            State = SessionRecoveryState.Idle;
        }

        private bool StartRestoreFromLobby(SlotRecord slot, bool allowPartialParty)
        {
            if (State != SessionRecoveryState.Idle)
            {
                _setStatus(I18n.FromKey("err.save_busy"));
                return false;
            }
            if (slot == null)
            {
                _setStatus(I18n.FromKey("err.no_save_selected"));
                return false;
            }
            if (DewNetworkManager.softInstance == null || DewNetworkManager.startSettings == null || GameSettingsManager.softInstance == null)
            {
                _setStatus(I18n.FromKey("err.not_host_stable"));
                return false;
            }

            try
            {
                EnsureProfileMatches(slot);
                ArchiveEnvelope env = _store.ReadArchive(slot);
                DewPersistence.GameData data = ParseAndValidate(env);
                EnsureNetworkModeMatches(data);
                List<string> savedIds = ExtractSavedPlayerGuids(data);
                ValidateSnapshotForRestore(slot, data, savedIds);

                List<string> lobbyGuids = CollectReadyLobbyPlayerGuids(true);
                SnapshotValidator.ValidateRosterMatch(savedIds, lobbyGuids, allowPartialParty);

                CreatePreRestoreBackup();
                ContinueProfileBridge.ApplyToOfficialContinue(env, data);
                ContinueProfileBridge.MergeRunAchievementsInMemory(env);

                PendingRestore pending = new PendingRestore();
                pending.Slot = slot;
                pending.Envelope = env;
                pending.TargetData = data;
                pending.ExpectedGuids = lobbyGuids;
                pending.AllowPartialParty = allowPartialParty;
                pending.WaitInLobbyForPeers = false;
                pending.SuppressShutdownSave = false;
                pending.ArmedAt = Time.unscaledTime;

                _pending = pending;
                _coroutineHost.StartCoroutine(LaunchPendingFromLobbyRoutine(pending));
                return true;
            }
            catch (Exception ex)
            {
                _pending = null;
                SetState(SessionRecoveryState.Idle);
                _setStatus(I18n.FromKey("err.load_failed", ex.Message));
                Debug.LogException(ex);
                return false;
            }
        }

        private bool StartRestoreFromRun(SlotRecord slot, bool allowPartialParty)
        {
            if (State != SessionRecoveryState.Idle)
            {
                _setStatus(I18n.FromKey("err.save_busy"));
                return false;
            }
            if (slot == null)
            {
                _setStatus(I18n.FromKey("err.no_save_selected"));
                return false;
            }

            ZoneManager zone = ZoneManager.softInstance;
            if (zone == null || zone.isInRoomTransition || DewNetworkManager.softInstance == null || DewNetworkManager.startSettings == null)
            {
                _setStatus(I18n.FromKey("err.not_host_stable"));
                return false;
            }

            try
            {
                EnsureProfileMatches(slot);
                ArchiveEnvelope env = _store.ReadArchive(slot);
                DewPersistence.GameData data = ParseAndValidate(env);
                EnsureNetworkModeMatches(data);

                if (data.isMultiplayer &&
                    (DewNetworkManager.startSettings.lanMode ||
                     LobbyManager.softInstance == null ||
                     !LobbyManager.softInstance.isLobbyLeader))
                {
                    throw new InvalidOperationException(I18n.T("err.lan_restart_unsupported"));
                }

                List<string> savedIds = ExtractSavedPlayerGuids(data);
                ValidateSnapshotForRestore(slot, data, savedIds);

                List<string> onlineGuids = CollectReadyRunPlayerGuids();
                SnapshotValidator.ValidateRosterMatch(savedIds, onlineGuids, allowPartialParty);

                CreatePreRestoreBackup();
                ContinueProfileBridge.ApplyToOfficialContinue(env, data);
                ContinueProfileBridge.MergeRunAchievementsInMemory(env);

                PendingRestore pending = new PendingRestore();
                pending.Slot = slot;
                pending.Envelope = env;
                pending.TargetData = data;
                pending.ExpectedGuids = onlineGuids;
                pending.AllowPartialParty = allowPartialParty;
                pending.WaitInLobbyForPeers = data.isMultiplayer;
                pending.SuppressShutdownSave = true;
                pending.ArmedAt = Time.unscaledTime;

                _pending = pending;
                SetState(SessionRecoveryState.Restarting);
                _setStatus(I18n.FromKey("status.restarting_session", slot.Name));

                DewNetworkManager.instance.RestartSession();
                return true;
            }
            catch (Exception ex)
            {
                _pending = null;
                SetState(SessionRecoveryState.Idle);
                _setStatus(I18n.FromKey("err.load_failed", ex.Message));
                Debug.LogException(ex);
                return false;
            }
        }

        private IEnumerator WaitLobbyPeersRoutine(PendingRestore pending)
        {
            float startupStart = Time.unscaledTime;
            while (_pending == pending && (PlayLobbyManager.softInstance == null || !NetworkServer.active || GameSettingsManager.softInstance == null))
            {
                if (Time.unscaledTime - startupStart >= LobbyStartupTimeoutSeconds)
                {
                    CancelPendingRestore("err.lobby_timeout");
                    yield break;
                }
                yield return null;
            }

            if (_pending != pending) yield break;

            // Reset tracker start time once lobby host is actually listening.
            pending.RejoinTracker = new LobbyRejoinTracker(
                pending.ExpectedGuids,
                pending.AllowPartialParty,
                LobbyPeerWaitTimeoutSeconds,
                Time.unscaledTime);

            while (_pending == pending)
            {
                if (!NetworkServer.active || PlayLobbyManager.softInstance == null || GameManager.softInstance != null)
                {
                    CancelPendingRestore(null);
                    yield break;
                }

                List<string> readyGuids = CollectReadyLobbyPlayerGuids(false);
                RejoinStatus status = pending.RejoinTracker.Evaluate(readyGuids, Time.unscaledTime);

                if (status.ReadyCount != pending.LastReadyCount)
                {
                    pending.LastReadyCount = status.ReadyCount;
                    StateVersion++;
                    _setStatus(I18n.FromKey("status.waiting_peers", status.ReadyCount, status.ExpectedCount));
                }

                if (status.Decision == RejoinDecision.AllReady || status.Decision == RejoinDecision.TimedOutPartialReady)
                {
                    yield return new WaitForSecondsRealtime(0.4f);
                    if (_pending == pending)
                    {
                        yield return LaunchPendingFromLobbyRoutine(pending);
                    }
                    yield break;
                }

                if (status.Decision == RejoinDecision.TimedOutNeedsHostDecision)
                {
                    SetState(SessionRecoveryState.WaitingManualLaunch);
                    _setStatus(I18n.FromKey("status.waiting_manual_launch", status.ReadyCount, status.ExpectedCount));
                    yield break;
                }

                yield return new WaitForSecondsRealtime(0.2f);
            }
        }

        private IEnumerator LaunchPendingFromLobbyRoutine(PendingRestore pending)
        {
            if (_pending != pending || !IsLobbyHost() ||
                DewNetworkManager.softInstance == null || GameSettingsManager.softInstance == null)
            {
                yield break;
            }

            ApplyStartSettings(pending.TargetData);
            pending.ArmedAt = Time.unscaledTime;
            SetState(SessionRecoveryState.LoadingGame);
            _setStatus(I18n.FromKey("status.launching_lobby", pending.Slot.Name));

            DewNetworkManager.instance.SetLoadingStatus(true, null);
            GameSettingsManager.instance.state = GameState.Starting;
            InvokeUpdateLobbyGameStarted(GameSettingsManager.instance, true);

            yield return new WaitForSecondsRealtime(0.4f);
            if (_pending != pending || DewNetworkManager.softInstance == null) yield break;

            yield return DewNetworkManager.instance.LoadSceneAsync("PlayGame", null, null);
            if (GameSettingsManager.softInstance != null)
            {
                GameSettingsManager.softInstance.state = GameState.InGame;
            }
        }

        private void InvokeUpdateLobbyGameStarted(GameSettingsManager settings, bool started)
        {
            try
            {
                if (!_updateLobbyStateResolved)
                {
                    _updateLobbyStateResolved = true;
                    _updateLobbyStateMethod = typeof(GameSettingsManager).GetMethod(
                        "Lobby_UpdateCanJoinAndGameStarted",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }
                if (_updateLobbyStateMethod != null && settings != null)
                {
                    _updateLobbyStateMethod.Invoke(settings, new object[] { (bool?)started });
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Dreamtrace] Lobby state update skipped: " + ex.Message);
            }
        }

        private void CreatePreRestoreBackup()
        {
            string label = I18n.F("status.backup_default_name", DateTime.Now.ToString("MM-dd HH:mm:ss"));
            ArchiveEnvelope backupEnv = ContinueProfileBridge.CaptureCurrentLiveEnvelope(label, _readGameVersion());
            if (backupEnv != null)
            {
                _store.SaveBackupSync(backupEnv);
            }
        }

        private static void ApplyStartSettings(DewPersistence.GameData data)
        {
            DewNetworkManager.startSettings.continueData = data;
            DewNetworkManager.startSettings.lobbyType = data.lobbyType;
            DewNetworkManager.startSettings.maxPlayers = data.GetMaxPlayers();
        }

        private static void EnsureProfileMatches(SlotRecord slot)
        {
            string current = DewSave.profileMain == null ? "" : (DewSave.profileMain.guid ?? "");
            if (string.IsNullOrEmpty(current) || !string.Equals(slot.ProfileGuid, current, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(I18n.T("err.profile_mismatch"));
            }
        }

        private static void EnsureNetworkModeMatches(DewPersistence.GameData data)
        {
            bool currentIsMultiplayer = DewNetworkManager.startSettings.networkMode != DewNetworkMode.Singleplayer;
            if (data.isMultiplayer != currentIsMultiplayer)
            {
                throw new InvalidOperationException(I18n.T("err.mode_mismatch"));
            }
        }

        private static DewPersistence.GameData ParseAndValidate(ArchiveEnvelope env)
        {
            DewPersistence.GameData data = DewPersistence.FromJson<DewPersistence.GameData>(env.ContinueDataJson, null);
            if (data == null || !data.Validate() || data.players == null || data.players.Count == 0 ||
                data.loadNodeSettings == null || data.loadNodeSettings.to < 0)
            {
                throw new InvalidOperationException(I18n.T("err.invalid_save"));
            }
            return data;
        }

        private static List<string> ExtractSavedPlayerGuids(DewPersistence.GameData data)
        {
            List<string> ids = new List<string>();
            for (int i = 0; i < data.players.Count; i++)
            {
                if (data.players[i] != null && !string.IsNullOrEmpty(data.players[i].playerGuid))
                {
                    ids.Add(data.players[i].playerGuid);
                }
            }
            return ids;
        }

        private static void ValidateSnapshotForRestore(SlotRecord slot, DewPersistence.GameData data, List<string> savedIds)
        {
            SnapshotView view = GameDataAdapter.ToSnapshotView(data);
            try
            {
                if (slot.Kind == SlotKind.StageEntry)
                {
                    SnapshotValidator.ValidateStageEntry(view, savedIds, slot.RunId, null, slot.NodeIndex);
                }
                else
                {
                    SnapshotValidator.ValidateMidRun(view, savedIds);
                }
            }
            catch
            {
                throw new InvalidOperationException(I18n.T("err.incomplete_room"));
            }
        }

        private static List<string> CollectReadyRunPlayerGuids()
        {
            List<string> guids = new List<string>();
            for (int i = 0; i < DewPlayer.allHumanPlayers.Count; i++)
            {
                DewPlayer p = DewPlayer.allHumanPlayers[i];
                if (p == null || p.connectionToClient == null || !p.connectionToClient.isReady ||
                    !DewPlayer.gamePlayers.Contains(p) || string.IsNullOrEmpty(p.guid))
                {
                    throw new InvalidOperationException(I18n.T("err.not_host_stable"));
                }
                guids.Add(p.guid);
            }
            if (guids.Count == 0) throw new InvalidOperationException(I18n.T("err.not_host_stable"));
            return guids;
        }

        private static List<string> CollectReadyLobbyPlayerGuids(bool requireNonEmpty)
        {
            List<string> guids = new List<string>();
            if (DewPlayer.lobbyPlayers != null)
            {
                for (int i = 0; i < DewPlayer.lobbyPlayers.Count; i++)
                {
                    DewPlayer p = DewPlayer.lobbyPlayers[i];
                    if (p == null || p.connectionToClient == null || !p.connectionToClient.isReady ||
                        !p.isEveryInfoSet || string.IsNullOrEmpty(p.guid))
                    {
                        continue;
                    }
                    guids.Add(p.guid);
                }
            }
            if (requireNonEmpty && guids.Count == 0)
            {
                throw new InvalidOperationException(I18n.T("err.not_host_stable"));
            }
            return guids;
        }

        private void SetState(SessionRecoveryState next)
        {
            if (State != next)
            {
                State = next;
                StateVersion++;
            }
        }
    }
}
