using System;
using System.Collections.Generic;

namespace ShapeOfDreamsStarChart.Core
{
    public enum StarCategory
    {
        Destruction = 0,
        Life = 1,
        Imagination = 2,
        Flexible = 3
    }

    public enum SkillSlotLocation
    {
        Q = 0,
        W = 1,
        E = 2,
        R = 3,
        Identity = 4,
        Movement = 5
    }

    public enum BuildCodeKind
    {
        Unknown = 0,
        Lobby = 1,
        Run = 2
    }

    public enum BuildCardFormat
    {
        Plain = 0,
        Markdown = 1,
        BbCode = 2
    }

    public enum RunOutcome
    {
        InProgress = 0,
        GameOver = 1,
        Conceded = 2,
        UnknownFate = 3,
        PureWhiteDream = 4,
        StarlessPath = 5
    }

    public sealed class StarEntry
    {
        public string StarKey;
        public int Level;

        public StarEntry()
        {
            StarKey = string.Empty;
            Level = 0;
        }

        public StarEntry(string starKey, int level)
        {
            StarKey = starKey ?? string.Empty;
            Level = level;
        }

        public StarEntry Clone()
        {
            return new StarEntry(StarKey, Level);
        }
    }

    public sealed class PlannedGemSlot
    {
        public int SlotIndex;
        public string GemKey;
        public bool IsCore;

        public PlannedGemSlot()
        {
            SlotIndex = 0;
            GemKey = string.Empty;
            IsCore = false;
        }

        public PlannedGemSlot(int slotIndex, string gemKey, bool isCore)
        {
            SlotIndex = slotIndex;
            GemKey = gemKey ?? string.Empty;
            IsCore = isCore;
        }

        public PlannedGemSlot Clone()
        {
            return new PlannedGemSlot(SlotIndex, GemKey, IsCore);
        }
    }

    public sealed class PlannedSkillSlot
    {
        public SkillSlotLocation Location;
        public string SkillKey;
        public bool IsCore;
        public List<PlannedGemSlot> Gems;

        public PlannedSkillSlot()
        {
            Location = SkillSlotLocation.Q;
            SkillKey = string.Empty;
            IsCore = false;
            Gems = new List<PlannedGemSlot>();
        }

        public PlannedSkillSlot Clone()
        {
            PlannedSkillSlot copy = new PlannedSkillSlot();
            copy.Location = Location;
            copy.SkillKey = SkillKey ?? string.Empty;
            copy.IsCore = IsCore;
            if (Gems != null)
            {
                for (int i = 0; i < Gems.Count; i++)
                {
                    if (Gems[i] != null) copy.Gems.Add(Gems[i].Clone());
                }
            }
            return copy;
        }
    }

    public sealed class PlannedBuild
    {
        public List<PlannedSkillSlot> Slots;

        public PlannedBuild()
        {
            Slots = new List<PlannedSkillSlot>();
        }

        public bool IsEmpty
        {
            get
            {
                if (Slots == null || Slots.Count == 0) return true;
                for (int i = 0; i < Slots.Count; i++)
                {
                    PlannedSkillSlot s = Slots[i];
                    if (s == null) continue;
                    if (!string.IsNullOrEmpty(s.SkillKey)) return false;
                    if (s.Gems != null && s.Gems.Count > 0) return false;
                }
                return true;
            }
        }

        public PlannedBuild Clone()
        {
            PlannedBuild copy = new PlannedBuild();
            if (Slots != null)
            {
                for (int i = 0; i < Slots.Count; i++)
                {
                    if (Slots[i] != null) copy.Slots.Add(Slots[i].Clone());
                }
            }
            return copy;
        }
    }

    public sealed class LobbyPresetData
    {
        public string Id;
        public string Name;
        public string HeroKey;
        public List<string> Tags;
        public string Notes;
        public bool Favorite;
        public long CreatedUnix;
        public long UpdatedUnix;

        public bool HasTravelerSkills;
        public string SkillQKey;
        public string SkillRKey;
        public string SkillIdentityKey;
        public string SkillMovementKey;

        public bool HasConstellations;
        public List<string> StarsDestruction;
        public List<string> StarsLife;
        public List<string> StarsImagination;
        public List<string> StarsFlexible;

        // HasDejavu = true with empty DejavuItemKey explicitly means "Clear Deja Vu".
        public bool HasDejavu;
        public string DejavuItemKey;

