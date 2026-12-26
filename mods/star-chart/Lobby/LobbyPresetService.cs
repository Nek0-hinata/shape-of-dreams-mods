using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using ShapeOfDreamsStarChart.Core;

namespace ShapeOfDreamsStarChart.Lobby
{
    /// <summary>
    /// Cross-Save-safe Lobby preset capture, validation, coroutine-sequenced apply,
    /// Quick-Clear Deja Vu, and 1-click Undo rollback service.
    /// </summary>
    internal sealed class LobbyPresetService
    {
        private static readonly StarCategory[] Categories =
        {
            StarCategory.Destruction, StarCategory.Life, StarCategory.Imagination, StarCategory.Flexible
        };

        private readonly PresetStore _store;
        private bool _applyInProgress;

        public bool IsApplyInProgress
        {
            get { return _applyInProgress; }
        }

        public LobbyPresetService(PresetStore store)
        {
            _store = store;
        }

        public bool IsInLobby()
        {
            string hero;
            int slot;
            HeroLoadoutData loadout;
            string storageHero;
            return TryGetLobbyTarget(out hero, out slot, out loadout, out storageHero);
        }

        public bool TryGetLobbyTarget(out string heroKey, out int slotIndex, out HeroLoadoutData currentLoadout, out string storageHero)
        {
            heroKey = string.Empty;
            storageHero = string.Empty;
            slotIndex = -1;
            currentLoadout = null;

            GameSettingsManager mgr = NetworkedManagerBase<GameSettingsManager>.softInstance;
            DewPlayer local = DewPlayer.local;
            DewProfile profile = DewSave.profileMain;

            if (mgr == null || local == null || profile == null) return false;
            if (mgr.state != GameState.InLobby && mgr.state != GameState.InGame) return false;
            if (local.state != PlayerState.InLobby) return false;

            heroKey = local.selectedHeroType ?? string.Empty;
            if (string.IsNullOrEmpty(heroKey)) return false;
            storageHero = ReflectionHelper.ResolveStorageHero(heroKey);

            UI_Lobby_Constellations editor = FindActiveConstellationEditor();
            if (editor != null && editor.isActiveAndEnabled && editor.loadout != null)
            {
                slotIndex = editor.selectedLoadoutIndex;
                currentLoadout = editor.loadout;
            }
            else
            {
                PreferredGameSettings pref = mgr.GetLocalPreferredGameSettings();
                if (pref != null && pref.heroSelectedLoadoutIndex != null &&
                    pref.heroSelectedLoadoutIndex.TryGetValue(heroKey, out slotIndex))
                {
                }
                else
                {
                    slotIndex = 0;
                }
            }

            List<HeroLoadoutData> pages;
            if (profile.heroLoadouts == null || !profile.heroLoadouts.TryGetValue(storageHero, out pages) || pages == null)
            {
                return false;
            }
            if (slotIndex < 0 || slotIndex >= pages.Count)
            {
                slotIndex = 0;
                if (pages.Count == 0) return false;
            }
            if (currentLoadout == null) currentLoadout = pages[slotIndex];
            return currentLoadout != null;
        }

        public LobbyPresetData CaptureCurrentLobbyPreset(string name, bool includeCosmetics)
        {
            string heroKey;
            int slotIndex;
            HeroLoadoutData loadout;
            string storageHero;
            if (!TryGetLobbyTarget(out heroKey, out slotIndex, out loadout, out storageHero))
            {
                return null;
            }

            LobbyPresetData preset = new LobbyPresetData();
            preset.HeroKey = heroKey;
            preset.Name = string.IsNullOrWhiteSpace(name)
                ? (GameLocalizationBridge.Shared.GetHeroName(heroKey) + " #" + (slotIndex + 1))
                : name.Trim();

            Hero heroPrefab = DewResources.GetByShortTypeName<Hero>(heroKey, ResourceLoadSettings.Light);
            HeroSkill heroSkill = heroPrefab != null ? heroPrefab.GetComponent<HeroSkill>() : null;
            if (heroSkill != null)
            {
                preset.HasTravelerSkills = true;
                preset.SkillQKey = ResolveSkillKeyFromIndex(heroSkill, HeroSkillLocation.Q, loadout.GetSkill(HeroSkillLocation.Q));
                preset.SkillRKey = ResolveSkillKeyFromIndex(heroSkill, HeroSkillLocation.R, loadout.GetSkill(HeroSkillLocation.R));
                preset.SkillIdentityKey = ResolveSkillKeyFromIndex(heroSkill, HeroSkillLocation.Identity, loadout.GetSkill(HeroSkillLocation.Identity));
                preset.SkillMovementKey = ResolveSkillKeyFromIndex(heroSkill, HeroSkillLocation.Movement, loadout.GetSkill(HeroSkillLocation.Movement));
            }

            preset.HasConstellations = true;
            for (int c = 0; c < Categories.Length; c++)
            {
                StarCategory cat = Categories[c];
                List<LoadoutStarItem> list = loadout.GetStarList(ToGameStarType(cat));
                if (list == null) continue;
                List<string> dst = preset.GetStars(cat);
                for (int i = 0; i < list.Count; i++)
                {
                    if (!string.IsNullOrEmpty(list[i].name))
                    {
                        dst.Add(list[i].name);
                    }
                }
            }

            GameSettingsManager mgr = NetworkedManagerBase<GameSettingsManager>.softInstance;
            PreferredGameSettings pref = mgr != null ? mgr.GetLocalPreferredGameSettings() : null;

            string dejavu = DewPlayer.local != null ? (DewPlayer.local.selectedDejavuItem ?? string.Empty) : string.Empty;
            if (string.IsNullOrEmpty(dejavu) && pref != null) dejavu = pref.dejavuItem ?? string.Empty;
            preset.HasDejavu = true;
            preset.DejavuItemKey = dejavu;

            if (mgr != null && mgr.bannedGameItems != null)
            {
                preset.HasObliterationBans = true;
                for (int i = 0; i < mgr.bannedGameItems.Count; i++)
                {
                    if (!string.IsNullOrEmpty(mgr.bannedGameItems[i]))
                    {
                        preset.BannedGameItems.Add(mgr.bannedGameItems[i]);
                    }
                }
            }

            if (mgr != null && mgr.activeLucidDreams != null)
            {
                preset.HasLucidDreams = true;
                for (int i = 0; i < mgr.activeLucidDreams.Count; i++)
                {
                    if (!string.IsNullOrEmpty(mgr.activeLucidDreams[i]))
                    {
                        preset.LucidDreams.Add(mgr.activeLucidDreams[i]);
                    }
                }
            }

            if (includeCosmetics && DewSave.profileMain != null)
            {
                preset.HasCosmetics = true;
                string skin = DewPlayer.local != null ? (DewPlayer.local.selectedSkin ?? string.Empty) : string.Empty;
                if (string.IsNullOrEmpty(skin) && DewSave.profileMain.heroSelectedSkins != null)
                {
                    DewSave.profileMain.heroSelectedSkins.TryGetValue(heroKey, out skin);
                }
                preset.SkinKey = skin ?? string.Empty;

                if (DewPlayer.local != null && DewPlayer.local.selectedAccessories != null)
                {
                    for (int i = 0; i < DewPlayer.local.selectedAccessories.Count; i++)
                    {
                        if (!string.IsNullOrEmpty(DewPlayer.local.selectedAccessories[i]))
                        {
                            preset.AccessoryKeys.Add(DewPlayer.local.selectedAccessories[i]);
                        }
                    }
                }
            }

            return preset;
        }

