using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace ShapeOfDreamsSaveManager
{
    internal static class SnapshotContract
    {
        internal static void ValidateStageEntry(JObject data, IEnumerable<string> expectedPlayers,
            string runId, int? zoneIndex, int nodeIndex)
        {
            ValidateParty(data, expectedPlayers, false);
            JObject settings = data["loadNodeSettings"] as JObject;
            JObject managers = data["managerPersistentData"] as JObject;
            JObject zone = managers == null ? null : managers["ZoneManager"] as JObject;
            JObject game = managers == null ? null : managers["PlayGameManager"] as JObject;
            if (settings == null || zone == null || game == null || nodeIndex < 0 ||
                (int?)settings["to"] != nodeIndex || (bool?)settings["advanceTurn"] != true ||
                (bool?)settings["isLoadingFromSave"] != false)
                throw new InvalidDataException("Not a native stage-entry checkpoint.");
            string savedRun = (string)game["PlayGameManager::runId"];
            if (string.IsNullOrEmpty(runId) || string.IsNullOrEmpty(savedRun) ||
                (string)JToken.Parse(savedRun) != runId ||
                (zoneIndex.HasValue && (int?)zone["ZoneManager::currentZoneIndex"] != zoneIndex))
                throw new InvalidDataException("Entry checkpoint belongs to another run or zone.");
            string roomsJson = (string)zone["ZoneManager::visitedNodesSaveData"];
            JArray rooms = string.IsNullOrEmpty(roomsJson) ? null : JArray.Parse(roomsJson);
            if (rooms == null || nodeIndex >= rooms.Count ||
                (rooms[nodeIndex].Type != JTokenType.Null && !(rooms[nodeIndex] is JObject)))
                throw new InvalidDataException("Entry checkpoint has an invalid room table.");
            // Null is intentional: native LoadNode must spawn an unvisited room.
            // Non-null is valid when the native route revisits a cleared node.
        }

        internal static bool HasCompleteRoom(JObject data)
        {
            try
            {
                var ids = new List<string>();
                foreach (JObject player in (JArray)data["players"]) ids.Add((string)player["playerGuid"]);
                ValidateParty(data, ids, true);
                return true;
            }
            catch { return false; }
        }
        internal static void ValidateParty(JObject data, IEnumerable<string> expectedPlayers, bool requireRoom)
        {
            HashSet<string> expected = new HashSet<string>(expectedPlayers, StringComparer.Ordinal);
            HashSet<string> saved = new HashSet<string>(StringComparer.Ordinal);
            JArray players = data["players"] as JArray;
            if (players == null || players.Count == 0 || expected.Count == 0) throw new InvalidDataException("No complete party data.");
            foreach (JObject player in players)
            {
                string guid = (string)player["playerGuid"];
                if (string.IsNullOrEmpty(guid) || !saved.Add(guid)) throw new InvalidDataException("Missing or duplicate saved player.");
                if (string.IsNullOrEmpty((string)player["heroType"]) || !(player["playerPersistenceData"] is JObject) ||
                    !(player["heroPersistenceData"] is JObject) || !(player["skills"] is JArray) || !(player["gems"] is JArray) || !(player["statusEffects"] is JArray))
                    throw new InvalidDataException("Incomplete hero, inventory or effect data for a participant.");
            }
            if (!saved.SetEquals(expected)) throw new InvalidDataException("Snapshot does not contain every participant.");
            if (!requireRoom) return;
            JObject managers = data["managerPersistentData"] as JObject;
            JObject zone = managers == null ? null : managers["ZoneManager"] as JObject;
            if (zone == null || !(managers["PlayGameManager"] is JObject)) throw new InvalidDataException("Missing game or zone state.");
            int node = (int?)data.SelectToken("loadNodeSettings.to") ?? -1;
            string roomsJson = (string)zone["ZoneManager::visitedNodesSaveData"];
            JArray rooms = string.IsNullOrEmpty(roomsJson) ? null : JArray.Parse(roomsJson);
            if (node < 0 || rooms == null || node >= rooms.Count || !(rooms[node] is JObject))
                throw new InvalidDataException("Current room state was not captured.");
        }

        // Compare persistent inventory/hero identity, not time-dependent health,
        // position or short-lived effects that can change during room initialization.
        internal static void VerifyRestoredPlayers(JObject expectedData, JObject actualData)
        {
            var actual = new Dictionary<string, JObject>(StringComparer.Ordinal);
            foreach (JObject player in (JArray)actualData["players"]) actual.Add((string)player["playerGuid"], player);
            foreach (JObject saved in (JArray)expectedData["players"])
            {
                JObject player;
                if (!actual.TryGetValue((string)saved["playerGuid"], out player)) throw new InvalidDataException("A restored player is missing.");
                foreach (string key in new[] { "heroType", "isHeroKnockedOut" })
                    if (!JToken.DeepEquals(saved[key], player[key])) throw new InvalidDataException("Restored player state differs: " + key);
                foreach (string currency in new[] { "DewPlayer::gold", "DewPlayer::dreamDust", "DewPlayer::platinumCoin" })
                {
                    JToken expected = saved["playerPersistenceData"][currency];
                    if (expected != null && !JToken.DeepEquals(expected, player["playerPersistenceData"][currency]))
                        throw new InvalidDataException("Restored currency differs: " + currency);
                }
                foreach (string collection in new[] { "skills", "gems" })
                {
                    if (!ItemKeys(saved[collection] as JArray).SetEquals(ItemKeys(player[collection] as JArray)))
                        throw new InvalidDataException("Restored inventory differs: " + collection);
                    foreach (JObject item in (JArray)saved[collection])
                        foreach (JObject restored in (JArray)player[collection])
                            if (ItemKey(item) == ItemKey(restored)) VerifyProgress(item["persistenceData"] as JObject, restored["persistenceData"] as JObject);
                }
                VerifyProgress(saved["heroPersistenceData"] as JObject, player["heroPersistenceData"] as JObject);
            }
            if (actual.Count != ((JArray)expectedData["players"]).Count) throw new InvalidDataException("Restored party size differs.");
        }

        private static HashSet<string> ItemKeys(JArray items)
        {
            if (items == null) throw new InvalidDataException("Missing inventory.");
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (JObject item in items)
                if (!keys.Add(ItemKey(item)))
                    throw new InvalidDataException("Duplicate inventory location/resource.");
            return keys;
        }

        private static string ItemKey(JObject item) { return item["location"] + "|" + item["resType"] + "|" + item["resId"]; }

        private static void VerifyProgress(JObject expected, JObject actual)
        {
            if (expected == null) return;
            foreach (JProperty property in expected.Properties())
                if ((property.Name.EndsWith("::level", StringComparison.Ordinal) || property.Name.EndsWith("::exp", StringComparison.Ordinal) ||
                    property.Name.EndsWith("::starNormalizedStrength", StringComparison.Ordinal)) &&
                    (actual == null || !JToken.DeepEquals(property.Value, actual[property.Name])))
                    throw new InvalidDataException("Restored upgrade progress differs: " + property.Name);
        }
    }
}
