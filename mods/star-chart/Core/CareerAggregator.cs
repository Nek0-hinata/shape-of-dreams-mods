using System;
using System.Collections.Generic;

namespace ShapeOfDreamsStarChart.Core
{
    public sealed class HeroLifetimeStatInput
    {
        public string HeroKey;
        public long PlayCount;
        public long Wins;
        public long Loses;
        public int MasteryLevel;
        public int CompletedLimboDepth;
        public double PlayTimeMinutes;
        public long PureWhiteDreams;
        public long MaxVisitedWorlds;
        public double MaxTotalDamage;
        public double MaxSingleTargetDamage;
    }

    public sealed class ItemLifetimeStatInput
    {
        public string ItemKey;
        public bool IsGem;
        public long PlayCount;
        public long Wins;
        public long Loses;
        public long UpgradeCount;
        public long DismantleCount;
    }

    public sealed class ProfileLifetimeStatsSnapshot
    {
        public long TotalPlayCount;
        public long TotalWins;
        public long TotalLoses;
        public double TotalPlayTimeMinutes;
        public int TotalMasteryLevel;
        public List<HeroLifetimeStatInput> Heroes = new List<HeroLifetimeStatInput>();
        public List<ItemLifetimeStatInput> Skills = new List<ItemLifetimeStatInput>();
        public List<ItemLifetimeStatInput> Gems = new List<ItemLifetimeStatInput>();
    }

    public sealed class TravelerCareerRow
    {
        public string HeroKey;
        public long LifetimePlays;
        public long LifetimeWins;
        public float LifetimeWinRate;
        public int MasteryLevel;
        public int BestLimboDepth;
        public double PlayTimeMinutes;
        public int ArchivedRuns;
        public int ArchivedWins;
        public int StarlessClears;
        public int PureWhiteClears;
    }

    public sealed class ItemCareerRow
    {
        public string ItemKey;
        public bool IsGem;
        public long PlayCount;
        public long Wins;
        public float WinRate;
        public long Upgrades;
        public long Dismantles;
    }

    public sealed class CareerSummary
    {
        public int SourceVersion;
        public long TotalRuns;
        public long TotalWins;
        public float OverallWinRate;
        public int BestLimboDepth;
        public int BestLoopCount;
        public long MaxVisitedWorlds;
        public double TotalPlayTimeMinutes;
        public int ArchivedRunCount;
        public int PureWhiteCount;
        public int StarlessPathCount;
        public int GameOverCount;
        public int ConcededCount;
        public int UnknownFateCount;
        public List<TravelerCareerRow> Travelers = new List<TravelerCareerRow>();
        public List<ItemCareerRow> TopSkills = new List<ItemCareerRow>();
        public List<ItemCareerRow> TopGems = new List<ItemCareerRow>();
    }

    /// <summary>
    /// Lazy, version-cached career analytics aggregator combining lifetime DewProfileStats and archived JSONL runs.
    /// Zero allocations when version matches; zero execution on Title/Lobby/Hero-Select unless Career tab is opened.
    /// </summary>
    public sealed class CareerAggregator
    {
        private CareerSummary _cached;
        private int _cachedVersion = -1;

        public void Invalidate()
        {
            _cached = null;
            _cachedVersion = -1;
        }

        public CareerSummary GetOrCompute(int sourceVersion, ProfileLifetimeStatsSnapshot profileStats, IList<ArchivedRunRecord> archivedRuns)
        {
            if (_cached != null && _cachedVersion == sourceVersion)
            {
                return _cached;
            }

            CareerSummary summary = Compute(sourceVersion, profileStats, archivedRuns);
            _cached = summary;
            _cachedVersion = sourceVersion;
            return summary;
        }

