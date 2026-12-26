using System;
using System.Collections.Generic;
using System.Globalization;

namespace ShapeOfDreamsDreamPact.Core
{
    /// <summary>
    /// Pure-C# Slot, Socket, Duplicate Essence & Early-Run Quality/Level validator (AC-S01..AC-S04).
    /// Explicitly accounts for legitimate vanilla Corrupted Chaos 4th slots (3 -> 4),
    /// Loop 2+ high-quality essences (e.g. 11,350% Umbra, 8,970% Divine Faith, 360% Virtue),
    /// and HostModCompatibilityProfile relaxers (DewGemSlotCount, MoreGemSlots, ControlledMerge).
    /// </summary>
    public static class SlotAndEssenceValidator
    {
        public const int VanillaBaseActiveSlots = 3;
        public const int VanillaCorruptedChaosMaxSlots = 4;

        public static List<AnomalyRecord> Validate(
            EquipmentAuditInput input,
            HostModCompatibilityProfile compat,
            double nowSeconds)
        {
            List<AnomalyRecord> anomalies = new List<AnomalyRecord>();
            if (input == null) return anomalies;

            bool relaxSlots = compat != null && compat.RelaxGemSlotLimits;
            bool relaxDupes = compat != null && compat.RelaxDuplicateEssences;
            bool isZone0Start = input.ZoneIndex == 0 && input.LoopIndex == 0 && input.ClearedCombatRooms == 0 && !input.IsContinueSave;

            int[] slotLimits = new int[6];
            for (int i = 0; i < 6; i++)
            {
                if (input.AuthorizedMaxGemCounts != null && i < input.AuthorizedMaxGemCounts.Length)
                {
                    slotLimits[i] = input.AuthorizedMaxGemCounts[i];
                }
                else
                {
                    slotLimits[i] = i < 4 ? VanillaBaseActiveSlots : 0;
                }
            }

            List<SkillSlotSnapshot> skills = input.Skills ?? new List<SkillSlotSnapshot>();
            for (int i = 0; i < skills.Count; i++)
            {
                SkillSlotSnapshot sk = skills[i];
                if (sk == null) continue;
                int slotIdx = (int)sk.Slot;
                if (slotIdx < 0 || slotIdx >= 6) continue;

                if (!relaxSlots)
                {
                    if (sk.Slot == PactSkillSlot.Movement)
                    {
                        if (sk.MaxGemCount > 0)
                        {
                            anomalies.Add(Make(
                                "AC-S02",
                                EvidenceTier.Tier1Deterministic,
                                input,
                                nowSeconds,
                                "位移记忆存在非法精粹槽",
                                "Movement memory has illegal essence slots",
                                "Movement maxGemCount=" + sk.MaxGemCount.ToString(CultureInfo.InvariantCulture)));
                        }
                    }
                    else if (sk.Slot == PactSkillSlot.Identity)
                    {
                        int authMax = input.HasServerSlotTracking ? slotLimits[slotIdx] : VanillaCorruptedChaosMaxSlots;
                        if (sk.MaxGemCount > VanillaCorruptedChaosMaxSlots
                            || (input.HasServerSlotTracking && sk.MaxGemCount > authMax)
                            || (isZone0Start && sk.MaxGemCount > 0))
                        {
                            anomalies.Add(Make(
                                "AC-S02",
                                EvidenceTier.Tier1Deterministic,
                                input,
                                nowSeconds,
                                "身份记忆存在越界或未授权的隐藏精粹槽",
                                "Identity memory has illegal or unauthorized hidden essence slots",
                                string.Format(CultureInfo.InvariantCulture, "Identity maxGemCount={0} allowed={1}", sk.MaxGemCount, isZone0Start ? 0 : authMax)));
                        }
                    }
                    else
                    {
                        // Q / W / E / R: base 3, Corrupted Chaos legitimately allows up to 4
                        int authMax = input.HasServerSlotTracking ? slotLimits[slotIdx] : VanillaCorruptedChaosMaxSlots;
                        if (sk.MaxGemCount > VanillaCorruptedChaosMaxSlots)
                        {
                            anomalies.Add(Make(
                                "AC-S01",
                                EvidenceTier.Tier1Deterministic,
                                input,
                                nowSeconds,
                                "主动记忆精粹槽数量超过原版上限(4)",
                                "Active memory essence slot count exceeds vanilla max (4)",
                                string.Format(CultureInfo.InvariantCulture, "{0} maxGemCount={1}", sk.Slot, sk.MaxGemCount)));
                        }
                        else if (isZone0Start && sk.MaxGemCount > VanillaBaseActiveSlots)
                        {
                            anomalies.Add(Make(
                                "AC-S01",
                                EvidenceTier.Tier1Deterministic,
                                input,
                                nowSeconds,
                                "开局首房主动记忆即超出3槽上限",
                                "Active memory exceeds 3 slots on Zone 0 Room 0 before any Corrupted Chaos",
                                string.Format(CultureInfo.InvariantCulture, "{0} maxGemCount={1}", sk.Slot, sk.MaxGemCount)));
                        }
                        else if (input.HasServerSlotTracking && sk.MaxGemCount > authMax)
                        {
                            anomalies.Add(Make(
                                "AC-S01",
                                EvidenceTier.Tier1Deterministic,
                                input,
                                nowSeconds,
                                "主动记忆精粹槽数量超出腐化混沌授权值",
                                "Active memory slot count exceeds server-tracked Corrupted Chaos grants",
                                string.Format(CultureInfo.InvariantCulture, "{0} maxGemCount={1} authorized={2}", sk.Slot, sk.MaxGemCount, authMax)));
                        }
                    }
                }

                // AC-S04 Guest early-run heuristic ONLY on Zone 0 Room 0 (NEVER caps Loop 1+ / Maw of Doom!)
                if (isZone0Start && sk.Level > 12)
                {
                    anomalies.Add(Make(
                        "AC-S04",
                        EvidenceTier.Tier3HeuristicAdvisory,
                        input,
                        nowSeconds,
                        "开局首房记忆等级异常偏高（参考）",
                        "Abnormally high memory level on Zone 0 Room 0 (advisory)",
                        string.Format(CultureInfo.InvariantCulture, "{0} ({1}) Lv={2}", sk.Slot, sk.SkillTypeName, sk.Level)));
                }
            }

            // Build lookup for live maxGemCount per slot
            int[] liveMax = new int[] { 3, 3, 3, 3, 0, 0 };
            for (int i = 0; i < skills.Count; i++)
            {
                SkillSlotSnapshot sk = skills[i];
                if (sk == null) continue;
                int idx = (int)sk.Slot;
                if (idx >= 0 && idx < 6) liveMax[idx] = sk.MaxGemCount;
            }

            // Inspect all equipped gems
            Dictionary<string, int> gemTypeCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            List<GemSocketSnapshot> gems = input.Gems ?? new List<GemSocketSnapshot>();
            for (int i = 0; i < gems.Count; i++)
            {
                GemSocketSnapshot g = gems[i];
                if (g == null || string.IsNullOrEmpty(g.GemTypeName)) continue;
                int slotIdx = (int)g.SkillSlot;

                if (!relaxSlots)
                {
                    int capForSlot = (slotIdx >= 0 && slotIdx < 6)
                        ? Math.Min(liveMax[slotIdx], input.HasServerSlotTracking ? slotLimits[slotIdx] : VanillaCorruptedChaosMaxSlots)
                        : 0;
                    if (g.SkillSlot == PactSkillSlot.Movement) capForSlot = 0;
                    if (isZone0Start && g.SkillSlot == PactSkillSlot.Identity) capForSlot = 0;

                    if (g.GemIndex < 0 || g.GemIndex >= capForSlot)
                    {
                        string ruleId = (g.SkillSlot == PactSkillSlot.Identity || g.SkillSlot == PactSkillSlot.Movement)
                            ? "AC-S02"
                            : "AC-S01";
                        anomalies.Add(Make(
                            ruleId,
                            EvidenceTier.Tier1Deterministic,
                            input,
                            nowSeconds,
                            "精粹镶嵌在非法或越界槽位",
                            "Essence socketed into illegal or out-of-bounds slot",
                            string.Format(CultureInfo.InvariantCulture, "{0}[{1}]={2} cap={3}", g.SkillSlot, g.GemIndex, g.GemTypeName, capForSlot)));
                    }
                }

                // AC-S03: Duplicate identical essences on same hero
                int prevCount;
                gemTypeCounts.TryGetValue(g.GemTypeName, out prevCount);
                prevCount++;
                gemTypeCounts[g.GemTypeName] = prevCount;
                if (!relaxDupes && prevCount == 2)
                {
                    anomalies.Add(Make(
                        "AC-S03",
                        EvidenceTier.Tier1Deterministic,
                        input,
                        nowSeconds,
                        "同一角色重复装备相同精粹（绕过原版合并规则）",
                        "Duplicate identical Essence equipped on same Traveler (bypasses vanilla merge)",
                        "Essence=" + g.GemTypeName));
                }

                // AC-S04 Guest early-run heuristic ONLY on Zone 0 Room 0 (never caps late-game/endless!)
                if (isZone0Start && g.Quality > 600)
                {
                    anomalies.Add(Make(
                        "AC-S04",
                        EvidenceTier.Tier3HeuristicAdvisory,
                        input,
                        nowSeconds,
                        "开局首房精粹品质异常偏高（参考）",
                        "Abnormally high Essence quality on Zone 0 Room 0 (advisory)",
                        string.Format(CultureInfo.InvariantCulture, "{0} quality={1}%", g.GemTypeName, g.Quality)));
                }
            }

            return anomalies;
        }