        public ProfileCapabilitySnapshot BuildCapabilitySnapshot(string targetHeroKey)
        {
            ProfileCapabilitySnapshot cap = new ProfileCapabilitySnapshot();
            GameSettingsManager mgr = NetworkedManagerBase<GameSettingsManager>.softInstance;
            DewPlayer local = DewPlayer.local;
            DewProfile profile = DewSave.profileMain;
            DewProfileStats stats = DewSave.profileStats;

            cap.IsInLobby = mgr != null && local != null && profile != null &&
                            (mgr.state == GameState.InLobby || mgr.state == GameState.InGame) &&
                            local.state == PlayerState.InLobby;
            cap.IsGameStarting = mgr != null && mgr.state == GameState.Starting;
            cap.IsLocalReady = local != null && local.isReady;
            cap.IsServerHost = mgr != null && mgr.isServer;
            cap.AllowDejavu = mgr != null && mgr.allowDejavu;
            cap.CurrentHeroKey = local != null ? (local.selectedHeroType ?? string.Empty) : string.Empty;
            cap.Stardust = profile != null ? profile.stardust : 0;
            cap.TotalMasteryLevel = stats != null && stats.total != null ? stats.total.masteryLevel : 0;
            cap.MaxObliterationSlots = profile != null ? profile.maxObliterationSlots : 0;

            if (profile == null) return cap;

            // Heroes
            if (Dew.allHeroes != null)
            {
                for (int i = 0; i < Dew.allHeroes.Count; i++)
                {
                    Type ht = Dew.allHeroes[i];
                    if (ht == null) continue;
                    string hk = ht.Name;
                    if (!Dew.IsHeroIncludedInGame(hk)) continue;
                    cap.KnownHeroes.Add(hk);
                    DewProfile.UnlockData u;
                    if (profile.heroes != null && profile.heroes.TryGetValue(hk, out u) && u != null && u.isAvailableInGame)
                    {
                        cap.UnlockedHeroes.Add(hk);
                    }
                }
            }

            // Skills unlocked
            if (profile.skills != null)
            {
                foreach (KeyValuePair<string, DewProfile.UnlockData> kv in profile.skills)
                {
                    if (kv.Value != null && kv.Value.isAvailableInGame) cap.UnlockedSkills.Add(kv.Key);
                    if (kv.Value != null && kv.Value.status == UnlockStatus.Complete) cap.CompletedDejavuUnlocks.Add(kv.Key);
                }
            }
            if (profile.gems != null)
            {
                foreach (KeyValuePair<string, DewProfile.UnlockData> kv in profile.gems)
                {
                    if (kv.Value != null && kv.Value.status == UnlockStatus.Complete) cap.CompletedDejavuUnlocks.Add(kv.Key);
                }
            }

            // Target hero loadout skill options & unlocked star slots
            string heroToInspect = !string.IsNullOrEmpty(targetHeroKey) ? targetHeroKey : cap.CurrentHeroKey;
            Hero targetHeroPrefab = null;
            if (!string.IsNullOrEmpty(heroToInspect))
            {
                targetHeroPrefab = DewResources.GetByShortTypeName<Hero>(heroToInspect, ResourceLoadSettings.Light);
                if (targetHeroPrefab != null)
                {
                    HeroSkill hs = targetHeroPrefab.GetComponent<HeroSkill>();
                    if (hs != null)
                    {
                        Dictionary<SkillSlotLocation, List<string>> map = new Dictionary<SkillSlotLocation, List<string>>();
                        map[SkillSlotLocation.Q] = CollectLoadoutSkillKeys(hs, HeroSkillLocation.Q);
                        map[SkillSlotLocation.R] = CollectLoadoutSkillKeys(hs, HeroSkillLocation.R);
                        map[SkillSlotLocation.Identity] = CollectLoadoutSkillKeys(hs, HeroSkillLocation.Identity);
                        map[SkillSlotLocation.Movement] = CollectLoadoutSkillKeys(hs, HeroSkillLocation.Movement);
                        cap.HeroLoadoutSkills[heroToInspect] = map;
                    }

                    DewProfile.HeroStarSlotUnlockData unlocks = null;
                    if (profile.heroUnlockedStarSlots != null)
                    {
                        profile.heroUnlockedStarSlots.TryGetValue(heroToInspect, out unlocks);
                    }

                    Dictionary<StarCategory, List<int>> slotMap = new Dictionary<StarCategory, List<int>>();
                    for (int c = 0; c < Categories.Length; c++)
                    {
                        StarCategory cat = Categories[c];
                        StarType gt = ToGameStarType(cat);
                        HeroConstellationSettings cs = targetHeroPrefab.GetConstellationSettings(gt);
                        List<int> added = unlocks != null ? unlocks.Get(gt) : null;
                        slotMap[cat] = cs != null
                            ? ConstellationMath.ComputeAvailableSlotIndices(cs.defaultCount, cs.maxCount, added)
                            : new List<int>();
                    }
                    cap.HeroUnlockedStarSlots[heroToInspect] = slotMap;
                }
            }

            // Stars catalog + owned levels (from DewProfile.newStars)
            if (profile.newStars != null)
            {
                foreach (KeyValuePair<string, DewProfile.StarData> kv in profile.newStars)
                {
                    if (kv.Value != null && kv.Value.level > 0)
                    {
                        cap.OwnedStarLevels[kv.Key] = kv.Value.level;
                    }
                }
            }

            if (Dew.allStarTypes != null)
            {
                for (int i = 0; i < Dew.allStarTypes.Count; i++)
                {
                    Type st = Dew.allStarTypes[i];
                    if (st == null) continue;
                    string key = st.Name;
                    StarEffect se = DewResources.GetByShortTypeName<StarEffect>(key, ResourceLoadSettings.Light);
                    if (se == null) continue;
                    StarMetadataInfo info = new StarMetadataInfo();
                    info.StarKey = key;
                    info.RequiredHeroKey = se.heroType != null ? se.heroType.Name : string.Empty;
                    info.NativeCategory = FromGameStarType(se.type);
                    info.MaxLevel = se.maxStarLevel > 0 ? se.maxStarLevel : 1;
                    info.IsIncludedInGame = Dew.IsStarIncludedInGame(key);
                    cap.StarCatalog[key] = info;
                }
            }

            // Star incompatibility check using official StarEffect.IsIncompatibleWith
            Hero capturedHero = targetHeroPrefab;
            cap.StarIncompatibilityCheck = delegate(string starKey, string qKey, string rKey, string dKey, string mKey)
            {
                if (capturedHero == null || string.IsNullOrEmpty(starKey)) return false;
                try
                {
                    StarEffect se = DewResources.GetByShortTypeName<StarEffect>(starKey, ResourceLoadSettings.Light);
                    if (se == null) return false;
                    HeroSkill hs = capturedHero.GetComponent<HeroSkill>();
                    HeroLoadoutData probe = new HeroLoadoutData();
                    if (hs != null)
                    {
                        int qi = FindSkillIndex(hs, HeroSkillLocation.Q, qKey);
                        int ri = FindSkillIndex(hs, HeroSkillLocation.R, rKey);
                        int di = FindSkillIndex(hs, HeroSkillLocation.Identity, dKey);
                        int mi = FindSkillIndex(hs, HeroSkillLocation.Movement, mKey);
                        if (qi >= 0) probe.SetSkill(HeroSkillLocation.Q, qi);
                        if (ri >= 0) probe.SetSkill(HeroSkillLocation.R, ri);
                        if (di >= 0) probe.SetSkill(HeroSkillLocation.Identity, di);
                        if (mi >= 0) probe.SetSkill(HeroSkillLocation.Movement, mi);
                    }
                    return se.IsIncompatibleWith(capturedHero, probe);
                }
                catch
                {
                    return false;
                }
            };

            // Deja Vu & Obliteration items
            PopulateItemsForDejavuAndBans(cap, mgr, stats);

            // Lucid dreams
            if (Dew.allLucidDreams != null)
            {
                for (int i = 0; i < Dew.allLucidDreams.Count; i++)
                {
                    if (Dew.allLucidDreams[i] != null && Dew.IsLucidDreamIncludedInGame(Dew.allLucidDreams[i].Name))
                    {
                        cap.KnownLucidDreams.Add(Dew.allLucidDreams[i].Name);
                    }
                }
            }
            if (mgr != null && mgr.availableLucidDreams != null)
            {
                for (int i = 0; i < mgr.availableLucidDreams.Count; i++)
                {
                    cap.AvailableLucidDreams.Add(mgr.availableLucidDreams[i]);
                }
            }

            // Cosmetics
            if (profile.skins != null)
            {
                foreach (KeyValuePair<string, DewProfile.CosmeticsData> kv in profile.skins)
                {
                    cap.KnownSkins.Add(kv.Key);
                    if (kv.Value != null && kv.Value.isUnlocked) cap.UnlockedSkins.Add(kv.Key);
                    Skin skinPrefab = DewResources.GetByName<Skin>(kv.Key, ResourceLoadSettings.Light);
                    if (skinPrefab != null && !string.IsNullOrEmpty(heroToInspect) && !skinPrefab.IsValidFor(heroToInspect))
                    {
                        cap.SkinHeroOwner[kv.Key] = "__other__";
                    }
                }
            }
            if (profile.accessories != null)
            {
                foreach (KeyValuePair<string, DewProfile.CosmeticsData> kv in profile.accessories)
                {
                    cap.KnownAccessories.Add(kv.Key);
                    if (kv.Value != null && kv.Value.isUnlocked) cap.UnlockedAccessories.Add(kv.Key);
                    Accessory accPrefab = DewResources.GetByName<Accessory>(kv.Key, ResourceLoadSettings.Light);
                    if (accPrefab != null)
                    {
                        cap.AccessoryTypeSlots[kv.Key] = (int)accPrefab.type;
                    }
                }
            }

            return cap;
        }

