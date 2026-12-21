using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ShapeOfDreamsSaveManager.Core;

namespace ShapeOfDreamsSaveManager.Capture
{
    internal static class GameDataAdapter
    {
        internal static SnapshotView ToSnapshotView(DewPersistence.GameData data)
        {
            SnapshotView view = new SnapshotView();
            if (data == null) return view;

            if (data.loadNodeSettings != null)
            {
                view.HasLoadNodeSettings = true;
                view.NodeIndex = data.loadNodeSettings.to;
                view.AdvanceTurn = data.loadNodeSettings.advanceTurn;
                view.IsLoadingFromSave = data.loadNodeSettings.isLoadingFromSave;
            }

            Dictionary<string, string> zoneData;
            if (data.managerPersistentData != null &&
                data.managerPersistentData.TryGetValue("ZoneManager", out zoneData) &&
                zoneData != null)
            {
                view.HasZoneManager = true;
                string zIdxRaw;
                if (zoneData.TryGetValue("ZoneManager::currentZoneIndex", out zIdxRaw))
                {
                    int zIdx;
                    if (int.TryParse(UnwrapJsonString(zIdxRaw), out zIdx)) view.ZoneIndex = zIdx;
                }

                string roomsJson;
                if (zoneData.TryGetValue("ZoneManager::visitedNodesSaveData", out roomsJson) &&
                    !string.IsNullOrEmpty(roomsJson))
                {
                    try
                    {
                        JArray rooms = JArray.Parse(roomsJson);
                        view.VisitedRoomCount = rooms.Count;
                        if (view.NodeIndex >= 0 && view.NodeIndex < rooms.Count)
                        {
                            JToken token = rooms[view.NodeIndex];
                            view.TargetRoomPresent = token is JObject;
                            view.TargetRoomTokenValid = token.Type == JTokenType.Null || token is JObject;
                        }
                    }
                    catch
                    {
                        view.VisitedRoomCount = 0;
                        view.TargetRoomPresent = false;
                        view.TargetRoomTokenValid = false;
                    }
                }
            }

            Dictionary<string, string> gameData;
            if (data.managerPersistentData != null &&
                data.managerPersistentData.TryGetValue("PlayGameManager", out gameData) &&
                gameData != null)
            {
                view.HasPlayGameManager = true;
                string runRaw;
                if (gameData.TryGetValue("PlayGameManager::runId", out runRaw))
                {
                    view.RunId = UnwrapJsonString(runRaw);
                }
            }

            if (data.players != null)
            {
                for (int i = 0; i < data.players.Count; i++)
                {
                    DewPersistence.PlayerData p = data.players[i];
                    if (p == null) continue;
                    view.Players.Add(ToPlayerView(p));
                }
            }

            return view;
        }

        private static PlayerSnapshotView ToPlayerView(DewPersistence.PlayerData p)
        {
            PlayerSnapshotView pv = new PlayerSnapshotView();
            pv.PlayerGuid = p.playerGuid ?? "";
            pv.HeroType = p.heroType ?? "";
            pv.IsKnockedOut = p.isHeroKnockedOut;
            pv.HasPlayerData = p.playerPersistenceData != null;
            pv.HasHeroData = p.heroPersistenceData != null;
            pv.HasSkills = p.skills != null;
            pv.HasGems = p.gems != null;
            pv.HasStatusEffects = p.statusEffects != null;

            if (p.playerPersistenceData != null)
            {
                for (int i = 0; i < SnapshotValidator.CurrencyKeys.Length; i++)
                {
                    string key = SnapshotValidator.CurrencyKeys[i];
                    string val;
                    if (p.playerPersistenceData.TryGetValue(key, out val))
                    {
                        pv.Currencies[key] = (val ?? "").Trim();
                    }
                }
            }

            CollectProgress(p.heroPersistenceData, "hero:", pv.ProgressValues);

            if (p.skills != null)
            {
                for (int i = 0; i < p.skills.Count; i++)
                {
                    DewPersistence.SkillData s = p.skills[i];
                    if (s == null) continue;
                    string itemKey = "S|" + s.location + "|" + s.resType + "|" + (s.resId ?? "");
                    pv.ItemKeys.Add(itemKey);
                    CollectProgress(s.persistenceData, itemKey + "|", pv.ProgressValues);
                }
            }

            if (p.gems != null)
            {
                for (int i = 0; i < p.gems.Count; i++)
                {
                    DewPersistence.GemData g = p.gems[i];
                    if (g == null) continue;
                    string itemKey = "G|" + g.location + "|" + g.resType + "|" + (g.resId ?? "");
                    pv.ItemKeys.Add(itemKey);
                    CollectProgress(g.persistenceData, itemKey + "|", pv.ProgressValues);
                }
            }

            return pv;
        }

