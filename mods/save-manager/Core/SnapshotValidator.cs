using System;
using System.Collections.Generic;
using System.IO;

namespace ShapeOfDreamsSaveManager.Core
{
    public sealed class PlayerSnapshotView
    {
        public string PlayerGuid = "";
        public string HeroType = "";
        public bool IsKnockedOut;
        public bool HasPlayerData;
        public bool HasHeroData;
        public bool HasSkills;
        public bool HasGems;
        public bool HasStatusEffects;
        public Dictionary<string, string> Currencies = new Dictionary<string, string>(StringComparer.Ordinal);
        public List<string> ItemKeys = new List<string>();
        public Dictionary<string, string> ProgressValues = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    public sealed class SnapshotView
    {
        public string RunId = "";
        public int ZoneIndex = -1;
        public int NodeIndex = -1;
        public bool HasLoadNodeSettings;
        public bool AdvanceTurn;
        public bool IsLoadingFromSave;
        public bool HasZoneManager;
        public bool HasPlayGameManager;
        public int VisitedRoomCount;
        public bool TargetRoomPresent;
        public bool TargetRoomTokenValid;
        public List<PlayerSnapshotView> Players = new List<PlayerSnapshotView>();
    }

    public static class SnapshotValidator
    {
        public static readonly string[] CurrencyKeys = new[]
        {
            "DewPlayer::gold",
            "DewPlayer::dreamDust",
            "DewPlayer::platinumCoin"
        };

        public static bool IsProgressKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            return key.EndsWith("::level", StringComparison.Ordinal) ||
                   key.EndsWith("::exp", StringComparison.Ordinal) ||
                   key.EndsWith("::starNormalizedStrength", StringComparison.Ordinal);
        }

        public static void ValidateStageEntry(
            SnapshotView view,
            IEnumerable<string> expectedPlayers,
            string expectedRunId,
            int? expectedZoneIndex,
            int expectedNodeIndex)
        {
            if (view == null) throw new InvalidDataException("Missing snapshot view.");
            ValidateParty(view, expectedPlayers, false);

            if (!view.HasLoadNodeSettings || !view.HasZoneManager || !view.HasPlayGameManager ||
                expectedNodeIndex < 0 || view.NodeIndex != expectedNodeIndex ||
                !view.AdvanceTurn || view.IsLoadingFromSave)
            {
                throw new InvalidDataException("Not a native stage-entry checkpoint.");
            }

            if (string.IsNullOrEmpty(expectedRunId) || !string.Equals(view.RunId, expectedRunId, StringComparison.Ordinal))
            {
                throw new InvalidDataException("Entry checkpoint belongs to another run.");
            }

            if (expectedZoneIndex.HasValue && view.ZoneIndex != expectedZoneIndex.Value)
            {
                throw new InvalidDataException("Entry checkpoint belongs to another zone.");
            }

            if (view.VisitedRoomCount <= expectedNodeIndex || !view.TargetRoomTokenValid)
            {
                throw new InvalidDataException("Entry checkpoint has an invalid room table.");
            }
        }

        public static void ValidateMidRun(SnapshotView view, IEnumerable<string> expectedPlayers)
        {
            if (view == null) throw new InvalidDataException("Missing snapshot view.");
            ValidateParty(view, expectedPlayers, true);
        }

        public static void ValidateParty(SnapshotView view, IEnumerable<string> expectedPlayers, bool requireRoom)
        {
            if (view == null || view.Players == null || view.Players.Count == 0)
            {
                throw new InvalidDataException("No complete party data.");
            }

            HashSet<string> expected = new HashSet<string>(StringComparer.Ordinal);
            if (expectedPlayers != null)
            {
                foreach (string id in expectedPlayers)
                {
                    if (!string.IsNullOrEmpty(id)) expected.Add(id);
                }
            }
            if (expected.Count == 0) throw new InvalidDataException("No expected players provided.");

            HashSet<string> saved = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < view.Players.Count; i++)
            {
                PlayerSnapshotView p = view.Players[i];
                if (p == null || string.IsNullOrEmpty(p.PlayerGuid) || !saved.Add(p.PlayerGuid))
                {
                    throw new InvalidDataException("Missing or duplicate saved player.");
                }
                if (string.IsNullOrEmpty(p.HeroType) || !p.HasPlayerData || !p.HasHeroData ||
                    !p.HasSkills || !p.HasGems || !p.HasStatusEffects)
                {
                    throw new InvalidDataException("Incomplete hero, inventory or effect data for player " + p.PlayerGuid + ".");
                }
            }

            if (!saved.SetEquals(expected))
            {
                throw new InvalidDataException("Snapshot does not contain every expected participant.");
            }