        public ImportPreviewPlan BuildImportPreview(LobbyPresetData preset, ImportSectionSelection selection)
        {
            string heroKey = preset != null ? preset.HeroKey : string.Empty;
            ProfileCapabilitySnapshot cap = BuildCapabilitySnapshot(heroKey);
            return ImportValidator.BuildPlan(preset, cap, selection);
        }

        public void BeginApplyPlan(MonoBehaviour coroutineHost, ImportPreviewPlan plan, bool unreadyIfNeeded, Action<bool, string> onComplete)
        {
            if (coroutineHost == null || plan == null)
            {
                if (onComplete != null) onComplete(false, Loc.T("无法应用配装：内部状态未就绪。", "Cannot apply preset: state unavailable."));
                return;
            }
            if (_applyInProgress)
            {
                if (onComplete != null) onComplete(false, Loc.T("正在应用上一个配装，请稍候。", "Another preset apply is already in progress."));
                return;
            }
            if (!plan.CanApply && !(plan.RequiresUnready && unreadyIfNeeded && plan.FatalCount == 1))
            {
                if (onComplete != null) onComplete(false, Loc.T("存在阻断项，无法应用该配装。", "Preset blocked by fatal validation errors."));
                return;
            }

            coroutineHost.StartCoroutine(ApplyRoutine(plan, unreadyIfNeeded, onComplete));
        }

