using System;
using System.Collections.Generic;
using System.Text;

namespace ShapeOfDreamsStarChart.Core
{
    public interface IBuildNameResolver
    {
        string GetHeroName(string heroKey);
        string GetSkillName(string skillKey);
        string GetGemName(string gemKey);
        string GetStarName(string starKey);
        string GetLucidDreamName(string lucidKey);
        string GetDifficultyName(string difficultyKey);
        string GetItemName(string itemKey);
    }

    public sealed class BuildCardLabels
    {
        public string HeaderLobby = "StarChart Lobby Preset";
        public string HeaderRun = "StarChart Run Snapshot";
        public string Traveler = "Traveler";
        public string Memories = "Memories";
        public string Constellations = "Constellations";
        public string Destruction = "Destruction";
        public string Life = "Life";
        public string Imagination = "Imagination";
        public string Flexible = "Flexible";
        public string Dejavu = "Deja Vu";
        public string DejavuCleared = "(Cleared)";
        public string ObliterationBans = "Obliteration Bans";
        public string LucidDreams = "Lucid Dreams";
        public string PlannedBuild = "Target In-Run Build";
        public string CoreTag = "CORE";
        public string RunMeta = "Run Info";
        public string LimboFmt = "Limbo {0}";
        public string LoopFmt = "Loop {0}";
        public string WorldsFmt = "{0} Worlds";
        public string BuildCode = "Build Code";
        public string OutcomePureWhite = "Pure White Dream";
        public string OutcomeStarless = "The Starless Path";
        public string OutcomeGameOver = "Game Over";
        public string OutcomeConceded = "Conceded";
        public string OutcomeInProgress = "In Progress";
        public string OutcomeUnknown = "Unknown Fate";
    }

    /// <summary>
    /// Renders localized 1-click Plain / Markdown / Steam BBCode build cards from Lobby Presets or Run Snapshots.
    /// </summary>
    public static class BuildCardFormatter
    {
        public static string FormatLobbyCard(
            LobbyPresetData preset,
            string encodedCode,
            BuildCardFormat format,
            IBuildNameResolver resolver,
            BuildCardLabels labels)
        {
            if (preset == null) return string.Empty;
            preset.EnsureLists();
            if (labels == null) labels = new BuildCardLabels();

            string heroName = ResolveHero(resolver, preset.HeroKey);
            string title = string.IsNullOrEmpty(preset.Name) ? heroName : (preset.Name + " (" + heroName + ")");
            StringBuilder sb = new StringBuilder(512);

            AppendHeader(sb, labels.HeaderLobby, title, format);

            if (preset.HasTravelerSkills)
            {
                List<string> sks = new List<string>();
                if (!string.IsNullOrEmpty(preset.SkillQKey)) sks.Add("Q: " + ResolveSkill(resolver, preset.SkillQKey));
                if (!string.IsNullOrEmpty(preset.SkillRKey)) sks.Add("R: " + ResolveSkill(resolver, preset.SkillRKey));
                if (!string.IsNullOrEmpty(preset.SkillIdentityKey)) sks.Add("D: " + ResolveSkill(resolver, preset.SkillIdentityKey));
                if (!string.IsNullOrEmpty(preset.SkillMovementKey)) sks.Add("M: " + ResolveSkill(resolver, preset.SkillMovementKey));
                if (sks.Count > 0)
                {
                    AppendField(sb, labels.Memories, string.Join(" | ", sks.ToArray()), format);
                }
            }

            if (preset.HasConstellations)
            {
                AppendStarLine(sb, labels.Destruction, preset.StarsDestruction, resolver, format);
                AppendStarLine(sb, labels.Life, preset.StarsLife, resolver, format);
                AppendStarLine(sb, labels.Imagination, preset.StarsImagination, resolver, format);
                AppendStarLine(sb, labels.Flexible, preset.StarsFlexible, resolver, format);
            }

            if (preset.HasDejavu)
            {
                string dj = string.IsNullOrEmpty(preset.DejavuItemKey)
                    ? labels.DejavuCleared
                    : ResolveItem(resolver, preset.DejavuItemKey);
                AppendField(sb, labels.Dejavu, dj, format);
            }

            if (preset.HasObliterationBans && preset.BannedGameItems.Count > 0)
            {
                List<string> bans = new List<string>(preset.BannedGameItems.Count);
                for (int i = 0; i < preset.BannedGameItems.Count; i++)
                {
                    bans.Add(ResolveItem(resolver, preset.BannedGameItems[i]));
                }
                AppendField(sb, labels.ObliterationBans, string.Join(", ", bans.ToArray()), format);
            }

            if (preset.HasLucidDreams && preset.LucidDreams.Count > 0)
            {
                List<string> dreams = new List<string>(preset.LucidDreams.Count);
                for (int i = 0; i < preset.LucidDreams.Count; i++)
                {
                    dreams.Add(ResolveLucid(resolver, preset.LucidDreams[i]));
                }
                AppendField(sb, labels.LucidDreams, string.Join(", ", dreams.ToArray()), format);
            }

            if (preset.Planned != null && !preset.Planned.IsEmpty)
            {
                AppendSubHeading(sb, labels.PlannedBuild, format);
                for (int i = 0; i < preset.Planned.Slots.Count; i++)
                {
                    PlannedSkillSlot slot = preset.Planned.Slots[i];
                    if (slot == null) continue;
                    string skText = string.IsNullOrEmpty(slot.SkillKey)
                        ? "-"
                        : ResolveSkill(resolver, slot.SkillKey) + (slot.IsCore ? " [" + labels.CoreTag + "]" : string.Empty);
                    List<string> gemParts = new List<string>();
                    if (slot.Gems != null)
                    {
                        for (int g = 0; g < slot.Gems.Count; g++)
                        {
                            PlannedGemSlot pg = slot.Gems[g];
                            if (pg == null || string.IsNullOrEmpty(pg.GemKey)) continue;
                            gemParts.Add(ResolveGem(resolver, pg.GemKey) + (pg.IsCore ? "*" : string.Empty));
                        }
                    }
                    string line = SlotCode(slot.Location) + ": " + skText;
                    if (gemParts.Count > 0) line += " -> " + string.Join(", ", gemParts.ToArray());
                    AppendBullet(sb, line, format);
                }
            }

            if (!string.IsNullOrEmpty(encodedCode))
            {
                AppendCodeBlock(sb, labels.BuildCode, encodedCode, format);
            }

            return sb.ToString().TrimEnd();
        }

