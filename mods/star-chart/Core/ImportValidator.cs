using System;
using System.Collections.Generic;

namespace ShapeOfDreamsStarChart.Core
{
    public enum ImportDiffStatus
    {
        Ready = 0,
        Downgraded = 1,
        SkippedLocked = 2,
        SkippedSlotCap = 3,
        SkippedIncompatible = 4,
        SkippedGuestOnly = 5,
        SkippedLimboOrRule = 6,
        SkippedUnknown = 7,
        BlockedFatal = 8
    }

    public enum ImportSectionKind
    {
        Hero = 0,
        TravelerSkill = 1,
        Star = 2,
        Dejavu = 3,
        ObliterationBan = 4,
        LucidDream = 5,
        Cosmetic = 6,
        LobbyState = 7
    }

    public sealed class ImportSectionSelection
    {
        public bool ApplyHeroAndSkills = true;
        public bool ApplyConstellations = true;
        public bool ApplyDejavu = true;
        public bool ApplyObliterationBans = true;
        public bool ApplyLucidDreams = true;
        public bool ApplyCosmetics = false;

        public ImportSectionSelection Clone()
        {
            ImportSectionSelection copy = new ImportSectionSelection();
            copy.ApplyHeroAndSkills = ApplyHeroAndSkills;
            copy.ApplyConstellations = ApplyConstellations;
            copy.ApplyDejavu = ApplyDejavu;
            copy.ApplyObliterationBans = ApplyObliterationBans;
            copy.ApplyLucidDreams = ApplyLucidDreams;
            copy.ApplyCosmetics = ApplyCosmetics;
            return copy;
        }
    }

    public sealed class ImportDiffEntry
    {
        public ImportSectionKind Section;
        public ImportDiffStatus Status;
        public string ItemKey;
        public string DetailCode;
        public int ExtraIntA;
        public int ExtraIntB;

        public ImportDiffEntry(ImportSectionKind section, ImportDiffStatus status, string itemKey, string detailCode, int extraA, int extraB)
        {
            Section = section;
            Status = status;
            ItemKey = itemKey ?? string.Empty;
            DetailCode = detailCode ?? string.Empty;
            ExtraIntA = extraA;
            ExtraIntB = extraB;
        }
    }

    public sealed class StarMetadataInfo
    {
        public string StarKey;
        public string RequiredHeroKey;
        public StarCategory NativeCategory;
        public int MaxLevel;
        public bool IsIncludedInGame;

        public StarMetadataInfo()
        {
            StarKey = string.Empty;
            RequiredHeroKey = string.Empty;
            NativeCategory = StarCategory.Flexible;
            MaxLevel = 1;
            IsIncludedInGame = true;
        }
    }

    public sealed class ProfileCapabilitySnapshot
    {
        public bool IsInLobby;
        public bool IsGameStarting;
        public bool IsLocalReady;
        public bool IsServerHost;
        public bool AllowDejavu;
        public int Stardust;
        public int TotalMasteryLevel;
        public int MaxObliterationSlots;
        public string CurrentHeroKey;

        public HashSet<string> KnownHeroes = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> UnlockedHeroes = new HashSet<string>(StringComparer.Ordinal);

        // HeroKey -> Location -> ordered skill keys available on that Traveler
        public Dictionary<string, Dictionary<SkillSlotLocation, List<string>>> HeroLoadoutSkills =
            new Dictionary<string, Dictionary<SkillSlotLocation, List<string>>>(StringComparer.Ordinal);
        public HashSet<string> UnlockedSkills = new HashSet<string>(StringComparer.Ordinal);

        // Star catalog & local levels (from DewProfile.newStars)
        public Dictionary<string, StarMetadataInfo> StarCatalog = new Dictionary<string, StarMetadataInfo>(StringComparer.Ordinal);
        public Dictionary<string, int> OwnedStarLevels = new Dictionary<string, int>(StringComparer.Ordinal);
        public Dictionary<string, Dictionary<StarCategory, List<int>>> HeroUnlockedStarSlots =
            new Dictionary<string, Dictionary<StarCategory, List<int>>>(StringComparer.Ordinal);

        // Optional incompatibility checker: (starKey, resolvedQ, resolvedR, resolvedD, resolvedM) => true if incompatible
        public Func<string, string, string, string, string, bool> StarIncompatibilityCheck;

        // Deja Vu catalog & eligibility
        public HashSet<string> ValidDejavuItems = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> CompletedDejavuUnlocks = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> DejavuWinItems = new HashSet<string>(StringComparer.Ordinal);
        public Dictionary<string, int> DejavuCosts = new Dictionary<string, int>(StringComparer.Ordinal);

