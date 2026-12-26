using System;
using System.Collections.Generic;

namespace ShapeOfDreamsSaveManager.Core
{
    public enum SlotKind
    {
        MidRun = 0,
        StageEntry = 1,
        Backup = 2
    }

    public enum SaveReason
    {
        Manual = 0,
        Quick = 1,
        Stage = 2,
        Timer = 3,
        Forced = 4,
        PreRestoreBackup = 5,
        Imported = 6
    }

    public enum SessionRecoveryState
    {
        Idle = 0,
        Restarting = 1,
        WaitingLobbyPeers = 2,
        WaitingManualLaunch = 3,
        LoadingGame = 4
    }

    public sealed class PlayerSummary
    {
        public string Guid = "";
        public string Name = "";
        public string HeroType = "";
        public int Level;
        public int Gold;
        public int DreamDust;
        public int PlatinumCoin;
        public bool IsKnockedOut;
        public List<string> SkillIds = new List<string>();
        public List<string> GemIds = new List<string>();

        public PlayerSummary Clone()
        {
            PlayerSummary copy = new PlayerSummary();
            copy.Guid = Guid;
            copy.Name = Name;
            copy.HeroType = HeroType;
            copy.Level = Level;
            copy.Gold = Gold;
            copy.DreamDust = DreamDust;
            copy.PlatinumCoin = PlatinumCoin;
            copy.IsKnockedOut = IsKnockedOut;
            copy.SkillIds = SkillIds == null ? new List<string>() : new List<string>(SkillIds);
            copy.GemIds = GemIds == null ? new List<string>() : new List<string>(GemIds);
            return copy;
        }
    }

    public sealed class SlotRecord
    {
        public int SchemaVersion = 2;
        public string Id = "";
        public string Name = "";
        public string Tag = "Manual";
        public string CreatedUtc = "";
        public string ProfileGuid = "";
        public string RunId = "";
        public string GameVersion = "";
        public SlotKind Kind = SlotKind.MidRun;
        public SaveReason Reason = SaveReason.Manual;
        public bool IsProtected;
        public bool IsBackup;
        public string FileName = "";
        public string PayloadSha256 = "";
        public long CompressedBytes;
        public long UncompressedBytes;

        // Invariant gameplay keys for zero-I/O localized rendering.
        public int ZoneIndex = -1;
        public int NodeIndex = -1;
        public string ZoneName = "";
        public string DifficultyName = "";
        public int ElapsedSeconds;
        public bool IsMultiplayer;
        public string LobbyTypeName = "";
        public int ParticipantCount;
        public bool HasCurrentRoomData;
        public List<PlayerSummary> Players = new List<PlayerSummary>();
        public string Notes = "";

        public bool IsAutoSave
        {
            get
            {
                return !IsBackup && (Reason == SaveReason.Stage || Reason == SaveReason.Timer || Reason == SaveReason.Forced);
            }
        }

        public SlotRecord Clone()
        {
            SlotRecord copy = new SlotRecord();
            copy.SchemaVersion = SchemaVersion;
            copy.Id = Id;
            copy.Name = Name;
            copy.Tag = Tag;
            copy.CreatedUtc = CreatedUtc;
            copy.ProfileGuid = ProfileGuid;
            copy.RunId = RunId;
            copy.GameVersion = GameVersion;
            copy.Kind = Kind;
            copy.Reason = Reason;
            copy.IsProtected = IsProtected;
            copy.IsBackup = IsBackup;
            copy.FileName = FileName;
            copy.PayloadSha256 = PayloadSha256;
            copy.CompressedBytes = CompressedBytes;
            copy.UncompressedBytes = UncompressedBytes;
            copy.ZoneIndex = ZoneIndex;
            copy.NodeIndex = NodeIndex;
            copy.ZoneName = ZoneName;
            copy.DifficultyName = DifficultyName;
            copy.ElapsedSeconds = ElapsedSeconds;
            copy.IsMultiplayer = IsMultiplayer;
            copy.LobbyTypeName = LobbyTypeName;
            copy.ParticipantCount = ParticipantCount;
            copy.HasCurrentRoomData = HasCurrentRoomData;
            copy.Notes = Notes;
            copy.Players = new List<PlayerSummary>();
            if (Players != null)
            {
                for (int i = 0; i < Players.Count; i++)
                {
                    if (Players[i] != null) copy.Players.Add(Players[i].Clone());
                }
            }
            return copy;
        }
    }

    public sealed class ArchiveEnvelope
    {
        public int SchemaVersion = 2;
        public SlotRecord Record = new SlotRecord();
        public string ContinueDataJson = "";
        public string RunAchievementsJson;
        public long ContinueEpoch;
        public long ContinueStampUnix;
    }

    public sealed class SaveIndex
    {
        public int SchemaVersion = 2;
        public string LastRestoreBackupId = "";
        public List<SlotRecord> Slots = new List<SlotRecord>();
    }

