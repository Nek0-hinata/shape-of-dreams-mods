using System;
using System.Collections.Generic;

namespace ShapeOfDreamsDreamSight.Core
{
    public enum CrisisSeverity
    {
        P0Lethal = 0,
        P1Critical = 1,
        P2Warning = 2,
        P3Awareness = 3
    }

    public enum CrisisAlertKind
    {
        OspTriggered = 0,
        OspBlockedByCurse = 1,
        DelusionalHealCut = 2,
        OblivionSkillLock = 3,
        DarkUrgeFriendlyFire = 4,
        DangerousCurse = 5,
        HardCrowdControl = 6,
        HighStackDot = 7,
        ArmorReduction = 8,
        LowHealth = 9,
        NearbyMirageElite = 10
    }

    public struct StatusEffectSnapshot
    {
        public string TypeName;
        public string DisplayName;
        public bool IsCurse;
        public bool IsCleansable;
        public bool HasHealReduction;
        public bool HasStun;
        public bool HasRoot;
        public bool HasSilence;
        public bool HasBlind;
        public bool HasArmorReduction;
        public int Stacks;
        public float RemainingSeconds;
        public float MaxDurationSeconds;
        public int CurseProgress;
        public int CurseRequired;
    }

    public struct MirageEliteSnapshot
    {
        public string MirageTypeName;
        public string EntityName;
        public float DistanceMeters;
    }

    public struct HeroCrisisInput
    {
        public float NormalizedHealth;
        public bool IsAlive;
        public int FireStacks;
        public int DarkStacks;
        public int LightStacks;
        public bool HasCold;
        public bool HasStun;
        public bool HasRoot;
        public bool HasSilence;
        public bool HasBlind;
        public bool HasArmorReduction;
        public OspSnapshot Osp;
        public IList<StatusEffectSnapshot> StatusEffects;
        public IList<MirageEliteSnapshot> NearbyMirageElites;
    }

    public sealed class CrisisAlertItem
    {
        public string Id;
        public CrisisSeverity Severity;
        public CrisisAlertKind Kind;
        public string TagKey;
        public string DisplayName;
        public float RemainingSeconds;
        public float MaxDurationSeconds;
        public int Stacks;
        public bool IsCleansable;
        public int CurseProgress;
        public int CurseRequired;
    }

    /// <summary>
    /// Pure-C# real-time status/curse/CC/DoT/Mirage severity classifier with deduplication,
    /// low-HP hysteresis, and priority sorting.
    /// </summary>
    public sealed class CrisisClassifier
    {
        private const float LowHpRearmMargin = 0.12f;
        private bool _lowHpArmed = true;
        private bool _lowHpActive;

        public bool IsLowHpAlertActive { get { return _lowHpActive; } }

        public void Reset()
        {
            _lowHpArmed = true;
            _lowHpActive = false;
        }

        public static bool IsOspBlockingCurse(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return false;
            return string.Equals(typeName, "Se_Curse_Fragility", StringComparison.Ordinal) ||
                   string.Equals(typeName, "Se_Curse_FragmentedBeing", StringComparison.Ordinal);
        }

        public static bool IsDelusionalEffect(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return false;
            return string.Equals(typeName, "Se_MirageSkin_Delusion_Delusional", StringComparison.Ordinal) ||
                   typeName.IndexOf("Delusion", StringComparison.OrdinalIgnoreCase) >= 0 &&
                   typeName.IndexOf("Se_", StringComparison.Ordinal) == 0 &&
                   !string.Equals(typeName, "Se_MirageSkin_Delusion", StringComparison.Ordinal);
        }

        public static bool IsOblivionOrSkillLockEffect(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return false;
            return string.Equals(typeName, "Se_MirageSkin_Oblivion_Silenced", StringComparison.Ordinal) ||
                   string.Equals(typeName, "Se_Mon_Special_BossPolaris_Monster_Scream_SkillLocked", StringComparison.Ordinal) ||
                   string.Equals(typeName, "Se_Curse_SilentNight_Locked", StringComparison.Ordinal);
        }