        // Obliteration bans
        public HashSet<string> BannableItems = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> CurrentBannedItems = new HashSet<string>(StringComparer.Ordinal);

        // Lucid dreams
        public HashSet<string> KnownLucidDreams = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> AvailableLucidDreams = new HashSet<string>(StringComparer.Ordinal);

        // Cosmetics
        public HashSet<string> KnownSkins = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> UnlockedSkins = new HashSet<string>(StringComparer.Ordinal);
        public Dictionary<string, string> SkinHeroOwner = new Dictionary<string, string>(StringComparer.Ordinal);
        public HashSet<string> KnownAccessories = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> UnlockedAccessories = new HashSet<string>(StringComparer.Ordinal);
        public Dictionary<string, int> AccessoryTypeSlots = new Dictionary<string, int>(StringComparer.Ordinal);
    }

    public sealed class ImportPreviewPlan
    {
        public LobbyPresetData SourcePreset;
        public ImportSectionSelection Selection;
        public bool CanApply;
        public bool RequiresUnready;
        public string TargetHeroKey;

        // Resolved vanilla indices (-1 = keep current)
        public int ResolvedSkillQIndex = -1;
        public int ResolvedSkillRIndex = -1;
        public int ResolvedSkillIdentityIndex = -1;
        public int ResolvedSkillMovementIndex = -1;
        public string ResolvedSkillQKey = string.Empty;
        public string ResolvedSkillRKey = string.Empty;
        public string ResolvedSkillIdentityKey = string.Empty;
        public string ResolvedSkillMovementKey = string.Empty;

        // Resolved star slot placements: Category -> (slotIndex, StarEntry)
        public Dictionary<StarCategory, List<KeyValuePair<int, StarEntry>>> ResolvedStars =
            new Dictionary<StarCategory, List<KeyValuePair<int, StarEntry>>>();

        public bool WillUpdateConstellations;
        public bool WillUpdateDejavu;
        public string ResolvedDejavuKey = string.Empty;
        public int ResolvedDejavuCost;

        public bool WillUpdateBans;
        public List<string> ResolvedBannedItems = new List<string>();

        public bool WillUpdateLucidDreams;
        public List<string> ResolvedLucidDreams = new List<string>();

        public bool WillUpdateSkin;
        public string ResolvedSkinKey = string.Empty;
        public bool WillUpdateAccessories;
        public List<string> ResolvedAccessories = new List<string>();

        public List<ImportDiffEntry> Entries = new List<ImportDiffEntry>();

        public int ReadyCount;
        public int DowngradedCount;
        public int SkippedCount;
        public int FatalCount;

        public ImportPreviewPlan()
        {
            ResolvedStars[StarCategory.Destruction] = new List<KeyValuePair<int, StarEntry>>();
            ResolvedStars[StarCategory.Life] = new List<KeyValuePair<int, StarEntry>>();
            ResolvedStars[StarCategory.Imagination] = new List<KeyValuePair<int, StarEntry>>();
            ResolvedStars[StarCategory.Flexible] = new List<KeyValuePair<int, StarEntry>>();
        }
    }

    /// <summary>
    /// Pure-C# validation and partial-apply planner. Guarantees zero crashes or Cross-Save corruption
    /// when importing presets across different unlock progress, Lobby host/guest roles, or game patches.
    /// </summary>
    public static class ImportValidator
    {
        private static readonly StarCategory[] AllCategories =
        {
            StarCategory.Destruction,
            StarCategory.Life,
            StarCategory.Imagination,
            StarCategory.Flexible
        };