        public bool HasObliterationBans;
        public List<string> BannedGameItems;

        public bool HasLucidDreams;
        public List<string> LucidDreams;

        public bool HasCosmetics;
        public string SkinKey;
        public List<string> AccessoryKeys;

        public PlannedBuild Planned;

        public LobbyPresetData()
        {
            Id = string.Empty;
            Name = string.Empty;
            HeroKey = string.Empty;
            Tags = new List<string>();
            Notes = string.Empty;
            SkillQKey = string.Empty;
            SkillRKey = string.Empty;
            SkillIdentityKey = string.Empty;
            SkillMovementKey = string.Empty;
            StarsDestruction = new List<string>();
            StarsLife = new List<string>();
            StarsImagination = new List<string>();
            StarsFlexible = new List<string>();
            DejavuItemKey = string.Empty;
            BannedGameItems = new List<string>();
            LucidDreams = new List<string>();
            SkinKey = string.Empty;
            AccessoryKeys = new List<string>();
            Planned = new PlannedBuild();
        }

        public List<string> GetStars(StarCategory category)
        {
            switch (category)
            {
                case StarCategory.Destruction: return StarsDestruction;
                case StarCategory.Life: return StarsLife;
                case StarCategory.Imagination: return StarsImagination;
                case StarCategory.Flexible: return StarsFlexible;
                default: return StarsFlexible;
            }
        }

        public void EnsureLists()
        {
            if (Tags == null) Tags = new List<string>();
            if (StarsDestruction == null) StarsDestruction = new List<string>();
            if (StarsLife == null) StarsLife = new List<string>();
            if (StarsImagination == null) StarsImagination = new List<string>();
            if (StarsFlexible == null) StarsFlexible = new List<string>();
            if (BannedGameItems == null) BannedGameItems = new List<string>();
            if (LucidDreams == null) LucidDreams = new List<string>();
            if (AccessoryKeys == null) AccessoryKeys = new List<string>();
            if (Planned == null) Planned = new PlannedBuild();
            if (Id == null) Id = string.Empty;
            if (Name == null) Name = string.Empty;
            if (HeroKey == null) HeroKey = string.Empty;
            if (Notes == null) Notes = string.Empty;
            if (SkillQKey == null) SkillQKey = string.Empty;
            if (SkillRKey == null) SkillRKey = string.Empty;
            if (SkillIdentityKey == null) SkillIdentityKey = string.Empty;
            if (SkillMovementKey == null) SkillMovementKey = string.Empty;
            if (DejavuItemKey == null) DejavuItemKey = string.Empty;
            if (SkinKey == null) SkinKey = string.Empty;
        }

        public LobbyPresetData Clone()
        {
            EnsureLists();
            LobbyPresetData copy = new LobbyPresetData();
            copy.Id = Id;
            copy.Name = Name;
            copy.HeroKey = HeroKey;
            copy.Tags = new List<string>(Tags);
            copy.Notes = Notes;
            copy.Favorite = Favorite;
            copy.CreatedUnix = CreatedUnix;
            copy.UpdatedUnix = UpdatedUnix;
            copy.HasTravelerSkills = HasTravelerSkills;
            copy.SkillQKey = SkillQKey;
            copy.SkillRKey = SkillRKey;
            copy.SkillIdentityKey = SkillIdentityKey;
            copy.SkillMovementKey = SkillMovementKey;
            copy.HasConstellations = HasConstellations;
            copy.StarsDestruction = new List<string>(StarsDestruction);
            copy.StarsLife = new List<string>(StarsLife);
            copy.StarsImagination = new List<string>(StarsImagination);
            copy.StarsFlexible = new List<string>(StarsFlexible);
            copy.HasDejavu = HasDejavu;
            copy.DejavuItemKey = DejavuItemKey;
            copy.HasObliterationBans = HasObliterationBans;
            copy.BannedGameItems = new List<string>(BannedGameItems);
            copy.HasLucidDreams = HasLucidDreams;
            copy.LucidDreams = new List<string>(LucidDreams);
            copy.HasCosmetics = HasCosmetics;
            copy.SkinKey = SkinKey;
            copy.AccessoryKeys = new List<string>(AccessoryKeys);
            copy.Planned = Planned != null ? Planned.Clone() : new PlannedBuild();
            return copy;
        }
    }

    public sealed class RunSkillEntry
    {
        public SkillSlotLocation Location;
        public string SkillKey;
        public int Level;