        public static string GetCurseTacticalTag(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return "CURSE";
            switch (typeName)
            {
                case "Se_Curse_Fragility": return "EXECUTE_NO_OSP";
                case "Se_Curse_FragmentedBeing": return "AMP_DMG_NO_OSP";
                case "Se_Curse_DarkUrge": return "FRIENDLY_FIRE";
                case "Se_Curse_DreamAfflictionInductive": return "LIGHTNING";
                case "Se_Curse_DreamAfflictionParalytic": return "RANDOM_STUN";
                case "Se_Curse_Somnambulism": return "AUTO_CAST";
                case "Se_Curse_SilentNight": return "SKILL_LOCK";
                case "Se_Curse_FaintMemory": return "MEMORY_SEAL";
                case "Se_Curse_Electrified": return "PERIODIC_STUN";
                case "Se_Curse_IntermittentExplosion": return "EXPLOSION";
                case "Se_Curse_UnstableEnergy": return "SELF_DRAIN";
                case "Se_Curse_AmplifiedPain": return "AMP_PAIN";
                case "Se_Curse_BrainFog": return "STAT_DOWN";
                case "Se_Curse_GuidingCompass_CripplingAnxiety": return "MAX_HP_DOWN";
                default: return "CURSE";
            }
        }

        public static bool IsHighPriorityCurse(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return false;
            switch (typeName)
            {
                case "Se_Curse_Fragility":
                case "Se_Curse_FragmentedBeing":
                case "Se_Curse_DarkUrge":
                case "Se_Curse_DreamAfflictionInductive":
                case "Se_Curse_DreamAfflictionParalytic":
                case "Se_Curse_Somnambulism":
                case "Se_Curse_SilentNight":
                case "Se_Curse_FaintMemory":
                case "Se_Curse_Electrified":
                case "Se_Curse_IntermittentExplosion":
                case "Se_Curse_UnstableEnergy":
                case "Se_Curse_AmplifiedPain":
                case "Se_Curse_BrainFog":
                case "Se_Curse_GuidingCompass_CripplingAnxiety":
                    return true;
                default:
                    return false;
            }
        }

        public static string GetMirageTag(string mirageTypeName)
        {
            if (string.IsNullOrEmpty(mirageTypeName)) return "MIRAGE";
            if (mirageTypeName.IndexOf("Delusion", StringComparison.OrdinalIgnoreCase) >= 0) return "MIRAGE_DELUSION";
            if (mirageTypeName.IndexOf("Oblivion", StringComparison.OrdinalIgnoreCase) >= 0) return "MIRAGE_OBLIVION";
            if (mirageTypeName.IndexOf("Sanctification", StringComparison.OrdinalIgnoreCase) >= 0) return "MIRAGE_SANCTIFY";
            if (mirageTypeName.IndexOf("Oppression", StringComparison.OrdinalIgnoreCase) >= 0) return "MIRAGE_OPPRESSION";
            if (mirageTypeName.IndexOf("Pulverization", StringComparison.OrdinalIgnoreCase) >= 0) return "MIRAGE_PULVERIZE";
            return "MIRAGE";
        }