        public static string FormatRunCard(
            RunSnapshotData run,
            string encodedCode,
            BuildCardFormat format,
            IBuildNameResolver resolver,
            BuildCardLabels labels)
        {
            if (run == null) return string.Empty;
            run.EnsureLists();
            if (labels == null) labels = new BuildCardLabels();

            string heroName = ResolveHero(resolver, run.HeroKey);
            string heading = string.IsNullOrEmpty(run.Title)
                ? (heroName + " Lv." + run.HeroLevel)
                : (run.Title + " (" + heroName + " Lv." + run.HeroLevel + ")");

            StringBuilder sb = new StringBuilder(640);
            AppendHeader(sb, labels.HeaderRun, heading, format);

            if (run.HasMeta)
            {
                List<string> meta = new List<string>();
                if (!string.IsNullOrEmpty(run.DifficultyKey))
                {
                    meta.Add(ResolveDifficulty(resolver, run.DifficultyKey));
                }
                if (run.LimboDepth > 0) meta.Add(string.Format(labels.LimboFmt, run.LimboDepth));
                if (run.LoopIndex > 0) meta.Add(string.Format(labels.LoopFmt, run.LoopIndex + 1));
                if (run.VisitedWorlds > 0) meta.Add(string.Format(labels.WorldsFmt, run.VisitedWorlds));
                meta.Add(OutcomeLabel(run.Outcome, labels));
                if (run.ElapsedSeconds > 0) meta.Add(FormatDuration(run.ElapsedSeconds));
                AppendField(sb, labels.RunMeta, string.Join(" · ", meta.ToArray()), format);
            }

            Dictionary<SkillSlotLocation, List<RunGemEntry>> gemsBySlot = new Dictionary<SkillSlotLocation, List<RunGemEntry>>();
            for (int i = 0; i < run.Gems.Count; i++)
            {
                RunGemEntry g = run.Gems[i];
                if (g == null || string.IsNullOrEmpty(g.GemKey)) continue;
                List<RunGemEntry> list;
                if (!gemsBySlot.TryGetValue(g.SkillLocation, out list))
                {
                    list = new List<RunGemEntry>();
                    gemsBySlot[g.SkillLocation] = list;
                }
                list.Add(g);
            }

            if (run.Skills.Count > 0)
            {
                AppendSubHeading(sb, labels.Memories, format);
                for (int i = 0; i < run.Skills.Count; i++)
                {
                    RunSkillEntry sk = run.Skills[i];
                    if (sk == null || string.IsNullOrEmpty(sk.SkillKey)) continue;
                    string line = SlotCode(sk.Location) + ": " + ResolveSkill(resolver, sk.SkillKey) + " +" + sk.Level;
                    List<RunGemEntry> attached;
                    if (gemsBySlot.TryGetValue(sk.Location, out attached) && attached.Count > 0)
                    {
                        List<string> gTexts = new List<string>(attached.Count);
                        for (int j = 0; j < attached.Count; j++)
                        {
                            gTexts.Add(ResolveGem(resolver, attached[j].GemKey) + " " + attached[j].Quality + "%");
                        }
                        line += " [" + string.Join(", ", gTexts.ToArray()) + "]";
                    }
                    AppendBullet(sb, line, format);
                }
            }

            if (run.HasConstellations)
            {
                AppendStarEntryLine(sb, labels.Destruction, run.StarsDestruction, resolver, format);
                AppendStarEntryLine(sb, labels.Life, run.StarsLife, resolver, format);
                AppendStarEntryLine(sb, labels.Imagination, run.StarsImagination, resolver, format);
                AppendStarEntryLine(sb, labels.Flexible, run.StarsFlexible, resolver, format);
            }

            if (!string.IsNullOrEmpty(run.DejavuItemKey))
            {
                AppendField(sb, labels.Dejavu, ResolveItem(resolver, run.DejavuItemKey), format);
            }

            if (run.LucidDreams.Count > 0)
            {
                List<string> dreams = new List<string>(run.LucidDreams.Count);
                for (int i = 0; i < run.LucidDreams.Count; i++)
                {
                    dreams.Add(ResolveLucid(resolver, run.LucidDreams[i]));
                }
                AppendField(sb, labels.LucidDreams, string.Join(", ", dreams.ToArray()), format);
            }

            if (!string.IsNullOrEmpty(encodedCode))
            {
                AppendCodeBlock(sb, labels.BuildCode, encodedCode, format);
            }

            return sb.ToString().TrimEnd();
        }

