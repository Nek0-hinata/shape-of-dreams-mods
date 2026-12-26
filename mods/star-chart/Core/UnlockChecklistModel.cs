using System;
using System.Collections.Generic;

namespace ShapeOfDreamsStarChart.Core
{
    public enum TrackedGoalKind
    {
        Achievement = 0,
        Reverie = 1,
        SecretBoss = 2,
        WayOfStars = 3,
        Compendium = 4
    }

    public sealed class TrackedGoalState
    {
        public string GoalId;
        public TrackedGoalKind Kind;
        public string DisplayTitle;
        public string SubText;
        public int Current;
        public int Target;
        public bool Completed;
        public bool Pinned;

        public float Ratio
        {
            get
            {
                if (Completed) return 1f;
                if (Target <= 0) return 0f;
                float r = (float)Current / (float)Target;
                if (r < 0f) return 0f;
                if (r > 1f) return 1f;
                return r;
            }
        }
    }

    public sealed class SecretRunProgressInput
    {
        public bool CetusUnlocked;
        public int SnowPilesDug;
        public int SnowPilesTarget = 8;

        public bool ShellUnlocked;
        public bool ShellCompleted;

        public bool PolarisNodeUnlocked;
        public int PowerOfGuidanceStacks;
        public int PowerOfGuidanceTarget = 5;
        public bool HasGuidingCompass;
        public bool GuidingCompassCharged;
        public int GuidingCompassQuality;
        public int GuidingCompassThreshold = 500;
        public bool DidMeetPolaris;

        public bool InStarrySkyZone;
        public bool HasConsortOfNightQuest;
        public string ConsortOfNightProgress = string.Empty;

        public bool HasObliviaxQuest;
        public int ObliviaxRemainingTurns;
        public int CurrentHuntLevel;

        public bool HasRavenousEvent;
        public int RavenousDestroyedSkills;
        public int RavenousRequiredSkills;
        public bool RavenousQuestReady;
    }

    public sealed class LiveLoadoutSnapshot
    {
        public string HeroKey = string.Empty;
        public HashSet<string> OwnedSkills = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> OwnedGems = new HashSet<string>(StringComparer.Ordinal);
    }

    public sealed class ChecklistItemStatus
    {
        public SkillSlotLocation Location;
        public bool IsGem;
        public string ItemKey;
        public bool IsCore;
        public bool Acquired;
    }

    public sealed class ChecklistEvaluation
    {
        public int TotalItems;
        public int AcquiredItems;
        public int CoreTotal;
        public int CoreAcquired;
        public List<ChecklistItemStatus> Items = new List<ChecklistItemStatus>();
    }

    public sealed class GoalDeltaEvent
    {
        public string GoalId;
        public string DisplayTitle;
        public int Previous;
        public int Current;
        public int Target;
        public bool NewlyCompleted;
    }

    /// <summary>
    /// Pure-C# pinboard (1..5 goals), progress delta detector, secret-boss prerequisite evaluator,
    /// and mid-run PlannedBuild checklist matcher.
    /// </summary>
    public sealed class UnlockChecklistModel
    {
        public const int MinPins = 1;
        public const int MaxPins = 5;

        private readonly Dictionary<string, int> _lastProgress = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _completedSeen = new HashSet<string>(StringComparer.Ordinal);

        public static ChecklistEvaluation EvaluateBuildChecklist(PlannedBuild planned, LiveLoadoutSnapshot live)
        {
            ChecklistEvaluation eval = new ChecklistEvaluation();
            if (planned == null || planned.Slots == null) return eval;

            HashSet<string> ownedSkills = live != null && live.OwnedSkills != null
                ? live.OwnedSkills
                : new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> ownedGems = live != null && live.OwnedGems != null
                ? live.OwnedGems
                : new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < planned.Slots.Count; i++)
            {
                PlannedSkillSlot slot = planned.Slots[i];
                if (slot == null) continue;

                if (!string.IsNullOrEmpty(slot.SkillKey))
                {
                    ChecklistItemStatus st = new ChecklistItemStatus();
                    st.Location = slot.Location;
                    st.IsGem = false;
                    st.ItemKey = slot.SkillKey;
                    st.IsCore = slot.IsCore;
                    st.Acquired = ownedSkills.Contains(slot.SkillKey);
                    eval.Items.Add(st);
                    eval.TotalItems++;
                    if (st.Acquired) eval.AcquiredItems++;
                    if (st.IsCore)
                    {
                        eval.CoreTotal++;
                        if (st.Acquired) eval.CoreAcquired++;
                    }
                }

                if (slot.Gems != null)
                {
                    for (int g = 0; g < slot.Gems.Count; g++)
                    {
                        PlannedGemSlot gm = slot.Gems[g];
                        if (gm == null || string.IsNullOrEmpty(gm.GemKey)) continue;
                        ChecklistItemStatus gst = new ChecklistItemStatus();
                        gst.Location = slot.Location;
                        gst.IsGem = true;
                        gst.ItemKey = gm.GemKey;
                        gst.IsCore = gm.IsCore;
                        gst.Acquired = ownedGems.Contains(gm.GemKey);
                        eval.Items.Add(gst);
                        eval.TotalItems++;
                        if (gst.Acquired) eval.AcquiredItems++;
                        if (gst.IsCore)
                        {
                            eval.CoreTotal++;
                            if (gst.Acquired) eval.CoreAcquired++;
                        }
                    }
                }
            }