        public void Evaluate(HeroCrisisInput input, DreamSightConfig config, List<CrisisAlertItem> output, out bool newlyTriggeredLowHpAudio)
        {
            newlyTriggeredLowHpAudio = false;
            if (output == null) return;
            output.Clear();

            if (!input.IsAlive || config == null || !config.EnableCrisisHud)
            {
                _lowHpActive = false;
                return;
            }

            // 1. P0: OSP active grace or blocked by curse
            if (config.ShowOspIndicator)
            {
                if (input.Osp.State == OspState.ActiveGrace)
                {
                    CrisisAlertItem item = new CrisisAlertItem();
                    item.Id = "osp_active_grace";
                    item.Severity = CrisisSeverity.P0Lethal;
                    item.Kind = CrisisAlertKind.OspTriggered;
                    item.TagKey = "OSP_TRIGGERED";
                    item.DisplayName = "OSP";
                    item.RemainingSeconds = input.Osp.GraceRemainingSeconds;
                    item.MaxDurationSeconds = input.Osp.ProtectionDurationSeconds;
                    output.Add(item);
                }
                else if (input.Osp.State == OspState.BlockedByCurse)
                {
                    CrisisAlertItem item = new CrisisAlertItem();
                    item.Id = "osp_blocked";
                    item.Severity = CrisisSeverity.P0Lethal;
                    item.Kind = CrisisAlertKind.OspBlockedByCurse;
                    item.TagKey = "OSP_BLOCKED";
                    item.DisplayName = string.IsNullOrEmpty(input.Osp.BlockingCurseName) ? "Curse" : input.Osp.BlockingCurseName;
                    output.Add(item);
                }
            }

            // 2. Inspect StatusEffects for P0 Delusional / Oblivion, P1 Curses & Hard CC
            bool hasDelusional = false;
            bool hasOblivion = false;
            bool hasCcEntry = false;
            float bestCcRemaining = 0f;
            float bestCcMax = 0f;
            bool bestCcCleansable = false;
            string bestCcTag = string.Empty;

            if (input.StatusEffects != null)
            {
                for (int i = 0; i < input.StatusEffects.Count; i++)
                {
                    StatusEffectSnapshot se = input.StatusEffects[i];
                    string t = se.TypeName ?? string.Empty;

                    if (config.ShowFatalDebuffBanners && (IsDelusionalEffect(t) || se.HasHealReduction))
                    {
                        if (!hasDelusional)
                        {
                            hasDelusional = true;
                            CrisisAlertItem del = new CrisisAlertItem();
                            del.Id = "fatal_delusional";
                            del.Severity = CrisisSeverity.P0Lethal;
                            del.Kind = CrisisAlertKind.DelusionalHealCut;
                            del.TagKey = "DELUSIONAL";
                            del.DisplayName = string.IsNullOrEmpty(se.DisplayName) ? "Delusional" : se.DisplayName;
                            del.RemainingSeconds = se.RemainingSeconds;
                            del.MaxDurationSeconds = se.MaxDurationSeconds;
                            del.Stacks = se.Stacks;
                            del.IsCleansable = se.IsCleansable;
                            output.Add(del);
                        }
                        continue;
                    }

                    if (config.ShowFatalDebuffBanners && IsOblivionOrSkillLockEffect(t))
                    {
                        if (!hasOblivion)
                        {
                            hasOblivion = true;
                            CrisisAlertItem obl = new CrisisAlertItem();
                            obl.Id = "fatal_oblivion";
                            obl.Severity = CrisisSeverity.P0Lethal;
                            obl.Kind = CrisisAlertKind.OblivionSkillLock;
                            obl.TagKey = "OBLIVION";
                            obl.DisplayName = string.IsNullOrEmpty(se.DisplayName) ? "Oblivion" : se.DisplayName;
                            obl.RemainingSeconds = se.RemainingSeconds;
                            obl.MaxDurationSeconds = se.MaxDurationSeconds;
                            obl.IsCleansable = se.IsCleansable;
                            output.Add(obl);
                        }
                        continue;
                    }

                    if (config.ShowCursePills && (se.IsCurse || t.StartsWith("Se_Curse_", StringComparison.Ordinal)))
                    {
                        if (string.Equals(t, "Se_Curse_DarkUrge", StringComparison.Ordinal))
                        {
                            CrisisAlertItem du = new CrisisAlertItem();
                            du.Id = "curse_" + t;
                            du.Severity = CrisisSeverity.P1Critical;
                            du.Kind = CrisisAlertKind.DarkUrgeFriendlyFire;
                            du.TagKey = "FRIENDLY_FIRE";
                            du.DisplayName = string.IsNullOrEmpty(se.DisplayName) ? "Dark Urge" : se.DisplayName;
                            du.CurseProgress = se.CurseProgress;
                            du.CurseRequired = se.CurseRequired;
                            output.Add(du);
                        }
                        else if (IsHighPriorityCurse(t))
                        {
                            CrisisAlertItem curse = new CrisisAlertItem();
                            curse.Id = "curse_" + t;
                            curse.Severity = IsOspBlockingCurse(t) ? CrisisSeverity.P0Lethal : CrisisSeverity.P1Critical;
                            curse.Kind = CrisisAlertKind.DangerousCurse;
                            curse.TagKey = GetCurseTacticalTag(t);
                            curse.DisplayName = string.IsNullOrEmpty(se.DisplayName) ? t : se.DisplayName;
                            curse.CurseProgress = se.CurseProgress;
                            curse.CurseRequired = se.CurseRequired;
                            output.Add(curse);
                        }
                        continue;
                    }

                    if (config.ShowHardCcAlert && (se.HasStun || se.HasSilence || se.HasRoot || se.HasBlind))
                    {
                        string ccTag = se.HasStun ? "CC_STUN" : (se.HasSilence ? "CC_SILENCE" : (se.HasRoot ? "CC_ROOT" : "CC_BLIND"));
                        if (!hasCcEntry || se.RemainingSeconds > bestCcRemaining)
                        {
                            hasCcEntry = true;
                            bestCcRemaining = se.RemainingSeconds;
                            bestCcMax = se.MaxDurationSeconds;
                            bestCcCleansable = se.IsCleansable;
                            bestCcTag = ccTag;
                        }
                    }
                }
            }

            // Fallback Hard CC detection from EntityStatus flags even if not attached to a named SE
            if (config.ShowHardCcAlert && !hasCcEntry && (input.HasStun || input.HasSilence || input.HasRoot || input.HasBlind))
            {
                hasCcEntry = true;
                bestCcTag = input.HasStun ? "CC_STUN" : (input.HasSilence ? "CC_SILENCE" : (input.HasRoot ? "CC_ROOT" : "CC_BLIND"));
            }

            if (hasCcEntry && !hasOblivion)
            {
                CrisisAlertItem cc = new CrisisAlertItem();
                cc.Id = "hard_cc";
                cc.Severity = CrisisSeverity.P1Critical;
                cc.Kind = CrisisAlertKind.HardCrowdControl;
                cc.TagKey = bestCcTag;
                cc.DisplayName = bestCcTag;
                cc.RemainingSeconds = bestCcRemaining;
                cc.MaxDurationSeconds = bestCcMax;
                cc.IsCleansable = bestCcCleansable;
                output.Add(cc);
            }

            // 3. P2: Low HP with hysteresis
            float lowThreshold = config.LowHpAlertThreshold;
            if (input.NormalizedHealth > 0f && input.NormalizedHealth <= lowThreshold)
            {
                _lowHpActive = true;
                if (_lowHpArmed)
                {
                    _lowHpArmed = false;
                    newlyTriggeredLowHpAudio = true;
                }
                CrisisAlertItem hp = new CrisisAlertItem();
                hp.Id = "low_hp";
                hp.Severity = CrisisSeverity.P2Warning;
                hp.Kind = CrisisAlertKind.LowHealth;
                hp.TagKey = "LOW_HP";
                hp.Stacks = (int)Math.Round(input.NormalizedHealth * 100f);
                output.Add(hp);
            }
            else
            {
                _lowHpActive = false;
                if (input.NormalizedHealth >= lowThreshold + LowHpRearmMargin)
                {
                    _lowHpArmed = true;
                }
            }

            // 4. P2: High-stack DoTs & Armor Shred
            if (config.ShowHighDotAlert)
            {
                int maxDot = Math.Max(input.FireStacks, input.DarkStacks);
                if (maxDot >= config.HighDotStackThreshold)
                {
                    CrisisAlertItem dot = new CrisisAlertItem();
                    dot.Id = "high_dot";
                    dot.Severity = CrisisSeverity.P2Warning;
                    dot.Kind = CrisisAlertKind.HighStackDot;
                    dot.TagKey = input.FireStacks >= input.DarkStacks ? "DOT_FIRE" : "DOT_DARK";
                    dot.Stacks = maxDot;
                    output.Add(dot);
                }
                if (input.HasArmorReduction)
                {
                    CrisisAlertItem arm = new CrisisAlertItem();
                    arm.Id = "armor_shred";
                    arm.Severity = CrisisSeverity.P2Warning;
                    arm.Kind = CrisisAlertKind.ArmorReduction;
                    arm.TagKey = "ARMOR_SHRED";
                    output.Add(arm);
                }
            }

            // 5. P3: Nearby Mirage Skin Elites (deduped to highest-threat closest elite)
            if (config.ShowMirageEliteAlert && input.NearbyMirageElites != null && input.NearbyMirageElites.Count > 0)
            {
                MirageEliteSnapshot best = new MirageEliteSnapshot();
                int bestRank = 99;
                float bestDist = float.MaxValue;
                bool found = false;

                for (int i = 0; i < input.NearbyMirageElites.Count; i++)
                {
                    MirageEliteSnapshot m = input.NearbyMirageElites[i];
                    if (m.DistanceMeters > config.MirageWarningRadius) continue;
                    int rank = GetMirageThreatRank(m.MirageTypeName);
                    if (!found || rank < bestRank || (rank == bestRank && m.DistanceMeters < bestDist))
                    {
                        found = true;
                        best = m;
                        bestRank = rank;
                        bestDist = m.DistanceMeters;
                    }
                }

                if (found)
                {
                    CrisisAlertItem mir = new CrisisAlertItem();
                    mir.Id = "mirage_elite";
                    mir.Severity = CrisisSeverity.P3Awareness;
                    mir.Kind = CrisisAlertKind.NearbyMirageElite;
                    mir.TagKey = GetMirageTag(best.MirageTypeName);
                    mir.DisplayName = best.EntityName;
                    mir.Stacks = (int)Math.Round(best.DistanceMeters);
                    output.Add(mir);
                }
            }

            // 6. Deduplicate by Id, sort by Severity -> Kind, cap to MaxCrisisPills
            DeduplicateAndSort(output, config.MaxCrisisPills);
        }

