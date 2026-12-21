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
            ResetTimer();
        }

        internal void OnNativeSaveContinuePostfix(GameManager session, LoadNodeSettings settings, string previousContinueJson)
        {
            ManagerConfig cfg = _store.ConfigSnapshot;
            ZoneManager zone = ZoneManager.softInstance;
            if (!cfg.AutoSaveOnStageAdvance || !_store.IsBound || _isRecoveryLocked() ||
                session == null || !session.isServer || zone == null || !zone.isInRoomTransition ||
                settings == null || !ReferenceEquals(zone.lastLoadNodeSettings, settings) ||
                settings.isLoadingFromSave || !settings.advanceTurn)
            {
                return;
            }

            _pendingStage = null;
            try
            {
                DewProfileContinue live = DewSave.profileContinue;
                string current = live == null ? null : live.continueData;
                if (string.IsNullOrEmpty(current) || string.Equals(previousContinueJson, current, StringComparison.Ordinal))
                {
                    return;
                }

                List<string> participantIds = CollectReadyParticipantIds();
                if (participantIds == null) return;

                DewPersistence.GameData data = DewPersistence.FromJson<DewPersistence.GameData>(current, null);
                if (data == null) return;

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

                _pendingStage = new PendingStageCheckpoint();
                _pendingStage.Session = session;
                _pendingStage.Transition = settings;
                _pendingStage.RunId = session.runId ?? "";
                _pendingStage.ProfileGuid = profileGuid;
                _pendingStage.ZoneIndex = zone.currentZoneIndex;
                _pendingStage.NodeIndex = settings.to;
                _pendingStage.Envelope = envelope;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Dreamtrace] Stage-entry checkpoint rejected: " + ex.Message);
            }
        }

        internal void OnRoomLoaded()
        {
            TryFlushPendingStage();
        }

        internal void Tick()
        {
            if (_pendingStage != null)
            {
                TryFlushPendingStage();
            }

            ManagerConfig cfg = _store.ConfigSnapshot;
            if (!cfg.TimedAutoSaveEnabled || !_store.IsBound || _isRecoveryLocked() || !IsHostInActiveRun())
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

        internal bool CaptureMidRun(string name, string tag, SaveReason reason)
        {
            if (!_store.IsBound)
            {
                _setStatus(I18n.FromKey("err.store_unavailable"));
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

            List<string> participantIds = CollectReadyParticipantIds();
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
                _pendingStage = null;
                return;
            }

            if (zone.isInRoomTransition) return;

            if (!ReferenceEquals(zone.lastLoadNodeSettings, pending.Transition) ||
                zone.currentNodeIndex != pending.NodeIndex)
            {
                _pendingStage = null;
                return;
            }

            _pendingStage = null;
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

        private static List<string> CollectReadyParticipantIds()
        {
            List<string> ids = new List<string>();
            if (DewPlayer.gamePlayers == null) return null;
            for (int i = 0; i < DewPlayer.gamePlayers.Count; i++)
            {
                DewPlayer p = DewPlayer.gamePlayers[i];
                if (p == null || p.hero == null || string.IsNullOrEmpty(p.guid)) return null;
                ids.Add(p.guid);
            }
            if (ids.Count == 0) return null;
            if (DewPlayer.allHumanPlayers != null)
            {
                for (int i = 0; i < DewPlayer.allHumanPlayers.Count; i++)
                {
                    DewPlayer p = DewPlayer.allHumanPlayers[i];
                    if (p == null || !ids.Contains(p.guid)) return null;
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