        public static ImportPreviewPlan BuildPlan(
            LobbyPresetData preset,
            ProfileCapabilitySnapshot cap,
            ImportSectionSelection selection)
        {
            ImportPreviewPlan plan = new ImportPreviewPlan();
            plan.SourcePreset = preset != null ? preset.Clone() : new LobbyPresetData();
            plan.Selection = selection != null ? selection.Clone() : new ImportSectionSelection();

            if (preset == null || cap == null)
            {
                AddEntry(plan, ImportSectionKind.LobbyState, ImportDiffStatus.BlockedFatal, string.Empty, "missing_input", 0, 0);
                FinalizePlan(plan);
                return plan;
            }

            preset.EnsureLists();
            plan.TargetHeroKey = preset.HeroKey;

            // 1. Lobby state gate
            if (!cap.IsInLobby)
            {
                AddEntry(plan, ImportSectionKind.LobbyState, ImportDiffStatus.BlockedFatal, string.Empty, "not_in_lobby", 0, 0);
            }
            if (cap.IsGameStarting)
            {
                AddEntry(plan, ImportSectionKind.LobbyState, ImportDiffStatus.BlockedFatal, string.Empty, "game_starting", 0, 0);
            }
            if (cap.IsLocalReady)
            {
                plan.RequiresUnready = true;
                AddEntry(plan, ImportSectionKind.LobbyState, ImportDiffStatus.BlockedFatal, string.Empty, "player_ready", 0, 0);
            }

            // 2. Hero gate
            if (string.IsNullOrEmpty(preset.HeroKey) || !cap.KnownHeroes.Contains(preset.HeroKey))
            {
                AddEntry(plan, ImportSectionKind.Hero, ImportDiffStatus.BlockedFatal, preset.HeroKey, "unknown_hero", 0, 0);
                FinalizePlan(plan);
                return plan;
            }
            if (!cap.UnlockedHeroes.Contains(preset.HeroKey))
            {
                AddEntry(plan, ImportSectionKind.Hero, ImportDiffStatus.BlockedFatal, preset.HeroKey, "locked_hero", 0, 0);
                FinalizePlan(plan);
                return plan;
            }
            AddEntry(plan, ImportSectionKind.Hero, ImportDiffStatus.Ready, preset.HeroKey, "hero_ready", 0, 0);

            // 3. Traveler skills (Q, R, Identity, Movement)
            if (plan.Selection.ApplyHeroAndSkills && preset.HasTravelerSkills)
            {
                plan.ResolvedSkillQIndex = ResolveTravelerSkill(plan, cap, preset.HeroKey, SkillSlotLocation.Q, preset.SkillQKey, out plan.ResolvedSkillQKey);
                plan.ResolvedSkillRIndex = ResolveTravelerSkill(plan, cap, preset.HeroKey, SkillSlotLocation.R, preset.SkillRKey, out plan.ResolvedSkillRKey);
                plan.ResolvedSkillIdentityIndex = ResolveTravelerSkill(plan, cap, preset.HeroKey, SkillSlotLocation.Identity, preset.SkillIdentityKey, out plan.ResolvedSkillIdentityKey);
                plan.ResolvedSkillMovementIndex = ResolveTravelerSkill(plan, cap, preset.HeroKey, SkillSlotLocation.Movement, preset.SkillMovementKey, out plan.ResolvedSkillMovementKey);
            }

            // 4. Constellations (with partial-apply overflow, local star-level clamping, and incompatibility pruning)
            if (plan.Selection.ApplyConstellations && preset.HasConstellations)
            {
                plan.WillUpdateConstellations = true;
                HashSet<string> usedStars = new HashSet<string>(StringComparer.Ordinal);
                Dictionary<StarCategory, List<int>> heroSlots = null;
                cap.HeroUnlockedStarSlots.TryGetValue(preset.HeroKey, out heroSlots);

                for (int c = 0; c < AllCategories.Length; c++)
                {
                    StarCategory cat = AllCategories[c];
                    List<string> requested = preset.GetStars(cat);
                    List<int> availableSlots = null;
                    if (heroSlots != null) heroSlots.TryGetValue(cat, out availableSlots);
                    int capacity = availableSlots != null ? availableSlots.Count : 0;
                    int placed = 0;

                    for (int i = 0; i < requested.Count; i++)
                    {
                        string starKey = requested[i];
                        if (string.IsNullOrEmpty(starKey)) continue;

                        StarMetadataInfo meta;
                        if (!cap.StarCatalog.TryGetValue(starKey, out meta) || meta == null || !meta.IsIncludedInGame)
                        {
                            AddEntry(plan, ImportSectionKind.Star, ImportDiffStatus.SkippedUnknown, starKey, "unknown_star", (int)cat, 0);
                            continue;
                        }
                        if (!string.IsNullOrEmpty(meta.RequiredHeroKey) &&
                            !string.Equals(meta.RequiredHeroKey, preset.HeroKey, StringComparison.Ordinal))
                        {
                            AddEntry(plan, ImportSectionKind.Star, ImportDiffStatus.SkippedIncompatible, starKey, "wrong_hero_star", (int)cat, 0);
                            continue;
                        }
                        if (usedStars.Contains(starKey))
                        {
                            AddEntry(plan, ImportSectionKind.Star, ImportDiffStatus.SkippedIncompatible, starKey, "duplicate_star", (int)cat, 0);
                            continue;
                        }

                        int ownedLevel = 0;
                        cap.OwnedStarLevels.TryGetValue(starKey, out ownedLevel);
                        if (ownedLevel <= 0)
                        {
                            AddEntry(plan, ImportSectionKind.Star, ImportDiffStatus.SkippedLocked, starKey, "locked_star", (int)cat, 0);
                            continue;
                        }

                        if (cap.StarIncompatibilityCheck != null &&
                            cap.StarIncompatibilityCheck(
                                starKey,
                                plan.ResolvedSkillQKey,
                                plan.ResolvedSkillRKey,
                                plan.ResolvedSkillIdentityKey,
                                plan.ResolvedSkillMovementKey))
                        {
                            AddEntry(plan, ImportSectionKind.Star, ImportDiffStatus.SkippedIncompatible, starKey, "incompatible_star", (int)cat, 0);
                            continue;
                        }

                        if (placed >= capacity)
                        {
                            AddEntry(plan, ImportSectionKind.Star, ImportDiffStatus.SkippedSlotCap, starKey, "slot_cap_overflow", placed + 1, capacity);
                            continue;
                        }

                        int clampedLevel = ConstellationMath.ClampDisplayLevel(ownedLevel, meta.MaxLevel);
                        int slotIdx = availableSlots[placed];
                        placed++;
                        usedStars.Add(starKey);
                        plan.ResolvedStars[cat].Add(new KeyValuePair<int, StarEntry>(slotIdx, new StarEntry(starKey, clampedLevel)));

                        if (meta.MaxLevel > 1 && clampedLevel < meta.MaxLevel)
                        {
                            AddEntry(plan, ImportSectionKind.Star, ImportDiffStatus.Downgraded, starKey, "star_local_level", clampedLevel, meta.MaxLevel);
                        }
                        else
                        {
                            AddEntry(plan, ImportSectionKind.Star, ImportDiffStatus.Ready, starKey, "star_ready", clampedLevel, meta.MaxLevel);
                        }
                    }
                }
            }

            // 5. Obliteration Bans (Host-only, evaluated before Deja Vu so bans can guard Deja Vu!)
            HashSet<string> effectiveBans = new HashSet<string>(cap.CurrentBannedItems, StringComparer.Ordinal);
            if (plan.Selection.ApplyObliterationBans && preset.HasObliterationBans)
            {
                if (!cap.IsServerHost)
                {
                    AddEntry(plan, ImportSectionKind.ObliterationBan, ImportDiffStatus.SkippedGuestOnly, string.Empty, "host_only_bans", preset.BannedGameItems.Count, 0);
                }
                else
                {
                    plan.WillUpdateBans = true;
                    effectiveBans.Clear();
                    int maxSlots = cap.MaxObliterationSlots > 0 ? cap.MaxObliterationSlots : 0;
                    HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);

                    for (int i = 0; i < preset.BannedGameItems.Count; i++)
                    {
                        string banKey = preset.BannedGameItems[i];
                        if (string.IsNullOrEmpty(banKey) || !seen.Add(banKey)) continue;
                        if (!cap.BannableItems.Contains(banKey))
                        {
                            AddEntry(plan, ImportSectionKind.ObliterationBan, ImportDiffStatus.SkippedUnknown, banKey, "unknown_ban_item", 0, 0);
                            continue;
                        }
                        if (plan.ResolvedBannedItems.Count >= maxSlots)
                        {
                            AddEntry(plan, ImportSectionKind.ObliterationBan, ImportDiffStatus.SkippedSlotCap, banKey, "obliteration_slot_cap", plan.ResolvedBannedItems.Count + 1, maxSlots);
                            continue;
                        }
                        plan.ResolvedBannedItems.Add(banKey);
                        effectiveBans.Add(banKey);
                        AddEntry(plan, ImportSectionKind.ObliterationBan, ImportDiffStatus.Ready, banKey, "ban_ready", 0, 0);
                    }
                }
            }

