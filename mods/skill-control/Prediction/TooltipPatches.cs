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
        /// Gates out non-gameplay tooltips: End-of-Run Result screen, Chat/Encyclopedia RAW, and Lobby Dejavu.
        /// </summary>
        public static bool IsNonGameplayTooltip(IReadOnlyList<object> objs)
        {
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
                        int gemStep = PredictionEngine.GetDefaultGemUpgradeStep(mod.Config.AdvisorGemQualityStep);
                        ImpactReport report = mod.Predictor.PredictSkillUpgrade(player, skill, nextLvl, dustCost, goldCost, currency);
                        if (report != null && mod.Config.ShowTooltipRankBadge)
                        {
                            mod.Predictor.AttachBuildRank(player, skill.GetInstanceID(), true, report, delta, gemStep, mod.Config.AdvisorSortMode);
                        }
                        TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(report));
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
                            mod.Predictor.AttachBuildRank(player, gem.GetInstanceID(), false, report, 1, qDelta, mod.Config.AdvisorSortMode);
                        }
                        TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(report));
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
                    if (mod.Config.ShowBuildSynergyPreview && DewPlayer.local != null && DewPlayer.local.hero != null)
                    {
                        SkillTrigger prevSkill = (SkillTrigger)objs[0];
                        ImpactReport swapRep = mod.Predictor.EvaluateSkillEquipDelta(DewPlayer.local, prevSkill, skill);
                        TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(swapRep));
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
                                int gemStep = PredictionEngine.GetDefaultGemUpgradeStep(mod.Config.AdvisorGemQualityStep);
                                mod.Predictor.AttachBuildRank(DewPlayer.local, skill.GetInstanceID(), true, upReport, toLvl - fromLvl, gemStep, mod.Config.AdvisorSortMode);
                            }
                            TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(upReport));
                        }
                        return;
                    }
                }

                if (skill.owner == null) return;
                if (!mod.Config.ShowBuildSynergyPreview) return;

                // P1-12: Resolve true owner player (supports Scoreboard teammate tooltips!).
                DewPlayer ownerPlayer = TooltipMarkerHelper.ResolveOwnerPlayer(skill.owner, objs);
                ImpactReport report = mod.Predictor.InspectSkill(ownerPlayer, skill);
                TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(report));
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
                    if (mod.Config.ShowBuildSynergyPreview && DewPlayer.local != null && DewPlayer.local.hero != null)
                    {
                        SkillTrigger targetSkill = (SkillTrigger)objs[0];
                        Gem prevGem = objs[1] as Gem;
                        ImpactReport dragRep = mod.Predictor.EvaluateGemEquipDelta(DewPlayer.local, targetSkill, prevGem, gem);
                        TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(dragRep));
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
                                mod.Predictor.AttachBuildRank(DewPlayer.local, gem.GetInstanceID(), false, upReport, 1, toQ - fromQ, mod.Config.AdvisorSortMode);
                            }
                            TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(upReport));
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
                        TooltipMarkerHelper.Append(__instance, TooltipRenderer.RenderGroundGemAdvice(advice));
                    }
                    return;
                }

                if (!mod.Config.ShowBuildSynergyPreview) return;

                // P1-12: Resolve true owner player (supports Scoreboard teammate tooltips!).
                DewPlayer ownerPlayer = TooltipMarkerHelper.ResolveOwnerPlayer(gem.owner, objs);
                ImpactReport report = mod.Predictor.InspectGem(ownerPlayer, gem);
                TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(report));
            }
            catch
            {
            }
        }
    }

    [HarmonyPatch(typeof(UI_InGame_FloatingWindow_Chaos_Item), "UpdateContent", new[] { typeof(ChaosReward), typeof(int) })]
    internal static class ChaosItemTooltipPatch
    {
        private static void Postfix(UI_InGame_FloatingWindow_Chaos_Item __instance, ChaosReward d)
        {
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (mod == null || mod.Config == null || !mod.Config.ShowUpgradeImpactPreview || mod.Predictor == null) return;
            if (__instance == null || __instance.descText == null) return;

            try
            {
                DewPlayer player = DewPlayer.local;
                if (player == null || player.hero == null) return;
                ImpactReport report = mod.Predictor.PredictChaosReward(player, d);
                string block = TooltipRenderer.RenderChaosReward(report);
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
}
