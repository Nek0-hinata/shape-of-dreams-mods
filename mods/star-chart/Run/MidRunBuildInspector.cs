using System;
using System.Collections.Generic;
using ShapeOfDreamsStarChart.Core;
using ShapeOfDreamsStarChart.Lobby;

namespace ShapeOfDreamsStarChart.Run
{
    internal sealed class InspectedStarRow
    {
        public StarCategory SlotCategory;
        public StarCategory NativeCategory;
        public string StarKey;
        public string DisplayName;
        public int Level;
        public int MaxLevel;
        public float Strength;
        public bool IsPenalized;
        public string Description;
    }

    internal sealed class PartyMemberBuildView
    {
        public uint PlayerNetId;
        public string PlayerName;
        public bool IsLocalPlayer;
        public string HeroKey;
        public int HeroLevel;
        public bool IsRestoredLoadout;
        public List<RunSkillEntry> Skills = new List<RunSkillEntry>();
        public List<RunGemEntry> Gems = new List<RunGemEntry>();
        public List<InspectedStarRow> Stars = new List<InspectedStarRow>();
        public RunSnapshotData Snapshot;
    }

    /// <summary>
    /// Pure client-side mid-run inspector for self and all teammates.
    /// Handles Continue-Save restored loadouts by falling back to Hero.Status StarEffects,
    /// computes exact cross-slot 0.5x strength penalties, and builds SC1-R RunSnapshotData.
    /// </summary>
    internal static class MidRunBuildInspector
    {
        private static readonly StarType[] GameStarTypes =
        {
            StarType.Destruction, StarType.Life, StarType.Imagination, StarType.Flexible
        };

        private static readonly HeroSkillLocation[] OrderedSkillSlots =
        {
            HeroSkillLocation.Q,
            HeroSkillLocation.W,
            HeroSkillLocation.E,
            HeroSkillLocation.R,
            HeroSkillLocation.Identity,
            HeroSkillLocation.Movement
        };

        public static bool IsInActiveRun()
        {
            return GameManager.softInstance != null && DewPlayer.local != null && DewPlayer.local.hero != null;
        }

