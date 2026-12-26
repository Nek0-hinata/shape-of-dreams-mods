using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ShapeOfDreamsDreamSight.Vfx;
using ShapeOfDreamsDreamSight.Performance;

namespace ShapeOfDreamsDreamSight.Patches
{
    /// <summary>
    /// Capability-isolated Harmony patch host.
    /// Avoids bulk assembly patching; patches each class via CreateClassProcessor inside try/catch
    /// so an upstream game signature change degrades only one isolated feature instead of the whole mod.
    /// </summary>
    internal sealed class PatchHost
    {
        public sealed class GroupHealth
        {
            public string GroupName;
            public int Total;
            public int Succeeded;
            public int Failed;
            public List<string> FailureMessages = new List<string>();
        }

        private readonly List<GroupHealth> _health = new List<GroupHealth>();
        private Harmony _harmony;

        public IList<GroupHealth> HealthReport { get { return _health; } }

        public int TotalFailures
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < _health.Count; i++) sum += _health[i].Failed;
                return sum;
            }
        }

        public static Type[] GetAllPatchTypes()
        {
            return new Type[]
            {
                // Group 1: VFX Clarity & Comfort
                typeof(SuggestedVarDefPatch),
                typeof(DewEffectNetPoolIsolationPatch),
                typeof(ActorRuntimeFallbackPatch),
                typeof(ExpOrbVisualSafetyPatch),
                typeof(FxCameraShakeComfortPatch),
                typeof(FxVolumeComfortPatch),
                // Group 2: Adaptive FPS Budgeter & Potato Scene Options
                typeof(DewEffectPerfBudgetPatch),
                typeof(FxPointLightBudgetPatch),
                typeof(FxMeshTrailPerfPatch),
                typeof(FxGibsPerfPatch),
                typeof(ElementalStatusEffectPerfPatch),
                typeof(DewSaveFogQualityPatch),
                typeof(DewSaveTerrainQualityPatch),
                // Group 3: Damage Number Coalescer
                typeof(DewDamageNumberHandleDamagePatch),
                typeof(DewDamageNumberHandleHealPatch)
            };
        }

        public int ApplyAll(Harmony harmony)
        {
            _harmony = harmony;
            _health.Clear();
            if (_harmony == null) return 0;

            ApplyGroup("VfxClarity", new Type[]
            {
                typeof(SuggestedVarDefPatch),
                typeof(DewEffectNetPoolIsolationPatch),
                typeof(ActorRuntimeFallbackPatch),
                typeof(ExpOrbVisualSafetyPatch),
                typeof(FxCameraShakeComfortPatch),
                typeof(FxVolumeComfortPatch)
            });

            ApplyGroup("PerfBudgeter", new Type[]
            {
                typeof(DewEffectPerfBudgetPatch),
                typeof(FxPointLightBudgetPatch),
                typeof(FxMeshTrailPerfPatch),
                typeof(FxGibsPerfPatch),
                typeof(ElementalStatusEffectPerfPatch),
                typeof(DewSaveFogQualityPatch),
                typeof(DewSaveTerrainQualityPatch)
            });

            ApplyGroup("DamageNumbers", new Type[]
            {
                typeof(DewDamageNumberHandleDamagePatch),
                typeof(DewDamageNumberHandleHealPatch)
            });

            return TotalFailures;
        }

        public void UnpatchAll()
        {
            if (_harmony == null) return;
            try
            {
                _harmony.UnpatchAll(_harmony.Id);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ShapeOfDreamsDreamSight] UnpatchAll warning: " + ex.Message);
            }
            _harmony = null;
        }

        private void ApplyGroup(string groupName, Type[] patchTypes)
        {
            GroupHealth report = new GroupHealth();
            report.GroupName = groupName;
            report.Total = patchTypes.Length;

            for (int i = 0; i < patchTypes.Length; i++)
            {
                Type t = patchTypes[i];
                try
                {
                    _harmony.CreateClassProcessor(t).Patch();
                    report.Succeeded++;
                }
                catch (Exception ex)
                {
                    report.Failed++;
                    string msg = t.Name + ": " + ex.Message;
                    report.FailureMessages.Add(msg);
                    Debug.LogWarning("[ShapeOfDreamsDreamSight] Isolated patch skipped in " + groupName + " -> " + msg);
                }
            }

            _health.Add(report);
        }
    }
}