        public bool QuickClearDejavu(out string message)
        {
            GameSettingsManager mgr = NetworkedManagerBase<GameSettingsManager>.softInstance;
            DewPlayer local = DewPlayer.local;
            if (mgr == null || local == null || local.state != PlayerState.InLobby || mgr.state == GameState.Starting)
            {
                message = Loc.T("仅可在大厅准备阶段清空既视感。", "Deja Vu can only be cleared in Lobby.");
                return false;
            }
            if (local.isReady)
            {
                message = Loc.T("请先取消准备再清空既视感。", "Unready first before clearing Deja Vu.");
                return false;
            }

            PreferredGameSettings pref = mgr.GetLocalPreferredGameSettings();
            if (pref != null) pref.dejavuItem = null;
            mgr.localPlayerDejavuCost = 0;
            local.CmdSetDejavuItem(null);
            DewSave.SaveProfileMain();
            message = Loc.T("已一键清空既视感。", "Cleared Deja Vu.");
            return true;
        }

        public void BeginUndoLastApply(MonoBehaviour coroutineHost, Action<bool, string> onComplete)
        {
            if (coroutineHost == null)
            {
                if (onComplete != null) onComplete(false, Loc.T("撤销不可用。", "Undo unavailable."));
                return;
            }
            UndoLobbySnapshot snap = _store.PeekUndoSnapshot();
            if (snap == null)
            {
                if (onComplete != null) onComplete(false, Loc.T("没有可撤销的配装更改。", "No recent preset apply to undo."));
                return;
            }
            if (_applyInProgress)
            {
                if (onComplete != null) onComplete(false, Loc.T("正在应用配装，请稍候。", "Preset apply in progress."));
                return;
            }
            coroutineHost.StartCoroutine(UndoRoutine(snap, onComplete));
        }

