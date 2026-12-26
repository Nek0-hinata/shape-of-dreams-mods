using System;
using System.Collections.Generic;
using System.IO;
using Mirror;
using UnityEngine;
using ShapeOfDreamsSaveManager.Core;

namespace ShapeOfDreamsSaveManager.Capture
{
    internal sealed class SnapshotCaptureService
    {
        private sealed class PendingStageCheckpoint
        {
            internal GameManager Session;
            internal LoadNodeSettings Transition;
            internal string RunId;
            internal string ProfileGuid;
            internal int ZoneIndex;
            internal int NodeIndex;
            internal ArchiveEnvelope Envelope;
        }

        private readonly ArchiveStore _store;
        private readonly Func<bool> _isRecoveryLocked;
        private readonly Action<LocalizedText> _setStatus;
        private readonly Func<string> _readGameVersion;

        private PendingStageCheckpoint _pendingStage;
        private LoadNodeSettings _activeTransition;
        private LoadNodeSettings _handledTransition;
        private LoadNodeSettings _lastAttemptedTransition;
        private long _lastAttemptedEpoch = -1L;
        private long _lastCapturedContinueEpoch = -1L;
        private string _lastCapturedContinueJson;
        private float _timedElapsed;
        private bool _captureListening;
        private string _captureError;

        internal SnapshotCaptureService(
            ArchiveStore store,
            Func<bool> isRecoveryLocked,
            Action<LocalizedText> setStatus,
            Func<string> readGameVersion)
        {
            _store = store;
            _isRecoveryLocked = isRecoveryLocked;
            _setStatus = setStatus;
            _readGameVersion = readGameVersion;
        }

        internal float TimedRemainingSeconds
        {
            get
            {
                ManagerConfig cfg = _store.ConfigSnapshot;
                float target = Math.Max(1, cfg.TimedAutoSaveIntervalMinutes) * 60f;
                return Math.Max(0f, target - _timedElapsed);
            }
        }

        internal void ResetTimer()
        {
            _timedElapsed = 0f;
        }

        internal void OnRunStarted()
        {
            _pendingStage = null;
            _activeTransition = null;
            _handledTransition = null;
            _lastAttemptedTransition = null;
            _lastAttemptedEpoch = -1L;
            DewProfileContinue live = DewSave.profileContinue;
            _lastCapturedContinueEpoch = live == null ? -1L : live.continueEpoch;
            _lastCapturedContinueJson = live == null ? null : live.continueData;
            ResetTimer();
        }

        internal void OnNativeSaveContinuePostfix(GameManager session, LoadNodeSettings settings)
        {
            if (settings == null || settings.isLoadingFromSave || !settings.advanceTurn)
            {
                return;
            }

            ZoneManager zone = ZoneManager.softInstance;
            if (zone != null && ReferenceEquals(zone.lastLoadNodeSettings, settings))
            {
                _activeTransition = settings;
            }

            TryStageCheckpoint(session, zone, settings, "SaveContinueData.Postfix", true);
        }

        internal void OnRoomLoaded()
        {
            ObserveStageTransition("RoomLoaded");
            TryFlushPendingStage();
        }

        internal void Tick()
        {
            ObserveStageTransition("Tick");
            if (_pendingStage != null)
            {
                TryFlushPendingStage();
            }

            ManagerConfig cfg = _store.ConfigSnapshot;
            if (!cfg.EnableActiveRecovery || !cfg.TimedAutoSaveEnabled || !_store.IsBound || _isRecoveryLocked() || !IsHostInActiveRun() || ShapeOfDreamsSaveManager.IsHostingCrossPlayLobby())
            {
                return;
            }

            GameManager gm = GameManager.softInstance;
            if (gm == null || !gm.IsEligibleForMidRunSave()) return;

            _timedElapsed += Time.unscaledDeltaTime;
            float threshold = Math.Max(1, cfg.TimedAutoSaveIntervalMinutes) * 60f;
            if (_timedElapsed < threshold) return;

            ResetTimer();
            string defaultName = I18n.F("status.timed_default_name", DateTime.Now.ToString("MM-dd HH:mm"));
            CaptureMidRun(defaultName, "Auto", SaveReason.Timer);
        }

