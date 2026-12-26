using System;
using System.Collections.Generic;
using ShapeOfDreamsStarChart.Core;

namespace ShapeOfDreamsStarChart.Run
{
    /// <summary>
    /// Bridges DewSave.ConsumeGameResult / DewProfile.lastGameResults / DewProfileStats
    /// to lossless RunHistoryStore and lazy version-cached CareerAggregator.
    /// Zero disk I/O during Title Screen or Hero Select; backfills lazily on demand.
    /// </summary>
    internal sealed class RunArchiveService : IDisposable
    {
        private readonly RunHistoryStore _historyStore;
        private readonly CareerAggregator _aggregator = new CareerAggregator();

        private string _boundProfileGuid = string.Empty;
        private string _rootDir = string.Empty;
        private bool _backfilled;
        private int _statsEpoch;

        public RunHistoryStore Store { get { return _historyStore; } }

        public RunArchiveService(RunHistoryStore store)
        {
            _historyStore = store;
        }

        public void InitializeRoot(string rootDir)
        {
            _rootDir = rootDir;
            EnsureBoundToCurrentProfile();
        }

        public void EnsureBoundToCurrentProfile()
        {
            if (string.IsNullOrEmpty(_rootDir) || DewSave.profileMain == null) return;
            string guid = DewSave.profileMain.guid ?? "default";
            if (string.Equals(guid, _boundProfileGuid, StringComparison.Ordinal)) return;

            _boundProfileGuid = guid;
            _backfilled = false;
            _historyStore.BindProfileDirectory(_rootDir, guid);
            _aggregator.Invalidate();
        }

        /// <summary>
        /// Called from DewSave.ConsumeGameResult Postfix while session managers still hold
        /// activeLucidDreams and selectedDejavuItem (which vanilla DewGameResult omits!).
        /// </summary>
        public void ArchiveGameResult(DewGameResult result)
        {
            if (result == null || string.IsNullOrEmpty(result.runId)) return;
            EnsureBoundToCurrentProfile();

            List<string> lucidDreams = new List<string>();
            GameSettingsManager gs = NetworkedManagerBase<GameSettingsManager>.softInstance;
            if (gs != null && gs.activeLucidDreams != null)
            {
                for (int i = 0; i < gs.activeLucidDreams.Count; i++)
                {
                    if (!string.IsNullOrEmpty(gs.activeLucidDreams[i])) lucidDreams.Add(gs.activeLucidDreams[i]);
                }
            }

            string localDejavu = DewPlayer.local != null ? (DewPlayer.local.selectedDejavuItem ?? string.Empty) : string.Empty;
            int loopIdx = 0;
            ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;
            if (zm != null) loopIdx = zm.loopIndex;

            ArchivedRunRecord record = ConvertResult(result, false, lucidDreams, localDejavu, loopIdx);
            if (record != null)
            {
                _historyStore.UpsertRun(record);
                _statsEpoch++;
                _aggregator.Invalidate();
            }
        }

        /// <summary>
        /// Lazy backfill + CareerSummary computation invoked ONLY when user opens the Career tab.
        /// Guarantees zero Hero-Select / Title FPS drop.
        /// </summary>
        public CareerSummary GetCareerSummaryLazy()
        {
            EnsureBoundToCurrentProfile();
            EnsureBackfilledFromProfile();

            List<ArchivedRunRecord> runs = _historyStore.GetRunsSnapshot();
            ProfileLifetimeStatsSnapshot profileSnap = BuildProfileStatsSnapshot();
            int combinedVersion = (_historyStore.Version * 397) ^ _statsEpoch;
            return _aggregator.GetOrCompute(combinedVersion, profileSnap, runs);
        }

        public List<ArchivedRunRecord> GetArchivedRunsLazy()
        {
            EnsureBoundToCurrentProfile();
            EnsureBackfilledFromProfile();
            return _historyStore.GetRunsSnapshot();
        }

        public void InvalidateCache()
        {
            _statsEpoch++;
            _aggregator.Invalidate();
        }

        public static RunSnapshotData CaptureFromGameResult(DewGameResult result, int playerIndex)
        {
            if (result == null) return null;
            List<string> lucids = new List<string>();
            GameSettingsManager gs = NetworkedManagerBase<GameSettingsManager>.softInstance;
            if (gs != null && gs.activeLucidDreams != null)
            {
                for (int i = 0; i < gs.activeLucidDreams.Count; i++) lucids.Add(gs.activeLucidDreams[i]);
            }
            string dejavu = DewPlayer.local != null ? (DewPlayer.local.selectedDejavuItem ?? string.Empty) : string.Empty;
            int loopIdx = NetworkedManagerBase<ZoneManager>.softInstance != null ? NetworkedManagerBase<ZoneManager>.softInstance.loopIndex : 0;
            ArchivedRunRecord rec = ConvertResult(result, false, lucids, dejavu, loopIdx);
            return rec != null ? rec.ToRunSnapshot(playerIndex) : null;
        }