        private IEnumerator ApplyRoutine(ImportPreviewPlan plan, bool unreadyIfNeeded, Action<bool, string> onComplete)
        {
            _applyInProgress = true;
            try
            {
                DewPlayer local = DewPlayer.local;
                GameSettingsManager mgr = NetworkedManagerBase<GameSettingsManager>.softInstance;
                DewProfile profile = DewSave.profileMain;
                if (local == null || mgr == null || profile == null)
                {
                    Notify(onComplete, false, Loc.T("大厅状态已失效。", "Lobby state lost."));
                    yield break;
                }

                // 0. Capture 1-click Undo snapshot BEFORE mutating anything
                UndoLobbySnapshot undo = CaptureUndoSnapshot();
                if (undo != null) _store.StoreUndoSnapshot(undo);

                // 1. Optional unready
                if (local.isReady)
                {
                    if (!unreadyIfNeeded)
                    {
                        Notify(onComplete, false, Loc.T("请先取消准备。", "Please unready first."));
                        yield break;
                    }
                    local.CmdSetIsReady(false);
                    yield return null;
                }

                // 2. Hero switch with bounded 2.0s wait
                if (!string.IsNullOrEmpty(plan.TargetHeroKey) &&
                    !string.Equals(local.selectedHeroType, plan.TargetHeroKey, StringComparison.Ordinal))
                {
                    local.CmdSetHeroType(plan.TargetHeroKey);
                    float deadline = Time.unscaledTime + 2.0f;
                    while (Time.unscaledTime < deadline &&
                           DewPlayer.local != null &&
                           !string.Equals(DewPlayer.local.selectedHeroType, plan.TargetHeroKey, StringComparison.Ordinal))
                    {
                        yield return null;
                    }
                    if (DewPlayer.local == null ||
                        !string.Equals(DewPlayer.local.selectedHeroType, plan.TargetHeroKey, StringComparison.Ordinal))
                    {
                        Notify(onComplete, false, Loc.T("切换旅行者超时，未覆盖任何栏位。", "Hero switch timed out; no loadout modified."));
                        yield break;
                    }
                    // Allow one extra frame for lobby UI to bind the switched hero
                    yield return null;
                }

                // 3. Re-acquire active vanilla slot (NEVER alter HeroLoadoutCount == 5!)
                string activeHero;
                int slotIndex;
                HeroLoadoutData currentLoadout;
                string storageHero;
                if (!TryGetLobbyTarget(out activeHero, out slotIndex, out currentLoadout, out storageHero) ||
                    !string.Equals(activeHero, plan.TargetHeroKey, StringComparison.Ordinal))
                {
                    Notify(onComplete, false, Loc.T("目标旅行者或配装栏位已变更。", "Target Traveler or loadout slot changed."));
                    yield break;
                }

                // If preset switched heroes, also snapshot target hero's pre-overwrite slot for lossless cross-hero Undo
                if (undo != null && !string.Equals(undo.HeroKey, activeHero, StringComparison.Ordinal))
                {
                    undo.OverwrittenTargetHeroSlot = CaptureHeroSlotSnapshot(activeHero, slotIndex, currentLoadout, profile);
                    _store.StoreUndoSnapshot(undo);
                }

                Hero heroPrefab = DewResources.GetByShortTypeName<Hero>(activeHero, ResourceLoadSettings.Light);
                HeroLoadoutData draft = DeepCopyLoadout(currentLoadout);

                if (plan.ResolvedSkillQIndex >= 0) draft.SetSkill(HeroSkillLocation.Q, plan.ResolvedSkillQIndex);
                if (plan.ResolvedSkillRIndex >= 0) draft.SetSkill(HeroSkillLocation.R, plan.ResolvedSkillRIndex);
                if (plan.ResolvedSkillIdentityIndex >= 0) draft.SetSkill(HeroSkillLocation.Identity, plan.ResolvedSkillIdentityIndex);
                if (plan.ResolvedSkillMovementIndex >= 0) draft.SetSkill(HeroSkillLocation.Movement, plan.ResolvedSkillMovementIndex);

                if (plan.WillUpdateConstellations && heroPrefab != null)
                {
                    for (int c = 0; c < Categories.Length; c++)
                    {
                        StarCategory cat = Categories[c];
                        StarType gt = ToGameStarType(cat);
                        HeroConstellationSettings cs = heroPrefab.GetConstellationSettings(gt);
                        int maxCount = cs != null ? cs.maxCount : 0;
                        List<LoadoutStarItem> list = draft.GetStarList(gt);
                        if (list == null) continue;
                        list.Clear();
                        for (int k = 0; k < maxCount; k++) list.Add(default(LoadoutStarItem));

                        List<KeyValuePair<int, StarEntry>> placements = plan.ResolvedStars[cat];
                        for (int p = 0; p < placements.Count; p++)
                        {
                            int idx = placements[p].Key;
                            StarEntry st = placements[p].Value;
                            if (idx >= 0 && idx < list.Count && st != null && !string.IsNullOrEmpty(st.StarKey))
                            {
                                LoadoutStarItem item = new LoadoutStarItem();
                                item.name = st.StarKey;
                                item.level = st.Level;
                                list[idx] = item;
                            }
                        }
                    }
                }

                // Official Cross-Save validation chain!
                draft.PopulateLevelsByLocalSaveData();
                StripIncompatibleStars(heroPrefab, draft);
                DewProfile.HeroStarSlotUnlockData slotUnlocks = null;
                if (profile.heroUnlockedStarSlots != null)
                {
                    profile.heroUnlockedStarSlots.TryGetValue(activeHero, out slotUnlocks);
                }
                draft.Validate_Imp(activeHero, true, true, slotUnlocks);

                if (!draft.IsValidFor(activeHero))
                {
                    Notify(onComplete, false, Loc.T("官方校验未通过，已中止写入以保护存档。", "Native loadout validation failed; aborted to protect profile."));
                    yield break;
                }

                List<HeroLoadoutData> pages = profile.heroLoadouts[storageHero];
                if (pages == null || slotIndex < 0 || slotIndex >= pages.Count)
                {
                    Notify(onComplete, false, Loc.T("配装栏位索引无效。", "Invalid vanilla loadout slot index."));
                    yield break;
                }

                // Commit strictly inside existing 0..4 slot!
                pages[slotIndex] = DeepCopyLoadout(draft);
                PreferredGameSettings pref = mgr.GetLocalPreferredGameSettings();
                if (pref != null && pref.heroSelectedLoadoutIndex != null)
                {
                    pref.heroSelectedLoadoutIndex[activeHero] = slotIndex;
                }
                local.CmdSetHeroLoadoutData(draft);

                // 4. Deja Vu
                if (plan.WillUpdateDejavu)
                {
                    string dj = string.IsNullOrEmpty(plan.ResolvedDejavuKey) ? null : plan.ResolvedDejavuKey;
                    mgr.localPlayerDejavuCost = dj == null ? 0 : plan.ResolvedDejavuCost;
                    if (pref != null) pref.dejavuItem = dj;
                    local.CmdSetDejavuItem(dj);
                }

                // 5. Optional Cosmetics
                if (plan.WillUpdateSkin && !string.IsNullOrEmpty(plan.ResolvedSkinKey))
                {
                    if (profile.heroSelectedSkins != null) profile.heroSelectedSkins[activeHero] = plan.ResolvedSkinKey;
                    local.CmdSetSkin(plan.ResolvedSkinKey);
                }
                if (plan.WillUpdateAccessories)
                {
                    List<string> accCopy = new List<string>(plan.ResolvedAccessories);
                    if (profile.heroEquippedAccs != null) profile.heroEquippedAccs[activeHero] = accCopy;
                    local.CmdSetAccessories(accCopy);
                }

                // 6. Host-Only Room Settings (strictly behind isServer!)
                if (mgr.isServer)
                {
                    if (plan.WillUpdateLucidDreams)
                    {
                        mgr.ClearLucidDreams();
                        if (pref != null)
                        {
                            if (pref.lucidDreams == null) pref.lucidDreams = new List<string>();
                            pref.lucidDreams.Clear();
                        }
                        for (int i = 0; i < plan.ResolvedLucidDreams.Count; i++)
                        {
                            string ld = plan.ResolvedLucidDreams[i];
                            mgr.AddLucidDream(ld);
                            if (pref != null) pref.lucidDreams.Add(ld);
                        }
                    }

                    if (plan.WillUpdateBans && mgr.bannedGameItems != null)
                    {
                        mgr.bannedGameItems.Clear();
                        for (int i = 0; i < plan.ResolvedBannedItems.Count; i++)
                        {
                            mgr.bannedGameItems.Add(plan.ResolvedBannedItems[i]);
                        }
                        mgr.ValidateBannedItems(false);
                        if (pref != null)
                        {
                            if (pref.bannedGameItems == null) pref.bannedGameItems = new List<string>();
                            pref.bannedGameItems.Clear();
                            for (int i = 0; i < mgr.bannedGameItems.Count; i++)
                            {
                                pref.bannedGameItems.Add(mgr.bannedGameItems[i]);
                            }
                        }
                    }
                }

                DewSave.SaveProfileMain();

                // Refresh open native Constellation editor visually
                UI_Lobby_Constellations editor = FindActiveConstellationEditor();
                if (editor != null && editor.isActiveAndEnabled)
                {
                    object unused;
                    ReflectionHelper.TryInvoke(editor, "LoadLoadout", new object[] { slotIndex }, out unused);
                }

                string msg = plan.SkippedCount > 0
                    ? string.Format(
                        Loc.T("已部分应用配装（生效 {0} 项，跳过 {1} 项）。", "Preset partially applied ({0} applied, {1} skipped)."),
                        plan.ReadyCount + plan.DowngradedCount,
                        plan.SkippedCount)
                    : string.Format(
                        Loc.T("已完整应用配装到栏位 {0}。", "Preset applied cleanly to slot {0}."),
                        SlotLetter(slotIndex));
                Notify(onComplete, true, msg);
            }
            finally
            {
                _applyInProgress = false;
            }
        }