        private void ObserveStageTransition(string source)
        {
            ZoneManager zone = ZoneManager.softInstance;
            if (zone == null) return;

            LoadNodeSettings lns = zone.lastLoadNodeSettings;
            if (lns == null || ReferenceEquals(lns, _handledTransition))
            {
                return;
            }

            if (zone.isInRoomTransition)
            {
                _activeTransition = lns;

                // After ZoneManager.LoadNode calls SaveContinueData(s), it immediately sets
                // currentNodeIndex = s.to before loading the room scene. If SaveContinueData.Postfix
                // did not stage the checkpoint (e.g. skipped or detour edge case), freeze the native
                // continue payload here before the room finishes spawning.
                if (_pendingStage == null &&
                    !lns.isLoadingFromSave &&
                    lns.advanceTurn &&
                    zone.currentNodeIndex == lns.to)
                {
                    TryStageCheckpoint(GameManager.softInstance, zone, lns, source, false);
                }
                return;
            }

            // Transition has settled (!zone.isInRoomTransition). Only consider transitions we
            // actually witnessed in-flight so hot-reloading mid-run never archives retroactively.
            bool witnessed = ReferenceEquals(_activeTransition, lns) ||
                             (_pendingStage != null && ReferenceEquals(_pendingStage.Transition, lns));
            if (!witnessed)
            {
                _handledTransition = lns;
                return;
            }

            if (_pendingStage == null &&
                !lns.isLoadingFromSave &&
                lns.advanceTurn &&
                zone.currentNodeIndex == lns.to)
            {
                TryStageCheckpoint(GameManager.softInstance, zone, lns, source + ".Settled", true);
            }

            if (_pendingStage == null)
            {
                _handledTransition = lns;
                _activeTransition = null;
            }
        }