            // 6. Deja Vu
            if (plan.Selection.ApplyDejavu && preset.HasDejavu)
            {
                if (string.IsNullOrEmpty(preset.DejavuItemKey))
                {
                    plan.WillUpdateDejavu = true;
                    plan.ResolvedDejavuKey = string.Empty;
                    plan.ResolvedDejavuCost = 0;
                    AddEntry(plan, ImportSectionKind.Dejavu, ImportDiffStatus.Ready, string.Empty, "dejavu_clear", 0, 0);
                }
                else
                {
                    string dj = preset.DejavuItemKey;
                    if (!cap.ValidDejavuItems.Contains(dj))
                    {
                        AddEntry(plan, ImportSectionKind.Dejavu, ImportDiffStatus.SkippedUnknown, dj, "unknown_dejavu", 0, 0);
                    }
                    else if (!cap.AllowDejavu)
                    {
                        AddEntry(plan, ImportSectionKind.Dejavu, ImportDiffStatus.SkippedLimboOrRule, dj, "dejavu_disabled_by_room", 0, 0);
                    }
                    else if (effectiveBans.Contains(dj))
                    {
                        AddEntry(plan, ImportSectionKind.Dejavu, ImportDiffStatus.SkippedLimboOrRule, dj, "dejavu_banned", 0, 0);
                    }
                    else if (cap.TotalMasteryLevel < 50 || !cap.CompletedDejavuUnlocks.Contains(dj) || !cap.DejavuWinItems.Contains(dj))
                    {
                        AddEntry(plan, ImportSectionKind.Dejavu, ImportDiffStatus.SkippedLocked, dj, "dejavu_locked", cap.TotalMasteryLevel, 50);
                    }
                    else
                    {
                        int cost = 0;
                        cap.DejavuCosts.TryGetValue(dj, out cost);
                        if (cost > cap.Stardust)
                        {
                            AddEntry(plan, ImportSectionKind.Dejavu, ImportDiffStatus.SkippedLimboOrRule, dj, "dejavu_insufficient_stardust", cost, cap.Stardust);
                        }
                        else
                        {
                            plan.WillUpdateDejavu = true;
                            plan.ResolvedDejavuKey = dj;
                            plan.ResolvedDejavuCost = cost;
                            AddEntry(plan, ImportSectionKind.Dejavu, ImportDiffStatus.Ready, dj, "dejavu_ready", cost, 0);
                        }
                    }
                }
            }