        public static bool IsEquipGemSlotAllowed(
            PactSkillSlot slot,
            int gemIndex,
            int authorizedSlotCount,
            bool alreadyHasSameGemType,
            HostModCompatibilityProfile compat)
        {
            bool relaxSlots = compat != null && compat.RelaxGemSlotLimits;
            bool relaxDupes = compat != null && compat.RelaxDuplicateEssences;

            if (!relaxSlots)
            {
                if (slot == PactSkillSlot.Movement) return false;
                int cap = Math.Min(authorizedSlotCount, VanillaCorruptedChaosMaxSlots);
                if (gemIndex < 0 || gemIndex >= cap) return false;
            }
            if (!relaxDupes && alreadyHasSameGemType)
            {
                return false;
            }
            return true;
        }

        private static AnomalyRecord Make(
            string ruleId,
            EvidenceTier tier,
            EquipmentAuditInput input,
            double nowSeconds,
            string zh,
            string en,
            string detail)
        {
            AnomalyRecord r = new AnomalyRecord();
            r.RuleId = ruleId;
            r.Tier = tier;
            r.PlayerGuid = input.PlayerGuid ?? string.Empty;
            r.PlayerName = input.PlayerName ?? string.Empty;
            r.SummaryZh = zh;
            r.SummaryEn = en;
            r.Detail = detail ?? string.Empty;
            r.TimestampSeconds = nowSeconds;
            return r;
        }
    }
}