        public static CareerSummary Compute(int sourceVersion, ProfileLifetimeStatsSnapshot profileStats, IList<ArchivedRunRecord> archivedRuns)
        {
            CareerSummary s = new CareerSummary();
            s.SourceVersion = sourceVersion;

            Dictionary<string, TravelerCareerRow> heroMap = new Dictionary<string, TravelerCareerRow>(StringComparer.Ordinal);

            if (profileStats != null)
            {
                s.TotalRuns = profileStats.TotalPlayCount;
                s.TotalWins = profileStats.TotalWins;
                s.TotalPlayTimeMinutes = profileStats.TotalPlayTimeMinutes;

                if (profileStats.Heroes != null)
                {
                    for (int i = 0; i < profileStats.Heroes.Count; i++)
                    {
                        HeroLifetimeStatInput h = profileStats.Heroes[i];
                        if (h == null || string.IsNullOrEmpty(h.HeroKey)) continue;
                        TravelerCareerRow row = GetOrCreateHero(heroMap, h.HeroKey);
                        row.LifetimePlays = h.PlayCount;
                        row.LifetimeWins = h.Wins;
                        row.LifetimeWinRate = ComputeRate(h.Wins, h.PlayCount);
                        row.MasteryLevel = h.MasteryLevel;
                        row.BestLimboDepth = Math.Max(row.BestLimboDepth, h.CompletedLimboDepth);
                        row.PlayTimeMinutes = h.PlayTimeMinutes;
                        if (h.CompletedLimboDepth > s.BestLimboDepth) s.BestLimboDepth = h.CompletedLimboDepth;
                        if (h.MaxVisitedWorlds > s.MaxVisitedWorlds) s.MaxVisitedWorlds = h.MaxVisitedWorlds;
                    }
                }

                s.TopSkills = BuildItemRows(profileStats.Skills, false);
                s.TopGems = BuildItemRows(profileStats.Gems, true);
            }

            int archivedWins = 0;
            if (archivedRuns != null)
            {
                s.ArchivedRunCount = archivedRuns.Count;
                for (int i = 0; i < archivedRuns.Count; i++)
                {
                    ArchivedRunRecord run = archivedRuns[i];
                    if (run == null) continue;

                    bool isWin = run.Outcome == RunOutcome.PureWhiteDream || run.Outcome == RunOutcome.StarlessPath;
                    if (run.Outcome == RunOutcome.PureWhiteDream) { s.PureWhiteCount++; archivedWins++; }
                    else if (run.Outcome == RunOutcome.StarlessPath) { s.StarlessPathCount++; archivedWins++; }
                    else if (run.Outcome == RunOutcome.GameOver) s.GameOverCount++;
                    else if (run.Outcome == RunOutcome.Conceded) s.ConcededCount++;
                    else s.UnknownFateCount++;

                    if (isWin && run.LimboDepth > s.BestLimboDepth) s.BestLimboDepth = run.LimboDepth;
                    if (run.LoopIndex + 1 > s.BestLoopCount) s.BestLoopCount = run.LoopIndex + 1;
                    if (run.VisitedWorlds > s.MaxVisitedWorlds) s.MaxVisitedWorlds = run.VisitedWorlds;

                    ArchivedPlayerBuild me = run.GetLocalOrFirstPlayer();
                    if (me != null && !string.IsNullOrEmpty(me.HeroKey))
                    {
                        TravelerCareerRow row = GetOrCreateHero(heroMap, me.HeroKey);
                        row.ArchivedRuns++;
                        if (isWin) row.ArchivedWins++;
                        if (run.Outcome == RunOutcome.PureWhiteDream) row.PureWhiteClears++;
                        if (run.Outcome == RunOutcome.StarlessPath) row.StarlessClears++;
                        if (isWin && run.LimboDepth > row.BestLimboDepth) row.BestLimboDepth = run.LimboDepth;
                    }
                }
            }

            if (s.TotalRuns < s.ArchivedRunCount)
            {
                s.TotalRuns = s.ArchivedRunCount;
                s.TotalWins = archivedWins;
            }
            s.OverallWinRate = ComputeRate(s.TotalWins, s.TotalRuns);

            foreach (KeyValuePair<string, TravelerCareerRow> kv in heroMap)
            {
                TravelerCareerRow row = kv.Value;
                if (row.LifetimePlays == 0 && row.ArchivedRuns > 0)
                {
                    row.LifetimePlays = row.ArchivedRuns;
                    row.LifetimeWins = row.ArchivedWins;
                    row.LifetimeWinRate = ComputeRate(row.ArchivedWins, row.ArchivedRuns);
                }
                s.Travelers.Add(row);
            }
            s.Travelers.Sort(CompareTravelers);

            return s;
        }

        private static TravelerCareerRow GetOrCreateHero(Dictionary<string, TravelerCareerRow> map, string heroKey)
        {
            TravelerCareerRow row;
            if (!map.TryGetValue(heroKey, out row))
            {
                row = new TravelerCareerRow();
                row.HeroKey = heroKey;
                map[heroKey] = row;
            }
            return row;
        }

        private static List<ItemCareerRow> BuildItemRows(List<ItemLifetimeStatInput> inputs, bool isGem)
        {
            List<ItemCareerRow> list = new List<ItemCareerRow>();
            if (inputs == null) return list;
            for (int i = 0; i < inputs.Count; i++)
            {
                ItemLifetimeStatInput inp = inputs[i];
                if (inp == null || string.IsNullOrEmpty(inp.ItemKey) || inp.PlayCount <= 0) continue;
                ItemCareerRow row = new ItemCareerRow();
                row.ItemKey = inp.ItemKey;
                row.IsGem = isGem;
                row.PlayCount = inp.PlayCount;
                row.Wins = inp.Wins;
                row.WinRate = ComputeRate(inp.Wins, inp.PlayCount);
                row.Upgrades = inp.UpgradeCount;
                row.Dismantles = inp.DismantleCount;
                list.Add(row);
            }
            list.Sort(CompareItemsByPlays);
            return list;
        }

        private static float ComputeRate(long wins, long total)
        {
            if (total <= 0) return 0f;
            float r = (float)wins / (float)total;
            if (r < 0f) return 0f;
            if (r > 1f) return 1f;
            return r;
        }

        private static int CompareTravelers(TravelerCareerRow a, TravelerCareerRow b)
        {
            int c = b.LifetimePlays.CompareTo(a.LifetimePlays);
            if (c != 0) return c;
            c = b.MasteryLevel.CompareTo(a.MasteryLevel);
            if (c != 0) return c;
            return string.Compare(a.HeroKey, b.HeroKey, StringComparison.Ordinal);
        }

        private static int CompareItemsByPlays(ItemCareerRow a, ItemCareerRow b)
        {
            int c = b.PlayCount.CompareTo(a.PlayCount);
            if (c != 0) return c;
            c = b.WinRate.CompareTo(a.WinRate);
            if (c != 0) return c;
            return string.Compare(a.ItemKey, b.ItemKey, StringComparison.Ordinal);
        }
    }
}