        public RunSkillEntry()
        {
            Location = SkillSlotLocation.Q;
            SkillKey = string.Empty;
            Level = 1;
        }

        public RunSkillEntry(SkillSlotLocation location, string skillKey, int level)
        {
            Location = location;
            SkillKey = skillKey ?? string.Empty;
            Level = level;
        }

        public RunSkillEntry Clone()
        {
            return new RunSkillEntry(Location, SkillKey, Level);
        }
    }

    public sealed class RunGemEntry
    {
        public SkillSlotLocation SkillLocation;
        public int SlotIndex;
        public string GemKey;
        public int Quality;

        public RunGemEntry()
        {
            SkillLocation = SkillSlotLocation.Q;
            SlotIndex = 0;
            GemKey = string.Empty;
            Quality = 100;
        }

        public RunGemEntry(SkillSlotLocation skillLocation, int slotIndex, string gemKey, int quality)
        {
            SkillLocation = skillLocation;
            SlotIndex = slotIndex;
            GemKey = gemKey ?? string.Empty;
            Quality = quality;
        }

        public RunGemEntry Clone()
        {
            return new RunGemEntry(SkillLocation, SlotIndex, GemKey, Quality);
        }
    }

    public sealed class RunSnapshotData
    {
        public string HeroKey;
        public int HeroLevel;
        public string Title;
        public string PlayerName;

        public bool HasMeta;
        public string DifficultyKey;
        public int LimboDepth;
        public int LoopIndex;
        public int VisitedWorlds;
        public int VisitedLocations;
        public int ElapsedSeconds;
        public RunOutcome Outcome;

        public List<RunSkillEntry> Skills;
        public List<RunGemEntry> Gems;

        public bool HasConstellations;
        public List<StarEntry> StarsDestruction;
        public List<StarEntry> StarsLife;
        public List<StarEntry> StarsImagination;
        public List<StarEntry> StarsFlexible;

        public List<string> LucidDreams;
        public string DejavuItemKey;

        public bool HasCombatHeadline;
        public long TotalDamage;
        public long MaxSingleHit;
        public int Kills;

        public RunSnapshotData()
        {
            HeroKey = string.Empty;
            HeroLevel = 1;
            Title = string.Empty;
            PlayerName = string.Empty;
            DifficultyKey = string.Empty;
            Outcome = RunOutcome.InProgress;
            Skills = new List<RunSkillEntry>();
            Gems = new List<RunGemEntry>();
            StarsDestruction = new List<StarEntry>();
            StarsLife = new List<StarEntry>();
            StarsImagination = new List<StarEntry>();
            StarsFlexible = new List<StarEntry>();
            LucidDreams = new List<string>();
            DejavuItemKey = string.Empty;
        }

        public List<StarEntry> GetStars(StarCategory category)
        {
            switch (category)
            {
                case StarCategory.Destruction: return StarsDestruction;
                case StarCategory.Life: return StarsLife;
                case StarCategory.Imagination: return StarsImagination;
                case StarCategory.Flexible: return StarsFlexible;
                default: return StarsFlexible;
            }
        }

        public void EnsureLists()
        {
            if (Skills == null) Skills = new List<RunSkillEntry>();
            if (Gems == null) Gems = new List<RunGemEntry>();
            if (StarsDestruction == null) StarsDestruction = new List<StarEntry>();
            if (StarsLife == null) StarsLife = new List<StarEntry>();
            if (StarsImagination == null) StarsImagination = new List<StarEntry>();
            if (StarsFlexible == null) StarsFlexible = new List<StarEntry>();
            if (LucidDreams == null) LucidDreams = new List<string>();
            if (HeroKey == null) HeroKey = string.Empty;
            if (Title == null) Title = string.Empty;
            if (PlayerName == null) PlayerName = string.Empty;
            if (DifficultyKey == null) DifficultyKey = string.Empty;
            if (DejavuItemKey == null) DejavuItemKey = string.Empty;
        }