            return eval;
        }

        public static List<TrackedGoalState> BuildSecretGoals(SecretRunProgressInput input)
        {
            List<TrackedGoalState> goals = new List<TrackedGoalState>();
            if (input == null) return goals;

            // 1. Cetus (8 Snow Piles)
            TrackedGoalState cetus = new TrackedGoalState();
            cetus.GoalId = "secret:cetus_snow";
            cetus.Kind = TrackedGoalKind.SecretBoss;
            cetus.DisplayTitle = "Cetus (Snow Piles)";
            cetus.Target = input.SnowPilesTarget > 0 ? input.SnowPilesTarget : 8;
            cetus.Current = input.CetusUnlocked ? cetus.Target : Math.Min(input.SnowPilesDug, cetus.Target);
            cetus.Completed = input.CetusUnlocked || cetus.Current >= cetus.Target;
            cetus.SubText = cetus.Completed ? "Unlocked" : (cetus.Current + "/" + cetus.Target);
            goals.Add(cetus);

            // 2. Polaris / Starless Path (Way of Stars Lv40 -> 5 Statues -> 500% Guiding Compass)
            TrackedGoalState polaris = new TrackedGoalState();
            polaris.GoalId = "secret:polaris_starless";
            polaris.Kind = TrackedGoalKind.SecretBoss;
            polaris.DisplayTitle = "Polaris (Starless Path)";
            if (!input.PolarisNodeUnlocked)
            {
                polaris.Current = 0;
                polaris.Target = 1;
                polaris.Completed = false;
                polaris.SubText = "Requires Way of Stars final node";
            }
            else if (input.DidMeetPolaris || input.GuidingCompassCharged)
            {
                polaris.Current = input.GuidingCompassThreshold;
                polaris.Target = input.GuidingCompassThreshold;
                polaris.Completed = true;
                polaris.SubText = input.DidMeetPolaris ? "Polaris reached" : "Compass Charged (500%)";
            }
            else if (input.HasGuidingCompass)
            {
                polaris.Current = input.GuidingCompassQuality;
                polaris.Target = input.GuidingCompassThreshold > 0 ? input.GuidingCompassThreshold : 500;
                polaris.Completed = polaris.Current >= polaris.Target;
                polaris.SubText = "Compass " + polaris.Current + "% / " + polaris.Target + "%";
            }
            else
            {
                polaris.Target = input.PowerOfGuidanceTarget > 0 ? input.PowerOfGuidanceTarget : 5;
                polaris.Current = Math.Min(input.PowerOfGuidanceStacks, polaris.Target);
                polaris.Completed = false;
                polaris.SubText = "Statues " + polaris.Current + "/" + polaris.Target;
            }
            goals.Add(polaris);

            // 3. Erebos (4 Ravens / Consort of Night)
            if (input.InStarrySkyZone || input.HasConsortOfNightQuest)
            {
                TrackedGoalState erebos = new TrackedGoalState();
                erebos.GoalId = "secret:erebos_ravens";
                erebos.Kind = TrackedGoalKind.SecretBoss;
                erebos.DisplayTitle = "Erebos (4 Ravens)";
                erebos.Target = 4;
                erebos.Current = ParseLeadingInt(input.ConsortOfNightProgress);
                erebos.Completed = erebos.Current >= 4;
                erebos.SubText = string.IsNullOrEmpty(input.ConsortOfNightProgress)
                    ? (erebos.Current + "/4")
                    : input.ConsortOfNightProgress;
                goals.Add(erebos);
            }

            // 4. Obliviax (Hunter Boss)
            if (input.HasObliviaxQuest || input.CurrentHuntLevel >= 4)
            {
                TrackedGoalState ob = new TrackedGoalState();
                ob.GoalId = "secret:obliviax_hunt";
                ob.Kind = TrackedGoalKind.SecretBoss;
                ob.DisplayTitle = "Obliviax (Hunter Boss)";
                ob.Target = 5;
                ob.Current = Math.Min(input.CurrentHuntLevel, 5);
                ob.Completed = input.HasObliviaxQuest && input.ObliviaxRemainingTurns <= 0;
                ob.SubText = input.HasObliviaxQuest
                    ? ("Turns left: " + Math.Max(0, input.ObliviaxRemainingTurns))
                    : ("Hunt Threat Lv." + input.CurrentHuntLevel);
                goals.Add(ob);
            }

            // 5. Maw of Doom / Starving Beast (Call of the Ravenous)
            if (input.HasRavenousEvent)
            {
                TrackedGoalState rav = new TrackedGoalState();
                rav.GoalId = "secret:ravenous_maw";
                rav.Kind = TrackedGoalKind.SecretBoss;
                rav.DisplayTitle = "Call of the Ravenous";
                rav.Target = input.RavenousRequiredSkills > 0 ? input.RavenousRequiredSkills : 3;
                rav.Current = Math.Min(input.RavenousDestroyedSkills, rav.Target);
                rav.Completed = input.RavenousQuestReady || rav.Current >= rav.Target;
                rav.SubText = rav.Current + "/" + rav.Target;
                goals.Add(rav);
            }

            // 6. Shell (Wooden Doll)
            if (!input.ShellUnlocked)
            {
                TrackedGoalState shell = new TrackedGoalState();
                shell.GoalId = "secret:shell_doll";
                shell.Kind = TrackedGoalKind.SecretBoss;
                shell.DisplayTitle = "Shell (Wooden Doll)";
                shell.Target = 1;
                shell.Current = input.ShellCompleted ? 1 : 0;
                shell.Completed = input.ShellCompleted;
                shell.SubText = shell.Completed ? "Unlocked" : "Find Broken Wooden Doll";
                goals.Add(shell);
            }

            return goals;
        }