        private bool TryStageCheckpoint(
            GameManager session,
            ZoneManager zone,
            LoadNodeSettings settings,
            string source,
            bool logDiagnostics)
        {
            if (settings == null || settings.isLoadingFromSave || !settings.advanceTurn)
            {
                return false;
            }
            if (ReferenceEquals(settings, _handledTransition))
            {
                return false;
            }
            if (_pendingStage != null && ReferenceEquals(_pendingStage.Transition, settings))
            {
                return true;
            }

            ManagerConfig cfg = _store.ConfigSnapshot;
            if (!cfg.AutoSaveOnStageAdvance)
            {
                return false;
            }

            if (!_store.IsBound || _isRecoveryLocked() ||
                session == null || !session.isServer || zone == null ||
                !ReferenceEquals(zone.lastLoadNodeSettings, settings) ||
                (!zone.isInRoomTransition && zone.currentNodeIndex != settings.to))
            {
                if (logDiagnostics)
                {
                    Debug.LogWarning(string.Format(
                        "[Dreamtrace] Stage-entry checkpoint skipped ({0}): bound={1}, locked={2}, server={3}, zone={4}, inTrans={5}, refMatch={6}, curNode={7}, target={8}.",
                        source,
                        _store.IsBound,
                        _isRecoveryLocked(),
                        session != null && session.isServer,
                        zone != null,
                        zone != null && zone.isInRoomTransition,
                        zone != null && ReferenceEquals(zone.lastLoadNodeSettings, settings),
                        zone == null ? -1 : zone.currentNodeIndex,
                        settings.to));
                }
                return false;
            }

            DewProfileContinue live = DewSave.profileContinue;
            string current = live == null ? null : live.continueData;
            long currentEpoch = live == null ? -1L : live.continueEpoch;

            // Avoid repeated JSON deserialization on consecutive frames for the same (transition, epoch).
            if (ReferenceEquals(settings, _lastAttemptedTransition) && currentEpoch == _lastAttemptedEpoch)
            {
                return false;
            }

            if (string.IsNullOrEmpty(current))
            {
                // Entering node 0 for the first time intentionally clears continueData (isFirstTime == true).
                if (logDiagnostics && !(settings.from < 0 && settings.to == 0))
                {
                    Debug.LogWarning("[Dreamtrace] Stage-entry checkpoint skipped (" + source + "): native continueData is empty.");
                }
                return false;
            }

            if (currentEpoch == _lastCapturedContinueEpoch &&
                string.Equals(current, _lastCapturedContinueJson, StringComparison.Ordinal))
            {
                if (logDiagnostics)
                {
                    Debug.LogWarning("[Dreamtrace] Stage-entry checkpoint skipped (" + source + "): continueData unchanged (epoch=" + currentEpoch + ").");
                }
                return false;
            }

            _lastAttemptedTransition = settings;
            _lastAttemptedEpoch = currentEpoch;

            try
            {
                string participantReason;
                List<string> participantIds = CollectReadyParticipantIds(out participantReason);
                if (participantIds == null)
                {
                    Debug.LogWarning("[Dreamtrace] Stage-entry checkpoint skipped (" + source + "): " + participantReason + ".");
                    return false;
                }

                DewPersistence.GameData data = DewPersistence.FromJson<DewPersistence.GameData>(current, null);
                if (data == null)
                {
                    Debug.LogWarning("[Dreamtrace] Stage-entry checkpoint skipped (" + source + "): failed to deserialize GameData.");
                    return false;
                }

                SnapshotValidator.ValidateStageEntry(
                    GameDataAdapter.ToSnapshotView(data),
                    participantIds,
                    session.runId,
                    zone.currentZoneIndex,
                    settings.to);

                string profileGuid = DewSave.profileMain == null ? "" : (DewSave.profileMain.guid ?? "");
                SlotRecord record = new SlotRecord();
                record.SchemaVersion = 2;
                record.Name = I18n.F("status.stage_default_name", settings.to + 1, DateTime.Now.ToString("HH:mm"));
                record.Tag = "Auto";
                record.CreatedUtc = DateTime.UtcNow.ToString("o");
                record.ProfileGuid = profileGuid;
                record.GameVersion = _readGameVersion();
                record.Kind = SlotKind.StageEntry;
                record.Reason = SaveReason.Stage;
                GameDataAdapter.PopulateRecordMetadata(data, record);

                ArchiveEnvelope envelope = new ArchiveEnvelope();
                envelope.SchemaVersion = 2;
                envelope.Record = record;
                envelope.ContinueDataJson = current;
                envelope.RunAchievementsJson = GameDataAdapter.ExtractRunAchievementsJson(live, session.runId);
                envelope.ContinueEpoch = live.continueEpoch;
                envelope.ContinueStampUnix = live.continueStampUnix;

                PendingStageCheckpoint checkpoint = new PendingStageCheckpoint();
                checkpoint.Session = session;
                checkpoint.Transition = settings;
                checkpoint.RunId = session.runId ?? "";
                checkpoint.ProfileGuid = profileGuid;
                checkpoint.ZoneIndex = zone.currentZoneIndex;
                checkpoint.NodeIndex = settings.to;
                checkpoint.Envelope = envelope;

                _pendingStage = checkpoint;
                _activeTransition = settings;
                _lastCapturedContinueEpoch = currentEpoch;
                _lastCapturedContinueJson = current;

                if (!string.Equals(source, "SaveContinueData.Postfix", StringComparison.Ordinal))
                {
                    Debug.Log("[Dreamtrace] Stage-entry checkpoint staged via " + source + " (node=" + (settings.to + 1) + ").");
                }
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Dreamtrace] Stage-entry checkpoint rejected (" + source + "): " + ex.Message);
                return false;
            }
        }

