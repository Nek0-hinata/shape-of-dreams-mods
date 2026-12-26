using System;
using System.Collections.Generic;
using UnityEngine;
using ShapeOfDreamsStarChart.Core;
using ShapeOfDreamsStarChart.Lobby;

namespace ShapeOfDreamsStarChart.Run
{
    internal sealed class CompendiumProgressSummary
    {
        public int SkillsDiscovered;
        public int SkillsTotal;
        public int GemsDiscovered;
        public int GemsTotal;
        public int ArtifactsDiscovered;
        public int ArtifactsTotal;
        public int LucidDreamsUnlocked;
        public int LucidDreamsTotal;
    }

    internal sealed class LiveToastItem
    {
        public string Title;
        public string Subtitle;
        public float ExpiresAtUnscaled;
        public bool IsCompletion;
    }

    /// <summary>
    /// 1 Hz lightweight client-only monitor for Achievements, Daily/Special Reveries,
    /// Compendium discoveries, and verified v1.4.2 Secret Boss / Traveler unlock prerequisites.
    /// Zero fog-of-war peeking; reads only local profile and client-synced state.
    /// </summary>
    internal sealed class SecretAndUnlockTracker
    {
        private readonly UnlockChecklistModel _model = new UnlockChecklistModel();
        private readonly Func<ModConfig> _configProvider;
        private readonly List<TrackedGoalState> _allGoals = new List<TrackedGoalState>();
        private readonly List<TrackedGoalState> _pinnedGoals = new List<TrackedGoalState>();
        private readonly List<LiveToastItem> _toasts = new List<LiveToastItem>();

        private float _nextPollAt;
        private bool _polarisNodeCached;
        private float _nextPolarisCheckAt;
        private int _version;

        public CompendiumProgressSummary Compendium { get; private set; }
        public ChecklistEvaluation ActiveChecklistEval { get; private set; }
        public PlannedBuild ActivePlannedBuild { get; private set; }
        public string ActiveChecklistTitle { get; private set; }

        public int Version { get { return _version; } }
        public IList<TrackedGoalState> AllGoals { get { return _allGoals; } }
        public IList<TrackedGoalState> PinnedGoals { get { return _pinnedGoals; } }
        public IList<LiveToastItem> ActiveToasts { get { return _toasts; } }

        public SecretAndUnlockTracker(Func<ModConfig> configProvider)
        {
            _configProvider = configProvider;
            Compendium = new CompendiumProgressSummary();
            ActiveChecklistEval = new ChecklistEvaluation();
            ActiveChecklistTitle = string.Empty;
        }

        public void SetActiveChecklist(PlannedBuild planned, string title)
        {
            ActivePlannedBuild = planned != null ? planned.Clone() : null;
            ActiveChecklistTitle = title ?? string.Empty;
            RefreshChecklistNow();
            _version++;
        }

        public void ClearActiveChecklist()
        {
            ActivePlannedBuild = null;
            ActiveChecklistTitle = string.Empty;
            ActiveChecklistEval = new ChecklistEvaluation();
            _version++;
        }

        public void LoadPersistedChecklist(string encodedCode)
        {
            if (string.IsNullOrEmpty(encodedCode))
            {
                ClearActiveChecklist();
                return;
            }
            BuildCodeDecodeResult dec = BuildCodeCodec.Decode(encodedCode);
            if (!dec.IsOk) return;
            if (dec.Kind == BuildCodeKind.Lobby && dec.LobbyPreset != null && dec.LobbyPreset.Planned != null && !dec.LobbyPreset.Planned.IsEmpty)
            {
                SetActiveChecklist(dec.LobbyPreset.Planned, dec.LobbyPreset.Name);
            }
            else if (dec.Kind == BuildCodeKind.Run && dec.RunSnapshot != null)
            {
                LobbyPresetData conv = BuildCodeCodec.ConvertRunToLobbyPreset(dec.RunSnapshot, dec.RunSnapshot.Title);
                if (conv != null && conv.Planned != null && !conv.Planned.IsEmpty)
                {
                    SetActiveChecklist(conv.Planned, string.IsNullOrEmpty(conv.Name)
                        ? GameLocalizationBridge.Shared.GetHeroName(conv.HeroKey)
                        : conv.Name);
                }
            }
        }

