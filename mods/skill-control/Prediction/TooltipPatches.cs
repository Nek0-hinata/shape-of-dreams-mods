using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    internal static class TooltipMarkerHelper
    {
        private const string Marker = "<size=0>SOD_PREDICT</size>";
        private static readonly PropertyInfo TooltipLastTargetProp = typeof(UI_TooltipManager).GetProperty("lastTarget", BindingFlags.Public | BindingFlags.Instance);

        public static void Strip(UI_Tooltip_BaseObj tooltip)
        {
            if (tooltip == null || tooltip.text == null) return;
            string current = tooltip.text.text ?? string.Empty;
            int idx = current.IndexOf(Marker, StringComparison.Ordinal);
            if (idx >= 0) tooltip.text.text = current.Substring(0, idx).TrimEnd();
        }

        public static void Append(UI_Tooltip_BaseObj tooltip, string block)
        {
            if (tooltip == null || tooltip.text == null) return;
            string current = tooltip.text.text ?? string.Empty;
            int idx = current.IndexOf(Marker, StringComparison.Ordinal);
            if (idx >= 0) current = current.Substring(0, idx).TrimEnd();
            if (string.IsNullOrWhiteSpace(block))
            {
                tooltip.text.text = current;
                return;
            }
            tooltip.text.text = string.IsNullOrWhiteSpace(current)
                ? (Marker + block)
                : (current + "\n\n" + Marker + block);
        }

        public static void StripTmp(TMPro.TextMeshProUGUI tmp)
        {
            if (tmp == null) return;
            string current = tmp.text ?? string.Empty;
            int idx = current.IndexOf(Marker, StringComparison.Ordinal);
            if (idx >= 0) tmp.text = current.Substring(0, idx).TrimEnd();
        }

        public static void AppendToTmp(TMPro.TextMeshProUGUI tmp, string block)
        {
            if (tmp == null) return;
            string current = tmp.text ?? string.Empty;
            int idx = current.IndexOf(Marker, StringComparison.Ordinal);
            if (idx >= 0) current = current.Substring(0, idx).TrimEnd();
            if (string.IsNullOrWhiteSpace(block))
            {
                tmp.text = current;
                return;
            }
            tmp.text = string.IsNullOrWhiteSpace(current)
                ? (Marker + block)
                : (current + "\n" + Marker + block);
        }

        /// <summary>
        /// Gates out non-gameplay tooltips: Lobby (Obliteration/Loadout/Constellations), End-of-Run Result screen,
        /// Chat/Encyclopedia RAW, and Lobby Dejavu.
        /// </summary>
        public static bool IsNonGameplayTooltip(IReadOnlyList<object> objs)
        {
            try
            {
                if (GameManager.softInstance == null) return true;
                DewPlayer local = DewPlayer.local;
                if (local == null || local.hero == null)
                {
                    bool hasExplicitHero = objs != null && objs.Count >= 2 && (objs[1] as Hero) != null;
                    if (!hasExplicitHero) return true;
                }
            }
            catch
            {
                return true;
            }
            if (objs == null || objs.Count == 0) return false;
            if (objs[0] is DewGameResult) return true;
            if (objs.Count >= 3 && string.Equals(objs[2] as string, "RAW", StringComparison.Ordinal)) return true;
            if (objs.Count >= 2 && string.Equals(objs[1] as string, "Dejavu", StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>
        /// Resolves the true owner player (handles Scoreboard teammate tooltips via currentObjects[1] as Hero or item.owner.owner).
        /// </summary>
        public static DewPlayer ResolveOwnerPlayer(Hero itemOwner, IReadOnlyList<object> objs)
        {
            if (objs != null && objs.Count >= 2)
            {
                Hero explicitOwner = objs[1] as Hero;
                if (explicitOwner != null && explicitOwner.owner != null)
                {
                    return explicitOwner.owner;
                }
            }
            if (itemOwner != null && itemOwner.owner != null)
            {
                return itemOwner.owner;
            }
            return DewPlayer.local;
        }

        /// <summary>
        /// Resolves consistent skillDelta, gemDelta, and ranking sortMode for AttachBuildRank:
        /// - Forces AdvisorSortModes.BuildDps (never DustRoi) on Free or Flat-Gold shrines (BossSoul, Chaos, MawOfDoom, ScaredMaw).
        /// - Uses exact multi-level bonus delta on ScaredMaw / multi-level shrines for both skills and gems.
        /// </summary>
        public static void ResolveRankContext(
            DewPlayer player,
            string currency,
            int configGemStep,
            string configSortMode,
            int knownSkillDelta,
            int knownGemDelta,
            out int skillDelta,
            out int gemDelta,
            out string sortMode)
        {
            skillDelta = Math.Max(1, knownSkillDelta);
            int nativeGemStep = PredictionEngine.GetDefaultGemUpgradeStep(configGemStep);
            gemDelta = knownGemDelta > 0 ? knownGemDelta : nativeGemStep;
            sortMode = configSortMode;

            EditSkillShrine shrine = null;
            try
            {
                EditSkillManager mgr = ManagerBase<EditSkillManager>.softInstance;
                if (mgr != null && mgr.mode == EditSkillManager.ModeType.EditSkillShrine)
                {
                    shrine = mgr.currentProvider as EditSkillShrine;
                }
            }
            catch
            {
            }

            bool isFreeOrFlatGold = string.Equals(currency, "Free", StringComparison.Ordinal)
                || string.Equals(currency, "Gold", StringComparison.Ordinal)
                || shrine is Shrine_BossSoul
                || shrine is Shrine_Chaos
                || shrine is Shrine_MawOfDoom
                || shrine is Shrine_ScaredMaw;
            if (isFreeOrFlatGold)
            {
                sortMode = AdvisorSortModes.BuildDps;
            }

            if (shrine == null) return;

            try
            {
                Shrine_ScaredMaw scaredMaw = shrine as Shrine_ScaredMaw;
                if (scaredMaw != null)
                {
                    int bonus = Math.Max(1, scaredMaw.bonusLevel);
                    if (knownSkillDelta <= 0) skillDelta = bonus;
                    if (knownGemDelta <= 0)
                    {
                        int baseStep = PredictionEngine.GetDefaultGemUpgradeStep(50);
                        gemDelta = Math.Max(10, baseStep * bonus);
                    }
                    return;
                }

                // For other shrines (e.g. BossSoul), peek matching skill/gem delta only when the shrine actually targets that type.
                if (player != null && player.hero != null && player.hero.Skill != null)
                {
                    EditSkillTargetType targetTypes = shrine.GetTargetTypes(player);
                    if (knownSkillDelta <= 0 && (targetTypes & EditSkillTargetType.Skill) != 0)
                    {
                        HeroSkillLocation[] locs =
                        {
                            HeroSkillLocation.Q, HeroSkillLocation.W, HeroSkillLocation.E,
                            HeroSkillLocation.R, HeroSkillLocation.Identity, HeroSkillLocation.Movement,
                        };
                        for (int i = 0; i < locs.Length; i++)
                        {
                            SkillTrigger st = player.hero.Skill.GetSkill(locs[i]);
                            if (st == null || ActorCheck.IsNullOrInactive(st) || !st.isLevelUpEnabled) continue;
                            EditSkillTargetInfo ti = shrine.GetTargetInfo(player, locs[i], st);
                            if (string.IsNullOrEmpty(ti.rejectReasonRawText) && ti.nextLevel.HasValue && ti.nextLevel.Value > st.level)
                            {
                                skillDelta = ti.nextLevel.Value - st.level;
                                break;
                            }
                        }
                    }
                    if (knownGemDelta <= 0 && (targetTypes & EditSkillTargetType.Gem) != 0 && player.hero.Skill.gems != null)
                    {
                        foreach (KeyValuePair<GemLocation, Gem> pair in player.hero.Skill.gems)
                        {
                            Gem g = pair.Value;
                            if (g == null || ActorCheck.IsNullOrInactive(g)) continue;
                            EditSkillTargetInfo ti = shrine.GetTargetInfo(player, pair.Key, g);
                            if (string.IsNullOrEmpty(ti.rejectReasonRawText) && ti.nextLevel.HasValue && ti.nextLevel.Value > g.quality)
                            {
                                gemDelta = ti.nextLevel.Value - g.quality;
                                break;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        /// <summary>
        /// Extracts real cost (Dust / Gold / Free) and exact next level/quality from an active EditSkillShrine.
        /// Fixes P1-11: Free shrines (BossSoul/Chaos/ScaredMaw/Entanglement) and Gold shrines (MawOfDoom) no longer fabricate Dust costs.
        /// </summary>
        public static bool TryResolveActiveShrineInfo(
            DewPlayer player,
            SkillTrigger skill,
            Gem gem,
            out int dustCost,
            out int goldCost,
            out string currency,
            out int nextValue)
        {
            dustCost = -1;
            goldCost = 0;
            currency = null;
            nextValue = 0;

            try
            {
                EditSkillManager mgr = ManagerBase<EditSkillManager>.softInstance;
                if (mgr == null || mgr.mode != EditSkillManager.ModeType.EditSkillShrine) return false;
                EditSkillShrine shrine = mgr.currentProvider as EditSkillShrine;
                if (shrine == null || player == null || player.hero == null || player.hero.Skill == null) return false;

                EditSkillTargetInfo info;
                if (skill != null)
                {
                    HeroSkillLocation loc;
                    if (!player.hero.Skill.TryGetSkillLocation(skill, out loc)) return false;
                    info = shrine.GetTargetInfo(player, loc, skill);
                }
                else if (gem != null)
                {
                    GemLocation loc;
                    if (!player.hero.Skill.TryGetGemLocation(gem, out loc)) return false;
                    info = shrine.GetTargetInfo(player, loc, gem);
                }
                else
                {
                    return false;
                }

                if (!string.IsNullOrEmpty(info.rejectReasonRawText)) return false;
                if (info.nextLevel.HasValue) nextValue = info.nextLevel.Value;

                if (!info.cost.HasValue)
                {
                    dustCost = 0;
                    goldCost = 0;
                    currency = "Free";
                    return true;
                }

                Cost c = info.cost.Value;
                if (c.dreamDust > 0)
                {
                    dustCost = c.dreamDust;
                    goldCost = 0;
                    currency = "Dust";
                }
                else if (c.gold > 0)
                {
                    dustCost = 0;
                    goldCost = c.gold;
                    currency = "Gold";
                }
                else if (c.stardust <= 0 && c.healthPercentage <= 0 && c.platinumCoin <= 0)
                {
                    dustCost = 0;
                    goldCost = 0;
                    currency = "Free";
                }
                else
                {
                    dustCost = 0;
                    goldCost = 0;
                    currency = string.Empty;
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Reads the active hovered shop item's adjusted gold price for an unequipped shop essence.
        /// </summary>
        public static int TryResolveActiveShopGoldCost(DewPlayer player, Gem gem, int overrideQuality)
        {
            if (gem == null) return -1;
            string gemName = gem.GetType().Name;
            float buyMult = 1f;
            try { if (player != null) buyMult = player.buyPriceMultiplier; } catch { }

            try
            {
                UI_TooltipManager tm = SingletonBehaviour<UI_TooltipManager>.softInstance;
                if (tm != null && TooltipLastTargetProp != null)
                {
                    UI_InGame_FloatingWindow_Shop_Item shopItem = TooltipLastTargetProp.GetValue(tm, null) as UI_InGame_FloatingWindow_Shop_Item;
                    if (shopItem != null)
                    {
                        MerchandiseData d = shopItem.data;
                        if (d.count > 0 && d.price.gold > 0 && string.Equals(d.itemName, gemName, StringComparison.Ordinal))
                        {
                            return d.price.MultiplyGold(buyMult).gold;
                        }
                    }
                }
            }
            catch { }

            try
            {
                FloatingWindowManager fwm = ManagerBase<FloatingWindowManager>.softInstance;
                PropEnt_Merchant_Base merchant = fwm != null ? (fwm.currentTarget as PropEnt_Merchant_Base) : null;
                if (merchant != null && merchant.merchandises != null && player != null && !string.IsNullOrEmpty(player.guid))
                {
                    MerchandiseData[] arr;
                    if (merchant.merchandises.TryGetValue(player.guid, out arr) && arr != null)
                    {
                        int fallbackGold = -1;
                        for (int i = 0; i < arr.Length; i++)
                        {
                            MerchandiseData d = arr[i];
                            if (d.count <= 0 || d.price.gold <= 0) continue;
                            if (!string.Equals(d.itemName, gemName, StringComparison.Ordinal)) continue;
                            int gold = d.price.MultiplyGold(buyMult).gold;
                            if (overrideQuality > 0 && d.level == overrideQuality) return gold;
                            if (fallbackGold < 0) fallbackGold = gold;
                        }
                        if (fallbackGold > 0) return fallbackGold;
                    }
                }
            }
            catch { }

            return -1;
        }
    }

    [HarmonyPatch(typeof(UI_Tooltip_EditSkillShrineTooltip), "OnSetup")]
    internal static class EditSkillShrineTooltipPatch
    {
        private static void Prefix(UI_Tooltip_EditSkillShrineTooltip __instance)
        {
            TooltipMarkerHelper.Strip(__instance);
        }

        private static void Postfix(UI_Tooltip_EditSkillShrineTooltip __instance)
        {
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (mod == null || mod.Config == null || !mod.Config.ShowUpgradeImpactPreview || mod.Predictor == null) return;
            if (__instance == null || !__instance.gameObject.activeSelf || __instance.text == null) return;

            try
            {
                if (TooltipMarkerHelper.IsNonGameplayTooltip(__instance.currentObjects)) return;
                if (__instance.currentObjects != null
                    && __instance.currentObjects.Count >= 3
                    && __instance.currentObjects[1] is int
                    && __instance.currentObjects[2] is int
                    && (int)__instance.currentObjects[2] > (int)__instance.currentObjects[1])
                {
                    return;
                }

                DewPlayer player = DewPlayer.local;
                if (player == null || player.hero == null) return;

                SkillTrigger skill = __instance.currentObject as SkillTrigger;
                if (skill != null && !ActorCheck.IsNullOrInactive(skill))
                {
                    int dustCost, goldCost, nextLvl;
                    string currency;
                    if (TooltipMarkerHelper.TryResolveActiveShrineInfo(player, skill, null, out dustCost, out goldCost, out currency, out nextLvl)
                        && nextLvl > skill.level)
                    {
                        int delta = nextLvl - skill.level;
                        ImpactReport report = mod.Predictor.PredictSkillUpgrade(player, skill, nextLvl, dustCost, goldCost, currency);
                        if (report != null && mod.Config.ShowTooltipRankBadge)
                        {
                            int rankSkillDelta, rankGemDelta;
                            string rankSortMode;
                            TooltipMarkerHelper.ResolveRankContext(
                                player, currency, mod.Config.AdvisorGemQualityStep, mod.Config.AdvisorSortMode,
                                delta, -1, out rankSkillDelta, out rankGemDelta, out rankSortMode);
                            mod.Predictor.AttachBuildRank(player, skill.GetInstanceID(), true, report, rankSkillDelta, rankGemDelta, rankSortMode);
                        }
                        TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(report, mod.Config.TooltipDetailLevel));
                    }
                    return;
                }

                Gem gem = __instance.currentObject as Gem;
                if (gem != null && !ActorCheck.IsNullOrInactive(gem))
                {
                    int dustCost, goldCost, nextQ;
                    string currency;
                    if (TooltipMarkerHelper.TryResolveActiveShrineInfo(player, null, gem, out dustCost, out goldCost, out currency, out nextQ)
                        && nextQ > gem.quality)
                    {
                        int qDelta = nextQ - gem.quality;
                        ImpactReport report = mod.Predictor.PredictGemUpgrade(player, gem, nextQ, dustCost, goldCost, currency);
                        if (report != null && mod.Config.ShowTooltipRankBadge)
                        {
                            int rankSkillDelta, rankGemDelta;
                            string rankSortMode;
                            TooltipMarkerHelper.ResolveRankContext(
                                player, currency, mod.Config.AdvisorGemQualityStep, mod.Config.AdvisorSortMode,
                                -1, qDelta, out rankSkillDelta, out rankGemDelta, out rankSortMode);
                            mod.Predictor.AttachBuildRank(player, gem.GetInstanceID(), false, report, rankSkillDelta, rankGemDelta, rankSortMode);
                        }
                        TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(report, mod.Config.TooltipDetailLevel));
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsSkillControl] Shrine tooltip preview failed: " + ex.Message);
            }
        }
    }

    [HarmonyPatch(typeof(UI_Tooltip_SkillDescription), "OnSetup")]
    internal static class SkillDescriptionTooltipPatch
    {
        private static void Prefix(UI_Tooltip_SkillDescription __instance)
        {
            TooltipMarkerHelper.Strip(__instance);
        }

        private static void Postfix(UI_Tooltip_SkillDescription __instance)
        {
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (mod == null || mod.Config == null || mod.Predictor == null) return;
            try
            {
                IReadOnlyList<object> objs = __instance.currentObjects;
                if (TooltipMarkerHelper.IsNonGameplayTooltip(objs)) return;

                SkillTrigger skill = __instance.currentObject as SkillTrigger;
                if (skill == null) return;

                // Enhancement #6: Live Drag-Equip swap comparison (ShowSkillEquipTooltip sets [prevSkill, newSkill], objIndex == 1).
                if (objs != null && objs.Count == 2 && __instance.objIndex == 1 && objs[0] is SkillTrigger && objs[1] is SkillTrigger)
                {
                    if ((mod.Config.ShowBuildSynergyPreview || mod.Config.ShowUpgradeImpactPreview) && DewPlayer.local != null && DewPlayer.local.hero != null)
                    {
                        SkillTrigger prevSkill = (SkillTrigger)objs[0];
                        ImpactReport swapRep = mod.Predictor.EvaluateSkillEquipDelta(DewPlayer.local, prevSkill, skill);
                        TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(swapRep, mod.Config.TooltipDetailLevel));
                    }
                    return;
                }

                // Upgrade preview (fromLevel -> toLevel)
                if (objs != null && objs.Count >= 3 && objs[1] is int && objs[2] is int)
                {
                    int fromLvl = (int)objs[1];
                    int toLvl = (int)objs[2];
                    if (toLvl > fromLvl)
                    {
                        if (mod.Config.ShowUpgradeImpactPreview && DewPlayer.local != null)
                        {
                            int dustCost = -1;
                            int goldCost = 0;
                            string currency = null;
                            int shrineNext;
                            if (!TooltipMarkerHelper.TryResolveActiveShrineInfo(DewPlayer.local, skill, null, out dustCost, out goldCost, out currency, out shrineNext))
                            {
                                dustCost = -1;
                                goldCost = 0;
                                currency = null;
                            }

                            ImpactReport upReport = mod.Predictor.PredictSkillUpgrade(DewPlayer.local, skill, toLvl, dustCost, goldCost, currency);
                            if (upReport != null && mod.Config.ShowTooltipRankBadge)
                            {
                                int rankSkillDelta, rankGemDelta;
                                string rankSortMode;
                                TooltipMarkerHelper.ResolveRankContext(
                                    DewPlayer.local, currency, mod.Config.AdvisorGemQualityStep, mod.Config.AdvisorSortMode,
                                    toLvl - fromLvl, -1, out rankSkillDelta, out rankGemDelta, out rankSortMode);
                                mod.Predictor.AttachBuildRank(DewPlayer.local, skill.GetInstanceID(), true, upReport, rankSkillDelta, rankGemDelta, rankSortMode);
                            }
                            TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(upReport, mod.Config.TooltipDetailLevel));
                        }
                        return;
                    }
                }

                if (skill.owner == null) return;
                if (!mod.Config.ShowBuildSynergyPreview) return;

                // P1-12: Resolve true owner player (supports Scoreboard teammate tooltips!).
                DewPlayer ownerPlayer = TooltipMarkerHelper.ResolveOwnerPlayer(skill.owner, objs);
                ImpactReport report = mod.Predictor.InspectSkill(ownerPlayer, skill);
                TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(report, mod.Config.TooltipDetailLevel));
            }
            catch
            {
            }
        }
    }

    [HarmonyPatch(typeof(UI_Tooltip_GemDescription), "OnSetup")]
    internal static class GemDescriptionTooltipPatch
    {
        private static void Prefix(UI_Tooltip_GemDescription __instance)
        {
            TooltipMarkerHelper.Strip(__instance);
        }

        private static void Postfix(UI_Tooltip_GemDescription __instance)
        {
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (mod == null || mod.Config == null || mod.Predictor == null) return;
            try
            {
                IReadOnlyList<object> objs = __instance.currentObjects;
                if (TooltipMarkerHelper.IsNonGameplayTooltip(objs)) return;

                Gem gem = __instance.currentObject as Gem;
                if (gem == null) return;

                // Enhancement #6: Live Drag-Equip swap/merge comparison (ShowGemEquipTooltip sets [targetSkill, prevGem, newGem], objIndex == 2).
                if (objs != null && objs.Count == 3 && __instance.objIndex == 2 && objs[0] is SkillTrigger)
                {
                    if ((mod.Config.ShowBuildSynergyPreview || mod.Config.ShowUpgradeImpactPreview) && DewPlayer.local != null && DewPlayer.local.hero != null)
                    {
                        SkillTrigger targetSkill = (SkillTrigger)objs[0];
                        Gem prevGem = objs[1] as Gem;
                        ImpactReport dragRep = mod.Predictor.EvaluateGemEquipDelta(DewPlayer.local, targetSkill, prevGem, gem);
                        TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(dragRep, mod.Config.TooltipDetailLevel));
                    }
                    return;
                }

                // Upgrade preview (fromQuality -> toQuality)
                if (objs != null && objs.Count >= 3 && objs[1] is int && objs[2] is int)
                {
                    int fromQ = (int)objs[1];
                    int toQ = (int)objs[2];
                    if (toQ > fromQ)
                    {
                        if (mod.Config.ShowUpgradeImpactPreview && DewPlayer.local != null)
                        {
                            int dustCost = -1;
                            int goldCost = 0;
                            string currency = null;
                            int shrineNext;
                            if (!TooltipMarkerHelper.TryResolveActiveShrineInfo(DewPlayer.local, null, gem, out dustCost, out goldCost, out currency, out shrineNext))
                            {
                                dustCost = -1;
                                goldCost = 0;
                                currency = null;
                            }

                            ImpactReport upReport = mod.Predictor.PredictGemUpgrade(DewPlayer.local, gem, toQ, dustCost, goldCost, currency);
                            if (upReport != null && mod.Config.ShowTooltipRankBadge)
                            {
                                int rankSkillDelta, rankGemDelta;
                                string rankSortMode;
                                TooltipMarkerHelper.ResolveRankContext(
                                    DewPlayer.local, currency, mod.Config.AdvisorGemQualityStep, mod.Config.AdvisorSortMode,
                                    -1, toQ - fromQ, out rankSkillDelta, out rankGemDelta, out rankSortMode);
                                mod.Predictor.AttachBuildRank(DewPlayer.local, gem.GetInstanceID(), false, upReport, rankSkillDelta, rankGemDelta, rankSortMode);
                            }
                            TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(upReport, mod.Config.TooltipDetailLevel));
                        }
                        return;
                    }
                }

                // Ground / Shop / ChoiceShrine unequipped essence -> Best Socket + Merge Preview + Dismantle + Shop Gold ROI!
                if (gem.owner == null)
                {
                    if (mod.Config.ShowGroundGemAdvice && DewPlayer.local != null && DewPlayer.local.hero != null)
                    {
                        int overrideQuality = (objs != null && objs.Count >= 2 && objs[1] is int) ? (int)objs[1] : -1;
                        int shopGoldCost = TooltipMarkerHelper.TryResolveActiveShopGoldCost(DewPlayer.local, gem, overrideQuality);
                        GroundGemAdvice advice = mod.Predictor.EvaluateGroundGem(DewPlayer.local, gem, overrideQuality, shopGoldCost);
                        TooltipMarkerHelper.Append(__instance, TooltipRenderer.RenderGroundGemAdvice(advice, mod.Config.TooltipDetailLevel));
                    }
                    return;
                }

                if (!mod.Config.ShowBuildSynergyPreview) return;

                // P1-12: Resolve true owner player (supports Scoreboard teammate tooltips!).
                DewPlayer ownerPlayer = TooltipMarkerHelper.ResolveOwnerPlayer(gem.owner, objs);
                ImpactReport report = mod.Predictor.InspectGem(ownerPlayer, gem);
                TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(report, mod.Config.TooltipDetailLevel));
            }
            catch
            {
            }
        }
    }

    [HarmonyPatch(typeof(UI_InGame_FloatingWindow_Chaos_Item), "UpdateContent", new[] { typeof(ChaosReward), typeof(int) })]
    internal static class ChaosItemTooltipPatch
    {
        private static void Prefix(UI_InGame_FloatingWindow_Chaos_Item __instance)
        {
            if (__instance != null) TooltipMarkerHelper.StripTmp(__instance.descText);
        }

        private static void Postfix(UI_InGame_FloatingWindow_Chaos_Item __instance, ChaosReward d)
        {
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (mod == null || mod.Config == null || !mod.Config.ShowUpgradeImpactPreview || mod.Predictor == null) return;
            if (__instance == null || __instance.descText == null) return;

            try
            {
                if (GameManager.softInstance == null) return;
                DewPlayer player = DewPlayer.local;
                if (player == null || player.hero == null) return;
                ImpactReport report = mod.Predictor.PredictChaosReward(player, d);
                string block = TooltipRenderer.RenderChaosReward(report, mod.Config.TooltipDetailLevel);
                if (!string.IsNullOrEmpty(block))
                {
                    TooltipMarkerHelper.AppendToTmp(__instance.descText, block);
                }
            }
            catch
            {
            }
        }
    }

    [HarmonyPatch(typeof(UI_InGame_FloatingWindow_CorruptedChaos_Item), "UpdateContent", new[] { typeof(CorruptedChaosRewardType), typeof(int) })]
    internal static class CorruptedChaosItemTooltipPatch
    {
        private static void Prefix(UI_InGame_FloatingWindow_CorruptedChaos_Item __instance)
        {
            if (__instance != null) TooltipMarkerHelper.StripTmp(__instance.descText);
        }

        private static void Postfix(UI_InGame_FloatingWindow_CorruptedChaos_Item __instance, CorruptedChaosRewardType type, int index)
        {
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (mod == null || mod.Config == null || !mod.Config.ShowUpgradeImpactPreview || mod.Predictor == null) return;
            if (__instance == null || __instance.descText == null) return;

            try
            {
                if (GameManager.softInstance == null) return;
                DewPlayer player = DewPlayer.local;
                if (player == null || player.hero == null) return;
                ImpactReport report = mod.Predictor.PredictCorruptedChaosReward(player, type, index);
                string block = TooltipRenderer.RenderChaosReward(report, mod.Config.TooltipDetailLevel);
                if (!string.IsNullOrEmpty(block))
                {
                    TooltipMarkerHelper.AppendToTmp(__instance.descText, block);
                }
            }
            catch
            {
            }
        }
    }

    [HarmonyPatch(typeof(UI_InGame_Interact_Gem), "OnActivate")]
    internal static class InteractGemTooltipPatch
    {
        private static void Prefix(UI_InGame_Interact_Gem __instance)
        {
            if (__instance != null) TooltipMarkerHelper.StripTmp(__instance.shortText);
        }

        private static void Postfix(UI_InGame_Interact_Gem __instance)
        {
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (mod == null || mod.Config == null || !mod.Config.ShowGroundGemAdvice || mod.Predictor == null) return;
            if (__instance == null || __instance.shortText == null) return;

            try
            {
                if (GameManager.softInstance == null) return;
                DewPlayer player = DewPlayer.local;
                if (player == null || player.hero == null) return;

                Gem gem = __instance.interactable as Gem;
                if (gem == null || ActorCheck.IsNullOrInactive(gem)) return;

                GroundGemAdvice advice = mod.Predictor.EvaluateGroundGem(player, gem, -1, -1);
                string block = TooltipRenderer.RenderCompactGroundGemAdvice(advice, mod.Config.TooltipDetailLevel);
                if (!string.IsNullOrEmpty(block))
                {
                    TooltipMarkerHelper.AppendToTmp(__instance.shortText, block);
                    if (__instance.hasShortDescObject != null)
                    {
                        __instance.hasShortDescObject.SetActive(true);
                    }
                }
            }
            catch
            {
            }
        }
    }
}