            // 7. Lucid Dreams (Host-only)
            if (plan.Selection.ApplyLucidDreams && preset.HasLucidDreams)
            {
                if (!cap.IsServerHost)
                {
                    AddEntry(plan, ImportSectionKind.LucidDream, ImportDiffStatus.SkippedGuestOnly, string.Empty, "host_only_lucids", preset.LucidDreams.Count, 0);
                }
                else
                {
                    plan.WillUpdateLucidDreams = true;
                    HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
                    for (int i = 0; i < preset.LucidDreams.Count; i++)
                    {
                        string ld = preset.LucidDreams[i];
                        if (string.IsNullOrEmpty(ld) || !seen.Add(ld)) continue;
                        if (!cap.KnownLucidDreams.Contains(ld))
                        {
                            AddEntry(plan, ImportSectionKind.LucidDream, ImportDiffStatus.SkippedUnknown, ld, "unknown_lucid", 0, 0);
                            continue;
                        }
                        if (!cap.AvailableLucidDreams.Contains(ld))
                        {
                            AddEntry(plan, ImportSectionKind.LucidDream, ImportDiffStatus.SkippedLocked, ld, "locked_lucid", 0, 0);
                            continue;
                        }
                        plan.ResolvedLucidDreams.Add(ld);
                        AddEntry(plan, ImportSectionKind.LucidDream, ImportDiffStatus.Ready, ld, "lucid_ready", 0, 0);
                    }
                }
            }