        public void NotifyDiscovery(string itemType, string itemKey)
        {
            ModConfig cfg = _configProvider != null ? _configProvider() : null;
            if (cfg != null && !cfg.ShowDiscoveryToasts) return;

            string displayName = GameLocalizationBridge.Shared.GetItemName(itemKey);
            if (string.Equals(itemType, "Artifact", StringComparison.Ordinal))
            {
                try
                {
                    string aKey = DewLocalization.GetArtifactKey(itemKey);
                    string aName = DewLocalization.GetArtifactName(aKey);
                    if (!string.IsNullOrEmpty(aName)) displayName = aName;
                }
                catch
                {
                }
            }
            PushToast(
                Loc.T("新图鉴发现", "New Compendium Discovery"),
                displayName,
                true);
            _nextPollAt = 0f;
            _version++;
        }

        public void NotifyAchievementCompleted(Type achievementType)
        {
            if (achievementType == null) return;
            string name = GameLocalizationBridge.Shared.GetAchievementName(achievementType.Name);
            PushToast(Loc.T("成就已完成", "Achievement Completed"), name, true);
            _nextPollAt = 0f;
            _version++;
        }

        public void ForceRefreshNow()
        {
            _nextPollAt = 0f;
            _nextPolarisCheckAt = 0f;
            Poll();
        }

        public void Tick()
        {
            PruneExpiredToasts();
            if (Time.unscaledTime < _nextPollAt) return;
            _nextPollAt = Time.unscaledTime + 1.0f;
            Poll();
        }

        public void ResetRunSession()
        {
            _model.ResetDeltaTracking();
            _nextPollAt = 0f;
            _nextPolarisCheckAt = 0f;
        }

        private void Poll()
        {
            DewProfile profile = DewSave.profileMain;
            if (profile == null) return;

            if (Time.unscaledTime >= _nextPolarisCheckAt)
            {
                _nextPolarisCheckAt = Time.unscaledTime + 8.0f;
                _polarisNodeCached = WayOfStarsAdapter.IsAnyPolarisEndingNodeUnlocked();
            }

            Compendium = ReadCompendiumSummary(profile);
            RefreshChecklistNow();

            List<TrackedGoalState> goals = new List<TrackedGoalState>();
            CollectSecretGoals(profile, goals);
            CollectTrackedAchievements(profile, goals);
            CollectReveries(profile, goals);
            CollectCompendiumGoal(Compendium, goals);

            ModConfig cfg = _configProvider != null ? _configProvider() : null;
            List<string> pinnedIds = cfg != null ? cfg.PinnedGoalIds : null;
            int maxPins = cfg != null ? cfg.MaxPinnedGoals : 5;
            List<TrackedGoalState> pinned = UnlockChecklistModel.SelectPinnedGoals(goals, pinnedIds, maxPins);

            // Detect live progress deltas while in-run
            if (MidRunBuildInspector.IsInActiveRun())
            {
                List<GoalDeltaEvent> deltas = _model.DetectProgressDeltas(pinned);
                if (cfg == null || cfg.ShowDiscoveryToasts)
                {
                    for (int i = 0; i < deltas.Count; i++)
                    {
                        GoalDeltaEvent d = deltas[i];
                        string title = d.NewlyCompleted
                            ? Loc.T("追踪目标已达成", "Pinned Goal Completed")
                            : Loc.T("追踪进度更新", "Goal Progress Updated");
                        PushToast(title, d.DisplayTitle + " (" + d.Current + "/" + d.Target + ")", d.NewlyCompleted);
                    }
                }
            }

            _allGoals.Clear();
            _allGoals.AddRange(goals);
            _pinnedGoals.Clear();
            _pinnedGoals.AddRange(pinned);
            _version++;
        }