        public static List<PartyMemberBuildView> InspectParty()
        {
            List<PartyMemberBuildView> list = new List<PartyMemberBuildView>();
            if (DewPlayer.gamePlayers == null) return list;

            for (int i = 0; i < DewPlayer.gamePlayers.Count; i++)
            {
                DewPlayer p = DewPlayer.gamePlayers[i];
                if (p == null || !p.isHumanPlayer) continue;
                PartyMemberBuildView view = InspectPlayer(p);
                if (view != null) list.Add(view);
            }

            list.Sort(delegate(PartyMemberBuildView a, PartyMemberBuildView b)
            {
                if (a.IsLocalPlayer != b.IsLocalPlayer) return a.IsLocalPlayer ? -1 : 1;
                return string.Compare(a.PlayerName, b.PlayerName, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        public static PartyMemberBuildView InspectPlayer(DewPlayer player)
        {
            if (player == null) return null;
            Hero hero = player.hero;
            string heroKey = hero != null ? hero.GetType().Name : (player.selectedHeroType ?? string.Empty);
            if (string.IsNullOrEmpty(heroKey)) return null;

            PartyMemberBuildView view = new PartyMemberBuildView();
            view.PlayerNetId = player.netId;
            view.PlayerName = string.IsNullOrEmpty(player.playerName) ? heroKey : player.playerName;
            view.IsLocalPlayer = ReferenceEquals(player, DewPlayer.local);
            view.HeroKey = heroKey;
            view.HeroLevel = hero != null ? hero.level : 1;

            if (hero != null && hero.Skill != null)
            {
                for (int i = 0; i < OrderedSkillSlots.Length; i++)
                {
                    HeroSkillLocation loc = OrderedSkillSlots[i];
                    SkillTrigger st = hero.Skill.GetSkill(loc);
                    if (st == null) continue;
                    view.Skills.Add(new RunSkillEntry((SkillSlotLocation)(int)loc, st.GetType().Name, st.level));
                }

                if (hero.Skill.gems != null)
                {
                    foreach (KeyValuePair<GemLocation, Gem> kv in hero.Skill.gems)
                    {
                        if (kv.Value == null) continue;
                        view.Gems.Add(new RunGemEntry(
                            (SkillSlotLocation)(int)kv.Key.skill,
                            kv.Key.index,
                            kv.Value.GetType().Name,
                            kv.Value.quality));
                    }
                    view.Gems.Sort(delegate(RunGemEntry a, RunGemEntry b)
                    {
                        int c = ((int)a.SkillLocation).CompareTo((int)b.SkillLocation);
                        return c != 0 ? c : a.SlotIndex.CompareTo(b.SlotIndex);
                    });
                }
            }

            HeroLoadoutData loadout = hero != null && hero.loadout != null ? hero.loadout : player.selectedLoadout;
            bool restored = loadout == null ||
                            ConstellationMath.IsRestoredLoadout(loadout.skillQ, loadout.skillR, loadout.skillTrait, loadout.skillMovement);
            view.IsRestoredLoadout = restored;

            if (restored && hero != null && hero.Status != null)
            {
                foreach (StarEffect se in hero.Status.GetStatusEffects<StarEffect>())
                {
                    if (se == null) continue;
                    string key = se.GetType().Name;
                    StarCategory cat = LobbyPresetService.FromGameStarType(se.type);
                    int maxLv = se.maxStarLevel > 0 ? se.maxStarLevel : 1;
                    int lv = ConstellationMath.ClampDisplayLevel(se.skillLevel, maxLv);
                    float strength = se.strength > 0f ? se.strength : 1f;
                    view.Stars.Add(BuildStarRow(cat, cat, key, lv, maxLv, strength));
                }
            }
            else if (loadout != null)
            {
                for (int c = 0; c < GameStarTypes.Length; c++)
                {
                    StarType gt = GameStarTypes[c];
                    StarCategory slotCat = LobbyPresetService.FromGameStarType(gt);
                    List<LoadoutStarItem> list = loadout.GetStarList(gt);
                    if (list == null) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        LoadoutStarItem item = list[i];
                        if (string.IsNullOrEmpty(item.name) || item.level == 0) continue;
                        StarEffect prefab = DewResources.GetByShortTypeName<StarEffect>(item.name, ResourceLoadSettings.Light);
                        StarCategory nativeCat = prefab != null ? LobbyPresetService.FromGameStarType(prefab.type) : slotCat;
                        int maxLv = prefab != null && prefab.maxStarLevel > 0 ? prefab.maxStarLevel : 1;
                        int lv = ConstellationMath.ClampDisplayLevel(item.level, maxLv);
                        float strength = ConstellationMath.GetCrossSlotStrength(slotCat, nativeCat);
                        view.Stars.Add(BuildStarRow(slotCat, nativeCat, item.name, lv, maxLv, strength));
                    }
                }
            }

            view.Snapshot = BuildRunSnapshotFromView(view, player);
            return view;
        }

        public static LiveLoadoutSnapshot CaptureLocalLiveLoadout()
        {
            LiveLoadoutSnapshot snap = new LiveLoadoutSnapshot();
            DewPlayer local = DewPlayer.local;
            if (local == null || local.hero == null) return snap;
            Hero hero = local.hero;
            snap.HeroKey = hero.GetType().Name;
            if (hero.Skill != null)
            {
                for (int i = 0; i < OrderedSkillSlots.Length; i++)
                {
                    SkillTrigger st = hero.Skill.GetSkill(OrderedSkillSlots[i]);
                    if (st != null) snap.OwnedSkills.Add(st.GetType().Name);
                }
                if (hero.Skill.gems != null)
                {
                    foreach (KeyValuePair<GemLocation, Gem> kv in hero.Skill.gems)
                    {
                        if (kv.Value != null) snap.OwnedGems.Add(kv.Value.GetType().Name);
                    }
                }
            }
            return snap;
        }

        public static RunSnapshotData CaptureLocalRunSnapshot()
        {
            if (DewPlayer.local == null) return null;
            PartyMemberBuildView view = InspectPlayer(DewPlayer.local);
            return view != null ? view.Snapshot : null;
        }

        private static RunSnapshotData BuildRunSnapshotFromView(PartyMemberBuildView view, DewPlayer player)
        {
            RunSnapshotData snap = new RunSnapshotData();
            snap.HeroKey = view.HeroKey;
            snap.HeroLevel = view.HeroLevel;
            snap.PlayerName = view.PlayerName;
            snap.Title = string.Empty;
            snap.HasMeta = true;
            snap.Outcome = RunOutcome.InProgress;

            GameSettingsManager gs = NetworkedManagerBase<GameSettingsManager>.softInstance;
            if (gs != null)
            {
                snap.DifficultyKey = gs.difficulty ?? string.Empty;
                if (gs.activeLucidDreams != null)
                {
                    for (int i = 0; i < gs.activeLucidDreams.Count; i++)
                    {
                        if (!string.IsNullOrEmpty(gs.activeLucidDreams[i]))
                        {
                            snap.LucidDreams.Add(gs.activeLucidDreams[i]);
                        }
                    }
                }
            }

            ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;
            if (zm != null)
            {
                snap.LoopIndex = zm.loopIndex;
                snap.VisitedWorlds = zm.currentZoneIndex + 1;
            }

            GameResultManager grm = NetworkedManagerBase<GameResultManager>.softInstance;
            if (grm != null && grm.current != null)
            {
                snap.LimboDepth = grm.current.limboDepth;
                snap.ElapsedSeconds = grm.current.elapsedGameTimeSeconds;
                snap.VisitedLocations = grm.current.visitedLocations;
                if (grm.current.visitedWorlds > snap.VisitedWorlds) snap.VisitedWorlds = grm.current.visitedWorlds;
            }
            else
            {
                try
                {
                    int ld = GameMod_Limbo.Lobby_GetDepth();
                    if (ld > 0) snap.LimboDepth = ld;
                }
                catch
                {
                }
            }

            for (int i = 0; i < view.Skills.Count; i++) snap.Skills.Add(view.Skills[i].Clone());
            for (int i = 0; i < view.Gems.Count; i++) snap.Gems.Add(view.Gems[i].Clone());

            for (int i = 0; i < view.Stars.Count; i++)
            {
                InspectedStarRow row = view.Stars[i];
                snap.GetStars(row.SlotCategory).Add(new StarEntry(row.StarKey, row.Level));
            }
            snap.HasConstellations = view.Stars.Count > 0;
            snap.DejavuItemKey = player != null ? (player.selectedDejavuItem ?? string.Empty) : string.Empty;
            return snap;
        }

        private static InspectedStarRow BuildStarRow(
            StarCategory slotCat,
            StarCategory nativeCat,
            string starKey,
            int level,
            int maxLevel,
            float strength)
        {
            InspectedStarRow row = new InspectedStarRow();
            row.SlotCategory = slotCat;
            row.NativeCategory = nativeCat;
            row.StarKey = starKey;
            row.DisplayName = GameLocalizationBridge.Shared.GetStarName(starKey);
            row.Level = level;
            row.MaxLevel = maxLevel;
            row.Strength = strength;
            row.IsPenalized = strength < 0.99f;
            row.Description = GameLocalizationBridge.Shared.GetStarDescription(starKey, level, strength);
            return row;
        }
    }
}