        internal bool CaptureMidRun(string name, string tag, SaveReason reason)
        {
            if (!_store.IsBound)
            {
                _setStatus(I18n.FromKey("err.store_unavailable"));
                return false;
            }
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
            if (_isRecoveryLocked())
            {
                _setStatus(I18n.FromKey("err.save_busy"));
                return false;
            }

            GameManager gm = GameManager.softInstance;
            ZoneManager zone = ZoneManager.softInstance;
            if (gm == null || zone == null || !IsHostInActiveRun() || zone.isInRoomTransition || zone.currentNodeIndex < 0)
            {
                _setStatus(I18n.FromKey("err.not_host_stable"));
                return false;
            }
            if (!gm.IsEligibleForMidRunSave())
            {
                _setStatus(I18n.FromKey("err.not_eligible_midrun"));
                return false;
            }
            if (zone.currentNodeIndex >= zone.visitedNodesSaveData.Count)
            {
                _setStatus(I18n.FromKey("err.not_host_stable"));
                return false;
            }

            string participantReason;
            List<string> participantIds = CollectReadyParticipantIds(out participantReason);
            if (participantIds == null)
            {
                _setStatus(I18n.FromKey("err.not_host_stable"));
                return false;
            }

            DewPersistence.GameData data;
            string continueJson;
            int capturedNode = zone.currentNodeIndex;
            DewPersistence.RoomData previousRoom = zone.visitedNodesSaveData[capturedNode];

            BeginCaptureLogObservation();
            try
            {
                gm.CollectAllPlayersRejoinData();
                LoadNodeSettings settings = GameDataAdapter.CreateCurrentLoadNodeSettings(capturedNode);
                zone.visitedNodesSaveData[capturedNode] = DewPersistence.SerializeRoomData();
                data = DewPersistence.SerializeGameData(settings);

                if (_captureError != null)
                {
                    throw new InvalidOperationException(_captureError);
                }
                if (data == null || !data.Validate())
                {
                    throw new InvalidDataException("Serialized GameData failed native validation.");
                }

                SnapshotValidator.ValidateMidRun(GameDataAdapter.ToSnapshotView(data), participantIds);
                // Single JSON serialization; live DewSave.profileContinue is never mutated.
                continueJson = DewPersistence.ToJson(data, null);
            }
            catch (Exception ex)
            {
                string message = ex.Message;
                _setStatus(I18n.FromKey("err.save_failed", message));
                Debug.LogWarning("[Dreamtrace] Mid-run capture failed: " + message);
                return false;
            }
            finally
            {
                zone.visitedNodesSaveData[capturedNode] = previousRoom;
                EndCaptureLogObservation();
            }

            string profileGuid = DewSave.profileMain == null ? "" : (DewSave.profileMain.guid ?? "");
            string finalTag = string.IsNullOrWhiteSpace(tag) ? "Manual" : tag.Trim();
            string finalName = string.IsNullOrWhiteSpace(name)
                ? (I18n.TagDisplay(finalTag) + " " + DateTime.Now.ToString("MM-dd HH:mm"))
                : name.Trim();

            SlotRecord record = new SlotRecord();
            record.SchemaVersion = 2;
            record.Name = finalName;
            record.Tag = finalTag;
            record.CreatedUtc = DateTime.UtcNow.ToString("o");
            record.ProfileGuid = profileGuid;
            record.GameVersion = _readGameVersion();
            record.Kind = SlotKind.MidRun;
            record.Reason = reason;
            GameDataAdapter.PopulateRecordMetadata(data, record);

            DewProfileContinue live = DewSave.profileContinue;
            ArchiveEnvelope envelope = new ArchiveEnvelope();
            envelope.SchemaVersion = 2;
            envelope.Record = record;
            envelope.ContinueDataJson = continueJson;
            envelope.RunAchievementsJson = GameDataAdapter.ExtractRunAchievementsJson(live, record.RunId);
            envelope.ContinueEpoch = live == null ? 0L : live.continueEpoch;
            envelope.ContinueStampUnix = live == null ? 0L : live.continueStampUnix;

            _setStatus(I18n.FromKey("status.queued_save", finalName));
            _store.EnqueueArchive(
                envelope,
                delegate(SlotRecord saved)
                {
                    if (reason == SaveReason.Timer) ResetTimer();
                    string kb = Math.Round(saved.CompressedBytes / 1024.0, 1).ToString("0.0");
                    string ratio = saved.CompressedBytes > 0
                        ? Math.Round((double)saved.UncompressedBytes / saved.CompressedBytes, 1).ToString("0.0")
                        : "1.0";
                    _setStatus(I18n.FromKey("status.saved", saved.Name, kb, ratio));
                },
                delegate(Exception ex)
                {
                    _setStatus(I18n.FromKey("err.save_failed", ex.Message));
                    Debug.LogException(ex);
                });
            return true;
        }