        private void RefreshChecklistNow()
        {
            if (ActivePlannedBuild == null || ActivePlannedBuild.IsEmpty)
            {
                ActiveChecklistEval = new ChecklistEvaluation();
                return;
            }
            LiveLoadoutSnapshot live = MidRunBuildInspector.CaptureLocalLiveLoadout();
            ActiveChecklistEval = UnlockChecklistModel.EvaluateBuildChecklist(ActivePlannedBuild, live);
        }

        private void CollectSecretGoals(DewProfile profile, List<TrackedGoalState> output)
        {
            SecretRunProgressInput inp = new SecretRunProgressInput();
            inp.PolarisNodeUnlocked = _polarisNodeCached;

            // Cetus unlock + ACH_LEVIATHAN_ON_LAND (8 Snow Piles)
            DewProfile.UnlockData cetusUnlock;
            if (profile.heroes != null && profile.heroes.TryGetValue("Hero_Cetus", out cetusUnlock) && cetusUnlock != null)
            {
                inp.CetusUnlocked = cetusUnlock.isAvailableInGame || cetusUnlock.status == UnlockStatus.Complete;
            }
            ReadAchievementProgress(profile, "ACH_LEVIATHAN_ON_LAND", out inp.SnowPilesDug, out inp.SnowPilesTarget);
            if (inp.SnowPilesTarget <= 0) inp.SnowPilesTarget = 8;

            // Shell unlock (internal class Hero_Husk) + ACH_REACTIVATED
            DewProfile.UnlockData shellUnlock;
            if (profile.heroes != null && profile.heroes.TryGetValue("Hero_Husk", out shellUnlock) && shellUnlock != null)
            {
                inp.ShellUnlocked = shellUnlock.isAvailableInGame || shellUnlock.status == UnlockStatus.Complete;
            }
            DewProfile.AchievementData shellAch;
            if (profile.achievements != null && profile.achievements.TryGetValue("ACH_REACTIVATED", out shellAch) && shellAch != null)
            {
                inp.ShellCompleted = shellAch.isCompleted;
            }

            // Live run observers (zero fog-of-war peeking)
            Hero hero = DewPlayer.local != null ? DewPlayer.local.hero : null;
            if (hero != null)
            {
                // Se_StarlessPath_PowerOfGuidance (5 Broken Statues)
                if (hero.Status != null && hero.Status.statusEffects != null)
                {
                    for (int i = 0; i < hero.Status.statusEffects.Count; i++)
                    {
                        StatusEffect se = hero.Status.statusEffects[i];
                        if (se == null) continue;
                        string typeName = se.GetType().Name;
                        if (string.Equals(typeName, "Se_StarlessPath_PowerOfGuidance", StringComparison.Ordinal))
                        {
                            StackedStatusEffect stacked = se as StackedStatusEffect;
                            inp.PowerOfGuidanceStacks = stacked != null ? stacked.stack : Math.Max(1, ReflectionHelper.ReadInt(se, "stack", 1));
                            break;
                        }
                    }
                }

                // Gem_U_GuidingCompass_NotCharged / Charged (500% quality)
                if (hero.Skill != null && hero.Skill.gems != null)
                {
                    foreach (KeyValuePair<GemLocation, Gem> kv in hero.Skill.gems)
                    {
                        Gem g = kv.Value;
                        if (g == null) continue;
                        string gName = g.GetType().Name;
                        if (string.Equals(gName, "Gem_U_GuidingCompass_Charged", StringComparison.Ordinal))
                        {
                            inp.HasGuidingCompass = true;
                            inp.GuidingCompassCharged = true;
                            inp.GuidingCompassQuality = g.quality;
                        }
                        else if (string.Equals(gName, "Gem_U_GuidingCompass_NotCharged", StringComparison.Ordinal))
                        {
                            inp.HasGuidingCompass = true;
                            inp.GuidingCompassQuality = g.quality;
                            int th = ReflectionHelper.ReadInt(g, "completeThreshold", 500);
                            if (th > 0) inp.GuidingCompassThreshold = th;
                        }
                    }
                }
            }

            ZoneManager zm = NetworkedManagerBase<ZoneManager>.softInstance;
            if (zm != null)
            {
                inp.CurrentHuntLevel = zm.currentHuntLevel;
                if (zm.currentZone != null &&
                    zm.currentZone.name.IndexOf("Sky", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    inp.InStarrySkyZone = true;
                }
            }

            // Active Quests (Quest_TheConsortOfNight, Quest_HuntedByObliviax, Quest_CallOfTheRavenous, Quest_GuidingCompass)
            QuestManager qm = NetworkedManagerBase<QuestManager>.softInstance;
            if (qm != null && qm.activeQuests != null)
            {
                for (int i = 0; i < qm.activeQuests.Count; i++)
                {
                    DewQuest q = qm.activeQuests[i];
                    if (q == null) continue;
                    string qName = q.GetType().Name;
                    if (string.Equals(qName, "Quest_TheConsortOfNight", StringComparison.Ordinal))
                    {
                        inp.HasConsortOfNightQuest = true;
                        inp.ConsortOfNightProgress = q.currentProgress ?? string.Empty;
                    }
                    else if (string.Equals(qName, "Quest_HuntedByObliviax", StringComparison.Ordinal))
                    {
                        inp.HasObliviaxQuest = true;
                        inp.ObliviaxRemainingTurns = ReflectionHelper.ReadInt(q, "Network_remainingTurns",
                            ReflectionHelper.ReadInt(q, "_remainingTurns", 0));
                    }
                    else if (string.Equals(qName, "Quest_CallOfTheRavenous", StringComparison.Ordinal))
                    {
                        inp.HasRavenousEvent = true;
                        inp.RavenousQuestReady = true;
                    }
                }
            }

            // Active GameMods (GameMod_StarlessPath, Ge_CallOfTheRavenous) via ActorManager
            ActorManager am = NetworkedManagerBase<ActorManager>.softInstance;
            if (am != null && am.allActors != null)
            {
                foreach (Actor a in am.allActors)
                {
                    if (a == null) continue;
                    string aName = a.GetType().Name;
                    if (string.Equals(aName, "GameMod_StarlessPath", StringComparison.Ordinal))
                    {
                        inp.DidMeetPolaris = ReflectionHelper.ReadBool(a, "didMeetPolaris", false);
                    }
                    else if (string.Equals(aName, "Ge_CallOfTheRavenous", StringComparison.Ordinal))
                    {
                        inp.HasRavenousEvent = true;
                        inp.RavenousDestroyedSkills = ReflectionHelper.ReadInt(a, "destroyedSkillCount", 0);
                        inp.RavenousRequiredSkills = ReflectionHelper.ReadInt(a, "countForQuestActivate", 3);
                        inp.RavenousQuestReady = inp.RavenousQuestReady ||
                            ReflectionHelper.ReadBool(a, "_isQuestConditionMet", false) ||
                            ReflectionHelper.ReadBool(a, "didSpawnQuest", false);
                    }
                }
            }

            List<TrackedGoalState> secretGoals = UnlockChecklistModel.BuildSecretGoals(inp);
            // Localize both titles and status SubTexts cleanly for all 13 languages
            for (int i = 0; i < secretGoals.Count; i++)
            {
                TrackedGoalState g = secretGoals[i];
                if (g.GoalId == "secret:cetus_snow")
                {
                    g.DisplayTitle = Loc.T("海兽解锁 · 挖掘雪堆", "Cetus Unlock · Snow Piles");
                    if (g.Completed) g.SubText = Loc.T("已解锁", "Unlocked");
                }
                else if (g.GoalId == "secret:polaris_starless")
                {
                    g.DisplayTitle = Loc.T("无星之径 · 北极星前置", "Starless Path · Polaris");
                    if (!inp.PolarisNodeUnlocked)
                    {
                        g.SubText = Loc.T("需解锁星之路最终节点", "Requires Way of Stars final node");
                    }
                    else if (inp.DidMeetPolaris)
                    {
                        g.SubText = Loc.T("已抵达北极星", "Polaris reached");
                    }
                    else if (inp.GuidingCompassCharged)
                    {
                        g.SubText = Loc.T("罗盘充能完毕 (500%)", "Compass Charged (500%)");
                    }
                    else if (inp.HasGuidingCompass)
                    {
                        g.SubText = string.Format(Loc.T("引导罗盘 {0}% / {1}%", "Compass {0}% / {1}%"), g.Current, g.Target);
                    }
                    else
                    {
                        g.SubText = string.Format(Loc.T("破损雕像 {0}/{1}", "Statues {0}/{1}"), g.Current, g.Target);
                    }
                }
                else if (g.GoalId == "secret:erebos_ravens")
                {
                    g.DisplayTitle = Loc.T("隐藏首领 · 厄瑞玻斯（4渡鸦）", "Secret Boss · Erebos (4 Ravens)");
                }
                else if (g.GoalId == "secret:obliviax_hunt")
                {
                    g.DisplayTitle = Loc.T("猎手首领 · 遗忘者倒计时", "Hunter Boss · Obliviax");
                    g.SubText = inp.HasObliviaxQuest
                        ? string.Format(Loc.T("剩余回合：{0}", "Turns left: {0}"), Math.Max(0, inp.ObliviaxRemainingTurns))
                        : string.Format(Loc.T("猎手威胁 Lv.{0}", "Hunt Threat Lv.{0}"), inp.CurrentHuntLevel);
                }
                else if (g.GoalId == "secret:ravenous_maw")
                {
                    g.DisplayTitle = Loc.T("饥饿之兽 · 饕餮呼唤", "Starving Beast · Call of Ravenous");
                }
                else if (g.GoalId == "secret:shell_doll")
                {
                    g.DisplayTitle = Loc.T("谢尔解锁 · 破损木偶", "Shell Unlock · Wooden Doll");
                    g.SubText = g.Completed
                        ? Loc.T("已解锁", "Unlocked")
                        : Loc.T("寻找破损木偶", "Find Broken Wooden Doll");
                }
                output.Add(g);
            }
        }

        private void CollectTrackedAchievements(DewProfile profile, List<TrackedGoalState> output)
        {
            HashSet<string> added = new HashSet<string>(StringComparer.Ordinal);
            AchievementManager am = ManagerBase<AchievementManager>.softInstance;
            if (am != null && am.trackedAchievements != null)
            {
                for (int i = 0; i < am.trackedAchievements.Count; i++)
                {
                    DewAchievementItem item = am.trackedAchievements[i];
                    if (item == null) continue;
                    string key = item.GetType().Name;
                    if (!added.Add(key)) continue;

                    TrackedGoalState g = new TrackedGoalState();
                    g.GoalId = "ach:" + key;
                    g.Kind = TrackedGoalKind.Achievement;
                    g.DisplayTitle = GameLocalizationBridge.Shared.GetAchievementName(key);
                    g.Current = item.GetCurrentProgress();
                    g.Target = Math.Max(1, item.GetMaxProgress());
                    g.Completed = g.Current >= g.Target;
                    g.SubText = BuildAchievementRewardHint(item.GetType(), g.Current, g.Target);
                    output.Add(g);
                }
            }

            if (profile.achievements != null)
            {
                foreach (KeyValuePair<string, DewProfile.AchievementData> kv in profile.achievements)
                {
                    if (kv.Value == null || kv.Value.isCompleted || !added.Add(kv.Key)) continue;
                    Type achType;
                    if (Dew.achievementsByName == null || !Dew.achievementsByName.TryGetValue(kv.Key, out achType)) continue;
                    TrackedGoalState g = new TrackedGoalState();
                    g.GoalId = "ach:" + kv.Key;
                    g.Kind = TrackedGoalKind.Achievement;
                    g.DisplayTitle = GameLocalizationBridge.Shared.GetAchievementName(kv.Key);
                    g.Current = kv.Value.currentProgress;
                    g.Target = Math.Max(1, kv.Value.maxProgress);
                    g.Completed = false;
                    g.SubText = BuildAchievementRewardHint(achType, g.Current, g.Target);
                    output.Add(g);
                }
            }
        }

        private void CollectReveries(DewProfile profile, List<TrackedGoalState> output)
        {
            if (profile.reverieSlots != null)
            {
                for (int i = 0; i < profile.reverieSlots.Count; i++)
                {
                    DewProfile.DailyReverieData rev = profile.reverieSlots[i];
                    if (rev == null || rev.IsEmpty()) continue;
                    TrackedGoalState g = new TrackedGoalState();
                    g.GoalId = "rev:daily:" + rev.type;
                    g.Kind = TrackedGoalKind.Reverie;
                    g.DisplayTitle = GameLocalizationBridge.Shared.GetReverieName(rev.type);
                    g.Current = rev.currentProgress;
                    g.Target = Math.Max(1, rev.maxProgress);
                    g.Completed = rev.isComplete;
                    g.SubText = rev.isComplete
                        ? Loc.T("可领取奖励", "Reward Ready")
                        : (g.Current + "/" + g.Target + " (+" + rev.grantedStardust + ")");
                    output.Add(g);
                }
            }

            if (profile.specialReverie != null && !profile.specialReverie.IsEmpty())
            {
                DewProfile.SpecialReverieData sp = profile.specialReverie;
                TrackedGoalState g = new TrackedGoalState();
                g.GoalId = "rev:special:" + sp.type;
                g.Kind = TrackedGoalKind.Reverie;
                g.DisplayTitle = GameLocalizationBridge.Shared.GetReverieName(sp.type);
                g.Current = sp.currentProgress;
                g.Target = Math.Max(1, sp.maxProgress);
                g.Completed = sp.isComplete;
                g.SubText = g.Current + "/" + g.Target;
                output.Add(g);
            }
        }

        private static void CollectCompendiumGoal(CompendiumProgressSummary comp, List<TrackedGoalState> output)
        {
            if (comp == null) return;
            int totalFound = comp.SkillsDiscovered + comp.GemsDiscovered + comp.ArtifactsDiscovered;
            int totalAll = comp.SkillsTotal + comp.GemsTotal + comp.ArtifactsTotal;
            if (totalAll <= 0) return;

            TrackedGoalState g = new TrackedGoalState();
            g.GoalId = "compendium:all";
            g.Kind = TrackedGoalKind.Compendium;
            g.DisplayTitle = Loc.T("回忆图鉴收集", "Compendium Discovery");
            g.Current = totalFound;
            g.Target = totalAll;
            g.Completed = totalFound >= totalAll;
            g.SubText = string.Format(
                Loc.T("记忆 {0}/{1} · 精粹 {2}/{3} · 遗物 {4}/{5}", "Mem {0}/{1} · Ess {2}/{3} · Art {4}/{5}"),
                comp.SkillsDiscovered, comp.SkillsTotal,
                comp.GemsDiscovered, comp.GemsTotal,
                comp.ArtifactsDiscovered, comp.ArtifactsTotal);
            output.Add(g);
        }

        private static CompendiumProgressSummary ReadCompendiumSummary(DewProfile profile)
        {
            CompendiumProgressSummary s = new CompendiumProgressSummary();
            if (profile.skills != null)
            {
                foreach (KeyValuePair<string, DewProfile.UnlockData> kv in profile.skills)
                {
                    if (!Dew.IsSkillIncludedInGame(kv.Key)) continue;
                    s.SkillsTotal++;
                    if (kv.Value != null && kv.Value.status == UnlockStatus.Complete) s.SkillsDiscovered++;
                }
            }
            if (profile.gems != null)
            {
                foreach (KeyValuePair<string, DewProfile.UnlockData> kv in profile.gems)
                {
                    if (!Dew.IsGemIncludedInGame(kv.Key)) continue;
                    s.GemsTotal++;
                    if (kv.Value != null && kv.Value.status == UnlockStatus.Complete) s.GemsDiscovered++;
                }
            }
            if (profile.artifacts != null)
            {
                foreach (KeyValuePair<string, DewProfile.UnlockData> kv in profile.artifacts)
                {
                    if (!Dew.IsArtifactIncludedInGame(kv.Key)) continue;
                    s.ArtifactsTotal++;
                    if (kv.Value != null && kv.Value.status == UnlockStatus.Complete) s.ArtifactsDiscovered++;
                }
            }
            if (profile.lucidDreams != null)
            {
                foreach (KeyValuePair<string, DewProfile.UnlockData> kv in profile.lucidDreams)
                {
                    if (!Dew.IsLucidDreamIncludedInGame(kv.Key)) continue;
                    s.LucidDreamsTotal++;
                    if (kv.Value != null && kv.Value.isAvailableInGame) s.LucidDreamsUnlocked++;
                }
            }
            return s;
        }

        private static void ReadAchievementProgress(DewProfile profile, string achName, out int cur, out int max)
        {
            cur = 0;
            max = 0;
            AchievementManager am = ManagerBase<AchievementManager>.softInstance;
            if (am != null && am.trackedAchievements != null)
            {
                for (int i = 0; i < am.trackedAchievements.Count; i++)
                {
                    DewAchievementItem item = am.trackedAchievements[i];
                    if (item != null && string.Equals(item.GetType().Name, achName, StringComparison.Ordinal))
                    {
                        cur = item.GetCurrentProgress();
                        max = item.GetMaxProgress();
                        return;
                    }
                }
            }
            DewProfile.AchievementData data;
            if (profile.achievements != null && profile.achievements.TryGetValue(achName, out data) && data != null)
            {
                cur = data.currentProgress;
                max = data.maxProgress;
            }
        }

        private static string BuildAchievementRewardHint(Type achType, int cur, int target)
        {
            string progress = cur + "/" + target;
            try
            {
                List<Type> targets = Dew.GetUnlockedTargetsOfAchievement(achType);
                if (targets != null && targets.Count > 0 && targets[0] != null)
                {
                    string reward = GameLocalizationBridge.Shared.GetItemName(targets[0].Name);
                    return progress + " → " + reward;
                }
            }
            catch
            {
            }
            return progress;
        }

        private void PushToast(string title, string subtitle, bool isCompletion)
        {
            if (_toasts.Count >= 4) _toasts.RemoveAt(0);
            LiveToastItem item = new LiveToastItem();
            item.Title = title;
            item.Subtitle = subtitle;
            item.IsCompletion = isCompletion;
            item.ExpiresAtUnscaled = Time.unscaledTime + 5.0f;
            _toasts.Add(item);
        }

        private void PruneExpiredToasts()
        {
            float now = Time.unscaledTime;
            bool changed = false;
            for (int i = _toasts.Count - 1; i >= 0; i--)
            {
                if (now >= _toasts[i].ExpiresAtUnscaled)
                {
                    _toasts.RemoveAt(i);
                    changed = true;
                }
            }
            if (changed) _version++;
        }
    }
}