        public static List<TrackedGoalState> SelectPinnedGoals(IList<TrackedGoalState> allGoals, IList<string> pinnedIds, int maxPins)
        {
            int cap = maxPins < MinPins ? MinPins : (maxPins > MaxPins ? MaxPins : maxPins);
            List<TrackedGoalState> selected = new List<TrackedGoalState>();
            if (allGoals == null || allGoals.Count == 0) return selected;

            HashSet<string> pinSet = new HashSet<string>(StringComparer.Ordinal);
            if (pinnedIds != null)
            {
                for (int i = 0; i < pinnedIds.Count; i++)
                {
                    if (!string.IsNullOrEmpty(pinnedIds[i])) pinSet.Add(pinnedIds[i]);
                }
            }

            // First: explicitly pinned goals in user order
            if (pinnedIds != null)
            {
                for (int p = 0; p < pinnedIds.Count && selected.Count < cap; p++)
                {
                    string pid = pinnedIds[p];
                    for (int i = 0; i < allGoals.Count; i++)
                    {
                        TrackedGoalState g = allGoals[i];
                        if (g != null && string.Equals(g.GoalId, pid, StringComparison.Ordinal))
                        {
                            g.Pinned = true;
                            selected.Add(g);
                            break;
                        }
                    }
                }
            }

            // Mark pinned flag on remaining items cleanly
            for (int i = 0; i < allGoals.Count; i++)
            {
                if (allGoals[i] != null)
                {
                    allGoals[i].Pinned = pinSet.Contains(allGoals[i].GoalId);
                }
            }

            return selected;
        }

        public List<GoalDeltaEvent> DetectProgressDeltas(IList<TrackedGoalState> currentGoals)
        {
            List<GoalDeltaEvent> deltas = new List<GoalDeltaEvent>();
            if (currentGoals == null) return deltas;

            for (int i = 0; i < currentGoals.Count; i++)
            {
                TrackedGoalState g = currentGoals[i];
                if (g == null || string.IsNullOrEmpty(g.GoalId)) continue;

                int prev;
                bool hadPrev = _lastProgress.TryGetValue(g.GoalId, out prev);
                bool wasComplete = _completedSeen.Contains(g.GoalId);

                _lastProgress[g.GoalId] = g.Current;
                if (g.Completed) _completedSeen.Add(g.GoalId);

                if (!hadPrev) continue;

                bool progressed = g.Current > prev;
                bool newlyDone = g.Completed && !wasComplete;
                if (progressed || newlyDone)
                {
                    GoalDeltaEvent ev = new GoalDeltaEvent();
                    ev.GoalId = g.GoalId;
                    ev.DisplayTitle = g.DisplayTitle;
                    ev.Previous = prev;
                    ev.Current = g.Current;
                    ev.Target = g.Target;
                    ev.NewlyCompleted = newlyDone;
                    deltas.Add(ev);
                }
            }

            return deltas;
        }

        public void ResetDeltaTracking()
        {
            _lastProgress.Clear();
            _completedSeen.Clear();
        }

        private static int ParseLeadingInt(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int val = 0;
            bool found = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= '0' && c <= '9')
                {
                    val = val * 10 + (c - '0');
                    found = true;
                }
                else if (found)
                {
                    break;
                }
            }
            return val;
        }
    }
}