        private void TryFlushPendingStage()
        {
            PendingStageCheckpoint pending = _pendingStage;
            if (pending == null) return;

            GameManager gm = GameManager.softInstance;
            ZoneManager zone = ZoneManager.softInstance;
            string profileGuid = DewSave.profileMain == null ? "" : (DewSave.profileMain.guid ?? "");

            if (_isRecoveryLocked() || gm == null || zone == null ||
                !ReferenceEquals(gm, pending.Session) ||
                !string.Equals(gm.runId ?? "", pending.RunId, StringComparison.Ordinal) ||
                !string.Equals(profileGuid, pending.ProfileGuid, StringComparison.Ordinal))
            {
                Debug.LogWarning("[Dreamtrace] Pending stage-entry checkpoint discarded: session/run/profile changed before room settled.");
                _pendingStage = null;
                return;
            }

            if (zone.isInRoomTransition) return;

            if (!ReferenceEquals(zone.lastLoadNodeSettings, pending.Transition) ||
                zone.currentNodeIndex != pending.NodeIndex)
            {
                Debug.LogWarning(string.Format(
                    "[Dreamtrace] Pending stage-entry checkpoint discarded: transition mismatch (refMatch={0}, curNode={1}, expected={2}).",
                    ReferenceEquals(zone.lastLoadNodeSettings, pending.Transition),
                    zone.currentNodeIndex,
                    pending.NodeIndex));
                _pendingStage = null;
                return;
            }

            _pendingStage = null;
            _handledTransition = pending.Transition;
            _activeTransition = null;
            int nodeNumber = pending.NodeIndex + 1;
            _store.EnqueueArchive(
                pending.Envelope,
                delegate(SlotRecord saved)
                {
                    ResetTimer();
                    string kb = Math.Round(saved.CompressedBytes / 1024.0, 1).ToString("0.0");
                    _setStatus(I18n.FromKey("status.stage_saved", nodeNumber, kb));
                },
                delegate(Exception ex)
                {
                    _setStatus(I18n.FromKey("err.save_failed", ex.Message));
                    Debug.LogException(ex);
                });
        }

        private static List<string> CollectReadyParticipantIds(out string reason)
        {
            reason = "";
            List<string> ids = new List<string>();
            if (DewPlayer.gamePlayers == null)
            {
                reason = "DewPlayer.gamePlayers is null";
                return null;
            }
            for (int i = 0; i < DewPlayer.gamePlayers.Count; i++)
            {
                DewPlayer p = DewPlayer.gamePlayers[i];
                if (p == null)
                {
                    reason = "DewPlayer.gamePlayers[" + i + "] is null";
                    return null;
                }
                if (p.hero == null)
                {
                    reason = "DewPlayer.gamePlayers[" + i + "].hero is null";
                    return null;
                }
                if (string.IsNullOrEmpty(p.guid))
                {
                    reason = "DewPlayer.gamePlayers[" + i + "].guid is empty";
                    return null;
                }
                ids.Add(p.guid);
            }
            if (ids.Count == 0)
            {
                reason = "DewPlayer.gamePlayers is empty";
                return null;
            }
            if (DewPlayer.allHumanPlayers != null)
            {
                for (int i = 0; i < DewPlayer.allHumanPlayers.Count; i++)
                {
                    DewPlayer p = DewPlayer.allHumanPlayers[i];
                    if (p == null)
                    {
                        reason = "DewPlayer.allHumanPlayers[" + i + "] is null";
                        return null;
                    }
                    if (!ids.Contains(p.guid))
                    {
                        reason = "human player " + (p.guid ?? "<empty>") + " is not in gamePlayers";
                        return null;
                    }
                }
            }
            return ids;
        }

        internal static bool IsHostInActiveRun()
        {
            try
            {
                GameManager gm = GameManager.softInstance;
                DewNetworkManager net = DewNetworkManager.softInstance;
                return gm != null && gm.isServer && gm.IsContinueSaveSupported() &&
                       NetworkServer.active && (net == null || !net.isEndingSession);
            }
            catch
            {
                return false;
            }
        }

        private void BeginCaptureLogObservation()
        {
            _captureError = null;
            if (!_captureListening)
            {
                _captureListening = true;
                Application.logMessageReceived += OnLogReceived;
            }
        }

        private void EndCaptureLogObservation()
        {
            if (_captureListening)
            {
                _captureListening = false;
                Application.logMessageReceived -= OnLogReceived;
            }
        }

        private void OnLogReceived(string condition, string stackTrace, LogType type)
        {
            if ((type == LogType.Error || type == LogType.Exception) &&
                (stackTrace ?? "").IndexOf("DewPersistence", StringComparison.Ordinal) >= 0 &&
                _captureError == null)
            {
                _captureError = condition;
            }
        }
    }
}
