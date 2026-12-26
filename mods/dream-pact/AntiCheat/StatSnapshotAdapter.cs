using System;
using System.Collections.Generic;
using System.Reflection;
using ShapeOfDreamsDreamPact.Core;

namespace ShapeOfDreamsDreamPact.AntiCheat
{
    /// <summary>
    /// Extracts pure-C# snapshots from live Dew.Core / Dew.Contents Hero, EntityStatus, HeroSkill,
    /// HeroLoadoutData, and all 6 IL-verified finalStatsProcessors without ever mutating SyncVars.
    /// </summary>
    internal static class StatSnapshotAdapter
    {
        private static readonly FieldInfo VesperRatioField =
            typeof(Se_Star_Vesper_D_ConvertAPToAD).GetField("ratio", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo YubarRatioField =
            typeof(Se_Star_Yubar_D_ConvertADToAP).GetField("ratio", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo KillingFlowRatioField =
            typeof(Se_D_TheKillingFlow).GetField("atkSpdPercentageToAdRatio", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo AnnihilationAtkSpdField =
            typeof(Se_R_AnnihilationStance).GetField("atkSpdPercentage", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo CetusAmpField =
            typeof(Se_Star_Cetus_D_AdApUpByBonusHp).GetField("ampValue", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        public static LoadoutAuditInput BuildLoadoutInput(DewPlayer player, double joinedElapsedSeconds)
        {
            if (player == null) return null;
            LoadoutAuditInput input = new LoadoutAuditInput();
            input.PlayerGuid = player.guid ?? string.Empty;
            input.PlayerName = player.playerName ?? string.Empty;
            input.HeroTypeName = player.selectedHeroType ?? string.Empty;
            input.JoinedElapsedSeconds = joinedElapsedSeconds;

            Hero heroPrefab = null;
            if (!string.IsNullOrEmpty(input.HeroTypeName))
            {
                try
                {
                    input.IsHeroIncludedInGame = Dew.IsHeroIncludedInGame(input.HeroTypeName);
                    heroPrefab = DewResources.GetByShortTypeName<Hero>(input.HeroTypeName, ResourceLoadSettings.Light);
                }
                catch
                {
                    heroPrefab = null;
                }
            }

            if (heroPrefab != null)
            {
                input.IsHeroExcludedFromPool = heroPrefab.excludeFromPool;
                HeroConstellationSettings cD = heroPrefab.GetConstellationSettings(StarType.Destruction);
                HeroConstellationSettings cL = heroPrefab.GetConstellationSettings(StarType.Life);
                HeroConstellationSettings cI = heroPrefab.GetConstellationSettings(StarType.Imagination);
                HeroConstellationSettings cF = heroPrefab.GetConstellationSettings(StarType.Flexible);
                if (cD != null) input.MaxDestructionSlots = cD.maxCount;
                if (cL != null) input.MaxLifeSlots = cL.maxCount;
                if (cI != null) input.MaxImaginationSlots = cI.maxCount;
                if (cF != null) input.MaxFlexibleSlots = cF.maxCount;

                HeroSkill prefabSkill = heroPrefab.Skill;
                if (prefabSkill != null)
                {
                    if (prefabSkill.loadoutQ != null) input.AvailableQCount = Math.Max(1, prefabSkill.loadoutQ.Length);
                    if (prefabSkill.loadoutR != null) input.AvailableRCount = Math.Max(1, prefabSkill.loadoutR.Length);
                    if (prefabSkill.loadoutTrait != null) input.AvailableTraitCount = Math.Max(1, prefabSkill.loadoutTrait.Length);
                    if (prefabSkill.loadoutMovement != null) input.AvailableMovementCount = Math.Max(1, prefabSkill.loadoutMovement.Length);
                }
            }

            try
            {
                if (player.profileStats != null && player.profileStats.heroes != null && !string.IsNullOrEmpty(input.HeroTypeName))
                {
                    DewProfileStats.HeroData hd;
                    if (player.profileStats.heroes.TryGetValue(input.HeroTypeName, out hd) && hd != null)
                    {
                        input.HasProfileStats = player.isEveryInfoSet;
                        input.HeroMasteryLevel = player.totalMasteryLevel;
                    }
                }
            }
            catch
            {
            }

            GameSettingsManager gsm = NetworkedManagerBase<GameSettingsManager>.softInstance;
            input.SelectedDejavuItem = player.selectedDejavuItem ?? string.Empty;
            input.AllowDejavu = gsm == null || gsm.allowDejavu;
            if (!string.IsNullOrEmpty(input.SelectedDejavuItem))
            {
                try
                {
                    input.IsDejavuBanned = gsm != null && gsm.bannedGameItems != null && gsm.bannedGameItems.Contains(input.SelectedDejavuItem);
                    input.IsDejavuIncludedInGame = Dew.IsSkillIncludedInGame(input.SelectedDejavuItem)
                        || Dew.IsGemIncludedInGame(input.SelectedDejavuItem);
                }
                catch
                {
                    input.IsDejavuIncludedInGame = true;
                }
            }

            HeroLoadoutData loadout = player.hero != null && player.hero.loadout != null
                ? player.hero.loadout
                : player.selectedLoadout;

            if (loadout != null)
            {
                input.SkillQIndex = loadout.skillQ;
                input.SkillRIndex = loadout.skillR;
                input.SkillTraitIndex = loadout.skillTrait;
                input.SkillMovementIndex = loadout.skillMovement;

                AppendStars(input.Stars, loadout.cDestruction, PactStarCategory.Destruction, heroPrefab, loadout);
                AppendStars(input.Stars, loadout.cLife, PactStarCategory.Life, heroPrefab, loadout);
                AppendStars(input.Stars, loadout.cImagination, PactStarCategory.Imagination, heroPrefab, loadout);
                AppendStars(input.Stars, loadout.cFlexible, PactStarCategory.Flexible, heroPrefab, loadout);
            }

            return input;
        }

        public static EquipmentAuditInput BuildEquipmentInput(
            DewPlayer player,
            CausalProvenanceLedger ledger,
            bool hasServerSlotTracking,
            bool isContinueSave)
        {
            if (player == null || player.hero == null || player.hero.Skill == null) return null;

            Hero hero = player.hero;
            HeroSkill hs = hero.Skill;
            ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;

            EquipmentAuditInput input = new EquipmentAuditInput();
            input.PlayerGuid = player.guid ?? string.Empty;
            input.PlayerName = player.playerName ?? string.Empty;
            input.ZoneIndex = zm != null ? zm.currentZoneIndex : 0;
            input.LoopIndex = zm != null ? zm.loopIndex : 0;
            input.ClearedCombatRooms = zm != null ? zm.clearedCombatRooms : 0;
            input.IsContinueSave = isContinueSave;
            input.HasServerSlotTracking = hasServerSlotTracking;

            if (ledger != null)
            {
                int[] auth = ledger.GetOrCreateAuthorizedSlots(input.PlayerGuid);
                for (int i = 0; i < 6 && i < auth.Length; i++)
                {
                    input.AuthorizedMaxGemCounts[i] = auth[i];
                }
            }

            HeroSkillLocation[] locs = new HeroSkillLocation[]
            {
                HeroSkillLocation.Q,
                HeroSkillLocation.W,
                HeroSkillLocation.E,
                HeroSkillLocation.R,
                HeroSkillLocation.Identity,
                HeroSkillLocation.Movement
            };

            for (int i = 0; i < locs.Length; i++)
            {
                HeroSkillLocation loc = locs[i];
                SkillTrigger st = hs.GetSkill(loc);
                SkillSlotSnapshot snap = new SkillSlotSnapshot();
                snap.Slot = (PactSkillSlot)(int)loc;
                snap.MaxGemCount = hs.GetMaxGemCount(loc);
                if (st != null)
                {
                    snap.NetId = st.netId;
                    snap.SkillTypeName = st.GetType().Name;
                    snap.Level = st.level;
                }
                input.Skills.Add(snap);
            }

            if (hs.gems != null)
            {
                foreach (KeyValuePair<GemLocation, Gem> kv in hs.gems)
                {
                    Gem gem = kv.Value;
                    if (gem == null) continue;
                    GemSocketSnapshot gs = new GemSocketSnapshot();
                    gs.NetId = gem.netId;
                    gs.SkillSlot = (PactSkillSlot)(int)kv.Key.skill;
                    gs.GemIndex = kv.Key.index;
                    gs.GemTypeName = gem.GetType().Name;
                    gs.Quality = gem.quality;
                    input.Gems.Add(gs);
                }
            }

            return input;
        }

        public static StatAuditInput BuildStatInput(DewPlayer player, bool isContinueSave)
        {
            if (player == null || player.hero == null || player.hero.Status == null) return null;

            Hero hero = player.hero;
            EntityStatus status = hero.Status;
            ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;
            GameManager gm = NetworkedManagerBase<GameManager>.softInstance;

            StatAuditInput input = new StatAuditInput();
            input.PlayerGuid = player.guid ?? string.Empty;
            input.PlayerName = player.playerName ?? string.Empty;
            input.HeroLevel = status.level;
            input.ZoneIndex = zm != null ? zm.currentZoneIndex : 0;
            input.LoopIndex = zm != null ? zm.loopIndex : 0;
            input.ClearedCombatRooms = zm != null ? zm.clearedCombatRooms : 0;
            input.ElapsedGameTime = gm != null ? gm.elapsedGameTime : 0f;
            input.IsContinueSave = isContinueSave;
            input.Gold = player.gold;
            input.DreamDust = player.dreamDust;
            input.PlatinumCoin = player.platinumCoin;

            input.LiveBase = ConvertBase(status.baseStats);
            input.LiveScaling = ConvertBonus(status.scalingStats);
            input.LiveBonus = ConvertBonus(status.bonusStats);
            input.LiveFinal = ConvertFinal(status.finalStats);

            // Prefab baseline for AC-E01
            try
            {
                Hero prefab = DewResources.GetByType<Hero>(hero.GetType(), ResourceLoadSettings.Light);
                if (prefab != null && prefab.Status != null)
                {
                    input.HasPrefabBaseline = true;
                    input.PrefabBase = ConvertBase(prefab.Status.baseStats);
                    input.PrefabScaling = ConvertBonus(prefab.Status.scalingStats);
                }
            }
            catch
            {
                input.HasPrefabBaseline = false;
            }

            // Populate all 6 finalStatsProcessors + status effect speed/haste/armor/invuln
            StatProcessorFlags proc = input.Processors;
            proc.HasRoot = status.hasRoot;
            proc.TotalSpeed = status.totalSpeed;
            proc.TotalSlow = status.totalSlow;
            proc.TotalHaste = status.totalHaste;
            proc.TotalCripple = status.totalCripple;
            proc.TotalArmorFromStatusEffects = status.totalArmorFromStatusEffects;

            List<StatusEffect> effects = status.statusEffects;
            if (effects != null)
            {
                for (int i = 0; i < effects.Count; i++)
                {
                    StatusEffect se = effects[i];
                    if (se == null || !se.isActive) continue;

                    Se_Star_Vesper_D_ConvertAPToAD vesper = se as Se_Star_Vesper_D_ConvertAPToAD;
                    if (vesper != null)
                    {
                        float r;
                        if (TryReadStarScaling(vesper, VesperRatioField, out r))
                        {
                            proc.HasVesperApToAd = true;
                            proc.VesperRatio = r;
                        }
                        continue;
                    }

                    Se_Star_Yubar_D_ConvertADToAP yubar = se as Se_Star_Yubar_D_ConvertADToAP;
                    if (yubar != null)
                    {
                        float r;
                        if (TryReadStarScaling(yubar, YubarRatioField, out r))
                        {
                            proc.HasYubarAdToAp = true;
                            proc.YubarRatio = r;
                        }
                        continue;
                    }

                    Se_D_TheKillingFlow kf = se as Se_D_TheKillingFlow;
                    if (kf != null)
                    {
                        float r;
                        if (TryReadAbilityScaling(kf, KillingFlowRatioField, status, out r))
                        {
                            proc.HasKillingFlow = true;
                            proc.KillingFlowRatio = r;
                        }
                        continue;
                    }

                    Se_R_AnnihilationStance ann = se as Se_R_AnnihilationStance;
                    if (ann != null)
                    {
                        float r;
                        if (TryReadAbilityScaling(ann, AnnihilationAtkSpdField, status, out r))
                        {
                            proc.HasAnnihilationStance = true;
                            proc.AnnihilationAtkSpdPct = r;
                        }
                        continue;
                    }

                    Se_Star_Cetus_D_AdApUpByBonusHp cetus = se as Se_Star_Cetus_D_AdApUpByBonusHp;
                    if (cetus != null)
                    {
                        float r;
                        if (TryReadStarScaling(cetus, CetusAmpField, out r))
                        {
                            proc.HasCetusBonusHp = true;
                            proc.CetusAmp = r;
                        }
                        continue;
                    }

                    // Check for unattributed infinite invulnerability (e.g. ConsoleInvul) outside cutscenes
                    Se_GenericEffectContainer container = se as Se_GenericEffectContainer;
                    if (container != null && !player.isPlayingCutscene)
                    {
                        string seName = se.name ?? string.Empty;
                        if (seName.IndexOf("ConsoleInvul", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            input.HasInfiniteUnattributedInvuln = true;
                            input.InvulnSourceId = seName;
                        }
                    }
                }
            }

            if (hero.Skill != null && hero.Skill.gems != null)
            {
                foreach (KeyValuePair<GemLocation, Gem> kv in hero.Skill.gems)
                {
                    if (kv.Value is Gem_L_Supersymmetry && kv.Value.isActive)
                    {
                        proc.HasSupersymmetry = true;
                        break;
                    }
                }
            }

            return input;
        }

        private static void AppendStars(
            List<StarEntrySnapshot> target,
            List<LoadoutStarItem> list,
            PactStarCategory listCat,
            Hero heroPrefab,
            HeroLoadoutData loadout)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                LoadoutStarItem item = list[i];
                StarEntrySnapshot s = new StarEntrySnapshot();
                s.Name = item.name ?? string.Empty;
                s.Level = item.level;
                s.ListCategory = listCat;
                s.PrefabCategory = listCat;
                s.MaxLevel = 1;
                s.IsIncludedInGame = !string.IsNullOrEmpty(s.Name) && SafeIsStarIncluded(s.Name);

                StarEffect prefab = null;
                if (!string.IsNullOrEmpty(s.Name))
                {
                    try
                    {
                        prefab = DewResources.GetByShortTypeName<StarEffect>(s.Name, ResourceLoadSettings.Light);
                    }
                    catch
                    {
                        prefab = null;
                    }
                }

                if (prefab != null)
                {
                    s.PrefabCategory = (PactStarCategory)(int)prefab.type;
                    s.MaxLevel = prefab.maxStarLevel > 0 ? prefab.maxStarLevel : 1;
                    s.RequiredMasteryLevel = prefab.requiredLevel;
                    if (prefab.heroType != null && heroPrefab != null)
                    {
                        s.MatchesHero = prefab.heroType == heroPrefab.GetType();
                    }
                    try
                    {
                        if (heroPrefab != null)
                        {
                            s.IsIncompatible = prefab.IsIncompatibleWith(heroPrefab, loadout);
                        }
                    }
                    catch
                    {
                        s.IsIncompatible = false;
                    }
                }
                else
                {
                    s.IsIncludedInGame = false;
                }

                target.Add(s);
            }
        }

        private static bool SafeIsStarIncluded(string starName)
        {
            try { return Dew.IsStarIncludedInGame(starName); }
            catch { return true; }
        }

        private static bool TryReadStarScaling(StarEffect star, FieldInfo field, out float value)
        {
            value = 0f;
            if (star == null || field == null) return false;
            int? prev = ScalingValue.levelOverride;
            try
            {
                object raw = field.GetValue(star);
                if (raw is StarScalingValue)
                {
                    StarScalingValue ssv = (StarScalingValue)raw;
                    ScalingValue.levelOverride = null;
                    value = ssv.GetValue(Math.Max(1, star.effectiveLevel), star.strength);
                    return !float.IsNaN(value) && !float.IsInfinity(value);
                }
            }
            catch
            {
            }
            finally
            {
                ScalingValue.levelOverride = prev;
            }
            return false;
        }

        private static bool TryReadAbilityScaling(AbilityInstance inst, FieldInfo field, EntityStatus status, out float value)
        {
            value = 0f;
            if (inst == null || field == null || status == null) return false;
            int? prev = ScalingValue.levelOverride;
            try
            {
                object raw = field.GetValue(inst);
                if (raw is ScalingValue)
                {
                    ScalingValue sv = (ScalingValue)raw;
                    ScalingValue.levelOverride = null;
                    FinalStats fs = status.finalStats;
                    float bonusHp = Math.Max(0f, status.GetBonusHealth());
                    value = sv.GetValue(Math.Max(1, inst.effectiveLevel), fs.attackDamage, fs.abilityPower, fs.armor, bonusHp, fs.critChance);
                    return !float.IsNaN(value) && !float.IsInfinity(value);
                }
            }
            catch
            {
            }
            finally
            {
                ScalingValue.levelOverride = prev;
            }
            return false;
        }

        private static PureBaseStats ConvertBase(BaseStats b)
        {
            PureBaseStats r = new PureBaseStats();
            r.AttackDamage = b.attackDamage;
            r.AbilityPower = b.abilityPower;
            r.MaxHealth = b.maxHealth;
            r.MaxMana = b.maxMana;
            r.HealthRegen = b.healthRegen;
            r.ManaRegen = b.manaRegen;
            r.CritAmp = b.critAmp;
            r.CritChance = b.critChance;
            r.Tenacity = b.tenacity;
            r.AbilityHaste = b.abilityHaste;
            r.FireEffectAmp = b.fireEffectAmp;
            r.ColdEffectAmp = b.coldEffectAmp;
            r.LightEffectAmp = b.lightEffectAmp;
            r.DarkEffectAmp = b.darkEffectAmp;
            r.Armor = b.armor;
            return r;
        }

        private static PureBonusStats ConvertBonus(BonusStats b)
        {
            PureBonusStats r = new PureBonusStats();
            r.AttackDamageFlat = b.attackDamageFlat;
            r.AttackDamagePercentage = b.attackDamagePercentage;
            r.AbilityPowerFlat = b.abilityPowerFlat;
            r.AbilityPowerPercentage = b.abilityPowerPercentage;
            r.MaxHealthFlat = b.maxHealthFlat;
            r.MaxHealthPercentage = b.maxHealthPercentage;
            r.MaxManaFlat = b.maxManaFlat;
            r.MaxManaPercentage = b.maxManaPercentage;
            r.HealthRegenFlat = b.healthRegenFlat;
            r.HealthRegenPercentage = b.healthRegenPercentage;
            r.ManaRegenFlat = b.manaRegenFlat;
            r.ManaRegenPercentage = b.manaRegenPercentage;
            r.AttackSpeedPercentage = b.attackSpeedPercentage;
            r.CritAmpFlat = b.critAmpFlat;
            r.CritAmpPercentage = b.critAmpPercentage;
            r.CritChanceFlat = b.critChanceFlat;
            r.CritChancePercentage = b.critChancePercentage;
            r.TenacityFlat = b.tenacityFlat;
            r.TenacityPercentage = b.tenacityPercentage;
            r.AbilityHasteFlat = b.abilityHasteFlat;
            r.AbilityHastePercentage = b.abilityHastePercentage;
            r.MovementSpeedPercentage = b.movementSpeedPercentage;
            r.FireEffectAmpFlat = b.fireEffectAmpFlat;
            r.ColdEffectAmpFlat = b.coldEffectAmpFlat;
            r.LightEffectAmpFlat = b.lightEffectAmpFlat;
            r.DarkEffectAmpFlat = b.darkEffectAmpFlat;
            r.ArmorFlat = b.armorFlat;
            r.ArmorPercentage = b.armorPercentage;
            return r;
        }

        private static PureFinalStats ConvertFinal(FinalStats f)
        {
            PureFinalStats r = new PureFinalStats();
            r.AttackDamage = f.attackDamage;
            r.AbilityPower = f.abilityPower;
            r.MaxHealth = f.maxHealth;
            r.MaxHealthWithoutBonus = f.maxHealthWithoutBonus;
            r.MaxMana = f.maxMana;
            r.HealthRegen = f.healthRegen;
            r.ManaRegen = f.manaRegen;
            r.AttackSpeedMultiplier = f.attackSpeedMultiplier;
            r.CritAmp = f.critAmp;
            r.CritChance = f.critChance;
            r.Tenacity = f.tenacity;
            r.AbilityHaste = f.abilityHaste;
            r.MovementSpeedMultiplier = f.movementSpeedMultiplier;
            r.FireEffectAmp = f.fireEffectAmp;
            r.ColdEffectAmp = f.coldEffectAmp;
            r.LightEffectAmp = f.lightEffectAmp;
            r.DarkEffectAmp = f.darkEffectAmp;
            r.Armor = f.armor;
            return r;
        }
    }
}