            // 8. Optional Cosmetics
            if (plan.Selection.ApplyCosmetics && preset.HasCosmetics)
            {
                if (!string.IsNullOrEmpty(preset.SkinKey))
                {
                    string ownerHero;
                    bool validForHero = !cap.SkinHeroOwner.TryGetValue(preset.SkinKey, out ownerHero) ||
                                        string.IsNullOrEmpty(ownerHero) ||
                                        string.Equals(ownerHero, preset.HeroKey, StringComparison.Ordinal);
                    if (!cap.KnownSkins.Contains(preset.SkinKey))
                    {
                        AddEntry(plan, ImportSectionKind.Cosmetic, ImportDiffStatus.SkippedUnknown, preset.SkinKey, "unknown_skin", 0, 0);
                    }
                    else if (!validForHero)
                    {
                        AddEntry(plan, ImportSectionKind.Cosmetic, ImportDiffStatus.SkippedIncompatible, preset.SkinKey, "wrong_hero_skin", 0, 0);
                    }
                    else if (!cap.UnlockedSkins.Contains(preset.SkinKey))
                    {
                        AddEntry(plan, ImportSectionKind.Cosmetic, ImportDiffStatus.SkippedLocked, preset.SkinKey, "locked_skin", 0, 0);
                    }
                    else
                    {
                        plan.WillUpdateSkin = true;
                        plan.ResolvedSkinKey = preset.SkinKey;
                        AddEntry(plan, ImportSectionKind.Cosmetic, ImportDiffStatus.Ready, preset.SkinKey, "skin_ready", 0, 0);
                    }
                }

                if (preset.AccessoryKeys != null && preset.AccessoryKeys.Count > 0)
                {
                    HashSet<int> usedAccTypes = new HashSet<int>();
                    for (int i = 0; i < preset.AccessoryKeys.Count; i++)
                    {
                        string acc = preset.AccessoryKeys[i];
                        if (string.IsNullOrEmpty(acc)) continue;
                        if (!cap.KnownAccessories.Contains(acc))
                        {
                            AddEntry(plan, ImportSectionKind.Cosmetic, ImportDiffStatus.SkippedUnknown, acc, "unknown_accessory", 0, 0);
                            continue;
                        }
                        if (!cap.UnlockedAccessories.Contains(acc))
                        {
                            AddEntry(plan, ImportSectionKind.Cosmetic, ImportDiffStatus.SkippedLocked, acc, "locked_accessory", 0, 0);
                            continue;
                        }
                        int accSlot = i;
                        if (cap.AccessoryTypeSlots.TryGetValue(acc, out accSlot) && !usedAccTypes.Add(accSlot))
                        {
                            AddEntry(plan, ImportSectionKind.Cosmetic, ImportDiffStatus.SkippedIncompatible, acc, "duplicate_accessory_slot", accSlot, 0);
                            continue;
                        }
                        plan.WillUpdateAccessories = true;
                        plan.ResolvedAccessories.Add(acc);
                        AddEntry(plan, ImportSectionKind.Cosmetic, ImportDiffStatus.Ready, acc, "accessory_ready", 0, 0);
                    }
                }
            }

            FinalizePlan(plan);
            return plan;
        }

        private static int ResolveTravelerSkill(
            ImportPreviewPlan plan,
            ProfileCapabilitySnapshot cap,
            string heroKey,
            SkillSlotLocation loc,
            string skillKey,
            out string resolvedKey)
        {
            resolvedKey = string.Empty;
            if (string.IsNullOrEmpty(skillKey)) return -1;

            Dictionary<SkillSlotLocation, List<string>> perSlot;
            List<string> options = null;
            if (cap.HeroLoadoutSkills.TryGetValue(heroKey, out perSlot) && perSlot != null)
            {
                perSlot.TryGetValue(loc, out options);
            }

            int foundIndex = -1;
            if (options != null)
            {
                for (int i = 0; i < options.Count; i++)
                {
                    if (string.Equals(options[i], skillKey, StringComparison.Ordinal))
                    {
                        foundIndex = i;
                        break;
                    }
                }
            }

            if (foundIndex < 0)
            {
                AddEntry(plan, ImportSectionKind.TravelerSkill, ImportDiffStatus.SkippedUnknown, skillKey, "unknown_traveler_skill", (int)loc, 0);
                return -1;
            }
            if (!cap.UnlockedSkills.Contains(skillKey))
            {
                AddEntry(plan, ImportSectionKind.TravelerSkill, ImportDiffStatus.SkippedLocked, skillKey, "locked_traveler_skill", (int)loc, 0);
                return -1;
            }

            resolvedKey = skillKey;
            AddEntry(plan, ImportSectionKind.TravelerSkill, ImportDiffStatus.Ready, skillKey, "skill_ready", (int)loc, foundIndex);
            return foundIndex;
        }

        private static void AddEntry(
            ImportPreviewPlan plan,
            ImportSectionKind section,
            ImportDiffStatus status,
            string itemKey,
            string detailCode,
            int extraA,
            int extraB)
        {
            plan.Entries.Add(new ImportDiffEntry(section, status, itemKey, detailCode, extraA, extraB));
            if (status == ImportDiffStatus.Ready) plan.ReadyCount++;
            else if (status == ImportDiffStatus.Downgraded) plan.DowngradedCount++;
            else if (status == ImportDiffStatus.BlockedFatal) plan.FatalCount++;
            else plan.SkippedCount++;
        }

        private static void FinalizePlan(ImportPreviewPlan plan)
        {
            plan.CanApply = plan.FatalCount == 0;
        }
    }
}