        private static int GetMirageThreatRank(string mirageTypeName)
        {
            if (string.IsNullOrEmpty(mirageTypeName)) return 10;
            if (mirageTypeName.IndexOf("Delusion", StringComparison.OrdinalIgnoreCase) >= 0) return 0;
            if (mirageTypeName.IndexOf("Oblivion", StringComparison.OrdinalIgnoreCase) >= 0) return 1;
            if (mirageTypeName.IndexOf("Sanctification", StringComparison.OrdinalIgnoreCase) >= 0) return 2;
            if (mirageTypeName.IndexOf("Oppression", StringComparison.OrdinalIgnoreCase) >= 0) return 3;
            if (mirageTypeName.IndexOf("Pulverization", StringComparison.OrdinalIgnoreCase) >= 0) return 4;
            return 8;
        }

        private static void DeduplicateAndSort(List<CrisisAlertItem> list, int maxCount)
        {
            if (list.Count <= 1) return;

            list.Sort(CompareAlert);

            int write = 0;
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < list.Count; i++)
            {
                CrisisAlertItem item = list[i];
                if (item == null || !seen.Add(item.Id)) continue;
                list[write++] = item;
                if (write >= maxCount) break;
            }
            if (write < list.Count)
            {
                list.RemoveRange(write, list.Count - write);
            }
        }

        private static int CompareAlert(CrisisAlertItem a, CrisisAlertItem b)
        {
            int c = ((int)a.Severity).CompareTo((int)b.Severity);
            if (c != 0) return c;
            c = ((int)a.Kind).CompareTo((int)b.Kind);
            if (c != 0) return c;
            return string.Compare(a.Id, b.Id, StringComparison.Ordinal);
        }
    }
}