        private IEnumerator UndoRoutine(UndoLobbySnapshot snap, Action<bool, string> onComplete)
        {
            _applyInProgress = true;
            try
            {
                DewPlayer local = DewPlayer.local;
                GameSettingsManager mgr = NetworkedManagerBase<GameSettingsManager>.softInstance;
                DewProfile profile = DewSave.profileMain;
                if (local == null || mgr == null || profile == null || local.state != PlayerState.InLobby || mgr.state == GameState.Starting)
                {
                    Notify(onComplete, false, Loc.T("当前不在大厅，无法撤销。", "Cannot undo outside Lobby."));
                    yield break;
                }
                if (local.isReady)
                {
                    local.CmdSetIsReady(false);
                    yield return null;
                }

                // First: if the applied preset switched heroes and overwrote Hero B's vanilla slot, restore Hero B cleanly!
                if (snap.OverwrittenTargetHeroSlot != null && !string.IsNullOrEmpty(snap.OverwrittenTargetHeroSlot.HeroKey))
                {
                    RestoreHeroSlotInProfile(snap.OverwrittenTargetHeroSlot, profile, local);
                }

                // Switch back to original Hero A with strict 2.0s timeout abort
                if (!string.IsNullOrEmpty(snap.HeroKey) &&
                    !string.Equals(local.selectedHeroType, snap.HeroKey, StringComparison.Ordinal))
                {
                    local.CmdSetHeroType(snap.HeroKey);
                    float deadline = Time.unscaledTime + 2.0f;
                    while (Time.unscaledTime < deadline &&
                           DewPlayer.local != null &&
                           !string.Equals(DewPlayer.local.selectedHeroType, snap.HeroKey, StringComparison.Ordinal))
                    {
                        yield return null;
                    }
                    if (DewPlayer.local == null ||
                        !string.Equals(DewPlayer.local.selectedHeroType, snap.HeroKey, StringComparison.Ordinal))
                    {
                        DewSave.SaveProfileMain();
                        Notify(onComplete, false, Loc.T("切换旅行者超时，撤销已中止以保护存档。", "Hero switch timed out; undo aborted to protect profile."));
                        yield break;
                    }
                    yield return null;
                }

                string storageHero = ReflectionHelper.ResolveStorageHero(snap.HeroKey);
                List<HeroLoadoutData> pages;
                if (profile.heroLoadouts != null &&
                    profile.heroLoadouts.TryGetValue(storageHero, out pages) &&
                    pages != null && snap.VanillaSlotIndex >= 0 && snap.VanillaSlotIndex < pages.Count)
                {
                    HeroLoadoutData restored = BuildValidatedUndoLoadout(
                        snap.HeroKey,
                        snap.SkillQIndex,
                        snap.SkillRIndex,
                        snap.SkillIdentityIndex,
                        snap.SkillMovementIndex,
                        snap.StarsDestruction,
                        snap.StarsLife,
                        snap.StarsImagination,
                        snap.StarsFlexible,
                        profile);

                    if (restored == null || !restored.IsValidFor(snap.HeroKey))
                    {
                        Notify(onComplete, false, Loc.T("官方校验未通过，已中止写入以保护存档。", "Native loadout validation failed; aborted to protect profile."));
                        yield break;
                    }

                    pages[snap.VanillaSlotIndex] = DeepCopyLoadout(restored);
                    PreferredGameSettings pref = mgr.GetLocalPreferredGameSettings();
                    if (pref != null && pref.heroSelectedLoadoutIndex != null)
                    {
                        pref.heroSelectedLoadoutIndex[snap.HeroKey] = snap.VanillaSlotIndex;
                    }
                    local.CmdSetHeroLoadoutData(restored);

                    string dj = string.IsNullOrEmpty(snap.DejavuItemKey) ? null : snap.DejavuItemKey;
                    mgr.localPlayerDejavuCost = dj == null ? 0 : snap.LocalDejavuCost;
                    if (pref != null) pref.dejavuItem = dj;
                    local.CmdSetDejavuItem(dj);

                    if (!string.IsNullOrEmpty(snap.SkinKey))
                    {
                        if (profile.heroSelectedSkins != null) profile.heroSelectedSkins[snap.HeroKey] = snap.SkinKey;
                        local.CmdSetSkin(snap.SkinKey);
                    }
                    if (snap.AccessoryKeys != null)
                    {
                        List<string> accs = new List<string>(snap.AccessoryKeys);
                        if (profile.heroEquippedAccs != null) profile.heroEquippedAccs[snap.HeroKey] = accs;
                        local.CmdSetAccessories(accs);
                    }

                    if (snap.CapturedHostSettings && mgr.isServer)
                    {
                        mgr.ClearLucidDreams();
                        if (pref != null && pref.lucidDreams != null) pref.lucidDreams.Clear();
                        for (int i = 0; i < snap.LucidDreams.Count; i++)
                        {
                            mgr.AddLucidDream(snap.LucidDreams[i]);
                            if (pref != null && pref.lucidDreams != null) pref.lucidDreams.Add(snap.LucidDreams[i]);
                        }
                        if (mgr.bannedGameItems != null)
                        {
                            mgr.bannedGameItems.Clear();
                            for (int i = 0; i < snap.BannedGameItems.Count; i++)
                            {
                                mgr.bannedGameItems.Add(snap.BannedGameItems[i]);
                            }
                            mgr.ValidateBannedItems(false);
                            if (pref != null && pref.bannedGameItems != null)
                            {
                                pref.bannedGameItems.Clear();
                                for (int i = 0; i < mgr.bannedGameItems.Count; i++) pref.bannedGameItems.Add(mgr.bannedGameItems[i]);
                            }
                        }
                    }

                    DewSave.SaveProfileMain();
                    UI_Lobby_Constellations editor = FindActiveConstellationEditor();
                    if (editor != null && editor.isActiveAndEnabled)
                    {
                        object unused;
                        ReflectionHelper.TryInvoke(editor, "LoadLoadout", new object[] { snap.VanillaSlotIndex }, out unused);
                    }

                    _store.PopUndoSnapshot();
                    Notify(onComplete, true, Loc.T("已撤销上次配装应用并恢复原配置。", "Reverted last preset apply."));
                    yield break;
                }

                Notify(onComplete, false, Loc.T("无法找到原配装栏位。", "Could not locate prior loadout slot."));
            }
            finally
            {
                _applyInProgress = false;
            }
        }

        private UndoLobbySnapshot CaptureUndoSnapshot()
        {
            string heroKey;
            int slotIndex;
            HeroLoadoutData loadout;
            string storageHero;
            if (!TryGetLobbyTarget(out heroKey, out slotIndex, out loadout, out storageHero)) return null;

            UndoLobbySnapshot snap = new UndoLobbySnapshot();
            snap.HeroKey = heroKey;
            snap.VanillaSlotIndex = slotIndex;
            snap.SkillQIndex = loadout.GetSkill(HeroSkillLocation.Q);
            snap.SkillRIndex = loadout.GetSkill(HeroSkillLocation.R);
            snap.SkillIdentityIndex = loadout.GetSkill(HeroSkillLocation.Identity);
            snap.SkillMovementIndex = loadout.GetSkill(HeroSkillLocation.Movement);
            CopyLoadoutStars(loadout.GetStarList(StarType.Destruction), snap.StarsDestruction);
            CopyLoadoutStars(loadout.GetStarList(StarType.Life), snap.StarsLife);
            CopyLoadoutStars(loadout.GetStarList(StarType.Imagination), snap.StarsImagination);
            CopyLoadoutStars(loadout.GetStarList(StarType.Flexible), snap.StarsFlexible);

            DewPlayer local = DewPlayer.local;
            GameSettingsManager mgr = NetworkedManagerBase<GameSettingsManager>.softInstance;
            if (local != null)
            {
                snap.DejavuItemKey = local.selectedDejavuItem ?? string.Empty;
                snap.SkinKey = local.selectedSkin ?? string.Empty;
                if (local.selectedAccessories != null)
                {
                    for (int i = 0; i < local.selectedAccessories.Count; i++)
                    {
                        snap.AccessoryKeys.Add(local.selectedAccessories[i]);
                    }
                }
            }
            if (mgr != null)
            {
                snap.LocalDejavuCost = mgr.localPlayerDejavuCost;
            }
            if (mgr != null && mgr.isServer)
            {
                snap.CapturedHostSettings = true;
                if (mgr.activeLucidDreams != null)
                {
                    for (int i = 0; i < mgr.activeLucidDreams.Count; i++) snap.LucidDreams.Add(mgr.activeLucidDreams[i]);
                }
                if (mgr.bannedGameItems != null)
                {
                    for (int i = 0; i < mgr.bannedGameItems.Count; i++) snap.BannedGameItems.Add(mgr.bannedGameItems[i]);
                }
            }
            return snap;
        }

