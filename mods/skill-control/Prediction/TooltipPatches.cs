using System;
using HarmonyLib;
using UnityEngine;

namespace ShapeOfDreamsSkillControl
{
    internal static class TooltipMarkerHelper
    {
        private const string Marker = "<size=0>SOD_PREDICT</size>";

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
                if (__instance.currentObjects != null
                    && __instance.currentObjects.Count >= 3
                    && __instance.currentObjects[1] is int
                    && __instance.currentObjects[2] is int
                    && (int)__instance.currentObjects[2] > (int)__instance.currentObjects[1])
                {
                    return;
                }
                EditSkillManager mgr = ManagerBase<EditSkillManager>.softInstance;
                if (mgr == null || mgr.mode != EditSkillManager.ModeType.EditSkillShrine) return;
                EditSkillShrine shrine = mgr.currentProvider as EditSkillShrine;
                DewPlayer player = DewPlayer.local;
                if (shrine == null || player == null || player.hero == null) return;

                SkillTrigger skill = __instance.currentObject as SkillTrigger;
                if (skill != null && !ActorCheck.IsNullOrInactive(skill))
                {
                    HeroSkillLocation loc;
                    player.hero.Skill.TryGetSkillLocation(skill, out loc);
                    EditSkillTargetInfo info = shrine.GetTargetInfo(player, loc, skill);
                    if (info.nextLevel.HasValue && string.IsNullOrEmpty(info.rejectReasonRawText) && info.nextLevel.Value > skill.level)
                    {
                        int cost = info.cost.HasValue ? info.cost.Value.dreamDust : -1;
                        int delta = info.nextLevel.Value - skill.level;
                        ImpactReport report = mod.Predictor.PredictSkillUpgrade(player, skill, info.nextLevel.Value, cost);
                        if (report != null && mod.Config.ShowTooltipRankBadge)
                        {
                            mod.Predictor.AttachBuildRank(player, skill.GetInstanceID(), true, report, delta, mod.Config.AdvisorGemQualityStep, mod.Config.AdvisorSortMode);
                        }
                        TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(report));
                    }
                    return;
                }

                Gem gem = __instance.currentObject as Gem;
                if (gem != null && !ActorCheck.IsNullOrInactive(gem))
                {
                    GemLocation loc;
                    player.hero.Skill.TryGetGemLocation(gem, out loc);
                    EditSkillTargetInfo info = shrine.GetTargetInfo(player, loc, gem);
                    if (info.nextLevel.HasValue && string.IsNullOrEmpty(info.rejectReasonRawText) && info.nextLevel.Value > gem.quality)
                    {
                        int cost = info.cost.HasValue ? info.cost.Value.dreamDust : -1;
                        int qDelta = info.nextLevel.Value - gem.quality;
                        ImpactReport report = mod.Predictor.PredictGemUpgrade(player, gem, info.nextLevel.Value, cost);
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
                SkillTrigger skill = __instance.currentObject as SkillTrigger;
                if (skill == null || skill.owner == null) return;
                if (__instance.currentObjects != null
                    && __instance.currentObjects.Count >= 3
                    && __instance.currentObjects[1] is int
                    && __instance.currentObjects[2] is int)
                {
                    int fromLvl = (int)__instance.currentObjects[1];
                    int toLvl = (int)__instance.currentObjects[2];
                    if (toLvl > fromLvl)
                    {
                        if (mod.Config.ShowUpgradeImpactPreview)
                        {
                            ImpactReport upReport = mod.Predictor.PredictSkillUpgrade(DewPlayer.local, skill, toLvl);
                            if (upReport != null && mod.Config.ShowTooltipRankBadge)
                            {
                                mod.Predictor.AttachBuildRank(DewPlayer.local, skill.GetInstanceID(), true, upReport, toLvl - fromLvl, mod.Config.AdvisorGemQualityStep, mod.Config.AdvisorSortMode);
                            }
                            TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(upReport));
                        }
                        return;
                    }
                }
                if (!mod.Config.ShowBuildSynergyPreview) return;
                ImpactReport report = mod.Predictor.InspectSkill(DewPlayer.local, skill);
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
                Gem gem = __instance.currentObject as Gem;
                if (gem == null) return;
                if (__instance.currentObjects != null
                    && __instance.currentObjects.Count >= 3
                    && __instance.currentObjects[1] is int
                    && __instance.currentObjects[2] is int)
                {
                    int fromQ = (int)__instance.currentObjects[1];
                    int toQ = (int)__instance.currentObjects[2];
                    if (toQ > fromQ)
                    {
                        if (mod.Config.ShowUpgradeImpactPreview)
                        {
                            ImpactReport upReport = mod.Predictor.PredictGemUpgrade(DewPlayer.local, gem, toQ);
                            if (upReport != null && mod.Config.ShowTooltipRankBadge)
                            {
                                mod.Predictor.AttachBuildRank(DewPlayer.local, gem.GetInstanceID(), false, upReport, 1, toQ - fromQ, mod.Config.AdvisorSortMode);
                            }
                            TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(upReport));
                        }
                        return;
                    }
                }

                // Ground / Shop unequipped essence -> show Best Socket recommendation!
                if (gem.owner == null)
                {
                    if (mod.Config.ShowGroundGemAdvice && DewPlayer.local != null && DewPlayer.local.hero != null)
                    {
                        GroundGemAdvice advice = mod.Predictor.EvaluateGroundGem(DewPlayer.local, gem);
                        TooltipMarkerHelper.Append(__instance, TooltipRenderer.RenderGroundGemAdvice(advice));
                    }
                    return;
                }

                if (!mod.Config.ShowBuildSynergyPreview) return;
                ImpactReport report = mod.Predictor.InspectGem(DewPlayer.local, gem);
                TooltipMarkerHelper.Append(__instance, TooltipRenderer.Render(report));
            }
            catch
            {
            }
        }
    }
}