        private static void CollectProgress(
            Dictionary<string, string> dict,
            string prefix,
            Dictionary<string, string> target)
        {
            if (dict == null) return;
            foreach (KeyValuePair<string, string> kv in dict)
            {
                if (SnapshotValidator.IsProgressKey(kv.Key))
                {
                    target[prefix + kv.Key] = (kv.Value ?? "").Trim();
                }
            }
        }

        internal static void PopulateRecordMetadata(DewPersistence.GameData data, SlotRecord record)
        {
            if (data == null || record == null) return;

            record.IsMultiplayer = data.isMultiplayer;
            record.LobbyTypeName = data.lobbyType.ToString();
            record.NodeIndex = data.loadNodeSettings == null ? -1 : data.loadNodeSettings.to;
            if (data.loadNodeSettings != null && data.loadNodeSettings.newZone != null)
            {
                record.ZoneName = data.loadNodeSettings.newZone.name ?? "";
            }

            Dictionary<string, string> gameMgr;
            if (data.managerPersistentData != null &&
                data.managerPersistentData.TryGetValue("PlayGameManager", out gameMgr) &&
                gameMgr != null)
            {
                string runRaw;
                if (gameMgr.TryGetValue("PlayGameManager::runId", out runRaw))
                {
                    record.RunId = UnwrapJsonString(runRaw);
                }
                string diffRaw;
                if (gameMgr.TryGetValue("PlayGameManager::difficulty", out diffRaw))
                {
                    record.DifficultyName = ResolveAssetName(diffRaw);
                }
                string elapsedRaw;
                if (gameMgr.TryGetValue("PlayGameManager::elapsedGameTime", out elapsedRaw))
                {
                    float elapsed;
                    if (float.TryParse(UnwrapJsonString(elapsedRaw), NumberStyles.Float, CultureInfo.InvariantCulture, out elapsed))
                    {
                        record.ElapsedSeconds = elapsed > 0f ? (int)elapsed : 0;
                    }
                }
            }

            Dictionary<string, string> zoneMgr;
            if (data.managerPersistentData != null &&
                data.managerPersistentData.TryGetValue("ZoneManager", out zoneMgr) &&
                zoneMgr != null)
            {
                string zIdxRaw;
                if (zoneMgr.TryGetValue("ZoneManager::currentZoneIndex", out zIdxRaw))
                {
                    int zIdx;
                    if (int.TryParse(UnwrapJsonString(zIdxRaw), out zIdx)) record.ZoneIndex = zIdx;
                }
                if (string.IsNullOrEmpty(record.ZoneName))
                {
                    string zRaw;
                    if (zoneMgr.TryGetValue("ZoneManager::currentZone", out zRaw))
                    {
                        record.ZoneName = ResolveAssetName(zRaw);
                    }
                }
                string roomsJson;
                if (zoneMgr.TryGetValue("ZoneManager::visitedNodesSaveData", out roomsJson) &&
                    !string.IsNullOrEmpty(roomsJson) && record.NodeIndex >= 0)
                {
                    try
                    {
                        JArray rooms = JArray.Parse(roomsJson);
                        record.HasCurrentRoomData = record.NodeIndex < rooms.Count && rooms[record.NodeIndex] is JObject;
                    }
                    catch
                    {
                        record.HasCurrentRoomData = false;
                    }
                }
            }

            record.Players = new List<PlayerSummary>();
            if (data.players != null)
            {
                for (int i = 0; i < data.players.Count; i++)
                {
                    DewPersistence.PlayerData p = data.players[i];
                    if (p == null) continue;
                    PlayerSummary ps = new PlayerSummary();
                    ps.Guid = p.playerGuid ?? "";
                    ps.Name = p.playerName ?? "";
                    ps.HeroType = p.heroType ?? "";
                    ps.IsKnockedOut = p.isHeroKnockedOut;
                    if (p.playerPersistenceData != null)
                    {
                        ps.Gold = ParseDictInt(p.playerPersistenceData, "DewPlayer::gold");
                        ps.DreamDust = ParseDictInt(p.playerPersistenceData, "DewPlayer::dreamDust");
                        ps.PlatinumCoin = ParseDictInt(p.playerPersistenceData, "DewPlayer::platinumCoin");
                    }
                    if (p.heroPersistenceData != null)
                    {
                        int level = ParseDictInt(p.heroPersistenceData, "EntityStatus::level");
                        if (level <= 0) level = ParseDictInt(p.heroPersistenceData, "Hero::level");
                        ps.Level = level;
                    }
                    if (p.skills != null)
                    {
                        for (int s = 0; s < p.skills.Count; s++)
                        {
                            if (p.skills[s] != null && !string.IsNullOrEmpty(p.skills[s].resId))
                            {
                                ps.SkillIds.Add(p.skills[s].resId);
                            }
                        }
                    }
                    if (p.gems != null)
                    {
                        for (int g = 0; g < p.gems.Count; g++)
                        {
                            if (p.gems[g] != null && !string.IsNullOrEmpty(p.gems[g].resId))
                            {
                                ps.GemIds.Add(p.gems[g].resId);
                            }
                        }
                    }
                    record.Players.Add(ps);
                }
            }
            record.ParticipantCount = record.Players.Count;
        }

