using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ShapeOfDreamsSaveManager
{
    public partial class ShapeOfDreamsSaveManager
    {
        private sealed class StageEntryCheckpoint
        {
            internal GameManager Session;
            internal LoadNodeSettings Transition;
            internal string RunId, ProfileGuid, FileName, OuterJson;
            internal int ZoneIndex, NodeIndex;
        }

        private StageEntryCheckpoint _stageEntryCheckpoint;

        private void CaptureStageEntryCheckpoint(GameManager session, LoadNodeSettings settings, string before)
        {
            ZoneManager zone = ZoneManager.softInstance;
            if (!_config.autoSaveOnStageClear || _hotLoadInProgress || SafeSessionHotLoadBridge.IsArmed || session == null || !session.isServer ||
                zone == null || !zone.isInRoomTransition || settings == null ||
                !ReferenceEquals(zone.lastLoadNodeSettings, settings) || settings.isLoadingFromSave || !settings.advanceTurn)
                return;

            // The native checkpoint is created after leaving/settling the old room,
            // before spawning the new one. Freeze these bytes; a live-room snapshot
            // would make the loader treat an unfinished combat room as a revisit.
            _stageEntryCheckpoint = null;
            try
            {
                string current = DewSave.profileContinue == null ? null : DewSave.profileContinue.continueData;
                if (string.IsNullOrEmpty(current) || string.Equals(before, current, StringComparison.Ordinal)) return;
                JObject data = JObject.Parse(current);
                var ids = new List<string>();
                foreach (DewPlayer player in DewPlayer.gamePlayers)
                {
                    if (player == null || player.hero == null || string.IsNullOrEmpty(player.guid)) return;
                    ids.Add(player.guid);
                }
                foreach (DewPlayer player in DewPlayer.allHumanPlayers)
                    if (player == null || !ids.Contains(player.guid)) return;
                SnapshotContract.ValidateStageEntry(data, ids, session.runId, zone.currentZoneIndex, settings.to);
                _stageEntryCheckpoint = new StageEntryCheckpoint {
                    Session = session, Transition = settings, RunId = session.runId,
                    ProfileGuid = DewSave.profileMain == null ? "" : DewSave.profileMain.guid,
                    ZoneIndex = zone.currentZoneIndex, NodeIndex = settings.to,
                    FileName = Path.GetFileName(DewSave.profileContinuePath),
                    OuterJson = new JObject(new JProperty("root", JObject.Parse(DewPersistence.ToJson(DewSave.profileContinue, null)))).ToString()
                };
            }
            catch (Exception ex) { Debug.LogWarning("[ShapeOfDreamsSaveManager] Entry checkpoint rejected: " + ex.Message); }
        }

        private StageEntryCheckpoint GetStageEntryCheckpoint(StageAutoSaveTracker.Ticket ticket)
        {
            StageEntryCheckpoint checkpoint = _stageEntryCheckpoint;
            ZoneManager zone = ZoneManager.softInstance;
            if (checkpoint == null || ticket == null || zone == null ||
                !ReferenceEquals(checkpoint.Session, GameManager.softInstance) ||
                !ReferenceEquals(checkpoint.Transition, zone.lastLoadNodeSettings) ||
                checkpoint.RunId != ticket.RunId || checkpoint.ZoneIndex != ticket.ZoneIndex ||
                checkpoint.NodeIndex != ticket.NodeIndex ||
                checkpoint.ProfileGuid != (DewSave.profileMain == null ? "" : DewSave.profileMain.guid)) return null;
            return checkpoint;
        }

        [HarmonyPatch(typeof(GameManager), "SaveContinueData")]
        private static class StageEntryCheckpointPatch
        {
            private static void Prefix(out string __state)
            {
                __state = DewSave.profileContinue == null ? null : DewSave.profileContinue.continueData;
            }
            private static void Postfix(GameManager __instance, LoadNodeSettings __0, string __state)
            {
                if (Instance != null) Instance.CaptureStageEntryCheckpoint(__instance, __0, __state);
            }
        }
    }
}