        public RunSnapshotData Clone()
        {
            EnsureLists();
            RunSnapshotData copy = new RunSnapshotData();
            copy.HeroKey = HeroKey;
            copy.HeroLevel = HeroLevel;
            copy.Title = Title;
            copy.PlayerName = PlayerName;
            copy.HasMeta = HasMeta;
            copy.DifficultyKey = DifficultyKey;
            copy.LimboDepth = LimboDepth;
            copy.LoopIndex = LoopIndex;
            copy.VisitedWorlds = VisitedWorlds;
            copy.VisitedLocations = VisitedLocations;
            copy.ElapsedSeconds = ElapsedSeconds;
            copy.Outcome = Outcome;
            for (int i = 0; i < Skills.Count; i++)
            {
                if (Skills[i] != null) copy.Skills.Add(Skills[i].Clone());
            }
            for (int i = 0; i < Gems.Count; i++)
            {
                if (Gems[i] != null) copy.Gems.Add(Gems[i].Clone());
            }
            copy.HasConstellations = HasConstellations;
            CopyStarEntries(StarsDestruction, copy.StarsDestruction);
            CopyStarEntries(StarsLife, copy.StarsLife);
            CopyStarEntries(StarsImagination, copy.StarsImagination);
            CopyStarEntries(StarsFlexible, copy.StarsFlexible);
            copy.LucidDreams = new List<string>(LucidDreams);
            copy.DejavuItemKey = DejavuItemKey;
            copy.HasCombatHeadline = HasCombatHeadline;
            copy.TotalDamage = TotalDamage;
            copy.MaxSingleHit = MaxSingleHit;
            copy.Kills = Kills;
            return copy;
        }

        private static void CopyStarEntries(List<StarEntry> src, List<StarEntry> dst)
        {
            if (src == null) return;
            for (int i = 0; i < src.Count; i++)
            {
                if (src[i] != null) dst.Add(src[i].Clone());
            }
        }
    }

    public sealed class ArchivedPlayerBuild
    {
        public bool IsLocalPlayer;
        public string PlayerGuid;
        public string PlayerName;
        public string HeroKey;
        public int Level;
        public List<RunSkillEntry> Skills;
        public List<RunGemEntry> Gems;
        public List<StarEntry> StarsDestruction;
        public List<StarEntry> StarsLife;
        public List<StarEntry> StarsImagination;
        public List<StarEntry> StarsFlexible;
        public long DealtDamage;
        public long MaxSingleHit;
        public long ReceivedDamage;
        public long HealTotal;
        public int Kills;
        public int BossKills;
        public int Deaths;
        public int DreamDustIncome;
        public int GoldIncome;
        public int StardustIncome;
        public string CauseOfDeath;

        public ArchivedPlayerBuild()
        {
            PlayerGuid = string.Empty;
            PlayerName = string.Empty;
            HeroKey = string.Empty;
            Skills = new List<RunSkillEntry>();
            Gems = new List<RunGemEntry>();
            StarsDestruction = new List<StarEntry>();
            StarsLife = new List<StarEntry>();
            StarsImagination = new List<StarEntry>();
            StarsFlexible = new List<StarEntry>();
            CauseOfDeath = string.Empty;
        }
    }

    public sealed class ArchivedRunRecord
    {
        public int SchemaVersion;
        public string RunId;
        public long StartTimestamp;
        public int ElapsedSeconds;
        public RunOutcome Outcome;
        public string DifficultyKey;
        public int LimboDepth;
        public int LoopIndex;
        public int VisitedWorlds;
        public int VisitedLocations;
        public bool Favorite;
        public List<string> LucidDreams;
        public string LocalDejavuItem;
        public List<ArchivedPlayerBuild> Players;

        public ArchivedRunRecord()
        {
            SchemaVersion = 1;
            RunId = string.Empty;
            DifficultyKey = string.Empty;
            Outcome = RunOutcome.UnknownFate;
            LucidDreams = new List<string>();
            LocalDejavuItem = string.Empty;
            Players = new List<ArchivedPlayerBuild>();
        }

