using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Mirror;

namespace ShapeOfDreamsSkillControl
{
    [HarmonyPatch(typeof(Actor), "DealDamage", new[]
    {
        typeof(DamageData),
        typeof(Entity),
        typeof(ReactionChain),
    })]
    internal static class ActorDealDamagePatch
    {
        private static void Prefix(Actor __instance, DamageData __0, Entity __1, ReactionChain __2, out DamageTraceFrame __state)
        {
            __state = TelemetryRuntime.BeginDeal(__instance, __0, __1, __2);
        }

        private static Exception Finalizer(Exception __exception, DamageTraceFrame __state)
        {
            TelemetryRuntime.EndDeal(__state, __exception == null);
            return __exception;
        }
    }

    [HarmonyPatch]
    internal static class ProcessDealtDamagePhasePatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(
                typeof(Actor),
                "ProcessDealtDamage",
                new[] { typeof(DamageData).MakeByRefType(), typeof(Entity) });
        }

        private static void Prefix(out TracePhase __state)
        {
            __state = TelemetryRuntime.EnterPhase(TracePhase.Outgoing);
        }

        private static Exception Finalizer(Exception __exception, TracePhase __state)
        {
            TelemetryRuntime.ExitPhase(__state);
            return __exception;
        }
    }

    [HarmonyPatch]
    internal static class ProcessReceivedDamagePhasePatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(
                typeof(Entity),
                "ProcessReceivedDamage",
                new[] { typeof(DamageData).MakeByRefType(), typeof(Actor) });
        }

        private static void Prefix(out TracePhase __state)
        {
            __state = TelemetryRuntime.EnterPhase(TracePhase.Incoming);
        }

        private static Exception Finalizer(Exception __exception, TracePhase __state)
        {
            TelemetryRuntime.ExitPhase(__state);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(FinalDamageData), MethodType.Constructor, new[]
    {
        typeof(DamageData),
        typeof(float),
        typeof(Entity),
    })]
    internal static class FinalDamageDefensePatch
    {
        private static void Postfix(ref FinalDamageData __instance, DamageData __0, Entity __2)
        {
            TelemetryRuntime.CaptureDefense(__0, __instance, __2);
        }
    }

    [HarmonyPatch]
    internal static class DamageOriginPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            MethodInfo fromDmg = AccessTools.Method(typeof(DamageData), "SetAmountOrigin", new[] { typeof(FinalDamageData) });
            if (fromDmg != null) yield return fromDmg;
            MethodInfo fromHeal = AccessTools.Method(typeof(DamageData), "SetAmountOrigin", new[] { typeof(FinalHealData) });
            if (fromHeal != null) yield return fromHeal;
        }

        private static void Postfix(DamageData __result)
        {
            TelemetryRuntime.MarkAmountOrigin(__result.actor, __result.originalAmount);
        }
    }

    [HarmonyPatch(typeof(DamageData), "SetActor", new[] { typeof(Actor) })]
    internal static class DamageDataSetActorPatch
    {
        private static void Prefix(ref DamageData __instance, Actor __0)
        {
            Actor oldActor = __instance.actor;
            if (oldActor != null && __0 != null && !ReferenceEquals(oldActor, __0))
            {
                TelemetryRuntime.TransferCreatedScaling(oldActor, __0, __instance.originalAmount);
            }
        }
    }

    [HarmonyPatch(typeof(Actor), "InvokeOnDealDamage", new[] { typeof(EventInfoDamage) })]
    internal static class DealDamageEventPatch
    {
        private static void Prefix(EventInfoDamage __0)
        {
            TelemetryRuntime.CompleteDamage(__0);
        }
    }

    [HarmonyPatch(typeof(Actor), "ApplyElemental", new[]
    {
        typeof(ElementalType),
        typeof(Entity),
        typeof(int),
    })]
    internal static class ApplyElementalPatch
    {
        private static void Prefix(Actor __instance, ElementalType __0, Entity __1, int __2)
        {
            TelemetryRuntime.RecordElementalApplication(__instance, __0, __1, __2);
        }
    }

    [HarmonyPatch(typeof(StackedStatusEffect), "ResetDecayTimer")]
    internal static class ElementalResetDecayTimerPatch
    {
        private static void Postfix(StackedStatusEffect __instance)
        {
            Se_Elm_Fire fire = __instance as Se_Elm_Fire;
            if (fire != null)
            {
                TelemetryRuntime.RefreshElementalApplicatorExpiry(fire);
            }
        }
    }

    [HarmonyPatch(typeof(Se_HeroKnockedOut), "RpcInvokeKnockedOut", new[] { typeof(EventInfoKill) })]
    internal static class HeroKnockedOutPatch
    {
        private static void Prefix(EventInfoKill __0)
        {
            TelemetryRuntime.RecordHeroDowned(__0);
        }
    }

    [HarmonyPatch(typeof(Entity), "NotifyEntityDeathToClients", new[] { typeof(EventInfoKill) })]
    internal static class HeroDeathPatch
    {
        private static void Prefix(Entity __instance, EventInfoKill __0)
        {
            if (__instance is Hero)
            {
                TelemetryRuntime.RecordHeroDowned(__0);
            }
        }
    }

    [HarmonyPatch]
    internal static class DamageProcessorGroupPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            Type groupType = typeof(DataProcessorGroup<DamageData, Actor, Entity>);
            MethodInfo process = AccessTools.Method(groupType, "Process");
            if (process != null)
            {
                yield return process;
            }
            MethodInfo processMerged = AccessTools.Method(groupType, "ProcessMerged");
            if (processMerged != null)
            {
                yield return processMerged;
            }
        }

        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            MethodInfo tracked = AccessTools.Method(typeof(TelemetryRuntime), "InvokeTracked");
            int replacements = 0;

            foreach (CodeInstruction instruction in instructions)
            {
                MethodInfo called = instruction.operand as MethodInfo;
                bool isProcessorInvoke = instruction.opcode == OpCodes.Callvirt
                    && called != null
                    && called.Name == "Invoke"
                    && called.DeclaringType != null
                    && called.DeclaringType.IsGenericType
                    && called.DeclaringType.GetGenericTypeDefinition() == typeof(DataProcessor<,,>);
                if (isProcessorInvoke)
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = tracked;
                    replacements++;
                }
                yield return instruction;
            }

            if (replacements == 0)
            {
                string name = __originalMethod == null ? "unknown" : __originalMethod.Name;
                throw new InvalidOperationException(
                    "Native damage processor Invoke call not found in " + name + "; hook aborted.");
            }
        }
    }

    [HarmonyPatch(typeof(AbilityInstance), "CreateDamage", new[]
    {
        typeof(DamageData.SourceType),
        typeof(ScalingValue),
        typeof(float),
    })]
    internal static class AbilityCreateDamagePatch
    {
        private static void Postfix(AbilityInstance __instance, ScalingValue __1, ref DamageData __result)
        {
            if (__instance == null) return;
            TelemetryRuntime.RecordCreatedScaling(__result.actor, __1, __instance.statEntity, __instance.effectiveLevel);
        }
    }

    [HarmonyPatch(typeof(SkillTrigger), "CreateDamage", new[]
    {
        typeof(DamageData.SourceType),
        typeof(ScalingValue),
        typeof(float),
    })]
    internal static class SkillCreateDamagePatch
    {
        private static void Postfix(SkillTrigger __instance, ScalingValue __1, ref DamageData __result)
        {
            if (__instance == null) return;
            TelemetryRuntime.RecordCreatedScaling(__result.actor, __1, __instance.statEntity, __instance.effectiveLevel);
        }
    }

    [HarmonyPatch(typeof(Summon), "CreateDamage", new[]
    {
        typeof(DamageData.SourceType),
        typeof(ScalingValue),
        typeof(float),
    })]
    internal static class SummonCreateDamagePatch
    {
        private static void Postfix(Summon __instance, ScalingValue __1, ref DamageData __result)
        {
            if (__instance == null) return;
            TelemetryRuntime.RecordCreatedScaling(__result.actor, __1, __instance.statEntity, __instance.effectiveLevel);
        }
    }

    [HarmonyPatch]
    internal static class DamageInstanceOnHitPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(DamageInstance), "OnHit", new[] { typeof(Entity) });
        }

        private static void Prefix(DamageInstance __instance, Entity __0, out ScalingCapture __state)
        {
            __state = null;
            if (__instance == null || __0 == null)
            {
                return;
            }
            float extra = __instance.strengthMultiplier;
            if (__instance.multiplyDamageByMaxHp)
            {
                extra *= __0.maxHealthBeforeOverride;
            }
            if (__0 is Hero)
            {
                extra *= __instance.heroDamageMultiplier;
            }
            if (__0 is Monster)
            {
                extra *= __instance.monsterDamageMultiplier;
            }
            __state = TelemetryRuntime.BeginScalingCapture(
                __instance,
                __instance.dmgFactor,
                __instance.statEntity,
                __instance.effectiveLevel,
                extra);
        }

        private static Exception Finalizer(Exception __exception, ScalingCapture __state)
        {
            TelemetryRuntime.EndScalingCapture(__state);
            return __exception;
        }
    }

    [HarmonyPatch]
    internal static class BasicAttackHitScalingPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(
                typeof(Actor),
                "DoBasicAttackHit",
                new[]
                {
                    typeof(Entity),
                    typeof(Entity),
                    typeof(bool),
                    typeof(bool),
                    typeof(float),
                    typeof(float),
                    typeof(ActionRef<DamageData>),
                });
        }

        private static void Prefix(Actor __instance, Entity __0, float __4, out ScalingCapture __state)
        {
            __state = null;
            if (__instance == null || __0 == null)
            {
                return;
            }
            ScalingValue sv = new ScalingValue();
            sv.adFactor = 1f;
            __state = TelemetryRuntime.BeginScalingCapture(__instance, sv, __0, 1, __4, true);
        }

        private static Exception Finalizer(Exception __exception, ScalingCapture __state)
        {
            TelemetryRuntime.EndScalingCapture(__state);
            return __exception;
        }
    }

    [HarmonyPatch]
    internal static class CharcoalProjectileScalingPatch
    {
        private static readonly FieldInfo StrengthField = AccessTools.Field(typeof(Ai_Gem_C_Charcoal_Projectile), "_strength");

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(Ai_Gem_C_Charcoal_Projectile), "OnEntity", new[] { typeof(Projectile.EntityHit) });
        }

        private static void Prefix(Ai_Gem_C_Charcoal_Projectile __instance, Projectile.EntityHit __0, out ScalingCapture __state)
        {
            __state = null;
            if (__instance == null || __0.entity == null) return;
            bool isBurning = __0.entity.Status != null && __0.entity.Status.fireStack > 0;
            ScalingValue sv = isBurning ? __instance.fireDamage : __instance.normalDamage;
            float extra = 1f;
            if (isBurning && StrengthField != null)
            {
                try
                {
                    object val = StrengthField.GetValue(__instance);
                    if (val is float) extra = (float)val;
                }
                catch { }
            }
            __state = TelemetryRuntime.BeginScalingCapture(__instance, sv, __instance.statEntity, __instance.effectiveLevel, extra);
        }

        private static Exception Finalizer(Exception __exception, ScalingCapture __state)
        {
            TelemetryRuntime.EndScalingCapture(__state);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Gem), "GetValue", new[] { typeof(ScalingValue) })]
    internal static class GemGetValueScalingPatch
    {
        private static void Postfix(Gem __instance, ScalingValue __0, float __result)
        {
            if (__instance == null || __instance.netIdentity == null || __instance.owner == null) return;

            Gem_C_Responsibility resp = __instance as Gem_C_Responsibility;
            if (resp != null)
            {
                if (SameScaling(__0, resp.totalDamage))
                {
                    TelemetryRuntime.RecordGemBypassScaling(__instance, __0, __instance.owner, __instance.effectiveLevel, 1f, __result, true);
                }
                return;
            }

            Gem_E_Twilight twi = __instance as Gem_E_Twilight;
            if (twi != null)
            {
                if (SameScaling(__0, twi.dmgPerStack))
                {
                    TelemetryRuntime.RecordGemBypassScaling(__instance, __0, __instance.owner, __instance.effectiveLevel, 1f, __result, false);
                }
                return;
            }

            Gem_R_Frost frost = __instance as Gem_R_Frost;
            if (frost != null)
            {
                if (SameScaling(__0, frost.damageRatio))
                {
                    float maxHp = __instance.owner.Status != null ? __instance.owner.Status.maxHealth : 1f;
                    TelemetryRuntime.RecordGemBypassScaling(__instance, __0, __instance.owner, __instance.effectiveLevel, 1f, __result * maxHp, false, true);
                }
            }
        }

        private static bool SameScaling(ScalingValue a, ScalingValue b)
        {
            return Math.Abs(a.baseValue - b.baseValue) < 1e-5f
                && Math.Abs(a.adFactor - b.adFactor) < 1e-5f
                && Math.Abs(a.apFactor - b.apFactor) < 1e-5f
                && Math.Abs(a.lvlFactor - b.lvlFactor) < 1e-5f
                && Math.Abs(a.addedHpFactor - b.addedHpFactor) < 1e-5f
                && a.leveling == b.leveling;
        }
    }

    [HarmonyPatch(typeof(AbilityTrigger), "OnCastComplete", new[] { typeof(int), typeof(CastInfo) })]
    internal static class AbilityCastCompletePatch
    {
        private static void Postfix(AbilityTrigger __instance, int __0)
        {
            TelemetryRuntime.RecordCastComplete(__instance, __0);
        }
    }

    [HarmonyPatch(typeof(Actor), "InvokeOnDoHeal", new[] { typeof(EventInfoHeal) })]
    internal static class HealEventPatch
    {
        private static void Prefix(EventInfoHeal __0)
        {
            TelemetryRuntime.CompleteHeal(__0);
        }
    }

    [HarmonyPatch(typeof(Actor), "InvokeOnGiveShield", new[] { typeof(EventInfoShield) })]
    internal static class ShieldEventPatch
    {
        private static void Prefix(EventInfoShield __0)
        {
            TelemetryRuntime.CompleteShield(__0);
        }
    }

    [HarmonyPatch]
    internal static class NativeShieldEventScopePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            MethodInfo doShield = AccessTools.Method(
                typeof(StatusEffect),
                "DoShield",
                new[] { typeof(float), typeof(Action<EventInfoDamageNegatedByShield>) });
            if (doShield != null) yield return doShield;

            MethodInfo addAmount = AccessTools.Method(
                typeof(ShieldEffect),
                "AddAmount",
                new[] { typeof(float), typeof(float), typeof(bool), typeof(ReactionChain) });
            if (addAmount != null) yield return addAmount;
        }

        private static void Prefix()
        {
            TelemetryRuntime.EnterNativeShieldEvent();
        }

        private static Exception Finalizer(Exception __exception)
        {
            TelemetryRuntime.ExitNativeShieldEvent();
            return __exception;
        }
    }

    [HarmonyPatch]
    internal static class ShieldEffectSetAmountPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.PropertySetter(typeof(ShieldEffect), "amount");
        }

        private static void Prefix(ShieldEffect __instance, float __0)
        {
            if (!NetworkServer.active || __instance == null || TelemetryRuntime.InNativeShieldEvent) return;
            if (float.IsNaN(__0) || float.IsInfinity(__0)) return;
            float delta = __0 - __instance.amount;
            if (delta <= 0.001f || float.IsNaN(delta) || float.IsInfinity(delta)) return;
            StatusEffect parentSe = __instance.parent;
            Entity victim = __instance.victim;
            if (parentSe == null || victim == null) return;
            TelemetryRuntime.CompleteDirectShield(parentSe, victim, delta);
        }
    }

    [HarmonyPatch(typeof(GameManager), "OnStart")]
    internal static class RunStartedPatch
    {
        private static void Postfix()
        {
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (mod != null) mod.NotifyRunStarted();
        }
    }

    [HarmonyPatch(typeof(ZoneManager), "InvokeOnZoneLoaded")]
    internal static class MapLoadedPatch
    {
        private static void Prefix()
        {
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (mod != null) mod.NotifyMapLoaded();
        }
    }

    [HarmonyPatch(typeof(ZoneManager), "InvokeOnRoomLoaded")]
    internal static class RoomLoadedPatch
    {
        private static void Prefix()
        {
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (mod != null) mod.NotifyRoomLoaded();
        }
    }

    [HarmonyPatch]
    internal static class HeroSkillSwapGuardPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            MethodInfo swapGem = AccessTools.Method(
                typeof(HeroSkill),
                "UserCode_CmdSwapSlotGem_Internal__GemLocation__GemLocation",
                new[] { typeof(GemLocation), typeof(GemLocation) });
            if (swapGem != null) yield return swapGem;

            MethodInfo swapSkill = AccessTools.Method(
                typeof(HeroSkill),
                "UserCode_CmdSwapSlotSkill_Internal__HeroSkillLocation__HeroSkillLocation",
                new[] { typeof(HeroSkillLocation), typeof(HeroSkillLocation) });
            if (swapSkill != null) yield return swapSkill;
        }

        private static void Prefix()
        {
            TelemetryRuntime.BeginLoadoutSwap();
        }

        private static Exception Finalizer(Exception __exception, HeroSkill __instance)
        {
            Hero hero = __instance != null ? (__instance.entity as Hero) : null;
            TelemetryRuntime.EndLoadoutSwap(hero);
            return __exception;
        }
    }

    [HarmonyPatch]
    internal static class HeroSkillClientLoadoutPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            MethodInfo m1 = AccessTools.Method(typeof(HeroSkill), "UserCode_RpcInvokeOnGemEquip__Gem", new[] { typeof(Gem) });
            if (m1 != null) yield return m1;
            MethodInfo m2 = AccessTools.Method(typeof(HeroSkill), "UserCode_RpcInvokeOnGemUnequip__Gem", new[] { typeof(Gem) });
            if (m2 != null) yield return m2;
            MethodInfo m3 = AccessTools.Method(typeof(HeroSkill), "UserCode_RpcInvokeOnGemSwap__GemLocation__GemLocation", new[] { typeof(GemLocation), typeof(GemLocation) });
            if (m3 != null) yield return m3;
            MethodInfo m4 = AccessTools.Method(typeof(HeroSkill), "UserCode_RpcInvokeOnSkillEquip__SkillTrigger", new[] { typeof(SkillTrigger) });
            if (m4 != null) yield return m4;
            MethodInfo m5 = AccessTools.Method(typeof(HeroSkill), "UserCode_RpcInvokeOnSkillUnequip__SkillTrigger", new[] { typeof(SkillTrigger) });
            if (m5 != null) yield return m5;
            MethodInfo m6 = AccessTools.Method(typeof(HeroSkill), "UserCode_RpcInvokeOnSkillSwap__HeroSkillLocation__HeroSkillLocation", new[] { typeof(HeroSkillLocation), typeof(HeroSkillLocation) });
            if (m6 != null) yield return m6;
        }

        private static void Postfix(HeroSkill __instance)
        {
            if (NetworkServer.active || __instance == null) return;
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (mod == null || mod.Combat == null) return;
            Hero hero = __instance.entity as Hero;
            if (hero != null)
            {
                mod.Combat.NotifyLoadoutChanged(hero);
            }
        }
    }

    [HarmonyPatch]
    internal static class LoadoutChangePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(HeroSkill), "EquipGem");
            yield return AccessTools.Method(typeof(HeroSkill), "UnequipGem");
            yield return AccessTools.Method(typeof(HeroSkill), "EquipSkill");
            yield return AccessTools.Method(typeof(HeroSkill), "UnequipSkill");
            yield return AccessTools.Method(typeof(Gem), "OnQualityChange");
            yield return AccessTools.Method(typeof(SkillTrigger), "OnLevelChange");
        }

        private static void Postfix(object __instance)
        {
            ShapeOfDreamsSkillControl mod = ShapeOfDreamsSkillControl.Instance;
            if (mod == null || mod.Combat == null)
            {
                return;
            }
            Hero hero = null;
            HeroSkill hs = __instance as HeroSkill;
            if (hs != null)
            {
                hero = hs.entity as Hero;
            }
            else
            {
                Gem gem = __instance as Gem;
                if (gem != null)
                {
                    hero = gem.owner;
                }
                else
                {
                    SkillTrigger st = __instance as SkillTrigger;
                    if (st != null)
                    {
                        hero = st.owner;
                    }
                }
            }
            if (TelemetryRuntime.IsInLoadoutSwap)
            {
                TelemetryRuntime.MarkDeferredLoadoutChange(hero);
                return;
            }
            mod.Combat.NotifyLoadoutChanged(hero);
        }
    }
}

namespace ShapeOfDreamsSkillControl.Telemetry
{
    internal static class TelemetryExtraPatches
    {
        public static Type[] GetPatchTypes()
        {
            return new Type[]
            {
                typeof(DamageDataSetActorPatch),
                typeof(NativeShieldEventScopePatch),
                typeof(ShieldEffectSetAmountPatch),
                typeof(HeroSkillSwapGuardPatch),
                typeof(HeroSkillClientLoadoutPatch),
                typeof(ElementalResetDecayTimerPatch),
            };
        }
    }
}