        internal static string ExtractRunAchievementsJson(DewProfileContinue profileContinue, string runId)
        {
            if (profileContinue == null || profileContinue.achContinueData == null || string.IsNullOrEmpty(runId))
            {
                return null;
            }
            List<DewPersistence.AchievementsData> matched = new List<DewPersistence.AchievementsData>();
            for (int i = 0; i < profileContinue.achContinueData.Count; i++)
            {
                DewPersistence.AchievementsData item = profileContinue.achContinueData[i];
                if (item != null && string.Equals(item.runId, runId, StringComparison.Ordinal))
                {
                    matched.Add(item);
                }
            }
            return matched.Count == 0 ? null : DewPersistence.ToJson(matched, null);
        }

        internal static LoadNodeSettings CreateCurrentLoadNodeSettings(int currentNode)
        {
            LoadNodeSettings settings = new LoadNodeSettings();
            settings.from = -1;
            settings.to = currentNode;
            settings.advanceTurn = false;
            settings.isSidetrackTransition = false;
            settings.newZoneNoAdvance = false;
            settings.isLoadingFromSave = true;
            settings.isTravelingRoom = false;
            settings.isTravelingZone = false;
            settings.isWhiteTransition = false;
            settings.dontDoRiftTransition = false;
            settings.dontStopLoading = false;
            return settings;
        }

        internal static string GetLocalizedHeroName(string heroType)
        {
            if (string.IsNullOrEmpty(heroType)) return "?";
            string localized;
            if (TryGetGameUiText(heroType + "_Name", out localized)) return localized;
            return heroType;
        }

        internal static string GetLocalizedZoneName(string zoneName)
        {
            string name = ResolveAssetName(zoneName);
            if (string.IsNullOrEmpty(name)) return "";
            string localized;
            if (TryGetGameUiText(name + "_Name", out localized)) return localized;
            return name;
        }

        internal static string GetLocalizedDifficulty(string difficultyName)
        {
            string name = ResolveAssetName(difficultyName);
            if (string.IsNullOrEmpty(name)) return "?";
            string localized;
            if (TryGetGameUiText("Difficulty_" + name + "_Name", out localized)) return localized;
            return name;
        }