    public sealed class ManagerConfig
    {
        public int SchemaVersion = 3;
        // v2.2 Unified Zero-[MOD] Default: Passive Archive Mode (isAlteringGameplay = false) by default.
        // Opting in unlocks F5 mid-run capture, Title Play Now, in-run/lobby RestartSession rollback, and Party Wipe recovery ([MOD] tag).
        public bool EnableActiveRecovery = false;
        public bool AutoSaveOnStageAdvance = true;
        public bool TimedAutoSaveEnabled = false;
        public int TimedAutoSaveIntervalMinutes = 5;
        public int AutoSaveLimitPerRun = 50;
        public int BackupLimit = 15;
        public bool CloseWindowAfterRestore = true;
        public bool GroupByRun = true;
        public bool AllowPartialPartyRestore = false;

        // v2.1.0 Party Wipe Recovery & Continue Vote host settings (opt-in: Off by default)
        public WipeRecoveryMode WipeMode = WipeRecoveryMode.Off;
        public int WipeCountdownSeconds = WipeVoteSession.DefaultCountdownSeconds;
        public int WipeAutoDelaySeconds = WipeVoteSession.DefaultAutoDelaySeconds;
        public int WipeVoteThresholdPercent = WipeVoteSession.DefaultThresholdPercent;
        public WipeSavePreference WipeTargetPreference = WipeSavePreference.LatestAny;
        public bool WipePlayMusic = true;
        public bool WipePlaySfx = true;

        public bool IsGameplayAltering
        {
            get { return EnableActiveRecovery; }
        }

        public void Normalize()
        {
            if (TimedAutoSaveIntervalMinutes < 1) TimedAutoSaveIntervalMinutes = 1;
            if (TimedAutoSaveIntervalMinutes > 120) TimedAutoSaveIntervalMinutes = 120;
            if (AutoSaveLimitPerRun < 1) AutoSaveLimitPerRun = 1;
            if (AutoSaveLimitPerRun > 200) AutoSaveLimitPerRun = 200;
            if (BackupLimit < 1) BackupLimit = 1;
            if (BackupLimit > 50) BackupLimit = 50;

            if (WipeMode != WipeRecoveryMode.Off &&
                WipeMode != WipeRecoveryMode.Vote &&
                WipeMode != WipeRecoveryMode.AutoRollback)
            {
                WipeMode = WipeRecoveryMode.Off;
            }
            WipeCountdownSeconds = WipeVoteSession.ClampCountdownSeconds(WipeCountdownSeconds);
            WipeAutoDelaySeconds = WipeVoteSession.ClampAutoDelaySeconds(WipeAutoDelaySeconds);
            WipeVoteThresholdPercent = WipeVoteSession.ClampThresholdPercent(WipeVoteThresholdPercent);
            if (WipeTargetPreference != WipeSavePreference.LatestAny &&
                WipeTargetPreference != WipeSavePreference.PreferStageEntry)
            {
                WipeTargetPreference = WipeSavePreference.LatestAny;
            }

            if (SchemaVersion < 3)
            {
                // Preserve Active Recovery for existing v2.1 configs that explicitly opted into Wipe Recovery.
                if (WipeMode == WipeRecoveryMode.Vote || WipeMode == WipeRecoveryMode.AutoRollback)
                {
                    EnableActiveRecovery = true;
                }
                SchemaVersion = 3;
            }
            else
            {
                SchemaVersion = 3;
            }
        }

        public ManagerConfig Clone()
        {
            ManagerConfig copy = new ManagerConfig();
            copy.SchemaVersion = SchemaVersion;
            copy.EnableActiveRecovery = EnableActiveRecovery;
            copy.AutoSaveOnStageAdvance = AutoSaveOnStageAdvance;
            copy.TimedAutoSaveEnabled = TimedAutoSaveEnabled;
            copy.TimedAutoSaveIntervalMinutes = TimedAutoSaveIntervalMinutes;
            copy.AutoSaveLimitPerRun = AutoSaveLimitPerRun;
            copy.BackupLimit = BackupLimit;
            copy.CloseWindowAfterRestore = CloseWindowAfterRestore;
            copy.GroupByRun = GroupByRun;
            copy.AllowPartialPartyRestore = AllowPartialPartyRestore;
            copy.WipeMode = WipeMode;
            copy.WipeCountdownSeconds = WipeCountdownSeconds;
            copy.WipeAutoDelaySeconds = WipeAutoDelaySeconds;
            copy.WipeVoteThresholdPercent = WipeVoteThresholdPercent;
            copy.WipeTargetPreference = WipeTargetPreference;
            copy.WipePlayMusic = WipePlayMusic;
            copy.WipePlaySfx = WipePlaySfx;
            return copy;
        }
    }
}