        private void EnsureBackfilledFromProfile()
        {
            if (_backfilled || DewSave.profileMain == null) return;
            _backfilled = true;

            List<ArchivedRunRecord> candidates = new List<ArchivedRunRecord>();
            HashSet<string> favIds = new HashSet<string>(StringComparer.Ordinal);

            if (DewSave.profileMain.favoriteGameResults != null)
            {
                for (int i = 0; i < DewSave.profileMain.favoriteGameResults.Count; i++)
                {
                    DewGameResult fav = DewSave.profileMain.favoriteGameResults[i];
                    if (fav != null && !string.IsNullOrEmpty(fav.runId))
                    {
                        favIds.Add(fav.runId);
                        ArchivedRunRecord r = ConvertResult(fav, true, null, string.Empty, 0);
                        if (r != null) candidates.Add(r);
                    }
                }
            }

            if (DewSave.profileMain.lastGameResults != null)
            {
                for (int i = 0; i < DewSave.profileMain.lastGameResults.Count; i++)
                {
                    DewGameResult res = DewSave.profileMain.lastGameResults[i];
                    if (res == null || string.IsNullOrEmpty(res.runId)) continue;
                    ArchivedRunRecord r = ConvertResult(res, favIds.Contains(res.runId), null, string.Empty, 0);
                    if (r != null) candidates.Add(r);
                }
            }

            if (candidates.Count > 0)
            {
                _historyStore.BackfillMissing(candidates);
            }
        }

        private static ProfileLifetimeStatsSnapshot BuildProfileStatsSnapshot()
        {
            ProfileLifetimeStatsSnapshot snap = new ProfileLifetimeStatsSnapshot();
            DewProfileStats ps = DewSave.profileStats;
            if (ps == null) return snap;

            if (ps.total != null)
            {
                snap.TotalPlayCount = ps.total.playCount;
                snap.TotalWins = ps.total.wins;
                snap.TotalLoses = ps.total.loses;
                snap.TotalPlayTimeMinutes = ps.total.playTimeMinutes;
                snap.TotalMasteryLevel = ps.total.masteryLevel;
            }

            if (ps.heroes != null)
            {
                foreach (KeyValuePair<string, DewProfileStats.HeroData> kv in ps.heroes)
                {
                    if (kv.Value == null) continue;
                    HeroLifetimeStatInput h = new HeroLifetimeStatInput();
                    h.HeroKey = kv.Key;
                    h.PlayCount = kv.Value.playCount;
                    h.Wins = kv.Value.wins;
                    h.Loses = kv.Value.loses;
                    h.MasteryLevel = kv.Value.masteryLevel;
                    h.CompletedLimboDepth = kv.Value.completedLimboDepth;
                    h.PlayTimeMinutes = kv.Value.playTimeMinutes;
                    h.PureWhiteDreams = kv.Value.pureWhiteDreams;
                    h.MaxVisitedWorlds = kv.Value.maxVisitedWorlds;
                    h.MaxTotalDamage = kv.Value.maxTotalDamage;
                    h.MaxSingleTargetDamage = kv.Value.maxSingleTargetDamage;
                    snap.Heroes.Add(h);
                }
            }

            if (ps.skills != null)
            {
                foreach (KeyValuePair<string, DewProfileStats.ItemData> kv in ps.skills)
                {
                    if (kv.Value == null || kv.Value.playCount <= 0) continue;
                    ItemLifetimeStatInput it = new ItemLifetimeStatInput();
                    it.ItemKey = kv.Key;
                    it.IsGem = false;
                    it.PlayCount = kv.Value.playCount;
                    it.Wins = kv.Value.wins;
                    it.Loses = kv.Value.loses;
                    it.UpgradeCount = kv.Value.upgradeCount;
                    it.DismantleCount = kv.Value.dismantleCount;
                    snap.Skills.Add(it);
                }
            }

            if (ps.gems != null)
            {
                foreach (KeyValuePair<string, DewProfileStats.ItemData> kv in ps.gems)
                {
                    if (kv.Value == null || kv.Value.playCount <= 0) continue;
                    ItemLifetimeStatInput it = new ItemLifetimeStatInput();
                    it.ItemKey = kv.Key;
                    it.IsGem = true;
                    it.PlayCount = kv.Value.playCount;
                    it.Wins = kv.Value.wins;
                    it.Loses = kv.Value.loses;
                    it.UpgradeCount = kv.Value.upgradeCount;
                    it.DismantleCount = kv.Value.dismantleCount;
                    snap.Gems.Add(it);
                }
            }

            return snap;
        }