        public static string SlotCode(SkillSlotLocation loc)
        {
            switch (loc)
            {
                case SkillSlotLocation.Q: return "Q";
                case SkillSlotLocation.W: return "W";
                case SkillSlotLocation.E: return "E";
                case SkillSlotLocation.R: return "R";
                case SkillSlotLocation.Identity: return "D";
                case SkillSlotLocation.Movement: return "M";
                default: return "?";
            }
        }

        public static string FormatDuration(int seconds)
        {
            if (seconds < 0) seconds = 0;
            int mins = seconds / 60;
            int secs = seconds % 60;
            if (mins >= 60)
            {
                int hrs = mins / 60;
                mins = mins % 60;
                return hrs + "h " + mins.ToString("00") + "m";
            }
            return mins + "m " + secs.ToString("00") + "s";
        }

        private static string OutcomeLabel(RunOutcome outcome, BuildCardLabels labels)
        {
            switch (outcome)
            {
                case RunOutcome.PureWhiteDream: return labels.OutcomePureWhite;
                case RunOutcome.StarlessPath: return labels.OutcomeStarless;
                case RunOutcome.GameOver: return labels.OutcomeGameOver;
                case RunOutcome.Conceded: return labels.OutcomeConceded;
                case RunOutcome.InProgress: return labels.OutcomeInProgress;
                default: return labels.OutcomeUnknown;
            }
        }

        private static void AppendStarLine(StringBuilder sb, string label, List<string> keys, IBuildNameResolver resolver, BuildCardFormat format)
        {
            if (keys == null || keys.Count == 0) return;
            List<string> names = new List<string>(keys.Count);
            for (int i = 0; i < keys.Count; i++)
            {
                if (!string.IsNullOrEmpty(keys[i])) names.Add(ResolveStar(resolver, keys[i]));
            }
            if (names.Count > 0) AppendField(sb, label, string.Join(", ", names.ToArray()), format);
        }