        private static UndoHeroSlotSnapshot CaptureHeroSlotSnapshot(string heroKey, int slotIndex, HeroLoadoutData loadout, DewProfile profile)
        {
            if (string.IsNullOrEmpty(heroKey) || loadout == null) return null;
            UndoHeroSlotSnapshot s = new UndoHeroSlotSnapshot();
            s.HeroKey = heroKey;
            s.VanillaSlotIndex = slotIndex;
            s.SkillQIndex = loadout.GetSkill(HeroSkillLocation.Q);
            s.SkillRIndex = loadout.GetSkill(HeroSkillLocation.R);
            s.SkillIdentityIndex = loadout.GetSkill(HeroSkillLocation.Identity);
            s.SkillMovementIndex = loadout.GetSkill(HeroSkillLocation.Movement);
            CopyLoadoutStars(loadout.GetStarList(StarType.Destruction), s.StarsDestruction);
            CopyLoadoutStars(loadout.GetStarList(StarType.Life), s.StarsLife);
            CopyLoadoutStars(loadout.GetStarList(StarType.Imagination), s.StarsImagination);
            CopyLoadoutStars(loadout.GetStarList(StarType.Flexible), s.StarsFlexible);
            if (profile != null)
            {
                string skin;
                if (profile.heroSelectedSkins != null && profile.heroSelectedSkins.TryGetValue(heroKey, out skin))
                {
                    s.SkinKey = skin ?? string.Empty;
                }
                List<string> accs;
                if (profile.heroEquippedAccs != null && profile.heroEquippedAccs.TryGetValue(heroKey, out accs) && accs != null)
                {
                    s.AccessoryKeys = new List<string>(accs);
                }
            }
            return s;
        }

        private static void RestoreHeroSlotInProfile(UndoHeroSlotSnapshot over, DewProfile profile, DewPlayer local)
        {
            if (over == null || profile == null || string.IsNullOrEmpty(over.HeroKey)) return;
            string storage = ReflectionHelper.ResolveStorageHero(over.HeroKey);
            List<HeroLoadoutData> pages;
            if (profile.heroLoadouts != null &&
                profile.heroLoadouts.TryGetValue(storage, out pages) &&
                pages != null && over.VanillaSlotIndex >= 0 && over.VanillaSlotIndex < pages.Count)
            {
                HeroLoadoutData restored = BuildValidatedUndoLoadout(
                    over.HeroKey,
                    over.SkillQIndex,
                    over.SkillRIndex,
                    over.SkillIdentityIndex,
                    over.SkillMovementIndex,
                    over.StarsDestruction,
                    over.StarsLife,
                    over.StarsImagination,
                    over.StarsFlexible,
                    profile);
                if (restored != null && restored.IsValidFor(over.HeroKey))
                {
                    pages[over.VanillaSlotIndex] = DeepCopyLoadout(restored);
                    if (local != null && string.Equals(local.selectedHeroType, over.HeroKey, StringComparison.Ordinal))
                    {
                        local.CmdSetHeroLoadoutData(restored);
                    }
                }
            }
            if (!string.IsNullOrEmpty(over.SkinKey) && profile.heroSelectedSkins != null)
            {
                profile.heroSelectedSkins[over.HeroKey] = over.SkinKey;
            }
            if (over.AccessoryKeys != null && profile.heroEquippedAccs != null)
            {
                profile.heroEquippedAccs[over.HeroKey] = new List<string>(over.AccessoryKeys);
            }
        }

        private static HeroLoadoutData BuildValidatedUndoLoadout(
            string heroKey,
            int skillQ,
            int skillR,
            int skillIdentity,
            int skillMovement,
            List<StarEntry> dStars,
            List<StarEntry> lStars,
            List<StarEntry> iStars,
            List<StarEntry> fStars,
            DewProfile profile)
        {
            HeroLoadoutData restored = new HeroLoadoutData();
            restored.SetSkill(HeroSkillLocation.Q, skillQ);
            restored.SetSkill(HeroSkillLocation.R, skillR);
            restored.SetSkill(HeroSkillLocation.Identity, skillIdentity);
            restored.SetSkill(HeroSkillLocation.Movement, skillMovement);
            RestoreStarList(restored.GetStarList(StarType.Destruction), dStars);
            RestoreStarList(restored.GetStarList(StarType.Life), lStars);
            RestoreStarList(restored.GetStarList(StarType.Imagination), iStars);
            RestoreStarList(restored.GetStarList(StarType.Flexible), fStars);
            restored.PopulateLevelsByLocalSaveData();
            DewProfile.HeroStarSlotUnlockData slotUnlocks = null;
            if (profile != null && profile.heroUnlockedStarSlots != null)
            {
                profile.heroUnlockedStarSlots.TryGetValue(heroKey, out slotUnlocks);
            }
            restored.Validate_Imp(heroKey, true, true, slotUnlocks);
            return restored;
        }