        private static ArchivedRunRecord ConvertResult(
            DewGameResult res,
            bool isFavorite,
            List<string> lucidDreams,
            string localDejavu,
            int loopIndex)
        {
            if (res == null || string.IsNullOrEmpty(res.runId)) return null;

            ArchivedRunRecord rec = new ArchivedRunRecord();
            rec.RunId = res.runId;
            rec.StartTimestamp = res.startTimestamp;
            rec.ElapsedSeconds = res.elapsedGameTimeSeconds;
            rec.Outcome = ParseOutcome(res.result.ToString());
            rec.DifficultyKey = res.difficulty ?? string.Empty;
            rec.LimboDepth = res.limboDepth;
            rec.LoopIndex = loopIndex;
            rec.VisitedWorlds = res.visitedWorlds;
            rec.VisitedLocations = res.visitedLocations;
            rec.Favorite = isFavorite;
            if (lucidDreams != null && lucidDreams.Count > 0) rec.LucidDreams = new List<string>(lucidDreams);
            rec.LocalDejavuItem = localDejavu ?? string.Empty;

            if (res.players != null)
            {
                for (int i = 0; i < res.players.Count; i++)
                {
                    DewGameResult.PlayerData pd = res.players[i];
                    if (pd == null) continue;
                    ArchivedPlayerBuild ap = new ArchivedPlayerBuild();
                    ap.IsLocalPlayer = pd.isLocalPlayer;
                    ap.PlayerGuid = pd.playerGuid ?? string.Empty;
                    ap.PlayerName = pd.playerProfileName ?? string.Empty;
                    ap.HeroKey = pd.heroType ?? string.Empty;
                    ap.Level = pd.level;
                    ap.DealtDamage = (long)pd.dealtDamageToEnemies;
                    ap.MaxSingleHit = (long)pd.maxDealtSingleDamageToEnemy;
                    ap.ReceivedDamage = (long)pd.receivedDamage;
                    ap.HealTotal = (long)(pd.healToSelf + pd.healToOthers);
                    ap.Kills = pd.kills;
                    ap.BossKills = pd.heroicBossKills + pd.miniBossKills;
                    ap.Deaths = pd.deaths;
                    ap.DreamDustIncome = pd.totalDreamDustIncome;
                    ap.GoldIncome = pd.totalGoldIncome;
                    ap.StardustIncome = pd.totalStardustIncome;
                    ap.CauseOfDeath = pd.causeOfDeathActor ?? string.Empty;

                    if (pd.skills != null)
                    {
                        for (int s = 0; s < pd.skills.Count; s++)
                        {
                            DewGameResult.SkillData sd = pd.skills[s];
                            if (string.IsNullOrEmpty(sd.name)) continue;
                            ap.Skills.Add(new RunSkillEntry((SkillSlotLocation)(int)sd.loc, sd.name, sd.level));
                        }
                    }

                    if (pd.gems != null)
                    {
                        for (int g = 0; g < pd.gems.Count; g++)
                        {
                            DewGameResult.GemData gd = pd.gems[g];
                            if (string.IsNullOrEmpty(gd.name)) continue;
                            ap.Gems.Add(new RunGemEntry((SkillSlotLocation)(int)gd.location.skill, gd.location.index, gd.name, gd.quality));
                        }
                    }

                    if (pd.loadout != null)
                    {
                        CopyStars(pd.loadout.GetStarList(StarType.Destruction), ap.StarsDestruction);
                        CopyStars(pd.loadout.GetStarList(StarType.Life), ap.StarsLife);
                        CopyStars(pd.loadout.GetStarList(StarType.Imagination), ap.StarsImagination);
                        CopyStars(pd.loadout.GetStarList(StarType.Flexible), ap.StarsFlexible);
                    }

                    rec.Players.Add(ap);
                }
            }

            return rec;
        }

        private static void CopyStars(List<LoadoutStarItem> src, List<StarEntry> dst)
        {
            if (src == null) return;
            for (int i = 0; i < src.Count; i++)
            {
                if (!string.IsNullOrEmpty(src[i].name))
                {
                    dst.Add(new StarEntry(src[i].name, src[i].level));
                }
            }
        }

        public static RunOutcome ParseOutcome(string rawName)
        {
            if (string.IsNullOrEmpty(rawName)) return RunOutcome.UnknownFate;
            if (string.Equals(rawName, "PureWhiteDream", StringComparison.OrdinalIgnoreCase)) return RunOutcome.PureWhiteDream;
            if (string.Equals(rawName, "StarlessPath", StringComparison.OrdinalIgnoreCase)) return RunOutcome.StarlessPath;
            if (string.Equals(rawName, "GameOver", StringComparison.OrdinalIgnoreCase)) return RunOutcome.GameOver;
            if (string.Equals(rawName, "Conceded", StringComparison.OrdinalIgnoreCase)) return RunOutcome.Conceded;
            return RunOutcome.UnknownFate;
        }

        public void Dispose()
        {
            if (_historyStore != null) _historyStore.Dispose();
        }
    }
}