        private static void AppendStarEntryLine(StringBuilder sb, string label, List<StarEntry> stars, IBuildNameResolver resolver, BuildCardFormat format)
        {
            if (stars == null || stars.Count == 0) return;
            List<string> names = new List<string>(stars.Count);
            for (int i = 0; i < stars.Count; i++)
            {
                StarEntry st = stars[i];
                if (st == null || string.IsNullOrEmpty(st.StarKey)) continue;
                string txt = ResolveStar(resolver, st.StarKey);
                if (st.Level > 0) txt += " Lv." + st.Level;
                names.Add(txt);
            }
            if (names.Count > 0) AppendField(sb, label, string.Join(", ", names.ToArray()), format);
        }

        private static void AppendHeader(StringBuilder sb, string kindHeader, string title, BuildCardFormat format)
        {
            if (format == BuildCardFormat.Markdown)
            {
                sb.Append("### [").Append(kindHeader).Append("] ").AppendLine(title);
            }
            else if (format == BuildCardFormat.BbCode)
            {
                sb.Append("[b][").Append(kindHeader).Append("] ").Append(title).AppendLine("[/b]");
            }
            else
            {
                sb.Append("[").Append(kindHeader).Append("] ").AppendLine(title);
            }
        }

        private static void AppendSubHeading(StringBuilder sb, string heading, BuildCardFormat format)
        {
            if (format == BuildCardFormat.Markdown)
            {
                sb.Append("**").Append(heading).AppendLine(":**");
            }
            else if (format == BuildCardFormat.BbCode)
            {
                sb.Append("[b]").Append(heading).AppendLine(":[/b]");
            }
            else
            {
                sb.Append(heading).AppendLine(":");
            }
        }

        private static void AppendField(StringBuilder sb, string label, string value, BuildCardFormat format)
        {
            if (format == BuildCardFormat.Markdown)
            {
                sb.Append("- **").Append(label).Append(":** ").AppendLine(value);
            }
            else if (format == BuildCardFormat.BbCode)
            {
                sb.Append("[b]").Append(label).Append(":[/b] ").AppendLine(value);
            }
            else
            {
                sb.Append(label).Append(": ").AppendLine(value);
            }
        }

        private static void AppendBullet(StringBuilder sb, string line, BuildCardFormat format)
        {
            if (format == BuildCardFormat.Markdown)
            {
                sb.Append("  - ").AppendLine(line);
            }
            else if (format == BuildCardFormat.BbCode)
            {
                sb.Append("  • ").AppendLine(line);
            }
            else
            {
                sb.Append("  - ").AppendLine(line);
            }
        }

        private static void AppendCodeBlock(StringBuilder sb, string label, string code, BuildCardFormat format)
        {
            if (format == BuildCardFormat.Markdown)
            {
                sb.Append("**").Append(label).AppendLine(":**");
                sb.AppendLine("```");
                sb.AppendLine(code);
                sb.AppendLine("```");
            }
            else if (format == BuildCardFormat.BbCode)
            {
                sb.Append("[b]").Append(label).Append(":[/b] [code]").Append(code).AppendLine("[/code]");
            }
            else
            {
                sb.Append(label).Append(": ").AppendLine(code);
            }
        }

        private static string ResolveHero(IBuildNameResolver r, string k) { return r == null ? k : (r.GetHeroName(k) ?? k); }
        private static string ResolveSkill(IBuildNameResolver r, string k) { return r == null ? k : (r.GetSkillName(k) ?? k); }
        private static string ResolveGem(IBuildNameResolver r, string k) { return r == null ? k : (r.GetGemName(k) ?? k); }
        private static string ResolveStar(IBuildNameResolver r, string k) { return r == null ? k : (r.GetStarName(k) ?? k); }
        private static string ResolveLucid(IBuildNameResolver r, string k) { return r == null ? k : (r.GetLucidDreamName(k) ?? k); }
        private static string ResolveDifficulty(IBuildNameResolver r, string k) { return r == null ? k : (r.GetDifficultyName(k) ?? k); }
        private static string ResolveItem(IBuildNameResolver r, string k) { return r == null ? k : (r.GetItemName(k) ?? k); }
    }
}