        private static void PopulateItemsForDejavuAndBans(ProfileCapabilitySnapshot cap, GameSettingsManager mgr, DewProfileStats stats)
        {
            if (mgr != null && mgr.bannedGameItems != null)
            {
                for (int i = 0; i < mgr.bannedGameItems.Count; i++) cap.CurrentBannedItems.Add(mgr.bannedGameItems[i]);
            }

            try
            {
                foreach (Gem g in DewResources.FindAllByType<Gem>(ResourceLoadSettings.Light))
                {
                    if (g == null || g.excludeFromPool) continue;
                    string key = g.GetType().Name;
                    if (!Dew.IsGemIncludedInGame(key)) continue;
                    cap.ValidDejavuItems.Add(key);
                    cap.BannableItems.Add(key);
                    DewProfileStats.ItemData st;
                    if (stats != null && stats.TryGetItemData(g.GetType(), out st) && st != null && st.wins > 0)
                    {
                        cap.DejavuWinItems.Add(key);
                    }
                    cap.DejavuCosts[key] = Dew.IsDejavuFree(key) ? 0 : Dew.GetDejavuCost(g);
                }
            }
            catch
            {
            }

            try
            {
                foreach (SkillTrigger sk in DewResources.FindAllByType<SkillTrigger>(ResourceLoadSettings.Light))
                {
                    if (sk == null || sk.excludeFromPool) continue;
                    string key = sk.GetType().Name;
                    if (!Dew.IsSkillIncludedInGame(key)) continue;
                    if (sk.rarity == Rarity.Character || sk.rarity == Rarity.Identity) continue;
                    cap.ValidDejavuItems.Add(key);
                    cap.BannableItems.Add(key);
                    DewProfileStats.ItemData st;
                    if (stats != null && stats.TryGetItemData(sk.GetType(), out st) && st != null && st.wins > 0)
                    {
                        cap.DejavuWinItems.Add(key);
                    }
                    cap.DejavuCosts[key] = Dew.IsDejavuFree(key) ? 0 : Dew.GetDejavuCost(sk);
                }
            }
            catch
            {
            }
        }

        private static void StripIncompatibleStars(Hero heroPrefab, HeroLoadoutData draft)
        {
            if (heroPrefab == null || draft == null) return;
            for (int c = 0; c < Categories.Length; c++)
            {
                List<LoadoutStarItem> list = draft.GetStarList(ToGameStarType(Categories[c]));
                if (list == null) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    if (string.IsNullOrEmpty(list[i].name)) continue;
                    StarEffect se = DewResources.GetByShortTypeName<StarEffect>(list[i].name, ResourceLoadSettings.Light);
                    if (se != null && se.IsIncompatibleWith(heroPrefab, draft))
                    {
                        list[i] = default(LoadoutStarItem);
                    }
                }
            }
        }

        private static HeroLoadoutData DeepCopyLoadout(HeroLoadoutData src)
        {
            HeroLoadoutData copy = new HeroLoadoutData();
            if (src == null) return copy;
            copy.skillQ = src.skillQ;
            copy.skillR = src.skillR;
            copy.skillTrait = src.skillTrait;
            copy.skillMovement = src.skillMovement;
            copy.cDestruction = src.cDestruction != null ? new List<LoadoutStarItem>(src.cDestruction) : new List<LoadoutStarItem>();
            copy.cLife = src.cLife != null ? new List<LoadoutStarItem>(src.cLife) : new List<LoadoutStarItem>();
            copy.cImagination = src.cImagination != null ? new List<LoadoutStarItem>(src.cImagination) : new List<LoadoutStarItem>();
            copy.cFlexible = src.cFlexible != null ? new List<LoadoutStarItem>(src.cFlexible) : new List<LoadoutStarItem>();
            return copy;
        }

        private static void CopyLoadoutStars(List<LoadoutStarItem> src, List<StarEntry> dst)
        {
            if (src == null || dst == null) return;
            for (int i = 0; i < src.Count; i++)
            {
                dst.Add(new StarEntry(src[i].name ?? string.Empty, src[i].level));
            }
        }

        private static void RestoreStarList(List<LoadoutStarItem> dst, List<StarEntry> src)
        {
            if (dst == null || src == null) return;
            dst.Clear();
            for (int i = 0; i < src.Count; i++)
            {
                LoadoutStarItem item = new LoadoutStarItem();
                item.name = src[i] != null ? src[i].StarKey : string.Empty;
                item.level = src[i] != null ? src[i].Level : 0;
                dst.Add(item);
            }
        }

        private static List<string> CollectLoadoutSkillKeys(HeroSkill hs, HeroSkillLocation loc)
        {
            List<string> keys = new List<string>();
            SkillTrigger[] arr = hs.GetLoadoutSkills(loc);
            if (arr == null) return keys;
            for (int i = 0; i < arr.Length; i++)
            {
                keys.Add(arr[i] != null ? arr[i].GetType().Name : string.Empty);
            }
            return keys;
        }

        private static string ResolveSkillKeyFromIndex(HeroSkill hs, HeroSkillLocation loc, int idx)
        {
            SkillTrigger[] arr = hs.GetLoadoutSkills(loc);
            if (arr == null || idx < 0 || idx >= arr.Length || arr[idx] == null) return string.Empty;
            return arr[idx].GetType().Name;
        }

        private static int FindSkillIndex(HeroSkill hs, HeroSkillLocation loc, string key)
        {
            if (hs == null || string.IsNullOrEmpty(key)) return -1;
            SkillTrigger[] arr = hs.GetLoadoutSkills(loc);
            if (arr == null) return -1;
            for (int i = 0; i < arr.Length; i++)
            {
                if (arr[i] != null && string.Equals(arr[i].GetType().Name, key, StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        private static UI_Lobby_Constellations FindActiveConstellationEditor()
        {
            try
            {
                object inst = ReflectionHelper.ReadStaticMember(typeof(UI_Lobby_Constellations), "softInstance");
                UI_Lobby_Constellations typed = inst as UI_Lobby_Constellations;
                if (typed != null) return typed;
                return UnityEngine.Object.FindObjectOfType<UI_Lobby_Constellations>();
            }
            catch
            {
                return null;
            }
        }

        public static StarType ToGameStarType(StarCategory cat)
        {
            return (StarType)(int)cat;
        }

        public static StarCategory FromGameStarType(StarType gt)
        {
            return (StarCategory)(int)gt;
        }

        public static string SlotLetter(int idx)
        {
            if (idx >= 0 && idx < 5) return ((char)('A' + idx)).ToString();
            return (idx + 1).ToString();
        }

        private static void Notify(Action<bool, string> cb, bool ok, string message)
        {
            if (cb != null)
            {
                try { cb(ok, message); } catch { }
            }
        }
    }
}