        public ArchivedPlayerBuild GetLocalOrFirstPlayer()
        {
            if (Players == null || Players.Count == 0) return null;
            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i] != null && Players[i].IsLocalPlayer) return Players[i];
            }
            return Players[0];
        }

        public RunSnapshotData ToRunSnapshot(int playerIndex)
        {
            ArchivedPlayerBuild p = null;
            if (Players != null && playerIndex >= 0 && playerIndex < Players.Count)
            {
                p = Players[playerIndex];
            }
            if (p == null) p = GetLocalOrFirstPlayer();
            if (p == null) return null;

            RunSnapshotData snap = new RunSnapshotData();
            snap.HeroKey = p.HeroKey ?? string.Empty;
            snap.HeroLevel = p.Level > 0 ? p.Level : 1;
            snap.PlayerName = p.PlayerName ?? string.Empty;
            snap.Title = string.Empty;
            snap.HasMeta = true;
            snap.DifficultyKey = DifficultyKey ?? string.Empty;
            snap.LimboDepth = LimboDepth;
            snap.LoopIndex = LoopIndex;
            snap.VisitedWorlds = VisitedWorlds;
            snap.VisitedLocations = VisitedLocations;
            snap.ElapsedSeconds = ElapsedSeconds;
            snap.Outcome = Outcome;
            if (p.Skills != null)
            {
                for (int i = 0; i < p.Skills.Count; i++)
                {
                    if (p.Skills[i] != null) snap.Skills.Add(p.Skills[i].Clone());
                }
            }
            if (p.Gems != null)
            {
                for (int i = 0; i < p.Gems.Count; i++)
                {
                    if (p.Gems[i] != null) snap.Gems.Add(p.Gems[i].Clone());
                }
            }
            CopyStars(p.StarsDestruction, snap.StarsDestruction);
            CopyStars(p.StarsLife, snap.StarsLife);
            CopyStars(p.StarsImagination, snap.StarsImagination);
            CopyStars(p.StarsFlexible, snap.StarsFlexible);
            snap.HasConstellations =
                snap.StarsDestruction.Count > 0 ||
                snap.StarsLife.Count > 0 ||
                snap.StarsImagination.Count > 0 ||
                snap.StarsFlexible.Count > 0;
            if (LucidDreams != null) snap.LucidDreams = new List<string>(LucidDreams);
            snap.DejavuItemKey = p.IsLocalPlayer ? (LocalDejavuItem ?? string.Empty) : string.Empty;
            snap.HasCombatHeadline = p.DealtDamage > 0 || p.Kills > 0;
            snap.TotalDamage = p.DealtDamage;
            snap.MaxSingleHit = p.MaxSingleHit;
            snap.Kills = p.Kills;
            return snap;
        }

        private static void CopyStars(List<StarEntry> src, List<StarEntry> dst)
        {
            if (src == null) return;
            for (int i = 0; i < src.Count; i++)
            {
                if (src[i] != null) dst.Add(src[i].Clone());
            }
        }
    }

    public sealed class UndoHeroSlotSnapshot
    {
        public string HeroKey;
        public int VanillaSlotIndex;
        public int SkillQIndex;
        public int SkillRIndex;
        public int SkillIdentityIndex;
        public int SkillMovementIndex;
        public List<StarEntry> StarsDestruction;
        public List<StarEntry> StarsLife;
        public List<StarEntry> StarsImagination;
        public List<StarEntry> StarsFlexible;
        public string SkinKey;
        public List<string> AccessoryKeys;

        public UndoHeroSlotSnapshot()
        {
            HeroKey = string.Empty;
            VanillaSlotIndex = 0;
            StarsDestruction = new List<StarEntry>();
            StarsLife = new List<StarEntry>();
            StarsImagination = new List<StarEntry>();
            StarsFlexible = new List<StarEntry>();
            SkinKey = string.Empty;
            AccessoryKeys = new List<string>();
        }
    }

    public sealed class UndoLobbySnapshot
    {
        public string HeroKey;
        public int VanillaSlotIndex;
        public int SkillQIndex;
        public int SkillRIndex;
        public int SkillIdentityIndex;
        public int SkillMovementIndex;
        public List<StarEntry> StarsDestruction;
        public List<StarEntry> StarsLife;
        public List<StarEntry> StarsImagination;
        public List<StarEntry> StarsFlexible;
        public string DejavuItemKey;
        public int LocalDejavuCost;
        public string SkinKey;
        public List<string> AccessoryKeys;
        public bool CapturedHostSettings;
        public List<string> LucidDreams;
        public List<string> BannedGameItems;
        public UndoHeroSlotSnapshot OverwrittenTargetHeroSlot;

        public UndoLobbySnapshot()
        {
            HeroKey = string.Empty;
            VanillaSlotIndex = 0;
            StarsDestruction = new List<StarEntry>();
            StarsLife = new List<StarEntry>();
            StarsImagination = new List<StarEntry>();
            StarsFlexible = new List<StarEntry>();
            DejavuItemKey = string.Empty;
            LocalDejavuCost = 0;
            SkinKey = string.Empty;
            AccessoryKeys = new List<string>();
            LucidDreams = new List<string>();
            BannedGameItems = new List<string>();
        }
    }
}
