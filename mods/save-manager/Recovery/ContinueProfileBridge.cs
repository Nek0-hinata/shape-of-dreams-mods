using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
using ShapeOfDreamsSaveManager.Capture;
using ShapeOfDreamsSaveManager.Core;

namespace ShapeOfDreamsSaveManager.Recovery
{
    internal static class ContinueProfileBridge
    {
        internal static ArchiveEnvelope CaptureCurrentLiveEnvelope(string label, string gameVersion)
        {
            string profileGuid = DewSave.profileMain == null ? "" : (DewSave.profileMain.guid ?? "");
            DewProfileContinue live = DewSave.profileContinue;
            string continueJson = live == null ? null : live.continueData;
            DewPersistence.GameData data = null;

            GameManager gm = GameManager.softInstance;
            ZoneManager zone = ZoneManager.softInstance;
            if (gm != null && gm.isServer && gm.IsEligibleForMidRunSave() &&
                zone != null && !zone.isInRoomTransition &&
                zone.currentNodeIndex >= 0 && zone.currentNodeIndex < zone.visitedNodesSaveData.Count)
            {
                int node = zone.currentNodeIndex;
                DewPersistence.RoomData prev = zone.visitedNodesSaveData[node];
                try
                {
                    gm.CollectAllPlayersRejoinData();
                    zone.visitedNodesSaveData[node] = DewPersistence.SerializeRoomData();
                    DewPersistence.GameData liveData = DewPersistence.SerializeGameData(
                        GameDataAdapter.CreateCurrentLoadNodeSettings(node));
                    if (liveData != null && liveData.Validate())
                    {
                        data = liveData;
                        continueJson = DewPersistence.ToJson(liveData, null);
                    }
                }
                catch
                {
                }
                finally
                {
                    zone.visitedNodesSaveData[node] = prev;
                }
            }

            if (string.IsNullOrEmpty(continueJson))
            {
                return null;
            }
            if (data == null)
            {
                try { data = DewPersistence.FromJson<DewPersistence.GameData>(continueJson, null); }
                catch { data = null; }
            }

            SlotRecord record = new SlotRecord();
            record.SchemaVersion = 2;
            record.Name = label;
            record.Tag = "Backup";
            record.CreatedUtc = DateTime.UtcNow.ToString("o");
            record.ProfileGuid = profileGuid;
            record.GameVersion = gameVersion ?? "";
            record.Kind = SlotKind.Backup;
            record.Reason = SaveReason.PreRestoreBackup;
            record.IsBackup = true;
            if (data != null) GameDataAdapter.PopulateRecordMetadata(data, record);

            ArchiveEnvelope env = new ArchiveEnvelope();
            env.SchemaVersion = 2;
            env.Record = record;
            env.ContinueDataJson = continueJson;
            env.RunAchievementsJson = GameDataAdapter.ExtractRunAchievementsJson(live, record.RunId);
            env.ContinueEpoch = live == null ? 0L : live.continueEpoch;
            env.ContinueStampUnix = live == null ? 0L : live.continueStampUnix;
            return env;
        }

        internal static void ApplyToOfficialContinue(ArchiveEnvelope envelope, DewPersistence.GameData validatedData)
        {
            if (envelope == null || validatedData == null)
            {
                throw new InvalidDataException("Missing validated save data.");
            }
            string path = DewSave.profileContinuePath;
            if (string.IsNullOrEmpty(path))
            {
                throw new InvalidOperationException("Continue profile path is unavailable.");
            }

            DewProfileContinue previousObj = DewSave.profileContinue;
            byte[] previousDisk = File.Exists(path) ? File.ReadAllBytes(path) : null;

            DewProfileContinue next = new DewProfileContinue();
            if (previousObj != null && previousObj.achContinueData != null)
            {
                next.achContinueData = new List<DewPersistence.AchievementsData>(previousObj.achContinueData);
            }
            MergeRunAchievements(next, envelope.Record == null ? "" : envelope.Record.RunId, envelope.RunAchievementsJson);
            next.continueData = envelope.ContinueDataJson;
            next.continueEpoch = envelope.ContinueEpoch;
            next.continueStampUnix = envelope.ContinueStampUnix;

            try
            {
                next.Validate();
                if (string.IsNullOrEmpty(next.continueData))
                {
                    throw new InvalidDataException("Continue profile validation rejected the save.");
                }
                DewSave.profileContinue = next;
                DewSave.SaveProfileContinue(true);
                VerifyContinueOnDisk(path, next.continueData);
            }
            catch
            {
                DewSave.profileContinue = previousObj;
                if (previousDisk != null) ArchiveCodec.WriteAtomic(path, previousDisk);
                else if (File.Exists(path)) File.Delete(path);
                throw;
            }
        }

        internal static void MergeRunAchievementsInMemory(ArchiveEnvelope envelope)
        {
            if (envelope == null || string.IsNullOrEmpty(envelope.RunAchievementsJson)) return;
            if (DewSave.profileContinue == null) DewSave.profileContinue = new DewProfileContinue();
            MergeRunAchievements(
                DewSave.profileContinue,
                envelope.Record == null ? "" : envelope.Record.RunId,
                envelope.RunAchievementsJson);
        }

        private static void MergeRunAchievements(DewProfileContinue target, string runId, string runAchJson)
        {
            if (target == null || string.IsNullOrEmpty(runAchJson)) return;
            try
            {
                List<DewPersistence.AchievementsData> incoming =
                    DewPersistence.FromJson<List<DewPersistence.AchievementsData>>(runAchJson, null);
                if (incoming == null || incoming.Count == 0) return;
                if (target.achContinueData == null)
                {
                    target.achContinueData = new List<DewPersistence.AchievementsData>();
                }
                if (!string.IsNullOrEmpty(runId))
                {
                    target.achContinueData.RemoveAll(delegate(DewPersistence.AchievementsData item)
                    {
                        return item != null && string.Equals(item.runId, runId, StringComparison.Ordinal);
                    });
                }
                for (int i = 0; i < incoming.Count; i++)
                {
                    if (incoming[i] != null) target.achContinueData.Add(incoming[i]);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Dreamtrace] Achievement continue merge skipped: " + ex.Message);
            }
        }

        private static void VerifyContinueOnDisk(string path, string expected)
        {
            if (!File.Exists(path))
            {
                throw new IOException("Continue file was not written to disk.");
            }
            string raw = File.ReadAllText(path).TrimStart('\uFEFF');
            JObject outer = JObject.Parse(raw);
            string actual = (string)outer.SelectToken("root.continueData");
            if (!string.Equals(expected ?? "", actual ?? "", StringComparison.Ordinal))
            {
                throw new IOException("Continue file contents on disk differ from expected save.");
            }
        }

        internal static void RefreshTitleContinueButton()
        {
            if (GameManager.softInstance != null) return;
            try
            {
                UI_Title_ContinueDreaming[] views =
                    UnityEngine.Object.FindObjectsOfType<UI_Title_ContinueDreaming>(true);
                for (int i = 0; i < views.Length; i++)
                {
                    UI_Title_ContinueDreaming view = views[i];
                    if (view == null || !view.gameObject.scene.IsValid()) continue;
                    view.gameObject.SetActive(false);
                    view.gameObject.SetActive(true);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Dreamtrace] Title Continue button refresh skipped: " + ex.Message);
            }
        }
    }
}