        internal static string GetLocalizedGameMode(SlotRecord record)
        {
            if (record == null) return "";
            string localized;
            if (!record.IsMultiplayer)
            {
                return TryGetGameUiText("Title_DreamAlone", out localized) ? localized : I18n.T("ui.label.solo");
            }
            if (!string.IsNullOrEmpty(record.LobbyTypeName) &&
                TryGetGameUiText("Lobby_Type_" + record.LobbyTypeName, out localized))
            {
                return localized;
            }
            return I18n.T("ui.label.coop");
        }

        internal static string GetPrimaryHeroName(SlotRecord record)
        {
            if (record == null || record.Players == null || record.Players.Count == 0) return "?";
            PlayerSummary first = record.Players[0];
            return first == null ? "?" : GetLocalizedHeroName(first.HeroType);
        }

        internal static string FormatCompactRowSubtitle(SlotRecord record)
        {
            if (record == null) return "";
            string hero = GetPrimaryHeroName(record);
            string node = record.NodeIndex >= 0 ? I18n.F("ui.label.node", record.NodeIndex + 1) : "";
            string zone = GetLocalizedZoneName(record.ZoneName);
            string duration = record.ElapsedSeconds > 0 ? I18n.FormatDuration(record.ElapsedSeconds) : "";
            string players = record.ParticipantCount > 1 ? I18n.F("ui.label.players", record.ParticipantCount) : GetLocalizedGameMode(record);

            string result = hero;
            if (!string.IsNullOrEmpty(zone)) result += " · " + zone;
            if (!string.IsNullOrEmpty(node)) result += " · " + node;
            if (!string.IsNullOrEmpty(players)) result += " · " + players;
            if (!string.IsNullOrEmpty(duration)) result += " · " + duration;
            return result;
        }

        internal static bool TryGetGameUiText(string key, out string value)
        {
            value = "";
            if (string.IsNullOrEmpty(key)) return false;
            try
            {
                if (DewLocalization.TryGetUIValue(key, out value) && !string.IsNullOrEmpty(value))
                {
                    return true;
                }
            }
            catch
            {
            }
            return false;
        }

        private static int ParseDictInt(Dictionary<string, string> dict, string key)
        {
            string raw;
            if (dict == null || !dict.TryGetValue(key, out raw)) return 0;
            int value;
            return int.TryParse(UnwrapJsonString(raw), out value) ? value : 0;
        }

        private static string UnwrapJsonString(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string trimmed = raw.Trim();
            if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[trimmed.Length - 1] == '"')
            {
                try { return JsonConvert.DeserializeObject<string>(trimmed) ?? ""; }
                catch { return trimmed.Trim('"'); }
            }
            return trimmed;
        }

        private static PropertyInfo _resourceDbProp;
        private static FieldInfo _guidToNameField;
        private static bool _resourceDbResolved;

        private static string ResolveAssetName(string raw)
        {
            string id = UnwrapAssetName(raw);
            if (string.IsNullOrEmpty(id)) return "";
            try
            {
                if (!_resourceDbResolved)
                {
                    _resourceDbResolved = true;
                    _resourceDbProp = typeof(DewResources).GetProperty("database", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (_resourceDbProp != null)
                    {
                        _guidToNameField = _resourceDbProp.PropertyType.GetField("guidToName", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    }
                }
                if (_resourceDbProp != null && _guidToNameField != null)
                {
                    object db = _resourceDbProp.GetValue(null, null);
                    if (db != null)
                    {
                        Dictionary<string, string> map = _guidToNameField.GetValue(db) as Dictionary<string, string>;
                        string resolved;
                        if (map != null && map.TryGetValue(id, out resolved) && !string.IsNullOrEmpty(resolved))
                        {
                            return resolved;
                        }
                    }
                }
            }
            catch
            {
            }
            return id;
        }

        private static string UnwrapAssetName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string trimmed = raw.Trim();
            if (trimmed.StartsWith("{", StringComparison.Ordinal))
            {
                try
                {
                    JObject obj = JObject.Parse(trimmed);
                    return (string)obj["name"] ?? "";
                }
                catch { return ""; }
            }
            string unquoted = UnwrapJsonString(trimmed);
            int pipe = unquoted.IndexOf('|');
            if (pipe >= 0 && pipe + 1 < unquoted.Length) return unquoted.Substring(pipe + 1);
            return unquoted;
        }
    }
}