            if (!requireRoom) return;
            if (!view.HasZoneManager || !view.HasPlayGameManager)
            {
                throw new InvalidDataException("Missing game or zone manager state.");
            }
            if (view.NodeIndex < 0 || view.VisitedRoomCount <= view.NodeIndex || !view.TargetRoomPresent)
            {
                throw new InvalidDataException("Current room state was not captured.");
            }
        }

        public static void ValidateRosterMatch(
            IEnumerable<string> savedGuids,
            IEnumerable<string> connectedGuids,
            bool allowPartialParty)
        {
            HashSet<string> saved = ToGuidSet(savedGuids);
            HashSet<string> connected = ToGuidSet(connectedGuids);

            if (saved.Count == 0 || connected.Count == 0)
            {
                throw new InvalidDataException("Party roster is empty.");
            }

            if (allowPartialParty)
            {
                if (!connected.IsSubsetOf(saved))
                {
                    throw new InvalidDataException("An online player is not present in the saved party.");
                }
            }
            else if (!saved.SetEquals(connected))
            {
                throw new InvalidDataException("Online party does not exactly match the saved party.");
            }
        }

        public static void VerifyRestoredPlayers(
            SnapshotView expected,
            SnapshotView actual,
            IEnumerable<string> onlineGuids)
        {
            if (expected == null || actual == null)
            {
                throw new InvalidDataException("Missing restore verification data.");
            }

            HashSet<string> online = ToGuidSet(onlineGuids);
            if (online.Count == 0) throw new InvalidDataException("No online players to verify.");

            Dictionary<string, PlayerSnapshotView> expectedMap = IndexPlayers(expected);
            Dictionary<string, PlayerSnapshotView> actualMap = IndexPlayers(actual);

            if (actualMap.Count != online.Count)
            {
                throw new InvalidDataException("Restored active player count differs from online party.");
            }

            foreach (string guid in online)
            {
                PlayerSnapshotView exp;
                PlayerSnapshotView act;
                if (!expectedMap.TryGetValue(guid, out exp))
                {
                    throw new InvalidDataException("Online player missing from expected snapshot: " + guid);
                }
                if (!actualMap.TryGetValue(guid, out act))
                {
                    throw new InvalidDataException("Restored player missing: " + guid);
                }

                if (!string.Equals(exp.HeroType, act.HeroType, StringComparison.Ordinal))
                {
                    throw new InvalidDataException("Restored hero type differs for " + guid);
                }
                if (exp.IsKnockedOut != act.IsKnockedOut)
                {
                    throw new InvalidDataException("Restored knocked-out state differs for " + guid);
                }

                foreach (KeyValuePair<string, string> currency in exp.Currencies)
                {
                    string actualValue;
                    if (!act.Currencies.TryGetValue(currency.Key, out actualValue) ||
                        !string.Equals(currency.Value, actualValue, StringComparison.Ordinal))
                    {
                        throw new InvalidDataException("Restored currency differs: " + currency.Key);
                    }
                }

                HashSet<string> expItems = new HashSet<string>(exp.ItemKeys, StringComparer.Ordinal);
                HashSet<string> actItems = new HashSet<string>(act.ItemKeys, StringComparer.Ordinal);
                if (!expItems.SetEquals(actItems))
                {
                    throw new InvalidDataException("Restored inventory differs for " + guid);
                }

                foreach (KeyValuePair<string, string> prog in exp.ProgressValues)
                {
                    string actualValue;
                    if (!act.ProgressValues.TryGetValue(prog.Key, out actualValue) ||
                        !string.Equals(prog.Value, actualValue, StringComparison.Ordinal))
                    {
                        throw new InvalidDataException("Restored upgrade progress differs: " + prog.Key);
                    }
                }
            }
        }

        private static HashSet<string> ToGuidSet(IEnumerable<string> guids)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.Ordinal);
            if (guids == null) return set;
            foreach (string g in guids)
            {
                if (!string.IsNullOrEmpty(g)) set.Add(g);
            }
            return set;
        }

        private static Dictionary<string, PlayerSnapshotView> IndexPlayers(SnapshotView view)
        {
            Dictionary<string, PlayerSnapshotView> map = new Dictionary<string, PlayerSnapshotView>(StringComparer.Ordinal);
            if (view.Players == null) return map;
            for (int i = 0; i < view.Players.Count; i++)
            {
                PlayerSnapshotView p = view.Players[i];
                if (p != null && !string.IsNullOrEmpty(p.PlayerGuid))
                {
                    map[p.PlayerGuid] = p;
                }
            }
            return map;
        }
    }
}
